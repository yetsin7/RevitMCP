using System.IO;
using System.Text.Json;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista las plantillas <c>.rte</c> disponibles. Combina la plantilla por
/// defecto configurada en Revit con un escaneo de la carpeta estándar de
/// plantillas en <c>%ProgramData%\Autodesk\RVT &lt;version&gt;\Templates</c>.
/// </summary>
public sealed class ListTemplatesCommand : IRevitCommand
{
    public string Name => "list_templates";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var revitVersion = application.Application.VersionNumber;
        var templates = new List<object>();

        // Plantilla por defecto configurada en las opciones de Revit.
        var defaultTemplate = application.Application.DefaultProjectTemplate;
        if (!string.IsNullOrWhiteSpace(defaultTemplate) && File.Exists(defaultTemplate))
        {
            templates.Add(BuildEntry(defaultTemplate, isDefault: true));
        }

        // Plantillas instaladas en la carpeta estándar de Revit.
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var templatesRoot = Path.Combine(programData, $"Autodesk\\RVT {revitVersion}\\Templates");

        if (Directory.Exists(templatesRoot))
        {
            foreach (var path in Directory.EnumerateFiles(templatesRoot, "*.rte", SearchOption.AllDirectories))
            {
                if (templates.Any(t => string.Equals(((dynamic)t).path, path, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
                templates.Add(BuildEntry(path, isDefault: false));
            }
        }

        return new { count = templates.Count, templates };
    }

    /// <summary>Construye la entrada de salida con metadatos básicos del archivo.</summary>
    private static object BuildEntry(string path, bool isDefault) => new
    {
        name = Path.GetFileNameWithoutExtension(path),
        path,
        is_default = isDefault
    };
}
