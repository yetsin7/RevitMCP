using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Distribuye y alinea viewports en una lámina en forma de cuadrícula.
/// Calcula automáticamente las posiciones basándose en el tamaño del papel
/// y los márgenes definidos.
///
/// Parámetros:
///   sheet_id       (int) — lámina destino.
///   viewport_ids   ([int]) — IDs de viewports a organizar.
///   columns        (int, default 2) — columnas en la cuadrícula.
///   margin_mm      (number, default 10) — margen exterior en mm.
///   gap_mm         (number, default 8) — separación entre viewports en mm.
///   start_x_mm     (number, default margin) — X inicial del área de viewports.
///   start_y_mm     (number, default margin) — Y inicial (desde abajo).
/// </summary>
public sealed class AlignViewportsOnSheetCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "align_viewports_on_sheet";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var sheetId = new ElementId(arguments.GetProperty("sheet_id").GetInt64());
        var sheet   = doc.GetElement(sheetId) as ViewSheet
            ?? throw new InvalidOperationException("sheet_id is not a ViewSheet.");

        var vpIds = arguments.GetProperty("viewport_ids")
            .EnumerateArray()
            .Select(e => new ElementId(e.GetInt64()))
            .ToList();

        int columns   = arguments.TryGetProperty("columns",   out var cp) ? cp.GetInt32() : 2;
        double margin = arguments.TryGetProperty("margin_mm", out var mp) ? mp.GetDouble() : 10.0;
        double gap    = arguments.TryGetProperty("gap_mm",    out var gp) ? gp.GetDouble() : 8.0;

        double startX = arguments.TryGetProperty("start_x_mm", out var sxp) ? sxp.GetDouble() : margin;
        double startY = arguments.TryGetProperty("start_y_mm", out var syp) ? syp.GetDouble() : margin;

        // Obtener bounding boxes de los viewports para calcular tamaños
        var vpData = vpIds.Select(id =>
        {
            var vp = doc.GetElement(id) as Viewport;
            if (vp is null) return null;
            var box = vp.GetBoxOutline();
            double wFt = box.MaximumPoint.X - box.MinimumPoint.X;
            double hFt = box.MaximumPoint.Y - box.MinimumPoint.Y;
            return new { Id = id, WidthFt = wFt, HeightFt = hFt };
        }).Where(x => x != null).ToList();

        if (vpData.Count == 0)
            return new { status = "error", message = "No valid viewports found." };

        double maxW = vpData.Max(v => v!.WidthFt);
        double maxH = vpData.Max(v => v!.HeightFt);
        double gapFt = gap * MmToFt;

        using var tx = new Transaction(doc, "MCP — Align Viewports");
        tx.Start();

        var moved = new List<object>();
        for (int i = 0; i < vpData.Count; i++)
        {
            var v = vpData[i]!;
            int row = i / columns;
            int col = i % columns;

            double xFt = startX * MmToFt + col * (maxW + gapFt);
            double yFt = startY * MmToFt + row * (maxH + gapFt);

            // Revit coloca el viewport por su centro
            double cx = xFt + v.WidthFt / 2.0;
            double cy = yFt + v.HeightFt / 2.0;

            var vp = doc.GetElement(v.Id) as Viewport;
            if (vp is null) continue;

            var current = vp.GetBoxCenter();
            var delta   = new XYZ(cx - current.X, cy - current.Y, 0);
            ElementTransformUtils.MoveElement(doc, v.Id, delta);

            moved.Add(new
            {
                viewport_id = v.Id.Value,
                x_mm = Math.Round(cx / MmToFt, 0),
                y_mm = Math.Round(cy / MmToFt, 0)
            });
        }

        tx.Commit();

        return new { status = "done", moved_count = moved.Count, viewports = moved };
    }
}
