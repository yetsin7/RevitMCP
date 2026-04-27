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

        // Registrar el directorio MCP_Views para limpieza al cerrar Revit
        var outDir = Path.GetDirectoryName(outputPath)!;
        if (outDir.EndsWith("MCP_Views", StringComparison.OrdinalIgnoreCase))
            ModelChangeTracker.TrackDirectory(outDir);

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

        // Revit añade " - {ViewName}.ext" al FilePath base; resolver el archivo real
        var ext        = isPng ? ".png" : ".jpg";
        var baseName   = Path.GetFileNameWithoutExtension(outputPath);
        var actualPath = ResolveExportedFile(outDir, baseName, ext, outputPath);

        ModelChangeTracker.TrackFile(actualPath);

        return new
        {
            status      = "exported",
            view_id     = viewId.Value,
            view_name   = view.Name,
            output_path = actualPath,
            format      = isPng ? "PNG" : "JPG",
            pixel_width = width
        };
    }

    // Revit puede exportar como "{baseName}.ext" o "{baseName} - {ViewName}.ext".
    // Devuelve la ruta real del archivo exportado más reciente que coincida.
    // Revit puede añadir " - {ViewName}.ext" y a veces cambia la extensión (png→jpg).
    // Busca por nombre base con cualquier extensión de imagen.
    private static string ResolveExportedFile(string dir, string baseName, string ext, string fallback)
    {
        if (File.Exists(fallback)) return fallback;

        var searchDirs = new[] { dir, Path.GetDirectoryName(dir) ?? dir };
        foreach (var searchDir in searchDirs)
        {
            if (!Directory.Exists(searchDir)) continue;
            var candidates = new List<string>();
            foreach (var pattern in new[] { $"{baseName}*{ext}", $"{baseName}*.jpg", $"{baseName}*.png" })
                candidates.AddRange(Directory.GetFiles(searchDir, pattern));

            if (candidates.Count > 0)
                return candidates.OrderByDescending(File.GetLastWriteTime).First();
        }
        return fallback;
    }
}
