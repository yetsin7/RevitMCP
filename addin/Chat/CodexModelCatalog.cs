using System.IO;
using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Lee los modelos visibles de la sesion local de Codex para no inventar
/// listas fijas que no coincidan con la cuenta OAuth real del usuario.
/// </summary>
public static class CodexModelCatalog
{
    private static readonly string[] FallbackModels =
    [
        "session-default",
        "gpt-5.5",
        "gpt-5.4",
        "gpt-5.4-mini",
        "gpt-5.3-codex",
        "gpt-5.2"
    ];

    /// <summary>
    /// Devuelve los modelos visibles en el selector de Codex a partir del
    /// cache local de la sesion. Si el cache falla, usa una lista segura.
    /// </summary>
    public static IReadOnlyList<string> GetVisibleModels(CodexSessionInfo? session = null)
    {
        try
        {
            var path = GetModelsCachePath();
            if (!File.Exists(path)) return BuildFallback(session);

            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("models", out var models) ||
                models.ValueKind != JsonValueKind.Array)
            {
                return BuildFallback(session);
            }

            var slugs = new List<string>();
            if (session?.SupportsSessionDefault != false) slugs.Add("session-default");
            foreach (var item in models.EnumerateArray())
            {
                if (!IsVisible(item)) continue;
                var slug = ReadString(item, "slug");
                if (string.IsNullOrWhiteSpace(slug)) continue;
                if (!slugs.Contains(slug, StringComparer.OrdinalIgnoreCase))
                {
                    slugs.Add(slug);
                }
            }

            return slugs.Count > 0 ? slugs : BuildFallback(session);
        }
        catch
        {
            return BuildFallback(session);
        }
    }

    /// <summary>Ubica el archivo cacheado por Codex en el perfil del usuario.</summary>
    private static string GetModelsCachePath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".codex", "models_cache.json");
    }

    /// <summary>
    /// Considera visibles solo los modelos expuestos en la lista oficial del
    /// cliente para evitar opciones internas o experimentales.
    /// </summary>
    private static bool IsVisible(JsonElement item) =>
        string.Equals(ReadString(item, "visibility"), "list", StringComparison.OrdinalIgnoreCase);

    /// <summary>Lee una propiedad string sin lanzar excepciones por nulls.</summary>
    private static string ReadString(JsonElement item, string propertyName) =>
        item.TryGetProperty(propertyName, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    /// <summary>Quita session-default cuando la sesion local no puede usarlo.</summary>
    private static IReadOnlyList<string> BuildFallback(CodexSessionInfo? session) =>
        session?.SupportsSessionDefault == false
            ? FallbackModels.Where(x => !string.Equals(x, "session-default", StringComparison.OrdinalIgnoreCase)).ToArray()
            : FallbackModels;
}
