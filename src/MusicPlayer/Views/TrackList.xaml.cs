using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using MusicPlayer.ViewModels;
using Track = MusicPlayer.Models.Track;

namespace MusicPlayer.Views;

/// <summary>
/// Lista de músicas usada na fila, na biblioteca e nas playlists:
/// duplo clique toca, Del remove, botão direito abre o menu, arrastar reordena
/// ou leva músicas para outra lista / playlist do menu lateral.
/// </summary>
public partial class TrackList : UserControl
{
    private Point _dragStart;
    private ListViewItem? _pressedItem;
    private bool _deferredSelect;
    private InsertionAdorner? _adorner;
    private ScrollViewer? _scroll;

    public TrackList()
    {
        InitializeComponent();
        ((INotifyCollectionChanged)List.Items).CollectionChanged += (_, _) =>
        {
            if (_hiddenMarked.Count > 0) Dispatcher.BeginInvoke(RestoreHidden);
        };
        DataContextChanged += (_, _) => ClearSelection();
    }

    /// <summary>Lista estreita (ex.: painel "A seguir" da tela cheia): só título + artista e duração.</summary>
    public static readonly DependencyProperty CompactProperty = DependencyProperty.Register(
        nameof(Compact), typeof(bool), typeof(TrackList), new PropertyMetadata(false, (d, _) => ((TrackList)d).ApplyCompact()));

    public bool Compact
    {
        get => (bool)GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    private void ApplyCompact()
    {
        if (!Compact) return;
        TrackGrid.Columns.Remove(CheckColumn);
        TrackGrid.Columns.Remove(ArtistColumn);
        TrackGrid.Columns.Remove(AlbumColumn);
        TitleColumn.CellTemplate = (DataTemplate)Resources["CompactTitle"];
        DurationColumn.Width = 80;
    }

    private TrackPageViewModel? Page => DataContext as TrackPageViewModel;

    /// <summary>Músicas selecionadas, na ordem em que aparecem na lista.</summary>
    private List<Track> SelectedTracks() =>
        List.SelectedItems.Cast<Track>().OrderBy(t => List.Items.IndexOf(t)).ToList();

    private ListViewItem? ItemAt(object originalSource) =>
        originalSource is DependencyObject d ? ItemsControl.ContainerFromElement(List, d) as ListViewItem : null;

    private static bool IsInCheckBox(object source)
    {
        for (var d = source as DependencyObject; d is Visual and not ListViewItem; d = VisualTreeHelper.GetParent(d))
            if (d is CheckBox) return true;
        return false;
    }

    #region Marcar várias

    /// <summary>Marcadas que a pesquisa escondeu: continuam valendo e voltam a aparecer marcadas.</summary>
    private readonly HashSet<Track> _hiddenMarked = [];
    /// <summary>A pessoa usou uma caixinha: a barra aparece mesmo com uma música só.</summary>
    private bool _marking;

    /// <summary>Tudo o que está marcado: as visíveis na ordem da lista e depois as escondidas pela pesquisa.</summary>
    private List<Track> MarkedTracks() => [.. SelectedTracks(), .. _hiddenMarked];

    private void Check_Click(object sender, RoutedEventArgs e)
    {
        _marking = true;
        UpdateSelectionBar();
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Pesquisar tira da lista (e da seleção) o que não combina: guarda o que estava marcado.
        if (SelectionBar.Visibility == Visibility.Visible && Page is LibraryPageViewModel library && e.RemovedItems.Count > 0)
        {
            foreach (var t in e.RemovedItems.OfType<Track>())
                if (!List.Items.Contains(t) && library.Library.Tracks.Contains(t)) _hiddenMarked.Add(t);
        }
        UpdateSelectionBar();
    }

    private void RestoreHidden()
    {
        foreach (var t in _hiddenMarked.Where(t => List.Items.Contains(t)).ToList())
        {
            _hiddenMarked.Remove(t);
            if (!List.SelectedItems.Contains(t)) List.SelectedItems.Add(t);
        }
        if (Page is LibraryPageViewModel library) _hiddenMarked.RemoveWhere(t => !library.Library.Tracks.Contains(t));
        UpdateSelectionBar();
    }

    private void UpdateSelectionBar()
    {
        int count = List.SelectedItems.Count + _hiddenMarked.Count;
        if (count == 0) _marking = false;
        bool show = !Compact && (count >= 2 || (count == 1 && (_marking || _hiddenMarked.Count > 0)));
        SelectionBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show || Page is not { } page) return;

        SelectionCount.Text = (count == 1 ? "1 marcada" : $"{count} marcadas") +
                              (_hiddenMarked.Count > 0 ? $" ({_hiddenMarked.Count} fora da pesquisa)" : "");
        RemoveButton.Visibility = page.CanRemove ? Visibility.Visible : Visibility.Collapsed;
        RemoveButton.Content = page.RemoveLabel;
    }

