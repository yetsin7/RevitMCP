using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una cuadrícula (Grid) de ejes arquitectónicos.
/// Genera ejes verticales (A, B, C...) y horizontales (1, 2, 3...)
/// según las posiciones X e Y indicadas. Las posiciones se dan en mm;
/// la extensión de cada eje se calcula automáticamente con un margen.
///
/// Parámetros:
///   x_positions_mm  (array de number) — posiciones X de los ejes verticales.
///   y_positions_mm  (array de number) — posiciones Y de los ejes horizontales.
///   margin_mm       (number, default 1500) — extensión del eje más allá del borde.
///   vertical_labels (array de string, opcional) — etiquetas para ejes verticales.
///   horizontal_labels (array de string, opcional) — etiquetas para ejes horizontales.
/// </summary>
public sealed class CreateGridCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;

    public string Name => "create_grid";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var marginMm = arguments.TryGetProperty("margin_mm", out var mp) ? mp.GetDouble() : 1500.0;
        var marginFt = marginMm / MmPerFoot;

        var xPositions = arguments.TryGetProperty("x_positions_mm", out var xp)
            ? xp.EnumerateArray().Select(e => e.GetDouble() / MmPerFoot).ToList()
            : new List<double>();

        var yPositions = arguments.TryGetProperty("y_positions_mm", out var yp)
            ? yp.EnumerateArray().Select(e => e.GetDouble() / MmPerFoot).ToList()
            : new List<double>();

        var vertLabels = arguments.TryGetProperty("vertical_labels", out var vlp)
            ? vlp.EnumerateArray().Select(e => e.GetString() ?? "").ToList()
            : new List<string>();

        var horizLabels = arguments.TryGetProperty("horizontal_labels", out var hlp)
            ? hlp.EnumerateArray().Select(e => e.GetString() ?? "").ToList()
            : new List<string>();

        if (xPositions.Count == 0 && yPositions.Count == 0)
            throw new ArgumentException("Provide at least one of x_positions_mm or y_positions_mm.");

        // Extensión de los ejes más allá del bounding total del conjunto
        double xMin = xPositions.Count > 0 ? xPositions.Min() : 0;
        double xMax = xPositions.Count > 0 ? xPositions.Max() : 0;
        double yMin = yPositions.Count > 0 ? yPositions.Min() : 0;
        double yMax = yPositions.Count > 0 ? yPositions.Max() : 0;

        // Si solo hay un tipo de eje, extender en la otra dirección también
        if (xPositions.Count == 0) { xMin = yPositions.Min(); xMax = yPositions.Max(); }
        if (yPositions.Count == 0) { yMin = xPositions.Min(); yMax = xPositions.Max(); }

        var grids    = new List<object>();
        var errors   = new List<string>();
        int okCount  = 0;

        using var tx = new Transaction(doc, "MCP — Create Grid");
        tx.Start();

        // Ejes verticales (paralelos al eje Y) — etiquetados A, B, C...
        for (int i = 0; i < xPositions.Count; i++)
        {
            var x     = xPositions[i];
            var label = i < vertLabels.Count ? vertLabels[i] : ((char)('A' + i)).ToString();
            var start = new XYZ(x, yMin - marginFt, 0);
            var end   = new XYZ(x, yMax + marginFt, 0);
            try
            {
                var grid = Grid.Create(doc, Line.CreateBound(start, end));
                grid.Name = label;
                grids.Add(new { id = grid.Id.Value, label, axis = "vertical", x_mm = xPositions[i] * MmPerFoot });
                okCount++;
            }
            catch (Exception ex) { errors.Add($"Eje {label}: {ex.Message}"); }
        }

        // Ejes horizontales (paralelos al eje X) — etiquetados 1, 2, 3...
        for (int i = 0; i < yPositions.Count; i++)
        {
            var y     = yPositions[i];
            var label = i < horizLabels.Count ? horizLabels[i] : (i + 1).ToString();
            var start = new XYZ(xMin - marginFt, y, 0);
            var end   = new XYZ(xMax + marginFt, y, 0);
            try
            {
                var grid = Grid.Create(doc, Line.CreateBound(start, end));
                grid.Name = label;
                grids.Add(new { id = grid.Id.Value, label, axis = "horizontal", y_mm = yPositions[i] * MmPerFoot });
                okCount++;
            }
            catch (Exception ex) { errors.Add($"Eje {label}: {ex.Message}"); }
        }

        tx.Commit();

        return new
        {
            status      = "created",
            grid_count  = okCount,
            grids,
            errors = errors.Count > 0 ? errors : null
        };
    }
}
