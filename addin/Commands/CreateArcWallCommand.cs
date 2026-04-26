using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un muro curvo (arco) definido por tres puntos: inicio, punto medio y fin.
/// Útil para paredes curvas, salas redondas, escaleras de caracol, etc.
///
/// Parámetros:
///   start_x_mm, start_y_mm (number) — punto inicial del arco.
///   mid_x_mm,   mid_y_mm   (number) — punto intermedio (sobre el arco).
///   end_x_mm,   end_y_mm   (number) — punto final del arco.
///   height_mm   (number)   — altura del muro.
///   level_name  (string, opcional) — nivel base.
///   wall_type_name (string, opcional) — nombre parcial del tipo de muro.
///   base_offset_mm (number, default 0) — desfase de la base.
/// </summary>
public sealed class CreateArcWallCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "create_arc_wall";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        double sx = arguments.GetProperty("start_x_mm").GetDouble() * MmToFt;
        double sy = arguments.GetProperty("start_y_mm").GetDouble() * MmToFt;
        double mx = arguments.GetProperty("mid_x_mm").GetDouble()   * MmToFt;
        double my = arguments.GetProperty("mid_y_mm").GetDouble()   * MmToFt;
        double ex = arguments.GetProperty("end_x_mm").GetDouble()   * MmToFt;
        double ey = arguments.GetProperty("end_y_mm").GetDouble()   * MmToFt;
        double h  = arguments.GetProperty("height_mm").GetDouble()  * MmToFt;
        double bo = arguments.TryGetProperty("base_offset_mm", out var bop) ? bop.GetDouble() * MmToFt : 0;

        string? levelName = arguments.TryGetProperty("level_name",     out var lnp) ? lnp.GetString() : null;
        string? typeName  = arguments.TryGetProperty("wall_type_name", out var tnp) ? tnp.GetString() : null;

        var level = (levelName != null
            ? new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                .FirstOrDefault(l => l.Name.Equals(levelName, StringComparison.OrdinalIgnoreCase))
            : new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                .OrderBy(l => l.Elevation).FirstOrDefault())
            ?? throw new InvalidOperationException("Level not found.");

        WallType? wallType = null;
        if (typeName != null)
        {
            wallType = new FilteredElementCollector(doc).OfClass(typeof(WallType))
                .Cast<WallType>()
                .FirstOrDefault(wt => wt.Name.Contains(typeName, StringComparison.OrdinalIgnoreCase));
        }
        wallType ??= new FilteredElementCollector(doc).OfClass(typeof(WallType))
            .Cast<WallType>()
            .Where(wt => wt.Kind == WallKind.Basic)
            .FirstOrDefault()
            ?? throw new InvalidOperationException("No basic wall type found.");

        // Crear arco a través de tres puntos
        var arc = Arc.Create(
            new XYZ(sx, sy, 0),
            new XYZ(ex, ey, 0),
            new XYZ(mx, my, 0));

        Wall wall;
        using var tx = new Transaction(doc, "MCP — Create Arc Wall");
        tx.Start();
        wall = Wall.Create(doc, arc, wallType.Id, level.Id, h, bo, false, false);
        tx.Commit();

        return new
        {
            status    = "created",
            wall_id   = wall.Id.Value,
            wall_type = wallType.Name,
            level     = level.Name,
            height_mm = arguments.GetProperty("height_mm").GetDouble()
        };
    }
}
