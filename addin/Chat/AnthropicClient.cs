using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Cliente HTTP minimalista para la Messages API de Anthropic. Solo
/// implementa lo necesario para el chat con tool use: enviar conversación
/// + tools, recibir bloques de contenido (text + tool_use).
/// </summary>
public sealed class AnthropicClient
{
    private const string Endpoint = "https://api.anthropic.com/v1/messages";
    private const string ApiVersion = "2023-06-01";

    private readonly HttpClient _http;
    private readonly ChatConfig _config;

    public AnthropicClient(ChatConfig config)
    {
        _config = config;
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        _http.DefaultRequestHeaders.Add("x-api-key", config.AnthropicApiKey);
        _http.DefaultRequestHeaders.Add("anthropic-version", ApiVersion);
    }

    /// <summary>
    /// Envía la conversación + las tools y devuelve la respuesta cruda
    /// (raw JSON) de Anthropic. Quien llama interpreta los content blocks.
    /// </summary>
    public async Task<JsonElement> SendAsync(
        string systemPrompt,
        IReadOnlyList<object> messages,
        JsonElement tools,
        CancellationToken cancel = default)
    {
        var payload = new
        {
            model = _config.Model,
            max_tokens = _config.MaxTokens,
            system = systemPrompt,
            messages,
            tools
        };

        var json = JsonSerializer.Serialize(payload);
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

        var response = await _http.SendAsync(request, cancel).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Anthropic API {(int)response.StatusCode}: {body}");
        }

        return JsonDocument.Parse(body).RootElement.Clone();
    }
}
