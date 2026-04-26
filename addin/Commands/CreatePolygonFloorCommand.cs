using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un suelo/losa con forma poligonal arbitraria (L, T, U, etc.).
/// Más flexible que create_floor que solo acepta rectángulos.
///
/// Parámetros:
///   points         ([{x_mm,y_mm}]) — vértices del polígono (mínimo 3).
///   level_name     (string)  — nivel base.
///   floor_type_name (string, opcional) — nombre parcial del tipo de suelo.
///   height_offset_mm (number, default 0) — desfase vertical en mm.
///   structural     (bool, default false) — marcar como suelo estructural.
/// </summary>
public sealed class CreatePolygonFloorCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "create_polygon_floor";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var levelName = arguments.GetProperty("level_name").GetString()
            ?? throw new ArgumentException("level_name is required.");

        var level = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .FirstOrDefault(l => l.Name.Equals(levelName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{levelName}' not found.");

        var pts = arguments.GetProperty("points")
            .EnumerateArray()
            .Select(p => new XYZ(
                p.GetProperty("x_mm").GetDouble() * MmToFt,
                p.GetProperty("y_mm").GetDouble() * MmToFt,
                0))
            .ToList();

        if (pts.Count < 3)
            throw new ArgumentException("points must have at least 3 vertices.");

        string? typeName = arguments.TryGetProperty("floor_type_name", out var ftp) ? ftp.GetString() : null;
        bool structural  = arguments.TryGetProperty("structural", out var sp) && sp.GetBoolean();
        double offset    = arguments.TryGetProperty("height_offset_mm", out var op) ? op.GetDouble() * MmToFt : 0;

        var floorType = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>()
            .FirstOrDefault(ft => typeName == null
                || ft.Name.Contains(typeName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("No FloorType found.");

        var profile = new CurveLoop();
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            if (!a.IsAlmostEqualTo(b))
                profile.Append(Line.CreateBound(a, b));
        }

        Floor floor;
        using var tx = new Transaction(doc, "MCP — Create Polygon Floor");
        tx.Start();
        floor = Floor.Create(doc, new List<CurveLoop> { profile }, floorType.Id, level.Id);
        if (offset != 0)
            floor.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM)?.Set(offset);
        if (structural)
            floor.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL)?.Set(1);
        tx.Commit();

        return new
        {
            status      = "created",
            floor_id    = floor.Id.Value,
            floor_type  = floorType.Name,
            level       = level.Name,
            vertex_count = pts.Count
        };
    }
}
