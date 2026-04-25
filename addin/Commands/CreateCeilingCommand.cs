using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un cielo (Ceiling) a partir de un contorno cerrado en planta
/// (mm). Usa el primer CeilingType disponible si no se especifica uno.
/// </summary>
public sealed class CreateCeilingCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_ceiling";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var boundary = arguments.GetProperty("boundary");
        if (boundary.GetArrayLength() < 3)
        {
            throw new ArgumentException("Boundary must contain at least 3 points.");
        }

        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var ceilingTypeName = arguments.TryGetProperty("ceiling_type_name", out var ctn) ? ctn.GetString() : null;
        var heightOffsetMm = arguments.TryGetProperty("height_offset_mm", out var ho) ? ho.GetDouble() : 2700.0;

        var level = ResolveLevel(doc, levelName);
        var ceilingType = ResolveCeilingType(doc, ceilingTypeName);
        var curveLoop = BuildCurveLoop(boundary, level.Elevation);

        Ceiling ceiling;
        using (var tx = new Transaction(doc, "MCP — Create Ceiling"))
        {
            tx.Start();
            ceiling = Ceiling.Create(doc, new List<CurveLoop> { curveLoop }, ceilingType.Id, level.Id);
            ceiling.get_Parameter(BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM)?.Set(heightOffsetMm / MillimetersPerFoot);
            tx.Commit();
        }

        return new { status = "created", ceiling_id = ceiling.Id.Value, ceiling_type = ceilingType.Name, level = level.Name };
    }

    private static CurveLoop BuildCurveLoop(JsonElement boundary, double elevation)
    {
        var pts = boundary.EnumerateArray().Select(p => new XYZ(
            p.GetProperty("x_mm").GetDouble() / MillimetersPerFoot,
            p.GetProperty("y_mm").GetDouble() / MillimetersPerFoot,
            elevation)).ToList();
        var loop = new CurveLoop();
        for (int i = 0; i < pts.Count; i++)
        {
            loop.Append(Line.CreateBound(pts[i], pts[(i + 1) % pts.Count]));
        }
        return loop;
    }

    private static Level ResolveLevel(Document doc, string? name)
    {
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToList();
        if (levels.Count == 0) throw new InvalidOperationException("No levels in document.");
        if (string.IsNullOrWhiteSpace(name)) return levels.OrderBy(l => l.Elevation).First();
        return levels.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{name}' not found.");
    }

    private static CeilingType ResolveCeilingType(Document doc, string? name)
    {
        var types = new FilteredElementCollector(doc).OfClass(typeof(CeilingType)).Cast<CeilingType>().ToList();
        if (types.Count == 0) throw new InvalidOperationException("No ceiling types available.");
        if (string.IsNullOrWhiteSpace(name)) return types.First();
        return types.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Ceiling type '{name}' not found.");
    }
}
