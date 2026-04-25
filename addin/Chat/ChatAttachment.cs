namespace RevitMcp.AddIn.Chat;

/// <summary>Representa un archivo adjunto pendiente de enviar al modelo.</summary>
public sealed record ChatAttachment(string FilePath, string DisplayName, ChatAttachmentKind Kind);

/// <summary>Clasifica el tipo de adjunto soportado por el chat.</summary>
public enum ChatAttachmentKind
{
    Image,
    Pdf
}
