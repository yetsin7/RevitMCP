using System.IO;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una plantilla de proyecto Revit completa y lista para usar.
/// Configura niveles, vistas de planta, alzados, vista 3D e información del
/// proyecto según el tipo indicado. Guarda el resultado como archivo <c>.rte</c>
/// en la carpeta de plantillas del usuario para que <c>list_templates</c> y
/// <c>new_project</c> la encuentren automáticamente.
///
/// Tipos soportados: residential, commercial, industrial, interior, mixed_use.
/// </summary>
public sealed class CreateProjectTemplateCommand : IRevitCommand
{
    public string Name => "create_project_template";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var name        = arguments.TryGetProperty("name",            out var n)   ? n.GetString()!   : "Custom Template";
        var type        = arguments.TryGetProperty("project_type",    out var pt)  ? pt.GetString()!  : "residential";
        int floors      = arguments.TryGetProperty("num_floors",      out var fl)  ? fl.GetInt32()    : 2;
        double floorH   = arguments.TryGetProperty("floor_height_mm", out var fh)  ? fh.GetDouble()   : 3000;
        bool register   = !arguments.TryGetProperty("save_to_templates", out var st) || st.GetBoolean();
        string? savePath = arguments.TryGetProperty("save_path", out var sp) && !string.IsNullOrWhiteSpace(sp.GetString())
                            ? sp.GetString() : null;

        var baseTemplate = FindBaseTemplate(application, type);

        // Crear el documento de la plantilla en memoria (no se muestra en la UI)
        var doc = application.Application.NewProjectDocument(baseTemplate);

        var steps = new List<string>();
        try
        {
            var levels = TemplateBuilder.ConfigureLevels(doc, type, floors, floorH);
            steps.Add($"Niveles configurados: {string.Join(", ", levels.Select(l => l.Name))}");

            TemplateBuilder.CreateFloorPlanViews(doc);
            steps.Add("Vistas de planta creadas");

            TemplateBuilder.CreateBuildingElevations(doc);
            steps.Add("Alzados del edificio creados (N/S/E/W)");

            TemplateBuilder.Create3DView(doc);
            steps.Add("Vista 3D isométrica creada");

            TemplateBuilder.SetProjectInfo(doc, name, type);
            steps.Add("Información del proyecto configurada");

            // Determinar ruta de destino
            var rtePath = savePath ?? BuildTemplateSavePath(application, name, register);

            var savedPath = TemplateBuilder.SaveAsTemplate(doc, rtePath);
            steps.Add($"Guardado como: {savedPath}");

            // Intentar también guardar en ProgramData para mayor visibilidad en Revit UI
            if (register && savePath is null)
                TryCopyToSystemTemplates(application, savedPath, name);

            return new
            {
                status = "created",
                name,
                project_type = type,
                num_floors = floors,
                floor_height_mm = floorH,
                base_template = baseTemplate,
                save_path = savedPath,
                registered_in_user_folder = register,
                steps,
                tip = "Usa 'list_templates' para verificar que la plantilla sea visible. " +
                      "Con 'new_project' y 'template_name' puedes crear proyectos desde ella."
            };
        }
        finally
        {
            doc.Close(false);
        }
    }

    /// <summary>Elige la plantilla base más adecuada para el tipo solicitado.</summary>
    private static string FindBaseTemplate(UIApplication app, string projectType)
    {
        var version = app.Application.VersionNumber;
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var sysTemplates = Path.Combine(programData, $"Autodesk\\RVT {version}\\Templates");

        // Palabras clave por tipo → qué plantilla base buscamos
        var keywords = projectType.ToLowerInvariant() switch
        {
            "commercial"  => new[] { "commercial", "office" },
            "industrial"  => new[] { "industrial", "structural", "construction" },
            "interior"    => new[] { "interior" },
            "mep"         => new[] { "mep", "mechanical" },
            _             => new[] { "construction", "residential", "architectural", "default" }
        };

        if (Directory.Exists(sysTemplates))
        {
            foreach (var kw in keywords)
            {
                var match = Directory.EnumerateFiles(sysTemplates, "*.rte", SearchOption.AllDirectories)
                    .FirstOrDefault(f => Path.GetFileNameWithoutExtension(f)
                        .Contains(kw, StringComparison.OrdinalIgnoreCase));
                if (match is not null) return match;
            }
            // Cualquier plantilla disponible
            var any = Directory.EnumerateFiles(sysTemplates, "*.rte", SearchOption.AllDirectories).FirstOrDefault();
            if (any is not null) return any;
        }

        var def = app.Application.DefaultProjectTemplate;
        if (!string.IsNullOrWhiteSpace(def) && File.Exists(def)) return def;

        throw new FileNotFoundException("No se encontró ninguna plantilla base. Verifica la instalación de Revit.");
    }

    private static string BuildTemplateSavePath(UIApplication app, string name, bool register)
    {
        var safeName = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

        if (register)
        {
            var version = app.Application.VersionNumber;
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(appData, "Autodesk", "Revit", $"Autodesk Revit {version}", "Templates");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, $"{safeName}.rte");
        }

        var docDir = !string.IsNullOrWhiteSpace(app.ActiveUIDocument?.Document.PathName)
            ? Path.GetDirectoryName(app.ActiveUIDocument.Document.PathName)!
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        return Path.Combine(docDir, $"{safeName}.rte");
    }

    /// <summary>
    /// Copia la plantilla a la carpeta de sistema (ProgramData) si los permisos
    /// lo permiten. Falla silenciosamente si se requieren derechos de administrador.
    /// </summary>
    private static void TryCopyToSystemTemplates(UIApplication app, string sourcePath, string name)
    {
        try
        {
            var version = app.Application.VersionNumber;
            var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var sysDir = Path.Combine(programData, $"Autodesk\\RVT {version}\\Templates\\Custom");
            Directory.CreateDirectory(sysDir);

            var dest = Path.Combine(sysDir, Path.GetFileName(sourcePath));
            File.Copy(sourcePath, dest, overwrite: true);
        }
        catch { /* sin permisos de administrador: ignorar, la plantilla ya está en AppData */ }
    }
}
