using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Cuenta los elementos por categoría. Si se da una lista en
/// <c>categories</c>, cuenta solo esas; si no, cuenta todas las
/// categorías visibles del modelo. Útil para tablas de cantidades
/// rápidas y para que la IA verifique qué hay en el modelo.
/// </summary>
public sealed class CountElementsByCategoryCommand : IRevitCommand
{
    public string Name => "count_elements_by_category";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        HashSet<string>? whitelist = null;
        if (arguments.TryGetProperty("categories", out var cats) && cats.ValueKind == JsonValueKind.Array)
        {
            whitelist = new HashSet<string>(
                cats.EnumerateArray().Select(c => c.GetString() ?? string.Empty),
                StringComparer.OrdinalIgnoreCase);
        }

        var groups = new FilteredElementCollector(doc)
            .WhereElementIsNotElementType()
            .Where(e => e.Category is not null
                && (whitelist is null || whitelist.Contains(e.Category.Name)))
            .GroupBy(e => e.Category!.Name)
            .Select(g => new { category = g.Key, count = g.Count() })
            .OrderByDescending(g => g.count)
            .ToList<object>();

        return new
        {
            total_categories = groups.Count,
            total_elements = groups.Sum(g => ((dynamic)g).count),
            counts = groups
        };
    }
}
