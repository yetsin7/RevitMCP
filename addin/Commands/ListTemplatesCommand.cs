using System.IO;
using System.Text.Json;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista plantillas <c>.rte</c> disponibles en todas las ubicaciones conocidas:
/// carpeta de sistema (ProgramData), carpeta de usuario (AppData) y
/// proyectos recientes <c>.rvt</c> que pueden usarse como plantilla.
/// Acepta filtro por nombre parcial para búsqueda inteligente.
/// </summary>
public sealed class ListTemplatesCommand : IRevitCommand
{
    public string Name => "list_templates";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var nameFilter = arguments.TryGetProperty("name_filter", out var nf) ? nf.GetString() : null;
        bool includeRecent = !arguments.TryGetProperty("include_recent", out var ir) || ir.GetBoolean();

        var version = application.Application.VersionNumber;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var templates = new List<object>();

        // 1. Plantilla por defecto configurada en Revit
        var def = application.Application.DefaultProjectTemplate;
        if (!string.IsNullOrWhiteSpace(def) && File.Exists(def))
            TryAdd(templates, seen, def, "default", nameFilter);

        // 2. Plantillas de sistema (ProgramData)
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        ScanFolder(Path.Combine(programData, $"Autodesk\\RVT {version}\\Templates"), "*.rte", "system", templates, seen, nameFilter);

        // 3. Plantillas de usuario (AppData) — incluye las creadas por MCP
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        ScanFolder(Path.Combine(appData, "Autodesk", "Revit", $"Autodesk Revit {version}", "Templates"), "*.rte", "user", templates, seen, nameFilter);

        // 4. Proyectos recientes que pueden usarse como plantilla (.rvt + .rte)
        if (includeRecent)
        {
            foreach (var path in GetRecentFiles(version))
                TryAdd(templates, seen, path, "recent", nameFilter);
        }

        return new
        {
            count = templates.Count,
            filter = nameFilter,
            templates
        };
    }

    private static void ScanFolder(string dir, string pattern, string source,
        List<object> list, HashSet<string> seen, string? filter)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var path in Directory.EnumerateFiles(dir, pattern, SearchOption.AllDirectories))
            TryAdd(list, seen, path, source, filter);
    }

    private static void TryAdd(List<object> list, HashSet<string> seen,
        string path, string source, string? filter)
    {
        if (!seen.Add(path)) return;
        var name = Path.GetFileNameWithoutExtension(path);
        if (filter is not null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) return;

        var fi = new FileInfo(path);
        list.Add(new
        {
            name,
            path,
            source,
            extension = Path.GetExtension(path).TrimStart('.').ToUpperInvariant(),
            category = InferCategory(name),
            size_kb = fi.Exists ? (int)(fi.Length / 1024) : 0,
            last_modified = fi.Exists ? fi.LastWriteTime.ToString("yyyy-MM-dd") : ""
        });
    }

    /// <summary>
    /// Lee el archivo Revit.ini y escanea carpetas comunes para encontrar
    /// archivos .rvt/.rte usados recientemente.
    /// </summary>
    private static IEnumerable<string> GetRecentFiles(string version)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var iniPath = Path.Combine(appData, "Autodesk", "Revit", $"Autodesk Revit {version}", "Revit.ini");
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (File.Exists(iniPath))
        {
            foreach (var line in File.ReadLines(iniPath))
            {
                var eq = line.IndexOf('=');
                if (eq < 0) continue;
                var val = line[(eq + 1)..].Trim();
                if ((val.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase) ||
                     val.EndsWith(".rte", StringComparison.OrdinalIgnoreCase))
                    && File.Exists(val) && found.Add(val))
                    yield return val;
            }
        }

        // Complementar con documentos del usuario
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        foreach (var ext in new[] { "*.rte", "*.rvt" })
        {
            foreach (var f in Directory.EnumerateFiles(docs, ext, SearchOption.AllDirectories)
                                       .Where(File.Exists)
                                       .OrderByDescending(f => new FileInfo(f).LastWriteTime)
                                       .Take(20))
            {
                if (found.Add(f)) yield return f;
            }
        }
    }

    private static string InferCategory(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("residential") || n.Contains("casa") || n.Contains("vivienda") || n.Contains("housing"))
            return "residential";
        if (n.Contains("commercial") || n.Contains("office") || n.Contains("oficina") || n.Contains("retail"))
            return "commercial";
        if (n.Contains("industrial") || n.Contains("warehouse") || n.Contains("bodega"))
            return "industrial";
        if (n.Contains("interior") || n.Contains("decorac"))
            return "interior";
        if (n.Contains("structural") || n.Contains("estructural"))
            return "structural";
        if (n.Contains("mep") || n.Contains("mechanical") || n.Contains("electrical") || n.Contains("plumbing"))
            return "mep";
        if (n.Contains("construction") || n.Contains("construccion") || n.Contains("architect"))
            return "architectural";
        return "general";
    }
}
