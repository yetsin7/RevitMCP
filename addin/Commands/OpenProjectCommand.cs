using System.IO;
using System.Text.Json;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Abre un archivo .rvt existente y lo activa como documento en Revit.
/// Acepta ruta completa o nombre parcial del archivo (busca en carpetas comunes).
/// </summary>
public sealed class OpenProjectCommand : IRevitCommand
{
    public string Name => "open_project";

    private static readonly string[] SearchRoots = new[]
    {
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        @"C:\Dev",
        @"C:\Users",
    };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        if (!arguments.TryGetProperty("path", out var pathElement) || pathElement.ValueKind != JsonValueKind.String)
            throw new ArgumentException("Argument 'path' is required.");

        var input = pathElement.GetString() ?? "";

        // Si es ruta completa existente, abrir directamente
        if (File.Exists(input))
        {
            return OpenFile(application, input);
        }

        // Buscar por nombre parcial en carpetas comunes
        var resolved = SearchByName(input);
        if (resolved != null)
            return OpenFile(application, resolved);

        // Últimos intentos con extensión añadida
        if (!input.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase))
        {
            var withExt = SearchByName(input + ".rvt");
            if (withExt != null)
                return OpenFile(application, withExt);
        }

        throw new FileNotFoundException(
            $"No se encontró ningún proyecto que coincida con '{input}'. " +
            $"Usa list_recent_projects para ver los proyectos disponibles.");
    }

    private static string? SearchByName(string nameOrPartial)
    {
        var candidates = new List<(string path, DateTime mod)>();

        foreach (var root in SearchRoots)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                foreach (var f in Directory.GetFiles(root, "*.rvt", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(f).Contains(nameOrPartial, StringComparison.OrdinalIgnoreCase))
                        candidates.Add((f, File.GetLastWriteTime(f)));
                }
            }
            catch { /* carpeta inaccesible */ }
        }

        return candidates.OrderByDescending(c => c.mod).FirstOrDefault().path;
    }

    private static object OpenFile(UIApplication application, string path)
    {
        var normalizedPath = Path.GetFullPath(path);
        var alreadyOpen = application.Application.Documents
            .Cast<Autodesk.Revit.DB.Document>()
            .FirstOrDefault(doc => !string.IsNullOrWhiteSpace(doc.PathName)
                && string.Equals(Path.GetFullPath(doc.PathName), normalizedPath, StringComparison.OrdinalIgnoreCase));

        if (alreadyOpen is not null)
        {
            var payload = JsonSerializer.SerializeToElement(new { path = normalizedPath });
            return new ActivateOpenDocumentCommand().Execute(application, payload);
        }

        var uiDoc = application.OpenAndActivateDocument(path);
        return new
        {
            status = "opened",
            title = uiDoc.Document.Title,
            path
        };
    }
}
