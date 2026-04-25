using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace RevitMcp.AddIn.Chat;

/// <summary>ViewModel del panel Revit AI y su estado de conversación/modelo.</summary>
public sealed class ChatViewModel : INotifyPropertyChanged
{
    private readonly ChatBackendFactory _backendFactory;
    private readonly string _welcomeMessage;
    private ChatConfig _config;
    private IChatBackend? _backend;
    private ChatProviderOption _selectedProvider;
    private string _selectedModel;
    private string _inputText = string.Empty;
    private bool _isBusy;
    private string _statusText = string.Empty;
    private bool _hasPendingAction;
    private string _lastError = string.Empty;
    private bool _isRefreshingModels;

    public ChatViewModel(ChatConfig config, ChatBackendFactory backendFactory, string welcomeMessage)
    {
        _config = config;
        _backendFactory = backendFactory;
        _welcomeMessage = welcomeMessage;
        ProviderOptions = new ObservableCollection<ChatProviderOption>(ChatProviderOption.All);
        ModelOptions = new ObservableCollection<string>();
        _selectedProvider = ProviderOptions.First(x => x.Provider == _config.Provider);
        _selectedModel = _config.Model;
        var initialModel = _selectedModel;

        Messages = new ObservableCollection<ChatMessage>();
        RefreshModelOptions();
        _config = _config.WithSelection(_selectedProvider.Provider, _selectedModel);
        if (!string.Equals(initialModel, _selectedModel, StringComparison.Ordinal))
        {
            _config.Save();
        }
        _backend = _backendFactory.Create(_config);
        Messages.Add(new ChatMessage(ChatRole.System, welcomeMessage));
        if (_backend is null && !string.IsNullOrWhiteSpace(_config.ValidationMessage)) Messages.Add(new ChatMessage(ChatRole.System, _config.ValidationMessage));
    }

    public ObservableCollection<ChatMessage> Messages { get; }
    public ObservableCollection<ChatProviderOption> ProviderOptions { get; }
    public ObservableCollection<string> ModelOptions { get; }

