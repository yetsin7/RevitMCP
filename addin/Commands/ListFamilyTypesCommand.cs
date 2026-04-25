using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista los tipos de familia (FamilySymbol) cargados en el proyecto.
/// Acepta filtro opcional por nombre de categoría (ej. "Doors", "Walls").
/// </summary>
public sealed class ListFamilyTypesCommand : IRevitCommand
{
    public string Name => "list_family_types";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var categoryFilter = arguments.TryGetProperty("category", out var cat) ? cat.GetString() : null;

        var symbols = new FilteredElementCollector(doc)
            .OfClass(typeof(FamilySymbol))
            .Cast<FamilySymbol>()
            .Where(fs => string.IsNullOrEmpty(categoryFilter)
                || string.Equals(fs.Category?.Name, categoryFilter, StringComparison.OrdinalIgnoreCase))
            .Select(fs => new
            {
                id = fs.Id.Value,
                family = fs.Family.Name,
                type = fs.Name,
                category = fs.Category?.Name,
                is_active = fs.IsActive
            })
            .OrderBy(x => x.category)
            .ThenBy(x => x.family)
            .ThenBy(x => x.type)
            .ToList<object>();

        return new { count = symbols.Count, family_types = symbols };
    }
}
