using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace SingAlong.Mobile;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Do not restore a stale MAUI navigation fragment after an APK update.
        // Restoring the old container can reference a generated Android resource
        // such as "labeled" that is no longer the current fragment host.
        base.OnCreate(null);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        AndroidFolderPicker.HandleResult(this, requestCode, resultCode, data);
    }
}
