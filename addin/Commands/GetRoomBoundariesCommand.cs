using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve los segmentos de límite de una o varias habitaciones.
/// Útil para obtener el contorno exacto de una habitación y usarlo para crear
/// pisos, techos o líneas separadoras con sus coordenadas precisas.
///
/// Parámetros:
///   room_id     (int, opcional)    — ID de una habitación concreta.
///   level_name  (string, opcional) — devolver límites de todas las habitaciones del nivel.
/// </summary>
public sealed class GetRoomBoundariesCommand : IRevitCommand
{
    private const double FootToMm = 304.8;
    public string Name => "get_room_boundaries";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var opts = new SpatialElementBoundaryOptions
        {
            SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Center
        };

        if (arguments.TryGetProperty("room_id", out var ridProp))
        {
            var room = doc.GetElement(new ElementId(ridProp.GetInt64())) as Room
                ?? throw new InvalidOperationException("room_id is not a Room.");
            return new { status = "ok", rooms = new[] { RoomBoundaryData(room, opts) } };
        }

        Level? filterLevel = null;
        if (arguments.TryGetProperty("level_name", out var lvlProp))
        {
            var name = lvlProp.GetString() ?? "";
            filterLevel = new FilteredElementCollector(doc)
                .OfClass(typeof(Level)).Cast<Level>()
                .FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"Level '{name}' not found.");
        }

        var rooms = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .Cast<Room>()
            .Where(r => filterLevel is null || r.LevelId == filterLevel.Id)
            .Select(r => RoomBoundaryData(r, opts))
            .ToList();

        return new { status = "ok", count = rooms.Count, rooms };
    }

    private static object RoomBoundaryData(Room room, SpatialElementBoundaryOptions opts)
    {
        var segments = room.GetBoundarySegments(opts);
        var loops = segments?.Select(loop => loop.Select(seg =>
        {
            var c = seg.GetCurve();
            return new
            {
                start = new { x_mm = Math.Round(c.GetEndPoint(0).X * 304.8, 1), y_mm = Math.Round(c.GetEndPoint(0).Y * 304.8, 1) },
                end   = new { x_mm = Math.Round(c.GetEndPoint(1).X * 304.8, 1), y_mm = Math.Round(c.GetEndPoint(1).Y * 304.8, 1) },
                length_mm = Math.Round(c.Length * 304.8, 1)
            };
        }).ToList()).ToList() ?? new();

        return new
        {
            room_id    = room.Id.Value,
            name       = room.Name,
            area_sqm   = Math.Round(room.Area * 0.0929, 2),
            loop_count = loops.Count,
            loops
        };
    }
}
