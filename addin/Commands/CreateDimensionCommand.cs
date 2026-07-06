using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una cota en una vista entre dos o más elementos.
/// Soporta dimension_type: aligned (defecto), horizontal, vertical.
/// offset_mm controla la separación de la línea de cota respecto a los elementos.
/// view_id es opcional; si se omite usa la vista activa.
/// </summary>
public sealed class CreateDimensionCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;

    public string Name => "create_dimension";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;
        var view = ResolveTargetView(doc, uiDoc, arguments);

        if (!view.CanBePrinted)
            throw new InvalidOperationException(
                "La vista destino no acepta cotas. Usa planta, corte o alzado.");

        var ids = arguments.GetProperty("element_ids").EnumerateArray()
            .Select(e => new ElementId(e.GetInt64())).ToList();
        if (ids.Count < 2)
            throw new ArgumentException("Se requieren al menos 2 element_ids.");

        var dimTypeStr = arguments.TryGetProperty("dimension_type", out var dt)
            ? dt.GetString() ?? "aligned"
            : "aligned";
        var offsetMm = arguments.TryGetProperty("offset_mm", out var om)
            ? om.GetDouble()
            : 1200.0;

        var refArray = new ReferenceArray();
        var anchorPoints = new List<XYZ>();
        var errors = new List<string>();

        foreach (var id in ids)
        {
            var element = doc.GetElement(id);
            if (element is null) { errors.Add($"Elemento {id.Value} no encontrado."); continue; }

            // Para cotas horizontal/vertical, omitir muros cuya orientación no coincida
            // con el eje de medición (evita referencias inválidas que Revit no puede dimensionar).
            if (dimTypeStr is "horizontal" or "vertical" && element is Wall orientedWall)
            {
                if (!IsWallCompatibleWith(orientedWall, dimTypeStr))
                {
                    errors.Add($"Muro {id.Value} omitido: orientación incompatible con cota {dimTypeStr}.");
                    continue;
                }
            }

            var resolved = ResolveReference(element, view);
            if (resolved is null) { errors.Add($"Sin referencia válida para {id.Value} ({element.GetType().Name})."); continue; }

            refArray.Append(resolved.Value.Reference);
            anchorPoints.Add(resolved.Value.Point);
        }

        if (refArray.Size < 2)
            throw new InvalidOperationException(
                $"No se pudieron obtener referencias dimensionables. " +
                (errors.Count > 0 ? string.Join(" | ", errors) : "Verifica que los elementos sean muros o vigas."));

        var first = anchorPoints.First();
        var last = anchorPoints.Last();
        var offsetFt = offsetMm / MmPerFoot;

        // Elige dirección según tipo de cota pedido.
        Line dimensionLine = dimTypeStr.ToLowerInvariant() switch
        {
            "horizontal" => BuildAxisLine(anchorPoints, XYZ.BasisX, XYZ.BasisY, offsetFt),
            "vertical"   => BuildAxisLine(anchorPoints, XYZ.BasisY, XYZ.BasisX, offsetFt),
            _            => BuildAlignedLine(first, last, offsetFt)   // aligned = paralela al eje de los elementos
        };

        Dimension dimension;
        using (var tx = new Transaction(doc, "MCP — Create Dimension"))
        {
            tx.Start();
            dimension = doc.Create.NewDimension(view, dimensionLine, refArray);
            tx.Commit();
        }

        return new
        {
            status = "created",
            view_id = view.Id.Value,
            view_name = view.Name,
            dimension_id = dimension.Id.Value,
            value_mm = dimension.Value * MmPerFoot,
            warnings = errors.Count > 0 ? errors : null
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

    // ── Construcción de la línea de cota ────────────────────────────────────

    /// <summary>Línea alineada con la dirección entre el primer y último punto.</summary>
    private static Line BuildAlignedLine(XYZ first, XYZ last, double offsetFt)
    {
        var dir = (last - first);
        if (dir.GetLength() < 1e-6) dir = XYZ.BasisX;
        dir = dir.Normalize();
        var perp = new XYZ(-dir.Y, dir.X, 0).Normalize();
        return Line.CreateBound(first + perp * offsetFt, last + perp * offsetFt);
    }

    /// <summary>Línea fija sobre un eje global (horizontal o vertical).
    /// La línea se coloca más allá del elemento más extremo en dirección perp + offset,
    /// para que quede FUERA del conjunto de elementos, no en el centro.</summary>
    private static Line BuildAxisLine(IList<XYZ> pts, XYZ dir, XYZ perp, double offsetFt)
    {
        var projections = pts.Select(p => p.DotProduct(dir)).ToList();
        var min = projections.Min();
        var max = projections.Max();

        // Usa el máximo (elemento más extremo) para colocar la cota FUERA del conjunto.
        var perpMax = pts.Select(p => p.DotProduct(perp)).Max();
        var perpOff = perpMax + offsetFt;

        var start = dir * min + perp * perpOff;
        var end = dir * max + perp * perpOff;

        // Asegura longitud mínima para evitar excepción de Revit.
        if ((end - start).GetLength() < 0.01) end = start + dir * 0.1;
        return Line.CreateBound(start, end);
    }

    // ── Resolución de referencia ─────────────────────────────────────────────

    private static (Reference Reference, XYZ Point)? ResolveReference(Element element, View view)
    {
        // Muros: prioridad a cara exterior, luego interior.
        if (element is Wall wall && wall.Location is LocationCurve wlc)
        {
            var mid = wlc.Curve.Evaluate(0.5, true);

            var extFaces = HostObjectUtils.GetSideFaces(wall, ShellLayerType.Exterior);
            if (extFaces?.Count > 0) return (extFaces[0], mid);

            var intFaces = HostObjectUtils.GetSideFaces(wall, ShellLayerType.Interior);
            if (intFaces?.Count > 0) return (intFaces[0], mid);
        }

        // Cualquier elemento con curva de ubicación.
        if (element.Location is LocationCurve lc)
        {
            var mid = lc.Curve.Evaluate(0.5, true);

            // Intenta referencia directa de la curva.
            if (lc.Curve.Reference is not null) return (lc.Curve.Reference, mid);

            // Fallback: geometría computada con referencias habilitadas.
            var planarRef = GetFirstPlanarFaceRef(element, view);
            if (planarRef is not null) return (planarRef, mid);
        }

        return null;
    }

    /// <summary>
    /// Extrae la primera referencia de cara plana vertical disponible
    /// computando la geometría del elemento con la vista activa.
    /// </summary>
    private static Reference? GetFirstPlanarFaceRef(Element element, View view)
    {
        try
        {
            var opts = new Options
            {
                View = view,
                ComputeReferences = true,
                IncludeNonVisibleObjects = false
            };
            var geom = element.get_Geometry(opts);
            if (geom is null) return null;

            foreach (var obj in geom)
            {
                var solidRef = ExtractFromSolid(obj as Solid);
                if (solidRef is not null) return solidRef;

                if (obj is GeometryInstance gi)
                {
                    foreach (var iObj in gi.GetInstanceGeometry())
                    {
                        var iRef = ExtractFromSolid(iObj as Solid);
                        if (iRef is not null) return iRef;
                    }
                }
            }
        }
        catch { /* geometría no disponible fuera del contexto de Revit */ }
        return null;
    }

    /// <summary>
    /// Devuelve true si el muro es compatible con el tipo de cota:
    /// horizontal → muro que corre en Y (cara perpendicular a X)
    /// vertical   → muro que corre en X (cara perpendicular a Y)
    /// </summary>
    private static bool IsWallCompatibleWith(Wall wall, string dimType)
    {
        if (wall.Location is not LocationCurve lc) return false;
        var wallDir = (lc.Curve.GetEndPoint(1) - lc.Curve.GetEndPoint(0)).Normalize();
        var dominantY = Math.Abs(wallDir.Y) > Math.Abs(wallDir.X);
        return dimType == "horizontal" ? dominantY : !dominantY;
    }

    /// <summary>Busca una cara plana vertical con referencia estable dentro de un sólido.</summary>
    private static Reference? ExtractFromSolid(Solid? solid)
    {
        if (solid is null || solid.Volume < 1e-9) return null;
        foreach (Face face in solid.Faces)
        {
            if (face.Reference is null) continue;
            if (face is PlanarFace pf && Math.Abs(pf.FaceNormal.Z) < 0.15)
                return face.Reference;
        }
        return null;
    }
}
