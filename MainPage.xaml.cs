using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.RegularExpressions;
using Microsoft.Maui.Storage;
using SingAlong.Mobile.Models;
using SingAlong.Mobile.Services;
#if WINDOWS
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
#endif

namespace SingAlong.Mobile;

public partial class MainPage : ContentPage
{
    public ObservableCollection<TrackResult> Results { get; } = [];
    private readonly ObservableCollection<ManualAlignmentPage.LyricLine> _lyricLines = [];
#if WINDOWS
    private enum WindowsLyricsFilter { All, HasLrc, NoLrc }
    private WindowsLyricsFilter _windowsLyricsFilter;
    private TrackResult? _selectedTrack;
    private readonly HashSet<TrackResult> _observedWindowsTracks = [];
#endif
    private const string LastFolderPreferenceKey = "SingAlong.LastMusicFolder";
    private bool _startupRestoreStarted;
#if ANDROID
    private AndroidMusicFolderService? _androidMusicFolderService;
    private AndroidPlayerPage? _androidPlayerPage;
    private AndroidWorkspaceSelection _androidWorkspaceSelection = new();
#elif WINDOWS
    private WindowsMusicFolderService? _windowsMusicFolderService;
    private bool _updatingTrackFilter;
    private bool _trackFilterRefreshQueued;
    private readonly MediaPlayer _player = new();
    private ApePlayback? _apePlayback;
    private IDispatcherTimer? _playbackPositionTimer;
    private bool _prepared;
    private bool _seeking;
    private bool _usesApePlayback;
    private bool _coverPageOpening;
#endif

    public MainPage()
    {
        InitializeComponent();
#if ANDROID
        _androidMusicFolderService = new AndroidMusicFolderService();
        EditMetadataButton.IsVisible = false;
        CoverArtworkButton.IsVisible = false;
        StatusLabel = new Label { Text = LocalText.T("正在準備歌單…"), FontSize = 13, TextColor = Color.FromArgb("#344054") };
        StatusLabel.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb("#344054"), Color.FromArgb("#EAF0EC"));
        WorkProgress = new ProgressBar { ProgressColor = Color.FromArgb("#D8A842"), IsVisible = false };
        ThemePalette.Bind(WorkProgress, ProgressBar.ProgressColorProperty, ThemePalette.Gold);
        var androidPage = new AndroidPlayerPage(_androidMusicFolderService, Results, _androidWorkspaceSelection,
            StatusLabel, WorkProgress, OnChooseFolderClicked, OnRescanFolderClicked,
            ShowAndroidLyricsPageAsync, ShowAndroidPlaybackPageAsync, ShowAndroidArtworkPageAsync);
        _androidPlayerPage = androidPage;
        ChooseFolderButton = androidPage.ChooseFolderButton;
        RescanFolderButton = androidPage.RescanFolderButton;
        SearchFolderLyricsButton = androidPage.SearchFolderButton;
        RescanFolderButton.IsEnabled = Preferences.Default.ContainsKey(LastFolderPreferenceKey);
        Content = androidPage;
#elif WINDOWS
        ThemePalette.Bind(TrackSearchBar, SearchBar.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(TrackSearchBar, SearchBar.PlaceholderColorProperty, ThemePalette.SecondaryText);
        ThemePalette.Bind(TrackSearchBar, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
        TrackSearchBar.TextChanged += (_, _) => RefreshWindowsTrackFilter();
        Results.CollectionChanged += OnWindowsTracksChanged;
        RescanFolderButton.IsEnabled = Directory.Exists(Preferences.Default.Get(LastFolderPreferenceKey, string.Empty));
        SearchFolderLyricsButton.IsEnabled = Results.Any(track => !track.HasLyrics);
        SelectedTrackLabel.HandlerChanged += (_, _) =>
        {
            if (SelectedTrackLabel.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.TextBlock nativeTitle)
                nativeTitle.IsTextSelectionEnabled = true;
        };
        TrackListView.ItemsSource = Results;
        AllTracksFilterButton.Clicked += (_, _) => SetWindowsLyricsFilter(WindowsLyricsFilter.All);
        TracksWithLrcFilterButton.Clicked += (_, _) => SetWindowsLyricsFilter(WindowsLyricsFilter.HasLrc);
        TracksWithoutLrcFilterButton.Clicked += (_, _) => SetWindowsLyricsFilter(WindowsLyricsFilter.NoLrc);
        UpdateWindowsLyricsFilterAppearance();
        TrackListView.ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem;
        TrackListView.ItemTemplate = new DataTemplate(() =>
        {
            var title = new Label { FontSize = 14, FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 };
            ThemePalette.Bind(title, Label.TextColorProperty, ThemePalette.PrimaryText);
            title.SetBinding(Label.TextProperty, nameof(TrackResult.Title));
            var availability = new Label { FontSize = 12, VerticalTextAlignment = TextAlignment.Center };
            ThemePalette.Bind(availability, Label.TextColorProperty, ThemePalette.ActionText);
            availability.SetBinding(Label.TextProperty, nameof(TrackResult.LyricsAvailability));
            var availabilityBadge = new Border
            {
                Padding = new Thickness(7, 3),
                StrokeThickness = 0,
                VerticalOptions = LayoutOptions.Center,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 5 },
                Content = availability
            };
            ThemePalette.Bind(availabilityBadge, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
            var cover = new TrackCoverImage(track => string.IsNullOrWhiteSpace(track.AudioPath)
                ? Task.FromResult<ImageSource?>(null) : ArtworkStore.GetThumbnailAsync(track, track.AudioPath))
                { WidthRequest = 32, HeightRequest = 32, Aspect = Aspect.AspectFit, VerticalOptions = LayoutOptions.Center };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitionCollection { new(new GridLength(32)), new(GridLength.Star), new(GridLength.Auto) }, ColumnSpacing = 8, Padding = new Thickness(8, 2), HeightRequest = 42 };
            row.Add(cover);
            row.Add(title, 1);
            row.Add(availabilityBadge, 2);
            var border = new Border { StrokeThickness = 1, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 }, Margin = new Thickness(0, 0, 0, 4), Content = row };
            ThemePalette.Bind(border, VisualElement.BackgroundColorProperty, ThemePalette.ListItem);
            ThemePalette.Bind(border, Border.StrokeProperty, ThemePalette.BorderBrush);
            var selectedState = new VisualState { Name = "Selected" };
            selectedState.Setters.AddDynamicResource(Border.StrokeProperty, ThemePalette.AccentBrush);
            selectedState.Setters.Add(new Setter { Property = Border.StrokeThicknessProperty, Value = 2d });
            var itemStates = new VisualStateGroup { Name = "CommonStates" };
            itemStates.States.Add(new VisualState { Name = "Normal" });
            itemStates.States.Add(selectedState);
            VisualStateManager.GetVisualStateGroups(border).Add(itemStates);
            return border;
        });
        BindableLayout.SetItemsSource(LyricsLinesStack, _lyricLines);
        LyricsLinesEmptyLabel.IsVisible = _lyricLines.Count == 0;
        _lyricLines.CollectionChanged += (_, _) => LyricsLinesEmptyLabel.IsVisible = _lyricLines.Count == 0;
        BindableLayout.SetItemTemplate(LyricsLinesStack, new DataTemplate(() =>
        {
            var text = new Label { FontSize = 14, VerticalTextAlignment = TextAlignment.Center };
            ThemePalette.Bind(text, Label.TextColorProperty, ThemePalette.PrimaryText);
            text.SetBinding(Label.TextProperty, nameof(ManualAlignmentPage.LyricLine.Text));
            var time = new Label { FontSize = 12, VerticalTextAlignment = TextAlignment.Center };
            ThemePalette.Bind(time, Label.TextColorProperty, ThemePalette.SecondaryText);
            time.SetBinding(Label.TextProperty, nameof(ManualAlignmentPage.LyricLine.TimeText));
            var stamp = new Button
            {
                Text = LocalText.T("校正到此時"), Padding = new Thickness(8, 3), HeightRequest = 36,
                WidthRequest = 108, FontSize = 12, CornerRadius = 5
            };
            ThemePalette.Bind(stamp, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
            ThemePalette.Bind(stamp, Button.TextColorProperty, ThemePalette.ActionText);
            stamp.SetBinding(Button.CommandParameterProperty, ".");
            stamp.Clicked += OnStampLineClicked;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Auto), new(108) }, ColumnSpacing = 8, Padding = new Thickness(8, 4) };
            row.Add(text);
            row.Add(time, 1);
            row.Add(stamp, 2);
            var border = new Border { StrokeThickness = 1, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 }, Margin = new Thickness(0, 0, 0, 5), Content = row };
            ThemePalette.Bind(border, Border.StrokeProperty, ThemePalette.BorderBrush);
            return border;
        }));
        _player.MediaOpened += OnMediaOpened;
        _player.MediaEnded += OnMediaEnded;
        _player.MediaFailed += OnMediaFailed;
        _playbackPositionTimer = Dispatcher.CreateTimer();
        _playbackPositionTimer.Interval = TimeSpan.FromMilliseconds(200);
        _playbackPositionTimer.IsRepeating = true;
        _playbackPositionTimer.Tick += (_, _) =>
        {
            if (_prepared && !_seeking)
                UpdatePlaybackPosition();
        };
