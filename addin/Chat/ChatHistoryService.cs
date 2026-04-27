using System.IO;
using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>Mensaje guardado en el historial (rol + texto).</summary>
public sealed record SavedChatMessage(string Role, string Text);

/// <summary>
/// Resumen de una sesión guardada, listo para bindear en el popup de historial.
/// </summary>
public sealed record ChatSessionSummary(
    string FilePath,
    string ProjectPath,
    DateTime StartedAt,
    string Preview,
    IReadOnlyList<SavedChatMessage> Messages)
{
    public string StartedAtDisplay =>
        StartedAt == DateTime.MinValue ? "—" : StartedAt.ToString("dd MMM yyyy  HH:mm");
}

/// <summary>
/// Guarda y recupera sesiones de chat organizadas por proyecto Revit.
/// Persiste en %AppData%\RevitAI\history\{clave_proyecto}\{timestamp}.json.
/// </summary>
public static class ChatHistoryService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private static string HistoryDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RevitAI", "history");

    /// <summary>
    /// Persiste los mensajes actuales como una nueva entrada de historial.
    /// No guarda si no hay mensajes de usuario o asistente.
    /// </summary>
    public static void SaveSession(string projectPath, IEnumerable<ChatMessage> messages)
    {
        var relevant = messages
            .Where(m => m.Role is ChatRole.User or ChatRole.Assistant)
            .ToList();

        if (relevant.Count == 0) return;

        var dir = Path.Combine(HistoryDir, SanitizeKey(projectPath));
        Directory.CreateDirectory(dir);

        var payload = new
        {
            projectPath,
            startedAt = DateTime.Now.ToString("o"),
            messages = relevant.Select(m => new { role = m.Role.ToString().ToLower(), text = m.Text })
        };

        File.WriteAllText(
            Path.Combine(dir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json"),
            JsonSerializer.Serialize(payload, JsonOpts));
    }

    /// <summary>
    /// Devuelve las sesiones guardadas para un proyecto, de más reciente a más antigua.
    /// Máximo 20 sesiones.
    /// </summary>
    public static IReadOnlyList<ChatSessionSummary> GetSessionSummaries(string projectPath)
    {
        var dir = Path.Combine(HistoryDir, SanitizeKey(projectPath));
        if (!Directory.Exists(dir)) return [];

        var result = new List<ChatSessionSummary>();
        foreach (var file in Directory.GetFiles(dir, "*.json")
                     .OrderByDescending(f => f).Take(20))
        {
            try
            {
                if (ParseFile(file) is { } s) result.Add(s);
            }
            catch { /* ignorar archivos corruptos */ }
        }
        return result;
    }

    private static ChatSessionSummary? ParseFile(string filePath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(filePath));
        var root = doc.RootElement;

        var projPath = root.TryGetProperty("projectPath", out var pp)
            ? pp.GetString() ?? string.Empty : string.Empty;

        var startedAt = root.TryGetProperty("startedAt", out var sa)
            && DateTime.TryParse(sa.GetString(), out var dt) ? dt : DateTime.MinValue;

        if (!root.TryGetProperty("messages", out var msgs)) return null;

        var messages = msgs.EnumerateArray()
            .Select(m => new SavedChatMessage(
                m.TryGetProperty("role", out var r) ? r.GetString() ?? "user" : "user",
                m.TryGetProperty("text", out var t) ? t.GetString() ?? string.Empty : string.Empty))
            .ToList();

        if (messages.Count == 0) return null;

        var firstUser = messages.FirstOrDefault(m => m.Role == "user")?.Text ?? string.Empty;
        var preview = firstUser.Length > 70 ? firstUser[..70] + "…" : firstUser;

        return new ChatSessionSummary(filePath, projPath, startedAt, preview, messages);
    }

    private static string SanitizeKey(string projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath)) return "_sin_proyecto";
        var invalid = Path.GetInvalidFileNameChars();
        var sanitized = new string(projectPath.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return sanitized.Length > 120 ? sanitized[^120..] : sanitized;
    }
}
