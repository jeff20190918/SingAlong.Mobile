using System.ComponentModel;
using Microsoft.Maui.Dispatching;
using System.Runtime.CompilerServices;
using SingAlong.Mobile.Services;

namespace SingAlong.Mobile;

internal sealed class ManualAlignmentPage : ContentPage
{
    private readonly Editor _lyricsInput = new()
    {
        Placeholder = LocalText.T("在此貼上歌詞，每行一句"),
        AutoSize = EditorAutoSizeOption.Disabled,
        MinimumHeightRequest = 300,
        FontSize = 17,
        VerticalOptions = LayoutOptions.Fill
    };
    private readonly Label _status = new();
    private readonly Button _searchWeb = new() { Text = LocalText.T("網路搜尋歌詞"), HeightRequest = 42, CornerRadius = 8 };
    private readonly Button _pasteClipboard = new() { Text = LocalText.T("貼上剪貼簿"), HeightRequest = 42, CornerRadius = 8 };
    private readonly IDispatcherTimer _draftSaveTimer;
    private string? _pendingLyricsDraft;
    private string _lastSavedLyrics = string.Empty;
    private Task? _draftSaveTask;
    private Microsoft.UI.Xaml.Controls.TextBox? _nativeLyricsInput;

    public Func<string, bool, Task>? LyricsApplied { get; set; }
    public Func<string, Task<bool>>? LyricsDraftSaving { get; set; }

