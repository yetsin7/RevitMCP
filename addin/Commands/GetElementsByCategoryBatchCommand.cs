using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Recupera elementos de múltiples categorías en una sola llamada,
/// con soporte para filtrado por nivel y vista. Útil para obtener
/// un resumen del modelo en un solo round-trip.
///
/// Parámetros:
///   categories (string[]) — lista de categorías: "Walls","Doors","Windows","Rooms","Floors","Columns","Stairs","Furniture","Roofs","Ceilings","Beams"
///   view_id    (int, opcional) — filtrar por vista
///   level_name (string, opcional) — filtrar por nombre de nivel
///   include_type_info (bool, default false) — incluir nombre de familia y tipo
/// </summary>
public sealed class GetElementsByCategoryBatchCommand : IRevitCommand
{
    public string Name => "get_elements_batch";

    private static readonly Dictionary<string, BuiltInCategory> CategoryMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Walls"]      = BuiltInCategory.OST_Walls,
            ["Doors"]      = BuiltInCategory.OST_Doors,
            ["Windows"]    = BuiltInCategory.OST_Windows,
            ["Rooms"]      = BuiltInCategory.OST_Rooms,
            ["Floors"]     = BuiltInCategory.OST_Floors,
            ["Columns"]    = BuiltInCategory.OST_Columns,
            ["Stairs"]     = BuiltInCategory.OST_Stairs,
            ["Furniture"]  = BuiltInCategory.OST_Furniture,
            ["Roofs"]      = BuiltInCategory.OST_Roofs,
            ["Ceilings"]   = BuiltInCategory.OST_Ceilings,
            ["Beams"]      = BuiltInCategory.OST_StructuralFraming,
            ["Railing"]    = BuiltInCategory.OST_StairsRailing,
            ["Grids"]      = BuiltInCategory.OST_Grids,
            ["Levels"]     = BuiltInCategory.OST_Levels,
        };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var catNames = arguments.GetProperty("categories")
            .EnumerateArray().Select(e => e.GetString() ?? "").ToList();

        bool includeType = arguments.TryGetProperty("include_type_info", out var itp) && itp.GetBoolean();

        string? levelFilter = arguments.TryGetProperty("level_name", out var lvp) ? lvp.GetString() : null;
        ElementId? viewId = arguments.TryGetProperty("view_id", out var vidp)
            ? new ElementId(vidp.GetInt64()) : null;

        var result = new Dictionary<string, object>();

        foreach (var catName in catNames)
        {
            if (!CategoryMap.TryGetValue(catName, out var bic)) continue;

            FilteredElementCollector col = viewId != null
                ? new FilteredElementCollector(doc, viewId)
                : new FilteredElementCollector(doc);

            var elems = col
                .OfCategory(bic)
                .WhereElementIsNotElementType()
                .ToElements()
                .Where(e =>
                {
                    if (levelFilter == null) return true;
                    var lvlId = e.LevelId;
                    if (lvlId == null || lvlId == ElementId.InvalidElementId) return false;
                    var lvl = doc.GetElement(lvlId) as Level;
                    return lvl != null && string.Equals(lvl.Name, levelFilter, StringComparison.OrdinalIgnoreCase);
                })
                .Select(e =>
                {
                    var obj = new Dictionary<string, object>
                    {
                        ["id"]   = e.Id.Value,
                        ["name"] = e.Name
                    };
                    if (includeType)
                    {
                        var type = doc.GetElement(e.GetTypeId());
                        obj["family_and_type"] = type?.Name ?? "";
                    }
                    return obj;
                })
                .ToList();

            result[catName] = new { count = elems.Count, elements = elems };
        }

        return new { status = "ok", results = result };
    }
}
