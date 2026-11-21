using System.Windows;
using MusicPlayer.Infrastructure;

namespace MusicPlayer.Views;

public partial class InputDialog : Window
{
    private InputDialog()
    {
        InitializeComponent();
        WindowTheme.Attach(this);
        Loaded += (_, _) =>
        {
            InputBox.Focus();
            InputBox.SelectAll();
        };
    }

    /// <summary>Pede um texto ao usuário. Devolve null se cancelar.</summary>
    public static string? Ask(string title, string prompt, string initialText = "")
    {
        var dialog = new InputDialog
        {
            Title = title,
            Owner = Application.Current.MainWindow,
        };
        dialog.PromptText.Text = prompt;
        dialog.InputBox.Text = initialText;
        return dialog.ShowDialog() == true ? dialog.InputBox.Text.Trim() : null;
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
