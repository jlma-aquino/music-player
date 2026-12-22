using System.Windows;
using System.Windows.Threading;
using MusicPlayer.Services;

namespace MusicPlayer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Aberto pela versão antiga para se instalar no lugar dela (sem janela).
        if (e.Args is [AppUpdater.ApplyArgument, var target, var pid] && int.TryParse(pid, out var oldProcess))
        {
            try
            {
                AppUpdater.Apply(target, oldProcess);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Não deu para atualizar: {ex.Message}\n\nA versão anterior continua funcionando.",
                    "Music Player", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            Shutdown();
            return;
        }

        // Os estilos do app são baseados nos estilos Fluent, que o ThemeMode já carregou.
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/MusicPlayer;component/Styles.xaml"),
        });
        base.OnStartup(e);
        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Music Player — erro inesperado",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
