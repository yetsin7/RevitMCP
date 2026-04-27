using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve datos detallados de las habitaciones del proyecto.
/// Parámetros:
///   room_id           (int, opcional)    — datos de una sola habitación por ID.
///   level_name        (string, opcional) — filtrar por nombre de nivel.
///   view_id           (int, opcional)    — filtrar por vista.
///   include_unenclosed (bool, opcional)  — incluir habitaciones con área=0 (default false).
/// </summary>
public sealed class GetRoomDataCommand : IRevitCommand
{
    private const double FootToMm = 304.8;
    private const double SqFtToSqM = 0.0929;

    public string Name => "get_room_data";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        // Modo single-room
        if (arguments.TryGetProperty("room_id", out var ridProp))
        {
            var room = doc.GetElement(new ElementId(ridProp.GetInt64())) as Room
                ?? throw new InvalidOperationException("room_id is not a Room.");
            return new { status = "ok", count = 1, rooms = new[] { RoomData(doc, room) } };
        }

        bool includeUnenclosed = arguments.TryGetProperty("include_unenclosed", out var iuProp)
            && iuProp.ValueKind == JsonValueKind.True;

        FilteredElementCollector col;
        if (arguments.TryGetProperty("view_id", out var vidProp))
            col = new FilteredElementCollector(doc, new ElementId(vidProp.GetInt64()));
        else
            col = new FilteredElementCollector(doc);

        // Filtro opcional por nivel
        Level? filterLevel = null;
        if (arguments.TryGetProperty("level_name", out var lvlProp))
        {
            var lvlName = lvlProp.GetString() ?? "";
            filterLevel = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .FirstOrDefault(l => string.Equals(l.Name, lvlName, StringComparison.OrdinalIgnoreCase));
            if (filterLevel is null)
                throw new InvalidOperationException($"Level '{lvlName}' not found.");
        }

        var rooms = col
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .Cast<Room>()
            .Where(r => includeUnenclosed || r.Area > 0)
            .Where(r => filterLevel is null || r.LevelId == filterLevel.Id)
            .OrderBy(r => r.Number)
            .Select(r => RoomData(doc, r))
            .ToList();

        return new { status = "ok", count = rooms.Count, rooms };
    }

    private static object RoomData(Document doc, Room r)
    {
        var loc = (r.Location as LocationPoint)?.Point;
        var level = doc.GetElement(r.LevelId) as Level;

        double perimeterFt = 0;
        try
        {
            var segments = r.GetBoundarySegments(new SpatialElementBoundaryOptions());
            perimeterFt = segments?.SelectMany(loop => loop)
                .Sum(seg => seg.GetCurve().Length) ?? 0;
        }
        catch { }

        return new
        {
            room_id      = r.Id.Value,
            name         = r.Name,
            number       = r.Number,
            area_sqm     = Math.Round(r.Area * SqFtToSqM, 2),
            area_sqft    = Math.Round(r.Area, 2),
            perimeter_mm = Math.Round(perimeterFt * FootToMm, 0),
            level_name   = level?.Name ?? "",
            level_id     = r.LevelId.Value,
            x_mm         = loc != null ? Math.Round(loc.X * FootToMm, 0) : 0,
            y_mm         = loc != null ? Math.Round(loc.Y * FootToMm, 0) : 0
        };
    }
}