#endif
        Loaded += OnMainPageLoaded;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
#if WINDOWS
        _playbackPositionTimer?.Start();
#endif
    }

    protected override void OnDisappearing()
    {
#if WINDOWS
        _playbackPositionTimer?.Stop();
#endif
        base.OnDisappearing();
    }

    private void OnMainPageLoaded(object? sender, EventArgs e)
    {
        if (_startupRestoreStarted)
            return;
        _startupRestoreStarted = true;
        if (Preferences.Default.ContainsKey(LastFolderPreferenceKey))
            OnLoadLastFolderClicked(this, EventArgs.Empty);
        else
            StatusLabel.Text = LocalText.T("請選擇音樂資料夾；歌單會在下次開啟時自動載入。");
    }

    private async void OnSettingsClicked(object? sender, EventArgs e) =>
        await Navigation.PushAsync(new SettingsPage());

    private async void OnEditMetadataClicked(object? sender, EventArgs e)
    {
#if WINDOWS
        var track = _selectedTrack;
        var service = _windowsMusicFolderService;
        if (track is null || service?.GetManualAlignmentRequest(track) is not { } request)
            return;
        await Navigation.PushAsync(new MetadataEditorPage(track.Title, track.Artist, request.Album,
            request.Year, request.TrackNumber, async (title, artist, album, year, trackNumber) =>
            {
                _player.Pause();
                _player.Source = null;
                _apePlayback?.Dispose();
                _apePlayback = null;
                _usesApePlayback = false;
                try
                {
                    var playlistSaved = await service.UpdateMetadataAsync(track, title, artist, album, year, trackNumber,
                        Preferences.Default.Get(LastFolderPreferenceKey, string.Empty), CancellationToken.None);
                    PlayerTrackLabel.Text = SelectedTrackLabel.Text = track.DisplayTitle;
                    track.Status = playlistSaved ? "歌曲資料已儲存" : "音樂檔已更新，但歌單未能儲存";
                    SearchStatusLabel.Text = LocalText.Status(track.Status);
                }
                finally
                {
                    await LoadWindowsAudioAsync(request.AudioPath);
                }
            }));
#else
        await Task.CompletedTask;
#endif
    }

    private async void OnCoverArtworkClicked(object? sender, EventArgs e)
    {
#if WINDOWS
        if (_coverPageOpening)
            return;
        _coverPageOpening = true;
        try
        {
            var track = _selectedTrack;
            var service = _windowsMusicFolderService;
            if (track is null || service?.GetManualAlignmentRequest(track) is not { })
                return;
            await Navigation.PushAsync(new CoverArtworkPage(Results, track,
                selected => service.GetManualAlignmentRequest(selected)?.AudioPath));
        }
        catch (Exception error)
        {
            SearchStatusLabel.Text = LocalText.F("無法開啟封面處理：{0}", error.Message);
        }
        finally
        {
            _coverPageOpening = false;
        }
#else
        await Task.CompletedTask;
#endif
    }

    private async void OnChooseFolderClicked(object? sender, EventArgs e)
    {
        try
        {
#if ANDROID
            var folder = await AndroidFolderPicker.PickAsync();
            if (folder is null)
            {
                StatusLabel.Text = LocalText.T("已取消選擇資料夾");
                return;
            }
            Preferences.Default.Set(LastFolderPreferenceKey, folder.ToString());
            await LoadFolderAsync(() => LoadAndroidFolderAsync(folder));
#elif WINDOWS
            var folder = await WindowsFolderPicker.PickAsync();
            if (folder is null)
            {
                StatusLabel.Text = LocalText.T("已取消選擇資料夾");
                return;
            }
            Preferences.Default.Set(LastFolderPreferenceKey, folder);
            await LoadFolderAsync(() => LoadWindowsFolderAsync(folder));
#endif
        }
        catch (Exception ex)
        {
            StatusLabel.Text = LocalText.F("處理失敗：{0}", ex.Message);
        }
    }

    private async void OnLoadLastFolderClicked(object? sender, EventArgs e)
    {
        var lastFolder = Preferences.Default.Get(LastFolderPreferenceKey, string.Empty);
        if (string.IsNullOrWhiteSpace(lastFolder))
        {
            StatusLabel.Text = LocalText.T("沒有記錄的資料夾，請選擇資料夾。");
            return;
        }
#if ANDROID
        Android.Net.Uri? folder;
        try
        {
            folder = Android.Net.Uri.Parse(lastFolder);
        }
        catch
        {
            StatusLabel.Text = LocalText.T("上次資料夾記錄無效，請重新選擇。");
            return;
        }
        if (folder is null)
        {
            StatusLabel.Text = LocalText.T("上次資料夾記錄無效，請重新選擇。");
            return;
        }
        await LoadFolderAsync(() => LoadAndroidFolderAsync(folder, restoreSavedPlaylist: true));
#elif WINDOWS
        await LoadFolderAsync(() => LoadWindowsFolderAsync(lastFolder, restoreSavedPlaylist: true));
#endif
    }

    private async void OnRescanFolderClicked(object? sender, EventArgs e)
    {
        var lastFolder = Preferences.Default.Get(LastFolderPreferenceKey, string.Empty);
        if (string.IsNullOrWhiteSpace(lastFolder))
        {
            StatusLabel.Text = LocalText.T("請先選擇音樂資料夾。");
            return;
        }
#if ANDROID
        Android.Net.Uri? folder;
        try
        {
            folder = Android.Net.Uri.Parse(lastFolder);
        }
        catch
        {
            StatusLabel.Text = LocalText.T("上次資料夾記錄無效，請重新選擇。");
            return;
        }
        if (folder is null)
        {
            StatusLabel.Text = LocalText.T("上次資料夾記錄無效，請重新選擇。");
            return;
        }
        if (!AndroidFolderPicker.HasPersistedAccess(folder))
        {
            StatusLabel.Text = LocalText.T("Android 已沒有此資料夾的持續授權，請按「選擇資料夾」重新選一次。");
            return;
        }
        await LoadFolderAsync(() => LoadAndroidFolderAsync(folder));
#elif WINDOWS
        if (!Directory.Exists(lastFolder))
        {
            StatusLabel.Text = LocalText.T("上次資料夾已不存在，請重新選擇。");
            RescanFolderButton.IsEnabled = false;
            return;
        }
        await LoadFolderAsync(() => LoadWindowsFolderAsync(lastFolder));
#endif
    }

    private async Task LoadFolderAsync(Func<Task> load)
    {
        ChooseFolderButton.IsEnabled = false;
        RescanFolderButton.IsEnabled = false;
        SearchFolderLyricsButton.IsEnabled = false;
#if WINDOWS
        TrackSearchBar.Text = string.Empty;
        TrackListView.SelectedItem = null;
#endif
#if ANDROID
        _androidPlayerPage?.ClearTrackSearch();
        _androidWorkspaceSelection.Select(null);
#endif
        Results.Clear();
        WorkProgress.Progress = 0;
        WorkProgress.IsVisible = true;
        StatusLabel.Text = LocalText.T("載入歌單或掃描音樂資料夾…");
        try
        {
            await load();
            WorkProgress.Progress = 1;
        }
        catch (Exception ex)
        {
            StatusLabel.Text = LocalText.F("載入失敗：{0}", ex.Message);
        }
        finally
        {
            ChooseFolderButton.IsEnabled = true;
            RescanFolderButton.IsEnabled = Preferences.Default.ContainsKey(LastFolderPreferenceKey);
            SearchFolderLyricsButton.IsEnabled = Results.Any(track => !track.HasLyrics);
        }
    }

