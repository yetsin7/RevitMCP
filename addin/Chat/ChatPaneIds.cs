using Autodesk.Revit.UI;

namespace RevitMcp.AddIn.Chat;

/// <summary>Identificadores estables del DockablePane de Revit AI.</summary>
public static class ChatPaneIds
{
    /// <summary>GUID del pane. Debe permanecer estable entre versiones.</summary>
    public static readonly DockablePaneId RevitAIChat =
        new(new Guid("3C9D7E12-8B5F-4A12-9B23-7C4D2E1A3F4E"));
}
