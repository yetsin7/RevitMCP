namespace RevitMcp.AddIn.Chat;

/// <summary>Contrato opcional para backends que reportan progreso en tiempo real.</summary>
public interface IProgressReporting
{
    /// <summary>
    /// Callback que el backend llama durante la ejecución.
    /// Prefijo "tool:" indica el nombre de una herramienta que acaba de iniciar.
    /// </summary>
    Action<string>? OnProgress { get; set; }
}

/// <summary>
/// Contrato común para cualquier motor que el chat pueda usar para
/// generar respuestas: API directa de Anthropic, CLI de Claude Code,
/// o (a futuro) Ollama, OpenAI, etc.
/// </summary>
public interface IChatBackend
{
    /// <summary>Envía el mensaje del usuario y devuelve la respuesta final.</summary>
    Task<TurnResult> SendAsync(
        string userMessage,
        IReadOnlyList<ChatAttachment>? attachments = null,
        CancellationToken cancel = default);

    /// <summary>Reinicia la conversación (olvida el contexto previo).</summary>
    void Reset();
}
