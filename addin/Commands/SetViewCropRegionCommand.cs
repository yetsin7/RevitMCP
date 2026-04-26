using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Controla la región de recorte (Crop Region) de una vista.
/// Permite activar/desactivar el recorte y definir un rectángulo exacto en mm.
///
/// Parámetros:
///   view_id          (int) — ID de la vista.
///   crop_active      (bool, opcional) — activar/desactivar crop.
///   crop_visible     (bool, opcional) — mostrar/ocultar el contorno de crop.
///   min_x_mm, min_y_mm, max_x_mm, max_y_mm (number, opcional)
///       — rectángulo de recorte en coordenadas de modelo (mm).
/// </summary>
public sealed class SetViewCropRegionCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "set_view_crop_region";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var viewId = new ElementId(arguments.GetProperty("view_id").GetInt64());
        var view   = doc.GetElement(viewId) as View
            ?? throw new InvalidOperationException($"Element {viewId.Value} is not a View.");

        using var tx = new Transaction(doc, "MCP — Set View Crop Region");
        tx.Start();

        if (arguments.TryGetProperty("crop_active", out var cap))
            view.CropBoxActive  = cap.GetBoolean();

        if (arguments.TryGetProperty("crop_visible", out var cvp))
            view.CropBoxVisible = cvp.GetBoolean();

        bool boxSet = false;
        if (arguments.TryGetProperty("min_x_mm", out var minXp) &&
            arguments.TryGetProperty("min_y_mm", out var minYp) &&
            arguments.TryGetProperty("max_x_mm", out var maxXp) &&
            arguments.TryGetProperty("max_y_mm", out var maxYp))
        {
            var minX = minXp.GetDouble() / MmPerFoot;
            var minY = minYp.GetDouble() / MmPerFoot;
            var maxX = maxXp.GetDouble() / MmPerFoot;
            var maxY = maxYp.GetDouble() / MmPerFoot;

            var box = view.CropBox;
            box.Min = new XYZ(minX, minY, box.Min.Z);
            box.Max = new XYZ(maxX, maxY, box.Max.Z);
            view.CropBox    = box;
            view.CropBoxActive = true;
            boxSet = true;
        }

        tx.Commit();

        var cb = view.CropBox;
        return new
        {
            status       = "updated",
            view_id      = viewId.Value,
            crop_active  = view.CropBoxActive,
            crop_visible = view.CropBoxVisible,
            crop_box     = boxSet ? new
            {
                min_x_mm = cb.Min.X * MmPerFoot,
                min_y_mm = cb.Min.Y * MmPerFoot,
                max_x_mm = cb.Max.X * MmPerFoot,
                max_y_mm = cb.Max.Y * MmPerFoot,
            } : null
        };
    }
}