    public ChatProviderOption SelectedProvider
    {
        get => _selectedProvider;
        set
        {
            if (_selectedProvider == value) return;
            _selectedProvider = value;
            RefreshModelOptions(ChatProviderOption.DefaultModel(value.Provider, _config.CodexSession));
            SaveSelection();
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedModel));
            OnProviderStateChanged();
        }
    }

    public string SelectedModel
    {
        get => _selectedModel;
        set
        {
            if (_selectedModel == value) return;
            _selectedModel = value;
            if (_isRefreshingModels) return;
            SaveSelection();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ActiveModelLabel));
        }
    }

    public string InputText
    {
        get => _inputText;
        set { _inputText = value; OnPropertyChanged(); }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set { _isBusy = value; OnPropertyChanged(); }
    }

    public string StatusText
    {
        get => _statusText;
        private set { _statusText = value; OnPropertyChanged(); }
    }

    public string ActiveModelLabel => SelectedModel == "session-default" ? "sesión local" : SelectedModel;
    public bool RequiresApiKey => SelectedProvider.RequiresApiKey;
    public bool HasApiKey => SelectedProvider.Provider switch
    {
        ChatProvider.Anthropic => !string.IsNullOrWhiteSpace(_config.AnthropicApiKey),
        ChatProvider.OpenAiApi => !string.IsNullOrWhiteSpace(_config.OpenAiApiKey),
        _ => true
    };
    public bool HasPendingAction
    {
        get => _hasPendingAction;
        private set { _hasPendingAction = value; OnPropertyChanged(); }
    }

    /// <summary>Guarda una API key y reconstruye el backend activo.</summary>
    public void SaveApiKey(string apiKey)
    {
        _config = _config.WithApiKey(SelectedProvider.Provider, apiKey.Trim());
        _config.Save();
        RebuildBackend();
        Messages.Add(new ChatMessage(ChatRole.System, $"Credencial guardada para {SelectedProvider.DisplayName}."));
        OnProviderStateChanged();
    }

    /// <summary>Envía el turno actual junto con adjuntos pendientes del usuario.</summary>
    public Task SendWithAttachmentsAsync(IReadOnlyList<ChatAttachment>? attachments) => SendAsync(attachments);

    /// <summary>Arranca una conversación nueva conservando proveedor y modelo.</summary>
    public void StartNewChat()
    {
        _backend?.Reset();
        Messages.Clear();
        HasPendingAction = false;
        Messages.Add(new ChatMessage(ChatRole.System, _welcomeMessage));
    }

    /// <summary>Limpia el historial visible sin tocar la selección actual.</summary>
    public void ClearMessages()
    {
        Messages.Clear();
        HasPendingAction = false;
    }

    /// <summary>Envía el mensaje actual y muestra respuesta o error legible.</summary>
    private async Task SendAsync(IReadOnlyList<ChatAttachment>? attachments = null)
    {
        if (_backend is null) return;
        var text = _inputText.Trim();
        if (string.IsNullOrEmpty(text)) return;

        Messages.Add(new ChatMessage(ChatRole.User, text));
        InputText = string.Empty;
        IsBusy = true;
        _lastError = string.Empty;
        StatusText = $"Pensando con {SelectedProvider.DisplayName} · {SelectedModel}...";

        try
        {
            var result = await _backend.SendAsync(text, attachments).ConfigureAwait(true);
            if (result.ExecutedTools.Count > 0)
            {
                Messages.Add(new ChatMessage(ChatRole.Tool, $"Herramientas ejecutadas: {string.Join(", ", result.ExecutedTools)}"));
            }
            var formattedText = MessageTextFormatter.Format(result.AssistantText);
            Messages.Add(new ChatMessage(ChatRole.Assistant, formattedText));
            HasPendingAction = LooksLikeConfirmationRequest(formattedText);
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            Messages.Add(new ChatMessage(ChatRole.System, $"Error: {ex.Message}"));
        }
        finally
        {
            IsBusy = false;
            StatusText = string.Empty;
        }
    }

    /// <summary>Persiste proveedor/modelo y reconstruye el backend.</summary>
    private void SaveSelection()
    {
        _config = _config.WithSelection(SelectedProvider.Provider, SelectedModel);
        _config.Save();
        RebuildBackend();
    }

    /// <summary>Reconstruye el backend y avisa si falta configuración.</summary>
    private void RebuildBackend()
    {
        _backend?.Reset();
        _backend = _backendFactory.Create(_config);
        if (_backend is null && !string.IsNullOrWhiteSpace(_config.ValidationMessage))
        {
            Messages.Add(new ChatMessage(ChatRole.System, _config.ValidationMessage));
        }
    }

    private void RefreshModelOptions(string? preferredModel = null)
    {
        _isRefreshingModels = true;
        ModelOptions.Clear();
        foreach (var model in ChatProviderOption.ModelsFor(SelectedProvider.Provider, _config.CodexSession)
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ModelOptions.Add(model);
        }
        var targetModel = preferredModel ?? SelectedModel;
        if (ModelOptions.Contains(targetModel))
        {
            _selectedModel = targetModel;
        }
        else
        {
            _selectedModel = ModelOptions.FirstOrDefault() ?? SelectedModel;
        }
        _isRefreshingModels = false;
    }

    private void OnProviderStateChanged()
    {
        OnPropertyChanged(nameof(RequiresApiKey));
        OnPropertyChanged(nameof(HasApiKey));
        OnPropertyChanged(nameof(ActiveModelLabel));
    }

    /// <summary>Detecta si la respuesta del modelo dejó una confirmación pendiente.</summary>
    private static bool LooksLikeConfirmationRequest(string text) =>
        text.Contains("confirm", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("¿", StringComparison.Ordinal) && text.Contains("deseas", StringComparison.OrdinalIgnoreCase);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName ?? string.Empty));
}
