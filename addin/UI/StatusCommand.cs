using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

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
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
        Result.Succeeded;
}
