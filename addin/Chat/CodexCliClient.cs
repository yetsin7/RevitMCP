using System.Diagnostics;
using System.IO;
using System.Text;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Backend que usa Codex CLI con la sesión OpenAI guardada en la laptop.
/// Sirve para consumir la suscripción/login local sin pedir API key.
/// </summary>
public sealed class CodexCliClient : IChatBackend
{
    private readonly string _codexExePath;
    private readonly string _systemPrompt;
    private readonly string? _model;
    private readonly List<string> _turns = new();

    public CodexCliClient(string codexExePath, string systemPrompt, string? model)
    {
        _codexExePath = codexExePath;
        _systemPrompt = systemPrompt;
        _model = model;
    }

    /// <summary>Ejecuta Codex en modo no interactivo y devuelve el último mensaje.</summary>
    public async Task<TurnResult> SendAsync(
        string userMessage,
        IReadOnlyList<ChatAttachment>? attachments = null,
        CancellationToken cancel = default)
    {
        var finalMessage = AttachmentPromptBuilder.Build(userMessage, attachments);
        _turns.Add($"Usuario: {finalMessage}");
        var outputPath = Path.Combine(Path.GetTempPath(), $"revit-ai-codex-{Guid.NewGuid():N}.txt");

        var psi = new ProcessStartInfo(_codexExePath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in BuildArgs(outputPath, attachments))
        {
            psi.ArgumentList.Add(arg);
        }

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("No se pudo iniciar Codex CLI.");
        await proc.StandardInput.WriteAsync(BuildPrompt().AsMemory(), cancel).ConfigureAwait(false);
        await proc.StandardInput.FlushAsync().ConfigureAwait(false);
        proc.StandardInput.Close();
        var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancel);
        var stderrTask = proc.StandardError.ReadToEndAsync(cancel);
        await proc.WaitForExitAsync(cancel).ConfigureAwait(false);

        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);
        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException(CliErrorFormatter.Format("Codex CLI", proc.ExitCode, stdout, stderr));
        }

        var text = File.Exists(outputPath) ? await File.ReadAllTextAsync(outputPath, cancel).ConfigureAwait(false) : stdout;
        TryDelete(outputPath);
        text = string.IsNullOrWhiteSpace(text) ? "(respuesta vacía de Codex CLI)" : text.Trim();
        _turns.Add($"Revit AI: {text}");
        return new TurnResult(text, Array.Empty<string>());
    }

    /// <summary>Limpia el historial local que se reenvía a Codex CLI.</summary>
    public void Reset() => _turns.Clear();

    /// <summary>Construye argumentos seguros para Codex exec.</summary>
    private IEnumerable<string> BuildArgs(string outputPath, IReadOnlyList<ChatAttachment>? attachments)
    {
        yield return "exec";
        yield return "--skip-git-repo-check";
        yield return "--sandbox";
        yield return "read-only";
        yield return "--output-last-message";
        yield return outputPath;
        if (!string.IsNullOrWhiteSpace(_model) && !string.Equals(_model, "session-default", StringComparison.OrdinalIgnoreCase))
        {
            yield return "--model";
            yield return _model!;
        }
        foreach (var imagePath in AttachmentPromptBuilder.GetImagePaths(attachments))
        {
            yield return "--image";
            yield return imagePath;
        }
    }

    /// <summary>Combina reglas del sistema e historial reciente.</summary>
    private string BuildPrompt()
    {
        var recentTurns = _turns.TakeLast(10);
        return _systemPrompt + "\n\nHistorial reciente:\n" + string.Join("\n", recentTurns);
    }

    /// <summary>Elimina el archivo temporal sin romper la respuesta si falla.</summary>
    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { }
    }
}
