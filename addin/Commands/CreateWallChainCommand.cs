using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una cadena de muros conectados a partir de una lista de puntos
/// (mm). Si <c>closed</c> es true, cierra la cadena conectando el último
/// punto con el primero.
/// </summary>
public sealed class CreateWallChainCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_wall_chain";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var points = arguments.GetProperty("points");
        if (points.GetArrayLength() < 2)
        {
            throw new ArgumentException("Argument 'points' must contain at least 2 points.");
        }

        var heightMm = arguments.TryGetProperty("height_mm", out var h) ? h.GetDouble() : 3000.0;
        var closed = arguments.TryGetProperty("closed", out var c) && c.GetBoolean();
        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;

        var level = ResolveLevel(doc, levelName);
        var heightFeet = heightMm / MillimetersPerFoot;

        var xyzPoints = points.EnumerateArray().Select(p => new XYZ(
            p.GetProperty("x_mm").GetDouble() / MillimetersPerFoot,
            p.GetProperty("y_mm").GetDouble() / MillimetersPerFoot,
            0)).ToList();

        var createdIds = new List<long>();
        using (var tx = new Transaction(doc, "MCP — Create Wall Chain"))
        {
            tx.Start();
            for (int i = 0; i < xyzPoints.Count - 1; i++)
            {
                createdIds.Add(CreateWallSegment(doc, xyzPoints[i], xyzPoints[i + 1], level, heightFeet));
            }
            if (closed)
            {
                createdIds.Add(CreateWallSegment(doc, xyzPoints[^1], xyzPoints[0], level, heightFeet));
            }
            tx.Commit();
        }

        return new { status = "created", count = createdIds.Count, wall_ids = createdIds, level = level.Name };
    }

    private static long CreateWallSegment(Document doc, XYZ start, XYZ end, Level level, double heightFeet)
    {
        var line = Line.CreateBound(start, end);
        var wall = Wall.Create(doc, line, level.Id, structural: false);
        wall.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM)?.Set(heightFeet);
        return wall.Id.Value;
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
