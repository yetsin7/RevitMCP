using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace RevitMcp.AddIn.Chat;

/// <summary>ViewModel del panel Revit AI — conversación, selección de modelo y estado de ejecución.</summary>
public sealed class ChatViewModel : INotifyPropertyChanged
{
    private const string ApprovalGrantMessage =
        "Sí, autorizo el acceso a las herramientas de Revit para continuar en este panel.";
    private const string ApprovalGrantAllMessage =
        "Sí a todo. Autorizo todos los comandos de herramientas de Revit durante esta sesión.";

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
    private bool _hasPendingToolApproval;
    private string _pendingToolApprovalText = string.Empty;
    private bool _allowAllToolApprovals;
    private string _elapsedText = string.Empty;
    private readonly Stopwatch _stopwatch = new();
    private CancellationTokenSource? _dismissCts;

    private readonly System.Windows.Threading.Dispatcher _uiDispatcher =
        System.Windows.Threading.Dispatcher.CurrentDispatcher;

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
        TraceLines = new ObservableCollection<string>();
        TraceLines.CollectionChanged += (_, __) => OnPropertyChanged(nameof(HasExecutionPanel));

        RefreshModelOptions();
        _config = _config.WithSelection(_selectedProvider.Provider, _selectedModel);
        if (!string.Equals(initialModel, _selectedModel, StringComparison.Ordinal)) _config.Save();

        _backend = _backendFactory.Create(_config);
        WireProgressCallback();

