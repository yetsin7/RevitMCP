using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una cota de coordenada (Spot Coordinate / Spot Elevation) en una
/// vista de planta o sección. Necesita una referencia a una cara superior
/// del modelo. Busca primero en suelos y, si no hay, en cubiertas visibles
/// de la vista que contengan el punto pedido.
///
/// Parámetros:
///   view_id          (int)    — vista donde colocar la cota.
///   x_mm, y_mm       (number) — punto del modelo a anotar.
///   leader           (bool, default true) — mostrar línea de referencia.
/// </summary>
public sealed class CreateSpotElevationCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "create_spot_elevation";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var viewId = new ElementId(arguments.GetProperty("view_id").GetInt64());
        var view   = doc.GetElement(viewId) as View
            ?? throw new InvalidOperationException("view_id is not a View.");

        double xFt = arguments.GetProperty("x_mm").GetDouble() * MmToFt;
        double yFt = arguments.GetProperty("y_mm").GetDouble() * MmToFt;
        bool   hasLeader = !arguments.TryGetProperty("leader", out var lp) || lp.GetBoolean();

        // Buscar el tipo de spot elevation disponible
        var spotType = new FilteredElementCollector(doc)
            .OfClass(typeof(SpotDimensionType))
            .Cast<SpotDimensionType>()
            .FirstOrDefault(t => t.StyleType == DimensionStyleType.SpotElevation);

        if (spotType is null)
            throw new InvalidOperationException("No SpotElevationType found. Load a spot elevation family first.");

        var host = FindHostElement(doc, viewId, xFt, yFt)
            ?? throw new InvalidOperationException(
                "No floor or roof found near the requested point in this view. Spot elevations require a top face reference.");

        var faceRef = GetTopFaceReference(host, view)
            ?? throw new InvalidOperationException("Could not get a top face reference from the host element.");

        var hostBb = host.get_BoundingBox(view) ?? host.get_BoundingBox(null);
        var zRef = hostBb is not null ? hostBb.Max.Z : 0;

        var origin = new XYZ(xFt, yFt, zRef);
        var bend   = new XYZ(xFt + 0.5, yFt + 0.3, zRef);
        var end    = new XYZ(xFt + 0.8, yFt + 0.3, zRef);

        SpotDimension spot;
        using var tx = new Transaction(doc, "MCP — Create Spot Elevation");
        tx.Start();
        spot = doc.Create.NewSpotElevation(view, faceRef, origin, bend, end, origin, hasLeader);
        tx.Commit();

        return new
        {
            status  = "created",
            spot_id = spot.Id.Value,
            host_id = host.Id.Value,
            host_category = host.Category?.Name,
            x_mm    = arguments.GetProperty("x_mm").GetDouble(),
            y_mm    = arguments.GetProperty("y_mm").GetDouble()
        };
    }

    private static Element? FindHostElement(Document doc, ElementId viewId, double xFt, double yFt)
    {
        var candidates = new FilteredElementCollector(doc, viewId)
            .WhereElementIsNotElementType()
            .Where(e =>
                e.Category?.Id.Value == (long)BuiltInCategory.OST_Floors ||
                e.Category?.Id.Value == (long)BuiltInCategory.OST_Roofs)
            .ToList();

        if (candidates.Count == 0)
            return null;

        const double tolFt = 1.0;

        foreach (var candidate in candidates)
        {
            var bb = candidate.get_BoundingBox(null);
            if (bb is null) continue;

            var containsPoint =
                xFt >= bb.Min.X - tolFt && xFt <= bb.Max.X + tolFt &&
                yFt >= bb.Min.Y - tolFt && yFt <= bb.Max.Y + tolFt;

            if (containsPoint)
                return candidate;
        }

        return candidates.FirstOrDefault();
    }

    private static Reference? GetTopFaceReference(Element host, View view)
    {
        var opts = new Options
        {
            DetailLevel = ViewDetailLevel.Fine,
            View = view,
            ComputeReferences = true,
            IncludeNonVisibleObjects = false
        };

        var geom = host.get_Geometry(opts);
        if (geom is null) return null;

        foreach (var obj in geom)
        {
            var faceRef = ExtractTopFaceReference(obj);
            if (faceRef is not null) return faceRef;
        }

        return null;
    }

    private static Reference? ExtractTopFaceReference(GeometryObject? obj)
    {
        if (obj is Solid solid)
        {
            foreach (Face face in solid.Faces)
            {
                var normal = face.ComputeNormal(new UV(0.5, 0.5));
                if (normal.Z > 0.9 && face.Reference is not null)
                    return face.Reference;
            }
        }

        if (obj is GeometryInstance gi)
        {
            foreach (var child in gi.GetInstanceGeometry())
            {
                var childRef = ExtractTopFaceReference(child);
                if (childRef is not null) return childRef;
            }
        }

        return null;
    }
}
