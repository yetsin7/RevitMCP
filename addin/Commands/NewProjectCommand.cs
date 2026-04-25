using System.IO;
using System.Text.Json;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un nuevo proyecto a partir de una plantilla y lo abre como documento
/// activo en Revit. Si no se indica plantilla, usa la plantilla por defecto.
///
/// Detalle técnico: <c>Application.NewProjectDocument</c> crea un documento
/// pero no lo muestra en la UI. Para que el usuario lo vea hay que guardarlo
/// en disco temporalmente y abrirlo con <c>OpenAndActivateDocument</c>.
/// </summary>
public sealed class NewProjectCommand : IRevitCommand
{
    public string Name => "new_project";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var templatePath = arguments.TryGetProperty("template_path", out var tpl) ? tpl.GetString() : null;
        if (string.IsNullOrWhiteSpace(templatePath))
        {
            templatePath = application.Application.DefaultProjectTemplate;
        }

        if (string.IsNullOrWhiteSpace(templatePath) || !File.Exists(templatePath))
        {
            throw new FileNotFoundException($"Template not found: {templatePath}");
        }

        // Crea el documento en memoria y lo persiste temporalmente para poder activarlo.
        var newDoc = application.Application.NewProjectDocument(templatePath);
        var tempPath = Path.Combine(Path.GetTempPath(), $"RevitMCP_{Guid.NewGuid():N}.rvt");

        try
        {
            newDoc.SaveAs(tempPath);
        }
        finally
        {
            newDoc.Close(false);
        }

        var uiDoc = application.OpenAndActivateDocument(tempPath);

        return new
        {
            status = "created",
            template_path = templatePath,
            temp_path = tempPath,
            title = uiDoc.Document.Title
        };
    }
}
