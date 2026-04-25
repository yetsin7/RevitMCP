using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Cliente HTTP mínimo para la Responses API de OpenAI. Envía payloads
/// crudos para mantener el add-in liviano y sin SDK adicional.
/// </summary>
public sealed class OpenAiClient
{
    private const string Endpoint = "https://api.openai.com/v1/responses";

    private readonly HttpClient _http;
    private readonly ChatConfig _config;

    public OpenAiClient(ChatConfig config)
    {
        _config = config;
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", config.OpenAiApiKey);
    }

    /// <summary>Envía una vuelta a OpenAI y devuelve el JSON crudo clonado.</summary>
    public async Task<JsonElement> SendAsync(object input, JsonElement tools, string? previousResponseId, CancellationToken cancel)
    {
        var payload = new Dictionary<string, object?>
        {
            ["model"] = _config.Model,
            ["instructions"] = SystemPrompts.Api,
            ["input"] = input,
            ["tools"] = ConvertToolsForOpenAi(tools),
            ["parallel_tool_calls"] = false
        };

        if (!string.IsNullOrWhiteSpace(previousResponseId))
        {
            payload["previous_response_id"] = previousResponseId;
        }

        var json = JsonSerializer.Serialize(payload);
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

        var response = await _http.SendAsync(request, cancel).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"OpenAI API {(int)response.StatusCode}: {body}");
        }

        return JsonDocument.Parse(body).RootElement.Clone();
    }

    /// <summary>Convierte tools estilo Anthropic a function tools estilo OpenAI.</summary>
    private static object[] ConvertToolsForOpenAi(JsonElement tools)
    {
        var converted = new List<object>();
        foreach (var tool in tools.EnumerateArray())
        {
            converted.Add(new
            {
                type = "function",
                name = tool.GetProperty("name").GetString(),
                description = tool.GetProperty("description").GetString(),
                parameters = tool.GetProperty("input_schema")
            });
        }
        return converted.ToArray();
    }
}
