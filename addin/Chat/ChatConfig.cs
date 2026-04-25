using System.IO;
using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Proveedores disponibles para generar respuestas desde el panel.
/// </summary>
public enum ChatProvider
{
    ClaudeCli,
    Anthropic,
    OpenAiCodex,
    OpenAiApi
}

/// <summary>
/// Carga la configuración del chat. Fuentes en orden de prioridad:
/// config local, variables de entorno y credenciales de Codex cuando
/// contienen una API key usable.
/// </summary>
public sealed record class ChatConfig
{
    public ChatProvider Provider { get; init; } = ChatProvider.ClaudeCli;
    public string AnthropicApiKey { get; init; } = string.Empty;
    public string OpenAiApiKey { get; init; } = string.Empty;
    public CodexSessionInfo CodexSession { get; init; } = new();
    public string Model { get; init; } = "claude-sonnet-4-6";
    public int MaxTokens { get; init; } = 4096;

    /// <summary>Ruta al ejecutable claude.exe (solo aplica en modo Cli).</summary>
    public string ClaudeExePath { get; init; } = ResolveDefaultClaudeExe();

    /// <summary>Ruta al ejecutable codex/codex.cmd para usar la sesión OpenAI local.</summary>
    public string CodexExePath { get; init; } = ResolveDefaultCodexExe();

    /// <summary>
    /// True si la configuración es utilizable. En modo API requiere clave que
    /// empiece con <c>sk-ant-</c>; en modo CLI requiere que el ejecutable exista.
    /// </summary>
    public bool IsValid => Provider switch
    {
        ChatProvider.Anthropic => IsValidAnthropicKey(AnthropicApiKey),
        ChatProvider.OpenAiApi => IsValidOpenAiKey(OpenAiApiKey),
        ChatProvider.OpenAiCodex => !string.IsNullOrWhiteSpace(CodexExePath) && File.Exists(CodexExePath) && !CodexSession.HasBlockingIssue,
        ChatProvider.ClaudeCli => !string.IsNullOrWhiteSpace(ClaudeExePath) && File.Exists(ClaudeExePath),
        _ => false
    };

    /// <summary>Mensaje legible explicando por qué no es válida.</summary>
    public string ValidationMessage => Provider switch
    {
        ChatProvider.Anthropic when string.IsNullOrWhiteSpace(AnthropicApiKey) => "Falta la API key de Anthropic.",
        ChatProvider.Anthropic when !IsValidAnthropicKey(AnthropicApiKey) => "La API key de Anthropic debe empezar con 'sk-ant-'.",
        ChatProvider.OpenAiApi when string.IsNullOrWhiteSpace(OpenAiApiKey) => "Falta la API key de OpenAI.",
        ChatProvider.OpenAiApi when !IsValidOpenAiKey(OpenAiApiKey) => "La API key de OpenAI debe empezar con 'sk-'.",
        ChatProvider.OpenAiCodex when CodexSession.HasBlockingIssue => CodexSession.BlockingMessage,
        ChatProvider.OpenAiCodex when !File.Exists(CodexExePath) => $"No encuentro codex en {CodexExePath}. Ajusta 'codex_exe_path'.",
        ChatProvider.ClaudeCli when !File.Exists(ClaudeExePath) => $"No encuentro claude.exe en {ClaudeExePath}. Ajusta 'claude_exe_path'.",
        _ => string.Empty
    };