    public ManualAlignmentPage(WindowsMusicFolderService.ManualAlignmentRequest request)
    {
        Title = LocalText.T("貼上歌詞");
        ThemePalette.Bind(this, VisualElement.BackgroundColorProperty, ThemePalette.PageBackground);
        ThemePalette.Bind(_lyricsInput, VisualElement.BackgroundColorProperty, ThemePalette.EditorSurface);
        ThemePalette.Bind(_lyricsInput, Editor.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_status, Label.TextColorProperty, ThemePalette.SecondaryText);
        Application.Current!.RequestedThemeChanged += OnRequestedThemeChanged;
        _lyricsInput.Text = request.Lyrics;
        _lastSavedLyrics = request.Lyrics;
        _draftSaveTimer = Dispatcher.CreateTimer();
        _draftSaveTimer.Interval = TimeSpan.FromMilliseconds(800);
        _draftSaveTimer.IsRepeating = false;
        _draftSaveTimer.Tick += async (_, _) => await SavePendingDraftAsync();
        _lyricsInput.TextChanged += (_, args) =>
        {
            _pendingLyricsDraft = args.NewTextValue ?? string.Empty;
            _draftSaveTimer.Stop();
            _draftSaveTimer.Start();
        };
        _lyricsInput.HandlerChanged += (_, _) =>
        {
            if (_lyricsInput.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.TextBox textBox)
            {
                _nativeLyricsInput = textBox;
                ApplyNativeEditorTheme(Application.Current?.RequestedTheme ?? AppTheme.Light);
                textBox.AcceptsReturn = true;
                textBox.TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap;
                Microsoft.UI.Xaml.Controls.ScrollViewer.SetVerticalScrollBarVisibility(
                    textBox, Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Auto);
                Microsoft.UI.Xaml.Controls.ScrollViewer.SetHorizontalScrollBarVisibility(
                    textBox, Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Disabled);
            }
        };

        var header = new VerticalStackLayout
        {
            Spacing = 3,
            Children =
            {
                new Label { Text = LocalText.T("貼上歌詞"), FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#173A3A") },
                new Label { Text = request.Title, FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#173A3A") },
                new Label { Text = request.Artist, FontSize = 14, TextColor = Color.FromArgb("#63716B") },
                new Label { Text = LocalText.T("每行一句；完成後平均分配時間，回到播放校正畫面。"), FontSize = 13, TextColor = Color.FromArgb("#63716B") }
            }
        };
        foreach (var label in header.Children.OfType<Label>())
            ThemePalette.Bind(label, Label.TextColorProperty,
                label.FontSize <= 14 ? ThemePalette.SecondaryText : ThemePalette.PrimaryText);
        ThemePalette.Bind(_searchWeb, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
        ThemePalette.Bind(_searchWeb, Button.TextColorProperty, ThemePalette.ActionText);
        ThemePalette.Bind(_pasteClipboard, VisualElement.BackgroundColorProperty, ThemePalette.Accent);
        ThemePalette.Bind(_pasteClipboard, Button.TextColorProperty, ThemePalette.AccentText);
        _searchWeb.Clicked += async (_, _) =>
        {
            try
            {
                await SearchHintSession.ShowOnceAsync(this);
                await LyricsWebSearch.OpenAsync(request.Title, request.Artist);
                _status.Text = LocalText.T("已開啟歌詞搜尋。");
            }
            catch (Exception error)
            {
                _status.Text = LocalText.F("無法開啟網路搜尋：{0}", error.Message);
            }
        };
        _pasteClipboard.Clicked += async (_, _) => await PasteClipboardLyricsAsync();
        var webActions = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 10,
            Children = { _searchWeb, _pasteClipboard }
        };
        Grid.SetColumn(_pasteClipboard, 1);
        var editorCard = new Border
        {
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Padding = 14,
            Content = _lyricsInput
        };
        ThemePalette.Bind(editorCard, VisualElement.BackgroundColorProperty, ThemePalette.EditorSurface);
        ThemePalette.Bind(editorCard, Border.StrokeProperty, ThemePalette.BorderBrush);
        var averageAndReturn = new Button
        {
            Text = LocalText.T("平均分配時間並返回校正"),
            HeightRequest = 48,
            CornerRadius = 8
        };
        ThemePalette.Bind(averageAndReturn, VisualElement.BackgroundColorProperty, ThemePalette.Accent);
        ThemePalette.Bind(averageAndReturn, Button.TextColorProperty, ThemePalette.AccentText);
        averageAndReturn.Clicked += (_, _) => OnSaveAndReturnClicked(averagePlainLyrics: true);
        var saveAndReturn = new Button
        {
            Text = LocalText.T("儲存修改並返回"),
            HeightRequest = 48,
            CornerRadius = 8
        };
        ThemePalette.Bind(saveAndReturn, VisualElement.BackgroundColorProperty, ThemePalette.ActionSurface);
        ThemePalette.Bind(saveAndReturn, Button.TextColorProperty, ThemePalette.ActionText);
        saveAndReturn.Clicked += (_, _) => OnSaveAndReturnClicked(averagePlainLyrics: false);
        var actions = new HorizontalStackLayout { Spacing = 10, Children = { averageAndReturn, saveAndReturn } };

        var layout = new Grid
        {
            Padding = 18,
            RowSpacing = 12,
            RowDefinitions = new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
            Children = { header, webActions, editorCard, _status, actions }
        };
        ThemePalette.Bind(layout, VisualElement.BackgroundColorProperty, ThemePalette.PageBackground);
        Grid.SetRow(webActions, 1);
        Grid.SetRow(editorCard, 2);
        Grid.SetRow(_status, 3);
        Grid.SetRow(actions, 4);
        Content = layout;
    }

    private async Task PasteClipboardLyricsAsync()
    {
        try
        {
            var lyrics = await LyricsClipboard.GetTextAsync();
            if (string.IsNullOrWhiteSpace(lyrics))
            {
                _status.Text = LocalText.T("剪貼簿沒有歌詞文字。");
                return;
            }
            lyrics = lyrics.Trim();
            var hasLineBreaks = lyrics.Contains('\n') || lyrics.Contains('\r');
            if (!hasLineBreaks && !await DisplayAlert(LocalText.T("剪貼簿沒有分行"), LocalText.T("來源只提供一整段文字，無法可靠還原每句歌詞。仍要貼上嗎？"), LocalText.T("仍要貼上"), LocalText.T("取消")))
                return;
            if (!string.IsNullOrWhiteSpace(_lyricsInput.Text) &&
                !string.Equals(_lyricsInput.Text.Trim(), lyrics, StringComparison.Ordinal) &&
                !await DisplayAlert(LocalText.T("取代目前歌詞？"), LocalText.T("貼上後會以剪貼簿內容取代目前文字。"), LocalText.T("取代"), LocalText.T("取消")))
                return;

            _lyricsInput.Text = lyrics;
            _status.Text = hasLineBreaks
                ? LocalText.T("已貼上並保留分行，修改會自動暫存。")
                : LocalText.T("已貼上但來源沒有分行；請先手動整理每句歌詞。");
        }
        catch (Exception error)
        {
            _status.Text = LocalText.F("無法讀取剪貼簿：{0}", error.Message);
        }
    }

    private void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs args) => ApplyNativeEditorTheme(args.RequestedTheme);

    private void ApplyNativeEditorTheme(AppTheme theme)
    {
        if (_nativeLyricsInput is null)
            return;
        var dark = theme == AppTheme.Dark;
        _nativeLyricsInput.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(
            Microsoft.UI.ColorHelper.FromArgb(255, dark ? (byte)34 : (byte)255, dark ? (byte)43 : (byte)255, dark ? (byte)39 : (byte)255));
        _nativeLyricsInput.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(
            Microsoft.UI.ColorHelper.FromArgb(255, dark ? (byte)234 : (byte)23, dark ? (byte)240 : (byte)58, dark ? (byte)236 : (byte)58));
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _draftSaveTimer.Stop();
        if (!string.IsNullOrWhiteSpace(_pendingLyricsDraft))
            _ = FlushPendingDraftAsync(_pendingLyricsDraft);
        Application.Current!.RequestedThemeChanged -= OnRequestedThemeChanged;
    }

    private async Task SavePendingDraftAsync()
    {
        var draft = _pendingLyricsDraft;
        _pendingLyricsDraft = null;
        if (string.IsNullOrWhiteSpace(draft) || string.Equals(draft, _lastSavedLyrics, StringComparison.Ordinal) ||
            LyricsDraftSaving is not { } saveDraft)
            return;
        if (_draftSaveTask is { IsCompleted: false })
        {
            _pendingLyricsDraft = draft;
            _draftSaveTimer.Start();
            return;
        }

        var saveTask = PersistDraftAsync(draft, saveDraft);
        _draftSaveTask = saveTask;
        await saveTask;
        if (ReferenceEquals(_draftSaveTask, saveTask))
            _draftSaveTask = null;
    }

    private async Task FlushPendingDraftAsync(string draft)
    {
        _pendingLyricsDraft = null;
        if (_draftSaveTask is { } activeSave)
            await activeSave;
        if (!string.Equals(draft, _lastSavedLyrics, StringComparison.Ordinal) && LyricsDraftSaving is { } saveDraft)
            await PersistDraftAsync(draft, saveDraft);
    }

    private async Task PersistDraftAsync(string draft, Func<string, Task<bool>> saveDraft)
    {
        try
        {
            var saved = await saveDraft(draft);
            if (saved)
                _lastSavedLyrics = draft;
            _status.Text = saved ? LocalText.T("草稿已自動暫存；尚未寫入 LRC。") : LocalText.T("草稿暫存失敗，請返回後按儲存。");
        }
        catch (Exception ex)
        {
            _status.Text = LocalText.F("草稿暫存失敗：{0}", ex.Message);
        }
    }

    private async void OnSaveAndReturnClicked(bool averagePlainLyrics)
    {
        var lyrics = _lyricsInput.Text?.Trim();
        if (string.IsNullOrWhiteSpace(lyrics))
        {
            _status.Text = LocalText.T("請貼上歌詞，每行一句。");
            return;
        }

        _draftSaveTimer.Stop();
        _pendingLyricsDraft = null;
        if (_draftSaveTask is { } activeSave)
            await activeSave;
        if (LyricsApplied is { } applyLyrics)
            await applyLyrics(lyrics, averagePlainLyrics);
        await Navigation.PopAsync();
    }

    internal sealed class LyricLine(string text, int? estimatedTime) : INotifyPropertyChanged
    {
        public string Text { get; } = text;
        public int TimeMilliseconds { get; private set; } = estimatedTime ?? 0;
        public bool IsManuallyAligned { get; private set; }
        public bool HasTime { get; private set; } = estimatedTime.HasValue;
        public string TimeText { get; private set; } = estimatedTime is { } time ? LocalText.F("暫定 {0}", FormatLrcTime(time)) : LocalText.T("等待歌曲長度");
        public event PropertyChangedEventHandler? PropertyChanged;

        public void SetTime(int milliseconds)
        {
            TimeMilliseconds = milliseconds;
            IsManuallyAligned = true;
            HasTime = true;
            TimeText = FormatLrcTime(milliseconds);
            OnPropertyChanged(nameof(TimeText));
            OnPropertyChanged(nameof(IsManuallyAligned));
        }

        public void SetExistingTime(int milliseconds)
        {
            TimeMilliseconds = milliseconds;
            HasTime = true;
            TimeText = FormatLrcTime(milliseconds);
            OnPropertyChanged(nameof(TimeText));
        }

        public void SetEstimatedTime(int milliseconds)
        {
            TimeMilliseconds = milliseconds;
            HasTime = true;
            TimeText = LocalText.F("暫定 {0}", FormatLrcTime(milliseconds));
            OnPropertyChanged(nameof(TimeText));
        }

        public void AdjustTime(int offsetMilliseconds)
        {
            if (!HasTime)
                return;
            TimeMilliseconds = (int)Math.Clamp((long)TimeMilliseconds + offsetMilliseconds, 0, int.MaxValue);
            IsManuallyAligned = true;
            TimeText = FormatLrcTime(TimeMilliseconds);
            OnPropertyChanged(nameof(TimeText));
            OnPropertyChanged(nameof(IsManuallyAligned));
        }

        private static string FormatLrcTime(int milliseconds) =>
            $"{milliseconds / 60000:00}:{milliseconds / 1000 % 60:00}.{milliseconds % 1000 / 10:00}";

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
