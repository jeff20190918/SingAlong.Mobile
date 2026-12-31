using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SingAlong.Mobile.Models;

public sealed class TrackResult : INotifyPropertyChanged
{
    private string _title = string.Empty;
    private string _artist = string.Empty;
    private string _album = string.Empty;
    private uint _year;
    private uint _trackNumber;
    public string Title { get => _title; set { if (SetField(ref _title, value)) { OnPropertyChanged(nameof(DisplayTitle)); OnPropertyChanged(nameof(PickerTitle)); } } }
    public string Artist { get => _artist; set { if (SetField(ref _artist, value)) { OnPropertyChanged(nameof(DisplayTitle)); OnPropertyChanged(nameof(PickerTitle)); } } }
    public string Album { get => _album; set => SetField(ref _album, value); }
    public uint Year { get => _year; set => SetField(ref _year, value); }
    public uint TrackNumber { get => _trackNumber; set => SetField(ref _trackNumber, value); }
    public string FolderPath { get; init; } = "根目錄";
    internal string AudioPath { get; init; } = string.Empty;
    public string DisplayTitle => string.IsNullOrWhiteSpace(Artist) ? Title : $"{Title} — {Artist}";
    public string LyricsAvailability => Services.LocalText.T(HasLrc ? "有 LRC" : HasLyrics ? "有歌詞" :
        Status.StartsWith("找不到", StringComparison.Ordinal) ? "找不到" :
        Status.StartsWith("搜尋失敗", StringComparison.Ordinal) ? "搜尋失敗" : "尚未搜尋");
    public string PickerTitle => $"{DisplayTitle}（{LyricsAvailability}）";
    public void NotifyArtworkChanged()
    {
        Services.ArtworkStore.InvalidateThumbnail(this);
        OnPropertyChanged("Artwork");
    }
    private string _status = string.Empty;
    private bool _requiresManualAlignment;
    private bool _hasLrc;
    private bool _hasLyrics;

    public string Status
    {
        get => _status;
        set
        {
            if (!SetField(ref _status, value)) return;
            OnPropertyChanged(nameof(LyricsAvailability));
            OnPropertyChanged(nameof(PickerTitle));
        }
    }
    public bool RequiresManualAlignment { get => _requiresManualAlignment; set => SetField(ref _requiresManualAlignment, value); }
    public bool HasLrc
    {
        get => _hasLrc;
        set
        {
            if (!SetField(ref _hasLrc, value)) return;
            if (value) HasLyrics = true;
            OnPropertyChanged(nameof(LyricsAvailability));
            OnPropertyChanged(nameof(PickerTitle));
        }
    }
    public bool HasLyrics
    {
        get => _hasLyrics;
        set
        {
            if (!SetField(ref _hasLyrics, value)) return;
            OnPropertyChanged(nameof(LyricsAvailability));
            OnPropertyChanged(nameof(PickerTitle));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        if (propertyName == nameof(DisplayTitle)) OnPropertyChanged(nameof(PickerTitle));
        return true;
    }

    private void OnPropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
