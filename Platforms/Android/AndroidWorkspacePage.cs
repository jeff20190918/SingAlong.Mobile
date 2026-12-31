using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Android.Media;
using SingAlong.Mobile.Models;
using SingAlong.Mobile.Services;

namespace SingAlong.Mobile;

internal sealed class AndroidWorkspaceSelection
{
    public TrackResult? Selected { get; private set; }
    public event Action<TrackResult?>? Changed;

    public void Select(TrackResult? track)
    {
        if (ReferenceEquals(Selected, track)) return;
        Selected = track;
        Changed?.Invoke(track);
    }
}

internal sealed class AndroidPlayerPage : ContentView
{
    private readonly AndroidMusicFolderService _service;
    private readonly AndroidWorkspaceSelection _selection;
    private readonly IList<TrackResult> _tracks;
    private readonly MediaPlayer _player = new();
    private ApePlayback? _apePlayback;
    private readonly CollectionView _trackList;
    private readonly SearchBar _trackSearch = new() { Placeholder = LocalText.T("搜尋歌名、歌手或資料夾"), HeightRequest = 42 };
    private enum LyricsFilter { All, HasLrc, NoLrc }
    private LyricsFilter _lyricsFilter;
    private readonly Button _allTracksFilter = new() { Text = LocalText.T("✓ 全部"), FontSize = 12, HeightRequest = 34, Padding = new Thickness(4, 0), CornerRadius = 6 };
    private readonly Button _tracksWithLrcFilter = new() { Text = LocalText.T("有 LRC"), FontSize = 12, HeightRequest = 34, Padding = new Thickness(4, 0), CornerRadius = 6 };
    private readonly Button _tracksWithoutLrcFilter = new() { Text = LocalText.T("無 LRC"), FontSize = 12, HeightRequest = 34, Padding = new Thickness(4, 0), CornerRadius = 6 };
    private bool _updatingTrackFilter;
    private bool _trackFilterRefreshQueued;
    private readonly HashSet<TrackResult> _observedTracks = [];
    private readonly Label _trackTitle = new() { Text = LocalText.T("選擇歌曲"), FontSize = 14, LineBreakMode = LineBreakMode.TailTruncation };
    private readonly Label _current = new() { Text = LocalText.T("播放時會顯示目前歌詞"), FontSize = 21, FontAttributes = FontAttributes.Bold, MaxLines = 3, LineBreakMode = LineBreakMode.WordWrap };
    private readonly Label _position = new() { Text = "00:00 / 00:00" };
    private readonly Label _searchProgress = new() { Text = LocalText.T("搜尋清單中尚無歌詞的歌曲"), FontSize = 12, LineBreakMode = LineBreakMode.TailTruncation };
    private readonly Button _searchFolder = new() { Text = LocalText.T("搜尋缺少歌詞"), CornerRadius = 8, HeightRequest = 40, Padding = new Thickness(10, 0) };
    private readonly Button _rescanFolder = new() { Text = LocalText.T("重新掃描"), CornerRadius = 8, HeightRequest = 42, Padding = new Thickness(8, 0) };
    private readonly Button _chooseFolder = new() { Text = LocalText.T("選擇資料夾"), CornerRadius = 8, HeightRequest = 42, Padding = new Thickness(8, 0) };
    private readonly Button _openLyrics = new() { Text = LocalText.T("歌詞校正"), CornerRadius = 8, HeightRequest = 42, Padding = new Thickness(8, 0) };
    private readonly Button _editMetadata = new() { Text = LocalText.T("編輯歌曲資料"), IsEnabled = false, HeightRequest = 46, FontSize = 13, Padding = new Thickness(6, 2) };
    private readonly Button _openArtwork = new() { Text = LocalText.T("處理歌曲封面"), IsEnabled = false, HeightRequest = 46, FontSize = 13, Padding = new Thickness(6, 2) };
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1 };
    private readonly Button _play = new() { Text = LocalText.T("播放"), IsEnabled = false };
    private TrackResult? _selected;
    private AndroidMusicFolderService.ManualAlignmentRequest? _request;
    private bool _prepared;
    private bool _seeking;
    private bool _usesApePlayback;
    private readonly Func<Task> _openPlayback;

    public Button ChooseFolderButton => _chooseFolder;
    public Button RescanFolderButton => _rescanFolder;
    public Button SearchFolderButton => _searchFolder;
    public void ClearTrackSearch() => _trackSearch.Text = string.Empty;

    public AndroidPlayerPage(AndroidMusicFolderService service, IList<TrackResult> tracks, AndroidWorkspaceSelection selection,
        Label status, ProgressBar progress, EventHandler chooseFolder, EventHandler rescanFolder, Func<Task> openLyrics,
        Func<Task> openPlayback, Func<Task> openArtwork)
    {
        _service = service;
        _selection = selection;
        _tracks = tracks;
        _openPlayback = openPlayback;
        ThemePalette.Bind(this, VisualElement.BackgroundColorProperty, ThemePalette.PageBackground);
        ThemePalette.Bind(_trackTitle, Label.TextColorProperty, ThemePalette.PlayerSecondaryText);
        ThemePalette.Bind(_current, Label.TextColorProperty, ThemePalette.PlayerText);
        ThemePalette.Bind(_current, Label.FontSizeProperty, ThemePalette.CurrentLyricFontSize);
        ThemePalette.Bind(_editMetadata, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
        ThemePalette.Bind(_editMetadata, Button.TextColorProperty, ThemePalette.ActionText);
        ThemePalette.Bind(_openArtwork, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
        ThemePalette.Bind(_openArtwork, Button.TextColorProperty, ThemePalette.ActionText);
        ThemePalette.Bind(_position, Label.TextColorProperty, ThemePalette.PlayerMutedText);
        ThemePalette.Bind(_searchProgress, Label.TextColorProperty, ThemePalette.SecondaryText);
        ThemePalette.Bind(_trackSearch, SearchBar.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_trackSearch, SearchBar.PlaceholderColorProperty, ThemePalette.MutedText);
        ThemePalette.Bind(_trackSearch, VisualElement.BackgroundColorProperty, ThemePalette.ListItem);
        foreach (var button in new[] { _allTracksFilter, _tracksWithLrcFilter, _tracksWithoutLrcFilter })
        {
            ThemePalette.Bind(button, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
            ThemePalette.Bind(button, Button.TextColorProperty, ThemePalette.ActionText);
        }
        foreach (var button in new[] { _rescanFolder, _chooseFolder, _openLyrics })
        {
            ThemePalette.Bind(button, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
            ThemePalette.Bind(button, Button.TextColorProperty, ThemePalette.ActionText);
        }
        ThemePalette.Bind(_searchFolder, VisualElement.BackgroundColorProperty, ThemePalette.Accent);
        ThemePalette.Bind(_searchFolder, Button.TextColorProperty, ThemePalette.AccentText);
        _searchFolder.IsEnabled = tracks.Any(track => !track.HasLyrics);
        _openLyrics.IsEnabled = false;
        _chooseFolder.Clicked += chooseFolder;
        _rescanFolder.Clicked += rescanFolder;
        _editMetadata.Clicked += OnEditMetadataClicked;
        _openArtwork.Clicked += async (_, _) =>
        {
            StopHomePlaybackForPage();
            try { await openArtwork(); }
            finally { if (_selected is not null) OnTrackSelected(_selected); }
        };
        _openLyrics.Clicked += async (_, _) =>
        {
            StopHomePlaybackForPage();
            try { await openLyrics(); }
            finally { if (_selected is not null) OnTrackSelected(_selected); }
        };
        _trackTitle.HandlerChanged += (_, _) =>
        {
            if (_trackTitle.Handler?.PlatformView is Android.Widget.TextView nativeTitle)
                nativeTitle.SetTextIsSelectable(true);
        };
        var audioAttributes = new AudioAttributes.Builder();
        audioAttributes.SetUsage(AudioUsageKind.Media);
        audioAttributes.SetContentType(AudioContentType.Music);
        _player.SetAudioAttributes(audioAttributes.Build());
        _trackList = new CollectionView { ItemsSource = tracks, SelectionMode = SelectionMode.Single };
        var noMatches = new Label { Text = LocalText.T("沒有符合的歌曲，請調整搜尋文字或選擇資料夾。"), Margin = 8 };
        ThemePalette.Bind(noMatches, Label.TextColorProperty, ThemePalette.MutedText);
        _trackList.EmptyView = noMatches;
        _trackList.ItemTemplate = new DataTemplate(() =>
        {
            var title = new Label { FontSize = 14, FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.TailTruncation };
            ThemePalette.Bind(title, Label.TextColorProperty, ThemePalette.PrimaryText);
            title.SetBinding(Label.TextProperty, nameof(TrackResult.Title));
            var status = new Label { FontSize = 12, VerticalTextAlignment = TextAlignment.Center };
            ThemePalette.Bind(status, Label.TextColorProperty, ThemePalette.ActionText);
            status.SetBinding(Label.TextProperty, nameof(TrackResult.LyricsAvailability));
            var statusBadge = new Border
            {
                Padding = new Thickness(7, 3),
                StrokeThickness = 0,
                VerticalOptions = LayoutOptions.Center,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 5 },
                Content = status
            };
            ThemePalette.Bind(statusBadge, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
            var cover = new TrackCoverImage(track => _service.GetManualAlignmentRequest(track) is { } request
                ? ArtworkStore.GetThumbnailAsync(track, request) : Task.FromResult<ImageSource?>(null))
                { WidthRequest = 32, HeightRequest = 32, Aspect = Aspect.AspectFit, VerticalOptions = LayoutOptions.Center };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8, Padding = new Thickness(10, 5), HeightRequest = 42 };
            row.Add(cover);
            row.Add(title, 1);
            row.Add(statusBadge, 2);
            var item = new Border { StrokeThickness = 1, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 }, Margin = new Thickness(0, 0, 0, 5), Content = row };
            ThemePalette.Bind(item, VisualElement.BackgroundColorProperty, ThemePalette.ListItem);
            ThemePalette.Bind(item, Border.StrokeProperty, ThemePalette.BorderBrush);
            var selectedState = new VisualState { Name = "Selected" };
            selectedState.Setters.AddDynamicResource(Border.StrokeProperty, ThemePalette.AccentBrush);
            selectedState.Setters.Add(new Setter { Property = Border.StrokeThicknessProperty, Value = 2d });
            var itemStates = new VisualStateGroup { Name = "CommonStates" };
            itemStates.States.Add(new VisualState { Name = "Normal" });
            itemStates.States.Add(selectedState);
            VisualStateManager.GetVisualStateGroups(item).Add(itemStates);
            return item;
        });
        _trackList.SelectionChanged += (_, e) =>
        {
            if (!_updatingTrackFilter)
                _selection.Select(e.CurrentSelection.FirstOrDefault() as TrackResult);
        };
        _trackSearch.TextChanged += (_, _) => RefreshTrackFilter();
        _allTracksFilter.Clicked += (_, _) => SetLyricsFilter(LyricsFilter.All);
        _tracksWithLrcFilter.Clicked += (_, _) => SetLyricsFilter(LyricsFilter.HasLrc);
        _tracksWithoutLrcFilter.Clicked += (_, _) => SetLyricsFilter(LyricsFilter.NoLrc);
        if (_tracks is INotifyCollectionChanged trackChanges)
        {
            foreach (var track in _tracks)
                ObserveTrack(track);
            trackChanges.CollectionChanged += OnTracksChanged;
        }
        _selection.Changed += OnTrackSelected;
        _searchFolder.Clicked += OnSearchFolderClicked;
        _play.Clicked += async (_, _) =>
        {
            if (!_prepared) return;
            StopHomePlaybackForPage();
            try { await _openPlayback(); }
            finally { if (_selected is not null) OnTrackSelected(_selected); }
        };
        _seek.DragStarted += (_, _) => _seeking = true;
        _seek.DragCompleted += (_, _) =>
        {
            if (_prepared)
            {
                if (_usesApePlayback) _apePlayback?.Seek((long)_seek.Value);
                else _player.SeekTo((int)_seek.Value);
            }
            _seeking = false;
        };
        _player.Prepared += OnPrepared;
        _player.Error += OnPlayerError;
        _player.Completion += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_usesApePlayback)
                return;
            _player.SeekTo(0);
            _seek.Value = 0;
            _play.Text = LocalText.T("播放");
            UpdatePosition();
        });
        ThemePalette.Bind(_play, VisualElement.BackgroundColorProperty, ThemePalette.Gold);
        ThemePalette.Bind(_play, Button.TextColorProperty, ThemePalette.GoldText);
        _play.CornerRadius = 6;
        _play.HeightRequest = 48;
        _play.WidthRequest = 132;
        _current.IsVisible = false;
        _seek.IsVisible = false;
        _position.IsVisible = false;
        var playerCard = new Border
        {
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Padding = 10,
            Content = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Auto) },
                RowDefinitions = new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto) },
                ColumnSpacing = 8,
                RowSpacing = 4,
                Children =
                {
                    _trackTitle,
                    _play,
                    _editMetadata,
                    _openArtwork
                }
            }
        };
        Grid.SetColumn(_play, 1);
        Grid.SetRow(_editMetadata, 1);
        Grid.SetColumn(_openArtwork, 1);
        Grid.SetRow(_openArtwork, 1);
        ThemePalette.Bind(playerCard, VisualElement.BackgroundColorProperty, ThemePalette.PlayerSurface);
        ThemePalette.Bind(playerCard, Border.StrokeProperty, ThemePalette.PlayerSurface);
        var playlistHeader = new Grid
        {
            Children = { new Label { Text = LocalText.T("歌曲清單"), FontSize = 17, FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center } }
        };
        ThemePalette.Bind((Label)playlistHeader.Children[0], Label.TextColorProperty, ThemePalette.PrimaryText);
        var trackFilters = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 6,
            Children = { _allTracksFilter, _tracksWithLrcFilter, _tracksWithoutLrcFilter }
        };
        Grid.SetColumn(_tracksWithLrcFilter, 1);
        Grid.SetColumn(_tracksWithoutLrcFilter, 2);
        var playlistContent = new Grid
        {
            RowDefinitions = new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) },
            RowSpacing = 8,
            Children = { playlistHeader, _trackSearch, trackFilters, _searchProgress, _trackList }
        };
        Grid.SetRow(_trackSearch, 1);
        Grid.SetRow(trackFilters, 2);
        Grid.SetRow(_searchProgress, 3);
        Grid.SetRow(_trackList, 4);
        var playlistCard = new Border
        {
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Padding = 14,
            Content = playlistContent
        };
        ThemePalette.Bind(playlistCard, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(playlistCard, Border.StrokeProperty, ThemePalette.BorderBrush);
        var playbackLayout = new Grid
        {
            RowSpacing = 12,
            RowDefinitions = new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Star) },
            Children = { playerCard, playlistCard }
        };
        Grid.SetRow(playlistCard, 1);
        // The compact toolbar stays visible while the song list scrolls.
        var toolbar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Star) },
            RowDefinitions = new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 8,
            RowSpacing = 6,
            Children = { _rescanFolder, _chooseFolder, _searchFolder, _openLyrics }
        };
        Grid.SetColumn(_chooseFolder, 1);
        Grid.SetRow(_searchFolder, 1);
        Grid.SetRow(_openLyrics, 1);
        Grid.SetColumn(_openLyrics, 1);
        var rootLayout = new Grid
        {
            Padding = new Thickness(16, 12),
            RowSpacing = 8,
            RowDefinitions = new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
            Children = { status, progress, playbackLayout, toolbar }
        };
        ThemePalette.Bind(rootLayout, VisualElement.BackgroundColorProperty, ThemePalette.PageBackground);
        Grid.SetRow(progress, 1);
        Grid.SetRow(playbackLayout, 2);
        Grid.SetRow(toolbar, 3);
        Content = rootLayout;
        Dispatcher.StartTimer(TimeSpan.FromMilliseconds(200), () =>
        {
            if (_prepared && !_seeking) UpdatePosition();
            return true;
        });
    }

    private void StopHomePlaybackForPage()
    {
        if (_usesApePlayback)
            _apePlayback?.Pause();
        try { _player.Reset(); }
        catch { }
        _prepared = false;
        _play.Text = LocalText.T("播放");
        _seek.Value = 0;
        _position.Text = "00:00 / 00:00";
    }

    private void OnTracksChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var track in _observedTracks)
                track.PropertyChanged -= OnTrackPropertyChanged;
            _observedTracks.Clear();
        }
        else
        {
            if (e.OldItems is not null)
                foreach (TrackResult track in e.OldItems)
                    if (_observedTracks.Remove(track))
                        track.PropertyChanged -= OnTrackPropertyChanged;
            if (e.NewItems is not null)
                foreach (TrackResult track in e.NewItems)
                    ObserveTrack(track);
        }
        QueueTrackFilterRefresh();
    }

    private void ObserveTrack(TrackResult track)
    {
        if (_observedTracks.Add(track))
            track.PropertyChanged += OnTrackPropertyChanged;
    }

    private void OnTrackPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TrackResult.HasLrc) or nameof(TrackResult.DisplayTitle))
            QueueTrackFilterRefresh();
    }

    private void QueueTrackFilterRefresh()
    {
        if (_trackFilterRefreshQueued || (_lyricsFilter == LyricsFilter.All && string.IsNullOrWhiteSpace(_trackSearch.Text))) return;
        _trackFilterRefreshQueued = true;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(200), () =>
        {
            _trackFilterRefreshQueued = false;
            RefreshTrackFilter();
        });
    }

    private void RefreshTrackFilter()
    {
        var query = _trackSearch.Text?.Trim();
        IEnumerable<TrackResult> visibleTracks = _lyricsFilter == LyricsFilter.All && string.IsNullOrEmpty(query)
            ? _tracks
            : _tracks.Where(track => MatchesLyricsFilter(track) &&
                (string.IsNullOrEmpty(query) || MatchesTrackSearch(track, query))).ToArray();
        var selected = _selection.Selected;
        _updatingTrackFilter = true;
        try
        {
            _trackList.ItemsSource = visibleTracks;
            _trackList.SelectedItem = selected is not null && visibleTracks.Contains(selected) ? selected : null;
        }
        finally
        {
            _updatingTrackFilter = false;
        }
    }

    private void SetLyricsFilter(LyricsFilter filter)
    {
        _lyricsFilter = filter;
        _allTracksFilter.Text = filter == LyricsFilter.All ? LocalText.T("✓ 全部") : LocalText.T("全部");
        _tracksWithLrcFilter.Text = filter == LyricsFilter.HasLrc ? LocalText.T("✓ 有 LRC") : LocalText.T("有 LRC");
        _tracksWithoutLrcFilter.Text = filter == LyricsFilter.NoLrc ? LocalText.T("✓ 無 LRC") : LocalText.T("無 LRC");
        RefreshTrackFilter();
    }

    private bool MatchesLyricsFilter(TrackResult track) => _lyricsFilter switch
    {
        LyricsFilter.HasLrc => track.HasLrc,
        LyricsFilter.NoLrc => !track.HasLrc,
        _ => true
    };

    private static bool MatchesTrackSearch(TrackResult track, string query) =>
        track.DisplayTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        track.FolderPath.Contains(query, StringComparison.OrdinalIgnoreCase);

    private void OnTrackSelected(TrackResult? selected)
    {
        _selected = selected;
        if (!ReferenceEquals(_trackList.SelectedItem, selected))
            _trackList.SelectedItem = selected;
        if (_selected is null || _service.GetManualAlignmentRequest(_selected) is not { } request)
        {
            _trackTitle.Text = LocalText.T("選擇歌曲");
            _request = null;
            _prepared = false;
            _play.IsEnabled = false;
            _openLyrics.IsEnabled = false;
            _editMetadata.IsEnabled = false;
            _openArtwork.IsEnabled = false;
            _play.Text = LocalText.T("播放");
            _current.Text = LocalText.T("播放時會顯示目前歌詞");
            return;
        }
        _trackTitle.Text = _selected.DisplayTitle;
        _request = request;
        _usesApePlayback = false;
        _apePlayback?.Pause();
        _openLyrics.IsEnabled = true;
        _editMetadata.IsEnabled = true;
        _openArtwork.IsEnabled = true;
        _current.Text = string.IsNullOrWhiteSpace(request.Lyrics) ? LocalText.T("這首歌還沒有歌詞，按「搜尋缺少歌詞」試試。") : LocalText.T("按播放後會顯示目前歌詞。");
        _prepared = false;
        _play.IsEnabled = false;
        _play.Text = LocalText.T("播放");
        try
        {
            _player.Reset();
            if (Path.GetExtension(request.FileName).Equals(".ape", StringComparison.OrdinalIgnoreCase))
            {
                PrepareApePlayback(request.AudioUri);
                return;
            }
            _player.SetDataSource(Android.App.Application.Context, request.AudioUri);
            _player.PrepareAsync();
        }
        catch (Exception ex) { _current.Text = LocalText.F("無法播放：{0}", ex.Message); }
    }

    private async void OnEditMetadataClicked(object? sender, EventArgs e)
    {
        var track = _selected;
        if (track is null || _service.GetManualAlignmentRequest(track) is not { } request)
            return;

        await Navigation.PushAsync(new MetadataEditorPage(track.Title, track.Artist, request.Metadata.Album,
            request.Metadata.Year, request.Metadata.TrackNumber, async (title, artist, album, year, trackNumber) =>
            {
                _player.Reset();
                _prepared = false;
                _play.IsEnabled = false;
                _play.Text = LocalText.T("播放");
                _apePlayback?.Dispose();
                _apePlayback = null;
                _usesApePlayback = false;
                try
                {
                    await _service.UpdateMetadataAsync(track, title, artist, album, year, trackNumber, CancellationToken.None);
                    _searchProgress.Text = LocalText.Status(track.Status);
                }
                catch (Exception ex)
                {
                    _searchProgress.Text = LocalText.F("歌曲資料儲存失敗：{0}", ex.Message);
                    throw;
                }
                finally
                {
                    if (ReferenceEquals(_selected, track))
                        OnTrackSelected(track);
                }
            }));
    }

    private async void OnSearchFolderClicked(object? sender, EventArgs e)
    {
        var pending = _tracks.Where(track => !track.HasLyrics).ToArray();
        if (pending.Length == 0)
        {
            _searchProgress.Text = LocalText.T("清單中的歌曲都已有歌詞。");
            return;
        }

        _searchFolder.IsEnabled = false;
        var found = 0;
        var failed = 0;
        for (var index = 0; index < pending.Length; index++)
        {
            var track = pending[index];
            _searchProgress.Text = LocalText.F("搜尋歌詞：{0}/{1}　{2}", index + 1, pending.Length, track.Title);
            try
            {
                await _service.SearchLyricsAsync(track, CancellationToken.None);
                if (track.HasLyrics) found++;
            }
            catch (Exception ex)
            {
                failed++;
                track.Status = $"搜尋失敗：{ex.Message}";
            }
        }

        _searchProgress.Text = LocalText.F("搜尋完成：找到 {0} 首，未找到 {1} 首，失敗 {2} 首。", found, pending.Length - found - failed, failed);
        if (_service.GetManualAlignmentRequest(pending[0]) is { } request && !await _service.SavePlaylistAsync(request.TreeUri))
            _searchProgress.Text += LocalText.T(" 歌單未能儲存。");
        _searchFolder.IsEnabled = _tracks.Any(track => !track.HasLyrics);
    }

    private void OnPrepared(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(() =>
    {
        _prepared = true;
        _play.IsEnabled = true;
        _seek.Maximum = Math.Max(1, _player.Duration);
        UpdatePosition();
    });

    private void OnPlayerError(object? sender, MediaPlayer.ErrorEventArgs e)
    {
        e.Handled = true;
        MainThread.BeginInvokeOnMainThread(() => _current.Text = LocalText.T("此音訊格式無法播放。請確認手機是否支援該格式。"));
    }

    private void UpdatePosition()
    {
        var current = _usesApePlayback && _apePlayback is not null
            ? (int)Math.Max(0, _apePlayback.Time) : _player.CurrentPosition;
        var duration = _usesApePlayback && _apePlayback is not null
            ? (int)Math.Max(1, _apePlayback.Length) : _player.Duration;
        _seek.Maximum = Math.Max(1, duration);
        _position.Text = $"{FormatClock(current)} / {FormatClock(duration)}";
        _seek.Value = Math.Clamp(current, 0, (int)_seek.Maximum);
        var lyrics = _selected is null ? _request?.Lyrics : _service.GetManualAlignmentRequest(_selected)?.Lyrics;
        var lines = lyrics?.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        var timed = lines.Select(ParseTimed).Where(line => line.HasValue).Select(line => line!.Value).ToArray();
        if (timed.Length > 0)
        {
            var currentLine = timed.LastOrDefault(line => line.Time <= current);
            _current.Text = currentLine.Time <= current ? currentLine.Text ?? "" : LocalText.T("播放時會顯示目前歌詞");
        }
        else if (lines.Length > 0)
        {
            var index = Math.Min(lines.Length - 1, current * lines.Length / Math.Max(1, duration));
            _current.Text = lines[index];
        }
    }

    private void PrepareApePlayback(Android.Net.Uri uri)
    {
        try
        {
            var stream = Android.App.Application.Context.ContentResolver?.OpenInputStream(uri)
                ?? throw new IOException(LocalText.T("無法讀取 APE 音訊。"));
            var player = _apePlayback ??= CreateApePlayback();
            player.Load(stream);
            _usesApePlayback = true;
            _prepared = true;
            _play.IsEnabled = true;
            _current.Text = LocalText.T("已載入 APE，按播放開始。");
        }
        catch (Exception ex)
        {
            _current.Text = LocalText.F("無法播放 APE：{0}", ex.Message);
        }
    }

    private ApePlayback CreateApePlayback()
    {
        var player = new ApePlayback();
        player.Ended += () => MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!ReferenceEquals(_apePlayback, player))
                return;
            player.Seek(0);
            _seek.Value = 0;
            _play.Text = LocalText.T("播放");
            UpdatePosition();
        });
        player.Failed += () => MainThread.BeginInvokeOnMainThread(() =>
        {
            _prepared = false;
            _play.IsEnabled = false;
            _current.Text = LocalText.T("APE 解碼失敗。");
        });
        return player;
    }

    private static (int Time, string Text)? ParseTimed(string line)
    {
        var match = Regex.Match(line, @"^\[(\d+):(\d{2})(?:\.(\d{1,3}))?\](.*)$");
        if (!match.Success) return null;
        var fraction = int.TryParse(match.Groups[3].Value.PadRight(3, '0'), out var parsed) ? parsed : 0;
        return ((int.Parse(match.Groups[1].Value) * 60 + int.Parse(match.Groups[2].Value)) * 1000 + fraction, match.Groups[4].Value);
    }

    private static string FormatClock(int milliseconds) => $"{milliseconds / 60000:00}:{milliseconds / 1000 % 60:00}";
}

