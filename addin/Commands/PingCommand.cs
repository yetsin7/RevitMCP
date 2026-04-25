using System.Text.Json;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Comando de salud. Devuelve la versión de Revit y el documento activo,
/// si hay alguno. Útil para que el servidor MCP confirme que el add-in
/// está cargado y respondiendo.
/// </summary>
public sealed class PingCommand : IRevitCommand
{
    public string Name => "ping";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var activeDoc = application.ActiveUIDocument?.Document;
        return new
        {
            status = "ok",
            revit_version = application.Application.VersionNumber,
            revit_build = application.Application.VersionBuild,
            active_document = activeDoc?.Title,
            active_document_path = string.IsNullOrEmpty(activeDoc?.PathName) ? null : activeDoc!.PathName
        };
    }
}
