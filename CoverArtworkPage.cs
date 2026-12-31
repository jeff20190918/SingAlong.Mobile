using System.Collections.ObjectModel;
using SingAlong.Mobile.Models;
using SingAlong.Mobile.Services;

namespace SingAlong.Mobile;

internal sealed class CoverArtworkPage : ContentPage
{
    private TrackResult _track;
    private readonly IList<TrackResult> _tracks;
    private readonly ObservableCollection<TrackResult> _visibleTracks = [];
    private readonly SearchBar _trackSearch = new() { Placeholder = LocalText.T("搜尋歌曲或歌手"), HeightRequest = 42 };
    private readonly CollectionView _trackList = new()
    {
#if WINDOWS
        VerticalOptions = LayoutOptions.Fill,
#else
        HeightRequest = 320,
#endif
        SelectionMode = SelectionMode.Single
    };
    private readonly Label _selectedTitle = new() { FontSize = 22, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.TailTruncation };
    private readonly Label _selectedArtist = new() { FontSize = 15, HorizontalTextAlignment = TextAlignment.Center };
    private Grid? _root;
    private Border? _listCard;
    private Border? _detailCard;
    private VerticalStackLayout? _detailLayout;
    private readonly ScrollView _hostScroll = new();
    private bool? _sideBySide;
    private readonly Image _cover = new()
    {
        Aspect = Aspect.AspectFit,
        WidthRequest = 260,
        HeightRequest = 260,
        HorizontalOptions = LayoutOptions.Center,
        IsVisible = false
    };
    private readonly Label _coverGlyph = new()
    {
        Text = "♫",
        FontSize = 92,
        HorizontalTextAlignment = TextAlignment.Center,
        VerticalTextAlignment = TextAlignment.Center
    };
    private readonly Label _status = new() { FontSize = 14 };

#if WINDOWS
    private string _audioPath;
    private readonly Func<TrackResult, string?> _audioPathResolver;

    public CoverArtworkPage(IList<TrackResult> tracks, TrackResult track, Func<TrackResult, string?> audioPathResolver)
    {
        _tracks = tracks;
        _track = track;
        _audioPathResolver = audioPathResolver;
        _audioPath = audioPathResolver(track) ?? string.Empty;
        Title = LocalText.T("處理歌曲封面");
        BuildLayout();
        _trackList.SelectedItem = track;
        _ = LoadArtworkAsync();
    }
#elif ANDROID
    private readonly AndroidMusicFolderService _service;
    private AndroidMusicFolderService.ManualAlignmentRequest _request;

    public CoverArtworkPage(IList<TrackResult> tracks, AndroidMusicFolderService service, AndroidMusicFolderService.ManualAlignmentRequest request)
    {
        _tracks = tracks;
        _track = request.Result;
        _service = service;
        _request = request;
        Title = LocalText.T("處理歌曲封面");
        BuildLayout();
        _trackList.SelectedItem = _track;
        _ = LoadArtworkAsync();
    }
#endif

    private void BuildLayout()
    {
        ThemePalette.Bind(this, VisualElement.BackgroundColorProperty, ThemePalette.PageBackground);
        ThemePalette.Bind(_coverGlyph, Label.TextColorProperty, ThemePalette.Gold);
        ThemePalette.Bind(_status, Label.TextColorProperty, ThemePalette.SecondaryText);

        ThemePalette.Bind(_selectedTitle, Label.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_selectedArtist, Label.TextColorProperty, ThemePalette.SecondaryText);
        UpdateSelectedTrackLabels();

        ThemePalette.Bind(_trackSearch, SearchBar.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_trackSearch, SearchBar.PlaceholderColorProperty, ThemePalette.MutedText);
        ThemePalette.Bind(_trackSearch, VisualElement.BackgroundColorProperty, ThemePalette.ListItem);
        _visibleTracks.Clear();
        foreach (var track in _tracks)
            _visibleTracks.Add(track);
        _trackList.ItemsSource = _visibleTracks;
        _trackList.ItemTemplate = new DataTemplate(() =>
        {
            var title = new Label { FontSize = 14, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.TailTruncation };
            ThemePalette.Bind(title, Label.TextColorProperty, ThemePalette.PrimaryText);
            title.SetBinding(Label.TextProperty, nameof(TrackResult.Title));
            var row = new Grid { Padding = new Thickness(10, 4), HeightRequest = 42, ColumnSpacing = 8 };
#if WINDOWS
            var cover = new TrackCoverImage(track =>
            {
                var audioPath = _audioPathResolver(track);
                return string.IsNullOrWhiteSpace(audioPath)
                    ? Task.FromResult<ImageSource?>(null)
                    : ArtworkStore.GetThumbnailAsync(track, audioPath);
            }) { WidthRequest = 32, HeightRequest = 32, Aspect = Aspect.AspectFit, VerticalOptions = LayoutOptions.Center };
            row.ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Auto), new(GridLength.Star) };
            row.Add(cover);
            row.Add(title, 1);
#else
            var cover = new TrackCoverImage(track =>
            {
                return _service.GetManualAlignmentRequest(track) is { } request ? ArtworkStore.GetThumbnailAsync(track, request) : Task.FromResult<ImageSource?>(null);
            }) { WidthRequest = 32, HeightRequest = 32, Aspect = Aspect.AspectFit, VerticalOptions = LayoutOptions.Center };
            row.ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Auto), new(GridLength.Star) };
            row.Add(cover);
            row.Add(title, 1);