    private void ClearSelection()
    {
        _hiddenMarked.Clear();
        _marking = false;
        SelectionBar.Visibility = Visibility.Collapsed; // antes de desmarcar: não guardar nada como "escondida"
        List.SelectedItems.Clear();
        UpdateSelectionBar();
    }

    private void ClearSelection_Click(object sender, RoutedEventArgs e) => ClearSelection();

    private void SelectAll_Click(object sender, RoutedEventArgs e) => List.SelectAll();

    private void AddToPlaylist_Click(object sender, RoutedEventArgs e)
    {
        var tracks = MarkedTracks();
        if (Page is not { } page || tracks.Count == 0) return;
        var menu = new ContextMenu { PlacementTarget = AddToPlaylistButton, Placement = PlacementMode.Top };
        FillPlaylistMenu(menu.Items, page, tracks, done: ClearSelection);
        menu.IsOpen = true;
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        var tracks = MarkedTracks();
        if (Page is { CanRemove: true } page && tracks.Count > 0) page.Remove(tracks);
        ClearSelection();
    }

    private void Delete_Click(object sender, RoutedEventArgs e) => DeleteFiles(MarkedTracks());

    private async void DeleteFiles(IReadOnlyList<Track> tracks)
    {
        if (Page is { } page && await page.Player.DeleteFromComputerAsync(tracks)) ClearSelection();
    }

    /// <summary>"Nova playlist…" e as playlists existentes (menos a que está aberta).</summary>
    private static void FillPlaylistMenu(ItemCollection items, TrackPageViewModel page, IReadOnlyList<Track> tracks, Action? done = null)
    {
        var player = page.Player;
        items.Add(Item("Nova playlist…", () => { if (player.NewPlaylistFrom(tracks)) done?.Invoke(); }));
        var others = player.Playlists.Playlists
            .Where(p => page is not PlaylistPageViewModel pp || pp.Playlist != p)
            .ToList();
        if (others.Count > 0) items.Add(new Separator());
        foreach (var playlist in others)
            items.Add(Item(playlist.Name, () => { player.AddToPlaylist(playlist, tracks); done?.Invoke(); }));
    }

    #endregion

