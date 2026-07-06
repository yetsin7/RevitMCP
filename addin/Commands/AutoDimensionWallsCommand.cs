using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea cotas automáticas para todas las paredes de una vista.
/// Separa las paredes en horizontales (corren en X) y verticales (corren en Y),
/// y genera una cadena de cotas por cada grupo usando las caras exteriores.
/// offset_mm controla la distancia de la línea de cota al borde del conjunto (defecto 1500 mm).
/// view_id es opcional; si se omite usa la vista activa.
/// </summary>
public sealed class AutoDimensionWallsCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    private const double MinWallLengthFt = 0.1;

    public string Name => "auto_dimension_walls";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;
        var view = ResolveTargetView(doc, uiDoc, arguments);

        if (!view.CanBePrinted)
            throw new InvalidOperationException(
                "La vista destino no acepta cotas. Usa planta, corte o alzado.");

        var offsetMm = arguments.TryGetProperty("offset_mm", out var om) ? om.GetDouble() : 1500.0;
        var offsetFt = offsetMm / MmPerFoot;

        var walls = new FilteredElementCollector(doc, view.Id)
            .OfClass(typeof(Wall))
            .Cast<Wall>()
            .Where(w => w.Location is LocationCurve lc && lc.Curve.Length > MinWallLengthFt)
            .ToList();

        if (walls.Count < 2)
            return new { status = "skipped", reason = "Menos de 2 paredes visibles en la vista." };

        // Separar por orientación dominante
        var verticalWalls   = walls.Where(IsVertical).OrderBy(w => GetMidpoint(w).X).ToList();
        var horizontalWalls = walls.Where(w => !IsVertical(w)).OrderBy(w => GetMidpoint(w).Y).ToList();

        var created  = new List<long>();
        var warnings = new List<string>();

        using var tx = new Transaction(doc, "MCP — Auto Dimension Walls");
        tx.Start();

        // Cota horizontal (eje X) para las paredes verticales
        if (verticalWalls.Count >= 2)
        {
            var id = TryBuildChain(doc, view, verticalWalls, measureX: true, offsetFt, warnings);
            if (id.HasValue) created.Add(id.Value);
        }

        // Cota vertical (eje Y) para las paredes horizontales
        if (horizontalWalls.Count >= 2)
        {
            var id = TryBuildChain(doc, view, horizontalWalls, measureX: false, offsetFt, warnings);
            if (id.HasValue) created.Add(id.Value);
        }

        tx.Commit();

        return new
        {
            status        = created.Count > 0 ? "done" : "no_dimensions_created",
            view_id       = view.Id.Value,
            view_name     = view.Name,
            created_count = created.Count,
            dimension_ids = created,
            wall_count    = walls.Count,
            vertical_walls_dimensioned   = verticalWalls.Count,
            horizontal_walls_dimensioned = horizontalWalls.Count,
            warnings = warnings.Count > 0 ? warnings : null
        };
    }

    private static View ResolveTargetView(Document doc, UIDocument uiDoc, JsonElement arguments)
    {
        if (arguments.TryGetProperty("view_id", out var viewIdProp)
            && viewIdProp.ValueKind is JsonValueKind.Number)
        {
            var viewId = new ElementId(viewIdProp.GetInt64());
            return doc.GetElement(viewId) as View
                ?? throw new InvalidOperationException($"view_id {viewIdProp.GetInt64()} no corresponde a una vista.");
        }

        return uiDoc.ActiveView ?? throw new InvalidOperationException("No active view.");
    }

    // ── Construcción de la cadena de cotas ──────────────────────────────────

    /// <summary>
    /// Crea una cadena de cotas para un grupo de paredes paralelas.
    /// measureX=true → línea horizontal (mide posición en X de paredes verticales).
    /// measureX=false → línea vertical (mide posición en Y de paredes horizontales).
    /// </summary>
    private static long? TryBuildChain(
        Document doc, View view,
        List<Wall> walls, bool measureX,
        double offsetFt, List<string> warnings)
    {
        var refArray = new ReferenceArray();

        foreach (var wall in walls)
        {
            var faceRef = GetFaceRef(wall);
            if (faceRef is null)
            {
                warnings.Add($"Muro {wall.Id.Value}: sin referencia de cara — omitido.");
                continue;
            }
            refArray.Append(faceRef);
        }

        if (refArray.Size < 2) return null;

        var line = BuildDimLine(walls, measureX, offsetFt);
        if (line is null) return null;

        try
        {
            var dim = doc.Create.NewDimension(view, line, refArray);
            return dim.Id.Value;
        }
        catch (Exception ex)
        {
            warnings.Add($"Error al crear cota: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Construye la línea de cota colocada más allá del extremo del conjunto de paredes.
    /// Para paredes verticales (measureX=true): línea horizontal en Y_max + offset.
    /// Para paredes horizontales (measureX=false): línea vertical en X_max + offset.
    /// </summary>
    private static Line? BuildDimLine(List<Wall> walls, bool measureX, double offsetFt)
    {
        var allPts = walls.SelectMany(GetEndpoints).ToList();
        if (allPts.Count < 2) return null;

        double margin = 0.5; // ~150 mm de extensión lateral

        if (measureX)
        {
            // Línea horizontal sobre Y_max + offset
            var yMax = allPts.Max(p => p.Y);
            var xMin = allPts.Min(p => p.X) - margin;
            var xMax = allPts.Max(p => p.X) + margin;
            if (Math.Abs(xMax - xMin) < 0.01) xMax = xMin + 0.1;
            return Line.CreateBound(new XYZ(xMin, yMax + offsetFt, 0),
                                    new XYZ(xMax, yMax + offsetFt, 0));
        }
        else
        {
            // Línea vertical en X_max + offset
            var xMax = allPts.Max(p => p.X);
            var yMin = allPts.Min(p => p.Y) - margin;
            var yMax = allPts.Max(p => p.Y) + margin;
            if (Math.Abs(yMax - yMin) < 0.01) yMax = yMin + 0.1;
            return Line.CreateBound(new XYZ(xMax + offsetFt, yMin, 0),
                                    new XYZ(xMax + offsetFt, yMax, 0));
        }
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    /// <summary>Devuelve true si el muro corre predominantemente en el eje Y.</summary>
    private static bool IsVertical(Wall wall)
    {
        var lc = (LocationCurve)wall.Location;
        var dir = (lc.Curve.GetEndPoint(1) - lc.Curve.GetEndPoint(0)).Normalize();
        return Math.Abs(dir.Y) >= Math.Abs(dir.X);
    }

    /// <summary>Punto medio de la curva de ubicación del muro.</summary>
    private static XYZ GetMidpoint(Wall wall)
        => ((LocationCurve)wall.Location).Curve.Evaluate(0.5, true);

    /// <summary>Extremos de la curva de ubicación del muro.</summary>
    private static IEnumerable<XYZ> GetEndpoints(Wall wall)
    {
        var c = ((LocationCurve)wall.Location).Curve;
        yield return c.GetEndPoint(0);
        yield return c.GetEndPoint(1);
    }

    /// <summary>Referencia de cara del muro: exterior primero, interior como fallback.</summary>
    private static Reference? GetFaceRef(Wall wall)
    {
        var ext = HostObjectUtils.GetSideFaces(wall, ShellLayerType.Exterior);
        if (ext?.Count > 0) return ext[0];
        var itr = HostObjectUtils.GetSideFaces(wall, ShellLayerType.Interior);
        if (itr?.Count > 0) return itr[0];
        return null;
    }
}
