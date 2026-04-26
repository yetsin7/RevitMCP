using System.Text.Json;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Genera la distribución arquitectónica de una vivienda en JSON: lista
/// de habitaciones con su rectángulo en planta (mm), área y nombre.
/// No toca Revit — devuelve datos puros que la IA o el cliente pueden
/// alimentar a otras herramientas (create_wall_chain, place_door, etc.)
/// para construir la casa físicamente.
///
/// Layout actual: 100 m² aproximados, una planta, 3 dormitorios + 2 baños,
/// con ratios derivados del catálogo del usuario. Para otros tamaños,
/// escala la distribución proporcionalmente.
/// </summary>
public sealed class GenerateHouseLayoutCommand : IRevitCommand
{
    public string Name => "generate_house_layout";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var targetAreaM2 = arguments.TryGetProperty("area_m2", out var a) ? a.GetDouble() : 100.0;
        var bedrooms = arguments.TryGetProperty("bedrooms", out var b) ? b.GetInt32() : 3;
        var bathrooms = arguments.TryGetProperty("bathrooms", out var ba) ? ba.GetInt32() : 2;

        // Caja exterior con relación ~1.4:1 ajustada al área objetivo.
        var ratio = 1.41;
        var depth = Math.Sqrt(targetAreaM2 / ratio);
        var width = depth * ratio;
        var depthMm = Math.Round(depth * 1000 / 10.0) * 10;
        var widthMm = Math.Round(width * 1000 / 10.0) * 10;

        var rooms = BuildRooms(widthMm, depthMm, bedrooms, bathrooms);

        return new
        {
            target_area_m2 = targetAreaM2,
            bedrooms,
            bathrooms,
            exterior_boundary = new[]
            {
                new { x_mm = 0.0, y_mm = 0.0 },
                new { x_mm = widthMm, y_mm = 0.0 },
                new { x_mm = widthMm, y_mm = depthMm },
                new { x_mm = 0.0, y_mm = depthMm }
            },
            exterior_dimensions = new { width_mm = widthMm, depth_mm = depthMm },
            rooms,
            notes = "Layout heurístico. La IA puede refinarlo; los valores son rectángulos sin verificación de adyacencias detalladas."
        };
    }

    /// <summary>
    /// Distribución hardcoded para 100 m² 3-bed-2-bath, escalada al ancho
    /// y profundidad calculados. La grilla divide la casa en una zona
    /// social al frente y zona privada al fondo.
    /// </summary>
    private static List<object> BuildRooms(double widthMm, double depthMm, int bedrooms, int bathrooms)
    {
        // Frontera social (fila de abajo): 50% de la profundidad.
        var socialDepth = depthMm * 0.45;
        var privateDepth = depthMm - socialDepth;

        // Zona social: Sala (40%), Comedor (25%), Cocina (35%) en X.
        var salaWidth = widthMm * 0.40;
        var comedorWidth = widthMm * 0.25;
        var cocinaWidth = widthMm * 0.35;

        // Zona privada: pasillo central (15%), dormitorios y baños arriba/abajo del pasillo.
        var hallwayWidth = widthMm * 0.15;
        var sideWidth = (widthMm - hallwayWidth) / 2.0;

        var rooms = new List<object>
        {
            Room("Sala", "101", 0, 0, salaWidth, socialDepth),
            Room("Comedor", "102", salaWidth, 0, comedorWidth, socialDepth),
            Room("Cocina", "103", salaWidth + comedorWidth, 0, cocinaWidth, socialDepth),

            Room("Pasillo", "104", sideWidth, socialDepth, hallwayWidth, privateDepth),
        };

        // Dormitorios y baños distribuidos a izquierda/derecha del pasillo.
        // Lado izquierdo: dormitorio principal + baño principal.
        var masterBedroomDepth = privateDepth * 0.65;
        var masterBathroomDepth = privateDepth - masterBedroomDepth;
        rooms.Add(Room("Dormitorio Principal", "201", 0, socialDepth, sideWidth, masterBedroomDepth));
        rooms.Add(Room("Baño Principal", "202", 0, socialDepth + masterBedroomDepth, sideWidth, masterBathroomDepth));

        // Lado derecho: dos dormitorios + baño común (si aplica).
        if (bedrooms >= 3)
        {
            var bedroomShare = privateDepth * 0.40;
            var bathShare = privateDepth * 0.20;
            rooms.Add(Room("Dormitorio 2", "203", sideWidth + hallwayWidth, socialDepth, sideWidth, bedroomShare));
            rooms.Add(Room("Dormitorio 3", "204", sideWidth + hallwayWidth, socialDepth + bedroomShare, sideWidth, bedroomShare));
            if (bathrooms >= 2)
            {
                rooms.Add(Room("Baño Común", "205", sideWidth + hallwayWidth, socialDepth + 2 * bedroomShare, sideWidth, bathShare));
            }
        }
        return rooms;
    }

    /// <summary>Construye el dict de una habitación con sus 4 esquinas.</summary>
    private static object Room(string name, string number, double x, double y, double w, double d) => new
    {
        name,
        number,
        area_m2 = Math.Round(w * d / 1_000_000.0, 2),
        boundary = new[]
        {
            new { x_mm = x, y_mm = y },
            new { x_mm = x + w, y_mm = y },
            new { x_mm = x + w, y_mm = y + d },
            new { x_mm = x, y_mm = y + d }
        }
    };
}