internal sealed class AndroidLyricsPage : ContentPage
{
    private readonly AndroidMusicFolderService _service;
    private readonly AndroidWorkspaceSelection _selection;
    private readonly IList<TrackResult> _tracks;
    private readonly MediaPlayer _player = new();
    private ApePlayback? _apePlayback;
    private readonly ObservableCollection<LyricLine> _lines = [];
    private readonly Label _selectedTitle = new() { Text = LocalText.T("先選擇歌曲"), FontSize = 18, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.TailTruncation };
    private readonly Label _coverGlyph = new() { Text = "♫", FontSize = 64, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
    private readonly Microsoft.Maui.Controls.Image _coverImage = new()
    {
        Aspect = Aspect.AspectFit,
        WidthRequest = 164,
        HeightRequest = 164,
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Center,
        IsVisible = false
    };
    private readonly Button _importArtwork = new() { Text = LocalText.T("載入圖片"), FontSize = 13, Padding = new Thickness(12, 4), CornerRadius = 6 };
    private readonly Button _searchArtwork = new() { Text = LocalText.T("搜尋封面"), FontSize = 13, Padding = new Thickness(12, 4), CornerRadius = 6 };
    private readonly Button _pasteArtwork = new() { Text = LocalText.T("貼上圖片"), FontSize = 13, Padding = new Thickness(12, 4), CornerRadius = 6 };
    private readonly Label _status = new() { Text = LocalText.T("選擇歌曲後顯示歌詞狀態"), FontSize = 13 };
    private readonly Label _currentLyric = new() { Text = LocalText.T("播放時會顯示目前歌詞"), FontSize = 18, FontAttributes = FontAttributes.Bold, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation };
    private readonly Label _position = new() { Text = "00:00 / 00:00" };
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1 };
    private readonly Button _previous = new() { Text = "|◀" };
    private readonly Button _play = new() { Text = LocalText.T("播放"), IsEnabled = false };
    private readonly Button _next = new() { Text = "▶|" };
    private readonly Button _paste = new() { Text = LocalText.T("貼上／更換歌詞"), IsEnabled = false };
    private readonly Button _save = new() { Text = LocalText.T("儲存 LRC"), IsEnabled = false };
    private readonly Button _earlier = new() { Text = LocalText.T("−0.5 秒"), IsEnabled = false };
    private readonly Button _later = new() { Text = LocalText.T("+0.5 秒"), IsEnabled = false };
    private readonly Label _count = new() { TextColor = Color.FromArgb("#63716B"), VerticalTextAlignment = TextAlignment.Center };
    private CollectionView? _playbackLyricsList;
    private TrackResult? _selected;
    private AndroidMusicFolderService.ManualAlignmentRequest? _request;
    private bool _prepared;
    private bool _seeking;
    private bool _disposed;
    private bool _isPageVisible;
    private bool _usesApePlayback;
    private bool _startPlaybackWhenReady;
    private readonly bool _playbackOnly;
    private int _lastPlaybackLineIndex = -2;

