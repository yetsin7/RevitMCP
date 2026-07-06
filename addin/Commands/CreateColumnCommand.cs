using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Coloca columnas estructurales o arquitectónicas.
/// Busca el tipo de familia indicado (o el primero disponible) y crea
/// instancias en los puntos especificados.
///
/// Parámetros:
///   points         (array de {x,y}) — posiciones en mm.
///   family_type    (string, opcional) — nombre exacto del tipo de familia.
///   base_level_id  (int, opcional) — nivel base; usa el primero si se omite.
///   top_level_id   (int, opcional) — nivel superior.
///   height_mm      (number, opcional) — altura si no se usa top_level.
///   structural     (bool, default false) — columna estructural vs arquitectónica.
/// </summary>
public sealed class CreateColumnCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "create_column";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        if (!arguments.TryGetProperty("points", out var ptsEl) ||
            ptsEl.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("'points' array of {x,y} is required.");

        var isStructural = arguments.TryGetProperty("structural", out var sp) && sp.GetBoolean();

        var cat = isStructural
            ? BuiltInCategory.OST_StructuralColumns
            : BuiltInCategory.OST_Columns;

        // Buscar FamilySymbol
        var typeName = arguments.TryGetProperty("family_type", out var ftp) ? ftp.GetString() : null;
        var symbol   = FindSymbol(doc, cat, typeName);
        if (symbol is null)
            throw new InvalidOperationException($"No column family type found{(typeName != null ? $" matching '{typeName}'" : "")}.");

        // Nivel base
        Level? baseLevel = null;
        if (arguments.TryGetProperty("base_level_id", out var blp))
        {
            baseLevel = doc.GetElement(new ElementId(blp.GetInt64())) as Level;
        }
        baseLevel ??= new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(l => l.Elevation)
            .FirstOrDefault();
        if (baseLevel is null)
            throw new InvalidOperationException("No levels found in document.");

        // Nivel superior opcional
        Level? topLevel = null;
        if (arguments.TryGetProperty("top_level_id", out var tlp))
            topLevel = doc.GetElement(new ElementId(tlp.GetInt64())) as Level;

        var created  = new List<object>();
        var warnings = new List<string>();

        var pts = ptsEl.EnumerateArray()
            .Select(e => new XYZ(e.GetProperty("x").GetDouble() / MmPerFoot,
                                 e.GetProperty("y").GetDouble() / MmPerFoot, 0))
            .ToList();

        using var tx = new Transaction(doc, "MCP — Create Columns");
        tx.Start();

        if (!symbol.IsActive)
        {
            symbol.Activate();
            doc.Regenerate();
        }

        foreach (var pt in pts)
        {
            try
            {
                FamilyInstance col;
                if (isStructural)
                {
                    col = doc.Create.NewFamilyInstance(
                        pt, symbol, baseLevel, StructuralType.Column);
                }
                else
                {
                    col = doc.Create.NewFamilyInstance(
                        pt, symbol, baseLevel, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                }

                // Asignar nivel superior si se proporcionó
                if (topLevel != null)
                {
                    var topParam = col.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM);
                    topParam?.Set(topLevel.Id);
                }
                else if (arguments.TryGetProperty("height_mm", out var hp))
                {
                    var heightFt = hp.GetDouble() / MmPerFoot;
                    var topElevParam = col.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM);
                    topElevParam?.Set(heightFt);
                }

                created.Add(new { id = col.Id.Value, x_mm = pt.X * MmPerFoot, y_mm = pt.Y * MmPerFoot });
            }
            catch (Exception ex)
            {
                warnings.Add($"({pt.X * MmPerFoot:0},{pt.Y * MmPerFoot:0}): {ex.Message}");
            }
        }

        tx.Commit();

        return new
        {
            status      = "created",
            count       = created.Count,
            columns     = created,
            symbol_used = symbol.Family.Name + " : " + symbol.Name,
            warnings    = warnings.Count > 0 ? warnings : null
        };
    }

    private static FamilySymbol? FindSymbol(Document doc, BuiltInCategory cat, string? typeName)
    {
        var symbols = new FilteredElementCollector(doc)
            .OfClass(typeof(FamilySymbol))
            .OfCategory(cat)
            .Cast<FamilySymbol>();

        if (!string.IsNullOrWhiteSpace(typeName))
        {
            var match = symbols.FirstOrDefault(s =>
                string.Equals($"{s.Family.Name} : {s.Name}", typeName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s.Name, typeName, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }

        return symbols.FirstOrDefault();
    }
}
