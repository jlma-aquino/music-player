using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MusicPlayer.Infrastructure;
using MusicPlayer.Models;
using MusicPlayer.Services;
using MusicPlayer.ViewModels;
using MusicPlayer.Views;

namespace MusicPlayer;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        WindowTheme.Attach(this);
        SetUpFullPlayerBackground();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await _vm.RestoreAsync();

        // Arquivos passados na linha de comando ("Abrir com…").
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (args.Length > 0) await _vm.AddPathsAsync(args);
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _vm.Save();
        _vm.Dispose();
    }

    #region Teclado

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;

        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        switch (e.Key)
        {
            case Key.Escape when FullPlayer.Visibility == Visibility.Visible:
                CloseFullPlayer();
                e.Handled = true;
                break;
            case Key.Space:
                _vm.PlayPause();
                e.Handled = true;
                break;
            case Key.O when ctrl:
                _vm.OpenFilesCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.F when ctrl:
                _vm.Navigate(_vm.LibraryPage);
                Dispatcher.BeginInvoke(() => FindChild<LibraryView>(PageHost)?.FocusSearch(),
                    System.Windows.Threading.DispatcherPriority.Loaded);
                e.Handled = true;
                break;
            case Key.Right when ctrl:
                _vm.SeekBy(+10);
                e.Handled = true;
                break;
            case Key.Left when ctrl:
                _vm.SeekBy(-10);
                e.Handled = true;
                break;
        }
    }

    #endregion

    #region Arrastar e soltar

    /// <summary>Arquivos soltos fora das listas vão para a fila.</summary>
    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            await _vm.AddPathsAsync(paths);
    }

    /// <summary>Soltar no menu lateral: numa playlist adiciona a ela; em "Tocando agora" adiciona à fila.</summary>
    private void Nav_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = NavTarget(sender, e) is not null && TrackDragData.HasTracksOrFiles(e.Data)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Nav_Drop(object sender, DragEventArgs e)
    {
        var target = NavTarget(sender, e);
        if (target is null) return;
        e.Handled = true;

        var tracks = await TrackDragData.GetTracksAsync(e.Data);
        if (tracks.Count == 0) return;
        if (target is Playlist playlist) _vm.AddToPlaylist(playlist, tracks);
        else _vm.AddToQueue(tracks);
    }

    private object? NavTarget(object sender, DragEventArgs e)
    {
        if (sender is not ItemsControl list || e.OriginalSource is not DependencyObject source) return null;
        var item = ItemsControl.ContainerFromElement(list, source) as FrameworkElement;
        return item?.DataContext switch
        {
            Playlist p => p,
            NavItem { Page: NowPlayingPageViewModel } n => n,
            _ => null,
        };
    }

    #endregion

    #region Barra inferior

    private void NowPlayingTile_Click(object sender, RoutedEventArgs e) => OpenFullPlayer();

    // Clique num ponto da barra: o próprio valor muda e o ViewModel pula na hora.
    // Arrastando o botão: a posição só acompanha o mouse, e o pulo acontece ao soltar.
    // (Vale para a barra de baixo e para a da tela cheia.)
    private void SeekSlider_DragStarted(object sender, DragStartedEventArgs e) => _vm.BeginSeek();

    private void SeekSlider_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (_vm.IsSeeking && sender is Slider slider) _vm.EndSeek(slider.Value);
    }

    private void EqSlider_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is Slider slider) slider.Value = 0;
    }

    private void VolumeSlider_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        _vm.Volume += e.Delta > 0 ? 5 : -5;
        e.Handled = true;
    }

    #endregion

    #region Tela cheia (estilo YouTube Music)

    /// <summary>Largura mínima da janela para caber a capa e o painel "A seguir" lado a lado.</summary>
    private const double QueuePanelMinWidth = 1000;
    private static readonly Duration ColorFade = new(TimeSpan.FromMilliseconds(700));
    private static readonly Color BottomColor = Color.FromRgb(0x0F, 0x0F, 0x12);
    private GradientStop _bgTop = null!, _bgMiddle = null!;

    /// <summary>Degradê de cima para baixo: cor da capa → cor da capa mais escura → quase preto.</summary>
    private void SetUpFullPlayerBackground()
    {
        _bgTop = new GradientStop(CoverArt.DefaultBackground, 0);
        _bgMiddle = new GradientStop(Shade(CoverArt.DefaultBackground, 0.55), 0.55);
        FullPlayer.Background = new LinearGradientBrush(
            new GradientStopCollection { _bgTop, _bgMiddle, new GradientStop(BottomColor, 1) },
            new Point(0.5, 0), new Point(0.5, 1));

        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MainViewModel.CoverColor)) return;
            // Troca de cor suave a cada música.
            _bgTop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(_vm.CoverColor, ColorFade));
            _bgMiddle.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Shade(_vm.CoverColor, 0.55), ColorFade));
        };
    }

    private static Color Shade(Color c, double factor) =>
        Color.FromRgb((byte)(c.R * factor), (byte)(c.G * factor), (byte)(c.B * factor));

    private void OpenFullPlayer()
    {
        if (FullPlayer.Visibility == Visibility.Visible) return;
        FullPlayer.Visibility = Visibility.Visible;
        // Tira o foco da barra de baixo: o contorno de foco é desenhado por cima de tudo.
        Keyboard.Focus(FullPlayer);
        UpdateQueuePanel();
        Animate(fromY: 48, toY: 0, fromOpacity: 0, toOpacity: 1, done: null);
    }

    private void CloseFullPlayer()
    {
        if (FullPlayer.Visibility != Visibility.Visible) return;
        Animate(fromY: 0, toY: 48, fromOpacity: 1, toOpacity: 0, done: () => FullPlayer.Visibility = Visibility.Collapsed);
    }

    /// <summary>Sobe/desce um pouco com fade, como o player do YouTube Music.</summary>
    private void Animate(double fromY, double toY, double fromOpacity, double toOpacity, Action? done)
    {
        var duration = new Duration(TimeSpan.FromMilliseconds(220));
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        var slide = new DoubleAnimation(fromY, toY, duration) { EasingFunction = ease };
        var fade = new DoubleAnimation(fromOpacity, toOpacity, duration) { EasingFunction = ease };
        if (done is not null) fade.Completed += (_, _) => done();
        FullPlayerShift.BeginAnimation(TranslateTransform.YProperty, slide);
        FullPlayer.BeginAnimation(OpacityProperty, fade);
    }

    private void FullPlayerClose_Click(object sender, RoutedEventArgs e) => CloseFullPlayer();

    private void FullPlayer_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateQueuePanel();

    private void QueueToggle_Changed(object sender, RoutedEventArgs e) => UpdateQueuePanel();

    /// <summary>Fila ao lado só se o usuário quiser e se a janela for larga o bastante.</summary>
    private void UpdateQueuePanel()
    {
        if (QueuePanel is null || QueueToggle is null) return;
        bool wide = FullPlayer.ActualWidth >= QueuePanelMinWidth || FullPlayer.ActualWidth == 0 && ActualWidth >= QueuePanelMinWidth;
        QueueToggle.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
        QueuePanel.Visibility = wide && QueueToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    #endregion

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) return found;
            if (FindChild<T>(child) is { } deeper) return deeper;
        }
        return null;
    }
}
