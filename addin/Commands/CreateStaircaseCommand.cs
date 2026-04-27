using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una escalera recta completa entre dos niveles con cálculo automático
/// del número de escalones según la altura entre niveles.
///
/// Parámetros:
///   base_level_name  (string) — nivel de inicio.
///   top_level_name   (string) — nivel de llegada.
///   start_x_mm, start_y_mm (number) — punto inferior de la escalera.
///   end_x_mm, end_y_mm     (number) — dirección de subida.
///   width_mm         (number, default 1200) — ancho de la escalera en mm.
/// </summary>
public sealed class CreateStaircaseCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "create_staircase";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var baseLevelName = arguments.GetProperty("base_level_name").GetString()!;
        var topLevelName  = arguments.GetProperty("top_level_name").GetString()!;

        var baseLevel = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .FirstOrDefault(l => l.Name.Equals(baseLevelName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{baseLevelName}' not found.");

        var topLevel = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .FirstOrDefault(l => l.Name.Equals(topLevelName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{topLevelName}' not found.");

        double sx = arguments.GetProperty("start_x_mm").GetDouble() * MmToFt;
        double sy = arguments.GetProperty("start_y_mm").GetDouble() * MmToFt;
        double ex = arguments.GetProperty("end_x_mm").GetDouble()   * MmToFt;
        double ey = arguments.GetProperty("end_y_mm").GetDouble()   * MmToFt;
        double w  = arguments.TryGetProperty("width_mm", out var wp) ? wp.GetDouble() * MmToFt : (1200 * MmToFt);

        double heightFt   = topLevel.Elevation - baseLevel.Elevation;
        double riserHt    = 0.574; // ~175mm recomendado
        int    riserCount = Math.Max(2, (int)Math.Round(heightFt / riserHt));

        // Buscar tipo de escalera
        var stairsType = new FilteredElementCollector(doc)
            .OfClass(typeof(StairsType))
            .Cast<StairsType>()
            .FirstOrDefault()
            ?? throw new InvalidOperationException("No StairsType found in document.");

        ElementId stairsId;

        // Revit 2027: Start(baseLevelId, topLevelId) crea las escaleras con
        // los niveles ya asignados. El scope debe estar FUERA de cualquier
        // Transaction; la Transaction va DENTRO del scope.
        using (var scope = new StairsEditScope(doc, "MCP Staircase"))
        {
            stairsId = scope.Start(baseLevel.Id, topLevel.Id);

            using (var tx = new Transaction(doc, "MCP — Create Staircase"))
            {
                tx.Start();

                var stairs = doc.GetElement(stairsId) as Stairs;
                if (stairs != null)
                    stairs.DesiredRisersNumber = riserCount;

                var runLine = Line.CreateBound(
                    new XYZ(sx, sy, baseLevel.Elevation),
                    new XYZ(ex, ey, baseLevel.Elevation));

                StairsRun.CreateStraightRun(doc, stairsId, runLine, StairsRunJustification.Center);

                tx.Commit();
            }

            scope.Commit(new StairsScopeFailuresPreprocessor());
        }

        return new
        {
            status      = "created",
            stairs_id   = stairsId.Value,
            base_level  = baseLevelName,
            top_level   = topLevelName,
            riser_count = riserCount
        };
    }

    private class StairsScopeFailuresPreprocessor : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor a)
        {
            foreach (var f in a.GetFailureMessages())
                if (f.GetSeverity() == FailureSeverity.Warning)
                    a.DeleteWarning(f);
            return FailureProcessingResult.Continue;
        }
    }
}
