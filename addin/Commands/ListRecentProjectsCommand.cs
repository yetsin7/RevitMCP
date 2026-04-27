using System.IO;
using System.Text.Json;
using System.Xml.Linq;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve la lista de proyectos .rvt abiertos recientemente en Revit,
/// leyendo el historial del registro de recientes de Revit (RecentlyUsed.xml).
/// Si el archivo de historial no existe, devuelve lista vacía.
/// Parámetros opcionales:
///   max_results (int, default 20) — número máximo de entradas.
///   search      (string)          — filtra por nombre de archivo (insensible a mayúsculas).
/// </summary>
public sealed class ListRecentProjectsCommand : IRevitCommand
{
    public string Name => "list_recent_projects";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        int maxResults = arguments.TryGetProperty("max_results", out var mr) ? mr.GetInt32() : 20;
        string? search = arguments.TryGetProperty("search", out var s) ? s.GetString() : null;

        var recentFiles = FindRecentProjects(maxResults, search);

        return new
        {
            status = "ok",
            count = recentFiles.Count,
            projects = recentFiles
        };
    }

    /// <summary>
    /// Localiza el historial de proyectos recientes de Revit.
    /// Revit almacena los recientes en RecentlyUsed.xml dentro del AppData del usuario.
    /// </summary>
    private static List<object> FindRecentProjects(int maxResults, string? search)
    {
        var result = new List<object>();
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        // Buscar en todas las versiones de Revit instaladas (2027, 2026, ...)
        var revitBase = Path.Combine(appData, "Autodesk", "Revit");
        if (!Directory.Exists(revitBase))
            return result;

        var candidates = new List<(string path, DateTime modified)>();

        // Buscar archivos de recientes
        foreach (var dir in Directory.GetDirectories(revitBase, "Autodesk Revit *"))
        {
            foreach (var xmlName in new[] { "RecentlyUsed.xml", "RecentlyOpened.xml", "Recents.xml" })
            {
                var xmlPath = Path.Combine(dir, xmlName);
                if (File.Exists(xmlPath))
                {
                    try
                    {
                        var doc = XDocument.Load(xmlPath);
                        foreach (var el in doc.Descendants())
                        {
                            var filePath = el.Attribute("path")?.Value
                                ?? el.Attribute("Path")?.Value
                                ?? el.Value?.Trim();

                            if (string.IsNullOrEmpty(filePath)) continue;
                            if (!filePath.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase)) continue;

                            DateTime? mod = File.Exists(filePath)
                                ? File.GetLastWriteTime(filePath)
                                : null;

                            candidates.Add((filePath, mod ?? DateTime.MinValue));
                        }
                    }
                    catch { /* XML malformado — ignorar */ }
                }
            }
        }

        // Deduplicar por ruta
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, mod) in candidates.OrderByDescending(c => c.modified))
        {
            if (!seen.Add(path)) continue;

            var fileName = Path.GetFileName(path);
            if (search != null && !fileName.Contains(search, StringComparison.OrdinalIgnoreCase))
                continue;

            result.Add(new
            {
                name = Path.GetFileNameWithoutExtension(path),
                file_name = fileName,
                path,
                exists = File.Exists(path),
                last_modified = mod == DateTime.MinValue ? null : mod.ToString("yyyy-MM-dd HH:mm:ss")
            });

            if (result.Count >= maxResults) break;
        }

        // Si el XML no existe o no tenía entradas, buscar .rvt en carpetas comunes
        if (result.Count == 0)
        {
            var searchDirs = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Arquitectura"),
                @"C:\Dev",
            };

            foreach (var dir in searchDirs)
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var rvt in Directory.GetFiles(dir, "*.rvt", SearchOption.AllDirectories)
                                             .OrderByDescending(f => File.GetLastWriteTime(f)))
                {
                    var fileName = Path.GetFileName(rvt);
                    if (search != null && !fileName.Contains(search, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (!seen.Add(rvt)) continue;

                    result.Add(new
                    {
                        name = Path.GetFileNameWithoutExtension(rvt),
                        file_name = fileName,
                        path = rvt,
                        exists = true,
                        last_modified = File.GetLastWriteTime(rvt).ToString("yyyy-MM-dd HH:mm:ss")
                    });

                    if (result.Count >= maxResults) break;
                }
                if (result.Count >= maxResults) break;
            }
        }

        return result;
    }
}
