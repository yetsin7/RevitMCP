using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Convierte errores verbosos de CLIs en mensajes legibles para el chat.
/// Evita mostrar JSON completo cuando una suscripción agotó su cuota.
/// </summary>
public static class CliErrorFormatter
{
    /// <summary>Devuelve un mensaje corto y accionable para el usuario.</summary>
    public static string Format(string toolName, int exitCode, string stdout, string stderr)
    {
        var raw = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
        var readable = TryExtractJsonResult(raw);
        if (ContainsLimit(readable))
        {
            return $"{toolName} reportó límite de uso alcanzado. Cambia de modelo/proveedor desde el selector del chat o usa una API key.";
        }

        return $"{toolName} terminó con código {exitCode}: {readable}".Trim();
    }

    /// <summary>Extrae el campo result si el CLI devolvió JSON.</summary>
    private static string TryExtractJsonResult(string raw)
    {
        var trimmed = raw.Trim();
        if (string.IsNullOrEmpty(trimmed)) return "(sin detalles)";

        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.TryGetProperty("result", out var result))
            {
                return result.GetString() ?? trimmed;
            }
        }
        catch (JsonException)
        {
        }

        return trimmed;
    }

    /// <summary>Detecta mensajes conocidos de cuota/límite.</summary>
    private static bool ContainsLimit(string value) =>
        value.Contains("hit your limit", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("rate limit", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("quota", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("usage limit", StringComparison.OrdinalIgnoreCase);
}
