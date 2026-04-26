using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea vigas estructurales entre pares de puntos.
/// Usa el tipo de familia indicado o el primero disponible.
///
/// Parámetros:
///   beams         (array) — [{x1,y1,x2,y2}] en mm, pares inicio-fin de cada viga.
///   family_type   (string, opcional) — nombre del tipo (p.ej. "Viga concreta rectangular : 300x600mm").
///   level_id      (int, opcional) — nivel al que pertenecen las vigas.
///   z_offset_mm   (number, default 0) — desplazamiento Z desde el nivel en mm.
/// </summary>
public sealed class CreateBeamCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "create_beam";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        if (!arguments.TryGetProperty("beams", out var beamsEl) ||
            beamsEl.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("'beams' array of {x1,y1,x2,y2} is required.");

        // Tipo de familia
        var typeName  = arguments.TryGetProperty("family_type", out var ftp) ? ftp.GetString() : null;
        var symbol    = FindSymbol(doc, typeName)
            ?? throw new InvalidOperationException($"No beam family type found{(typeName != null ? $" matching '{typeName}'" : "")}.");
        if (!symbol.IsActive) { symbol.Activate(); doc.Regenerate(); }

        // Nivel
        Level? level = null;
        if (arguments.TryGetProperty("level_id", out var lid))
            level = doc.GetElement(new ElementId(lid.GetInt64())) as Level;
        level ??= new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(l => l.Elevation)
            .FirstOrDefault();
        if (level is null)
            throw new InvalidOperationException("No levels found.");

        var zOffsetFt = (arguments.TryGetProperty("z_offset_mm", out var zp) ? zp.GetDouble() : 0) / MmPerFoot;
        var z         = level.Elevation + zOffsetFt;

        var created  = new List<object>();
        var warnings = new List<string>();

        using var tx = new Transaction(doc, "MCP — Create Beams");
        tx.Start();

        foreach (var seg in beamsEl.EnumerateArray())
        {
            try
            {
                var p1   = new XYZ(seg.GetProperty("x1").GetDouble() / MmPerFoot,
                                   seg.GetProperty("y1").GetDouble() / MmPerFoot, z);
                var p2   = new XYZ(seg.GetProperty("x2").GetDouble() / MmPerFoot,
                                   seg.GetProperty("y2").GetDouble() / MmPerFoot, z);
                var line = Line.CreateBound(p1, p2);
                var beam = doc.Create.NewFamilyInstance(line, symbol, level, StructuralType.Beam);
                created.Add(new { id = beam.Id.Value, x1 = p1.X * MmPerFoot, y1 = p1.Y * MmPerFoot,
                                                       x2 = p2.X * MmPerFoot, y2 = p2.Y * MmPerFoot });
            }
            catch (Exception ex) { warnings.Add(ex.Message); }
        }

        tx.Commit();

        return new
        {
            status      = "created",
            count       = created.Count,
            beams       = created,
            symbol_used = $"{symbol.Family.Name} : {symbol.Name}",
            warnings    = warnings.Count > 0 ? warnings : null
        };
    }

    private static FamilySymbol? FindSymbol(Document doc, string? typeName)
    {
        var symbols = new FilteredElementCollector(doc)
            .OfClass(typeof(FamilySymbol))
            .OfCategory(BuiltInCategory.OST_StructuralFraming)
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
