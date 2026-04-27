using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un techo (Ceiling) que sigue exactamente el contorno de una habitación.
/// Ideal para añadir techos a habitaciones modeladas sin techo asignado.
///
/// Parámetros:
///   room_id           (int)              — ID de la habitación.
///   ceiling_type_name (string, opcional) — nombre del tipo de techo.
///   height_offset_mm  (double, opcional) — desfase sobre el nivel de la habitación en mm (default: 2700).
/// </summary>
public sealed class CreateCeilingByRoomCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "create_ceiling_by_room";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        if (!arguments.TryGetProperty("room_id", out var ridProp))
            throw new ArgumentException("'room_id' is required.");

        var room = doc.GetElement(new ElementId(ridProp.GetInt64())) as Room
            ?? throw new InvalidOperationException("room_id is not a Room.");

        if (room.Area <= 0)
            throw new InvalidOperationException($"Room {room.Id.Value} has area=0 (not enclosed). Cannot create ceiling.");

        var heightOffsetMm = arguments.TryGetProperty("height_offset_mm", out var hoProp)
            ? hoProp.GetDouble() : 2700.0;
        var heightOffsetFt = heightOffsetMm / MmPerFoot;

        var ceilingType = ResolveCeilingType(doc,
            arguments.TryGetProperty("ceiling_type_name", out var ctn) ? ctn.GetString() : null);

        var opts   = new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish };
        var segs   = room.GetBoundarySegments(opts);
        if (segs is null || segs.Count == 0)
            throw new InvalidOperationException("Could not get room boundary segments.");

        // Tomar solo el loop exterior (el primero)
        var loop = new CurveLoop();
        foreach (var seg in segs[0])
            loop.Append(seg.GetCurve());

        var level = doc.GetElement(room.LevelId) as Level
            ?? throw new InvalidOperationException("Room has no level.");

        ElementId ceilingId;
        using (var tx = new Transaction(doc, "MCP — Create Ceiling By Room"))
        {
            var fo = tx.GetFailureHandlingOptions();
            fo.SetFailuresPreprocessor(new SuppressWarningsPreprocessor());
            tx.SetFailureHandlingOptions(fo);
            tx.Start();

            var ceiling = Ceiling.Create(doc, new List<CurveLoop> { loop }, ceilingType.Id, level.Id);
            // Aplicar desfase de altura
            var heightParam = ceiling.get_Parameter(BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM);
            heightParam?.Set(heightOffsetFt);
            ceilingId = ceiling.Id;

            tx.Commit();
        }

        return new
        {
            status      = "created",
            ceiling_id  = ceilingId.Value,
            room_id     = room.Id.Value,
            room_name   = room.Name,
            type_used   = ceilingType.Name,
            height_mm   = heightOffsetMm,
            level       = level.Name
        };
    }

    private static CeilingType ResolveCeilingType(Document doc, string? name)
    {
        var types = new FilteredElementCollector(doc)
            .OfClass(typeof(CeilingType))
            .Cast<CeilingType>()
            .ToList();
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
