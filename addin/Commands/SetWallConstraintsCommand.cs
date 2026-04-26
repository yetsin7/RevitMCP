using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Modifica las restricciones (nivel base, desfase base, nivel superior, desfase superior)
/// de uno o varios muros. Permite ajustar alturas sin recrear los muros.
///
/// Parámetros:
///   wall_ids           ([int])  — IDs de los muros a modificar.
///   base_level_name    (string, opcional) — nombre del nivel base.
///   base_offset_mm     (number, opcional) — desfase de la base en mm.
///   top_level_name     (string, opcional) — nombre del nivel superior.
///   top_offset_mm      (number, opcional) — desfase superior en mm.
///   unconnected_height_mm (number, opcional) — altura sin conexión en mm.
/// </summary>
public sealed class SetWallConstraintsCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "set_wall_constraints";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var wallIds = arguments.GetProperty("wall_ids")
            .EnumerateArray()
            .Select(e => new ElementId(e.GetInt64()))
            .ToList();

        // Pre-fetch niveles si se especifican
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level))
            .Cast<Level>()
            .ToDictionary(l => l.Name, l => l, StringComparer.OrdinalIgnoreCase);

        using var tx = new Transaction(doc, "MCP — Set Wall Constraints");
        tx.Start();

        foreach (var wid in wallIds)
        {
            var wall = doc.GetElement(wid) as Wall;
            if (wall is null) continue;

            if (arguments.TryGetProperty("base_level_name", out var blnp) && blnp.GetString() is string bln)
            {
                if (levels.TryGetValue(bln, out var lvl))
                    wall.get_Parameter(BuiltInParameter.WALL_BASE_CONSTRAINT)?.Set(lvl.Id);
            }
            if (arguments.TryGetProperty("base_offset_mm", out var bop))
                wall.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET)?.Set(bop.GetDouble() * MmToFt);

            if (arguments.TryGetProperty("top_level_name", out var tlnp) && tlnp.GetString() is string tln)
            {
                if (levels.TryGetValue(tln, out var lvl))
                    wall.get_Parameter(BuiltInParameter.WALL_HEIGHT_TYPE)?.Set(lvl.Id);
            }
            if (arguments.TryGetProperty("top_offset_mm", out var top))
                wall.get_Parameter(BuiltInParameter.WALL_TOP_OFFSET)?.Set(top.GetDouble() * MmToFt);

            if (arguments.TryGetProperty("unconnected_height_mm", out var uhp))
                wall.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM)?.Set(uhp.GetDouble() * MmToFt);
        }

        tx.Commit();
        return new { status = "updated", wall_count = wallIds.Count };
    }
}
