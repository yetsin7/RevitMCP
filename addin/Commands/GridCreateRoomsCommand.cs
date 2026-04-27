using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea habitaciones en un nivel barriendo una cuadrícula de puntos UV.
/// Para cada punto que quede dentro de una región cerrada por muros (o
/// separadores), se coloca una habitación. Los puntos donde no hay
/// región cerrada se ignoran. Es más robusto que NewRooms2 cuando las
/// uniones de muros no están perfectamente resueltas.
///
/// Parámetros:
///   level_name  (string, opcional) — nivel a procesar (default: el más bajo).
///   step_mm     (number, opcional) — paso de la cuadrícula en mm (default 800).
///   margin_mm   (number, opcional) — margen interior del bounding box (default 300).
///   delete_zero (bool,   opcional) — borrar rooms con área=0 tras commit (default true).
/// </summary>
public sealed class GridCreateRoomsCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "grid_create_rooms";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;

        var levelName  = arguments.TryGetProperty("level_name",  out var lvl)  ? lvl.GetString()    : null;
        var stepMm     = arguments.TryGetProperty("step_mm",     out var step)  ? step.GetDouble()   : 800.0;
        var marginMm   = arguments.TryGetProperty("margin_mm",   out var marg)  ? marg.GetDouble()   : 300.0;
        var deleteZero = !arguments.TryGetProperty("delete_zero", out var dz)   || dz.GetBoolean();

        var level = ResolveLevel(doc, levelName);

        // Activar FloorPlan del nivel (necesario para NewRoom en Revit 2027)
        var fp = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewPlan))
            .Cast<ViewPlan>()
            .FirstOrDefault(v => !v.IsTemplate
                && v.ViewType == ViewType.FloorPlan
                && v.GenLevel?.Id == level.Id)
            ?? throw new InvalidOperationException($"No FloorPlan view for level '{level.Name}'.");

        uiDoc.ActiveView = fp;

        // Bounding box de las paredes que delimitan habitaciones en este nivel
        var walls = new FilteredElementCollector(doc)
            .OfClass(typeof(Wall))
            .Cast<Wall>()
            .Where(w =>
            {
                var baseId = w.get_Parameter(BuiltInParameter.WALL_BASE_CONSTRAINT)?.AsElementId();
                return baseId == level.Id;
            })
            .ToList();

        if (walls.Count == 0)
            return new { status = "error", message = $"No walls found at level '{level.Name}'." };

        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;

        foreach (var wall in walls)
        {
            var loc = wall.Location as LocationCurve;
            if (loc?.Curve is null) continue;
            var p0 = loc.Curve.GetEndPoint(0);
            var p1 = loc.Curve.GetEndPoint(1);
            minX = Math.Min(minX, Math.Min(p0.X, p1.X));
            minY = Math.Min(minY, Math.Min(p0.Y, p1.Y));
            maxX = Math.Max(maxX, Math.Max(p0.X, p1.X));
            maxY = Math.Max(maxY, Math.Max(p0.Y, p1.Y));
        }

        double marginFt = marginMm / MmPerFoot;
        double stepFt   = stepMm   / MmPerFoot;

        // Puntos de la cuadrícula (en pies, sistema interno de Revit)
        var gridPoints = new List<UV>();
        for (double x = minX + marginFt; x < maxX - marginFt; x += stepFt)
            for (double y = minY + marginFt; y < maxY - marginFt; y += stepFt)
                gridPoints.Add(new UV(x, y));

        var createdIds = new List<long>();
        var zeroIds    = new List<long>();

        using var tx = new Transaction(doc, "MCP — Grid Create Rooms");
        var fo = tx.GetFailureHandlingOptions();
        fo.SetFailuresPreprocessor(new SuppressWarningsPreprocessor());
        tx.SetFailureHandlingOptions(fo);
        tx.Start();
        doc.Regenerate();

        foreach (var pt in gridPoints)
        {
            try
            {
                var room = doc.Create.NewRoom(level, pt);
                if (room?.IsValidObject == true)
                    createdIds.Add(room.Id.Value);
            }
            catch { /* punto fuera de región cerrada — ignorar */ }
        }

        doc.Regenerate(); // recalcular áreas

        if (deleteZero)
        {
            var toDelete = createdIds
                .Select(id => doc.GetElement(new ElementId((int)id)) as Room)
                .Where(r => r?.IsValidObject == true && r.Area <= 0)
                .Select(r => r!.Id)
                .ToList();

            zeroIds = toDelete.Select(id => (long)id.Value).ToList();
            if (toDelete.Count > 0)
                doc.Delete(toDelete);

            createdIds.RemoveAll(id => zeroIds.Contains(id));
        }

        tx.Commit();

        var rooms = createdIds
            .Select(id => doc.GetElement(new ElementId((int)id)) as Room)
            .Where(r => r?.IsValidObject == true)
            .Select(r => new { id = r!.Id.Value, name = r.Name, area_m2 = Math.Round(r.Area * 0.092903, 3) })
            .ToList<object>();

        return new
        {
            status       = "created",
            level        = level.Name,
            grid_points  = gridPoints.Count,
            created      = rooms.Count,
            zero_deleted = zeroIds.Count,
            rooms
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
