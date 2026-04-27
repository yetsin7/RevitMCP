using System.IO;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Captura el modelo 3D desde las 4 esquinas isométricas más la vista superior.
/// Guarda las imágenes en la carpeta MCP_Views dentro del proyecto.
/// Soporta modo automático (auto: true) que solo captura si el número de
/// mutaciones del modelo desde la última captura supera change_threshold.
///
/// Parámetros:
///   angles           (array, opcional) — subconjunto de ángulos a capturar.
///   pixel_width      (int, default 1280) — ancho en píxeles.
///   include_base64   (bool, default false) — incluir imagen en base64.
///   auto             (bool, default false) — solo capturar si hay muchos cambios.
///   change_threshold (int, default 5) — mutaciones mínimas para auto-captura.
///   output_folder    (string, opcional) — directorio de salida personalizado.
/// </summary>
public sealed class CaptureModelViewsCommand : IRevitCommand
{
    public string Name => "capture_model_views";

    private const int DefaultWidth = 1280;
    private const int DefaultThreshold = 5;

    // (nombre, dirección del ojo desde el centro, dirección arriba)
    // Coordenadas Revit: X=Este, Y=Norte, Z=Arriba
    private static readonly (string Name, XYZ EyeDir, XYZ UpDir)[] KnownAngles =
    {
        ("corner_sw", new XYZ( 1, -1,  1).Normalize(), new XYZ(0, 0, 1)),
        ("corner_se", new XYZ(-1, -1,  1).Normalize(), new XYZ(0, 0, 1)),
        ("corner_nw", new XYZ( 1,  1,  1).Normalize(), new XYZ(0, 0, 1)),
        ("corner_ne", new XYZ(-1,  1,  1).Normalize(), new XYZ(0, 0, 1)),
        ("top",       new XYZ( 0,  0,  1).Normalize(), new XYZ(0, 1, 0)),
        ("front",     new XYZ( 0, -1,  0).Normalize(), new XYZ(0, 0, 1)),
        ("back",      new XYZ( 0,  1,  0).Normalize(), new XYZ(0, 0, 1)),
        ("left",      new XYZ(-1,  0,  0).Normalize(), new XYZ(0, 0, 1)),
        ("right",     new XYZ( 1,  0,  0).Normalize(), new XYZ(0, 0, 1)),
    };

    // Las 4 esquinas + top es lo mínimo informativo para evaluar el modelo
    private static readonly HashSet<string> DefaultAngles = new(StringComparer.OrdinalIgnoreCase)
        { "corner_sw", "corner_se", "corner_nw", "corner_ne", "top" };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No hay documento activo.");
        var doc = uiDoc.Document;

        // Modo automático: solo capturar si hay suficientes cambios acumulados
        bool autoMode = arguments.TryGetProperty("auto", out var ap) && ap.GetBoolean();
        int threshold = arguments.TryGetProperty("change_threshold", out var tp)
            ? tp.GetInt32()
            : DefaultThreshold;

        if (autoMode && ModelChangeTracker.MutationCount < threshold)
        {
            return new
            {
                status     = "skipped",
                reason     = "Not enough changes since last capture",
                mutations  = ModelChangeTracker.MutationCount,
                threshold
            };
        }

        var requestedAngles = ParseAngles(arguments);
        int width           = arguments.TryGetProperty("pixel_width", out var wp) ? wp.GetInt32() : DefaultWidth;
        bool includeBase64  = arguments.TryGetProperty("include_base64", out var b64p) && b64p.GetBoolean();

        var outputDir = ResolveOutputDir(doc, arguments);
        Directory.CreateDirectory(outputDir);

        // Registrar el directorio para limpieza automática al cerrar Revit
        ModelChangeTracker.TrackDirectory(outputDir);

        var sourceView = FindSource3DView(doc, arguments);
        var (center, eyeDist) = ComputeModelBounds(doc, sourceView);

        // Vista 3D temporal para no alterar la del usuario
        View3D tempView;
        using (var tx = new Transaction(doc, "MCP — Crear vista captura"))
        {
            tx.Start();
            tempView = (View3D)doc.GetElement(sourceView.Duplicate(ViewDuplicateOption.Duplicate));
            tempView.Name = $"MCP_Capture_{DateTime.Now:HHmmss}";
            if (tempView.IsSectionBoxActive) tempView.IsSectionBoxActive = false;
            tx.Commit();
        }

        var captures = new List<object>();

        try
        {
            foreach (var (angleName, eyeDir, upDir) in KnownAngles)
            {
                if (!requestedAngles.Contains(angleName)) continue;

                using (var tx = new Transaction(doc, $"MCP — Orientar {angleName}"))
                {
                    tx.Start();
                    var eye = center + eyeDir.Multiply(eyeDist);
                    var forward = (center - eye).Normalize();

                    // upDir debe ser perpendicular a forward (requerido por Revit).
                    // Gram-Schmidt: proyectar worldUp sobre el plano perpendicular a forward.
                    double dot = upDir.DotProduct(forward);
                    var correctedUp = new XYZ(
                        upDir.X - forward.X * dot,
                        upDir.Y - forward.Y * dot,
                        upDir.Z - forward.Z * dot);

                    // Si worldUp es paralelo a forward (vista exactamente vertical), usar Y
                    if (correctedUp.GetLength() < 1e-6)
                        correctedUp = new XYZ(0, 1, 0);
                    else
                        correctedUp = correctedUp.Normalize();

                    tempView.SetOrientation(new ViewOrientation3D(eye, correctedUp, forward));
                    tx.Commit();
                }

                var outPath = Path.Combine(outputDir, $"view_{angleName}.png");
                ExportView(doc, tempView.Id, outPath, width);

                // Resolver ruta real — Revit añade nombre de vista y puede cambiar extensión
                var actualPath = FindExportedFile(outputDir, $"view_{angleName}", outPath);
                bool fileExists = File.Exists(actualPath);
                if (fileExists)
                    ModelChangeTracker.TrackFile(actualPath);

                string? b64 = null;
                if (includeBase64 && fileExists)
                {
                    try { b64 = Convert.ToBase64String(File.ReadAllBytes(actualPath)); }
                    catch { /* ignorar fallos de lectura */ }
                }

                captures.Add(new
                {
                    angle  = angleName,
                    path   = actualPath,
                    exists = fileExists,
                    base64 = b64
                });
            }
        }
        finally
        {
            try
            {
                using var tx = new Transaction(doc, "MCP — Eliminar vista captura");
                tx.Start();
                doc.Delete(tempView.Id);
                tx.Commit();
            }
            catch { }
        }

