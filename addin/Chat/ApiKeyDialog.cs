using System.Windows;
using System.Windows.Controls;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Ventana pequeña para capturar una API key sin mostrarla en texto plano.
/// Se crea por código para mantener simple el panel dockable.
/// </summary>
public sealed class ApiKeyDialog : Window
{
    private readonly PasswordBox _passwordBox = new();

    public ApiKeyDialog(string providerName)
    {
        Title = $"Credencial - {providerName}";
        Width = 420;
        Height = 228;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 247, 249));
        WindowStyle = WindowStyle.SingleBorderWindow;
        Content = BuildContent(providerName);
    }

    public string ApiKey => _passwordBox.Password;

    /// <summary>Construye el contenido visual del diálogo.</summary>
    private UIElement BuildContent(string providerName)
    {
        var panel = new Border
        {
            Background = System.Windows.Media.Brushes.White,
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(212, 218, 224)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Margin = new Thickness(16),
            Padding = new Thickness(18)
        };
        var root = new StackPanel();
        root.Children.Add(new TextBlock
        {
            Text = $"Añadir API key para {providerName}",
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(33, 41, 48)),
            Margin = new Thickness(0, 0, 0, 6)
        });
        root.Children.Add(new TextBlock
        {
            Text = "Se guarda en %AppData%\\RevitAI\\config.json y queda disponible para este equipo.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(94, 106, 118)),
            Margin = new Thickness(0, 0, 0, 14)
        });
        _passwordBox.Margin = new Thickness(0, 0, 0, 16);
        _passwordBox.Height = 38;
        _passwordBox.Padding = new Thickness(10, 6, 10, 6);
        _passwordBox.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(198, 205, 212));
        _passwordBox.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 252, 252));
        root.Children.Add(_passwordBox);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button
        {
            Content = "Cancelar",
            MinWidth = 92,
            Height = 34,
            Margin = new Thickness(0, 0, 8, 0),
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(247, 249, 250)),
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(201, 208, 214))
        };
        cancel.Click += (_, _) => DialogResult = false;
        var save = new Button
        {
            Content = "Guardar",
            MinWidth = 92,
            Height = 34,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(47, 118, 194)),
            Foreground = System.Windows.Media.Brushes.White,
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(47, 118, 194))
        };
        save.Click += (_, _) => DialogResult = true;
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        root.Children.Add(actions);
        panel.Child = root;
        return panel;
    }
}
