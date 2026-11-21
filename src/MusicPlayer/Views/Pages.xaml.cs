using System.Windows.Controls;

namespace MusicPlayer.Views;

public partial class NowPlayingView : UserControl
{
    public NowPlayingView() => InitializeComponent();
}

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }
}

public partial class PlaylistView : UserControl
{
    public PlaylistView() => InitializeComponent();
}

public partial class FoldersView : UserControl
{
    public FoldersView() => InitializeComponent();
}

public partial class DownloadsView : UserControl
{
    public DownloadsView() => InitializeComponent();
}
