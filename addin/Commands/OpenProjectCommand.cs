using System.IO;
using System.Text.Json;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Abre un archivo <c>.rvt</c> existente y lo activa como documento en Revit.
/// </summary>
public sealed class OpenProjectCommand : IRevitCommand
{
    public string Name => "open_project";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        if (!arguments.TryGetProperty("path", out var pathElement) || pathElement.ValueKind != JsonValueKind.String)
        {
            throw new ArgumentException("Argument 'path' is required.");
        }

        var path = pathElement.GetString();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new FileNotFoundException($"File not found: {path}");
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
