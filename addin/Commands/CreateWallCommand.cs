using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un muro recto entre dos puntos en el plano XY. Las coordenadas
/// llegan en milímetros y se convierten a pies (unidad interna de Revit).
/// Si se provee wall_type_id se usa el overload completo de Wall.Create
/// que acepta tipo explícito; de lo contrario usa el tipo activo del documento.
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

        // wall_type_id puede ser un int o long según el modelo
        ElementId? wallTypeId = null;
        if (arguments.TryGetProperty("wall_type_id", out var wt))
            wallTypeId = new ElementId(wt.GetInt64());

        var level = ResolveLevel(doc, levelName);
        var heightFeet = heightMm / MillimetersPerFoot;
        var line = Line.CreateBound(new XYZ(x1, y1, 0), new XYZ(x2, y2, 0));

        long createdId;
        string finalTypeName;

        using (var tx = new Transaction(doc, "MCP — Create Wall"))
        {
            tx.Start();

            Wall wall;
            if (wallTypeId != null && doc.GetElement(wallTypeId) is WallType wtype)
            {
                // Overload con tipo explícito: crea el muro con el tipo correcto desde el inicio
                wall = Wall.Create(doc, line, wallTypeId, level.Id, heightFeet, 0, false, false);
                finalTypeName = wtype.Name;
            }
            else
            {
                // Sin tipo: usa el tipo activo; permite sobrescribir altura después
                wall = Wall.Create(doc, line, level.Id, structural: false);
                var heightParam = wall.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM);
                heightParam?.Set(heightFeet);
                finalTypeName = (doc.GetElement(wall.GetTypeId()) as WallType)?.Name ?? "default";
            }

            createdId = wall.Id.Value;
            tx.Commit();
        }

        return new
        {
            status = "created",
            wall_id = createdId,
            level = level.Name,
            wall_type = finalTypeName,
            height_mm = heightMm
        };
    }

    private static double ReadDoubleMm(JsonElement args, string field)
    {
        if (!args.TryGetProperty(field, out var element))
            throw new ArgumentException($"Argument '{field}' is required.");
        return element.GetDouble() / MillimetersPerFoot;
    }

    private static Level ResolveLevel(Document doc, string? requestedName)
    {
        var levels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .ToList();

        if (levels.Count == 0)
            throw new InvalidOperationException("Active document has no levels.");

        if (!string.IsNullOrWhiteSpace(requestedName))
        {
            var match = levels.FirstOrDefault(l => string.Equals(l.Name, requestedName, StringComparison.OrdinalIgnoreCase));
            if (match is null)
                throw new InvalidOperationException($"Level '{requestedName}' not found.");
            return match;
        }

        return levels.OrderBy(l => l.Elevation).First();
    }
}
