using LibVLCSharp.Shared;

namespace SingAlong.Mobile.Services;

internal sealed class ApePlayback : IDisposable
{
    private static readonly Lazy<bool> IsInitialized = new(() =>
    {
        Core.Initialize();
        return true;
    });

    private readonly LibVLC _libVlc;
    private readonly MediaPlayer _player;
    private Stream? _stream;
    private StreamMediaInput? _input;
    private Media? _media;

    public ApePlayback()
    {
        _ = IsInitialized.Value;
        _libVlc = new LibVLC();
        _player = new MediaPlayer(_libVlc);
        _player.EncounteredError += (_, _) => Failed?.Invoke();
        _player.EndReached += (_, _) => Ended?.Invoke();
    }

    public event Action? Failed;
    public event Action? Ended;
    public bool IsPlaying => _player.IsPlaying;
    public long Time => _player.Time;
    public long Length => _player.Length;

    public void Load(Stream stream)
    {
        Stop();
        _stream = stream;
        _input = new StreamMediaInput(stream);
        _media = new Media(_libVlc, _input);
        _player.Media = _media;
    }

    public void Play() => _player.Play();
    public void Pause() => _player.Pause();
    public void Seek(long milliseconds) => _player.Time = Math.Max(0, milliseconds);

    public void Dispose()
    {
        Stop();
        _player.Dispose();
        _libVlc.Dispose();
    }

    private void Stop()
    {
        _player.Stop();
        _media?.Dispose();
        _input?.Dispose();
        _stream?.Dispose();
        _media = null;
        _input = null;
        _stream = null;
    }
}