    #region Tocar, remover, ordenar

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (IsInCheckBox(e.OriginalSource)) return; // marcar e desmarcar rápido não é "tocar"
        if (ItemAt(e.OriginalSource) is { Content: Track track }) Page?.Activate(track);
    }

    private void List_KeyDown(object sender, KeyEventArgs e)
    {
        if (Page is not { } page) return;
        if (e.Key == Key.Escape && SelectionBar.Visibility == Visibility.Visible)
        {
            ClearSelection();
            e.Handled = true;
            return;
        }
        var selected = SelectedTracks();
        if (selected.Count == 0) return;

        if (e.Key == Key.Enter)
        {
            page.Activate(selected[0]);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && page.CanRemove)
        {
            int index = List.SelectedIndex;
            page.Remove(selected);
            if (List.Items.Count > 0) List.SelectedIndex = Math.Min(index, List.Items.Count - 1);
            e.Handled = true;
        }
    }

    private void Header_Click(object sender, RoutedEventArgs e)
    {
        if (Page is not { CanSort: true } page || e.OriginalSource is not GridViewColumnHeader { Column: { } column }) return;
        string? property = column == TitleColumn ? nameof(Track.Title)
            : column == ArtistColumn ? nameof(Track.Artist)
            : column == AlbumColumn ? nameof(Track.Album)
            : column == DurationColumn ? nameof(Track.Duration)
            : null;
        if (property is not null) page.SortBy(property);
    }

    /// <summary>A coluna Título ocupa o espaço que sobrar.</summary>
    private void List_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double others = TrackGrid.Columns.Where(c => c != TitleColumn).Sum(c => c.ActualWidth);
        TitleColumn.Width = Math.Max(Compact ? 120 : 160, List.ActualWidth - others - 36);
    }

    #endregion

    #region Menu do botão direito

    private void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var tracks = MarkedTracks();
        if (Page is not { } page || tracks.Count == 0)
        {
            e.Handled = true;
            return;
        }
        var player = page.Player;
        var menu = List.ContextMenu!;
        menu.Items.Clear();

        menu.Items.Add(Item("Tocar", () => page.Activate(tracks[0]), bold: true));
        menu.Items.Add(Item("Tocar em seguida", () => player.PlayNext(tracks)));
        if (!page.IsQueue) menu.Items.Add(Item("Adicionar à fila", () => player.AddToQueue(tracks)));

        var toPlaylist = new MenuItem { Header = "Adicionar à playlist" };
        FillPlaylistMenu(toPlaylist.Items, page, tracks);
        menu.Items.Add(toPlaylist);

        menu.Items.Add(new Separator());
        if (page.CanRemove) menu.Items.Add(Item(page.RemoveLabel, () => page.Remove(tracks), gesture: "Del"));
        if (tracks.Count == 1) menu.Items.Add(Item("Mostrar no Explorador de Arquivos", () => player.ShowInExplorer(tracks[0])));
        menu.Items.Add(Item("Excluir do computador…", () => DeleteFiles(tracks)));
    }

    private static MenuItem Item(string text, Action action, bool bold = false, string? gesture = null)
    {
        // "_" marcaria tecla de atalho; dobrado, aparece como sublinhado normal.
        var item = new MenuItem
        {
            Header = text.Replace("_", "__"),
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            InputGestureText = gesture ?? "",
        };
        item.Click += (_, _) => action();
        return item;
    }

    #endregion

    #region Arrastar (origem)

    private void List_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInCheckBox(e.OriginalSource))
        {
            // A caixinha só marca/desmarca: não arrasta nem desfaz as outras marcadas.
            _pressedItem = null;
            _deferredSelect = false;
            return;
        }
        _dragStart = e.GetPosition(List);
        _pressedItem = ItemAt(e.OriginalSource);
        _deferredSelect = false;

        // Clicar numa música já selecionada (com várias selecionadas) não pode desfazer a seleção
        // antes de arrastar: a troca de seleção fica para quando soltar o botão sem arrastar.
        if (_pressedItem is { IsSelected: true } && List.SelectedItems.Count > 1 &&
            e.ClickCount == 1 && Keyboard.Modifiers == ModifierKeys.None)
        {
            _deferredSelect = true;
            e.Handled = true;
        }
        else if (_pressedItem is not null && Keyboard.Modifiers == ModifierKeys.None)
        {
            ForgetMarking(); // clique normal começa uma seleção nova
        }
    }

    private void List_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_deferredSelect && _pressedItem is { Content: Track track })
        {
            ForgetMarking();
            List.SelectedItems.Clear();
            List.SelectedItem = track;
            _pressedItem.Focus();
        }
        _deferredSelect = false;
        _pressedItem = null;
    }

    private void ForgetMarking()
    {
        _marking = false;
        _hiddenMarked.Clear();
        Dispatcher.BeginInvoke(UpdateSelectionBar); // depois que a lista tratar o clique
    }

    private void List_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressedItem is null || e.LeftButton != MouseButtonState.Pressed || Page is not { } page) return;
        var delta = e.GetPosition(List) - _dragStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        if (!_pressedItem.IsSelected) List.SelectedItem = _pressedItem.Content;
        var tracks = SelectedTracks();
        _pressedItem = null;
        _deferredSelect = false;
        if (tracks.Count == 0) return;

        var data = new DataObject(TrackDragData.Format, new TrackDragData(tracks, page));
        DragDrop.DoDragDrop(List, data, DragDropEffects.Copy | DragDropEffects.Move);
        RemoveAdorner();
    }

    #endregion

    #region Soltar (destino)

    private void List_DragOver(object sender, DragEventArgs e)
    {
        var effect = DropEffect(e);
        if (effect == DragDropEffects.None)
        {
            // Esta lista não aceita (ex.: biblioteca): a janela decide (arquivos do Explorador vão para a fila).
            RemoveAdorner();
            return;
        }
        e.Effects = effect;
        e.Handled = true;
        AutoScroll(e);
        ShowAdorner(e);
    }

    private DragDropEffects DropEffect(DragEventArgs e)
    {
        if (Page is not { IsEditable: true } page) return DragDropEffects.None;
        if (e.Data.GetData(TrackDragData.Format) is TrackDragData drag)
            return drag.Source == page ? DragDropEffects.Move : DragDropEffects.Copy;
        return e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void List_DragLeave(object sender, DragEventArgs e) => RemoveAdorner();

    private async void List_Drop(object sender, DragEventArgs e)
    {
        RemoveAdorner();
        if (Page is not { IsEditable: true } page) return; // deixa a janela tratar (arquivos vão para a fila)
        e.Handled = true;

        int index = DropIndex(e);
        var tracks = await TrackDragData.GetTracksAsync(e.Data);
        if (tracks.Count == 0) return;

        page.Insert(tracks, index);
        List.SelectedItems.Clear();
        foreach (var t in tracks) List.SelectedItems.Add(t);
    }

    /// <summary>Posição de inserção: antes ou depois da música sob o mouse (ou no fim).</summary>
    private int DropIndex(DragEventArgs e)
    {
        if (ItemAt(e.OriginalSource) is not { } item) return List.Items.Count;
        int index = List.ItemContainerGenerator.IndexFromContainer(item);
        return e.GetPosition(item).Y > item.ActualHeight / 2 ? index + 1 : index;
    }

    private void ShowAdorner(DragEventArgs e)
    {
        var item = ItemAt(e.OriginalSource);
        bool after;
        if (item is not null)
        {
            after = e.GetPosition(item).Y > item.ActualHeight / 2;
        }
        else
        {
            // Fora das linhas: linha depois da última música visível.
            item = List.Items.Count > 0
                ? List.ItemContainerGenerator.ContainerFromIndex(List.Items.Count - 1) as ListViewItem
                : null;
            after = true;
        }

        if (item is null)
        {
            RemoveAdorner();
            return;
        }
        if (_adorner is not null && _adorner.AdornedElement == item && _adorner.After == after) return;

        RemoveAdorner();
        if (AdornerLayer.GetAdornerLayer(item) is not { } layer) return;
        var brush = TryFindResource("AccentFillColorDefaultBrush") as Brush ?? SystemColors.HighlightBrush;
        _adorner = new InsertionAdorner(item, after, brush);
        layer.Add(_adorner);
    }

    private void RemoveAdorner()
    {
        if (_adorner is null) return;
        AdornerLayer.GetAdornerLayer(_adorner.AdornedElement)?.Remove(_adorner);
        _adorner = null;
    }

    private void AutoScroll(DragEventArgs e)
    {
        _scroll ??= FindChild<ScrollViewer>(List);
        if (_scroll is null) return;
        double y = e.GetPosition(List).Y;
        if (y < 28) _scroll.LineUp();
        else if (y > List.ActualHeight - 28) _scroll.LineDown();
    }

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

    #endregion

    /// <summary>Linha que mostra onde as músicas vão entrar ao soltar.</summary>
    private sealed class InsertionAdorner : Adorner
    {
        private readonly Pen _pen;

        public InsertionAdorner(UIElement item, bool after, Brush brush) : base(item)
        {
            After = after;
            // Copia só a cor: os pincéis do tema Fluent não podem ser congelados (Freeze) e
            // uma exceção aqui dentro do DragOver cancela o arrastar sem aviso.
            var color = brush is SolidColorBrush solid ? solid.Color : SystemColors.HighlightColor;
            _pen = new Pen(new SolidColorBrush(color), 2);
            _pen.Freeze();
            IsHitTestVisible = false;
        }

        public bool After { get; }

        protected override void OnRender(DrawingContext dc)
        {
            var size = AdornedElement.RenderSize;
            double y = After ? size.Height - 1 : 1;
            dc.DrawLine(_pen, new Point(0, y), new Point(size.Width, y));
        }
    }
}
