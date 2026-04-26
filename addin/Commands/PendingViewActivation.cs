using Autodesk.Revit.DB;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Cola de una sola entrada para activar una vista en el siguiente ciclo Idling.
/// El campo <see cref="ViewId"/> es escrito por <see cref="ActivateViewCommand"/>
/// y consumido (y borrado) por el manejador del evento Idling en <c>App.cs</c>.
/// </summary>
internal static class PendingViewActivation
{
    internal static ElementId? ViewId { get; set; }
}
