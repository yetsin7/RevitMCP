using System.IO;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Exporta un conjunto de vistas/láminas a PDF. Si no se indican ids,
/// exporta TODAS las láminas (ViewSheet) del proyecto. La carpeta de
/// salida se crea si no existe.
/// </summary>
public sealed class ExportPdfCommand : IRevitCommand
{
    public string Name => "export_pdf";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var folder = arguments.TryGetProperty("folder", out var fEl) ? fEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(folder))
        {
            folder = Path.Combine(Path.GetTempPath(), $"RevitMCP_Export_{DateTime.Now:yyyyMMdd_HHmmss}");
        }
        Directory.CreateDirectory(folder);

        var viewIds = ResolveTargetViews(doc, arguments);
        if (viewIds.Count == 0)
        {
            throw new InvalidOperationException("No views or sheets to export.");
        }

        var options = new PDFExportOptions
        {
            FileName = "RevitExport",
            Combine = false,
            ExportQuality = PDFExportQualityType.DPI300,
            PaperFormat = ExportPaperFormat.Default
        };

        bool success;
        using (var tx = new Transaction(doc, "MCP — Export PDF"))
        {
            tx.Start();
            success = doc.Export(folder, viewIds, options);
            tx.Commit();
        }

        return new
        {
            status = success ? "exported" : "failed",
            folder,
            view_count = viewIds.Count
        };
    }

    /// <summary>Devuelve los ids de las vistas/láminas a exportar.</summary>
    private static IList<ElementId> ResolveTargetViews(Document doc, JsonElement args)
    {
        if (args.TryGetProperty("view_ids", out var ids) && ids.ValueKind == JsonValueKind.Array && ids.GetArrayLength() > 0)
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
