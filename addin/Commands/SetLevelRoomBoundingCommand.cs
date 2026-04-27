using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Fuerza "Delimitación de habitación" = 1 en todos los muros de un nivel.
/// Útil cuando muros creados via API quedan sin el parámetro activado
/// y doc.Create.NewRooms2 devuelve 0 a pesar de que los muros forman
/// regiones cerradas. Llama doc.Regenerate() tras el commit para que
/// el engine de rooms actualice su caché.
///
/// Parámetros:
///   level_name (string, opcional) — nivel a procesar (default: el más bajo).
/// </summary>
public sealed class SetLevelRoomBoundingCommand : IRevitCommand
{
    public string Name => "set_level_room_bounding";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var level     = ResolveLevel(doc, levelName);

        var walls = new FilteredElementCollector(doc)
            .OfClass(typeof(Wall))
            .Cast<Wall>()
            .Where(w => w.LevelId == level.Id)
            .ToList();

        if (walls.Count == 0)
            return new { status = "ok", level = level.Name, updated = 0, message = "No walls found at this level." };

        int updated = 0;
        using var tx = new Transaction(doc, "MCP — Set Room Bounding");
        tx.Start();

        foreach (var wall in walls)
        {
            var param = wall.get_Parameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING);
            if (param is null || param.IsReadOnly) continue;
            if (param.AsInteger() != 1)
            {
                param.Set(1);
                updated++;
            }
        }

        tx.Commit();

        return new
        {
            status  = "ok",
            level   = level.Name,
            total   = walls.Count,
            updated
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
