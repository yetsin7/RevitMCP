using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace RevitMcp.AddIn.Chat;

/// <summary>Coordina atajos, botones y adjuntos del panel de chat.</summary>
public partial class ChatPane : UserControl
{
    private const int MaxAttachments = 10;
    private readonly ObservableCollection<ChatAttachment> _pendingAttachments = new();

    public ChatPane(ChatViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        AttachmentItems.ItemsSource = _pendingAttachments;
        viewModel.Messages.CollectionChanged += (_, __) => Dispatcher.BeginInvoke(new Action(ScrollToBottom));

        // Fuerza software rendering para evitar crashes de DirectX en el host de Revit.
        Loaded += (_, _) =>
        {
            if (PresentationSource.FromVisual(this) is System.Windows.Interop.HwndSource src &&
                src.CompositionTarget != null)
                src.CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        };
    }

    /// <summary>Hace scroll al final cuando entra un mensaje nuevo.</summary>
    private void ScrollToBottom() => MessagesScroll.ScrollToEnd();

    /// <summary>Envía con Enter; Shift+Enter inserta salto de línea.</summary>
    private async void InputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers == ModifierKeys.Shift) return;
        e.Handled = true;
        await SendCurrentTurnAsync();
    }

    /// <summary>Dispara el envío desde el botón circular del compositor.</summary>
    private async void SendButton_Click(object sender, RoutedEventArgs e) => await SendCurrentTurnAsync();

    /// <summary>Arranca un chat nuevo conservando proveedor y modelo.</summary>
    private void NewChatButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ChatViewModel vm) return;
        vm.StartNewChat();
        _pendingAttachments.Clear();
    }

    /// <summary>Carga el historial del proyecto activo y muestra el popup.</summary>
    private void HistoryButton_Click(object sender, RoutedEventArgs e)
    {
        var sessions = ChatHistoryService.GetSessionSummaries(RevitProjectContext.CurrentDocumentPath);
        HistoryTitleLabel.Text = $"Historial — {RevitProjectContext.CurrentProjectName}";
        HistorySessionList.ItemsSource = sessions;
        HistoryEmptyState.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        HistoryPopup.IsOpen = !HistoryPopup.IsOpen;
    }

    /// <summary>Guarda la sesión actual y restaura la sesión seleccionada desde el historial.</summary>
    private void HistoryItemRestore_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ChatSessionSummary session } || DataContext is not ChatViewModel vm) return;
        vm.SaveCurrentSession();
        vm.RestoreSession(session.Messages);
        _pendingAttachments.Clear();
        HistoryPopup.IsOpen = false;
    }

    /// <summary>Abre selector de archivos para imágenes y PDFs (máx. 10 por mensaje).</summary>
    private void AttachButton_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingAttachments.Count >= MaxAttachments)
        {
            MessageBox.Show($"Ya tienes {MaxAttachments} archivos adjuntos. Envía el mensaje primero.",
                "Revit AI", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new OpenFileDialog
        {
            Multiselect = true,
            Filter = "Todos los soportados|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.pdf;*.rfa;*.rvt;*.rte;*.rft" +
                     "|Imágenes|*.png;*.jpg;*.jpeg;*.webp;*.bmp" +
                     "|PDF|*.pdf" +
                     "|Archivos Revit|*.rfa;*.rvt;*.rte;*.rft"
        };
        if (dialog.ShowDialog() != true) return;

        int skipped = 0;
        foreach (var filePath in dialog.FileNames.Where(File.Exists))
        {
            if (_pendingAttachments.Count >= MaxAttachments) { skipped++; continue; }
            if (_pendingAttachments.Any(x => x.FilePath.Equals(filePath, StringComparison.OrdinalIgnoreCase))) continue;
            _pendingAttachments.Add(new ChatAttachment(filePath, Path.GetFileName(filePath), Classify(filePath)));
        }

        if (skipped > 0)
            MessageBox.Show($"Se omitieron {skipped} archivo(s) — límite de {MaxAttachments} por mensaje.",
                "Revit AI", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>Quita un adjunto individual de la bandeja del compositor.</summary>
    private void RemoveAttachmentButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ChatAttachment attachment }) _pendingAttachments.Remove(attachment);
    }

    /// <summary>Abre o cierra el popup de ajustes.</summary>
    private void SettingsButton_Click(object sender, RoutedEventArgs e)
        => SettingsPopup.IsOpen = !SettingsPopup.IsOpen;

    /// <summary>Abre el archivo config.json en el editor predeterminado.</summary>
    private void OpenConfigFile_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ChatViewModel vm) return;
        var path = vm.ConfigFilePath;
        if (!System.IO.File.Exists(path))
        {
            MessageBox.Show($"El archivo no existe todavía:\n{path}\n\nEnvía un mensaje primero para generarlo.",
                "Revit AI", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        SettingsPopup.IsOpen = false;
    }

    /// <summary>Abre la carpeta de datos de Revit AI en el Explorador.</summary>
    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ChatViewModel vm) return;
        var folder = vm.DataFolderPath;
        if (!System.IO.Directory.Exists(folder))
            System.IO.Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        SettingsPopup.IsOpen = false;
    }

    /// <summary>Abre o cierra el popup del selector de proveedores.</summary>
    private void ProviderDropdownButton_Click(object sender, RoutedEventArgs e)
        => ProviderPopup.IsOpen = !ProviderPopup.IsOpen;

    /// <summary>Selecciona el proveedor tocado y cierra el popup.</summary>
    private void ProviderItemSelect_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ChatProviderOption option } || DataContext is not ChatViewModel vm) return;
        vm.SelectedProvider = option;
        ProviderPopup.IsOpen = false;
    }

    /// <summary>Copia el texto del mensaje con doble clic.</summary>
    private void MessageBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && sender is FrameworkElement { DataContext: ChatMessage message })
            Clipboard.SetText(message.Text);
    }

    /// <summary>Alterna el estado collapsible de la tarjeta de ejecución.</summary>
    private void ExecutionChevron_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ChatMessage msg }) msg.IsCollapsed = !msg.IsCollapsed;
    }

    /// <summary>Expande/colapsa la tarjeta de ejecución al hacer clic en cualquier parte de ella.</summary>
    private void ExecutionCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ChatMessage msg } && msg.IsExecutionMessage)
        {
            msg.IsCollapsed = !msg.IsCollapsed;
            e.Handled = true;
        }
    }

    /// <summary>Copia el contenido de una burbuja desde su icono dedicado.</summary>
    private void CopyMessageButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ChatMessage message }) Clipboard.SetText(message.Text);
    }

    /// <summary>Aprueba una sola ejecución pendiente de herramientas.</summary>
    private async void ApproveToolsButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ChatViewModel vm) await vm.ApproveToolAccessAsync(false);
    }

    /// <summary>Aprueba todas las ejecuciones de herramientas de esta sesión.</summary>
    private async void ApproveAllToolsButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ChatViewModel vm) await vm.ApproveToolAccessAsync(true);
    }

    /// <summary>Bloquea la ejecución pendiente de herramientas.</summary>
    private void RejectToolsButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ChatViewModel vm) vm.RejectToolAccess();
    }

    /// <summary>Inicia sesión en el proveedor elegido y cierra el popup.</summary>
    private void ProviderOptionLoginButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ChatProviderOption option } || DataContext is not ChatViewModel vm) return;
        vm.SelectedProvider = ProviderOptionKind(option) == ChatProvider.OpenAiCodex
            ? vm.ProviderOptions.First(x => x.Provider == ChatProvider.OpenAiCodex)
            : vm.ProviderOptions.First(x => x.Provider == ChatProvider.ClaudeCli);
        LaunchProviderLogin(option);
        ProviderPopup.IsOpen = false;
    }

    /// <summary>Abre el diálogo de API key para la empresa elegida y cierra el popup.</summary>
    private void ProviderOptionApiButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ChatProviderOption option } || DataContext is not ChatViewModel vm) return;
        var apiProvider = ProviderOptionKind(option) == ChatProvider.OpenAiCodex
            ? ChatProvider.OpenAiApi
            : ChatProvider.Anthropic;
        vm.SelectedProvider = vm.ProviderOptions.First(x => x.Provider == apiProvider);
        ProviderPopup.IsOpen = false;
        var dialog = new ApiKeyDialog(vm.SelectedProvider.DisplayName) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.ApiKey)) vm.SaveApiKey(dialog.ApiKey);
    }

    /// <summary>Envía el turno actual con la tanda de adjuntos seleccionada.</summary>
    private async Task SendCurrentTurnAsync()
    {
        if (DataContext is not ChatViewModel vm) return;
        await vm.SendWithAttachmentsAsync(_pendingAttachments.ToArray());
        _pendingAttachments.Clear();
    }

    /// <summary>Clasifica el archivo según su extensión.</summary>
    private static ChatAttachmentKind Classify(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".pdf"                     => ChatAttachmentKind.Pdf,
            ".rfa" or ".rvt"
                or ".rte" or ".rft"   => ChatAttachmentKind.RevitFile,
            _                          => ChatAttachmentKind.Image
        };

    /// <summary>Resuelve si una opción pertenece a Claude o a OpenAI.</summary>
    private static ChatProvider ProviderOptionKind(ChatProviderOption option) =>
        option.Provider is ChatProvider.OpenAiApi or ChatProvider.OpenAiCodex
            ? ChatProvider.OpenAiCodex
            : ChatProvider.ClaudeCli;

    /// <summary>Lanza el flujo de login del proveedor en el proceso local.</summary>
    private static void LaunchProviderLogin(ChatProviderOption option)
    {
        var useOpenAi = ProviderOptionKind(option) == ChatProvider.OpenAiCodex;
        var exe = useOpenAi ? ChatConfig.Load().CodexExePath : ChatConfig.Load().ClaudeExePath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) return;

        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory
        };
        if (useOpenAi) psi.ArgumentList.Add("login");
        else { psi.ArgumentList.Add("auth"); psi.ArgumentList.Add("login"); }
        Process.Start(psi);
    }
}

/// <summary>Convierte un porcentaje (0-100) a un Brush de color para las barras de tokens.</summary>
public sealed class TokenUsageColorConverter : IValueConverter
{
    private static readonly SolidColorBrush Green = Frozen(0x22, 0xC5, 0x5E);
    private static readonly SolidColorBrush Amber = Frozen(0xF5, 0x9E, 0x0B);
    private static readonly SolidColorBrush Red   = Frozen(0xEF, 0x44, 0x44);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var pct = value is double d ? d : 0.0;
        return pct > 80 ? Red : pct > 50 ? Amber : Green;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>Convierte bool a Visibility para enlaces del panel.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public static readonly BoolToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        (Visibility)value == Visibility.Visible;
}
