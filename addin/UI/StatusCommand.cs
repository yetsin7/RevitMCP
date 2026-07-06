using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn;

namespace RevitMcp.AddIn.UI;

/// <summary>
/// Comando ligado al botón "MCP" de la cinta. No realiza ninguna acción
/// visible: el indicador de estado lo da el icono y el texto del botón.
/// Existe únicamente porque <see cref="PushButton"/> requiere asociarse
/// a una clase que implemente <see cref="IExternalCommand"/>.
/// </summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class StatusCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var ok = RevitMcpApplication.RestartBridge();
        TaskDialog.Show("Revit MCP", ok
            ? "Bridge MCP activo en http://127.0.0.1:8765."
            : "No se pudo reiniciar el bridge MCP. Revisa si el puerto 8765 esta ocupado.");
        return Result.Succeeded;
    }
}
