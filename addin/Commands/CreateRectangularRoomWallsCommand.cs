using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea los 4 muros de una habitación rectangular dada por su esquina
/// inferior izquierda y dimensiones (mm). Conveniencia para no tener que
/// pasarle 4 pares de coordenadas a <c>create_wall_chain</c>.
/// </summary>
public sealed class CreateRectangularRoomWallsCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_rectangular_room_walls";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var x = arguments.GetProperty("x_mm").GetDouble() / MillimetersPerFoot;
        var y = arguments.GetProperty("y_mm").GetDouble() / MillimetersPerFoot;
        var width = arguments.GetProperty("width_mm").GetDouble() / MillimetersPerFoot;
        var depth = arguments.GetProperty("depth_mm").GetDouble() / MillimetersPerFoot;
        var heightMm = arguments.TryGetProperty("height_mm", out var h) ? h.GetDouble() : 3000.0;
        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;

        var level = ResolveLevel(doc, levelName);
        var heightFeet = heightMm / MillimetersPerFoot;

        var corners = new[]
        {
            new XYZ(x, y, 0),
            new XYZ(x + width, y, 0),
            new XYZ(x + width, y + depth, 0),
            new XYZ(x, y + depth, 0)
        };

        var ids = new List<long>();
        using (var tx = new Transaction(doc, "MCP — Create Rectangular Room"))
        {
            tx.Start();
            for (int i = 0; i < 4; i++)
            {
                var line = Line.CreateBound(corners[i], corners[(i + 1) % 4]);
                var wall = Wall.Create(doc, line, level.Id, structural: false);
                wall.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM)?.Set(heightFeet);
                ids.Add(wall.Id.Value);
            }
            tx.Commit();
        }

        return new { status = "created", wall_ids = ids, level = level.Name, width_mm = width * MillimetersPerFoot, depth_mm = depth * MillimetersPerFoot };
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