#if ANDROID
    private async Task LoadAndroidFolderAsync(Android.Net.Uri folder, bool restoreSavedPlaylist = false)
    {
        _androidMusicFolderService ??= new AndroidMusicFolderService();
        if (restoreSavedPlaylist)
        {
            var playlist = await SavedPlaylistStore.LoadAsync(folder.ToString() ?? string.Empty);
            if (playlist is { Tracks.Count: > 0 })
                await _androidMusicFolderService.RestorePlaylistAsync(folder, playlist, CreateProgress(), CancellationToken.None);
            _androidWorkspaceSelection.Select(null);
            if (Results.Count > 0)
                StatusLabel.Text = LocalText.F("已載入上次歌單，共 {0} 首；未重新掃描音樂資料夾。", Results.Count);
            else
                StatusLabel.Text = LocalText.T("找不到上次儲存的歌單，按「重新掃描」建立清單。");
            if (!AndroidFolderPicker.HasPersistedAccess(folder))
                StatusLabel.Text += LocalText.T(" 資料夾授權已失效，重新選擇資料夾後才能播放或更新。");
            return;
        }

        await _androidMusicFolderService.ProcessAsync(folder, CreateProgress(), CancellationToken.None);
        var playlistSaved = await _androidMusicFolderService.SavePlaylistAsync(folder);
        StatusLabel.Text = Results.Count == 0 ? LocalText.T("找不到支援的音樂檔。") : LocalText.F("已載入 {0} 首歌曲。", Results.Count);
        if (!playlistSaved)
            StatusLabel.Text += LocalText.T(" 歌單未能儲存。");
        _androidWorkspaceSelection.Select(Results.FirstOrDefault());
    }

    private async Task ShowAndroidLyricsPageAsync()
    {
        if (_androidMusicFolderService is not null)
            await Navigation.PushAsync(new AndroidLyricsPage(_androidMusicFolderService, Results, _androidWorkspaceSelection));
    }

    private async Task ShowAndroidPlaybackPageAsync()
    {
        if (_androidMusicFolderService is not null)
            await Navigation.PushAsync(new AndroidLyricsPage(_androidMusicFolderService, Results, _androidWorkspaceSelection, playbackOnly: true));
    }

    private async Task ShowAndroidArtworkPageAsync()
    {
        try
        {
            if (_androidMusicFolderService is not null && _androidWorkspaceSelection.Selected is { } track &&
                _androidMusicFolderService.GetManualAlignmentRequest(track) is { } request)
                await Navigation.PushAsync(new CoverArtworkPage(Results, _androidMusicFolderService, request));
        }
        catch (Exception error)
        {
            StatusLabel.Text = LocalText.F("無法開啟封面處理：{0}", error.Message);
        }
    }
