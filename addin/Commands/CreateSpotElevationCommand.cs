using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una cota de coordenada (Spot Coordinate / Spot Elevation) en una
/// vista de planta o sección. Necesita una referencia a una cara del modelo.
/// Si no se da face_element_id, usa la primera cara de suelo en el entorno.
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

        // Buscar un piso/losa en la vista para obtener referencia de cara superior
        var floor = new FilteredElementCollector(doc, viewId)
            .OfCategory(BuiltInCategory.OST_Floors)
            .WhereElementIsNotElementType()
            .Cast<Floor>()
            .FirstOrDefault();

        if (floor is null)
            throw new InvalidOperationException("No floor found in view. Spot elevations require a face reference.");

        // Obtener cara superior del suelo
        var geom = floor.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Medium });
        Reference? faceRef = null;
        foreach (GeometryObject obj in geom)
        {
            if (obj is Solid solid)
            {
                foreach (Face face in solid.Faces)
                {
                    var normal = face.ComputeNormal(new UV(0.5, 0.5));
                    if (normal.Z > 0.9) { faceRef = face.Reference; break; }
                }
            }
            if (faceRef != null) break;
        }

        if (faceRef is null)
            throw new InvalidOperationException("Could not get top face reference from floor.");

        var origin = new XYZ(xFt, yFt, 0);
        var bend   = new XYZ(xFt + 0.5, yFt + 0.3, 0);
        var end    = new XYZ(xFt + 0.8, yFt + 0.3, 0);

        SpotDimension spot;
        using var tx = new Transaction(doc, "MCP — Create Spot Elevation");
        tx.Start();
        spot = doc.Create.NewSpotElevation(view, faceRef, origin, bend, end, origin, hasLeader);
        tx.Commit();

        return new
        {
            status  = "created",
            spot_id = spot.Id.Value,
            x_mm    = arguments.GetProperty("x_mm").GetDouble(),
            y_mm    = arguments.GetProperty("y_mm").GetDouble()
        };
    }
}
