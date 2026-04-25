using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve elementos visibles de la vista activa para que la IA pueda
/// actuar sobre "la pantalla actual" sin depender solo de la selección.
/// Permite filtrar por categoría y limitar resultados para evitar
/// respuestas enormes cuando la vista tiene muchos elementos.
/// </summary>
public sealed class GetActiveViewElementsCommand : IRevitCommand
{
    public string Name => "get_active_view_elements";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;
        var view = uiDoc.ActiveView ?? throw new InvalidOperationException("No active view.");

        var category = arguments.TryGetProperty("category", out var c)
            ? c.GetString() ?? string.Empty
            : string.Empty;
        var limit = arguments.TryGetProperty("limit", out var l)
            ? Math.Max(1, l.GetInt32())
            : 200;

        var collector = new FilteredElementCollector(doc, view.Id)
            .WhereElementIsNotElementType();

        var filtered = string.IsNullOrWhiteSpace(category)
            ? collector
            : collector.Where(e => MatchesCategory(e, category));

        var elements = filtered
            .Take(limit)
            .Select(e => new
            {
                id = e.Id.Value,
                label = ElementSummaryBuilder.BuildLabel(doc, e),
                name = e.Name,
                category = e.Category?.Name,
                type_name = e.GetTypeId() != ElementId.InvalidElementId ? doc.GetElement(e.GetTypeId())?.Name : null
            })
            .ToList<object>();

        return new
        {
            view_id = view.Id.Value,
            view_name = view.Name,
            category_filter = category,
            count = elements.Count,
            elements
        };
    }

    /// <summary>
    /// Acepta nombres en inglés/español y varios alias comunes para que el
    /// modelo no dependa del texto exacto de la categoría de Revit.
    /// </summary>
    private static bool MatchesCategory(Element element, string requestedCategory)
    {
        var normalized = requestedCategory.Trim().ToLowerInvariant();
        var categoryName = element.Category?.Name?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(categoryName)) return false;
        if (categoryName.Contains(normalized, StringComparison.OrdinalIgnoreCase)) return true;

        return normalized switch
        {
            "dimension" or "dimensions" or "cota" or "cotas" =>
                categoryName.Contains("dimension", StringComparison.OrdinalIgnoreCase) ||
                categoryName.Contains("cota", StringComparison.OrdinalIgnoreCase),
            "text" or "texto" or "text note" or "text notes" or "nota" or "notas" =>
                categoryName.Contains("text", StringComparison.OrdinalIgnoreCase) ||
                categoryName.Contains("texto", StringComparison.OrdinalIgnoreCase) ||
                categoryName.Contains("note", StringComparison.OrdinalIgnoreCase),
            "tag" or "tags" or "etiqueta" or "etiquetas" =>
                categoryName.Contains("tag", StringComparison.OrdinalIgnoreCase) ||
                categoryName.Contains("etiqueta", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}
