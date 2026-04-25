using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Coloca automáticamente una puerta en el centro de cada muro indicado.
/// Si se omiten <c>wall_ids</c>, procesa todos los muros del nivel
/// especificado. Es heurístico: no analiza si la puerta hace sentido
/// arquitectónicamente — eso queda para herramientas de Fase 5.
/// </summary>
public sealed class AutoPlaceDoorsCommand : IRevitCommand
{
    public string Name => "auto_place_doors";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var doorTypeId = new ElementId(arguments.GetProperty("door_type_id").GetInt64());
        if (doc.GetElement(doorTypeId) is not FamilySymbol doorSymbol)
        {
            throw new InvalidOperationException($"Element {doorTypeId.Value} is not a FamilySymbol.");
        }

        var walls = ResolveTargetWalls(doc, arguments);

        var placedIds = new List<long>();
        var skipped = new List<long>();

        using (var tx = new Transaction(doc, "MCP — Auto Place Doors"))
        {
            tx.Start();
            if (!doorSymbol.IsActive) doorSymbol.Activate();
            doc.Regenerate();

            foreach (var wall in walls)
            {
                if (doc.GetElement(wall.LevelId) is not Level level)
                {
                    skipped.Add(wall.Id.Value);
                    continue;
                }
                if (wall.Location is not LocationCurve lc)
                {
                    skipped.Add(wall.Id.Value);
                    continue;
                }
                try
                {
                    var midPoint = lc.Curve.Evaluate(0.5, true);
                    var door = doc.Create.NewFamilyInstance(midPoint, doorSymbol, wall, level, StructuralType.NonStructural);
                    placedIds.Add(door.Id.Value);
                }
                catch
                {
                    skipped.Add(wall.Id.Value);
                }
            }
            tx.Commit();
        }

        return new
        {
            status = "done",
            placed_count = placedIds.Count,
            door_ids = placedIds,
            skipped_wall_ids = skipped
        };
    }

    /// <summary>Devuelve los muros indicados explícitamente o todos los del nivel.</summary>
    private static List<Wall> ResolveTargetWalls(Document doc, JsonElement args)
    {
        if (args.TryGetProperty("wall_ids", out var walls) && walls.ValueKind == JsonValueKind.Array && walls.GetArrayLength() > 0)
        {
            return walls.EnumerateArray()
                .Select(e => doc.GetElement(new ElementId(e.GetInt64())) as Wall)
                .Where(w => w is not null)
                .Cast<Wall>()
                .ToList();
        }

        var levelName = args.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var collector = new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>();
        if (!string.IsNullOrWhiteSpace(levelName))
        {
            var level = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                .FirstOrDefault(l => string.Equals(l.Name, levelName, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"Level '{levelName}' not found.");
            collector = collector.Where(w => w.LevelId == level.Id);
        }
        return collector.ToList();
    }
}
