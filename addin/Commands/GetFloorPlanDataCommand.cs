using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

// Devuelve un snapshot estructurado de la planta de un nivel: muros, puertas,
// ventanas y rooms. Pensado para que la IA entienda el layout completo sin
// tener que hacer consultas individuales por cada elemento.
public sealed class GetFloorPlanDataCommand : IRevitCommand
{
    // Factor de conversión: pies (unidad interna de Revit) a milímetros
    private const double FtToMm = 304.8;

    // Factor para convertir pies cuadrados a metros cuadrados
    private const double SqFtToSqM = 0.092903;

    public string Name => "get_floor_plan_data";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        // Leer el parámetro obligatorio level_name
        if (!arguments.TryGetProperty("level_name", out var lvlProp))
            throw new ArgumentException("'level_name' is required.");

        var levelName = lvlProp.GetString()
            ?? throw new ArgumentException("'level_name' must be a non-null string.");

        // Buscar el nivel solicitado en el documento
        var level = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .FirstOrDefault(l => string.Equals(l.Name, levelName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{levelName}' not found.");

        // Recopilar muros, puertas, ventanas y rooms del nivel
        var walls   = CollectWalls(doc, level);
        var doors   = CollectHostedElements(doc, level, BuiltInCategory.OST_Doors);
        var windows = CollectWindows(doc, level);
        var rooms   = CollectRooms(doc, level);

        return new
        {
            status = "ok",
            level  = new
            {
                id           = level.Id.Value,
                name         = level.Name,
                elevation_mm = Math.Round(level.Elevation * FtToMm, 0)
            },
            walls,
            doors,
            windows,
            rooms,
            wall_count   = walls.Count,
            door_count   = doors.Count,
            window_count = windows.Count,
            room_count   = rooms.Count
        };
    }

    // Recopila todos los muros cuyo nivel de base coincide con el nivel solicitado.
    // Extrae inicio/fin desde LocationCurve y la altura del parámetro Unconnected Height.
    private static List<object> CollectWalls(Document doc, Level level)
    {
        var walls = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Walls)
            .WhereElementIsNotElementType()
            .Cast<Wall>()
            .Where(w => w.LevelId == level.Id)
            .ToList();

        var result = new List<object>(walls.Count);

        foreach (var wall in walls)
        {
            // Obtener el tipo de muro (puede ser nulo si el tipo fue eliminado)
            var wallType = doc.GetElement(wall.GetTypeId()) as WallType;

            // LocationCurve contiene la línea de eje del muro
            var locCurve = wall.Location as LocationCurve;
            if (locCurve?.Curve is not Line line)
            {
                // Muros curvos: no se soportan en este comando; omitir silenciosamente
                continue;
            }

            var start = line.GetEndPoint(0);
            var end   = line.GetEndPoint(1);

            // Parámetro de altura sin conexión (WALL_USER_HEIGHT_PARAM)
            double heightFt = 0;
            var heightParam = wall.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM);
            if (heightParam != null && !heightParam.IsReadOnly)
                heightFt = heightParam.AsDouble();

            result.Add(new
            {
                id          = wall.Id.Value,
                type        = wallType?.Name ?? "",
                start_x_mm  = Math.Round(start.X * FtToMm, 0),
                start_y_mm  = Math.Round(start.Y * FtToMm, 0),
                end_x_mm    = Math.Round(end.X * FtToMm, 0),
                end_y_mm    = Math.Round(end.Y * FtToMm, 0),
                height_mm   = Math.Round(heightFt * FtToMm, 0)
            });
        }

        return result;
    }

    // Recopila puertas o cualquier categoría alojada (hosted) en muros del nivel dado.
    // Filtra por el nivel del MURO ANFITRIÓN (más fiable que fi.LevelId, que puede
    // apuntar a otro nivel según cómo fue colocado el elemento).
    private static List<object> CollectHostedElements(
        Document doc, Level level, BuiltInCategory category)
    {
        var elements = new FilteredElementCollector(doc)
            .OfCategory(category)
            .WhereElementIsNotElementType()
            .Cast<FamilyInstance>()
            .Where(fi => (fi.Host as Wall)?.LevelId == level.Id
                      || fi.LevelId == level.Id)
            .ToList();

        var result = new List<object>(elements.Count);

        foreach (var fi in elements)
        {
            var fiType = doc.GetElement(fi.GetTypeId()) as FamilySymbol;

            // Punto de inserción del elemento hosted
            var loc = (fi.Location as LocationPoint)?.Point;

            // Muro anfitrión; puede ser null para elementos no alojados en muro
            var hostWallId = (fi.Host as Wall)?.Id.Value ?? (long?)null;

            result.Add(new
            {
                id           = fi.Id.Value,
                type         = fiType?.Name ?? "",
                host_wall_id = hostWallId,
                x_mm         = loc != null ? Math.Round(loc.X * FtToMm, 0) : 0,
                y_mm         = loc != null ? Math.Round(loc.Y * FtToMm, 0) : 0
            });
        }

        return result;
    }

    // Recopila ventanas del nivel incluyendo la altura de alféizar (sill height).
    // Filtra por el nivel del MURO ANFITRIÓN para mayor fiabilidad.
    private static List<object> CollectWindows(Document doc, Level level)
    {
        var windows = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Windows)
            .WhereElementIsNotElementType()
            .Cast<FamilyInstance>()
            .Where(fi => (fi.Host as Wall)?.LevelId == level.Id
                      || fi.LevelId == level.Id)
            .ToList();

        var result = new List<object>(windows.Count);

        foreach (var win in windows)
        {
            var winType = doc.GetElement(win.GetTypeId()) as FamilySymbol;
            var loc     = (win.Location as LocationPoint)?.Point;
            var hostWallId = (win.Host as Wall)?.Id.Value ?? (long?)null;

            // Altura de alféizar respecto al nivel de referencia
            double sillFt = 0;
            var sillParam = win.get_Parameter(BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM);
            if (sillParam != null)
                sillFt = sillParam.AsDouble();

            result.Add(new
            {
                id              = win.Id.Value,
                type            = winType?.Name ?? "",
                host_wall_id    = hostWallId,
                x_mm            = loc != null ? Math.Round(loc.X * FtToMm, 0) : 0,
                y_mm            = loc != null ? Math.Round(loc.Y * FtToMm, 0) : 0,
                sill_height_mm  = Math.Round(sillFt * FtToMm, 0)
            });
        }

        return result;
    }

    // Recopila los rooms del nivel, con nombre, área y centroide.
    // Solo incluye rooms con área > 0 (rooms correctamente delimitados).
    private static List<object> CollectRooms(Document doc, Level level)
    {
        var rooms = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .Cast<Room>()
            .Where(r => r.LevelId == level.Id && r.Area > 0)
            .OrderBy(r => r.Number)
            .ToList();

        var result = new List<object>(rooms.Count);

        foreach (var room in rooms)
        {
            // El centroide del room está disponible en LocationPoint
            var loc = (room.Location as LocationPoint)?.Point;

            result.Add(new
            {
                id       = room.Id.Value,
                number   = room.Number,
                name     = room.Name,
                area_sqm = Math.Round(room.Area * SqFtToSqM, 2),
                x_mm     = loc != null ? Math.Round(loc.X * FtToMm, 0) : 0,
                y_mm     = loc != null ? Math.Round(loc.Y * FtToMm, 0) : 0
            });
        }

        return result;
    }
}
