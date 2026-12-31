using System.ComponentModel;
using SingAlong.Mobile.Models;

namespace SingAlong.Mobile.Services;

internal sealed class TrackCoverImage : Image
{
    private readonly Func<TrackResult, Task<ImageSource?>> _load;
    private TrackResult? _track;
    private int _generation;

    public TrackCoverImage(Func<TrackResult, Task<ImageSource?>> load)
    {
        _load = load;
        Loaded += (_, _) => Refresh();
    }

    protected override void OnBindingContextChanged()
    {
        if (_track is not null) _track.PropertyChanged -= OnTrackChanged;
        base.OnBindingContextChanged();
        _track = BindingContext as TrackResult;
        if (_track is not null) _track.PropertyChanged += OnTrackChanged;
        Refresh();
    }

    private void OnTrackChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "Artwork") Refresh();
    }

    private async void Refresh()
    {
        var generation = ++_generation;
        Source = null;
        if (_track is not { } track) return;
        try
        {
            var source = await _load(track);
            if (generation == _generation) Source = source;
        }
        catch (Exception) { }
    }
}