#elif WINDOWS
    private async Task LoadWindowsFolderAsync(string folder, bool restoreSavedPlaylist = false)
    {
        _windowsMusicFolderService = new WindowsMusicFolderService();
        if (restoreSavedPlaylist)
        {
            var playlist = await SavedPlaylistStore.LoadAsync(folder);
            if (playlist is { Tracks.Count: > 0 })
                await _windowsMusicFolderService.RestorePlaylistAsync(playlist, CreateProgress(), CancellationToken.None);
            TrackListView.SelectedItem = null;
            StatusLabel.Text = Results.Count > 0
                ? LocalText.F("已載入上次歌單，共 {0} 首；未重新掃描音樂資料夾。", Results.Count)
                : LocalText.T("找不到上次儲存的歌單，按「重新掃描」建立清單。");
            if (!Directory.Exists(folder))
                StatusLabel.Text += LocalText.T(" 原音樂資料夾目前無法存取；歌單仍可查看。");
            return;
        }

        await _windowsMusicFolderService.ProcessAsync(folder, CreateProgress(), CancellationToken.None);
        var playlistSaved = await _windowsMusicFolderService.SavePlaylistAsync(folder);
        StatusLabel.Text = Results.Count == 0
            ? LocalText.T("找不到支援的音樂檔。")
            : LocalText.F("已載入 {0} 首歌曲，點選清單即可播放並查看歌詞。", Results.Count);
        if (!playlistSaved)
            StatusLabel.Text += LocalText.T(" 歌單未能儲存。");
        if (Results.Count > 0)
            TrackListView.SelectedItem = Results[0];
    }
#endif

    private void OnTrackListSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
#if WINDOWS
        if (_updatingTrackFilter) return;
#endif
        OnTrackSelectionChanged(sender, EventArgs.Empty);
    }

#if WINDOWS
    private void OnWindowsTracksChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var track in _observedWindowsTracks)
                track.PropertyChanged -= OnWindowsTrackPropertyChanged;
            _observedWindowsTracks.Clear();
        }
        else
        {
            if (e.OldItems is not null)
                foreach (TrackResult track in e.OldItems)
                    if (_observedWindowsTracks.Remove(track))
                        track.PropertyChanged -= OnWindowsTrackPropertyChanged;
            if (e.NewItems is not null)
                foreach (TrackResult track in e.NewItems)
                    if (_observedWindowsTracks.Add(track))
                        track.PropertyChanged += OnWindowsTrackPropertyChanged;
        }
        QueueWindowsTrackFilterRefresh();
    }

    private void OnWindowsTrackPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TrackResult.HasLrc) or nameof(TrackResult.DisplayTitle))
            QueueWindowsTrackFilterRefresh();
    }

    private void QueueWindowsTrackFilterRefresh()
    {
        if (_trackFilterRefreshQueued || (_windowsLyricsFilter == WindowsLyricsFilter.All && string.IsNullOrWhiteSpace(TrackSearchBar.Text))) return;
        _trackFilterRefreshQueued = true;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(200), () =>
        {
            _trackFilterRefreshQueued = false;
            RefreshWindowsTrackFilter();
        });
    }

    private void RefreshWindowsTrackFilter()
    {
        var query = TrackSearchBar.Text?.Trim();
        IEnumerable<TrackResult> filtered = _windowsLyricsFilter == WindowsLyricsFilter.All && string.IsNullOrEmpty(query)
            ? Results
            : Results.Where(track => MatchesWindowsLyricsFilter(track) &&
                (string.IsNullOrEmpty(query) || MatchesTrackSearch(track, query))).ToArray();
        _updatingTrackFilter = true;
        try
        {
            TrackListView.ItemsSource = filtered;
            TrackListView.SelectedItem = _selectedTrack is not null && filtered.Contains(_selectedTrack) ? _selectedTrack : null;
        }
        finally
        {
            _updatingTrackFilter = false;
        }
    }

    private void SetWindowsLyricsFilter(WindowsLyricsFilter filter)
    {
        _windowsLyricsFilter = filter;
        AllTracksFilterButton.Text = filter == WindowsLyricsFilter.All ? LocalText.T("✓ 全部") : LocalText.T("全部");
        TracksWithLrcFilterButton.Text = filter == WindowsLyricsFilter.HasLrc ? LocalText.T("✓ 有 LRC") : LocalText.T("有 LRC");
        TracksWithoutLrcFilterButton.Text = filter == WindowsLyricsFilter.NoLrc ? LocalText.T("✓ 無 LRC") : LocalText.T("無 LRC");
        UpdateWindowsLyricsFilterAppearance();
        RefreshWindowsTrackFilter();
    }

    private void UpdateWindowsLyricsFilterAppearance()
    {
        StyleWindowsLyricsFilterButton(AllTracksFilterButton, _windowsLyricsFilter == WindowsLyricsFilter.All);
        StyleWindowsLyricsFilterButton(TracksWithLrcFilterButton, _windowsLyricsFilter == WindowsLyricsFilter.HasLrc);
        StyleWindowsLyricsFilterButton(TracksWithoutLrcFilterButton, _windowsLyricsFilter == WindowsLyricsFilter.NoLrc);
    }

    private static void StyleWindowsLyricsFilterButton(Button button, bool selected)
    {
        button.SetDynamicResource(VisualElement.BackgroundColorProperty,
            selected ? ThemePalette.Accent : ThemePalette.ActionSurface);
        button.SetDynamicResource(Button.TextColorProperty,
            selected ? ThemePalette.AccentText : ThemePalette.ActionText);
    }

    private bool MatchesWindowsLyricsFilter(TrackResult track) => _windowsLyricsFilter switch
    {
        WindowsLyricsFilter.HasLrc => track.HasLrc,
        WindowsLyricsFilter.NoLrc => !track.HasLrc,
        _ => true
    };

    private static bool MatchesTrackSearch(TrackResult track, string query) =>
        track.DisplayTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        track.FolderPath.Contains(query, StringComparison.OrdinalIgnoreCase);
