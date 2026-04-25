using System.Text.RegularExpressions;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Suaviza respuestas del modelo para que la UI no muestre notación rara
/// como comillas innecesarias, claves técnicas o labels poco naturales.
/// </summary>
public static partial class MessageTextFormatter
{
    /// <summary>Normaliza texto técnico del modelo antes de mostrarlo.</summary>
    public static string Format(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;

        var formatted = text.Trim();
        formatted = IdListRegex().Replace(formatted, "$1");
        formatted = formatted.Replace("view_id:", "ID vista:");
        formatted = formatted.Replace("element_id:", "ID elemento:");
        formatted = formatted.Replace("dimension_id:", "ID cota:");
        formatted = formatted.Replace("IDs detectados:", "Elementos detectados:");
        formatted = formatted.Replace("IDs solicitados", "elementos solicitados");
        formatted = formatted.Replace("vista activa '", "vista activa ");
        formatted = formatted.Replace("' (ID vista:", " (ID vista:");
        formatted = formatted.Replace("' (", " (");
        formatted = formatted.Replace("Revit eliminó '", "Revit eliminó ");
        formatted = formatted.Replace("' elementos", " elementos");
        return formatted;
    }

    /// <summary>Quita comillas sueltas alrededor de números dentro de listas.</summary>
    [GeneratedRegex("'(\\d+)'")]
    private static partial Regex IdListRegex();
}
