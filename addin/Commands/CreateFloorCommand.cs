using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un piso a partir de una lista de puntos (mm) que definen un
/// contorno cerrado en planta. Usa el primer FloorType disponible si no
/// se especifica uno por nombre.
/// </summary>
public sealed class CreateFloorCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_floor";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var boundary = arguments.GetProperty("boundary");
        if (boundary.GetArrayLength() < 3)
        {
            throw new ArgumentException("Boundary must contain at least 3 points.");
        }

        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var floorTypeName = arguments.TryGetProperty("floor_type_name", out var ftn) ? ftn.GetString() : null;

        var level = ResolveLevel(doc, levelName);
        var floorType = ResolveFloorType(doc, floorTypeName);
        var curveLoop = BuildCurveLoop(boundary, level.Elevation);

        ElementId floorId;
        string floorTypeName2 = floorType.Name;
        string levelName2 = level.Name;
        using (var tx = new Transaction(doc, "MCP — Create Floor"))
        {
            var fo = tx.GetFailureHandlingOptions();
            fo.SetFailuresPreprocessor(new SuppressWarningsPreprocessor());
            tx.SetFailureHandlingOptions(fo);
            tx.Start();
            var floor = Floor.Create(doc, new List<CurveLoop> { curveLoop }, floorType.Id, level.Id);
            floorId = floor.Id;
            tx.Commit();
        }

        return new { status = "created", floor_id = floorId.Value, floor_type = floorTypeName2, level = levelName2 };
    }

    /// <summary>Construye un CurveLoop cerrado a partir de los puntos del JSON.</summary>
    private static CurveLoop BuildCurveLoop(JsonElement boundary, double elevation)
    {
        // Floor.Create posiciona la losa en la elevación del nivel; el perfil
        // debe estar en Z=0 (plano horizontal) — usar elevación aquí causa
        // "referenced object not valid" en plantas superiores.
        var points = boundary.EnumerateArray()
            .Select(pt => new XYZ(
                pt.GetProperty("x_mm").GetDouble() / MillimetersPerFoot,
                pt.GetProperty("y_mm").GetDouble() / MillimetersPerFoot,
                0.0))
            .ToList();

        var loop = new CurveLoop();
        for (int i = 0; i < points.Count; i++)
        {
            var start = points[i];
            var end = points[(i + 1) % points.Count];
            loop.Append(Line.CreateBound(start, end));
        }
        return loop;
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
        if (levels.Count == 0) throw new InvalidOperationException("Active document has no levels.");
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