#endif

    private void OnTrackSelectionChanged(object? sender, EventArgs e)
    {
#if WINDOWS
        _selectedTrack = TrackListView.SelectedItem as TrackResult;
        if (_selectedTrack is null)
        {
            _lyricLines.Clear();
            PlayerTrackLabel.Text = LocalText.T("選擇歌曲後播放");
            SelectedTrackLabel.Text = LocalText.T("選擇歌曲後顯示歌詞");
            CurrentLyricLabel.Text = LocalText.T("目前歌詞會顯示在這裡");
            SearchStatusLabel.Text = LocalText.T("選擇歌曲後可查看或校正歌詞");
            PlayButton.IsEnabled = false;
            AlignmentPlayButton.IsEnabled = false;
            PasteLyricsButton.IsEnabled = false;
            SaveLrcButton.IsEnabled = false;
            EditMetadataButton.IsEnabled = false;
            CoverArtworkButton.IsEnabled = false;
            UpdateAlignmentCount();
            return;
        }
        LoadSelectedTrack(_selectedTrack);
#endif
    }

#if WINDOWS
    private void LoadSelectedTrack(TrackResult track)
    {
        if (_windowsMusicFolderService?.GetManualAlignmentRequest(track) is not { } request)
            return;
        _selectedTrack = track;
        _usesApePlayback = false;
        _apePlayback?.Pause();
        PlayerTrackLabel.Text = SelectedTrackLabel.Text = track.DisplayTitle;
        track.Album = request.Album;
        EditMetadataButton.IsEnabled = true;
        CoverArtworkButton.IsEnabled = true;
                    SearchStatusLabel.Text = LocalText.Status(track.Status);
        PasteLyricsButton.IsEnabled = true;
        _prepared = false;
        PlayButton.IsEnabled = false;
        AlignmentPlayButton.IsEnabled = false;
        LoadRequestLyrics(request.Lyrics, request.DurationSeconds);
        _ = LoadWindowsAudioAsync(request.AudioPath);
    }

    private async Task LoadWindowsAudioAsync(string path)
    {
        try
        {
            if (Path.GetExtension(path).Equals(".ape", StringComparison.OrdinalIgnoreCase))
            {
                _player.Pause();
                (_apePlayback ??= CreateApePlayback()).Load(File.OpenRead(path));
                _usesApePlayback = true;
                _prepared = true;
                PlayButton.IsEnabled = true;
                AlignmentPlayButton.IsEnabled = true;
                UpdateInlinePlayButtonText();
                PositionLabel.Text = LocalText.T("已載入 APE，按播放開始");
                return;
            }
            var file = await StorageFile.GetFileFromPathAsync(path);
            _player.Source = MediaSource.CreateFromStorageFile(file);
            PositionLabel.Text = LocalText.T("正在準備歌曲…");
        }
        catch (Exception ex)
        {
            SearchStatusLabel.Text = LocalText.F("無法開啟音訊：{0}", ex.Message);
        }
    }

    private void OnMediaOpened(MediaPlayer sender, object args) => MainThread.BeginInvokeOnMainThread(() =>
    {
        _prepared = true;
        PlayButton.IsEnabled = true;
        AlignmentPlayButton.IsEnabled = true;
        SeekSlider.Maximum = Math.Max(1, sender.PlaybackSession.NaturalDuration.TotalMilliseconds);
        if (_lyricLines.Count > 0)
        {
            var durationMilliseconds = (int)sender.PlaybackSession.NaturalDuration.TotalMilliseconds;
            for (var index = 0; index < _lyricLines.Count; index++)
                if (!_lyricLines[index].HasTime)
                    _lyricLines[index].SetEstimatedTime(durationMilliseconds * index / _lyricLines.Count);
        }
        UpdateAlignmentCount();
        UpdatePlaybackPosition();
    });

    private void OnMediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args) => MainThread.BeginInvokeOnMainThread(() =>
    {
        SearchStatusLabel.Text = LocalText.F("無法播放此音訊格式：{0}", args.ErrorMessage);
        PlayButton.IsEnabled = false;
        AlignmentPlayButton.IsEnabled = false;
    });

    private void OnMediaEnded(MediaPlayer sender, object args) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (_usesApePlayback)
            return;
        sender.PlaybackSession.Position = TimeSpan.Zero;
        SeekSlider.Value = 0;
        UpdateInlinePlayButtonText();
        UpdatePlaybackPosition();
    });

    private void OnInlinePlayClicked(object? sender, EventArgs e) => TogglePlayback();

    private async void OnPlayClicked(object? sender, EventArgs e)
    {
        if (_selectedTrack is null)
            return;
        var request = _windowsMusicFolderService?.GetManualAlignmentRequest(_selectedTrack);
        if (request is null)
            return;
        _player.Pause();
        _apePlayback?.Pause();
        FullPlayerPage? page = null;
        page = new FullPlayerPage(_selectedTrack, _lyricLines, request.AudioPath,
            delta => ChangePlaybackTrack(delta, page!), Results.Count > 1);
        await Navigation.PushAsync(page);
    }

    private void ChangePlaybackTrack(int delta, FullPlayerPage playbackPage)
    {
        if (_selectedTrack is null || Results.Count < 2)
            return;
        var index = Results.IndexOf(_selectedTrack);
        if (index < 0)
            return;
        var track = Results[(index + delta + Results.Count) % Results.Count];
        _updatingTrackFilter = true;
        try
        {
            var visibleTracks = TrackListView.ItemsSource as IEnumerable<TrackResult>;
            TrackListView.SelectedItem = visibleTracks?.Contains(track) == true ? track : null;
        }
        finally
        {
            _updatingTrackFilter = false;
        }
        LoadSelectedTrack(track);
        if (_windowsMusicFolderService?.GetManualAlignmentRequest(track) is { } request)
            playbackPage.LoadTrack(track, request.AudioPath);
    }

    private void TogglePlayback()
    {
        if (!_prepared)
            return;
        if (_usesApePlayback && _apePlayback is not null)
        {
            if (_apePlayback.IsPlaying)
            {
                _apePlayback.Pause();
            }
            else
            {
                if (_apePlayback.Length > 0 && _apePlayback.Time >= _apePlayback.Length)
                    _apePlayback.Seek(0);
                _apePlayback.Play();
            }
            UpdateInlinePlayButtonText();
            return;
        }
        if (_player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            _player.Pause();
        }
        else
        {
            var session = _player.PlaybackSession;
            if (session.NaturalDuration > TimeSpan.Zero && session.Position >= session.NaturalDuration)
                session.Position = TimeSpan.Zero;
            _player.Play();
        }
        UpdateInlinePlayButtonText();
    }

    private void UpdateInlinePlayButtonText()
    {
        var isPlaying = _prepared && (_usesApePlayback
            ? _apePlayback?.IsPlaying == true
            : _player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing);
        AlignmentPlayButton.Text = isPlaying ? LocalText.T("暫停") : LocalText.T("播放");
    }

    private void OnSeekStarted(object? sender, EventArgs e) => _seeking = true;
    private void OnSeekCompleted(object? sender, EventArgs e)
    {
        if (_prepared)
        {
            if (_usesApePlayback)
                _apePlayback?.Seek((long)SeekSlider.Value);
            else
                _player.PlaybackSession.Position = TimeSpan.FromMilliseconds(SeekSlider.Value);
        }
        _seeking = false;
    }

    private void UpdatePlaybackPosition()
    {
        UpdateInlinePlayButtonText();
        if (_usesApePlayback && _apePlayback is not null)
        {
            var apeCurrent = TimeSpan.FromMilliseconds(Math.Max(0, _apePlayback.Time));
            var apeDuration = TimeSpan.FromMilliseconds(Math.Max(0, _apePlayback.Length));
            SeekSlider.Maximum = Math.Max(1, apeDuration.TotalMilliseconds);
            SeekSlider.Value = Math.Clamp(apeCurrent.TotalMilliseconds, 0, SeekSlider.Maximum);
            PositionLabel.Text = $"{FormatClock(apeCurrent)} / {FormatClock(apeDuration)}";
            UpdateApeLyrics(apeCurrent, apeDuration);
            return;
        }
        var session = _player.PlaybackSession;
        var current = session.Position;
        var duration = session.NaturalDuration;
        SeekSlider.Value = Math.Clamp(current.TotalMilliseconds, 0, SeekSlider.Maximum);
        PositionLabel.Text = $"{FormatClock(current)} / {FormatClock(duration)}";
        if (_lyricLines.Count > 0)
        {
            var currentLine = _lyricLines.LastOrDefault(line => line.TimeMilliseconds <= current.TotalMilliseconds);
            if (currentLine is not null)
                CurrentLyricLabel.Text = currentLine.Text;
            return;
        }
        var request = _selectedTrack is null ? null : _windowsMusicFolderService?.GetManualAlignmentRequest(_selectedTrack);
        var lines = request?.Lyrics.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        var timed = lines.Select(ParseTimedLine).Where(line => line.HasValue).Select(line => line!.Value).ToList();
        if (timed.Count > 0)
        {
            var currentLine = timed.LastOrDefault(line => line.Time <= current.TotalMilliseconds);
            CurrentLyricLabel.Text = currentLine.Time <= current.TotalMilliseconds ? currentLine.Text : "";
        }
        else if (lines.Length > 0)
        {
            var index = Math.Min(lines.Length - 1, (int)(current.TotalMilliseconds / Math.Max(1, duration.TotalMilliseconds) * lines.Length));
            CurrentLyricLabel.Text = lines[index];
        }
    }

    private void UpdateApeLyrics(TimeSpan current, TimeSpan duration)
    {
        if (_lyricLines.Count > 0)
        {
            if (duration > TimeSpan.Zero)
                for (var index = 0; index < _lyricLines.Count; index++)
                    if (!_lyricLines[index].HasTime)
                        _lyricLines[index].SetEstimatedTime((int)(duration.TotalMilliseconds * index / _lyricLines.Count));
            var currentLine = _lyricLines.LastOrDefault(line => line.TimeMilliseconds <= current.TotalMilliseconds);
            if (currentLine is not null)
                CurrentLyricLabel.Text = currentLine.Text;
            return;
        }

        var request = _selectedTrack is null ? null : _windowsMusicFolderService?.GetManualAlignmentRequest(_selectedTrack);
        var lines = request?.Lyrics.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        var timed = lines.Select(ParseTimedLine).Where(line => line.HasValue).Select(line => line!.Value).ToList();
        if (timed.Count > 0)
        {
            var currentLine = timed.LastOrDefault(line => line.Time <= current.TotalMilliseconds);
            CurrentLyricLabel.Text = currentLine.Time <= current.TotalMilliseconds ? currentLine.Text : "";
        }
        else if (lines.Length > 0 && duration > TimeSpan.Zero)
        {
            var index = Math.Min(lines.Length - 1, (int)(current.TotalMilliseconds / duration.TotalMilliseconds * lines.Length));
            CurrentLyricLabel.Text = lines[index];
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
            SeekSlider.Value = 0;
            UpdateInlinePlayButtonText();
            UpdatePlaybackPosition();
        });
        player.Failed += () => MainThread.BeginInvokeOnMainThread(() =>
        {
            _prepared = false;
            PlayButton.IsEnabled = false;
            AlignmentPlayButton.IsEnabled = false;
            SearchStatusLabel.Text = LocalText.T("APE 解碼失敗。");
        });
        return player;
    }

    private static string FormatClock(TimeSpan time) => $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
