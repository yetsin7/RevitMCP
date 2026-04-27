using System.IO;
using System.Text.Json;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un nuevo proyecto a partir de una plantilla y lo abre en Revit.
///
/// Modos de selección de plantilla (en orden de prioridad):
/// 1. <c>template_path</c>: ruta exacta al .rte o .rvt
/// 2. <c>template_name</c>: búsqueda parcial por nombre en todas las ubicaciones
/// 3. <c>project_type</c>: selección inteligente por tipo de proyecto
/// 4. Sin parámetros: usa la plantilla por defecto de Revit
/// </summary>
public sealed class NewProjectCommand : IRevitCommand
{
    public string Name => "new_project";

    // Palabras clave que puntúan plantillas por tipo de proyecto
    private static readonly Dictionary<string, string[]> TypeKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["residential"] = ["residential", "housing", "casa", "vivienda", "dwelling", "architecture"],
        ["commercial"]  = ["commercial", "office", "oficina", "retail", "shop", "store"],
        ["industrial"]  = ["industrial", "warehouse", "bodega", "factory", "structural"],
        ["interior"]    = ["interior", "decorac", "finish", "furniture"],
        ["mep"]         = ["mep", "mechanical", "electrical", "plumbing", "hvac"],
        ["structural"]  = ["structural", "estructural", "concrete", "steel"],
    };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var templatePath = ResolveTemplatePath(application, arguments);

        if (string.IsNullOrWhiteSpace(templatePath) || !File.Exists(templatePath))
            throw new FileNotFoundException($"Plantilla no encontrada: {templatePath}");

        // Crear el documento en memoria y persistirlo para poder activarlo en la UI
        var newDoc = application.Application.NewProjectDocument(templatePath);
        var tempPath = Path.Combine(Path.GetTempPath(), $"RevitMCP_{Guid.NewGuid():N}.rvt");

        try { newDoc.SaveAs(tempPath); }
        finally { newDoc.Close(false); }

        var uiDoc = application.OpenAndActivateDocument(tempPath);

        // Renombrar si se indicó save_path
        string? finalPath = null;
        if (arguments.TryGetProperty("save_path", out var sp) && !string.IsNullOrWhiteSpace(sp.GetString()))
        {
            finalPath = sp.GetString()!;
            Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
            uiDoc.Document.SaveAs(finalPath, new Autodesk.Revit.DB.SaveAsOptions { OverwriteExistingFile = true });
        }

        return new
        {
            status = "created",
            template_used = templatePath,
            template_name = Path.GetFileNameWithoutExtension(templatePath),
            save_path = finalPath ?? tempPath,
            title = uiDoc.Document.Title
        };
    }

    private static string ResolveTemplatePath(UIApplication app, JsonElement args)
    {
        // 1. Ruta exacta
        if (args.TryGetProperty("template_path", out var tp) && !string.IsNullOrWhiteSpace(tp.GetString()))
        {
            var path = tp.GetString()!;
            if (File.Exists(path)) return path;
        }

        // 2. Búsqueda por nombre parcial
        if (args.TryGetProperty("template_name", out var tn) && !string.IsNullOrWhiteSpace(tn.GetString()))
        {
            var found = FindByName(app, tn.GetString()!);
            if (found is not null) return found;
        }

        // 3. Selección inteligente por tipo de proyecto
        if (args.TryGetProperty("project_type", out var pt) && !string.IsNullOrWhiteSpace(pt.GetString()))
        {
            var found = FindByProjectType(app, pt.GetString()!);
            if (found is not null) return found;
        }

        // 4. Plantilla por defecto
        return app.Application.DefaultProjectTemplate ?? "";
    }

    /// <summary>Busca una plantilla cuyo nombre contenga el texto indicado (case-insensitive).</summary>
    private static string? FindByName(UIApplication app, string namePart)
    {
        foreach (var path in GetAllTemplatePaths(app))
        {
            var n = Path.GetFileNameWithoutExtension(path);
            if (n.Contains(namePart, StringComparison.OrdinalIgnoreCase))
                return path;
        }

        // Búsqueda secundaria en archivos recientes
        var version = app.Application.VersionNumber;
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var iniPath = Path.Combine(appData, "Autodesk", "Revit", $"Autodesk Revit {version}", "Revit.ini");

        if (File.Exists(iniPath))
        {
            foreach (var line in File.ReadLines(iniPath))
            {
                var eq = line.IndexOf('=');
                if (eq < 0) continue;
                var val = line[(eq + 1)..].Trim();
                if (!File.Exists(val)) continue;
                var n = Path.GetFileNameWithoutExtension(val);
                if (n.Contains(namePart, StringComparison.OrdinalIgnoreCase))
                    return val;
            }
        }

        return null;
    }

    /// <summary>
    /// Puntúa todas las plantillas disponibles según palabras clave del tipo de proyecto
    /// y devuelve la de mayor puntuación.
    /// </summary>
    private static string? FindByProjectType(UIApplication app, string projectType)
    {
        if (!TypeKeywords.TryGetValue(projectType, out var keywords))
            keywords = [projectType.ToLowerInvariant()];

        string? best = null;
        int bestScore = 0;

        foreach (var path in GetAllTemplatePaths(app))
        {
            var name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            int score = keywords.Sum(k => name.Contains(k) ? 3 : 0);
            // Penalizar plantillas que claramente no coinciden (ej: pedir residential, encontrar MEP)
            foreach (var (type, kws) in TypeKeywords)
            {
                if (string.Equals(type, projectType, StringComparison.OrdinalIgnoreCase)) continue;
                if (kws.Any(k => name.Contains(k))) score -= 1;
            }
            if (score > bestScore) { bestScore = score; best = path; }
        }

        // Si no hay puntuación específica, devolver la plantilla de construcción/arquitectura
        return best ?? GetFallbackTemplate(app);
    }

    private static IEnumerable<string> GetAllTemplatePaths(UIApplication app)
    {
        var version = app.Application.VersionNumber;
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        foreach (var root in new[]
        {
            Path.Combine(programData, $"Autodesk\\RVT {version}\\Templates"),
            Path.Combine(appData, "Autodesk", "Revit", $"Autodesk Revit {version}", "Templates")
        })
        {
            if (!Directory.Exists(root)) continue;
            foreach (var f in Directory.EnumerateFiles(root, "*.rte", SearchOption.AllDirectories))
                yield return f;
        }
    }

    private static string? GetFallbackTemplate(UIApplication app)
    {
        var def = app.Application.DefaultProjectTemplate;
        if (!string.IsNullOrWhiteSpace(def) && File.Exists(def)) return def;
        return GetAllTemplatePaths(app).FirstOrDefault();
    }
}
