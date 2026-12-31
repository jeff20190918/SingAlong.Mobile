using Android.App;
using Android.Content;
using Android.OS;
using Android.Content.PM;

namespace SingAlong.Mobile;

[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
public sealed class AndroidPlaybackService : Service
{
    private const string ChannelId = "music_playback";
    private const string StartAction = "tw.jeff.singalong.action.START_PLAYBACK";
    private PowerManager.WakeLock? _wakeLock;

    public static void Start(Context context) => Send(context, StartAction);
    public static void Stop(Context context) => context.StopService(new Intent(context, typeof(AndroidPlaybackService)));

    private static void Send(Context context, string action)
    {
        var intent = new Intent(context, typeof(AndroidPlaybackService)).SetAction(action);
        if (OperatingSystem.IsAndroidVersionAtLeast(26) && action == StartAction)
            context.StartForegroundService(intent);
        else
            context.StartService(intent);
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        EnsureNotificationChannel();
        var builder = OperatingSystem.IsAndroidVersionAtLeast(26)
            ? new Notification.Builder(this, ChannelId)
            : new Notification.Builder(this);
        var notification = builder
            .SetContentTitle(Services.LocalText.T("音樂與歌詞"))
            .SetContentText(Services.LocalText.T("背景播放中"))
            .SetSmallIcon(Android.Resource.Drawable.IcMediaPlay)
            .SetOngoing(true)
            .Build();
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            StartForeground(1, notification, ForegroundService.TypeMediaPlayback);
        else
            StartForeground(1, notification);

        var powerManager = (PowerManager?)GetSystemService(PowerService);
        if (_wakeLock is null && powerManager is not null)
        {
            _wakeLock = powerManager.NewWakeLock(WakeLockFlags.Partial, $"{PackageName}:Playback");
            _wakeLock?.Acquire();
        }
        return StartCommandResult.NotSticky;
    }

    private void EnsureNotificationChannel()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
            return;
        var manager = (NotificationManager?)GetSystemService(NotificationService);
        manager?.CreateNotificationChannel(new NotificationChannel(ChannelId, Services.LocalText.T("音樂播放"), NotificationImportance.Low));
    }

    public override void OnDestroy()
    {
        if (_wakeLock?.IsHeld == true)
            _wakeLock.Release();
        _wakeLock = null;
        base.OnDestroy();
    }

    public override IBinder? OnBind(Intent? intent) => null;
}
