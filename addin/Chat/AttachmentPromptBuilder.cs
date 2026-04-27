using System.IO;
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

        var mediaFiles  = attachments.Where(a => a.Kind is ChatAttachmentKind.Image or ChatAttachmentKind.Pdf).ToList();
        var revitFiles  = attachments.Where(a => a.Kind == ChatAttachmentKind.RevitFile).ToList();

        if (mediaFiles.Count > 0)
        {
            sb.AppendLine(); sb.AppendLine();
            sb.AppendLine("Archivos adjuntos:");
            foreach (var a in mediaFiles)
            {
                sb.AppendLine($"- {a.DisplayName}  (ruta: {a.FilePath})");
                if (a.Kind == ChatAttachmentKind.Pdf)
                {
                    var excerpt = TryExtractPdfText(a.FilePath);
                    if (!string.IsNullOrWhiteSpace(excerpt))
                    {
                        sb.AppendLine("  Extracto PDF:");
                        sb.AppendLine(excerpt);
                    }
                }
                else
                {
                    sb.AppendLine("  (imagen de referencia visual)");
                }
            }
        }

        if (revitFiles.Count > 0)
        {
            sb.AppendLine(); sb.AppendLine();
            sb.AppendLine("Archivos Revit adjuntos por el usuario:");
            foreach (var a in revitFiles)
            {
                var ext = Path.GetExtension(a.FilePath).ToLowerInvariant();
                var tipo = ext switch
                {
                    ".rfa" => "Familia de Revit (.rfa)",
                    ".rvt" => "Proyecto de Revit (.rvt)",
                    ".rte" => "Plantilla de Revit (.rte)",
                    ".rft" => "Plantilla de familia (.rft)",
                    _      => $"Archivo Revit ({ext})"
                };
                sb.AppendLine($"- {a.DisplayName}");
                sb.AppendLine($"  Tipo: {tipo}");
                sb.AppendLine($"  Ruta: {a.FilePath}");
            }
            sb.AppendLine();
            sb.AppendLine("Pregunta al usuario qué desea hacer con este archivo Revit: " +
                          "opciones típicas son cargarlo en la vista activa, abrirlo en Revit, " +
                          "insertarlo en el proyecto, u otra acción que el usuario indique.");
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
