using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un techo (Ceiling) para cada habitación del nivel indicado que tenga
/// área > 0, siguiendo el contorno de las habitaciones.
///
/// Parámetros:
///   level_name        (string, opcional) — nivel a procesar (default: el más bajo).
///   ceiling_type_name (string, opcional) — tipo de techo (default: el primero disponible).
///   height_offset_mm  (double, opcional) — altura del techo sobre el nivel en mm (default: 2700).
/// </summary>
public sealed class CreateCeilingsFromRoomsCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "create_ceilings_from_rooms";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var level     = ResolveLevel(doc, levelName);

        var ceilingTypeName = arguments.TryGetProperty("ceiling_type_name", out var ctn) ? ctn.GetString() : null;
        var ceilingType     = ResolveCeilingType(doc, ceilingTypeName);

        var heightOffsetMm = arguments.TryGetProperty("height_offset_mm", out var hoProp)
            ? hoProp.GetDouble() : 2700.0;
        var heightOffsetFt = heightOffsetMm / MmPerFoot;

        var opts = new SpatialElementBoundaryOptions
        {
            SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish
        };

        var rooms = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .Cast<Room>()
            .Where(r => r.LevelId == level.Id && r.Area > 0)
            .ToList();

        var createdIds = new List<long>();
        var skipped    = new List<long>();

        using var tx = new Transaction(doc, "MCP — Create Ceilings From Rooms");
        var fo = tx.GetFailureHandlingOptions();
        fo.SetFailuresPreprocessor(new SuppressWarningsPreprocessor());
        tx.SetFailureHandlingOptions(fo);
        tx.Start();

        foreach (var room in rooms)
        {
            var segs = room.GetBoundarySegments(opts);
            if (segs is null || segs.Count == 0) { skipped.Add(room.Id.Value); continue; }

            var loop = new CurveLoop();
            try
            {
                foreach (var seg in segs[0])
                    loop.Append(seg.GetCurve());
            }
            catch { skipped.Add(room.Id.Value); continue; }

            try
            {
                var ceiling = Ceiling.Create(doc, new List<CurveLoop> { loop }, ceilingType.Id, level.Id);
                var hParam  = ceiling.get_Parameter(BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM);
                hParam?.Set(heightOffsetFt);
                createdIds.Add(ceiling.Id.Value);
            }
            catch { skipped.Add(room.Id.Value); }
        }

        tx.Commit();

        return new
        {
            status        = "done",
            created_count = createdIds.Count,
            ceiling_ids   = createdIds,
            skipped_rooms = skipped,
            ceiling_type  = ceilingType.Name,
            height_mm     = heightOffsetMm,
            level         = level.Name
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

    private static CeilingType ResolveCeilingType(Document doc, string? name)
    {
        var types = new FilteredElementCollector(doc).OfClass(typeof(CeilingType)).Cast<CeilingType>().ToList();
        if (types.Count == 0) throw new InvalidOperationException("No CeilingType available.");
        if (string.IsNullOrWhiteSpace(name)) return types.First();
        return types.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"CeilingType '{name}' not found.");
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
}
