using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Coloca automáticamente una ventana en el centro de cada muro indicado.
/// Si se omiten <c>wall_ids</c>, procesa todos los muros del nivel
/// indicado. Misma heurística que auto_place_doors — solo distribución
/// uniforme; análisis arquitectónico real queda para Fase 5.
/// </summary>
public sealed class AutoPlaceWindowsCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "auto_place_windows";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var typeId = new ElementId(arguments.GetProperty("window_type_id").GetInt64());
        if (doc.GetElement(typeId) is not FamilySymbol symbol)
        {
            throw new InvalidOperationException($"Element {typeId.Value} is not a FamilySymbol.");
        }

        var sillHeightMm = arguments.TryGetProperty("sill_height_mm", out var sh) ? sh.GetDouble() : 900.0;
        var walls = ResolveTargetWalls(doc, arguments);

        var placedIds = new List<long>();
        var skipped = new List<long>();

        using (var tx = new Transaction(doc, "MCP — Auto Place Windows"))
        {
            tx.Start();
            if (!symbol.IsActive) symbol.Activate();
            doc.Regenerate();

            foreach (var wall in walls)
            {
                if (doc.GetElement(wall.LevelId) is not Level level || wall.Location is not LocationCurve lc)
                {
                    skipped.Add(wall.Id.Value);
                    continue;
                }
                try
                {
                    var midXY = lc.Curve.Evaluate(0.5, true);
                    var insertion = new XYZ(midXY.X, midXY.Y, level.Elevation + sillHeightMm / MillimetersPerFoot);
                    var window = doc.Create.NewFamilyInstance(insertion, symbol, wall, level, StructuralType.NonStructural);
                    placedIds.Add(window.Id.Value);
                }
                catch
                {
                    skipped.Add(wall.Id.Value);
                }
            }
            tx.Commit();
        }

        return new { status = "done", placed_count = placedIds.Count, window_ids = placedIds, skipped_wall_ids = skipped };
    }

    private static List<Wall> ResolveTargetWalls(Document doc, JsonElement args)
    {
        if (args.TryGetProperty("wall_ids", out var walls) && walls.ValueKind == JsonValueKind.Array && walls.GetArrayLength() > 0)
        {
            return walls.EnumerateArray()
                .Select(e => doc.GetElement(new ElementId(e.GetInt64())) as Wall)
                .Where(w => w is not null).Cast<Wall>().ToList();
        }
        var levelName = args.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;
        var collector = new FilteredElementCollector(doc).OfClass(typeof(Wall)).Cast<Wall>();
        if (!string.IsNullOrWhiteSpace(levelName))
        {
            var level = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                .FirstOrDefault(l => string.Equals(l.Name, levelName, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"Level '{levelName}' not found.");
            collector = collector.Where(w => w.LevelId == level.Id);
        }
        return collector.ToList();
    }
}
