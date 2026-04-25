using Autodesk.Revit.DB;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Construye etiquetas legibles para que la IA no tenga que mostrar solo
/// IDs crudos. Cuando se trata de cotas intenta exponer su valor visible
/// o sus segmentos; para el resto resume categoría y nombre.
/// </summary>
internal static class ElementSummaryBuilder
{
    /// <summary>Devuelve una descripción corta y amigable del elemento.</summary>
    public static string BuildLabel(Document doc, Element? element)
    {
        if (element is null) return "Elemento desconocido";
        if (element is Dimension dimension) return BuildDimensionLabel(dimension);

        var category = element.Category?.Name ?? "Elemento";
        var name = string.IsNullOrWhiteSpace(element.Name) ? null : element.Name.Trim();
        return name is null || string.Equals(name, category, StringComparison.OrdinalIgnoreCase)
            ? category
            : $"{category}: {name}";
    }

    /// <summary>Extrae el texto visible de una cota o de sus segmentos.</summary>
    private static string BuildDimensionLabel(Dimension dimension)
    {
        var parts = new List<string>();
        TryAdd(parts, dimension.ValueString);

        try
        {
            if (dimension.NumberOfSegments > 0)
            {
                foreach (DimensionSegment segment in dimension.Segments)
                {
                    TryAdd(parts, segment.ValueString);
                }
            }
        }
        catch
        {
            // Algunas cotas no exponen segmentos según el tipo; no pasa nada.
        }

        var joined = parts.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return joined.Length == 0 ? "Cota" : $"Cota {string.Join(" + ", joined)}";
    }

    /// <summary>Agrega texto solo si viene limpio y con contenido real.</summary>
    private static void TryAdd(List<string> parts, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        var cleaned = value.Trim();
        if (cleaned.Length == 0) return;
        parts.Add(cleaned);
    }
}
