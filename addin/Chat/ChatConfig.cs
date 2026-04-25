using System.IO;
using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Modos de operación del chat:
/// <list type="bullet">
///   <item><c>cli</c> — usa el ejecutable de Claude Code (suscripción Pro/Max). No requiere API key.</item>
///   <item><c>api</c> — llama directamente la Anthropic API. Requiere ANTHROPIC_API_KEY válida.</item>
/// </list>
/// </summary>
public enum ChatMode
{
    Cli,
    Api
}

/// <summary>
/// Carga la configuración del chat. Fuentes en orden de prioridad:
/// 1) variable de entorno <c>ANTHROPIC_API_KEY</c>
/// 2) <c>%AppData%\RevitAI\config.json</c>
/// 3) defaults: modo CLI sin API key (suscripción Claude Code).
/// </summary>
public sealed class ChatConfig
{
    public ChatMode Mode { get; init; } = ChatMode.Cli;
    public string ApiKey { get; init; } = string.Empty;
    public string Model { get; init; } = "claude-sonnet-4-6";
    public int MaxTokens { get; init; } = 4096;

    /// <summary>Ruta al ejecutable claude.exe (solo aplica en modo Cli).</summary>
    public string ClaudeExePath { get; init; } = ResolveDefaultClaudeExe();

    /// <summary>
    /// True si la configuración es utilizable. En modo API requiere clave que
    /// empiece con <c>sk-ant-</c>; en modo CLI requiere que el ejecutable exista.
    /// </summary>
    public bool IsValid => Mode switch
    {
        ChatMode.Api => !string.IsNullOrWhiteSpace(ApiKey)
            && !ApiKey.Contains("PEGA_AQUI", StringComparison.OrdinalIgnoreCase)
            && ApiKey.StartsWith("sk-ant-", StringComparison.Ordinal),
        ChatMode.Cli => !string.IsNullOrWhiteSpace(ClaudeExePath) && File.Exists(ClaudeExePath),
        _ => false
    };

    /// <summary>Mensaje legible explicando por qué no es válida (para mostrar en UI).</summary>
    public string ValidationMessage => Mode switch
    {
        ChatMode.Api when string.IsNullOrWhiteSpace(ApiKey) => "Modo API: falta 'api_key' en config.json o variable de entorno ANTHROPIC_API_KEY.",
        ChatMode.Api when !ApiKey.StartsWith("sk-ant-") => "Modo API: 'api_key' no parece una clave válida de Anthropic (debe empezar con 'sk-ant-').",
        ChatMode.Cli when !File.Exists(ClaudeExePath) => $"Modo CLI: no encuentro claude.exe en {ClaudeExePath}. Ajusta 'claude_exe_path' en config.json.",
        _ => string.Empty
    };

    /// <summary>Carga la configuración desde las fuentes soportadas.</summary>
    public static ChatConfig Load()
    {
        var envKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        if (!string.IsNullOrWhiteSpace(envKey))
        {
            return new ChatConfig { Mode = ChatMode.Api, ApiKey = envKey };
        }

        var configPath = GetConfigFilePath();
        if (!File.Exists(configPath))
        {
            return new ChatConfig();
        }

        try
        {
            var json = File.ReadAllText(configPath);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var modeStr = root.TryGetProperty("mode", out var m) ? m.GetString() : null;
            var mode = string.Equals(modeStr, "api", StringComparison.OrdinalIgnoreCase) ? ChatMode.Api : ChatMode.Cli;

            return new ChatConfig
            {
                Mode = mode,
                ApiKey = root.TryGetProperty("api_key", out var k) ? k.GetString() ?? string.Empty : string.Empty,
                Model = root.TryGetProperty("model", out var mdl) ? mdl.GetString() ?? "claude-sonnet-4-6" : "claude-sonnet-4-6",
                MaxTokens = root.TryGetProperty("max_tokens", out var mt) ? mt.GetInt32() : 4096,
                ClaudeExePath = root.TryGetProperty("claude_exe_path", out var ce) ? ce.GetString() ?? ResolveDefaultClaudeExe() : ResolveDefaultClaudeExe()
            };
        }
        catch
        {
            return new ChatConfig();
        }
    }

    /// <summary>Devuelve la ruta del archivo de configuración del usuario.</summary>
    public static string GetConfigFilePath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "RevitAI", "config.json");
    }

    /// <summary>
    /// Localiza claude.exe en el path por defecto de Claude Code para Windows.
    /// Si el usuario lo instaló en otra ruta, debe configurarla en el JSON.
    /// </summary>
    private static string ResolveDefaultClaudeExe()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, ".local", "bin", "claude.exe");
    }
}