#endif
            var item = new Border
            {
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 7 },
                Margin = new Thickness(0, 0, 0, 5),
                Content = row
            };
            ThemePalette.Bind(item, VisualElement.BackgroundColorProperty, ThemePalette.ListItem);
            ThemePalette.Bind(item, Border.StrokeProperty, ThemePalette.BorderBrush);
            return item;
        });
        _trackList.SelectionChanged += (_, args) =>
        {
            if (args.CurrentSelection.FirstOrDefault() is TrackResult selected)
                SelectTrack(selected);
        };
        _trackSearch.TextChanged += (_, _) => RefreshTrackList();

        var listTitle = new Label
        {
            Text = LocalText.T("選擇歌曲"),
#if ANDROID
            FontSize = 17,
#else
            FontSize = 16,
#endif
            FontAttributes = FontAttributes.Bold
        };
        ThemePalette.Bind(listTitle, Label.TextColorProperty, ThemePalette.PrimaryText);
        var listContent = new Grid
        {
            RowDefinitions = new RowDefinitionCollection
            {
                new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)
            },
            RowSpacing = 8
        };
        listContent.Add(listTitle, 0, 0);
        listContent.Add(_trackSearch, 0, 1);
        listContent.Add(_trackList, 0, 2);
        _listCard = new Border
        {
            Padding = new Thickness(10),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Content = listContent
        };
        ThemePalette.Bind(_listCard, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(_listCard, Border.StrokeProperty, ThemePalette.BorderBrush);

        var coverFrame = new Border
        {
#if ANDROID
            WidthRequest = 248,
            HeightRequest = 248,
#else
            WidthRequest = 280,
            HeightRequest = 280,
#endif
            HorizontalOptions = LayoutOptions.Center,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Content = new Grid { Children = { _coverGlyph, _cover } }
        };
        ThemePalette.Bind(coverFrame, VisualElement.BackgroundColorProperty, ThemePalette.PlayerSurface);
        ThemePalette.Bind(coverFrame, Border.StrokeProperty, ThemePalette.BorderBrush);

        var search = CreateActionButton(LocalText.T("搜尋封面"), async (_, _) =>
        {
            try
            {
                await ArtworkStore.SearchOnlineAsync(_track);
                _status.Text = LocalText.T("已開啟圖片搜尋；找到圖片後可返回使用貼上或匯入。");
            }
            catch (Exception error)
            {
                _status.Text = LocalText.F("無法開啟圖片搜尋：{0}", error.Message);
            }
        }, primary: true);
        var paste = CreateActionButton(LocalText.T("貼上圖片"), async (_, _) =>
            await ImportAsync(stream => SaveArtworkAsync(stream), LocalText.T("貼上封面失敗")));
        var import = CreateActionButton(LocalText.T("匯入圖片"), async (_, _) =>
        {
            try
            {
                var file = await FilePicker.Default.PickAsync(new PickOptions
                {
                    PickerTitle = LocalText.T("選擇歌手或專輯圖片"),
                    FileTypes = FilePickerFileType.Images
                });
                if (file is null) return;
                await using var stream = await file.OpenReadAsync();
                await SaveArtworkAsync(stream);
            }
            catch (Exception error)
            {
                _status.Text = LocalText.F("匯入封面失敗：{0}", error.Message);
            }
        });

        var actions = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection
            {
                new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)
            },
            ColumnSpacing = 8,
            Children = { search, paste, import }
        };
        Grid.SetColumn(paste, 1);
        Grid.SetColumn(import, 2);

        _detailLayout = new VerticalStackLayout
        {
#if ANDROID
            Padding = new Thickness(12),
            Spacing = 8,
#else
            Padding = new Thickness(16, 20),
            Spacing = 12,
#endif
            Children = { _selectedTitle, _selectedArtist, coverFrame, _status, actions }
        };
        _detailCard = new Border
        {
#if ANDROID
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 },
#endif
            Content = _detailLayout
        };
