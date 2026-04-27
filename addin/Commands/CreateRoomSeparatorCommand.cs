using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea líneas separadoras de habitación en la planta del nivel indicado.
/// Las líneas separadoras permiten cerrar o dividir áreas sin necesidad de muros,
/// muy útil para definir habitaciones en plantas abiertas.
///
/// Parámetros:
///   level_name  (string, opcional) — nombre del nivel base (default: el más bajo).
///   lines       (array)           — [{start:{x,y}, end:{x,y}}] en mm.
/// </summary>
public sealed class CreateRoomSeparatorCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "create_room_separator";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        if (!arguments.TryGetProperty("lines", out var linesEl) ||
            linesEl.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("'lines' array is required: [{start:{x,y}, end:{x,y}}] in mm.");

        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var level = ResolveLevel(doc, levelName);

        // Buscar la vista de planta de planta para el nivel
        var floorPlanView = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewPlan))
            .Cast<ViewPlan>()
            .FirstOrDefault(v => !v.IsTemplate
                && v.ViewType == ViewType.FloorPlan
                && v.GenLevel?.Id == level.Id)
            ?? throw new InvalidOperationException($"No FloorPlan view found for level '{level.Name}'.");

        var origin     = new XYZ(0, 0, level.Elevation);
        var plane      = Plane.CreateByNormalAndOrigin(XYZ.BasisZ, origin);

        var createdIds = new List<long>();
        using var tx = new Transaction(doc, "MCP — Create Room Separators");
        tx.Start();

        var sketchPlane = SketchPlane.Create(doc, plane);

        foreach (var lineEl in linesEl.EnumerateArray())
        {
            var start = lineEl.GetProperty("start");
            var end   = lineEl.GetProperty("end");

            var p1 = new XYZ(start.GetProperty("x").GetDouble() / MmPerFoot,
                             start.GetProperty("y").GetDouble() / MmPerFoot,
                             level.Elevation);
            var p2 = new XYZ(end.GetProperty("x").GetDouble() / MmPerFoot,
                             end.GetProperty("y").GetDouble() / MmPerFoot,
                             level.Elevation);

            if (p1.DistanceTo(p2) < 1e-6) continue;

            var curveArray = new CurveArray();
            curveArray.Append(Line.CreateBound(p1, p2));

            var separators = doc.Create.NewRoomBoundaryLines(sketchPlane, curveArray, floorPlanView);
            foreach (ModelCurve sep in separators)
                createdIds.Add(sep.Id.Value);
        }

        tx.Commit();

        return new
        {
            status = "created",
            count  = createdIds.Count,
            ids    = createdIds,
            level  = level.Name
        };
    }

    private static Level ResolveLevel(Document doc, string? name)
    {
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToList();
        if (levels.Count == 0) throw new InvalidOperationException("No levels in document.");
        if (string.IsNullOrWhiteSpace(name)) return levels.OrderBy(l => l.Elevation).First();
        return levels.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{name}' not found.");
    }
}
