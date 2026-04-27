using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una barandilla (Railing) siguiendo un recorrido de puntos.
/// Útil para escaleras, balcones y terrazas.
///
/// Parámetros:
///   path         (array de {x,y}) — puntos del recorrido en mm.
///   level_id     (int, opcional) — nivel base de la barandilla.
///   railing_type (string, opcional) — nombre del tipo de barandilla.
///   host_stair_id (int, opcional) — ID de la escalera anfitriona.
/// </summary>
public sealed class CreateRailingCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "create_railing";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        if (!arguments.TryGetProperty("path", out var pathEl) ||
            pathEl.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("'path' array of {x,y} points is required.");

        var pts = pathEl.EnumerateArray()
            .Select(e => new XYZ(e.GetProperty("x").GetDouble() / MmPerFoot,
                                 e.GetProperty("y").GetDouble() / MmPerFoot, 0))
            .ToList();

        if (pts.Count < 2)
            throw new ArgumentException("path must have at least 2 points.");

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

        // Tipo de barandilla
        RailingType? railingType = null;
        if (arguments.TryGetProperty("railing_type", out var rtp))
        {
            var name = rtp.GetString() ?? "";
            railingType = new FilteredElementCollector(doc)
                .OfClass(typeof(RailingType))
                .Cast<RailingType>()
                .FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        }
        railingType ??= new FilteredElementCollector(doc)
            .OfClass(typeof(RailingType))
            .Cast<RailingType>()
            .FirstOrDefault();
        if (railingType is null)
            throw new InvalidOperationException("No RailingType found in document.");

        // Construir CurveLoop del recorrido
        var loop = new CurveLoop();
        for (int i = 0; i < pts.Count - 1; i++)
        {
            var a = new XYZ(pts[i].X, pts[i].Y, level.Elevation);
            var b = new XYZ(pts[i+1].X, pts[i+1].Y, level.Elevation);
            if (a.DistanceTo(b) > 1e-6)
                loop.Append(Line.CreateBound(a, b));
        }

        // Escalera anfitriona opcional
        ElementId? stairId = null;
        if (arguments.TryGetProperty("host_stair_id", out var sid))
            stairId = new ElementId(sid.GetInt64());

        Railing railing;
        using var tx = new Transaction(doc, "MCP — Create Railing");
        tx.Start();

        // Railing.Create siempre recibe level.Id como anfitrión; stairId se ignora
        // en la firma porque la API no acepta un Stairs como baseLevelId.
        railing = Railing.Create(doc, loop, railingType.Id, level.Id);

        tx.Commit();

        return new
        {
            status      = "created",
            railing_id  = railing.Id.Value,
            type_used   = railingType.Name,
            level       = level.Name,
            point_count = pts.Count
        };
    }
}
