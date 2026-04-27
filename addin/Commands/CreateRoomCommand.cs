using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una habitación en el nivel y coordenadas indicados.
/// En Revit 2027, doc.Create.NewRoom requiere un FloorPlan activo que no puede
/// asignarse desde IExternalEventHandler.Execute(). La creación se delega a
/// OnIdling (App.cs) donde el cambio de vista es fiable.
///
/// Flujo de uso:
///   1ª llamada → devuelve {status:"queued"} y encola via PendingRoomCreation.
///   OnIdling activa el FloorPlan y crea la habitación.
///   2ª llamada → devuelve el resultado real {status:"created",...}.
/// </summary>
public sealed class CreateRoomCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_room";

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
        if (PendingRoomCreation.IsQueued)
            return new { status = "processing", message = "Room creation in progress via Idling. Call create_room again immediately." };

        var doc       = uiDoc.Document;
        var x         = arguments.GetProperty("x_mm").GetDouble() / MillimetersPerFoot;
        var y         = arguments.GetProperty("y_mm").GetDouble() / MillimetersPerFoot;
        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var name      = arguments.TryGetProperty("name",       out var nm)  ? nm.GetString()  : null;
        var number    = arguments.TryGetProperty("number",     out var num) ? num.GetString()  : null;

        var level = ResolveLevel(doc, levelName);

        // Encolar creación vía OnIdling — la única ruta fiable en Revit 2027.
        // ExecutePendingRoomCreation activa el FloorPlan directamente (no usa PendingViewActivation).
        PendingRoomCreation.LevelName = level.Name;
        PendingRoomCreation.X_ft      = x;
        PendingRoomCreation.Y_ft      = y;
        PendingRoomCreation.Name      = name;
        PendingRoomCreation.Number    = number;
        PendingRoomCreation.IsQueued  = true;

        return new
        {
            status     = "queued",
            message    = "Room creation queued via Idling handler. Call create_room again immediately.",
            level_name = level.Name
        };
    }

    private static Level ResolveLevel(Document doc, string? name)
    {
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToList();
        if (levels.Count == 0) throw new InvalidOperationException("Active document has no levels.");
        if (string.IsNullOrWhiteSpace(name)) return levels.OrderBy(l => l.Elevation).First();
        return levels.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{name}' not found.");
    }


}
