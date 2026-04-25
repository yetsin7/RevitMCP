using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace RevitMcp.AddIn.Chat;

/// <summary>Rol de un mensaje en la conversación.</summary>
public enum ChatRole
{
    User,
    Assistant,
    System,
    Tool,
    Execution
}

/// <summary>
/// Mensaje individual del chat. Los mensajes de tipo Execution son la
/// tarjeta collapsible que muestra en tiempo real lo que está ejecutando
/// el modelo; permanecen en el historial con un chevron para expandirlos.
/// </summary>
public sealed class ChatMessage : INotifyPropertyChanged
{
    private string _text;
    private bool _isCollapsed = true;

    public ChatMessage(ChatRole role, string text)
    {
        Role     = role;
        _text    = text;
        Timestamp = DateTime.Now;
        if (role == ChatRole.Execution)
            TraceItems = new ObservableCollection<string>();
    }

    public ChatRole  Role      { get; }
    public DateTime  Timestamp { get; }

    public string Text
    {
        get => _text;
        set { _text = value; OnPropertyChanged(); }
    }

    /// <summary>Líneas de traza visibles dentro de la tarjeta de ejecución.</summary>
    public ObservableCollection<string>? TraceItems { get; }

    /// <summary>Controla si la tarjeta de ejecución está compactada.</summary>
    public bool IsCollapsed
    {
        get => _isCollapsed;
        set
        {
            _isCollapsed = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsExpanded));
            OnPropertyChanged(nameof(ChevronIcon));
        }
    }

    public bool IsExpanded   => !IsCollapsed;
    public string ChevronIcon => IsCollapsed ? "▸" : "▾";

    public bool IsUserMessage      => Role == ChatRole.User;
    public bool IsAssistantMessage => Role == ChatRole.Assistant;
    public bool IsSystemMessage    => Role == ChatRole.System;
    public bool IsToolCall         => Role == ChatRole.Tool;
    public bool IsExecutionMessage => Role == ChatRole.Execution;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name ?? string.Empty));
}
