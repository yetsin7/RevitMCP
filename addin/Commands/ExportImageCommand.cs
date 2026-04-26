using System.IO;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Exporta una vista como imagen PNG o JPG.
///
/// Parámetros:
///   view_id       (int, opcional) — vista a exportar; usa la activa si se omite.
///   output_path   (string, opcional) — ruta del archivo de salida.
///   format        (string, default "PNG") — "PNG" o "JPG".
///   pixel_width   (int, default 1920) — ancho en píxeles.
///   zoom_type     (string, default "FitToPage") — "FitToPage" o "Zoom".
///   zoom_percent  (int, default 100) — porcentaje de zoom si zoom_type=Zoom.
/// </summary>
public sealed class ExportImageCommand : IRevitCommand
{
    public string Name => "export_image";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;

        ElementId viewId = uiDoc.ActiveView.Id;
        if (arguments.TryGetProperty("view_id", out var vidp))
            viewId = new ElementId(vidp.GetInt64());

        var view = doc.GetElement(viewId) as View
            ?? throw new InvalidOperationException("view_id is not a View.");

        bool isPng = !arguments.TryGetProperty("format", out var fp)
            || fp.GetString()?.Equals("JPG", StringComparison.OrdinalIgnoreCase) != true;

        int width = arguments.TryGetProperty("pixel_width", out var wp) ? wp.GetInt32() : 1920;

        string outputPath;
        if (arguments.TryGetProperty("output_path", out var opp) && !string.IsNullOrWhiteSpace(opp.GetString()))
        {
            outputPath = opp.GetString()!;
        }
        else
        {
            var projDir = Path.GetDirectoryName(doc.PathName) ?? Path.GetTempPath();
            var imgDir  = Path.Combine(projDir, "IMG_Export");
            Directory.CreateDirectory(imgDir);
            var safeName = string.Join("_", view.Name.Split(Path.GetInvalidFileNameChars()));
            outputPath = Path.Combine(imgDir, safeName + (isPng ? ".png" : ".jpg"));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        var opts = new ImageExportOptions
        {
            ExportRange             = ExportRange.SetOfViews,
            FilePath                = outputPath,
            HLRandWFViewsFileType   = isPng ? ImageFileType.PNG : ImageFileType.JPEGLossless,
            ImageResolution         = ImageResolution.DPI_150,
            PixelSize               = width,
            FitDirection            = FitDirectionType.Horizontal,
            ZoomType                = ZoomFitType.FitToPage,
        };
        opts.SetViewsAndSheets(new List<ElementId> { viewId });

        doc.ExportImage(opts);

        return new
        {
            status      = "exported",
            view_id     = viewId.Value,
            view_name   = view.Name,
            output_path = outputPath,
            format      = isPng ? "PNG" : "JPG",
            pixel_width = width
        };
    }
}
