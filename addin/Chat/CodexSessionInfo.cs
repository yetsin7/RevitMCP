using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Resume el estado real de la sesión local de Codex para decidir si el panel
/// puede usarla o debe mostrar una advertencia más clara.
/// </summary>
public sealed record CodexSessionInfo
{
    public string AuthMode { get; init; } = "unknown";
    public string OpenAiApiKey { get; init; } = string.Empty;
    public string CliVersion { get; init; } = string.Empty;

    public bool HasApiKey => !string.IsNullOrWhiteSpace(OpenAiApiKey);
    public bool UsesChatGptSession => string.Equals(AuthMode, "chatgpt", StringComparison.OrdinalIgnoreCase);
    public bool SupportsSessionDefault => !UsesChatGptSession;

    /// <summary>
    /// Señala el caso detectado en esta laptop: login ChatGPT Plus sin API key y
    /// CLI viejo, que hoy provoca errores 400 al intentar usar modelos OpenAI.
    /// </summary>
    public bool HasBlockingIssue => UsesChatGptSession && !HasApiKey && IsKnownIncompatibleCli(CliVersion);

    public string BlockingMessage => HasBlockingIssue
        ? $"La sesión local de Codex está en modo ChatGPT y usa codex-cli {CliVersion}. Ese CLI no está pudiendo usar la suscripción desde el add-in. Actualiza Codex en la laptop o usa OpenAI API con una key."
        : string.Empty;

    /// <summary>Lee auth.json y la versión del ejecutable configurado.</summary>
    public static CodexSessionInfo Load(string codexExePath)
    {
        var authPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex", "auth.json");
        var info = new CodexSessionInfo
        {
            CliVersion = TryReadCliVersion(codexExePath)
        };

        try
        {
            if (!File.Exists(authPath)) return info;

            using var doc = JsonDocument.Parse(File.ReadAllText(authPath));
            var root = doc.RootElement;
            return info with
            {
                AuthMode = ReadString(root, "auth_mode"),
                OpenAiApiKey = ReadString(root, "OPENAI_API_KEY")
            };
        }
        catch
        {
            return info;
        }
    }

    /// <summary>Obtiene la versión visible del CLI configurado.</summary>
    private static string TryReadCliVersion(string codexExePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(codexExePath) || !File.Exists(codexExePath)) return string.Empty;

            var psi = new ProcessStartInfo(codexExePath)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("--version");

            using var process = Process.Start(psi);
            if (process is null) return string.Empty;
            var stdout = process.StandardOutput.ReadToEnd();
            process.WaitForExit(3000);
            return stdout.Trim().Replace("codex-cli", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Marca como incompatible la serie que ya verificamos localmente.
    /// </summary>
    private static bool IsKnownIncompatibleCli(string version) =>
        version.StartsWith("0.118.", StringComparison.OrdinalIgnoreCase);

    private static string ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;
}
