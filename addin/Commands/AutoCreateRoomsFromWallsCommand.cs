using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Detecta regiones cerradas por muros en el nivel indicado y crea una habitación
/// en cada una usando doc.Create.NewRooms2(Level).
///
/// En Revit 2027 NewRooms2 requiere FloorPlan activo — se delega a OnIdling (App.cs).
///
/// Flujo de uso:
///   1ª llamada → devuelve {status:"queued"} y encola via PendingRoomCreation.
///   OnIdling activa el FloorPlan y ejecuta NewRooms2.
///   2ª llamada → devuelve el resultado real {status:"created",...}.
/// </summary>
public sealed class AutoCreateRoomsFromWallsCommand : IRevitCommand
{
    public string Name => "auto_create_rooms_from_walls";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");

        // Retornar resultado de una solicitud previa encolada
        if (PendingRoomCreation.Result is not null)
        {
            var result = PendingRoomCreation.Result;
            PendingRoomCreation.Result = null;
            return result;
        }

        // Si ya hay una solicitud en proceso, indicar que se espere
        if (PendingRoomCreation.IsAutoQueued)
            return new { status = "processing", message = "Auto room creation in progress. Call again immediately." };

        var doc       = uiDoc.Document;
        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var level     = ResolveLevel(doc, levelName);

        // ExecutePendingRoomCreation activa el FloorPlan directamente (no usa PendingViewActivation)
        PendingRoomCreation.AutoLevelName = level.Name;
        PendingRoomCreation.IsAutoQueued  = true;

        return new
        {
            status     = "queued",
            message    = "Auto room creation queued via Idling handler. Call auto_create_rooms_from_walls again immediately.",
            level_name = level.Name
        };
    }

    private static Level ResolveLevel(Document doc, string? name)
    {
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToList();
        if (levels.Count == 0) throw new InvalidOperationException("No levels in document.");
        if (string.IsNullOrWhiteSpace(name)) return levels.OrderBy(l => l.Elevation).First();
        return levels.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{name}' not found.");
    }

    private static ViewPlan? FindFloorPlanForLevel(Document doc, Level level)
    {
        return new FilteredElementCollector(doc)
            .OfClass(typeof(ViewPlan))
            .Cast<ViewPlan>()
            .FirstOrDefault(v => !v.IsTemplate
                && v.ViewType == ViewType.FloorPlan
                && v.GenLevel?.Id == level.Id);
    }
}