        // Resetear contador de mutaciones tras la captura
        ModelChangeTracker.ResetMutationCount();

        return new
        {
            status          = "ok",
            output_folder   = outputDir,
            total_captured  = captures.Count,
            mutations_reset = true,
            captures
        };
    }

    private static HashSet<string> ParseAngles(JsonElement arguments)
    {
        if (!arguments.TryGetProperty("angles", out var ap) || ap.ValueKind != JsonValueKind.Array)
            return DefaultAngles;

        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in ap.EnumerateArray())
        {
            var s = item.GetString();
            if (s is not null) set.Add(s);
        }
        return set.Count > 0 ? set : DefaultAngles;
    }

    private static string ResolveOutputDir(Document doc, JsonElement arguments)
    {
        if (arguments.TryGetProperty("output_folder", out var ofp) && !string.IsNullOrWhiteSpace(ofp.GetString()))
            return ofp.GetString()!;

        var projDir = string.IsNullOrWhiteSpace(doc.PathName)
            ? Path.GetTempPath()
            : Path.GetDirectoryName(doc.PathName)!;

        return Path.Combine(projDir, "MCP_Views");
    }

    private static View3D FindSource3DView(Document doc, JsonElement arguments)
    {
        if (arguments.TryGetProperty("view_id", out var vidp))
        {
            return doc.GetElement(new ElementId(vidp.GetInt64())) as View3D
                ?? throw new InvalidOperationException("view_id no es una vista 3D.");
        }

        return new FilteredElementCollector(doc)
            .OfClass(typeof(View3D))
            .Cast<View3D>()
            .FirstOrDefault(v => !v.IsTemplate && !v.IsCallout)
            ?? throw new InvalidOperationException("No se encontró ninguna vista 3D en el proyecto.");
    }

    private static (XYZ center, double eyeDistance) ComputeModelBounds(Document doc, View3D view)
    {
        var bb = view.get_BoundingBox(null);
        if (bb is not null)
        {
            var c    = (bb.Min + bb.Max) * 0.5;
            var size = (bb.Max - bb.Min).GetLength();
            return (c, Math.Max(size * 1.8, 60));
        }

        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        bool found = false;

        foreach (var wall in new FilteredElementCollector(doc)
            .OfClass(typeof(Wall))
            .WhereElementIsNotElementType()
            .Cast<Wall>())
        {
            var wb = wall.get_BoundingBox(null);
            if (wb is null) continue;
            found = true;
            minX = Math.Min(minX, wb.Min.X); minY = Math.Min(minY, wb.Min.Y); minZ = Math.Min(minZ, wb.Min.Z);
            maxX = Math.Max(maxX, wb.Max.X); maxY = Math.Max(maxY, wb.Max.Y); maxZ = Math.Max(maxZ, wb.Max.Z);
        }

        if (!found) return (XYZ.Zero, 200);

        var center    = new XYZ((minX + maxX) / 2, (minY + maxY) / 2, (minZ + maxZ) / 2);
        var modelSize = new XYZ(maxX - minX, maxY - minY, maxZ - minZ).GetLength();
        return (center, Math.Max(modelSize * 1.8, 60));
    }

    private static void ExportView(Document doc, ElementId viewId, string path, int width)
    {
        var opts = new ImageExportOptions
        {
            ExportRange           = ExportRange.SetOfViews,
            FilePath              = path,
            HLRandWFViewsFileType = ImageFileType.PNG,
            ImageResolution       = ImageResolution.DPI_150,
            PixelSize             = width,
            FitDirection          = FitDirectionType.Horizontal,
            ZoomType              = ZoomFitType.FitToPage,
        };
        opts.SetViewsAndSheets(new List<ElementId> { viewId });
        doc.ExportImage(opts);
    }

    // Revit puede añadir " - {ViewName}.png" o guardar como .jpg según el modo gráfico.
    // Busca cualquier variante del nombre base con extensión png o jpg.
    private static string FindExportedFile(string dir, string baseName, string expectedPath)
    {
        if (File.Exists(expectedPath)) return expectedPath;

        var candidates = new List<string>();
        foreach (var ext in new[] { "*.png", "*.jpg", "*.jpeg" })
            candidates.AddRange(Directory.GetFiles(dir, $"{baseName}{ext}"));

        if (candidates.Count == 0)
        {
            // Buscar sin extensión fija — cualquier archivo que empiece con baseName
            candidates.AddRange(Directory.GetFiles(dir)
                .Where(f => Path.GetFileName(f).StartsWith(baseName, StringComparison.OrdinalIgnoreCase)));
        }

        return candidates.Count > 0
            ? candidates.OrderByDescending(File.GetLastWriteTime).First()
            : expectedPath;
    }
}
