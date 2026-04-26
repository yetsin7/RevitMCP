using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un muro cortina (Curtain Wall) entre dos puntos con altura especificada.
/// Busca el tipo de muro cortina disponible cuyo nombre contenga wall_type_name.
///
/// Parámetros:
///   x1_mm, y1_mm (number) — punto inicial.
///   x2_mm, y2_mm (number) — punto final.
///   base_offset_mm (number, default 0) — desfase de la base en mm.
///   height_mm (number) — altura del muro cortina.
///   level_name (string, opcional) — nivel base; usa el primero si se omite.
///   wall_type_name (string, opcional) — nombre parcial del tipo; usa el primero disponible.
/// </summary>
public sealed class CreateCurtainWallCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "create_curtain_wall";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        double x1 = arguments.GetProperty("x1_mm").GetDouble() * MmToFt;
        double y1 = arguments.GetProperty("y1_mm").GetDouble() * MmToFt;
        double x2 = arguments.GetProperty("x2_mm").GetDouble() * MmToFt;
        double y2 = arguments.GetProperty("y2_mm").GetDouble() * MmToFt;
        double h  = arguments.GetProperty("height_mm").GetDouble() * MmToFt;
        double baseOffset = arguments.TryGetProperty("base_offset_mm", out var bop) ? bop.GetDouble() * MmToFt : 0;

        string? levelName  = arguments.TryGetProperty("level_name",      out var lnp) ? lnp.GetString() : null;
        string? typeName   = arguments.TryGetProperty("wall_type_name",   out var tnp) ? tnp.GetString() : null;

        // Buscar nivel
        var level = (levelName != null
            ? new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                .FirstOrDefault(l => l.Name.Equals(levelName, StringComparison.OrdinalIgnoreCase))
            : new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                .OrderBy(l => l.Elevation).FirstOrDefault())
            ?? throw new InvalidOperationException("Level not found.");

        // Buscar tipo de muro cortina
        var wallType = new FilteredElementCollector(doc)
            .OfClass(typeof(WallType))
            .Cast<WallType>()
            .Where(wt => wt.Kind == WallKind.Curtain)
            .FirstOrDefault(wt => typeName == null
                || wt.Name.Contains(typeName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("No Curtain Wall type found. Create or load a curtain wall type first.");

        var line = Line.CreateBound(new XYZ(x1, y1, 0), new XYZ(x2, y2, 0));

        Wall wall;
        using var tx = new Transaction(doc, "MCP — Create Curtain Wall");
        tx.Start();
        wall = Wall.Create(doc, line, wallType.Id, level.Id, h, baseOffset, false, false);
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
