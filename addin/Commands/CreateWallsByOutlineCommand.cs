using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un conjunto de muros que forman un contorno poligonal cerrado.
/// Ideal para crear las paredes de un piso completo de una sola llamada.
/// Recorre los vértices y crea un muro entre cada par consecutivo.
///
/// Parámetros:
///   points         ([{x_mm,y_mm}]) — vértices del contorno (mínimo 3).
///   height_mm      (number)  — altura de los muros.
///   level_name     (string)  — nivel base.
///   wall_type_name (string, opcional) — nombre parcial del tipo de muro.
///   base_offset_mm (number, default 0) — desfase de la base.
///   close           (bool, default true) — cerrar el contorno (último vértice → primero).
/// </summary>
public sealed class CreateWallsByOutlineCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "create_walls_by_outline";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var levelName = arguments.GetProperty("level_name").GetString()
            ?? throw new ArgumentException("level_name is required.");
        double h  = arguments.GetProperty("height_mm").GetDouble() * MmToFt;
        double bo = arguments.TryGetProperty("base_offset_mm", out var bop) ? bop.GetDouble() * MmToFt : 0;
        bool close = !arguments.TryGetProperty("close", out var cp) || cp.GetBoolean();

        var level = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .FirstOrDefault(l => l.Name.Equals(levelName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{levelName}' not found.");

        string? typeName = arguments.TryGetProperty("wall_type_name", out var tnp) ? tnp.GetString() : null;
        var wallType = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>()
            .Where(wt => wt.Kind == WallKind.Basic)
            .FirstOrDefault(wt => typeName == null
                || wt.Name.Contains(typeName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("No basic wall type found.");

        var pts = arguments.GetProperty("points")
            .EnumerateArray()
            .Select(p => new XYZ(
                p.GetProperty("x_mm").GetDouble() * MmToFt,
                p.GetProperty("y_mm").GetDouble() * MmToFt,
                0))
            .ToList();

        if (pts.Count < 2)
            throw new ArgumentException("points must have at least 2 vertices.");

        var wallIds = new List<long>();
        using var tx = new Transaction(doc, "MCP — Create Walls by Outline");
        tx.Start();

        int count = close ? pts.Count : pts.Count - 1;
        for (int i = 0; i < count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            if (a.IsAlmostEqualTo(b)) continue;

            var line = Line.CreateBound(a, b);
            var wall = Wall.Create(doc, line, wallType.Id, level.Id, h, bo, false, false);
            wallIds.Add(wall.Id.Value);
        }

        tx.Commit();

        return new
        {
            status     = "created",
            wall_count = wallIds.Count,
            wall_ids   = wallIds,
            wall_type  = wallType.Name,
            level      = level.Name,
            height_mm  = arguments.GetProperty("height_mm").GetDouble()
        };
    }
}
