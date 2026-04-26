using System.IO;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Exporta vistas/láminas a PDF con soporte de tamaño de papel (A0-A4, Letter).
/// Si no se indican ids exporta TODAS las láminas del proyecto.
/// Genera un archivo por lámina o un PDF combinado según combine_files.
///
/// Parámetros:
///   folder        (string, opcional) — carpeta de salida.
///   file_name     (string, default "RevitExport") — nombre base del archivo.
///   view_ids      (array de int, opcional) — láminas/vistas específicas.
///   paper_size    (string, default "A1") — "A0","A1","A2","A3","A4","Letter","Default".
///   dpi           (int, default 300) — calidad: 150, 300, 600.
///   combine_files (bool, default false) — un solo PDF con todas las láminas.
///   color_depth   (string, default "color") — "color","grayscale","black_and_white".
/// </summary>
public sealed class ExportPdfCommand : IRevitCommand
{
    public string Name => "export_pdf";

    private static readonly Dictionary<string, ExportPaperFormat> PaperFormats =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["A0"]      = ExportPaperFormat.ISO_A0,
            ["A1"]      = ExportPaperFormat.ISO_A1,
            ["A2"]      = ExportPaperFormat.ISO_A2,
            ["A3"]      = ExportPaperFormat.ISO_A3,
            ["A4"]      = ExportPaperFormat.ISO_A4,
            ["Letter"]  = ExportPaperFormat.ANSI_A,
            ["Default"] = ExportPaperFormat.Default,
        };

    private static readonly Dictionary<int, PDFExportQualityType> DpiMap = new()
    {
        [300] = PDFExportQualityType.DPI300,
        [600] = PDFExportQualityType.DPI600,
    };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var folder = arguments.TryGetProperty("folder", out var fEl) ? fEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(folder))
        {
            var projDir = Path.GetDirectoryName(doc.PathName);
            folder = string.IsNullOrWhiteSpace(projDir)
                ? Path.Combine(Path.GetTempPath(), $"RevitMCP_{DateTime.Now:yyyyMMdd_HHmmss}")
                : Path.Combine(projDir, "PDF_Export");
        }
        Directory.CreateDirectory(folder);

        var fileName = arguments.TryGetProperty("file_name", out var fnEl)
            ? fnEl.GetString() ?? "RevitExport" : "RevitExport";

        var paperKey  = arguments.TryGetProperty("paper_size", out var psp) ? psp.GetString() ?? "A1" : "A1";
        var paperFmt  = PaperFormats.TryGetValue(paperKey, out var pf) ? pf : ExportPaperFormat.ISO_A1;

        var dpiVal    = arguments.TryGetProperty("dpi", out var dp) ? dp.GetInt32() : 300;
        var quality   = DpiMap.TryGetValue(dpiVal, out var q) ? q : PDFExportQualityType.DPI300;

        var combine   = arguments.TryGetProperty("combine_files", out var cp) && cp.GetBoolean();

        var colorKey  = arguments.TryGetProperty("color_depth", out var cdp) ? cdp.GetString() ?? "color" : "color";
        var colorMode = colorKey.ToLowerInvariant() switch
        {
            "grayscale"       => ColorDepthType.GrayScale,
            "black_and_white" => ColorDepthType.BlackLine,
            _                 => ColorDepthType.Color,
        };

        var viewIds = ResolveTargetViews(doc, arguments);
        if (viewIds.Count == 0)
            throw new InvalidOperationException("No views or sheets found to export.");

        var options = new PDFExportOptions
        {
            FileName      = fileName,
            Combine       = combine,
            ExportQuality = quality,
            PaperFormat   = paperFmt,
            ColorDepth    = colorMode,
            HideUnreferencedViewTags = true,
            HideScopeBoxes           = true,
        };

        bool success;
        using (var tx = new Transaction(doc, "MCP — Export PDF"))
        {
            tx.Start();
            success = doc.Export(folder, viewIds, options);
            tx.Commit();
        }

        // Listar archivos generados
        var files = Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.pdf")
                .OrderByDescending(File.GetLastWriteTime)
                .Take(viewIds.Count + 5)
                .Select(Path.GetFileName)
                .ToList()
            : new List<string?>();

        return new
        {
            status     = success ? "exported" : "failed",
            folder,
            paper_size = paperKey,
            dpi        = dpiVal,
            combined   = combine,
            view_count = viewIds.Count,
            files
        };
    }

    private static IList<ElementId> ResolveTargetViews(Document doc, JsonElement args)
    {
        if (args.TryGetProperty("view_ids", out var ids) &&
            ids.ValueKind == JsonValueKind.Array && ids.GetArrayLength() > 0)
        {
            return ids.EnumerateArray().Select(e => new ElementId(e.GetInt64())).ToList();
        }

        return new FilteredElementCollector(doc)
            .OfClass(typeof(ViewSheet))
            .Cast<ViewSheet>()
            .Where(v => !v.IsTemplate)
            .Select(v => v.Id)
            .ToList();
    }
}
