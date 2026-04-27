namespace RevitMcp.AddIn.Chat;

/// <summary>Representa un archivo adjunto pendiente de enviar al modelo.</summary>
public sealed record ChatAttachment(string FilePath, string DisplayName, ChatAttachmentKind Kind)
{
    public bool IsRevitFile => Kind == ChatAttachmentKind.RevitFile;
}

/// <summary>Clasifica el tipo de adjunto soportado por el chat.</summary>
public enum ChatAttachmentKind
{
    Image,
    Pdf,
    /// <summary>Archivo Revit (.rfa, .rvt, etc.) — solo se inyecta la ruta, no el contenido binario.</summary>
    RevitFile
}
