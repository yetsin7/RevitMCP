using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Cliente que usa el CLI de Claude Code (<c>claude.exe</c>) como motor
/// del chat en lugar de la Anthropic API. Usa la sesión autenticada del
/// usuario (suscripción Pro/Max) y los MCPs ya registrados — incluyendo
/// el nuestro (<c>revit</c>), que expone las 52 herramientas.
///
/// Cada turno se ejecuta como <c>claude -p "&lt;mensaje&gt;" --output-format json
/// --append-system-prompt "&lt;reglas&gt;"</c>. La sesión se mantiene con
/// <c>--resume &lt;session_id&gt;</c> después del primer turno.
/// </summary>
public sealed class ClaudeCliClient : IChatBackend
{
    private readonly string _claudeExePath;
    private readonly string _systemPromptAppend;
    private readonly string? _model;
    private string? _sessionId;

    public ClaudeCliClient(string claudeExePath, string systemPromptAppend, string? model = null)
    {
        _claudeExePath = claudeExePath;
        _systemPromptAppend = systemPromptAppend;
        _model = model;
    }

    /// <summary>
    /// Envía un mensaje del usuario al CLI y devuelve la respuesta final
    /// del modelo. La primera invocación arranca una sesión nueva; las
    /// siguientes la continúan vía <c>--resume</c>.
    /// </summary>
    public async Task<TurnResult> SendAsync(
        string userMessage,
        IReadOnlyList<ChatAttachment>? attachments = null,
        CancellationToken cancel = default)
    {
        var args = BuildArgs(AttachmentPromptBuilder.Build(userMessage, attachments));
        var psi = new ProcessStartInfo(_claudeExePath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var proc = new Process { StartInfo = psi };
        proc.Start();

        var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancel);
        var stderrTask = proc.StandardError.ReadToEndAsync(cancel);

        await proc.WaitForExitAsync(cancel).ConfigureAwait(false);
        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);

        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException(CliErrorFormatter.Format("Claude CLI", proc.ExitCode, stdout, stderr));
        }

        return ParseResponse(stdout);
    }

    /// <summary>Reinicia la sesión: el siguiente <c>SendAsync</c> arranca una conversación nueva.</summary>
    public void Reset() => _sessionId = null;

    /// <summary>Construye la lista de argumentos según si hay sesión previa o no.</summary>
    private List<string> BuildArgs(string userMessage)
    {
        var args = new List<string>
        {
            "-p", userMessage,
            "--output-format", "json",
            "--append-system-prompt", _systemPromptAppend,
            "--dangerously-skip-permissions",
            "--permission-mode", "bypassPermissions"
        };
        if (!string.IsNullOrWhiteSpace(_model))
        {
            args.Add("--model");
            args.Add(_model!);
        }
        if (!string.IsNullOrWhiteSpace(_sessionId))
        {
            args.Add("--resume");
            args.Add(_sessionId!);
        }
        return args;
    }

    /// <summary>
    /// Parsea la salida JSON del CLI y extrae texto + session_id.
    /// El formato típico contiene <c>result</c> (texto) y <c>session_id</c>.
    /// Si algo falla, devolvemos el stdout crudo como texto.
    /// </summary>
    private TurnResult ParseResponse(string stdout)
    {
        var trimmed = stdout.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return new TurnResult("(respuesta vacía del CLI)", Array.Empty<string>());
        }

        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            var root = doc.RootElement;

            if (root.TryGetProperty("session_id", out var sid) && sid.ValueKind == JsonValueKind.String)
            {
                _sessionId = sid.GetString();
            }

            string text = trimmed;
            if (root.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.String)
            {
                text = result.GetString() ?? trimmed;
            }
            else if (root.TryGetProperty("text", out var txt) && txt.ValueKind == JsonValueKind.String)
            {
                text = txt.GetString() ?? trimmed;
            }

            // Leer tokens reales del CLI: input + cache_creation + cache_read + output
            int tokens = 0;
            if (root.TryGetProperty("usage", out var usage))
            {
                tokens += usage.TryGetProperty("input_tokens",                out var inp)   ? inp.GetInt32()   : 0;
                tokens += usage.TryGetProperty("output_tokens",               out var out_)  ? out_.GetInt32()  : 0;
                tokens += usage.TryGetProperty("cache_creation_input_tokens", out var cCre)  ? cCre.GetInt32()  : 0;
                tokens += usage.TryGetProperty("cache_read_input_tokens",     out var cRead) ? cRead.GetInt32() : 0;
            }

            // Fallback: estimar desde cost_usd si no hay usage (precio promedio Sonnet ~$6.6/MTok)
            if (tokens == 0 && root.TryGetProperty("total_cost_usd", out var cost))
            {
                var usd = cost.ValueKind == JsonValueKind.Number ? cost.GetDouble() : 0.0;
                if (usd > 0) tokens = (int)(usd * 1_000_000.0 / 6.6);
            }

            return new TurnResult(text, Array.Empty<string>(), tokens);
        }
        catch (JsonException)
        {
            // No es JSON válido — el CLI puede haber emitido texto plano.
            return new TurnResult(trimmed, Array.Empty<string>());
        }
    }
}
