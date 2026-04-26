using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una región rellena (FilledRegion / tramado) en la vista indicada.
/// El contorno se define como un polígono cerrado de puntos en mm.
///
/// Parámetros:
///   view_id      (int, opcional) — vista destino; usa la activa si se omite.
///   boundary     (array de {x,y}) — vértices del polígono en mm (se cierra automáticamente).
///   region_type  (string, opcional) — nombre del tipo de región rellena.
/// </summary>
public sealed class CreateFilledRegionCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "create_filled_region";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc   = uiDoc.Document;

        View view;
        if (arguments.TryGetProperty("view_id", out var vidProp))
        {
            view = doc.GetElement(new ElementId(vidProp.GetInt64())) as View
                ?? throw new InvalidOperationException("view_id is not a View.");
        }
        else
        {
            view = uiDoc.ActiveView;
        }

        if (!arguments.TryGetProperty("boundary", out var boundEl) ||
            boundEl.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("'boundary' array of {x,y} points is required.");

        var pts = boundEl.EnumerateArray()
            .Select(e => new XYZ(e.GetProperty("x").GetDouble() / MmPerFoot,
                                 e.GetProperty("y").GetDouble() / MmPerFoot, 0))
            .ToList();

        if (pts.Count < 3)
            throw new ArgumentException("boundary must have at least 3 points.");

        // Resolver tipo de región rellena
        FilledRegionType? regionType = null;
        if (arguments.TryGetProperty("region_type", out var rtp))
        {
            var typeName = rtp.GetString() ?? "";
            regionType = new FilteredElementCollector(doc)
                .OfClass(typeof(FilledRegionType))
                .Cast<FilledRegionType>()
                .FirstOrDefault(t => string.Equals(t.Name, typeName, StringComparison.OrdinalIgnoreCase));
        }

        // Usar el primer tipo disponible si no se especificó o no se encontró
        regionType ??= new FilteredElementCollector(doc)
            .OfClass(typeof(FilledRegionType))
            .Cast<FilledRegionType>()
            .FirstOrDefault();

        if (regionType is null)
            throw new InvalidOperationException("No FilledRegionType available in the project.");

        // Construir CurveLoop cerrado
        var loop = new CurveLoop();
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            if (a.DistanceTo(b) > 1e-6)
                loop.Append(Line.CreateBound(a, b));
        }

        FilledRegion region;
        using var tx = new Transaction(doc, "MCP — Create Filled Region");
        tx.Start();
        region = FilledRegion.Create(doc, regionType.Id, view.Id, new List<CurveLoop> { loop });
        tx.Commit();

        return new
        {
            status    = "created",
            region_id = region.Id.Value,
            type_name = regionType.Name,
            view_id   = view.Id.Value
        };
    }
}
