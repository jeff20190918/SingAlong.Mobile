using System.Globalization;
using SingAlong.Mobile.Services;

namespace SingAlong.Mobile;

internal sealed class MetadataEditorPage : ContentPage
{
    private readonly Entry _title = new() { Placeholder = LocalText.T("歌名"), ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
    private readonly Entry _artist = new() { Placeholder = LocalText.T("歌手"), ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
    private readonly Entry _album = new() { Placeholder = LocalText.T("專輯"), ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
    private readonly Entry _year = new() { Placeholder = LocalText.T("例如：2024"), Keyboard = Keyboard.Numeric, MaxLength = 4, ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
    private readonly Entry _trackNumber = new() { Placeholder = LocalText.T("例如：3"), Keyboard = Keyboard.Numeric, MaxLength = 4, ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
    private readonly Label _status = new() { FontSize = 13 };
    private readonly Button _save = new() { Text = LocalText.T("儲存至音樂檔"), HeightRequest = 44 };
    private readonly Func<string, string, string, uint, uint, Task> _saveMetadata;

    public MetadataEditorPage(string title, string artist, string album, uint year, uint trackNumber,
        Func<string, string, string, uint, uint, Task> saveMetadata)
    {
        Title = LocalText.T("編輯歌曲資料");
        _title.Text = title;
        _artist.Text = artist;
        _album.Text = album;
        _year.Text = year == 0 ? string.Empty : year.ToString(CultureInfo.InvariantCulture);
        _trackNumber.Text = trackNumber == 0 ? string.Empty : trackNumber.ToString(CultureInfo.InvariantCulture);
        _saveMetadata = saveMetadata;
        ThemePalette.Bind(this, VisualElement.BackgroundColorProperty, ThemePalette.PageBackground);
        ThemePalette.Bind(_title, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(_title, Entry.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_artist, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(_artist, Entry.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_album, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(_album, Entry.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_year, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(_year, Entry.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_trackNumber, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(_trackNumber, Entry.TextColorProperty, ThemePalette.PrimaryText);
        ThemePalette.Bind(_status, Label.TextColorProperty, ThemePalette.SecondaryText);
        ThemePalette.Bind(_save, VisualElement.BackgroundColorProperty, ThemePalette.Accent);
        ThemePalette.Bind(_save, Button.TextColorProperty, ThemePalette.AccentText);
        _save.Clicked += OnSaveClicked;

        var fields = new[]
        {
            CreateField(LocalText.T("歌名"), _title), CreateField(LocalText.T("歌手"), _artist), CreateField(LocalText.T("專輯"), _album),
            CreateField(LocalText.T("發行年份"), _year), CreateField(LocalText.T("曲目編號"), _trackNumber)
        };
        foreach (var field in fields)
            ThemePalette.Bind((Label)field.Children[0], Label.TextColorProperty, ThemePalette.PrimaryText);

        var form = new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                new Label { Text = LocalText.T("修改後會直接寫入音樂檔標籤。"), FontSize = 14 },
                fields[0], fields[1], fields[2], fields[3], fields[4], _status, _save
            }
        };
        ThemePalette.Bind((Label)form.Children[0], Label.TextColorProperty, ThemePalette.SecondaryText);
        var card = new Border { Padding = 16, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }, Content = form };
        ThemePalette.Bind(card, VisualElement.BackgroundColorProperty, ThemePalette.Surface);
        ThemePalette.Bind(card, Border.StrokeProperty, ThemePalette.BorderBrush);
        Content = new Grid { Padding = 16, Children = { card } };
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (!TryReadNumber(_year.Text, out var year) || year > 9999 ||
            !TryReadNumber(_trackNumber.Text, out var trackNumber) || trackNumber > 9999)
        {
            _status.Text = LocalText.T("發行年份及曲目編號請輸入 0–9999 的整數；留白可清除該標籤。");
            return;
        }

        _save.IsEnabled = false;
        _status.Text = LocalText.T("正在儲存音樂檔標籤…");
        try
        {
            await _saveMetadata(_title.Text ?? string.Empty, _artist.Text ?? string.Empty, _album.Text ?? string.Empty, year, trackNumber);
            await Navigation.PopAsync();
        }
        catch (Exception ex)
        {
            _status.Text = LocalText.F("儲存失敗：{0}", ex.Message);
            _save.IsEnabled = true;
        }
    }

    private static VerticalStackLayout CreateField(string label, Entry entry) => new()
    {
        Spacing = 4,
        Children = { new Label { Text = label, FontAttributes = FontAttributes.Bold }, entry }
    };

    private static bool TryReadNumber(string? text, out uint value)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            value = 0;
            return true;
        }
        return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
