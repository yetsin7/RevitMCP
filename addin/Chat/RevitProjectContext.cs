using System.IO;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Almacena el path del documento Revit activo.
/// Se actualiza en cada ciclo Idling desde App.cs.
/// </summary>
public static class RevitProjectContext
{
    public static string CurrentDocumentPath { get; set; } = string.Empty;

    public static string CurrentProjectName =>
        string.IsNullOrWhiteSpace(CurrentDocumentPath)
            ? "(sin proyecto)"
            : Path.GetFileNameWithoutExtension(CurrentDocumentPath);
}
