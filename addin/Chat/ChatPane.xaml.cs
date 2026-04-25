using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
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
    }

    /// <summary>Hace scroll al final cuando entra un mensaje nuevo.</summary>
    private void ScrollToBottom() => MessagesScroll.ScrollToEnd();

    /// <summary>Envía con Enter si no se está pidiendo salto de línea.</summary>
    private async void InputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers == ModifierKeys.Shift) return;
        e.Handled = true;
        await SendCurrentTurnAsync();
    }

    /// <summary>Dispara el envío desde el botón circular del composer.</summary>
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

    /// <summary>Quita un adjunto individual de la bandeja del composer.</summary>
    private void RemoveAttachmentButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ChatAttachment attachment }) _pendingAttachments.Remove(attachment);
    }

    /// <summary>Si el proveedor necesita key y no existe, abre el diálogo al cambiarlo.</summary>
    private void ProviderComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || DataContext is not ChatViewModel vm || !vm.RequiresApiKey || vm.HasApiKey) return;
        var dialog = new ApiKeyDialog(vm.SelectedProvider.DisplayName) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.ApiKey)) vm.SaveApiKey(dialog.ApiKey);
    }

    /// <summary>Copia el texto del mensaje con doble clic.</summary>
    private void MessageBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && sender is FrameworkElement { DataContext: ChatMessage message }) Clipboard.SetText(message.Text);
    }

    /// <summary>Copia el contenido de una burbuja desde su icono dedicado.</summary>
    private void CopyMessageButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ChatMessage message }) Clipboard.SetText(message.Text);
    }

    /// <summary>Envía el turno actual con la tanda de adjuntos seleccionada.</summary>
    private async Task SendCurrentTurnAsync()
    {
        if (DataContext is not ChatViewModel vm) return;
        await vm.SendWithAttachmentsAsync(_pendingAttachments.ToArray());
        _pendingAttachments.Clear();
    }

    /// <summary>Clasifica el archivo según su extensión visible.</summary>
    private static ChatAttachmentKind Classify(string path) =>
        Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
            ? ChatAttachmentKind.Pdf
            : ChatAttachmentKind.Image;
}

/// <summary>Convierte bool a Visibility para enlaces simples del panel.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public static readonly BoolToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        (Visibility)value == Visibility.Visible;
}