    public AndroidLyricsPage(AndroidMusicFolderService service, IList<TrackResult> tracks, AndroidWorkspaceSelection selection, bool playbackOnly = false)
    {
        _service = service;
        _selection = selection;
        _tracks = tracks;
        _playbackOnly = playbackOnly;
        if (playbackOnly)
            _player.SetWakeMode(Android.App.Application.Context, Android.OS.WakeLockFlags.Partial);
        _startPlaybackWhenReady = playbackOnly;
        Title = playbackOnly ? LocalText.T("播放") : LocalText.T("歌詞校正");
        ThemePalette.Bind(this, VisualElement.BackgroundColorProperty, ThemePalette.PageBackground);
        ThemePalette.Bind(_selectedTitle, Label.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_status, Label.TextColorProperty, ThemePalette.SecondaryText);
        ThemePalette.Bind(_currentLyric, Label.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_currentLyric, Label.FontSizeProperty, ThemePalette.CurrentLyricFontSize);
        ThemePalette.Bind(_position, Label.TextColorProperty, ThemePalette.SecondaryText);
        ThemePalette.Bind(_count, Label.TextColorProperty, ThemePalette.SecondaryText);
        _selectedTitle.HandlerChanged += (_, _) =>
        {
            if (_selectedTitle.Handler?.PlatformView is Android.Widget.TextView nativeTitle)
                nativeTitle.SetTextIsSelectable(true);
        };
        if (_playbackOnly)
        {
            _currentLyric.MaxLines = 4;
            _currentLyric.HorizontalTextAlignment = TextAlignment.Center;
            _currentLyric.VerticalTextAlignment = TextAlignment.Center;
            _currentLyric.LineBreakMode = LineBreakMode.WordWrap;
            _selectedTitle.FontSize = 21;
            _selectedTitle.HorizontalTextAlignment = TextAlignment.Center;
            _previous.IsEnabled = _next.IsEnabled = tracks.Count > 1;
            SetPlayButtonState(false);
            _previous.Clicked += (_, _) => AdvanceToPreviousTrack();
            _next.Clicked += (_, _) => AdvanceToNextTrack();
        }
        _selection.Changed += OnTrackSelected;
        _paste.Clicked += OnPasteClicked;
        _play.Clicked += OnPlayClicked;
        _save.Clicked += OnSaveClicked;
        _earlier.Clicked += (_, _) => AdjustTimes(-500);
        _later.Clicked += (_, _) => AdjustTimes(500);
        _seek.DragStarted += (_, _) => _seeking = true;
        _seek.DragCompleted += (_, _) =>
        {
            if (_prepared)
            {
                if (_usesApePlayback) _apePlayback?.Seek((long)_seek.Value);
                else _player.SeekTo((int)_seek.Value);
            }
            _seeking = false;
        };
        ThemePalette.Bind(_play, VisualElement.BackgroundColorProperty, ThemePalette.Gold);
        ThemePalette.Bind(_play, Button.TextColorProperty, ThemePalette.GoldText);
        _previous.BackgroundColor = Colors.Transparent;
        ThemePalette.Bind(_previous, Button.TextColorProperty, ThemePalette.PlayerText);
        _next.BackgroundColor = Colors.Transparent;
        ThemePalette.Bind(_next, Button.TextColorProperty, ThemePalette.PlayerText);
        SemanticProperties.SetDescription(_previous, LocalText.T("上一首"));
        SemanticProperties.SetDescription(_next, LocalText.T("下一首"));
        _previous.WidthRequest = _next.WidthRequest = 56;
        _previous.HeightRequest = _next.HeightRequest = 52;
        _previous.Padding = _next.Padding = new Thickness(0);
        _previous.FontSize = _next.FontSize = 18;
        _previous.FontAttributes = _next.FontAttributes = FontAttributes.Bold;
        _previous.CornerRadius = _next.CornerRadius = 24;
        _play.WidthRequest = _play.HeightRequest = 56;
        _play.FontSize = 23;
        _play.FontAttributes = FontAttributes.Bold;
        _play.HorizontalOptions = LayoutOptions.Center;
        _play.CornerRadius = 28;
        ThemePalette.Bind(_save, VisualElement.BackgroundColorProperty, ThemePalette.Accent);
        ThemePalette.Bind(_save, Button.TextColorProperty, ThemePalette.AccentText);
        foreach (var button in new[] { _importArtwork, _searchArtwork, _pasteArtwork })
        {
            ThemePalette.Bind(button, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
            ThemePalette.Bind(button, Button.TextColorProperty, ThemePalette.ActionText);
        }
        _importArtwork.Clicked += OnImportArtworkClicked;
        _searchArtwork.Clicked += async (_, _) =>
        {
            if (_selected is null) return;
            await SearchHintSession.ShowOnceAsync(this);
            try
            {
                await ArtworkStore.SearchOnlineAsync(_selected);
            }
            catch (Exception error)
            {
                await DisplayAlert(LocalText.T("無法開啟搜尋"), LocalText.F("請確認手機已安裝瀏覽器並可連上網路。\n{0}", error.Message), LocalText.T("確定"));
            }
        };
        _pasteArtwork.Clicked += async (_, _) =>
        {
            if (_request is not { } request) return;
            try
            {
                await ArtworkStore.ImportFromClipboardAsync(stream => SaveArtworkAsync(request, stream));
            }
            catch (Exception error)
            {
                await DisplayAlert(LocalText.T("貼上圖片失敗"), error.Message, LocalText.T("確定"));
            }
        };
        foreach (var button in new[] { _paste, _earlier, _later })
        {
            ThemePalette.Bind(button, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
            ThemePalette.Bind(button, Button.TextColorProperty, ThemePalette.ActionText);
        }
        _earlier.CornerRadius = _later.CornerRadius = 6;
        var lines = new CollectionView
        {
            ItemsSource = _lines,
            SelectionMode = SelectionMode.None,
            VerticalOptions = LayoutOptions.Fill,
            VerticalScrollBarVisibility = ScrollBarVisibility.Always,
            ItemTemplate = new DataTemplate(() =>
            {
                if (_playbackOnly)
                {
                    var lyric = new Label
                    {
                        FontSize = 20,
                        HorizontalTextAlignment = TextAlignment.Center,
                        VerticalTextAlignment = TextAlignment.Center,
                        HorizontalOptions = LayoutOptions.Fill,
                        LineBreakMode = LineBreakMode.WordWrap,
                        Padding = new Thickness(10, 8)
                    };
                    ThemePalette.Bind(lyric, Label.TextColorProperty, ThemePalette.PlayerText);
                    lyric.SetBinding(Label.TextProperty, nameof(LyricLine.Text));
                    lyric.SetBinding(VisualElement.OpacityProperty, nameof(LyricLine.PlaybackOpacity));
                    lyric.SetBinding(Label.FontAttributesProperty, nameof(LyricLine.PlaybackFontAttributes));
                    var currentTrigger = new DataTrigger(typeof(Label))
                    {
                        Binding = new Binding(nameof(LyricLine.IsCurrent)),
                        Value = true
                    };
                    currentTrigger.Setters.Add(new Setter { Property = Label.TextColorProperty, Value = Color.FromArgb("#FFB340") });
                    currentTrigger.Setters.Add(new Setter { Property = Label.FontAttributesProperty, Value = FontAttributes.Bold });
                    lyric.Triggers.Add(currentTrigger);
                    return lyric;
                }

                var text = new Label { FontSize = 15, VerticalTextAlignment = TextAlignment.Center };
                ThemePalette.Bind(text, Label.TextColorProperty, ThemePalette.PrimaryText);
                text.SetBinding(Label.TextProperty, nameof(LyricLine.Text));
                var time = new Label { FontSize = 12, VerticalTextAlignment = TextAlignment.Center };
                ThemePalette.Bind(time, Label.TextColorProperty, ThemePalette.SecondaryText);
                time.SetBinding(Label.TextProperty, nameof(LyricLine.TimeText));
                var stamp = new Button { Text = LocalText.T("校正到此時"), Padding = new Thickness(8, 4), HeightRequest = 38, FontSize = 12 };
                stamp.IsVisible = !_playbackOnly;
                ThemePalette.Bind(stamp, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
                ThemePalette.Bind(stamp, Button.TextColorProperty, ThemePalette.ActionText);
                stamp.SetBinding(Button.CommandParameterProperty, ".");
                stamp.Clicked += OnStampClicked;
                var row = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
                    ColumnSpacing = 8,
                    Padding = new Thickness(10, 7),
                };
                ThemePalette.Bind(row, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
                row.Add(text);
                row.Add(time, 1);
                row.Add(stamp, 2);
                var item = new Border
                {
                    StrokeThickness = 1,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
                    Margin = new Thickness(0, 0, 0, 5),
                    Content = row
                };
                ThemePalette.Bind(item, Border.StrokeProperty, ThemePalette.BorderBrush);
                return item;
            })
        };
        var playbackControls = new VerticalStackLayout { Spacing = 4 };
        if (!_playbackOnly)
        {
            playbackControls.Children.Add(_currentLyric);
            playbackControls.Children.Add(_position);
        }
        playbackControls.Children.Add(_seek);
        if (_playbackOnly)
            playbackControls.Children.Add(new HorizontalStackLayout
            {
                Spacing = 16,
                HorizontalOptions = LayoutOptions.Center,
                Children = { _previous, _play, _next }
            });
        else
            playbackControls.Children.Add(_play);
        var playback = new Border
        {
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Padding = 12,
            Content = playbackControls
        };
        ThemePalette.Bind(playback, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(playback, Border.StrokeProperty, ThemePalette.BorderBrush);
        var toolbar = new VerticalStackLayout
        {
            Spacing = 7,
            Children =
            {
                new HorizontalStackLayout
                {
                    Spacing = 7,
                    Children =
                    {
                        new Label { Text = LocalText.T("整體時間"), VerticalTextAlignment = TextAlignment.Center },
                        _earlier,
                        _later,
                        _count
                    }
                },
                new HorizontalStackLayout { Spacing = 8, Children = { _paste, _save } },
                _status
            }
        };
        ThemePalette.Bind((Label)((HorizontalStackLayout)toolbar.Children[0]).Children[0], Label.TextColorProperty, ThemePalette.SecondaryText);
        var layout = new Grid
        {
            Padding = 12,
            RowSpacing = 8,
            RowDefinitions = _playbackOnly
                ? new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) }
                : new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }
        };
        ThemePalette.Bind(layout, VisualElement.BackgroundColorProperty, ThemePalette.PageBackground);
        var trackHeader = new VerticalStackLayout
        {
            Spacing = 2,
            Children = { new Label { Text = _playbackOnly ? LocalText.T("正在播放") : LocalText.T("目前選取歌曲"), FontSize = 13 }, _selectedTitle }
        };
        var trackHeaderTitle = (Label)trackHeader.Children[0];
        ThemePalette.Bind(trackHeaderTitle, Label.TextColorProperty, ThemePalette.SecondaryText);
        if (_playbackOnly)
        {
            trackHeader.HorizontalOptions = LayoutOptions.Center;
            trackHeaderTitle.HorizontalTextAlignment = TextAlignment.Center;
            ThemePalette.Bind(_coverGlyph, Label.TextColorProperty, ThemePalette.Gold);
            var cover = new Border
            {
                WidthRequest = 164,
                HeightRequest = 164,
                HorizontalOptions = LayoutOptions.Center,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
                Content = new Grid { Children = { _coverGlyph, _coverImage } }
            };
            ThemePalette.Bind(cover, VisualElement.BackgroundColorProperty, ThemePalette.PlayerSurface);
            ThemePalette.Bind(cover, Border.StrokeProperty, ThemePalette.BorderBrush);
            var artworkActions = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
                ColumnSpacing = 6,
                Children = { _searchArtwork, _pasteArtwork, _importArtwork }
            };
            Grid.SetColumn(_pasteArtwork, 1);
            Grid.SetColumn(_importArtwork, 2);
            layout.Add(cover, 0, 0);
            layout.Add(artworkActions, 0, 1);
            layout.Add(trackHeader, 0, 2);
            layout.Add(playback, 0, 3);
            var lyricsTitle = new Label { Text = LocalText.T("歌詞"), FontSize = 14, FontAttributes = FontAttributes.Bold };
            ThemePalette.Bind(lyricsTitle, Label.TextColorProperty, ThemePalette.SecondaryText);
            layout.Add(lyricsTitle, 0, 4);
            _playbackLyricsList = lines;
            layout.Add(lines, 0, 5);
        }
        else
        {
            layout.Add(trackHeader, 0, 0);
            layout.Add(playback, 0, 1);
            layout.Add(lines, 0, 2);
            layout.Add(toolbar, 0, 3);
        }
        Content = layout;
        if (tracks.Count == 0)
            _status.Text = LocalText.T("資料夾中沒有歌曲。");
        _player.Prepared += OnPrepared;
        _player.Error += OnPlayerError;
        _player.Completion += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_usesApePlayback)
                return;
            if (_playbackOnly && AdvanceToNextTrack())
                return;
            _player.SeekTo(0);
            _seek.Value = 0;
            SetPlayButtonState(false);
            if (_playbackOnly) AndroidPlaybackService.Stop(Android.App.Application.Context);
            UpdatePosition();
        });
        Dispatcher.StartTimer(TimeSpan.FromMilliseconds(200), () =>
        {
            if (_disposed)
                return false;
            if (_prepared && !_seeking)
                UpdatePosition();
            return true;
        });
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _isPageVisible = true;
        OnTrackSelected(_selection.Selected);
        TryStartPlaybackWhenReady();
    }

    private void OnTrackSelected(TrackResult? selected)
    {
        _selected = selected;
        _request = selected is null ? null : _service.GetManualAlignmentRequest(selected);
        _selectedTitle.Text = _selected?.DisplayTitle ?? LocalText.T("先選擇歌曲");
        _coverImage.Source = null;
        _coverImage.IsVisible = false;
        _coverGlyph.IsVisible = true;
        if (_request is { } artworkRequest)
            _ = LoadArtworkAsync(artworkRequest);
        _status.Text = _selected is null ? LocalText.T("選擇歌曲後顯示歌詞狀態") : LocalText.Status(_selected.Status);
        _paste.IsEnabled = _request is not null;
        LoadLyrics(_request?.Lyrics ?? "");
        PreparePlayer();
        TryStartPlaybackWhenReady();
    }

    private async void OnImportArtworkClicked(object? sender, EventArgs e)
    {
        if (_request is not { } request) return;
        try
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = LocalText.T("選擇歌手或專輯圖片"), FileTypes = FilePickerFileType.Images });
            if (file is null) return;
            await using var stream = await file.OpenReadAsync();
            await SaveArtworkAsync(request, stream);
        }
        catch (Exception error)
        {
            await DisplayAlert(LocalText.T("載入圖片失敗"), error.Message, LocalText.T("確定"));
        }
    }

    private async Task SaveArtworkAsync(AndroidMusicFolderService.ManualAlignmentRequest request, System.IO.Stream source)
    {
        var imageBytes = await ArtworkStore.PrepareImageAsync(source);
        var updatedRequest = await _service.UpdateArtworkAsync(request, imageBytes, CancellationToken.None);
        if (!ReferenceEquals(_selected, request.Result)) return;
        _request = updatedRequest;
        var imageSource = await ArtworkStore.GetImageSourceAsync(updatedRequest);
        _coverImage.Source = imageSource;
        _coverImage.IsVisible = imageSource is not null;
        _coverGlyph.IsVisible = imageSource is null;
    }

    private async Task LoadArtworkAsync(AndroidMusicFolderService.ManualAlignmentRequest request)
    {
        try
        {
            var imageSource = await ArtworkStore.GetImageSourceAsync(request);
            if (!ReferenceEquals(_selected, request.Result)) return;
            _coverImage.Source = imageSource;
            _coverImage.IsVisible = imageSource is not null;
            _coverGlyph.IsVisible = imageSource is null;
        }
        catch (Exception error)
        {
            if (ReferenceEquals(_selected, request.Result))
                _status.Text = LocalText.F("封面載入失敗：{0}", error.Message);
        }
    }

    private async void OnPasteClicked(object? sender, EventArgs e)
    {
        var request = _request;
        if (request is null)
        {
            _status.Text = LocalText.T("請先選擇歌曲。");
            return;
        }
        var page = new ManualAlignmentPage(request);
        page.LyricsDraftSaving = async lyrics =>
        {
            _service.UpdateLyricsDraft(request.Result, lyrics);
            return await _service.SavePlaylistAsync(request.TreeUri);
        };
        page.LyricsApplied = async (lyrics, averagePlainLyrics) =>
        {
            _service.UpdateLyricsDraft(request.Result, lyrics);
            LoadLyrics(lyrics, averagePlainLyrics);
            _status.Text = LocalText.T(SavedPlaylistStore.UnsavedLyricsDraftStatus);
            if (!await _service.SavePlaylistAsync(request.TreeUri))
                _status.Text = LocalText.T("歌詞已套用，但歌單未能儲存。");
        };
        await Navigation.PushAsync(page);
    }

    private void PreparePlayer()
    {
        _prepared = false;
        SetPlayButtonState(false);
        _play.IsEnabled = false;
        _seek.Value = 0;
        _position.Text = "00:00 / 00:00";
        try
        {
            _player.Reset();
            if (_request is null)
                return;
            _usesApePlayback = false;
            _apePlayback?.Pause();
            if (Path.GetExtension(_request.FileName).Equals(".ape", StringComparison.OrdinalIgnoreCase))
            {
                PrepareApePlayback(_request.AudioUri);
                return;
            }
            var attributes = new AudioAttributes.Builder();
            attributes.SetUsage(AudioUsageKind.Media);
            attributes.SetContentType(AudioContentType.Music);
            _player.SetAudioAttributes(attributes.Build());
            _player.SetDataSource(Android.App.Application.Context, _request.AudioUri);
            _player.PrepareAsync();
        }
        catch
        {
            _status.Text = LocalText.T("手機無法播放此音訊格式，請轉成 MP3、FLAC 或 WAV 後再校正。");
        }
    }

    private void OnPrepared(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(() =>
    {
        _prepared = true;
        _play.IsEnabled = true;
        _seek.Maximum = Math.Max(1, _player.Duration);
        SetEstimatedTimes(_player.Duration);
        UpdatePosition();
        TryStartPlaybackWhenReady();
    });

    private void TryStartPlaybackWhenReady()
    {
        if (!_startPlaybackWhenReady || !_prepared)
            return;
        _startPlaybackWhenReady = false;
        OnPlayClicked(this, EventArgs.Empty);
    }

    private bool AdvanceToNextTrack()
    {
        if (_selected is null || _tracks.Count < 2)
            return false;
        var index = _tracks.IndexOf(_selected);
        if (index < 0)
            return false;
        _startPlaybackWhenReady = true;
        _selection.Select(_tracks[(index + 1) % _tracks.Count]);
        return true;
    }

    private bool AdvanceToPreviousTrack()
    {
        if (!_playbackOnly || _selected is null || _tracks.Count < 2)
            return false;
        var index = _tracks.IndexOf(_selected);
        if (index < 0)
            return false;
        _startPlaybackWhenReady = true;
        _selection.Select(_tracks[(index - 1 + _tracks.Count) % _tracks.Count]);
        return true;
    }

    private void SetPlayButtonState(bool playing)
    {
        _play.Text = _playbackOnly ? playing ? "||" : "▶" : playing ? LocalText.T("暫停") : LocalText.T("播放");
        SemanticProperties.SetDescription(_play, playing ? LocalText.T("暫停") : LocalText.T("播放"));
    }

    private void OnPlayerError(object? sender, MediaPlayer.ErrorEventArgs e)
    {
        e.Handled = true;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            _status.Text = LocalText.T("手機無法播放此音訊格式，請轉成 MP3、FLAC 或 WAV 後再校正。");
            _play.IsEnabled = false;
            if (_playbackOnly) AndroidPlaybackService.Stop(Android.App.Application.Context);
        });
    }

    private void OnPlayClicked(object? sender, EventArgs e)
    {
        if (!_prepared)
            return;
        if (_usesApePlayback && _apePlayback is not null)
        {
            if (_apePlayback.IsPlaying)
            {
                _apePlayback.Pause();
                SetPlayButtonState(false);
            }
            else
            {
                if (_apePlayback.Length > 0 && _apePlayback.Time >= _apePlayback.Length)
                    _apePlayback.Seek(0);
                _apePlayback.Play();
                SetPlayButtonState(true);
            }
        }
        else if (_player.IsPlaying)
        {
            _player.Pause();
            SetPlayButtonState(false);
        }
        else
        {
            if (_player.Duration > 0 && _player.CurrentPosition >= _player.Duration)
                _player.SeekTo(0);
            _player.Start();
            SetPlayButtonState(true);
        }
        if (_playbackOnly)
        {
            if (_usesApePlayback ? _apePlayback?.IsPlaying == true : _player.IsPlaying)
                AndroidPlaybackService.Start(Android.App.Application.Context);
            else
                AndroidPlaybackService.Stop(Android.App.Application.Context);
        }
    }

    private void OnStampClicked(object? sender, EventArgs e)
    {
        if (!_prepared || sender is not Button { CommandParameter: LyricLine line })
            return;
        line.SetTime(_usesApePlayback && _apePlayback is not null ? (int)_apePlayback.Time : _player.CurrentPosition);
        UpdateLineCount();
    }

    private void LoadLyrics(string lyrics, bool averagePlainLyrics = true)
    {
        _lines.Clear();
        var lyricTexts = lyrics.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(line => !Regex.IsMatch(line, @"^\[(?:ti|ar|al|by|offset|re|ve):.*\]$", RegexOptions.IgnoreCase))
            .ToArray();
        var durationMilliseconds = averagePlainLyrics && _request?.DurationSeconds > 0
            ? (int)(_request.DurationSeconds * 1000)
            : averagePlainLyrics && _prepared ? CurrentDuration : 0;
        foreach (var lyricText in lyricTexts)
        {
            var match = Regex.Match(lyricText, @"^\[(\d+):(\d{2})(?:\.(\d{1,3}))?\](.*)$");
            if (match.Success)
            {
                var fraction = int.TryParse(match.Groups[3].Value.PadRight(3, '0'), out var parsed) ? parsed : 0;
                var time = (int.Parse(match.Groups[1].Value) * 60 + int.Parse(match.Groups[2].Value)) * 1000 + fraction;
                _lines.Add(new LyricLine(match.Groups[4].Value, time, false));
            }
            else
                _lines.Add(new LyricLine(lyricText, null, true));
        }
        SetEstimatedTimes(durationMilliseconds);
        UpdateLineCount();
    }

    private void SetEstimatedTimes(int durationMilliseconds)
    {
        if (durationMilliseconds <= 0 || _lines.Count == 0)
            return;
        for (var index = 0; index < _lines.Count; index++)
            if (_lines[index].TimeMilliseconds is null)
                _lines[index].SetEstimatedTime(durationMilliseconds * index / _lines.Count);
        UpdateLineCount();
    }

    private void UpdateLineCount()
    {
        var timed = _lines.Count(line => line.TimeMilliseconds is not null);
        _count.Text = LocalText.F("已有時間 {0}/{1} 行", timed, _lines.Count);
        _save.IsEnabled = timed == _lines.Count && _lines.Count > 0 && _request is not null;
        _earlier.IsEnabled = _later.IsEnabled = _save.IsEnabled;
    }

    private void AdjustTimes(int offsetMilliseconds)
    {
        foreach (var line in _lines)
            line.AdjustTime(offsetMilliseconds);
        UpdateLineCount();
        if (_prepared)
            UpdateCurrentLyric(CurrentPosition);
        _status.Text = offsetMilliseconds < 0 ? LocalText.T("全曲歌詞已提前 0.5 秒，請儲存 LRC。") : LocalText.T("全曲歌詞已延後 0.5 秒，請儲存 LRC。");
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (_request is null || _lines.Any(line => line.TimeMilliseconds is null))
            return;
        _save.IsEnabled = false;
        try
        {
            var body = string.Join(Environment.NewLine, _lines
                .OrderBy(line => line.TimeMilliseconds)
                .Select(line => $"[{FormatLrcTime(line.TimeMilliseconds!.Value)}]{line.Text}"));
            var lrc = LyricsFileFormatter.AddMetadata(body, _request.Result, _request.Metadata.Album);
            await _service.SaveManualLrcAsync(_request, lrc, CancellationToken.None, overwrite: true);
            var result = _request.Result;
            _request = _service.GetManualAlignmentRequest(result);
            result.Status = "已儲存 LRC，可繼續校正";
            _status.Text = LocalText.Status(result.Status);
        }
        catch (Exception ex)
        {
            _status.Text = LocalText.F("儲存失敗：{0}", ex.Message);
            _save.IsEnabled = true;
        }
    }

    private void UpdateCurrentLyric(int milliseconds)
    {
        var line = _lines.Where(item => item.TimeMilliseconds <= milliseconds).MaxBy(item => item.TimeMilliseconds);
        _currentLyric.Text = line?.Text ?? LocalText.T("播放時會顯示目前歌詞");
    }

    private void UpdatePosition()
    {
        var current = CurrentPosition;
        var duration = CurrentDuration;
        _seek.Maximum = Math.Max(1, duration);
        _position.Text = $"{FormatClock(current)} / {FormatClock(duration)}";
        _seek.Value = Math.Clamp(current, 0, (int)_seek.Maximum);
        SetEstimatedTimes(duration);
        UpdateCurrentLyric(current);
        UpdatePlaybackLineStates(current);
    }

    private void UpdatePlaybackLineStates(int milliseconds)
    {
        if (!_playbackOnly)
            return;
        var currentIndex = -1;
        for (var index = 0; index < _lines.Count; index++)
            if (_lines[index].TimeMilliseconds is { } time && time <= milliseconds)
                currentIndex = index;
        for (var index = 0; index < _lines.Count; index++)
        {
            var time = _lines[index].TimeMilliseconds;
            _lines[index].SetPlaybackState(index == currentIndex, time is { } next && next > milliseconds);
        }
        if (currentIndex == _lastPlaybackLineIndex)
            return;
        _lastPlaybackLineIndex = currentIndex;
        if (_isPageVisible && currentIndex >= 0)
            _playbackLyricsList?.ScrollTo(_lines[currentIndex], position: ScrollToPosition.Center, animate: true);
    }

    private int CurrentPosition => _usesApePlayback && _apePlayback is not null
        ? (int)Math.Max(0, _apePlayback.Time) : _player.CurrentPosition;

    private int CurrentDuration => _usesApePlayback && _apePlayback is not null
        ? (int)Math.Max(1, _apePlayback.Length) : _player.Duration;

    private void PrepareApePlayback(Android.Net.Uri uri)
    {
        try
        {
            var stream = Android.App.Application.Context.ContentResolver?.OpenInputStream(uri)
                ?? throw new IOException(LocalText.T("無法讀取 APE 音訊。"));
            var player = _apePlayback ??= CreateApePlayback();
            player.Load(stream);
            _usesApePlayback = true;
            _prepared = true;
            _play.IsEnabled = true;
            _status.Text = LocalText.T("已載入 APE，按播放後即可校正歌詞。");
        }
        catch (Exception ex)
        {
            _status.Text = LocalText.F("無法播放 APE：{0}", ex.Message);
        }
    }

    private ApePlayback CreateApePlayback()
    {
        var player = new ApePlayback();
        player.Ended += () => MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!ReferenceEquals(_apePlayback, player))
                return;
            if (_playbackOnly && AdvanceToNextTrack())
                return;
            player.Seek(0);
            _seek.Value = 0;
            SetPlayButtonState(false);
            if (_playbackOnly) AndroidPlaybackService.Stop(Android.App.Application.Context);
            UpdatePosition();
        });
        player.Failed += () => MainThread.BeginInvokeOnMainThread(() =>
        {
            _prepared = false;
            _play.IsEnabled = false;
            _status.Text = LocalText.T("APE 解碼失敗。");
            if (_playbackOnly) AndroidPlaybackService.Stop(Android.App.Application.Context);
        });
        return player;
    }

    private static string FormatClock(int milliseconds) => $"{milliseconds / 60000:00}:{milliseconds / 1000 % 60:00}";
    private static string FormatLrcTime(int milliseconds) => $"{milliseconds / 60000:00}:{milliseconds / 1000 % 60:00}.{milliseconds % 1000 / 10:00}";

    protected override void OnDisappearing()
    {
        _isPageVisible = false;
        base.OnDisappearing();
        if (_playbackOnly) AndroidPlaybackService.Stop(Android.App.Application.Context);
        if (_usesApePlayback && _apePlayback?.IsPlaying == true)
        {
            _apePlayback.Pause();
            SetPlayButtonState(false);
        }
        else if (_player.IsPlaying)
        {
            _player.Pause();
            SetPlayButtonState(false);
        }
    }

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        if (args.NewHandler is not null || _disposed)
            return;
        _disposed = true;
        if (_playbackOnly) AndroidPlaybackService.Stop(Android.App.Application.Context);
        _selection.Changed -= OnTrackSelected;
        _player.Prepared -= OnPrepared;
        _player.Error -= OnPlayerError;
        _apePlayback?.Dispose();
        _player.Release();
        _player.Dispose();
    }

    private sealed class LyricLine(string text, int? timeMilliseconds, bool estimated) : INotifyPropertyChanged
    {
        public string Text { get; } = text;
        public int? TimeMilliseconds { get; private set; } = timeMilliseconds;
        public string TimeText { get; private set; } = timeMilliseconds is { } time ? FormatLrcTime(time) : LocalText.T("等待歌曲長度");
        public bool IsCurrent { get; private set; }
        public double PlaybackOpacity { get; private set; } = 1;
        public FontAttributes PlaybackFontAttributes => IsCurrent ? FontAttributes.Bold : FontAttributes.None;
        public event PropertyChangedEventHandler? PropertyChanged;

        public void SetPlaybackState(bool isCurrent, bool isFuture)
        {
            if (IsCurrent != isCurrent)
            {
                IsCurrent = isCurrent;
                OnPropertyChanged(nameof(IsCurrent));
                OnPropertyChanged(nameof(PlaybackFontAttributes));
            }
            var opacity = isFuture ? 0.82 : 1;
            if (PlaybackOpacity != opacity)
            {
                PlaybackOpacity = opacity;
                OnPropertyChanged(nameof(PlaybackOpacity));
            }
        }

        public void SetTime(int milliseconds)
        {
            TimeMilliseconds = milliseconds;
            TimeText = FormatLrcTime(milliseconds);
            OnPropertyChanged(nameof(TimeText));
        }

        public void SetEstimatedTime(int milliseconds)
        {
            TimeMilliseconds = milliseconds;
            TimeText = estimated ? LocalText.F("暫定 {0}", FormatLrcTime(milliseconds)) : FormatLrcTime(milliseconds);
            OnPropertyChanged(nameof(TimeText));
        }

        public void AdjustTime(int offsetMilliseconds)
        {
            if (TimeMilliseconds is not { } time)
                return;
            TimeMilliseconds = (int)Math.Clamp((long)time + offsetMilliseconds, 0, int.MaxValue);
            TimeText = FormatLrcTime(TimeMilliseconds.Value);
            OnPropertyChanged(nameof(TimeText));
        }

        private static string FormatLrcTime(int milliseconds) => $"{milliseconds / 60000:00}:{milliseconds / 1000 % 60:00}.{milliseconds % 1000 / 10:00}";
        private void OnPropertyChanged([CallerMemberName] string? propertyName = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
