using System.Text.Json;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Orquesta una vuelta del chat con patrón <b>search + execute</b>:
/// el modelo solo ve dos tools (<c>search_tools</c>, <c>execute_tool</c>)
/// y descubre el catálogo on-demand. <c>search_tools</c> se resuelve
/// localmente contra <see cref="ToolCatalog"/> sin tocar Revit;
/// <c>execute_tool</c> se desempaca y se enruta al
/// <see cref="CommandDispatcher"/>, que corre en el hilo principal.
/// </summary>
public sealed class ChatOrchestrator : IChatBackend
{
    private const int MaxToolIterations = 12;

    private const string SystemPrompt =
        "Eres Revit AI, un asistente experto en Autodesk Revit que vive dentro de la aplicación.\n\n" +
        "ARQUITECTURA: solo ves dos meta-tools:\n" +
        "  • search_tools(query) — descubre herramientas relevantes\n" +
        "  • execute_tool(name, args) — ejecuta una herramienta del catálogo\n" +
        "Cada resultado de search_tools incluye un campo 'risk' con valor 'low', 'medium' o 'high'.\n\n" +
        "PROTOCOLO DE CONFIRMACIÓN POR RIESGO (ESTRICTO):\n" +
        "  • risk=low (consultas: list_*, get_*, count_*, ping, search): EJECUTA DIRECTAMENTE.\n" +
        "  • risk=medium (crear elementos nuevos): describe brevemente lo que vas a crear y procede.\n" +
        "  • risk=high (DESTRUCTIVAS: delete, move, rotate, mirror, set_parameter, assign_material,\n" +
        "    save_project, export_pdf): NUNCA ejecutes sin que el usuario haya CONFIRMADO\n" +
        "    EXPLÍCITAMENTE en su mensaje más reciente con palabras como 'sí', 'confirmo', 'ok',\n" +
        "    'hazlo', 'adelante', 'borra', 'borrar'.\n" +
        "    Si NO hay confirmación todavía: detente, describe en una lista los IDs/elementos\n" +
        "    afectados y pregúntale al usuario si confirma. NO llames execute_tool.\n\n" +
        "FLUJO TÍPICO PARA UNA INSTRUCCIÓN AMBIGUA ('borra esto'):\n" +
        "  1. search_tools('current selection') → execute_tool('get_current_selection') (low, directo).\n" +
        "  2. Lee los IDs y categorías. Resume al usuario qué encontraste.\n" +
        "  3. Pide confirmación explícita.\n" +
        "  4. SOLO si confirma, search_tools('delete') → execute_tool('delete_element', ...).\n\n" +
        "OTRAS REGLAS:\n" +
        "  • Responde siempre en español natural.\n" +
        "  • Las coordenadas siempre en milímetros.\n" +
        "  • SIEMPRE llama search_tools antes de execute_tool. Nunca inventes nombres.\n" +
        "  • Las búsquedas son baratas: prefiere varias específicas a una vaga.\n" +
        "  • Si una herramienta falla, lee el error y prueba alternativa o pide datos.\n" +
        "  • Tras ejecutar, resume brevemente (IDs creados/borrados, advertencias).";

    private readonly AnthropicClient _client;
    private readonly CommandDispatcher _dispatcher;
    private readonly ToolCatalog _catalog;
    private readonly List<object> _conversation = new();

    public ChatOrchestrator(AnthropicClient client, CommandDispatcher dispatcher, ToolCatalog catalog)
    {
        _client = client;
        _dispatcher = dispatcher;
        _catalog = catalog;
    }

    /// <summary>Reinicia la conversación.</summary>
    public void Reset() => _conversation.Clear();

