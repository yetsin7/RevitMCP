using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Dibuja líneas de detalle 2D en la vista activa (o en la vista indicada).
/// Las coordenadas son en mm en el sistema de coordenadas del modelo.
/// Soporta líneas individuales y polilíneas (array de puntos).
///
/// Parámetros:
///   view_id         (int, opcional) — vista destino; usa la activa si se omite.
///   lines           (array) — array de segmentos [{x1,y1,x2,y2}] en mm.
///   polyline        (array de {x,y}) — polilínea continua en mm.
///   line_style_name (string, opcional) — nombre del estilo de línea.
/// </summary>
public sealed class CreateDetailLineCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "create_detail_line";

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

        if (!view.CanBePrinted)
            throw new InvalidOperationException("La vista no admite elementos de detalle.");

        // Resolver estilo de línea
        GraphicsStyle? lineStyle = null;
        if (arguments.TryGetProperty("line_style_name", out var lsp))
        {
            var styleName = lsp.GetString() ?? "";
            lineStyle = new FilteredElementCollector(doc)
                .OfClass(typeof(GraphicsStyle))
                .Cast<GraphicsStyle>()
                .FirstOrDefault(s => string.Equals(s.Name, styleName, StringComparison.OrdinalIgnoreCase));
        }

        var created  = new List<long>();
        var warnings = new List<string>();

        using var tx = new Transaction(doc, "MCP — Create Detail Lines");
        tx.Start();

        // Segmentos individuales [{x1,y1,x2,y2}]
        if (arguments.TryGetProperty("lines", out var linesEl) &&
            linesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var seg in linesEl.EnumerateArray())
            {
                try
                {
                    var p1 = new XYZ(seg.GetProperty("x1").GetDouble() / MmPerFoot,
                                     seg.GetProperty("y1").GetDouble() / MmPerFoot, 0);
                    var p2 = new XYZ(seg.GetProperty("x2").GetDouble() / MmPerFoot,
                                     seg.GetProperty("y2").GetDouble() / MmPerFoot, 0);

                    if (p1.DistanceTo(p2) < 1e-6) continue;
                    var dl = doc.Create.NewDetailCurve(view, Line.CreateBound(p1, p2));
                    if (lineStyle != null) dl.LineStyle = lineStyle;
                    created.Add(dl.Id.Value);
                }
                catch (Exception ex) { warnings.Add($"Segment: {ex.Message}"); }
            }
        }

        // Polilínea continua [{x,y},...]
        if (arguments.TryGetProperty("polyline", out var polyEl) &&
            polyEl.ValueKind == JsonValueKind.Array)
        {
            var pts = polyEl.EnumerateArray()
                .Select(e => new XYZ(e.GetProperty("x").GetDouble() / MmPerFoot,
                                     e.GetProperty("y").GetDouble() / MmPerFoot, 0))
                .ToList();

            for (int i = 0; i < pts.Count - 1; i++)
            {
                try
                {
                    if (pts[i].DistanceTo(pts[i + 1]) < 1e-6) continue;
                    var dl = doc.Create.NewDetailCurve(view, Line.CreateBound(pts[i], pts[i + 1]));
                    if (lineStyle != null) dl.LineStyle = lineStyle;
                    created.Add(dl.Id.Value);
                }
                catch (Exception ex) { warnings.Add($"Polyline seg {i}: {ex.Message}"); }
            }
        }

        tx.Commit();

        return new
        {
            status   = "created",
            count    = created.Count,
            line_ids = created,
            warnings = warnings.Count > 0 ? warnings : null
        };
    }
}
