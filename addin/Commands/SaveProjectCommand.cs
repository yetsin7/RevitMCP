using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Guarda el documento activo. Si se indica <c>path</c>, hace SaveAs a
/// esa ruta; si no, hace Save sobre el archivo actual (requiere que el
/// documento ya tenga ruta — si no la tiene, falla con mensaje claro).
/// </summary>
public sealed class SaveProjectCommand : IRevitCommand
{
    public string Name => "save_project";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var path = arguments.TryGetProperty("path", out var pathElement) ? pathElement.GetString() : null;

        if (!string.IsNullOrWhiteSpace(path))
        {
            var options = new SaveAsOptions { OverwriteExistingFile = true, MaximumBackups = 3 };
            doc.SaveAs(path, options);
            return new { status = "saved_as", path, max_backups = 3 };
        }

        if (string.IsNullOrEmpty(doc.PathName))
        {
            throw new InvalidOperationException("Document has no path. Pass a 'path' argument to save as a new file.");
        }

        doc.Save();
        return new { status = "saved", path = doc.PathName };
    }
}
