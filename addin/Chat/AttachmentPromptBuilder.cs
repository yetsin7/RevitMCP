using System.Text;
using UglyToad.PdfPig;

namespace RevitMcp.AddIn.Chat;

/// <summary>Convierte adjuntos en contexto textual útil para el prompt.</summary>
public static class AttachmentPromptBuilder
{
    private const int MaxPdfChars = 4000;

    /// <summary>Devuelve el texto final del usuario enriquecido con adjuntos.</summary>
    public static string Build(string userMessage, IReadOnlyList<ChatAttachment>? attachments)
    {
        if (attachments is null || attachments.Count == 0) return userMessage;

        var sb = new StringBuilder(userMessage.Trim());
        sb.AppendLine();
        sb.AppendLine();
        sb.AppendLine("Adjuntos del usuario:");

        foreach (var attachment in attachments)
        {
            sb.AppendLine($"- {attachment.DisplayName} ({attachment.Kind})");
            sb.AppendLine($"  Ruta: {attachment.FilePath}");

            if (attachment.Kind == ChatAttachmentKind.Pdf)
            {
                var excerpt = TryExtractPdfText(attachment.FilePath);
                if (!string.IsNullOrWhiteSpace(excerpt))
                {
                    sb.AppendLine("  Extracto PDF:");
                    sb.AppendLine(excerpt);
                }
            }
            else
            {
                sb.AppendLine("  Imagen de referencia adjunta por el usuario.");
            }
        }

        return sb.ToString().Trim();
    }

    /// <summary>Filtra las rutas de imagen para CLIs que aceptan input visual nativo.</summary>
    public static IReadOnlyList<string> GetImagePaths(IReadOnlyList<ChatAttachment>? attachments) =>
        attachments?.Where(x => x.Kind == ChatAttachmentKind.Image).Select(x => x.FilePath).ToArray()
        ?? Array.Empty<string>();

    /// <summary>Extrae texto legible del PDF y recorta a un tamaño razonable.</summary>
    private static string TryExtractPdfText(string path)
    {
        try
        {
            using var pdf = PdfDocument.Open(path);
            var sb = new StringBuilder();
            foreach (var page in pdf.GetPages())
            {
                sb.AppendLine(page.Text);
                if (sb.Length >= MaxPdfChars) break;
            }

            var text = sb.ToString().Replace("\r", " ").Trim();
            return text.Length <= MaxPdfChars ? text : text[..MaxPdfChars];
        }
        catch
        {
            return "No se pudo extraer texto del PDF, pero el archivo fue adjuntado como referencia.";
        }
    }
}
