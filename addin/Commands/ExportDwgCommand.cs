using System.IO;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Exporta vistas o láminas del proyecto a formato DWG/DXF.
///
/// Parámetros:
///   output_folder (string, opcional) — carpeta destino; usa la del proyecto + "DWG_Export" si se omite.
///   view_ids      ([int], opcional) — IDs de vistas/láminas a exportar; exporta la vista activa si se omite.
///   format        (string, default "dwg") — "dwg" o "dxf".
///   version       (string, default "2018") — versión de DWG: "2000","2004","2007","2010","2013","2018".
/// </summary>
public sealed class ExportDwgCommand : IRevitCommand
{
    public string Name => "export_dwg";

    private static readonly Dictionary<string, ACADVersion> VersionMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["2007"] = ACADVersion.R2007,
            ["2010"] = ACADVersion.R2010,
            ["2013"] = ACADVersion.R2013,
            ["2018"] = ACADVersion.R2018,
        };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;

        // Carpeta de salida
        string outputFolder;
        if (arguments.TryGetProperty("output_folder", out var ofp) && !string.IsNullOrWhiteSpace(ofp.GetString()))
        {
            outputFolder = ofp.GetString()!;
        }
        else
        {
            var projDir = Path.GetDirectoryName(doc.PathName) ?? Path.GetTempPath();
            outputFolder = Path.Combine(projDir, "DWG_Export");
        }
        Directory.CreateDirectory(outputFolder);

        // Versión DWG
        string versionStr = arguments.TryGetProperty("version", out var vp) ? vp.GetString() ?? "2018" : "2018";
        if (!VersionMap.TryGetValue(versionStr, out var acadVer))
            acadVer = ACADVersion.R2018;

        // Opciones de exportación
        var opts = new DWGExportOptions
        {
            FileVersion         = acadVer,
            ExportOfSolids      = SolidGeometry.ACIS,
            MergedViews         = false,
            PreserveCoincidentLines = false
        };

        // Vistas a exportar
        ICollection<ElementId> viewIds;
        if (arguments.TryGetProperty("view_ids", out var vidsProp))
        {
            viewIds = vidsProp.EnumerateArray()
                .Select(e => new ElementId(e.GetInt64()))
                .ToList();
        }
        else
        {
            viewIds = new[] { uiDoc.ActiveView.Id };
        }

        bool isDxf = arguments.TryGetProperty("format", out var fp)
            && fp.GetString()?.Equals("dxf", StringComparison.OrdinalIgnoreCase) == true;

        var exported = new List<string>();
        foreach (var vId in viewIds)
        {
            var view = doc.GetElement(vId) as View;
            if (view is null) continue;

            var safeName = string.Join("_", view.Name.Split(Path.GetInvalidFileNameChars()));
            var fileName = safeName;

            try
            {
                if (isDxf)
                    doc.Export(outputFolder, fileName, new List<ElementId> { vId }, new DXFExportOptions { FileVersion = acadVer });
                else
                    doc.Export(outputFolder, fileName, new List<ElementId> { vId }, opts);
                exported.Add(fileName + (isDxf ? ".dxf" : ".dwg"));
            }
            catch (Exception ex)
            {
                exported.Add($"{fileName}: ERROR — {ex.Message}");
            }
        }

        return new
        {
            status        = "exported",
            output_folder = outputFolder,
            format        = isDxf ? "dxf" : "dwg",
            version       = versionStr,
            files         = exported
        };
    }
}
