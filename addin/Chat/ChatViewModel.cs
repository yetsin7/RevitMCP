using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// ViewModel del panel Mau Code. Sostiene la lista de mensajes, el estado
/// de "pensando" y los comandos para enviar y reiniciar la conversación.
/// El chat orchestrator se inyecta para mantener separadas UI y lógica.
/// </summary>
public sealed class ChatViewModel : INotifyPropertyChanged
{
    private readonly ChatOrchestrator? _orchestrator;
    private readonly bool _isConfigured;

    private string _inputText = string.Empty;
    private bool _isBusy;
    private string _statusText = string.Empty;

    public ChatViewModel(ChatOrchestrator? orchestrator, bool isConfigured)
    {
        _orchestrator = orchestrator;
        _isConfigured = isConfigured;
        Messages = new ObservableCollection<ChatMessage>();

        SendCommand = new RelayCommand(async _ => await SendAsync(), _ => CanSend());
        ResetCommand = new RelayCommand(_ => ResetConversation(), _ => Messages.Count > 0 && !_isBusy);

        if (!_isConfigured)
        {
            Messages.Add(new ChatMessage(ChatRole.System,
                "API key no configurada. Pega tu clave de Anthropic en " +
                $"{ChatConfig.GetConfigFilePath()} (campo \"api_key\") o define la " +
                "variable de entorno ANTHROPIC_API_KEY y reinicia Revit."));
        }
        else
        {
            Messages.Add(new ChatMessage(ChatRole.System,
                "Revit AI listo. Pídeme cosas como “lista los niveles” o “crea una habitación rectangular de 6×4 m”."));
        }
    }

    public ObservableCollection<ChatMessage> Messages { get; }

    public string InputText
    {
        get => _inputText;
        set { _inputText = value; OnPropertyChanged(); ((RelayCommand)SendCommand).RaiseCanExecuteChanged(); }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set { _isBusy = value; OnPropertyChanged(); ((RelayCommand)SendCommand).RaiseCanExecuteChanged(); }
    }

    public string StatusText
    {
        get => _statusText;
        private set { _statusText = value; OnPropertyChanged(); }
    }

    public ICommand SendCommand { get; }
    public ICommand ResetCommand { get; }

    /// <summary>Indica si se puede enviar un mensaje con el estado actual.</summary>
    private bool CanSend() => !_isBusy && _isConfigured && !string.IsNullOrWhiteSpace(_inputText);

    /// <summary>Envía el mensaje actual del input y procesa la respuesta.</summary>
    private async Task SendAsync()
    {
        if (_orchestrator is null) return;
        var text = _inputText.Trim();
        if (string.IsNullOrEmpty(text)) return;

        Messages.Add(new ChatMessage(ChatRole.User, text));
        InputText = string.Empty;
        IsBusy = true;
        StatusText = "Pensando…";

        try
        {
            var result = await _orchestrator.SendAsync(text).ConfigureAwait(true);
            if (result.ExecutedTools.Count > 0)
            {
                Messages.Add(new ChatMessage(ChatRole.Tool, $"Herramientas ejecutadas: {string.Join(", ", result.ExecutedTools)}"));
            }
            Messages.Add(new ChatMessage(ChatRole.Assistant, result.AssistantText));
        }
        catch (Exception ex)
        {
            Messages.Add(new ChatMessage(ChatRole.System, $"Error: {ex.Message}"));
        }
        finally
        {
            IsBusy = false;
            StatusText = string.Empty;
        }
    }

    /// <summary>Limpia la conversación y reinicia el contexto del orquestador.</summary>
    private void ResetConversation()
    {
        _orchestrator?.Reset();
        Messages.Clear();
        Messages.Add(new ChatMessage(ChatRole.System, "Conversación reiniciada."));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName ?? string.Empty));
}

/// <summary>Implementación mínima de ICommand para enlaces WPF.</summary>
internal sealed class RelayCommand : ICommand
{
    private readonly Func<object?, Task> _execute;
    private readonly Predicate<object?>? _canExecute;

    public RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null)
    {
        _execute = arg => { execute(arg); return Task.CompletedTask; };
        _canExecute = canExecute;
    }

    public RelayCommand(Func<object?, Task> execute, Predicate<object?>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;
    public async void Execute(object? parameter) => await _execute(parameter);
    public event EventHandler? CanExecuteChanged;
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
