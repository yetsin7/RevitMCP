using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Detecta automáticamente todas las regiones cerradas por muros en el
/// nivel especificado y crea una habitación dentro de cada una. Usa
/// <c>Document.Create.NewRooms2</c>, que es el método nativo de Revit
/// para "place rooms automatically".
/// </summary>
public sealed class AutoCreateRoomsFromWallsCommand : IRevitCommand
{
    public string Name => "auto_create_rooms_from_walls";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var level = ResolveLevel(doc, levelName);

        ICollection<ElementId> created;
        using (var tx = new Transaction(doc, "MCP — Auto Create Rooms"))
        {
            tx.Start();
            created = doc.Create.NewRooms2(level);
            tx.Commit();
        }

        var rooms = created
            .Select(id => doc.GetElement(id) as Room)
            .Where(r => r is not null)
            .Select(r => new
            {
                id = r!.Id.Value,
                name = r.Name,
                number = r.Number,
                area_m2 = Math.Round(r.Area * 0.092903, 3)
            })
            .ToList<object>();

        return new { status = "created", count = rooms.Count, level = level.Name, rooms };
    }

    private static Level ResolveLevel(Document doc, string? name)
    {
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToList();
        if (levels.Count == 0) throw new InvalidOperationException("No levels in document.");
        if (string.IsNullOrWhiteSpace(name)) return levels.OrderBy(l => l.Elevation).First();
        return levels.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{name}' not found.");
    }
}
