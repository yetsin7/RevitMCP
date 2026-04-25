using System.Text.Json;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Orquesta tool calling con OpenAI Responses API usando las mismas
/// meta-tools que Anthropic: search_tools y execute_tool.
/// </summary>
public sealed class OpenAiChatOrchestrator : IChatBackend
{
    private const int MaxToolIterations = 12;

    private readonly OpenAiClient _client;
    private readonly CommandDispatcher _dispatcher;
    private readonly ToolCatalog _catalog;
    private string? _previousResponseId;

    public OpenAiChatOrchestrator(OpenAiClient client, CommandDispatcher dispatcher, ToolCatalog catalog)
    {
        _client = client;
        _dispatcher = dispatcher;
        _catalog = catalog;
    }

    /// <summary>Olvida el response_id previo para comenzar otra conversación.</summary>
    public void Reset() => _previousResponseId = null;

    /// <summary>Envía el turno, ejecuta function calls y devuelve la respuesta final.</summary>
    public async Task<TurnResult> SendAsync(
        string userMessage,
        IReadOnlyList<ChatAttachment>? attachments = null,
        CancellationToken cancel = default)
    {
        object nextInput = AttachmentPromptBuilder.Build(userMessage, attachments);
        var toolsJson = ToolDefinitions.BuildJsonArray();
        var executedTools = new List<string>();

        for (var iter = 0; iter < MaxToolIterations; iter++)
        {
            var response = await _client.SendAsync(nextInput, toolsJson, _previousResponseId, cancel).ConfigureAwait(false);
            _previousResponseId = response.GetProperty("id").GetString();

            var calls = ExtractFunctionCalls(response).ToList();
            if (calls.Count == 0)
            {
                return new TurnResult(ExtractOutputText(response), executedTools);
            }

            var outputs = new List<object>();
            foreach (var call in calls)
            {
                executedTools.Add(call.Name);
                var result = await HandleToolAsync(call.Name, call.Arguments, cancel).ConfigureAwait(false);
                outputs.Add(new { type = "function_call_output", call_id = call.CallId, output = result });
            }
            nextInput = outputs;
        }

        return new TurnResult("Se alcanzó el límite de iteraciones sin obtener respuesta final.", executedTools);
    }

    /// <summary>Extrae function_call items desde response.output.</summary>
    private static IEnumerable<OpenAiFunctionCall> ExtractFunctionCalls(JsonElement response)
    {
        if (!response.TryGetProperty("output", out var output)) yield break;
        foreach (var item in output.EnumerateArray())
        {
            if (item.TryGetProperty("type", out var type) && type.GetString() == "function_call")
            {
                yield return new OpenAiFunctionCall(
                    item.GetProperty("call_id").GetString() ?? string.Empty,
                    item.GetProperty("name").GetString() ?? string.Empty,
                    item.GetProperty("arguments").GetString() ?? "{}");
            }
        }
    }

    /// <summary>Extrae texto visible desde response.output.</summary>
    private static string ExtractOutputText(JsonElement response)
    {
        if (response.TryGetProperty("output_text", out var outputText))
        {
            return outputText.GetString() ?? string.Empty;
        }

        var parts = new List<string>();
        if (!response.TryGetProperty("output", out var output)) return string.Empty;
        foreach (var item in output.EnumerateArray())
        {
            if (!item.TryGetProperty("content", out var content)) continue;
            foreach (var block in content.EnumerateArray())
            {
                if (block.TryGetProperty("text", out var text))
                {
                    parts.Add(text.GetString() ?? string.Empty);
                }
            }
        }
        return string.Join(Environment.NewLine, parts).Trim();
    }

    /// <summary>Despacha una meta-tool local.</summary>
    private async Task<string> HandleToolAsync(string name, string argumentsJson, CancellationToken cancel)
    {
        try
        {
            using var doc = JsonDocument.Parse(argumentsJson);
            return name switch
            {
                "search_tools" => HandleSearch(doc.RootElement),
                "execute_tool" => await HandleExecuteAsync(doc.RootElement, cancel).ConfigureAwait(false),
                _ => JsonSerializer.Serialize(new { ok = false, error = $"Unknown meta-tool: {name}." })
            };
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { ok = false, error = ex.Message });
        }
    }

    /// <summary>Busca herramientas en el catálogo local sin tocar Revit.</summary>
    private string HandleSearch(JsonElement input)
    {
        var query = input.TryGetProperty("query", out var q) ? q.GetString() ?? string.Empty : string.Empty;
        var maxResults = input.TryGetProperty("max_results", out var m) ? m.GetInt32() : 5;
        var results = _catalog.Search(query, maxResults).Select(t => new
        {
            name = t.Name,
            description = t.Description,
            category = t.Category,
            risk = t.Risk,
            input_schema = t.InputSchema
        });
        return JsonSerializer.Serialize(new { ok = true, tools = results });
    }

    /// <summary>Ejecuta una herramienta real de Revit vía dispatcher.</summary>
    private async Task<string> HandleExecuteAsync(JsonElement input, CancellationToken cancel)
    {
        var name = input.GetProperty("name").GetString() ?? throw new ArgumentException("Argument 'name' is required.");
        var args = input.TryGetProperty("args", out var a) ? a : default;
        if (_catalog.GetByName(name) is null)
        {
            return JsonSerializer.Serialize(new { ok = false, error = $"Tool '{name}' not in catalog. Use search_tools first." });
        }

        var result = await _dispatcher.EnqueueAsync(name, args).ConfigureAwait(false);
        return JsonSerializer.Serialize(new { ok = true, result });
    }
}

/// <summary>Function call pendiente devuelto por OpenAI.</summary>
internal sealed record OpenAiFunctionCall(string CallId, string Name, string Arguments);