#elif ANDROID
    private void OnPlayClicked(object? sender, EventArgs e) { }
    private void OnInlinePlayClicked(object? sender, EventArgs e) { }
    private void TogglePlayback() { }
    private void OnSeekStarted(object? sender, EventArgs e) { }
    private void OnSeekCompleted(object? sender, EventArgs e) { }
#endif

    private static (double Time, string Text)? ParseTimedLine(string line)
    {
        var match = Regex.Match(line, @"^\[(\d+):(\d{2})(?:\.(\d{1,3}))?\](.*)$");
        if (!match.Success)
            return null;
        var fraction = match.Groups[3].Value.PadRight(3, '0');
        var milliseconds = int.TryParse(fraction, out var parsed) ? parsed : 0;
        return ((int.Parse(match.Groups[1].Value) * 60 + int.Parse(match.Groups[2].Value)) * 1000 + milliseconds,
            match.Groups[4].Value);
    }

    private async void OnSearchFolderLyricsClicked(object? sender, EventArgs e)
    {
#if WINDOWS
        if (_windowsMusicFolderService is null)
            return;
        var pending = Results.Where(track => !track.HasLyrics).ToArray();
        if (pending.Length == 0)
        {
            StatusLabel.Text = LocalText.T("清單中的歌曲都已有歌詞。");
            return;
        }

        SearchFolderLyricsButton.IsEnabled = false;
        ChooseFolderButton.IsEnabled = false;
        RescanFolderButton.IsEnabled = false;
        WorkProgress.IsVisible = true;
        WorkProgress.Progress = 0;
        var found = 0;
        var failed = 0;
        for (var index = 0; index < pending.Length; index++)
        {
            var track = pending[index];
            StatusLabel.Text = LocalText.F("搜尋歌詞：{0}/{1}　{2}", index + 1, pending.Length, track.Title);
            try
            {
                var request = await _windowsMusicFolderService.SearchLyricsAsync(track, CancellationToken.None);
                if (track.HasLyrics) found++;
                if (ReferenceEquals(track, _selectedTrack))
                {
                    SearchStatusLabel.Text = LocalText.Status(track.Status);
                    if (_lyricLines.Count == 0 && !string.IsNullOrWhiteSpace(request?.Lyrics))
                        LoadRequestLyrics(request.Lyrics, request.DurationSeconds);
                }
            }
            catch (Exception ex)
            {
                failed++;
                track.Status = $"搜尋失敗：{ex.Message}";
                if (ReferenceEquals(track, _selectedTrack))
                    SearchStatusLabel.Text = LocalText.Status(track.Status);
            }
            WorkProgress.Progress = (double)(index + 1) / pending.Length;
        }

        StatusLabel.Text = LocalText.F("搜尋完成：找到 {0} 首，未找到 {1} 首，失敗 {2} 首。", found, pending.Length - found - failed, failed);
        var lastFolder = Preferences.Default.Get(LastFolderPreferenceKey, string.Empty);
        if (!await _windowsMusicFolderService.SavePlaylistAsync(lastFolder))
            StatusLabel.Text += LocalText.T(" 歌單未能儲存。");
        ChooseFolderButton.IsEnabled = true;
        RescanFolderButton.IsEnabled = Preferences.Default.ContainsKey(LastFolderPreferenceKey);
        SearchFolderLyricsButton.IsEnabled = Results.Any(track => !track.HasLyrics);
#else
        await Task.CompletedTask;
#endif
    }

    private void LoadRequestLyrics(string lyrics, double durationSeconds, bool averagePlainLyrics = true)
    {
        _lyricLines.Clear();
        var entries = SplitLyricsLines(lyrics)
            .Where(line => !Regex.IsMatch(line, @"^\[(?:ti|ar|al|by|offset|re|ve):.*\]$", RegexOptions.IgnoreCase))
            .ToArray();
        var parsed = entries.Select(ParseTimedLine).Where(line => line.HasValue).Select(line => line!.Value).ToArray();
        if (parsed.Length > 0)
        {
            foreach (var entry in parsed)
            {
                var line = new ManualAlignmentPage.LyricLine(entry.Text, (int)entry.Time);
                line.SetExistingTime((int)entry.Time);
                _lyricLines.Add(line);
            }
        }
        else
        {
            var milliseconds = averagePlainLyrics && durationSeconds > 0 ? (int)(durationSeconds * 1000)
#if WINDOWS
                : averagePlainLyrics && _prepared ? (int)_player.PlaybackSession.NaturalDuration.TotalMilliseconds : 0;
#else
                : 0;
#endif
            for (var index = 0; index < entries.Length; index++)
                _lyricLines.Add(new ManualAlignmentPage.LyricLine(entries[index], milliseconds > 0 ? milliseconds * index / entries.Length : null));
        }
        UpdateAlignmentCount();
    }

    private async void OnApplyLyricsClicked(object? sender, EventArgs e)
    {
#if WINDOWS
        var selectedTrack = _selectedTrack;
        var service = _windowsMusicFolderService;
        if (selectedTrack is null || service is null || service.GetManualAlignmentRequest(selectedTrack) is not { } request)
        {
            SearchStatusLabel.Text = LocalText.T("請先選擇歌曲。");
            return;
        }
        if (_player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            _player.Pause();
            UpdateInlinePlayButtonText();
        }
        var page = new ManualAlignmentPage(request);
        page.LyricsDraftSaving = async lyrics =>
        {
            service.UpdateLyricsDraft(selectedTrack, lyrics);
            return await service.SavePlaylistAsync(Preferences.Default.Get(LastFolderPreferenceKey, string.Empty));
        };
        page.LyricsApplied = async (lyrics, averagePlainLyrics) =>
        {
            service.UpdateLyricsDraft(selectedTrack, lyrics);
            LoadRequestLyrics(lyrics, request.DurationSeconds, averagePlainLyrics);
            selectedTrack.HasLyrics = true;
            selectedTrack.Status = "已載入歌詞，尚未儲存 LRC";
            SearchStatusLabel.Text = LocalText.Status(selectedTrack.Status);
            SearchFolderLyricsButton.IsEnabled = Results.Any(track => !track.HasLyrics);
            var lastFolder = Preferences.Default.Get(LastFolderPreferenceKey, string.Empty);
            if (!await service.SavePlaylistAsync(lastFolder))
                SearchStatusLabel.Text = LocalText.T("歌詞已套用，但歌單未能儲存。");
        };
        await Navigation.PushAsync(page);
#else
        await Task.CompletedTask;
#endif
    }

    private void OnStampLineClicked(object? sender, EventArgs e)
    {
#if WINDOWS
        if (!_prepared || sender is not Button { CommandParameter: ManualAlignmentPage.LyricLine line })
            return;
        var position = _usesApePlayback && _apePlayback is not null
            ? _apePlayback.Time
            : _player.PlaybackSession.Position.TotalMilliseconds;
        line.SetTime((int)position);
        UpdateAlignmentCount();
#endif
    }

    private void OnEarlierLrcClicked(object? sender, EventArgs e) => AdjustLrcTimes(-500);

    private void OnLaterLrcClicked(object? sender, EventArgs e) => AdjustLrcTimes(500);

    private void AdjustLrcTimes(int offsetMilliseconds)
    {
        if (_lyricLines.Count == 0 || _lyricLines.Any(line => !line.HasTime))
            return;
        foreach (var line in _lyricLines)
            line.AdjustTime(offsetMilliseconds);
        UpdateAlignmentCount();
#if WINDOWS
        SearchStatusLabel.Text = offsetMilliseconds < 0
            ? LocalText.T("全曲歌詞已提前 0.5 秒，請儲存 LRC。")
            : LocalText.T("全曲歌詞已延後 0.5 秒，請儲存 LRC。");
#endif
    }

    private async void OnSaveLrcClicked(object? sender, EventArgs e) => _ = await SaveSelectedLrcAsync();

    private async Task<bool> SaveSelectedLrcAsync()
    {
#if WINDOWS
        if (_selectedTrack is null || _windowsMusicFolderService?.GetManualAlignmentRequest(_selectedTrack) is not { } request ||
            _lyricLines.Count == 0 || _lyricLines.Any(line => !line.HasTime))
            return false;
        SaveLrcButton.IsEnabled = false;
        try
        {
            var body = string.Join(Environment.NewLine, _lyricLines.Select(line =>
                $"[{FormatLrcTime(line.TimeMilliseconds)}]{line.Text}"));
            var lrc = LyricsFileFormatter.AddMetadata(body, _selectedTrack, request.Album);
            await _windowsMusicFolderService.SaveManualLrcAsync(request, lrc, CancellationToken.None, overwrite: true);
            _selectedTrack.Status = "已儲存 LRC，可繼續校正";
            var lastFolder = Preferences.Default.Get(LastFolderPreferenceKey, string.Empty);
            await _windowsMusicFolderService.SavePlaylistAsync(lastFolder);
            SearchStatusLabel.Text = LocalText.Status(_selectedTrack.Status);
            UpdateAlignmentCount();
            return true;
        }
        catch (Exception ex)
        {
            SearchStatusLabel.Text = LocalText.F("儲存失敗：{0}", ex.Message);
            SaveLrcButton.IsEnabled = true;
            return false;
        }
#else
        return await Task.FromResult(false);
#endif
    }

    private void UpdateAlignmentCount()
    {
        var timed = _lyricLines.Count(line => line.HasTime);
        AlignmentCountLabel.Text = LocalText.F("已有時間 {0}/{1} 行", timed, _lyricLines.Count);
        SaveLrcButton.IsEnabled = _lyricLines.Count > 0 && timed == _lyricLines.Count;
        EarlierLrcButton.IsEnabled = LaterLrcButton.IsEnabled = SaveLrcButton.IsEnabled;
    }

    private static string FormatLrcTime(int milliseconds) =>
        $"{milliseconds / 60000:00}:{milliseconds / 1000 % 60:00}.{milliseconds % 1000 / 10:00}";

    private static string[] SplitLyricsLines(string? lyrics) =>
        (lyrics ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private IProgress<(TrackResult Result, int Completed, int Total)> CreateProgress() =>
        new Progress<(TrackResult Result, int Completed, int Total)>(update =>
        {
            if (!Results.Contains(update.Result))
                Results.Add(update.Result);
            StatusLabel.Text = LocalText.F("載入歌曲：{0}/{1}", update.Completed, update.Total);
            WorkProgress.Progress = update.Total == 0 ? 0 : (double)update.Completed / update.Total;
        });
}
