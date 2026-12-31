using Android.App;
using Android.Content;
using Uri = Android.Net.Uri;
using Microsoft.Maui.ApplicationModel;

namespace SingAlong.Mobile;

internal static class AndroidFolderPicker
{
    private const int RequestCode = 7412;
    private static TaskCompletionSource<Uri?>? _completion;

    public static Task<Uri?> PickAsync()
    {
        var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("找不到目前的 Android Activity。");
        _completion = new TaskCompletionSource<Uri?>(TaskCreationOptions.RunContinuationsAsynchronously);

        var intent = new Intent(Intent.ActionOpenDocumentTree);
        intent.AddFlags(ActivityFlags.GrantReadUriPermission
            | ActivityFlags.GrantWriteUriPermission
            | ActivityFlags.GrantPersistableUriPermission
            | ActivityFlags.GrantPrefixUriPermission);
        activity.StartActivityForResult(intent, RequestCode);

        return _completion.Task;
    }

    public static void HandleResult(Activity activity, int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode != RequestCode || _completion is null)
            return;

        Uri? uri = null;
        if (resultCode == Result.Ok && data?.Data is not null)
        {
            uri = data.Data;
            var flags = data.Flags & (ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
            try
            {
                if ((data.Flags & ActivityFlags.GrantPersistableUriPermission) == 0 || flags == 0)
                    throw new InvalidOperationException("Android 未提供可保存的資料夾授權，請重新選擇資料夾。");
                var resolver = activity.ContentResolver
                    ?? throw new InvalidOperationException("無法確認 Android 資料夾授權。");
                resolver.TakePersistableUriPermission(uri, flags);
                if (!HasPersistedAccess(uri))
                    throw new InvalidOperationException("資料夾授權未成功保存，請重新選擇資料夾。");
            }
            catch (Exception ex)
            {
                _completion.TrySetException(ex);
                _completion = null;
                return;
            }
        }

        _completion.TrySetResult(uri);
        _completion = null;
    }

    public static bool HasPersistedAccess(Uri treeUri)
    {
        var permissions = Android.App.Application.Context.ContentResolver?.PersistedUriPermissions;
        return permissions?.Any(permission => permission.Uri?.Equals(treeUri) == true
            && permission.IsReadPermission && permission.IsWritePermission) == true;
    }
}
