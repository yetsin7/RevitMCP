namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Rol de un mensaje en la conversación. Sigue la convención de la API
/// de Anthropic Messages.
/// </summary>
public enum ChatRole
{
    User,
    Assistant,
    System,
    Tool
}

/// <summary>
/// Mensaje individual del chat. Mantiene el rol, el texto visible al
/// usuario y un timestamp para ordenar y mostrar.
/// </summary>
public sealed class ChatMessage
{
    public ChatMessage(ChatRole role, string text)
    {
        Role = role;
        Text = text;
        Timestamp = DateTime.Now;
    }

    public ChatRole Role { get; }
    public string Text { get; set; }
    public DateTime Timestamp { get; }

    /// <summary>Etiqueta corta para mostrar en la UI ("Tú", "Mau Code", etc.).</summary>
    public string DisplayRole => Role switch
    {
        ChatRole.User => "Tú",
        ChatRole.Assistant => "Revit AI",
        ChatRole.System => "Sistema",
        ChatRole.Tool => "Revit",
        _ => Role.ToString()
    };

    /// <summary>Propiedades bool para bindings directos de Visibility en XAML, evitando DataTriggers.</summary>
    public bool IsUserMessage => Role == ChatRole.User;
    public bool IsAssistantMessage => Role == ChatRole.Assistant;
    public bool IsSystemMessage => Role == ChatRole.System;
    public bool IsToolCall => Role == ChatRole.Tool;
}
