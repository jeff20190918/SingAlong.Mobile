#if WINDOWS
using System.Collections.ObjectModel;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage;
using SingAlong.Mobile.Models;
using SingAlong.Mobile.Services;

namespace SingAlong.Mobile;

internal sealed class FullPlayerPage : ContentPage
{
    private readonly ObservableCollection<ManualAlignmentPage.LyricLine> _lines;
    private readonly Action<int> _changeTrack;
    private string _audioPath = string.Empty;
    private readonly MediaPlayer _player = new();
    private ApePlayback? _apePlayback;
    private bool _usesApePlayback;
    private bool _ready;
    private double _duration;
    private int _loadGeneration;
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1 };
    private readonly Button _previous = new() { Text = LocalText.T("上一首") };
    private readonly Button _play = new() { Text = LocalText.T("播放") };
    private readonly Button _next = new() { Text = LocalText.T("下一首") };
    private readonly Grid _layout = new();
    private readonly Grid _playbackLayout;
    private readonly VerticalStackLayout _playerColumn = new() { Spacing = 12, HorizontalOptions = LayoutOptions.Fill };
    private readonly Border _lyricsPanel = new();
    private readonly Border _playbackPanel;
    private readonly Border _coverFrame;
    private readonly Grid _artworkActions;
    private readonly ScrollView _lyricsScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Always };
    private readonly VerticalStackLayout _lyrics = new() { Spacing = 8, Padding = new Thickness(12, 8) };
    private readonly Label _title = new() { FontSize = 32, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.TailTruncation, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Label _artist = new() { FontSize = 19, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Label _position = new() { Text = "00:00 / 00:00", FontSize = 14, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Label _artworkMark = new() { Text = "♫", FontSize = 88, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
    private readonly Image _artworkImage = new()
    {
        Aspect = Aspect.AspectFit,
        WidthRequest = 220,
        HeightRequest = 220,
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Center,
        IsVisible = false
    };
    private TrackResult _currentTrack;
    private readonly List<Label> _lyricLabels = [];
    private readonly List<string?> _lyricColorResources = [];
    private readonly IDispatcherTimer _timer;
    private bool _isPageVisible;
    private bool _seeking;
    private int _lastCurrentLyricIndex = -2;
    private bool? _sideBySideLayout;

    public FullPlayerPage(TrackResult track, ObservableCollection<ManualAlignmentPage.LyricLine> lines,
        string audioPath, Action<int> changeTrack, bool hasMultipleTracks)
    {
        _lines = lines;
        _currentTrack = track;
        _changeTrack = changeTrack;
        Title = LocalText.T("播放");
        ThemePalette.Bind(this, VisualElement.BackgroundColorProperty, ThemePalette.PageBackground);
        _previous.BackgroundColor = Colors.Transparent;
        ThemePalette.Bind(_previous, Button.TextColorProperty, ThemePalette.PlayerText);
        ThemePalette.Bind(_play, VisualElement.BackgroundColorProperty, ThemePalette.Gold);
        ThemePalette.Bind(_play, Button.TextColorProperty, ThemePalette.GoldText);
        _next.BackgroundColor = Colors.Transparent;
        ThemePalette.Bind(_next, Button.TextColorProperty, ThemePalette.PlayerText);
        ThemePalette.Bind(_seek, Slider.MinimumTrackColorProperty, ThemePalette.Accent);
        ThemePalette.Bind(_seek, Slider.ThumbColorProperty, ThemePalette.Accent);
        ThemePalette.Bind(_position, Label.TextColorProperty, ThemePalette.PlayerSecondaryText);
        _previous.Text = "|◀";
        _next.Text = "▶|";
        SemanticProperties.SetDescription(_previous, LocalText.T("上一首"));
        SemanticProperties.SetDescription(_next, LocalText.T("下一首"));
        _previous.IsEnabled = _next.IsEnabled = hasMultipleTracks;
        _previous.Clicked += (_, _) => _changeTrack(-1);
        _next.Clicked += (_, _) => _changeTrack(1);
        _play.Clicked += (_, _) =>
        {
            if (!_ready) return;
            if (IsPlaying())
            {
                if (_usesApePlayback) _apePlayback?.Pause();
                else _player.Pause();
            }
            else if (_usesApePlayback)
            {
                if (_apePlayback is { Length: > 0 } ape && ape.Time >= ape.Length) ape.Seek(0);
                _apePlayback?.Play();
            }
            else
            {
                if (_player.PlaybackSession.NaturalDuration > TimeSpan.Zero &&
                    _player.PlaybackSession.Position >= _player.PlaybackSession.NaturalDuration)
                    _player.PlaybackSession.Position = TimeSpan.Zero;
                _player.Play();
            }
            RefreshPlayback();
        };
        _seek.DragStarted += (_, _) => _seeking = true;
        _seek.DragCompleted += (_, _) =>
        {
            if (_ready)
            {
                if (_usesApePlayback) _apePlayback?.Seek((long)_seek.Value);
                else _player.PlaybackSession.Position = TimeSpan.FromMilliseconds(_seek.Value);
            }
            _seeking = false;
        };
        ThemePalette.Bind(_title, Label.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_artist, Label.TextColorProperty, ThemePalette.SecondaryText);
        var header = new VerticalStackLayout { Spacing = 3, HorizontalOptions = LayoutOptions.Center, Children = { _title, _artist } };
        ThemePalette.Bind(_artworkMark, Label.TextColorProperty, ThemePalette.Gold);
        _coverFrame = new Border
        {
            WidthRequest = 220,
            HeightRequest = 220,
            HorizontalOptions = LayoutOptions.Center,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Content = new Grid { Children = { _artworkMark, _artworkImage } }
        };
        ThemePalette.Bind(_coverFrame, VisualElement.BackgroundColorProperty, ThemePalette.PlayerSurface);
        ThemePalette.Bind(_coverFrame, Border.StrokeProperty, ThemePalette.BorderBrush);
        var importArtwork = CreateArtworkButton(LocalText.T("載入圖片"), async (_, _) => await ImportArtworkAsync());
        var pasteArtwork = CreateArtworkButton(LocalText.T("貼上圖片"), async (_, _) => await PasteArtworkAsync());
        var searchArtwork = CreateArtworkButton(LocalText.T("搜尋封面"), async (_, _) =>
        {
            await SearchHintSession.ShowOnceAsync(this);
            await ArtworkStore.SearchOnlineAsync(_currentTrack);
        });
        _artworkActions = new Grid
        {
            WidthRequest = 340,
            HorizontalOptions = LayoutOptions.Center,
            ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 8,
            Children = { searchArtwork, pasteArtwork, importArtwork }
        };
        Grid.SetColumn(pasteArtwork, 1);
        Grid.SetColumn(importArtwork, 2);

        _playbackLayout = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
            RowDefinitions = new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto) },
            HorizontalOptions = LayoutOptions.Center,
            RowSpacing = 6,
            ColumnSpacing = 10,
            Children = { _position, _seek, _previous, _play, _next }
        };
        Grid.SetColumnSpan(_position, 3);
        Grid.SetRow(_position, 0);
        Grid.SetColumnSpan(_seek, 3);
        Grid.SetRow(_seek, 1);
        Grid.SetRow(_previous, 2);
        Grid.SetRow(_play, 2);
        Grid.SetColumn(_play, 1);
        Grid.SetRow(_next, 2);
        Grid.SetColumn(_next, 2);
        _play.HeightRequest = 56;
        _play.WidthRequest = 56;
        _play.FontSize = 25;
        _play.FontAttributes = FontAttributes.Bold;
        _play.HorizontalOptions = LayoutOptions.Center;
        _play.CornerRadius = 28;
        _previous.WidthRequest = _next.WidthRequest = 48;
        _previous.HeightRequest = _next.HeightRequest = 44;
        _previous.FontSize = _next.FontSize = 20;
        _previous.FontAttributes = _next.FontAttributes = FontAttributes.Bold;
        _previous.CornerRadius = _next.CornerRadius = 22;
        _playbackPanel = new Border
        {
            Padding = new Thickness(12, 10),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
            Content = _playbackLayout
        };
        ThemePalette.Bind(_playbackPanel, VisualElement.BackgroundColorProperty, ThemePalette.PlayerSurface);
        ThemePalette.Bind(_playbackPanel, Border.StrokeProperty, ThemePalette.BorderBrush);
        _audioPath = audioPath;
        ShowTrack(track);
        _lyricsScroll.Content = _lyrics;
        _lyricsScroll.HorizontalOptions = LayoutOptions.Fill;
        _lyricsPanel.Padding = new Thickness(18, 12);
        _lyricsPanel.Content = _lyricsScroll;
        ThemePalette.Bind(_lyricsPanel, VisualElement.BackgroundColorProperty, ThemePalette.PlayerSurface);
        ThemePalette.Bind(_lyricsPanel, Border.StrokeProperty, ThemePalette.BorderBrush);
        _playerColumn.Children.Add(_coverFrame);
        _playerColumn.Children.Add(_artworkActions);
        _playerColumn.Children.Add(header);
        _playerColumn.Children.Add(_playbackPanel);

        Content = _layout;
        UpdateLayout(Width);

        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(200);
        _timer.IsRepeating = true;
        _timer.Tick += (_, _) => RefreshPlayback();
        _player.MediaOpened += OnMediaOpened;
        _player.MediaEnded += (_, _) => MainThread.BeginInvokeOnMainThread(HandlePlaybackEnded);
        _player.MediaFailed += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            _ready = false;
            RefreshPlayback();
        });
        LoadTrack(track, audioPath);
        RefreshPlayback();
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        UpdateLayout(width);
    }

    private void UpdateLayout(double width)
    {
        var sideBySide = width >= 1100;
        if (_sideBySideLayout == sideBySide) return;
        _sideBySideLayout = sideBySide;

        _layout.ColumnDefinitions.Clear();
        _layout.RowDefinitions.Clear();
        if (sideBySide)
        {
            _layout.Padding = new Thickness(32, 24);
            _layout.ColumnSpacing = 32;
            _layout.RowSpacing = 0;
            _layout.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(0.85, GridUnitType.Star)));
            _layout.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1.15, GridUnitType.Star)));
            _layout.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            _coverFrame.WidthRequest = _coverFrame.HeightRequest = _artworkImage.WidthRequest = _artworkImage.HeightRequest = 300;
            _artworkMark.FontSize = 104;
            _artworkActions.WidthRequest = 420;
            _playbackLayout.WidthRequest = 420;
            _playbackPanel.WidthRequest = 420;
            _playerColumn.VerticalOptions = LayoutOptions.Start;
            Grid.SetColumn(_playerColumn, 0);
            Grid.SetRow(_playerColumn, 0);
            Grid.SetColumn(_lyricsPanel, 1);
            Grid.SetRow(_lyricsPanel, 0);
        }
        else
        {
            _layout.Padding = new Thickness(20, 14);
            _layout.ColumnSpacing = 0;
            _layout.RowSpacing = 16;
            _layout.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            _layout.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            _layout.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            _coverFrame.WidthRequest = _coverFrame.HeightRequest = _artworkImage.WidthRequest = _artworkImage.HeightRequest = 220;
            _artworkMark.FontSize = 88;
            _artworkActions.WidthRequest = 280;
            _playbackLayout.WidthRequest = 280;
            _playbackPanel.WidthRequest = 280;
            _playerColumn.VerticalOptions = LayoutOptions.Start;
            Grid.SetColumn(_playerColumn, 0);
            Grid.SetRow(_playerColumn, 0);
            Grid.SetColumn(_lyricsPanel, 0);
            Grid.SetRow(_lyricsPanel, 1);
        }

        _layout.Children.Clear();
        _layout.Children.Add(_playerColumn);
        _layout.Children.Add(_lyricsPanel);
        for (var index = 0; index < _lyricLabels.Count; index++)
            _lyricLabels[index].FontSize = sideBySide ? 24 : 20;
        _lastCurrentLyricIndex = -2;
        RefreshLyrics(Position());
    }

    public void ShowTrack(TrackResult track)
    {
        _currentTrack = track;
        _title.Text = track.DisplayTitle;
        _artist.Text = string.Join(" · ", new[] { track.Artist, track.Album }.Where(value => !string.IsNullOrWhiteSpace(value)));
        var artwork = ArtworkStore.GetImageSource(_audioPath);
        _artworkImage.Source = artwork;
        _artworkImage.IsVisible = artwork is not null;
        _artworkMark.IsVisible = artwork is null;
        _lyrics.Children.Clear();
        _lyricLabels.Clear();
        _lyricColorResources.Clear();
        if (_lines.Count == 0)
        {
            var empty = new Label { Text = LocalText.T("這首歌尚無歌詞"), FontSize = 22, HorizontalTextAlignment = TextAlignment.Center };
            ThemePalette.Bind(empty, Label.TextColorProperty, ThemePalette.PlayerSecondaryText);
            _lyrics.Children.Add(empty);
        }
        else
        {
            foreach (var line in _lines)
            {
                var lyric = new Label
                {
                    Text = line.Text,
                    FontSize = 20,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center,
                    LineBreakMode = LineBreakMode.WordWrap,
                    Padding = new Thickness(8, 4)
                };
                ThemePalette.Bind(lyric, Label.TextColorProperty, ThemePalette.PlayerText);
                _lyricLabels.Add(lyric);
                _lyricColorResources.Add(ThemePalette.PlayerText);
                _lyrics.Children.Add(lyric);
            }
        }
        _lastCurrentLyricIndex = -2;
        RefreshPlayback();
    }

    private static Button CreateArtworkButton(string text, EventHandler handler)
    {
        var button = new Button { Text = text, FontSize = 15, Padding = new Thickness(14, 8), CornerRadius = 6 };
        ThemePalette.Bind(button, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
        ThemePalette.Bind(button, Button.TextColorProperty, ThemePalette.ActionText);
        button.Clicked += handler;
        return button;
    }

    private async Task ImportArtworkAsync()
    {
        try
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = LocalText.T("選擇歌手或專輯圖片"), FileTypes = FilePickerFileType.Images });
            if (file is null) return;
            await using var stream = await file.OpenReadAsync();
            await ArtworkStore.EmbedImageAsync(_audioPath, stream);
            RefreshArtwork();
        }
        catch (Exception error)
        {
            await DisplayAlert(LocalText.T("載入圖片失敗"), error.Message, LocalText.T("確定"));
        }
    }

    private async Task PasteArtworkAsync()
    {
        try
        {
            await ArtworkStore.ImportFromClipboardAsync(stream => ArtworkStore.EmbedImageAsync(_audioPath, stream));
            RefreshArtwork();
        }
        catch (Exception error)
        {
            await DisplayAlert(LocalText.T("貼上圖片失敗"), error.Message, LocalText.T("確定"));
        }
    }

    private void RefreshArtwork()
    {
        _currentTrack.NotifyArtworkChanged();
        var artwork = ArtworkStore.GetImageSource(_audioPath);
        _artworkImage.Source = artwork;
        _artworkImage.IsVisible = artwork is not null;
        _artworkMark.IsVisible = artwork is null;
    }

    public void LoadTrack(TrackResult track, string audioPath)
    {
        var generation = ++_loadGeneration;
        _audioPath = audioPath;
        _ready = false;
        _duration = 0;
        _usesApePlayback = Path.GetExtension(audioPath).Equals(".ape", StringComparison.OrdinalIgnoreCase);
        _player.Pause();
        _player.Source = null;
        _apePlayback?.Dispose();
        _apePlayback = null;
        _seek.Value = 0;
        _seek.Maximum = 1;
        ShowTrack(track);
        RefreshPlayback();

        if (_usesApePlayback)
        {
            try
            {
                _apePlayback = new ApePlayback();
                _apePlayback.Ended += () => MainThread.BeginInvokeOnMainThread(HandlePlaybackEnded);
                _apePlayback.Load(File.OpenRead(audioPath));
                _ready = true;
                _duration = Math.Max(0, _apePlayback.Length);
                if (_isPageVisible) StartFromBeginning();
                RefreshPlayback();
            }
            catch
            {
                _ready = false;
                RefreshPlayback();
            }
        }
        else
        {
            _ = LoadMediaAsync(audioPath, generation);
        }
    }

    private async Task LoadMediaAsync(string audioPath, int generation)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(audioPath);
            if (generation == _loadGeneration)
                _player.Source = MediaSource.CreateFromStorageFile(file);
        }
        catch
        {
            if (generation == _loadGeneration)
            {
                _ready = false;
                RefreshPlayback();
            }
        }
    }

    private void OnMediaOpened(MediaPlayer sender, object args) => MainThread.BeginInvokeOnMainThread(() =>
    {
        _ready = true;
        _duration = sender.PlaybackSession.NaturalDuration.TotalMilliseconds;
        if (_isPageVisible) StartFromBeginning();
        RefreshPlayback();
    });

    private void StartFromBeginning()
    {
        if (!_ready) return;
        if (_usesApePlayback)
        {
            _apePlayback?.Seek(0);
            _apePlayback?.Play();
        }
        else
        {
            _player.PlaybackSession.Position = TimeSpan.Zero;
            _player.Play();
        }
    }

    private bool IsPlaying() => _usesApePlayback
        ? _apePlayback?.IsPlaying == true
        : _player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;

    private void HandlePlaybackEnded()
    {
        if (!_isPageVisible) return;
        if (_next.IsEnabled)
        {
            _changeTrack(1);
            return;
        }
        if (_usesApePlayback) _apePlayback?.Seek(0);
        else _player.PlaybackSession.Position = TimeSpan.Zero;
        RefreshPlayback();
    }

    private double Position() => _usesApePlayback
        ? Math.Max(0, _apePlayback?.Time ?? 0)
        : Math.Max(0, _player.PlaybackSession.Position.TotalMilliseconds);

    private static string FormatClock(double milliseconds)
    {
        var time = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return $"{(int)time.TotalMinutes:00}:{time.Seconds:00}";
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _isPageVisible = true;
        _lastCurrentLyricIndex = -2;
        if (_ready && !IsPlaying()) StartFromBeginning();
        _timer.Start();
        RefreshPlayback();
    }

    protected override void OnDisappearing()
    {
        _timer.Stop();
        _isPageVisible = false;
        _loadGeneration++;
        _player.Pause();
        _player.Source = null;
        _apePlayback?.Dispose();
        _apePlayback = null;
        _ready = false;
        base.OnDisappearing();
    }

    private void RefreshPlayback()
    {
        if (_usesApePlayback)
            _duration = Math.Max(_duration, _apePlayback?.Length ?? 0);
        var position = Math.Clamp(Position(), 0, Math.Max(1, _duration));
        _position.Text = $"{FormatClock(position)} / {FormatClock(_duration)}";
        var ready = _ready;
        var maximum = Math.Max(1, _duration);
        if (_seek.Maximum != maximum) _seek.Maximum = maximum;
        if (_seek.IsEnabled != ready) _seek.IsEnabled = ready;
        if (!_seeking && Math.Abs(_seek.Value - position) > 1) _seek.Value = position;
        var isPlaying = IsPlaying();
        var playText = isPlaying ? "||" : "▶";
        if (_play.Text != playText)
        {
            _play.Text = playText;
            SemanticProperties.SetDescription(_play, isPlaying ? LocalText.T("暫停") : LocalText.T("播放"));
        }
        if (_play.IsEnabled != ready) _play.IsEnabled = ready;

        RefreshLyrics(position);
    }

    private void RefreshLyrics(double position)
    {
        var currentIndex = -1;
        for (var index = 0; index < _lines.Count; index++)
            if (_lines[index].HasTime && _lines[index].TimeMilliseconds <= position)
                currentIndex = index;

        if (currentIndex == _lastCurrentLyricIndex)
            return;

        var firstChanged = _lastCurrentLyricIndex == -2 ? 0 : Math.Max(0, Math.Min(currentIndex, _lastCurrentLyricIndex));
        var lastChanged = _lastCurrentLyricIndex == -2
            ? _lyricLabels.Count - 1
            : Math.Min(_lyricLabels.Count - 1, Math.Max(currentIndex, _lastCurrentLyricIndex));
        for (var index = firstChanged; index <= lastChanged; index++)
        {
            var line = _lines[index];
            var isFuture = line.HasTime && line.TimeMilliseconds > position;
            var colorResource = index == currentIndex
                ? ThemePalette.Gold
                : isFuture ? ThemePalette.PlayerSecondaryText : ThemePalette.PlayerText;
            if (_lyricColorResources[index] != colorResource)
            {
                ThemePalette.Bind(_lyricLabels[index], Label.TextColorProperty, colorResource);
                _lyricColorResources[index] = colorResource;
            }
            var opacity = isFuture ? 0.82 : 1;
            if (_lyricLabels[index].Opacity != opacity) _lyricLabels[index].Opacity = opacity;
            var fontAttributes = index == currentIndex ? FontAttributes.Bold : FontAttributes.None;
            if (_lyricLabels[index].FontAttributes != fontAttributes) _lyricLabels[index].FontAttributes = fontAttributes;
            var fontSize = index == currentIndex ? 25 : 20;
            if (_lyricLabels[index].FontSize != fontSize) _lyricLabels[index].FontSize = fontSize;
        }

        _lastCurrentLyricIndex = currentIndex;
        if (_isPageVisible && currentIndex >= 0)
            _ = _lyricsScroll.ScrollToAsync(_lyricLabels[currentIndex], ScrollToPosition.Center, false);
    }

}
#endif
