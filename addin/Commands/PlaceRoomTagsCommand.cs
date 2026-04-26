using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Coloca etiquetas de habitación en todos los espacios (o en un subconjunto
/// por IDs) de una vista de planta. Usa el primer RoomTagType disponible.
/// Parámetros opcionales: view_id (int), room_ids (array de int).
/// </summary>
public sealed class PlaceRoomTagsCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;

    public string Name => "place_room_tags";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;

        // Resolver vista
        View view;
        if (arguments.TryGetProperty("view_id", out var vidProp))
        {
            var vid = new ElementId(vidProp.GetInt64());
            view = doc.GetElement(vid) as View
                ?? throw new InvalidOperationException($"View {vid.Value} not found.");
        }
        else
        {
            view = uiDoc.ActiveView;
        }

        if (view.ViewType is not ViewType.FloorPlan and not ViewType.CeilingPlan)
            throw new InvalidOperationException("La vista debe ser una planta de piso o de techo.");

        // Obtener el tipo de etiqueta de habitación
        var tagType = new FilteredElementCollector(doc)
            .OfClass(typeof(FamilySymbol))
            .OfCategory(BuiltInCategory.OST_RoomTags)
            .Cast<FamilySymbol>()
            .FirstOrDefault()
            ?? throw new InvalidOperationException("No hay tipos de etiqueta de habitación en el proyecto.");

        // Filtrar habitaciones
        HashSet<long>? filterIds = null;
        if (arguments.TryGetProperty("room_ids", out var ridsProp) && ridsProp.ValueKind == JsonValueKind.Array)
        {
            filterIds = new HashSet<long>(ridsProp.EnumerateArray().Select(e => e.GetInt64()));
        }

        var rooms = new FilteredElementCollector(doc, view.Id)
            .OfClass(typeof(SpatialElement))
            .OfCategory(BuiltInCategory.OST_Rooms)
            .Cast<Room>()
            .Where(r => r.Area > 0)
            .Where(r => filterIds is null || filterIds.Contains(r.Id.Value))
            .ToList();

        if (rooms.Count == 0)
            return new { status = "skipped", reason = "No se encontraron habitaciones en la vista." };

        var placed = new List<object>();
        var skipped = new List<string>();

        using (var tx = new Transaction(doc, "MCP — Place Room Tags"))
        {
            tx.Start();
            if (!tagType.IsActive) tagType.Activate();

            foreach (var room in rooms)
            {
                try
                {
                    // Centro del bounding box como posición de la etiqueta
                    var bb = room.get_BoundingBox(view) ?? room.get_BoundingBox(null);
                    XYZ tagPt;
                    if (bb is not null)
                        tagPt = new XYZ((bb.Min.X + bb.Max.X) * 0.5, (bb.Min.Y + bb.Max.Y) * 0.5, 0);
                    else
                        tagPt = ((LocationPoint)room.Location).Point;

                    // Overload con tagTypeId explícito — funciona incluso cuando
                    // el tipo fue importado vía CopyElements (no vía LoadFamily).
                    var tag = IndependentTag.Create(
                        doc, tagType.Id, view.Id,
                        new Reference(room),
                        false,
                        TagOrientation.Horizontal,
                        tagPt);

                    placed.Add(new
                    {
                        room_id = room.Id.Value,
                        tag_id = tag.Id.Value,
                        room_name = room.Name
                    });
                }
                catch (Exception ex)
                {
                    skipped.Add($"Room {room.Id.Value} ({room.Name}): {ex.Message}");
                }
            }
            tx.Commit();
        }

        return new
        {
            status = "done",
            placed_count = placed.Count,
            skipped_count = skipped.Count,
            placed,
            skipped = skipped.Count > 0 ? skipped : null
        };
    }
}
