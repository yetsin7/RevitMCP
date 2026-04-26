using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una escalera recta entre dos niveles.
/// Usa la API StairsEditScope para crear un tramo recto (StairsRun).
///
/// Parámetros:
///   base_level_id  (int) — ID del nivel base.
///   top_level_id   (int) — ID del nivel superior.
///   start_x_mm     (number) — inicio X del tramo en mm.
///   start_y_mm     (number) — inicio Y del tramo en mm.
///   direction      (string) — "north","south","east","west" o ángulo en grados.
///   width_mm       (number, default 1000) — ancho del tramo en mm.
///   stair_type     (string, opcional) — nombre del tipo de escalera.
/// </summary>
public sealed class CreateStairCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "create_stair";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var baseLevelId = new ElementId(arguments.GetProperty("base_level_id").GetInt64());
        var topLevelId  = new ElementId(arguments.GetProperty("top_level_id").GetInt64());

        var baseLevel = doc.GetElement(baseLevelId) as Level
            ?? throw new InvalidOperationException("base_level_id is not a Level.");
        var topLevel  = doc.GetElement(topLevelId) as Level
            ?? throw new InvalidOperationException("top_level_id is not a Level.");

        var startX = arguments.GetProperty("start_x_mm").GetDouble() / MmPerFoot;
        var startY = arguments.GetProperty("start_y_mm").GetDouble() / MmPerFoot;
        var widthFt = (arguments.TryGetProperty("width_mm", out var wp) ? wp.GetDouble() : 1000.0) / MmPerFoot;

        // Calcular dirección del tramo
        var dir = ResolveDirection(arguments);

        // Calcular altura total y número de peldaños (norma: contrahuella ≤ 18 cm)
        var heightFt   = topLevel.Elevation - baseLevel.Elevation;
        var riserCount = (int)Math.Ceiling(heightFt * MmPerFoot / 170.0); // 170 mm contrahuella
        if (riserCount < 2) riserCount = 2;
        var treadDepthFt = 0.9 / MmPerFoot * 1000; // 280 mm huella estándar

        // Punto de inicio y fin del run
        var runLength = treadDepthFt * (riserCount - 1);
        var startPt   = new XYZ(startX, startY, baseLevel.Elevation);
        var endPt     = startPt + dir * runLength;

        // Tipo de escalera
        StairsType? stairsType = null;
        if (arguments.TryGetProperty("stair_type", out var stp))
        {
            stairsType = new FilteredElementCollector(doc)
                .OfClass(typeof(StairsType))
                .Cast<StairsType>()
                .FirstOrDefault(t => string.Equals(t.Name, stp.GetString(), StringComparison.OrdinalIgnoreCase));
        }
        stairsType ??= new FilteredElementCollector(doc)
            .OfClass(typeof(StairsType))
            .Cast<StairsType>()
            .FirstOrDefault();

        if (stairsType is null)
            throw new InvalidOperationException("No StairsType found in document.");

        ElementId stairsId;
        using (var tx = new Transaction(doc, "MCP — Create Stair"))
        {
            tx.Start();

            using var stairsScope = new StairsEditScope(doc, "MCP Stair Creation");
            stairsId = stairsScope.Start(baseLevelId, topLevelId);

            // Crear tramo recto
            var stairsCurve = Line.CreateBound(startPt, endPt);
            StairsRun.CreateStraightRun(doc, stairsId, stairsCurve, StairsRunJustification.Center);

            stairsScope.Commit(new StairsScopeFailuresPreprocessor());

            tx.Commit();
        }

        return new
        {
            status       = "created",
            stair_id     = stairsId.Value,
            riser_count  = riserCount,
            type_used    = stairsType.Name,
            base_level   = baseLevel.Name,
            top_level    = topLevel.Name,
            height_mm    = heightFt * MmPerFoot
        };
    }

    private static XYZ ResolveDirection(JsonElement args)
    {
        if (!args.TryGetProperty("direction", out var dp)) return new XYZ(0, 1, 0); // north default
        var d = dp.GetString()?.ToLowerInvariant() ?? "north";
        return d switch
        {
            "north" => new XYZ(0, 1, 0),
            "south" => new XYZ(0, -1, 0),
            "east"  => new XYZ(1, 0, 0),
            "west"  => new XYZ(-1, 0, 0),
            _ when double.TryParse(d, out var angle) =>
                new XYZ(Math.Cos(angle * Math.PI / 180), Math.Sin(angle * Math.PI / 180), 0),
            _ => new XYZ(0, 1, 0)
        };
    }

    // Preprocessor vacío para ignorar advertencias de escaleras
    private sealed class StairsScopeFailuresPreprocessor : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor a)
        {
            a.DeleteAllWarnings();
            return FailureProcessingResult.Continue;
        }
    }
}
