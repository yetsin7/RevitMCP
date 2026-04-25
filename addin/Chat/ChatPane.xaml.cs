using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Code-behind del panel de chat. Es un envoltorio delgado: la lógica
/// vive en el ViewModel, aquí solo manejamos atajos de teclado y el
/// auto-scroll cuando llega un mensaje nuevo.
/// </summary>
public partial class ChatPane : UserControl
{
    public ChatPane(ChatViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.Messages.CollectionChanged += (_, __) => Dispatcher.BeginInvoke(new Action(ScrollToBottom));
    }

    /// <summary>Hace scroll al fondo del listado de mensajes.</summary>
    private void ScrollToBottom() => MessagesScroll.ScrollToEnd();

    /// <summary>Atajo: Enter envía, Shift+Enter inserta salto de línea.</summary>
    private void InputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
        {
            e.Handled = true;
            if (DataContext is ChatViewModel vm && vm.SendCommand.CanExecute(null))
            {
                vm.SendCommand.Execute(null);
            }
        }
    }
}

/// <summary>Convierte bool a Visibility (true → Visible, false → Collapsed).</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public static readonly BoolToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        (bool)value ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        (Visibility)value == Visibility.Visible;
}
