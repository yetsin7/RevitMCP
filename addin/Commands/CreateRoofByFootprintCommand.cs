using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una cubierta plana a partir de una lista de puntos (mm) que
/// definen un contorno cerrado en planta.
/// </summary>
public sealed class CreateRoofByFootprintCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_roof_by_footprint";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var boundary = arguments.GetProperty("boundary");
        if (boundary.GetArrayLength() < 3)
            throw new ArgumentException("Boundary must contain at least 3 points.");

        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var roofTypeName = arguments.TryGetProperty("roof_type_name", out var rtn) ? rtn.GetString() : null;

        var level = ResolveLevel(doc, levelName);
        var roofType = ResolveRoofType(doc, roofTypeName);
        var curveArray = BuildCurveArray(boundary, level.Elevation);

        long roofIdValue;
        string roofTypeFinalName = roofType.Name;
        string levelFinalName = level.Name;

        using (var tx = new Transaction(doc, "MCP — Create Roof By Footprint"))
        {
            var failOpts = tx.GetFailureHandlingOptions();
            failOpts.SetFailuresPreprocessor(new SuppressWarningsPreprocessor());
            failOpts.SetClearAfterRollback(true);
            tx.SetFailureHandlingOptions(failOpts);

            tx.Start();
            var modelCurves = new ModelCurveArray();
            var roof = doc.Create.NewFootPrintRoof(curveArray, level, roofType, out modelCurves);
            // Capturar el ID dentro de la transacción antes del Dispose
            roofIdValue = roof.Id.Value;
            var status = tx.Commit();
            if (status != TransactionStatus.Committed)
                throw new InvalidOperationException($"Roof transaction rolled back (status: {status}).");
        }

        return new { status = "created", roof_id = roofIdValue, roof_type = roofTypeFinalName, level = levelFinalName };
    }

    private static CurveArray BuildCurveArray(JsonElement boundary, double levelElevation)
    {
        var points = boundary.EnumerateArray()
            .Select(pt => new XYZ(
                pt.GetProperty("x_mm").GetDouble() / MillimetersPerFoot,
                pt.GetProperty("y_mm").GetDouble() / MillimetersPerFoot,
                levelElevation))
            .ToList();

        var array = new CurveArray();
        for (int i = 0; i < points.Count; i++)
        {
            var start = points[i];
            var end = points[(i + 1) % points.Count];
            array.Append(Line.CreateBound(start, end));
        }
        return array;
    }

    private static Level ResolveLevel(Document doc, string? name)
    {
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToList();
        if (levels.Count == 0) throw new InvalidOperationException("No levels found.");
        if (string.IsNullOrWhiteSpace(name)) return levels.OrderBy(l => l.Elevation).First();
        return levels.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{name}' not found.");
    }

    private static RoofType ResolveRoofType(Document doc, string? name)
    {
        var types = new FilteredElementCollector(doc).OfClass(typeof(RoofType)).Cast<RoofType>().ToList();
        if (types.Count == 0) throw new InvalidOperationException("No roof types available.");
        if (string.IsNullOrWhiteSpace(name)) return types.First();
        return types.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Roof type '{name}' not found.");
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
