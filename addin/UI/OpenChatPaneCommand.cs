using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Chat;

namespace RevitMcp.AddIn.UI;

/// <summary>
/// Comando externo asociado al botón "Revit AI" de la cinta. Alterna la
/// visibilidad del panel anclable: si está oculto lo muestra, si está
/// visible lo oculta.
/// </summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class OpenChatPaneCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        try
        {
            var pane = commandData.Application.GetDockablePane(ChatPaneIds.RevitAIChat);
            if (pane.IsShown())
            {
                pane.Hide();
            }
            else
            {
                pane.Show();
            }
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return Result.Failed;
        }
    }
}
