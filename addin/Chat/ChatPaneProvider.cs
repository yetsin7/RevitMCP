using Autodesk.Revit.UI;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Provider que Revit consulta para construir el panel anclable. Se
/// registra una vez con <see cref="UIControlledApplication.RegisterDockablePane"/>
/// y Revit instancia/destruye el contenido según el usuario lo abra o cierre.
/// </summary>
public sealed class ChatPaneProvider : IDockablePaneProvider
{
    private readonly ChatPane _pane;

    public ChatPaneProvider(ChatPane pane)
    {
        _pane = pane;
    }

    public void SetupDockablePane(DockablePaneProviderData data)
    {
        data.FrameworkElement = _pane;
        data.InitialState = new DockablePaneState
        {
            DockPosition = DockPosition.Right
        };
        data.VisibleByDefault = false;
    }
}
