using System.Windows;
using System.Windows.Threading;

namespace MusicPlayer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Os estilos do app são baseados nos estilos Fluent, que o ThemeMode já carregou.
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/MusicPlayer;component/Styles.xaml"),
        });
        base.OnStartup(e);
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Music Player — erro inesperado",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