    /// <summary>Carga la configuración desde las fuentes soportadas.</summary>
    public static ChatConfig Load()
    {
        var config = LoadFromFile();
        return config with
        {
            AnthropicApiKey = FirstNonEmpty(config.AnthropicApiKey, Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")),
            OpenAiApiKey = FirstNonEmpty(
                config.OpenAiApiKey,
                Environment.GetEnvironmentVariable("OPENAI_API_KEY"),
                TryReadCodexOpenAiKey()),
            CodexSession = CodexSessionInfo.Load(config.CodexExePath)
        };
    }

    /// <summary>Guarda una copia persistente de la configuración del chat.</summary>
    public void Save()
    {
        var path = GetConfigFilePath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(new
        {
            provider = ProviderToString(Provider),
            mode = Provider == ChatProvider.ClaudeCli ? "cli" : "api",
            api_key = Provider == ChatProvider.Anthropic ? AnthropicApiKey : string.Empty,
            anthropic_api_key = AnthropicApiKey,
            openai_api_key = OpenAiApiKey,
            model = Model,
            max_tokens = MaxTokens,
            claude_exe_path = ClaudeExePath,
            codex_exe_path = CodexExePath
        }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    /// <summary>Crea una copia con proveedor y modelo nuevos.</summary>
    public ChatConfig WithSelection(ChatProvider provider, string model) => this with { Provider = provider, Model = model };

    /// <summary>Crea una copia con la API key actualizada para el proveedor indicado.</summary>
    public ChatConfig WithApiKey(ChatProvider provider, string apiKey) => provider switch
    {
        ChatProvider.Anthropic => this with { Provider = provider, AnthropicApiKey = apiKey },
        ChatProvider.OpenAiApi => this with { Provider = provider, OpenAiApiKey = apiKey },
        _ => this
    };

    /// <summary>Devuelve la ruta del archivo de configuración del usuario.</summary>
    public static string GetConfigFilePath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "RevitAI", "config.json");
    }

    /// <summary>Lee la configuración persistida sin aplicar overrides externos.</summary>
    private static ChatConfig LoadFromFile()
    {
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
            var providerStr = root.TryGetProperty("provider", out var p) ? p.GetString() : null;
            var provider = ParseProvider(providerStr, modeStr);

            return new ChatConfig
            {
                Provider = provider,
                AnthropicApiKey = ReadString(root, "anthropic_api_key", "api_key"),
                OpenAiApiKey = ReadString(root, "openai_api_key"),
                CodexSession = CodexSessionInfo.Load(root.TryGetProperty("codex_exe_path", out var cx0) ? cx0.GetString() ?? ResolveDefaultCodexExe() : ResolveDefaultCodexExe()),
                Model = root.TryGetProperty("model", out var mdl) ? mdl.GetString() ?? DefaultModel(provider) : DefaultModel(provider),
                MaxTokens = root.TryGetProperty("max_tokens", out var mt) ? mt.GetInt32() : 4096,
                ClaudeExePath = root.TryGetProperty("claude_exe_path", out var ce) ? ce.GetString() ?? ResolveDefaultClaudeExe() : ResolveDefaultClaudeExe(),
                CodexExePath = root.TryGetProperty("codex_exe_path", out var cx) ? cx.GetString() ?? ResolveDefaultCodexExe() : ResolveDefaultCodexExe()
            };
        }
        catch
        {
            return new ChatConfig();
        }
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

    /// <summary>Localiza codex.cmd en instalaciones comunes de Windows.</summary>
    private static string ResolveDefaultCodexExe()
    {
        var pathDirs = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var dir in pathDirs)
        {
            var candidate = Path.Combine(dir.Trim('"'), "codex.cmd");
            if (File.Exists(candidate)) return candidate;
            candidate = Path.Combine(dir.Trim('"'), "codex.exe");
            if (File.Exists(candidate)) return candidate;
        }
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(local, "Microsoft", "WinGet", "Packages", "OpenJS.NodeJS.22_Microsoft.Winget.Source_8wekyb3d8bbwe", "node-v22.22.0-win-x64", "codex.cmd");
    }

    /// <summary>Interpreta valores antiguos y nuevos del archivo JSON.</summary>
    private static ChatProvider ParseProvider(string? provider, string? legacyMode)
    {
        if (string.Equals(provider, "openai", StringComparison.OrdinalIgnoreCase)) return ChatProvider.OpenAiApi;
        if (string.Equals(provider, "openai_api", StringComparison.OrdinalIgnoreCase)) return ChatProvider.OpenAiApi;
        if (string.Equals(provider, "openai_codex", StringComparison.OrdinalIgnoreCase)) return ChatProvider.OpenAiCodex;
        if (string.Equals(provider, "anthropic", StringComparison.OrdinalIgnoreCase)) return ChatProvider.Anthropic;
        if (string.Equals(provider, "claude_cli", StringComparison.OrdinalIgnoreCase)) return ChatProvider.ClaudeCli;
        return string.Equals(legacyMode, "api", StringComparison.OrdinalIgnoreCase) ? ChatProvider.Anthropic : ChatProvider.ClaudeCli;
    }

    /// <summary>Serializa el proveedor con nombres estables para config.json.</summary>
    private static string ProviderToString(ChatProvider provider) => provider switch
    {
        ChatProvider.OpenAiApi => "openai_api",
        ChatProvider.OpenAiCodex => "openai_codex",
        ChatProvider.Anthropic => "anthropic",
        _ => "claude_cli"
    };

    /// <summary>Selecciona el modelo inicial adecuado para cada proveedor.</summary>
    private static string DefaultModel(ChatProvider provider) => provider switch
    {
        ChatProvider.OpenAiApi => "gpt-5",
        ChatProvider.OpenAiCodex => "session-default",
        ChatProvider.Anthropic => "claude-sonnet-4-6",
        _ => "claude-sonnet-4-6"
    };

    /// <summary>Lee la primera propiedad disponible desde un JsonElement.</summary>
    private static string ReadString(JsonElement root, params string[] names)
    {
        foreach (var name in names)
        {
            if (root.TryGetProperty(name, out var value))
            {
                return value.GetString() ?? string.Empty;
            }
        }
        return string.Empty;
    }

    /// <summary>Devuelve el primer texto no vacío de una lista de candidatos.</summary>
    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;

    /// <summary>Intenta leer una API key guardada por Codex sin exponer tokens OAuth.</summary>
    private static string TryReadCodexOpenAiKey()
    {
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex", "auth.json");
            if (!File.Exists(path)) return string.Empty;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return ReadString(doc.RootElement, "OPENAI_API_KEY");
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>Valida una key Anthropic con formato básico.</summary>
    private static bool IsValidAnthropicKey(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.StartsWith("sk-ant-", StringComparison.Ordinal);

    /// <summary>Valida una key OpenAI con formato básico.</summary>
    private static bool IsValidOpenAiKey(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.StartsWith("sk-", StringComparison.Ordinal);
}
