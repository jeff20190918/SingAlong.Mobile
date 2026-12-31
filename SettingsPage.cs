using SingAlong.Mobile.Services;

namespace SingAlong.Mobile;

internal sealed class SettingsPage : ContentPage
{
    private readonly Picker _appearancePicker = new()
    {
        Title = "選擇外觀",
        ItemsSource = new[] { "跟隨系統", "淺色", "深色" }
    };
    private readonly Picker _accentPicker = new()
    {
        Title = "選擇配色",
        ItemsSource = new[] { "森林綠", "海岸藍", "紫藤灰", "陶土橘", "酒紅莓" }
    };

    public SettingsPage()
    {
        Title = "設定";
        var app = (App)Application.Current!;
        ThemePalette.Bind(this, VisualElement.BackgroundColorProperty, ThemePalette.PageBackground);
        ThemePalette.Bind(_appearancePicker, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(_appearancePicker, Picker.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_accentPicker, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(_accentPicker, Picker.TextColorProperty, ThemePalette.PrimaryText);

        var heading = new Label { Text = "外觀", FontSize = 20, FontAttributes = FontAttributes.Bold };
        var description = new Label { Text = "跟隨裝置外觀，或固定使用淺色／深色。變更會立即套用並保存。", FontSize = 14 };
        var accentHeading = new Label { Text = "配色", FontSize = 16, FontAttributes = FontAttributes.Bold };
        var accentDescription = new Label { Text = "上方選單選擇；下方色票比較五種強調色，其他介面也會同步調整。", FontSize = 14 };
        var fontHeading = new Label { Text = "播放歌詞字體大小", FontSize = 16, FontAttributes = FontAttributes.Bold };
        var fontDescription = new Label { Text = "只調整播放頁目前歌詞；變更會立即套用並保存。", FontSize = 14 };
        var fontSizeLabel = new Label { Text = $"大小：{app.CurrentLyricFontSize:0}", FontSize = 14 };
        var fontSizeSlider = new Slider { Minimum = 16, Maximum = 36, Value = app.CurrentLyricFontSize };
        ThemePalette.Bind(heading, Label.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(description, Label.TextColorProperty, ThemePalette.SecondaryText);
        ThemePalette.Bind(accentHeading, Label.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(accentDescription, Label.TextColorProperty, ThemePalette.SecondaryText);
        ThemePalette.Bind(fontHeading, Label.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(fontDescription, Label.TextColorProperty, ThemePalette.SecondaryText);
        ThemePalette.Bind(fontSizeLabel, Label.TextColorProperty, ThemePalette.SecondaryText);
        ThemePalette.Bind(fontSizeSlider, Slider.MinimumTrackColorProperty, ThemePalette.Accent);
        ThemePalette.Bind(fontSizeSlider, Slider.ThumbColorProperty, ThemePalette.Accent);

        var card = new Border
        {
            Padding = 16,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Content = new VerticalStackLayout { Spacing = 12, Children = { heading, description, _appearancePicker, accentHeading, accentDescription, _accentPicker, fontHeading, fontDescription, fontSizeLabel, fontSizeSlider } }
        };
        ThemePalette.Bind(card, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(card, Border.StrokeProperty, ThemePalette.BorderBrush);

        var dark = (app.UserAppTheme == AppTheme.Unspecified ? app.RequestedTheme : app.UserAppTheme) == AppTheme.Dark;
        var accentSamples = new HorizontalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.Start };
        var accentTiles = new List<Border>();
        foreach (var (scheme, name) in new[]
        {
            (ThemePalette.Forest, "森林綠"),
            (ThemePalette.Ocean, "海岸藍"),
            (ThemePalette.Violet, "紫藤灰"),
            (ThemePalette.Terracotta, "陶土橘"),
            (ThemePalette.Berry, "酒紅莓")
        })
        {
            var swatch = new Border
            {
                WidthRequest = 24,
                HeightRequest = 8,
                StrokeThickness = 0,
                HorizontalOptions = LayoutOptions.Center,
                BackgroundColor = ThemePalette.GetAccentColor(scheme, dark),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 4 }
            };
            var label = new Label { Text = name, FontSize = 11, HorizontalTextAlignment = TextAlignment.Center, MaxLines = 1 };
            ThemePalette.Bind(label, Label.TextColorProperty, ThemePalette.MutedText);
            var tile = new Border
            {
                WidthRequest = 48,
                Padding = new Thickness(2, 3),
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 },
                Content = new VerticalStackLayout
                {
                    Spacing = 4,
                    Children = { swatch, label }
                }
            };
            ThemePalette.Bind(tile, Border.StrokeProperty, ThemePalette.BorderBrush);
            accentTiles.Add(tile);
            accentSamples.Add(tile);
        }
        void UpdateAccentSelection()
        {
            for (var index = 0; index < accentTiles.Count; index++)
            {
                var selected = index == _accentPicker.SelectedIndex;
                accentTiles[index].StrokeThickness = selected ? 2 : 1;
                ThemePalette.Bind(accentTiles[index], Border.StrokeProperty,
                    selected ? ThemePalette.AccentBrush : ThemePalette.BorderBrush);
            }
        }
        ((VerticalStackLayout)card.Content).Children.Insert(6, accentSamples);

        var previewText = new Label { Text = "播放器預覽", FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center };
        ThemePalette.Bind(previewText, Label.TextColorProperty, ThemePalette.PlayerText);
        var playerPreview = new Border
        {
            Padding = new Thickness(12, 8),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
            Content = previewText
        };
        ThemePalette.Bind(playerPreview, VisualElement.BackgroundColorProperty, ThemePalette.PlayerSurface);
        var buttonPreview = new Button { Text = "主要按鈕", HeightRequest = 42, CornerRadius = 7 };
        ThemePalette.Bind(buttonPreview, VisualElement.BackgroundColorProperty, ThemePalette.Accent);
        ThemePalette.Bind(buttonPreview, Button.TextColorProperty, ThemePalette.AccentText);
        var preview = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 10,
            Children = { playerPreview, buttonPreview }
        };
        Grid.SetColumn(buttonPreview, 1);
        ((VerticalStackLayout)card.Content).Children.Add(preview);

        var listPreviewHeading = new Label { Text = "歌單選取預覽", FontSize = 14, FontAttributes = FontAttributes.Bold };
        ThemePalette.Bind(listPreviewHeading, Label.TextColorProperty, ThemePalette.PrimaryText);
        var listPreviewTitle = new Label { Text = "歌名 — 歌手", FontSize = 14, FontAttributes = FontAttributes.Bold };
        var listPreviewFolder = new Label { Text = "音樂資料夾", FontSize = 12 };
        var listPreviewStatus = new Label { Text = "有 LRC", FontSize = 12, VerticalTextAlignment = TextAlignment.Center };
        ThemePalette.Bind(listPreviewTitle, Label.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(listPreviewFolder, Label.TextColorProperty, ThemePalette.MutedText);
        ThemePalette.Bind(listPreviewStatus, Label.TextColorProperty, ThemePalette.SecondaryText);
        var listPreviewRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 8,
            Padding = new Thickness(8, 6),
            Children =
            {
                new VerticalStackLayout { Spacing = 1, Children = { listPreviewTitle, listPreviewFolder } },
                listPreviewStatus
            }
        };
        Grid.SetColumn(listPreviewStatus, 1);
        var listPreview = new Border
        {
            StrokeThickness = 2,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 },
            Content = listPreviewRow
        };
        ThemePalette.Bind(listPreview, VisualElement.BackgroundColorProperty, ThemePalette.ListItem);
        ThemePalette.Bind(listPreview, Border.StrokeProperty, ThemePalette.AccentBrush);
        ((VerticalStackLayout)card.Content).Children.Add(listPreviewHeading);
        ((VerticalStackLayout)card.Content).Children.Add(listPreview);

        var versionHeading = new Label { Text = "版本與更新", FontSize = 16, FontAttributes = FontAttributes.Bold };
        var versionLabel = new Label { Text = $"目前版本：{AppVersion.Current}", FontSize = 14 };
        var versionDescription = new Label { Text = "從 GitHub 檢查最新版本；確認後開啟下載頁，程式不會自動取代檔案。", FontSize = 14 };
        var checkUpdateButton = new Button { Text = "檢查更新", HeightRequest = 42, CornerRadius = 7 };
        var openReleasesButton = new Button { Text = "開啟下載頁", HeightRequest = 42, CornerRadius = 7 };
        ThemePalette.Bind(versionHeading, Label.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(versionLabel, Label.TextColorProperty, ThemePalette.SecondaryText);
        ThemePalette.Bind(versionDescription, Label.TextColorProperty, ThemePalette.SecondaryText);
        ThemePalette.Bind(checkUpdateButton, VisualElement.BackgroundColorProperty, ThemePalette.Accent);
        ThemePalette.Bind(checkUpdateButton, Button.TextColorProperty, ThemePalette.AccentText);
        ThemePalette.Bind(openReleasesButton, VisualElement.BackgroundColorProperty, ThemePalette.ListItem);
        ThemePalette.Bind(openReleasesButton, Button.TextColorProperty, ThemePalette.PrimaryText);
        openReleasesButton.Clicked += async (_, _) => await AppUpdateService.OpenReleasesAsync();
        checkUpdateButton.Clicked += async (_, _) =>
        {
            checkUpdateButton.IsEnabled = false;
            try
            {
                var release = await AppUpdateService.GetLatestReleaseAsync();
                if (release is null)
                {
                    await DisplayAlert("版本更新", "目前無法取得版本資訊，請稍後再試。", "知道了");
                }
                else if (AppVersion.IsNewer(release.Version, AppVersion.Current))
                {
                    var notes = string.IsNullOrWhiteSpace(release.Notes)
                        ? string.Empty
                        : $"\n\n{release.Notes.Trim()}";
                    if (notes.Length > 1200)
                        notes = $"\n\n{notes[..1200]}…";
                    var open = await DisplayAlert("有新版本", $"最新版本：{release.Version}\n目前版本：{AppVersion.Current}{notes}", "開啟下載頁", "稍後");
                    if (open)
                        await AppUpdateService.OpenReleaseAsync(release);
                }
                else
                {
                    await DisplayAlert("版本更新", $"目前已是最新版本（{AppVersion.Current}）。\n可從 GitHub Releases 手動下載安裝檔。", "知道了");
                }
            }
            catch
            {
                await DisplayAlert("版本更新", "目前無法取得版本資訊，請稍後再試。", "知道了");
            }
            finally
            {
                checkUpdateButton.IsEnabled = true;
            }
        };
        var updateActions = new HorizontalStackLayout { Spacing = 10 };
        updateActions.Children.Add(checkUpdateButton);
        updateActions.Children.Add(openReleasesButton);
        var settingsStack = (VerticalStackLayout)card.Content;
        settingsStack.Children.Insert(0, updateActions);
        settingsStack.Children.Insert(0, versionDescription);
        settingsStack.Children.Insert(0, versionLabel);
        settingsStack.Children.Insert(0, versionHeading);

        _appearancePicker.SelectedIndex = app.UserAppTheme switch
        {
            AppTheme.Light => 1,
            AppTheme.Dark => 2,
            _ => 0
        };
        _accentPicker.SelectedIndex = app.AccentScheme switch
        {
            ThemePalette.Ocean => 1,
            ThemePalette.Violet => 2,
            ThemePalette.Terracotta => 3,
            ThemePalette.Berry => 4,
            _ => 0
        };
        UpdateAccentSelection();
        fontSizeSlider.ValueChanged += (_, args) =>
        {
            app.SetCurrentLyricFontSize(args.NewValue);
            fontSizeLabel.Text = $"大小：{args.NewValue:0}";
        };
        _appearancePicker.SelectedIndexChanged += (_, _) =>
        {
            var theme = _appearancePicker.SelectedIndex switch
            {
                1 => AppTheme.Light,
                2 => AppTheme.Dark,
                _ => AppTheme.Unspecified
            };
            app.SetAppearanceMode(theme);
        };
        _accentPicker.SelectedIndexChanged += (_, _) =>
        {
            app.SetAccentScheme(_accentPicker.SelectedIndex switch
            {
                1 => ThemePalette.Ocean,
                2 => ThemePalette.Violet,
                3 => ThemePalette.Terracotta,
                4 => ThemePalette.Berry,
                _ => ThemePalette.Forest
            });
            UpdateAccentSelection();
        };

        Content = new ScrollView
        {
            Content = new Grid
            {
                Padding = 16,
                Children = { card }
            }
        };
    }
}
