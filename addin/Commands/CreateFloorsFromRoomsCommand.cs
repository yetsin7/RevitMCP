using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un piso debajo de cada habitación del nivel indicado, siguiendo
/// el contorno de las habitaciones. Útil para "modelar el suelo" después
/// de auto-crear habitaciones desde muros.
/// </summary>
public sealed class CreateFloorsFromRoomsCommand : IRevitCommand
{
    public string Name => "create_floors_from_rooms";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var floorTypeName = arguments.TryGetProperty("floor_type_name", out var ftn) ? ftn.GetString() : null;
        var level = ResolveLevel(doc, levelName);
        var floorType = ResolveFloorType(doc, floorTypeName);

        var rooms = new FilteredElementCollector(doc)
            .OfClass(typeof(SpatialElement))
            .OfCategory(BuiltInCategory.OST_Rooms)
            .Cast<Room>()
            .Where(r => r.LevelId == level.Id && r.Area > 0)
            .ToList();

        var createdIds = new List<long>();
        var skipped = new List<long>();
        var options = new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Center };

        using (var tx = new Transaction(doc, "MCP — Create Floors From Rooms"))
        {
            var fo = tx.GetFailureHandlingOptions();
            fo.SetFailuresPreprocessor(new SuppressWarningsPreprocessor());
            tx.SetFailureHandlingOptions(fo);
            tx.Start();
            foreach (var room in rooms)
            {
                var loops = BuildCurveLoopsFromRoom(room, options);
                if (loops.Count == 0)
                {
                    skipped.Add(room.Id.Value);
                    continue;
                }
                try
                {
                    var floor = Floor.Create(doc, loops, floorType.Id, level.Id);
                    createdIds.Add(floor.Id.Value);
                }
                catch
                {
                    skipped.Add(room.Id.Value);
                }
            }
            tx.Commit();
        }

        return new
        {
            status = "done",
            created_count = createdIds.Count,
            floor_ids = createdIds,
            skipped_room_ids = skipped,
            level = level.Name
        };
    }

    /// <summary>Construye los CurveLoops a partir de las fronteras de una habitación.</summary>
    private static List<CurveLoop> BuildCurveLoopsFromRoom(Room room, SpatialElementBoundaryOptions options)
    {
        var segments = room.GetBoundarySegments(options);
        var loops = new List<CurveLoop>();
        if (segments is null) return loops;
        foreach (var segmentList in segments)
        {
            var loop = new CurveLoop();
            foreach (var seg in segmentList)
            {
                loop.Append(seg.GetCurve());
            }
            loops.Add(loop);
        }
        return loops;
    }

    private sealed class SuppressWarningsPreprocessor : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor a)
        {
            foreach (var f in a.GetFailureMessages())
                if (f.GetSeverity() == FailureSeverity.Warning) a.DeleteWarning(f);
            return FailureProcessingResult.Continue;
        }
    }

    private static Level ResolveLevel(Document doc, string? name)
    {
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToList();
        if (levels.Count == 0) throw new InvalidOperationException("No levels in document.");
        if (string.IsNullOrWhiteSpace(name)) return levels.OrderBy(l => l.Elevation).First();
        return levels.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{name}' not found.");
    }

    private static FloorType ResolveFloorType(Document doc, string? name)
    {
        var types = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().ToList();
        if (types.Count == 0) throw new InvalidOperationException("No floor types available.");
        if (string.IsNullOrWhiteSpace(name)) return types.First();
        return types.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Floor type '{name}' not found.");
    }
}
