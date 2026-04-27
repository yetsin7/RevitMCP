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
    private bool _hasPendingToolApproval;
    private string _pendingToolApprovalText = string.Empty;
    private bool _allowAllToolApprovals;
    private readonly Stopwatch _stopwatch = new();
    private ChatMessage? _executionMessage;

    private readonly System.Windows.Threading.Dispatcher _uiDispatcher =
        System.Windows.Threading.Dispatcher.CurrentDispatcher;

    public ChatViewModel(ChatConfig config, ChatBackendFactory backendFactory, string welcomeMessage)
    {
        _config          = config;
        _backendFactory  = backendFactory;
        _welcomeMessage  = welcomeMessage;
        ProviderOptions  = new ObservableCollection<ChatProviderOption>(ChatProviderOption.All);
        ModelOptions     = new ObservableCollection<string>();
        _selectedProvider = ProviderOptions.First(x => x.Provider == _config.Provider);
        _selectedModel   = _config.Model;
        var initialModel = _selectedModel;

        Messages = new ObservableCollection<ChatMessage>();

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

    public string ActiveModelLabel => SelectedModel == "session-default" ? "sesión local" : SelectedModel;

    // ── Token usage bars ────────────────────────────────────────────────────
    private const double BarMaxPx = 48.0;

    public bool ShowTokenBars =>
        _selectedProvider.Provider is ChatProvider.ClaudeCli or ChatProvider.Anthropic;

    public double DailyUsagePercent  => Math.Min(100, TokenUsageTracker.LatestDayTokens * 100.0 / TokenUsageTracker.DailyLimit);
    public double WeeklyUsagePercent => Math.Min(100, TokenUsageTracker.WeekTokens      * 100.0 / TokenUsageTracker.WeeklyLimit);
    public double DailyBarWidthPx    => DailyUsagePercent  * BarMaxPx / 100.0;
    public double WeeklyBarWidthPx   => WeeklyUsagePercent * BarMaxPx / 100.0;

    public string TokenUsageTooltip
    {
        get
        {
            var recent = TokenUsageTracker.LatestDayTokens;
            var week   = TokenUsageTracker.WeekTokens;
            return $"Uso reciente: {recent:N0} tokens\n" +
                   $"Semana:       {week:N0} tokens\n" +
                   $"Fuente: Claude Desktop (buddy-tokens.json)\n" +
                   $"Límites: {TokenUsageTracker.DailyLimit / 1_000:N0}k diario · {TokenUsageTracker.WeeklyLimit / 1_000:N0}k semanal";
        }
    }

    public bool RequiresApiKey => SelectedProvider.RequiresApiKey;
    public bool HasApiKey => SelectedProvider.Provider switch
    {
        ChatProvider.Anthropic  => !string.IsNullOrWhiteSpace(_config.AnthropicApiKey),
        ChatProvider.OpenAiApi  => !string.IsNullOrWhiteSpace(_config.OpenAiApiKey),
        _ => true
    };

    // ── Ajustes rápidos ─────────────────────────────────────────────────────
    public string CliStatusText
    {
        get
        {
            var path = _config.ClaudeExePath;
            if (string.IsNullOrWhiteSpace(path)) return "claude.exe: no configurado";
            return System.IO.File.Exists(path) ? $"✓  {path}" : $"✗  {path}";
        }
    }
    public bool CliIsValid => !string.IsNullOrWhiteSpace(_config.ClaudeExePath) &&
                              System.IO.File.Exists(_config.ClaudeExePath);
    public string ConfigFilePath => ChatConfig.GetConfigFilePath();
    public string DataFolderPath => System.IO.Path.GetDirectoryName(ChatConfig.GetConfigFilePath()) ?? string.Empty;
    public string TokenLimitsText =>
        $"Diario: {TokenUsageTracker.DailyLimit / 1_000:N0} k · Semanal: {TokenUsageTracker.WeeklyLimit / 1_000:N0} k";

    public bool HasPendingToolApproval
    {
        get => _hasPendingToolApproval;
        private set { _hasPendingToolApproval = value; OnPropertyChanged(); }
    }

    public string PendingToolApprovalText
    {
        get => _pendingToolApprovalText;
        private set { _pendingToolApprovalText = value; OnPropertyChanged(); }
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

    public Task SendWithAttachmentsAsync(IReadOnlyList<ChatAttachment>? attachments) => SendAsync(attachments);

    public void StartNewChat()
    {
        SaveCurrentSession();
        _backend?.Reset();
        Messages.Clear();
        _executionMessage = null;
        HasPendingToolApproval = false;
        Messages.Add(new ChatMessage(ChatRole.System, _welcomeMessage));
    }

    /// <summary>Guarda los mensajes actuales en el historial del proyecto activo.</summary>
    public void SaveCurrentSession() =>
        ChatHistoryService.SaveSession(RevitProjectContext.CurrentDocumentPath, Messages);

    /// <summary>Carga los mensajes de una sesión guardada, reemplazando la conversación actual.</summary>
    public void RestoreSession(IReadOnlyList<SavedChatMessage> messages)
    {
        _backend?.Reset();
        Messages.Clear();
        _executionMessage = null;
        HasPendingToolApproval = false;

        foreach (var m in messages)
        {
            var role = m.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase)
                ? ChatRole.Assistant
                : ChatRole.User;
            Messages.Add(new ChatMessage(role, m.Text));
        }

        Messages.Add(new ChatMessage(ChatRole.System, "↩ Sesión restaurada desde el historial."));
    }

    public Task ApproveToolAccessAsync(bool rememberForSession)
    {
        if (!HasPendingToolApproval) return Task.CompletedTask;
        _allowAllToolApprovals = _allowAllToolApprovals || rememberForSession;
        var prompt = rememberForSession ? ApprovalGrantAllMessage : ApprovalGrantMessage;
        PendingToolApprovalText = string.Empty;
        HasPendingToolApproval  = false;
        AppendTrace(rememberForSession ? "Permisos aprobados para toda la sesión." : "Permiso aprobado.");
        return SendAsync(null, prompt, false, false);
    }

    public void RejectToolAccess()
    {
        if (!HasPendingToolApproval) return;
        PendingToolApprovalText = string.Empty;
        HasPendingToolApproval  = false;
        AppendTrace("Permiso rechazado por el usuario.");
        Messages.Add(new ChatMessage(ChatRole.System, "No se autorizó el acceso a herramientas de Revit."));
    }

    // ── Privado ─────────────────────────────────────────────────────────────

    private bool _isRefreshingModels;

    private async Task SendAsync(
        IReadOnlyList<ChatAttachment>? attachments = null,
        string? overrideText = null,
        bool addUserBubble = true,
        bool allowAutoApproval = true)
    {
        if (_backend is null) return;
        var text = (overrideText ?? _inputText).Trim();
        if (string.IsNullOrEmpty(text)) return;

        if (addUserBubble) Messages.Add(new ChatMessage(ChatRole.User, text));
        if (overrideText is null) InputText = string.Empty;

        // Crear tarjeta de ejecución en el flujo del chat (solo una por turno completo)
        if (addUserBubble || _executionMessage is null)
        {
            _executionMessage = new ChatMessage(ChatRole.Execution,
                $"Ejecutando · {SelectedProvider.DisplayName} · {ActiveModelLabel}");
            Messages.Add(_executionMessage);
        }

        IsBusy = true;
        _stopwatch.Restart();

        try
        {
            var result = await _backend.SendAsync(text, attachments).ConfigureAwait(true);
            _stopwatch.Stop();
            var elapsed = _stopwatch.Elapsed.TotalSeconds;

            // Acumular tokens reales que reporta el CLI (input+cache+output).
            // Fallback solo si el backend no reporta nada (Anthropic API directo sin usage).
            var tokens = result.TokensConsumed > 0
                ? result.TokensConsumed
                : (text.Length + result.AssistantText.Length) / 4;
            TokenUsageTracker.AddTokens(tokens);
            NotifyTokenBars();

            // Actualizar texto de la tarjeta con el resumen final
            if (result.ExecutedTools.Count > 0)
            {
                var tools = string.Join(", ", result.ExecutedTools.Distinct());
                _executionMessage.Text = $"✓ {tools} — {elapsed:F1}s";
            }
            else
            {
                _executionMessage.Text = $"✓ Completado en {elapsed:F1}s";
            }

            var formattedText = MessageTextFormatter.Format(result.AssistantText);
            if (await TryHandleToolApprovalAsync(formattedText, allowAutoApproval).ConfigureAwait(true)) return;
            Messages.Add(new ChatMessage(ChatRole.Assistant, formattedText));
            _executionMessage = null;
        }
        catch (Exception ex)
        {
            _stopwatch.Stop();
            if (_executionMessage is not null)
                _executionMessage.Text = $"✗ Error ({_stopwatch.Elapsed.TotalSeconds:F1}s): {ex.Message}";
            Messages.Add(new ChatMessage(ChatRole.System, $"Error: {ex.Message}"));
            _executionMessage = null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void WireProgressCallback()
    {
        if (_backend is IProgressReporting pr) pr.OnProgress = OnBackendProgress;
    }

    private void OnBackendProgress(string message)
    {
        _uiDispatcher.BeginInvoke(() =>
        {
            if (message.StartsWith("tool:", StringComparison.Ordinal))
                AppendTrace($"⚡ {message[5..]}");
            else
                AppendTrace(message);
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
        OnPropertyChanged(nameof(ShowTokenBars));
    }

    private void NotifyTokenBars()
    {
        OnPropertyChanged(nameof(DailyUsagePercent));
        OnPropertyChanged(nameof(WeeklyUsagePercent));
        OnPropertyChanged(nameof(DailyBarWidthPx));
        OnPropertyChanged(nameof(WeeklyBarWidthPx));
        OnPropertyChanged(nameof(TokenUsageTooltip));
    }

    /// <summary>Añade una línea de traza a la tarjeta de ejecución activa.</summary>
    private void AppendTrace(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || _executionMessage?.TraceItems is null) return;
        _executionMessage.TraceItems.Add($"{DateTime.Now:HH:mm:ss}  {text}");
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
        AppendTrace("Esperando autorización del usuario.");
        PendingToolApprovalText =
            "Revit AI necesita permiso para usar herramientas del MCP de Revit en este panel.";
        HasPendingToolApproval = true;
        return true;
    }

    private static bool LooksLikeToolApprovalRequest(string text) =>
        text.Contains("mcp__revit__execute_tool",     StringComparison.OrdinalIgnoreCase) ||
        text.Contains("mcp__revit__search_tools",     StringComparison.OrdinalIgnoreCase) ||
        text.Contains("acepta los permisos",          StringComparison.OrdinalIgnoreCase) ||
        text.Contains("diálogo de autorización",      StringComparison.OrdinalIgnoreCase) ||
        (text.Contains("allow",                       StringComparison.OrdinalIgnoreCase) &&
         text.Contains("herramientas de revit",       StringComparison.OrdinalIgnoreCase));

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name ?? string.Empty));
}