        Messages.Add(new ChatMessage(ChatRole.System, welcomeMessage));
        if (_backend is null && !string.IsNullOrWhiteSpace(_config.ValidationMessage))
            Messages.Add(new ChatMessage(ChatRole.System, _config.ValidationMessage));
    }

    public ObservableCollection<ChatMessage> Messages { get; }
    public ObservableCollection<string> TraceLines { get; }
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
        private set { _isBusy = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasExecutionPanel)); }
    }

    public string StatusText
    {
        get => _statusText;
        private set { _statusText = value; OnPropertyChanged(); }
    }

    public string ElapsedText
    {
        get => _elapsedText;
        private set { _elapsedText = value; OnPropertyChanged(); }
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

    public bool HasPendingToolApproval
    {
        get => _hasPendingToolApproval;
        private set { _hasPendingToolApproval = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasExecutionPanel)); }
    }

    public string PendingToolApprovalText
    {
        get => _pendingToolApprovalText;
        private set { _pendingToolApprovalText = value; OnPropertyChanged(); }
    }

    public bool HasExecutionPanel => IsBusy || HasPendingToolApproval || TraceLines.Count > 0;

    /// <summary>Guarda una API key y reconstruye el backend activo.</summary>
    public void SaveApiKey(string apiKey)
    {
        _config = _config.WithApiKey(SelectedProvider.Provider, apiKey.Trim());
        _config.Save();
        RebuildBackend();
        Messages.Add(new ChatMessage(ChatRole.System, $"Credencial guardada para {SelectedProvider.DisplayName}."));
        OnProviderStateChanged();
    }

    public Task SendWithAttachmentsAsync(IReadOnlyList<ChatAttachment>? attachments) => SendAsync(attachments);

    /// <summary>Arranca una conversación nueva conservando proveedor y modelo.</summary>
    public void StartNewChat()
    {
        _backend?.Reset();
        Messages.Clear();
        TraceLines.Clear();
        ElapsedText = string.Empty;
        HasPendingAction = false;
        HasPendingToolApproval = false;
        Messages.Add(new ChatMessage(ChatRole.System, _welcomeMessage));
    }

    /// <summary>Limpia el historial visible sin tocar la selección actual.</summary>
    public void ClearMessages()
    {
        Messages.Clear();
        TraceLines.Clear();
        ElapsedText = string.Empty;
        HasPendingAction = false;
        HasPendingToolApproval = false;
    }

    /// <summary>Aprueba una solicitud pendiente y opcionalmente la recuerda toda la sesión.</summary>
    public Task ApproveToolAccessAsync(bool rememberForSession)
    {
        if (!HasPendingToolApproval) return Task.CompletedTask;
        _allowAllToolApprovals = _allowAllToolApprovals || rememberForSession;
        var prompt = rememberForSession ? ApprovalGrantAllMessage : ApprovalGrantMessage;
        PendingToolApprovalText = string.Empty;
        HasPendingToolApproval = false;
        AppendTrace(rememberForSession ? "Permisos aprobados para toda la sesión." : "Permiso aprobado.");
        return SendAsync(null, prompt, false, false);
    }

    /// <summary>Rechaza la solicitud pendiente.</summary>
    public void RejectToolAccess()
    {
        if (!HasPendingToolApproval) return;
        PendingToolApprovalText = string.Empty;
        HasPendingToolApproval = false;
        AppendTrace("Permiso rechazado por el usuario.");
        Messages.Add(new ChatMessage(ChatRole.System, "No se autorizó el acceso a herramientas de Revit."));
    }

    // ── Privado ─────────────────────────────────────────────────────────────

    private async Task SendAsync(
        IReadOnlyList<ChatAttachment>? attachments = null,
        string? overrideText = null,
        bool addUserBubble = true,
        bool allowAutoApproval = true)
    {
        if (_backend is null) return;
        var text = (overrideText ?? _inputText).Trim();
        if (string.IsNullOrEmpty(text)) return;

        // Cancela el auto-dismiss anterior si el usuario envía otro mensaje.
        _dismissCts?.Cancel();

        if (addUserBubble) Messages.Add(new ChatMessage(ChatRole.User, text));
        if (overrideText is null) InputText = string.Empty;

        IsBusy = true;
        _lastError = string.Empty;
        ElapsedText = string.Empty;
        _stopwatch.Restart();

        StatusText = $"{SelectedProvider.DisplayName} · {ActiveModelLabel}";
        AppendTrace(StatusText);

        try
        {
            var result = await _backend.SendAsync(text, attachments).ConfigureAwait(true);

            _stopwatch.Stop();
            var elapsed = _stopwatch.Elapsed.TotalSeconds;
            ElapsedText = $"{elapsed:F1} s";

            if (result.ExecutedTools.Count > 0)
            {
                AppendTrace($"✓ {string.Join(", ", result.ExecutedTools)} — {elapsed:F1}s");
            }
            else
            {
                AppendTrace($"Respuesta en {elapsed:F1}s.");
            }

            var formattedText = MessageTextFormatter.Format(result.AssistantText);
            if (await TryHandleToolApprovalAsync(formattedText, allowAutoApproval).ConfigureAwait(true)) return;
            Messages.Add(new ChatMessage(ChatRole.Assistant, formattedText));
            HasPendingAction = LooksLikeConfirmationRequest(formattedText);

            // Auto-dismiss del panel de ejecución tras 6 segundos.
            ScheduleDismiss();
        }
        catch (Exception ex)
        {
            _stopwatch.Stop();
            _lastError = ex.Message;
            AppendTrace($"Error ({_stopwatch.Elapsed.TotalSeconds:F1}s): {ex.Message}");
            Messages.Add(new ChatMessage(ChatRole.System, $"Error: {ex.Message}"));
        }
        finally
        {
            IsBusy = false;
            StatusText = string.Empty;
        }
    }

    /// <summary>Desaparece el panel de ejecución 6 segundos después de la respuesta.</summary>
    private void ScheduleDismiss()
    {
        _dismissCts = new CancellationTokenSource();
        var token = _dismissCts.Token;
        _ = Task.Delay(6000, token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                TraceLines.Clear();
                ElapsedText = string.Empty;
            });
        }, TaskScheduler.Default);
    }

    /// <summary>Conecta el callback de progreso al backend si soporta IProgressReporting.</summary>
    private void WireProgressCallback()
    {
        if (_backend is IProgressReporting pr)
        {
            pr.OnProgress = OnBackendProgress;
        }
    }

    /// <summary>Recibe eventos de progreso del orquestador — siempre llega desde un thread del pool,
    /// por eso se despacha al hilo de UI antes de tocar las ObservableCollections.</summary>
    private void OnBackendProgress(string message)
    {
        _uiDispatcher.BeginInvoke(() =>
        {
            if (message.StartsWith("tool:", StringComparison.Ordinal))
            {
                var toolName = message[5..];
                AppendTrace($"→ {toolName}");
                Messages.Add(new ChatMessage(ChatRole.Tool, toolName));
            }
            else
            {
                AppendTrace(message);
            }
        });
    }

    private void SaveSelection()
    {
        _config = _config.WithSelection(SelectedProvider.Provider, SelectedModel);
        _config.Save();
        RebuildBackend();
    }

    private void RebuildBackend()
    {
        _backend?.Reset();
        _backend = _backendFactory.Create(_config);
        WireProgressCallback();
        if (_backend is null && !string.IsNullOrWhiteSpace(_config.ValidationMessage))
            Messages.Add(new ChatMessage(ChatRole.System, _config.ValidationMessage));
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
        _selectedModel = ModelOptions.Contains(targetModel)
            ? targetModel
            : ModelOptions.FirstOrDefault() ?? SelectedModel;
        _isRefreshingModels = false;
    }

    private void OnProviderStateChanged()
    {
        OnPropertyChanged(nameof(RequiresApiKey));
        OnPropertyChanged(nameof(HasApiKey));
        OnPropertyChanged(nameof(ActiveModelLabel));
    }

    private void AppendTrace(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        TraceLines.Add($"{DateTime.Now:HH:mm:ss}  {text}");
        while (TraceLines.Count > 10) TraceLines.RemoveAt(0);
    }

    private async Task<bool> TryHandleToolApprovalAsync(string text, bool allowAutoApproval)
    {
        if (!LooksLikeToolApprovalRequest(text)) return false;
        if (_allowAllToolApprovals && allowAutoApproval)
        {
            AppendTrace("Aprobación global activa. Reintentando automáticamente.");
            await SendAsync(null, ApprovalGrantAllMessage, false, false).ConfigureAwait(true);
            return true;
        }
        PendingToolApprovalText =
            "Revit AI necesita permiso para usar herramientas del MCP de Revit en este panel.";
        HasPendingToolApproval = true;
        AppendTrace("Esperando autorización para herramientas de Revit.");
        return true;
    }

    private static bool LooksLikeConfirmationRequest(string text) =>
        text.Contains("confirm", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("¿", StringComparison.Ordinal) && text.Contains("deseas", StringComparison.OrdinalIgnoreCase);

    private static bool LooksLikeToolApprovalRequest(string text) =>
        text.Contains("mcp__revit__execute_tool", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("mcp__revit__search_tools", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("acepta los permisos", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("diálogo de autorización", StringComparison.OrdinalIgnoreCase) ||
        (text.Contains("allow", StringComparison.OrdinalIgnoreCase) &&
         text.Contains("herramientas de revit", StringComparison.OrdinalIgnoreCase));

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name ?? string.Empty));
}
