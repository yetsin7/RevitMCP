using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una habitación (Room) en un punto del nivel especificado.
/// Para que la habitación tenga área correcta debe estar dentro de un
/// recinto cerrado por muros o separadores de habitación.
/// </summary>
public sealed class CreateRoomCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_room";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var x = arguments.GetProperty("x_mm").GetDouble() / MillimetersPerFoot;
        var y = arguments.GetProperty("y_mm").GetDouble() / MillimetersPerFoot;
        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var name = arguments.TryGetProperty("name", out var nm) ? nm.GetString() : null;
        var number = arguments.TryGetProperty("number", out var num) ? num.GetString() : null;

        var level = ResolveLevel(doc, levelName);

        Room room;
        using (var tx = new Transaction(doc, "MCP — Create Room"))
        {
            tx.Start();
            room = doc.Create.NewRoom(level, new UV(x, y));
            if (!string.IsNullOrWhiteSpace(name)) room.Name = name;
            if (!string.IsNullOrWhiteSpace(number)) room.Number = number;
            tx.Commit();
        }

        return new
        {
            status = "created",
            room_id = room.Id.Value,
            name = room.Name,
            number = room.Number,
            level = level.Name,
            area_m2 = Math.Round(room.Area * 0.092903, 3)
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
