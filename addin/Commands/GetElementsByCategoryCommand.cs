using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve todos los elementos de una categoría dada en el documento
/// activo. Acepta el nombre de categoría tal como aparece en Revit
/// (ej. "Walls", "Doors", "Windows", "Floors", "Rooms").
/// </summary>
public sealed class GetElementsByCategoryCommand : IRevitCommand
{
    public string Name => "get_elements_by_category";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var categoryName = arguments.GetProperty("category").GetString()
            ?? throw new ArgumentException("Argument 'category' is required.");
        var includeTypes = arguments.TryGetProperty("include_types", out var it) && it.GetBoolean();

        var collector = new FilteredElementCollector(doc);
        if (!includeTypes)
        {
            collector = collector.WhereElementIsNotElementType();
        }

        var elements = collector
            .Where(e => string.Equals(e.Category?.Name, categoryName, StringComparison.OrdinalIgnoreCase))
            .Select(e => new
            {
                id = e.Id.Value,
                name = e.Name,
                type_name = e.GetTypeId() != ElementId.InvalidElementId ? doc.GetElement(e.GetTypeId())?.Name : null
            })
            .ToList<object>();

        return new
        {
            category = categoryName,
            count = elements.Count,
            elements
        };
    }
}
