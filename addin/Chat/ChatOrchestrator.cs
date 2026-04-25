using System.Text.Json;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Orquesta una vuelta del chat: envía el mensaje del usuario a Claude,
/// procesa el ciclo de <c>tool_use → tool_result</c> y devuelve el texto
/// final asistente. Cada llamada a herramienta se ejecuta en el hilo
/// principal de Revit vía <see cref="CommandDispatcher"/>.
/// </summary>
public sealed class ChatOrchestrator
{
    private const int MaxToolIterations = 8;

    private const string SystemPrompt =
        "Eres Revit AI, un asistente experto en Autodesk Revit que vive dentro de la aplicación. " +
        "Tienes herramientas que ejecutan acciones reales sobre el modelo BIM activo del usuario. " +
        "Reglas obligatorias:\n" +
        "1. Responde siempre en español.\n" +
        "2. Antes de borrar o modificar masivamente, confirma con el usuario.\n" +
        "3. Las coordenadas siempre se expresan en milímetros.\n" +
        "4. Cuando uses una herramienta, explica brevemente qué hiciste y los IDs resultantes.\n" +
        "5. Si una herramienta falla, lee el error y corrígelo en el siguiente intento si es posible.\n" +
        "6. Si te falta información (un id, una categoría, un nivel), usa primero las herramientas " +
        "de inspección (list_levels, list_views, get_elements_by_category, list_family_types) en lugar " +
        "de inventar valores.";

    private readonly AnthropicClient _client;
    private readonly CommandDispatcher _dispatcher;
    private readonly List<object> _conversation = new();

    public ChatOrchestrator(AnthropicClient client, CommandDispatcher dispatcher)
    {
        _client = client;
        _dispatcher = dispatcher;
    }

    /// <summary>Reinicia la conversación.</summary>
    public void Reset() => _conversation.Clear();

    /// <summary>
    /// Envía el mensaje del usuario y devuelve la respuesta final del
    /// asistente, incluyendo los nombres de herramientas que ejecutó.
    /// </summary>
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

            // Si la respuesta no pidió herramientas, devolvemos el texto.
            if (stopReason != "tool_use")
            {
                return new TurnResult(ExtractText(content), executedTools);
            }

            // Procesamos cada tool_use y construimos un mensaje de tool_result.
            var toolResults = new List<object>();
            foreach (var block in content.EnumerateArray())
            {
                if (block.GetProperty("type").GetString() != "tool_use") continue;

                var toolName = block.GetProperty("name").GetString() ?? string.Empty;
                var toolUseId = block.GetProperty("id").GetString() ?? string.Empty;
                var input = block.GetProperty("input");
                executedTools.Add(toolName);

                var resultText = await ExecuteToolAsync(toolName, input, cancel).ConfigureAwait(false);
                toolResults.Add(new
                {
                    type = "tool_result",
                    tool_use_id = toolUseId,
                    content = resultText
                });
            }

            _conversation.Add(new { role = "user", content = toolResults });
        }

        return new TurnResult("Se alcanzó el límite de iteraciones de herramientas sin obtener respuesta final.", executedTools);
    }

    /// <summary>Ejecuta una herramienta vía el dispatcher y devuelve el resultado serializado.</summary>
    private async Task<string> ExecuteToolAsync(string name, JsonElement input, CancellationToken cancel)
    {
        try
        {
            var result = await _dispatcher.EnqueueAsync(name, input).ConfigureAwait(false);
            return JsonSerializer.Serialize(new { ok = true, result });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { ok = false, error = ex.Message });
        }
    }

    /// <summary>Convierte la respuesta cruda en un mensaje del rol assistant para la conversación.</summary>
    private static object BuildAssistantMessage(JsonElement response)
    {
        var contentJson = response.GetProperty("content").GetRawText();
        using var doc = JsonDocument.Parse(contentJson);
        var contentObj = JsonSerializer.Deserialize<object>(contentJson)!;
        return new { role = "assistant", content = contentObj };
    }

    /// <summary>Extrae el texto plano de los bloques de contenido (concatena los type=text).</summary>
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