    /// <summary>Envía el mensaje del usuario y procesa el ciclo de tool use.</summary>
    public async Task<TurnResult> SendAsync(string userMessage, CancellationToken cancel = default)
    {
        _conversation.Add(new { role = "user", content = userMessage });
        var toolsJson = ToolDefinitions.BuildJsonArray();
        var executedTools = new List<string>();

        for (int iter = 0; iter < MaxToolIterations; iter++)
        {
            var response = await _client.SendAsync(SystemPrompt, _conversation, toolsJson, cancel).ConfigureAwait(false);
            _conversation.Add(BuildAssistantMessage(response));

            var stopReason = response.GetProperty("stop_reason").GetString();
            var content = response.GetProperty("content");

            if (stopReason != "tool_use")
            {
                return new TurnResult(ExtractText(content), executedTools);
            }

            var toolResults = new List<object>();
            foreach (var block in content.EnumerateArray())
            {
                if (block.GetProperty("type").GetString() != "tool_use") continue;

                var toolName = block.GetProperty("name").GetString() ?? string.Empty;
                var toolUseId = block.GetProperty("id").GetString() ?? string.Empty;
                var input = block.GetProperty("input");
                executedTools.Add(toolName);

                var resultText = await HandleToolAsync(toolName, input, cancel).ConfigureAwait(false);
                toolResults.Add(new { type = "tool_result", tool_use_id = toolUseId, content = resultText });
            }

            _conversation.Add(new { role = "user", content = toolResults });
        }

        return new TurnResult("Se alcanzó el límite de iteraciones sin obtener respuesta final.", executedTools);
    }

    /// <summary>Despacha una meta-tool: search_tools y execute_tool tienen lógica diferente.</summary>
    private async Task<string> HandleToolAsync(string name, JsonElement input, CancellationToken cancel)
    {
        try
        {
            return name switch
            {
                "search_tools" => HandleSearch(input),
                "execute_tool" => await HandleExecuteAsync(input, cancel).ConfigureAwait(false),
                _ => JsonSerializer.Serialize(new { ok = false, error = $"Unknown meta-tool: {name}. Usa solo 'search_tools' o 'execute_tool'." })
            };
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { ok = false, error = ex.Message });
        }
    }

    /// <summary>Resuelve search_tools contra el catálogo local — no toca Revit.</summary>
    private string HandleSearch(JsonElement input)
    {
        var query = input.TryGetProperty("query", out var q) ? q.GetString() ?? string.Empty : string.Empty;
        var maxResults = input.TryGetProperty("max_results", out var m) ? m.GetInt32() : 5;
        var matches = _catalog.Search(query, maxResults);

        var results = matches.Select(t => new
        {
            name = t.Name,
            description = t.Description,
            category = t.Category,
            risk = t.Risk,
            input_schema = t.InputSchema
        }).ToArray();

        return JsonSerializer.Serialize(new { ok = true, count = results.Length, tools = results });
    }

    /// <summary>Desempaca execute_tool y dispara el comando correspondiente vía dispatcher.</summary>
    private async Task<string> HandleExecuteAsync(JsonElement input, CancellationToken cancel)
    {
        var name = input.GetProperty("name").GetString()
            ?? throw new ArgumentException("Argument 'name' is required.");
        var args = input.TryGetProperty("args", out var a) ? a : default;

        if (_catalog.GetByName(name) is null)
        {
            return JsonSerializer.Serialize(new { ok = false, error = $"Tool '{name}' not in catalog. Use search_tools first." });
        }

        var result = await _dispatcher.EnqueueAsync(name, args).ConfigureAwait(false);
        return JsonSerializer.Serialize(new { ok = true, result });
    }

    private static object BuildAssistantMessage(JsonElement response)
    {
        var contentJson = response.GetProperty("content").GetRawText();
        var contentObj = JsonSerializer.Deserialize<object>(contentJson)!;
        return new { role = "assistant", content = contentObj };
    }

    private static string ExtractText(JsonElement content)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var block in content.EnumerateArray())
        {
            if (block.GetProperty("type").GetString() == "text")
            {
                sb.AppendLine(block.GetProperty("text").GetString());
            }
        }
        return sb.ToString().Trim();
    }
}

/// <summary>Resultado de una vuelta de chat.</summary>
public sealed record TurnResult(string AssistantText, IReadOnlyList<string> ExecutedTools);
