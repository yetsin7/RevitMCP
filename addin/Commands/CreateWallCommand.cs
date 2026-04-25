using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un muro recto entre dos puntos en el plano XY. Las coordenadas
/// llegan en milímetros (sistema esperado por el usuario) y se convierten
/// a pies, que es la unidad interna de Revit.
/// </summary>
public sealed class CreateWallCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_wall";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document. Open or create a project first.");

        var x1 = ReadDoubleMm(arguments, "x1");
        var y1 = ReadDoubleMm(arguments, "y1");
        var x2 = ReadDoubleMm(arguments, "x2");
        var y2 = ReadDoubleMm(arguments, "y2");
        var heightMm = arguments.TryGetProperty("height_mm", out var h) ? h.GetDouble() : 3000.0;
        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;

        var level = ResolveLevel(doc, levelName);
        var heightFeet = heightMm / MillimetersPerFoot;
        var line = Line.CreateBound(new XYZ(x1, y1, 0), new XYZ(x2, y2, 0));

        ElementId wallId;
        using (var tx = new Transaction(doc, "MCP — Create Wall"))
        {
            tx.Start();
            var wall = Wall.Create(doc, line, level.Id, structural: false);

            // Sobrescribe la altura del muro con el valor solicitado.
            var heightParam = wall.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM);
            heightParam?.Set(heightFeet);

            wallId = wall.Id;
            tx.Commit();
        }

        return new
        {
            status = "created",
            wall_id = wallId.Value,
            level = level.Name,
            height_mm = heightMm
        };
    }

    /// <summary>Lee una coordenada en mm desde JSON y la convierte a pies (interno de Revit).</summary>
    private static double ReadDoubleMm(JsonElement args, string field)
    {
        if (!args.TryGetProperty(field, out var element))
        {
            throw new ArgumentException($"Argument '{field}' is required.");
        }
        return element.GetDouble() / MillimetersPerFoot;
    }

    /// <summary>Resuelve el nivel por nombre o devuelve el más bajo si no se especifica.</summary>
    private static Level ResolveLevel(Document doc, string? requestedName)
    {
        var levels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .ToList();

        if (levels.Count == 0)
        {
            throw new InvalidOperationException("Active document has no levels.");
        }

        if (!string.IsNullOrWhiteSpace(requestedName))
        {
            var match = levels.FirstOrDefault(l => string.Equals(l.Name, requestedName, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                throw new InvalidOperationException($"Level '{requestedName}' not found.");
            }
            return match;
        }

        return levels.OrderBy(l => l.Elevation).First();
    }
}
