using System.IO;
using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Carga la configuración del chat (API key y modelo) desde, en orden:
/// 1) variable de entorno <c>ANTHROPIC_API_KEY</c>
/// 2) archivo <c>%AppData%\MauCode\config.json</c>
/// </summary>
public sealed class ChatConfig
{
    public string ApiKey { get; init; } = string.Empty;
    public string Model { get; init; } = "claude-sonnet-4-6";
    public int MaxTokens { get; init; } = 4096;

    /// <summary>
    /// Verifica que haya una API key con forma plausible. Rechaza vacíos,
    /// el placeholder por defecto y cualquier valor que no parezca clave
    /// real de Anthropic (deben empezar con "sk-ant-").
    /// </summary>
    public bool IsValid =>
        !string.IsNullOrWhiteSpace(ApiKey)
        && !ApiKey.Contains("PEGA_AQUI", StringComparison.OrdinalIgnoreCase)
        && ApiKey.StartsWith("sk-ant-", StringComparison.Ordinal);

    /// <summary>Carga la configuración desde las fuentes soportadas.</summary>
    public static ChatConfig Load()
    {
        var envKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        if (!string.IsNullOrWhiteSpace(envKey))
        {
            return new ChatConfig { ApiKey = envKey };
        }

        var configPath = GetConfigFilePath();
        if (File.Exists(configPath))
        {
            try
            {
                var json = File.ReadAllText(configPath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                return new ChatConfig
                {
                    ApiKey = root.TryGetProperty("api_key", out var k) ? k.GetString() ?? string.Empty : string.Empty,
                    Model = root.TryGetProperty("model", out var m) ? m.GetString() ?? "claude-sonnet-4-6" : "claude-sonnet-4-6",
                    MaxTokens = root.TryGetProperty("max_tokens", out var mt) ? mt.GetInt32() : 4096
                };
            }
            catch
            {
                // Config corrupta: devolvemos vacía y el chat mostrará el mensaje de configuración.
            }
        }

        return new ChatConfig();
    }

    /// <summary>Devuelve la ruta del archivo de configuración del usuario.</summary>
    public static string GetConfigFilePath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "RevitAI", "config.json");
    }
}
