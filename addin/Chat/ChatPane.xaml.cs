using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Win32;

namespace RevitMcp.AddIn.Chat;

/// <summary>Coordina atajos, botones y adjuntos del panel de chat.</summary>
public partial class ChatPane : UserControl
{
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

    /// <summary>Limpia el historial visible y los adjuntos pendientes.</summary>
    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ChatViewModel vm) return;
        vm.ClearMessages();
        _pendingAttachments.Clear();
    }

    /// <summary>Abre selector de archivos para imágenes y PDFs.</summary>
    private void AttachButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Multiselect = true,
            Filter = "Images and PDF|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.pdf"
        };
        if (dialog.ShowDialog() != true) return;

        foreach (var filePath in dialog.FileNames.Where(File.Exists))
        {
            if (_pendingAttachments.Any(x => x.FilePath.Equals(filePath, StringComparison.OrdinalIgnoreCase))) continue;
            _pendingAttachments.Add(new ChatAttachment(filePath, Path.GetFileName(filePath), Classify(filePath)));
        }
    }

    /// <summary>Quita un adjunto individual de la bandeja del compositor.</summary>
    private void RemoveAttachmentButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ChatAttachment attachment }) _pendingAttachments.Remove(attachment);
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
        Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
            ? ChatAttachmentKind.Pdf
            : ChatAttachmentKind.Image;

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

/// <summary>Convierte bool a Visibility para enlaces del panel.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public static readonly BoolToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        (Visibility)value == Visibility.Visible;
}
