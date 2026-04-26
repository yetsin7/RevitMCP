using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista los tipos de familia de sistema disponibles en el proyecto:
/// muros (WallType), suelos (FloorType), techos (CeilingType) y
/// cubiertas (RoofType). Útil antes de usar change_element_type.
/// category puede ser "walls","floors","ceilings","roofs" o vacío para todos.
/// </summary>
public sealed class ListSystemTypesCommand : IRevitCommand
{
    public string Name => "list_system_types";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var filter = arguments.TryGetProperty("category", out var c) ? c.GetString()?.ToLowerInvariant() : null;

        var result = new Dictionary<string, object>();

        if (filter is null || filter == "walls")
        {
            result["walls"] = new FilteredElementCollector(doc)
                .OfClass(typeof(WallType))
                .Cast<WallType>()
                .Select(t => new { id = t.Id.Value, name = t.Name, kind = t.Kind.ToString() })
                .OrderBy(t => t.name)
                .ToList<object>();
        }

        if (filter is null || filter == "floors")
        {
            result["floors"] = new FilteredElementCollector(doc)
                .OfClass(typeof(FloorType))
                .Cast<FloorType>()
                .Select(t => new { id = t.Id.Value, name = t.Name })
                .OrderBy(t => t.name)
                .ToList<object>();
        }

        if (filter is null || filter == "ceilings")
        {
            result["ceilings"] = new FilteredElementCollector(doc)
                .OfClass(typeof(CeilingType))
                .Cast<CeilingType>()
                .Select(t => new { id = t.Id.Value, name = t.Name })
                .OrderBy(t => t.name)
                .ToList<object>();
        }

        if (filter is null || filter == "roofs")
        {
            result["roofs"] = new FilteredElementCollector(doc)
                .OfClass(typeof(RoofType))
                .Cast<RoofType>()
                .Select(t => new { id = t.Id.Value, name = t.Name })
                .OrderBy(t => t.name)
                .ToList<object>();
        }

        return result;
    }
}