#if ANDROID
        ThemePalette.Bind(_detailCard, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
#endif
        _root = new Grid();
        UpdateLayout(Width);
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        UpdateLayout(width);
    }

    private void UpdateLayout(double width)
    {
        if (_root is null || _listCard is null || _detailCard is null)
            return;
        var sideBySide =
#if WINDOWS
            true;
#else
            false;
#endif
        if (_sideBySide == sideBySide && _root.Children.Count > 0)
            return;
        _sideBySide = sideBySide;
        _hostScroll.Content = null;
        Content = null;
        _root.Children.Clear();
        _root.Padding = sideBySide ? new Thickness(16) : new Thickness(0);
        _root.ColumnDefinitions.Clear();
        _root.RowDefinitions.Clear();
        if (sideBySide)
        {
            Content = _root;
            _root.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(0.3, GridUnitType.Star)));
            _root.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(0.7, GridUnitType.Star)));
            _root.ColumnSpacing = 16;
            _root.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            _root.Add(_listCard, 0, 0);
#if WINDOWS
            _root.Add(_detailCard, 1, 0);
#else
            _root.Add(new ScrollView { Content = _detailCard }, 1, 0);
#endif
        }
        else
        {
            _hostScroll.Content = _root;
            Content = _hostScroll;
            _root.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            _root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            _root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            _root.Add(new ScrollView { Content = _detailCard }, 0, 0);
            _root.Add(_listCard, 0, 1);
        }
    }

    private void RefreshTrackList()
    {
        var query = _trackSearch.Text?.Trim();
        var filtered = string.IsNullOrWhiteSpace(query)
            ? _tracks
            : _tracks.Where(track => track.DisplayTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                track.Artist.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        _visibleTracks.Clear();
        foreach (var track in filtered)
            _visibleTracks.Add(track);
        if (_visibleTracks.Contains(_track))
            _trackList.SelectedItem = _track;
    }

    private void SelectTrack(TrackResult track)
    {
#if WINDOWS
        var audioPath = _audioPathResolver(track);
        if (string.IsNullOrWhiteSpace(audioPath))
            return;
        _audioPath = audioPath;
#elif ANDROID
        var request = _service.GetManualAlignmentRequest(track);
        if (request is null)
            return;
        _request = request;
#endif
        _track = track;
        UpdateSelectedTrackLabels();
        _status.Text = string.Empty;
        _ = LoadArtworkAsync();
    }

    private void UpdateSelectedTrackLabels()
    {
        _selectedTitle.Text = _track.DisplayTitle;
        _selectedArtist.Text = string.Join(" · ", new[] { _track.Artist, _track.Album }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static Button CreateActionButton(string text, EventHandler handler, bool primary = false)
    {
        var button = new Button { Text = text, HeightRequest = 44, CornerRadius = 8, Padding = new Thickness(8, 0) };
#if ANDROID
        ThemePalette.Bind(button, VisualElement.BackgroundColorProperty,
            primary ? ThemePalette.Accent : ThemePalette.ActionSurface);
        ThemePalette.Bind(button, Button.TextColorProperty,
            primary ? ThemePalette.AccentText : ThemePalette.ActionText);
#else
        ThemePalette.Bind(button, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
        ThemePalette.Bind(button, Button.TextColorProperty, ThemePalette.ActionText);
#endif
        button.Clicked += handler;
        return button;
    }

    private async Task ImportAsync(Func<Stream, Task> import, string errorTitle)
    {
        try
        {
            await ArtworkStore.ImportFromClipboardAsync(import);
        }
        catch (Exception error)
        {
            _status.Text = $"{errorTitle}：{error.Message}";
        }
    }

    private async Task SaveArtworkAsync(Stream source)
    {
#if WINDOWS
        await ArtworkStore.EmbedImageAsync(_audioPath, source);
        _track.Status = "封面已寫入音樂檔";
#elif ANDROID
        var imageBytes = await ArtworkStore.PrepareImageAsync(source);
        _request = await _service.UpdateArtworkAsync(_request, imageBytes, CancellationToken.None);
#endif
        _status.Text = LocalText.T("封面已寫入音樂檔。");
        _track.NotifyArtworkChanged();
        await LoadArtworkAsync();
    }

    private async Task LoadArtworkAsync()
    {
        try
        {
#if WINDOWS
            var imageSource = ArtworkStore.GetImageSource(_audioPath);
#else
            var imageSource = await ArtworkStore.GetImageSourceAsync(_request);
#endif
            _cover.Source = imageSource;
            _cover.IsVisible = imageSource is not null;
            _coverGlyph.IsVisible = imageSource is null;
        }
        catch (Exception error)
        {
            _coverGlyph.IsVisible = true;
            _status.Text = LocalText.F("封面載入失敗：{0}", error.Message);
        }
    }
}
