using Android.App;
using Android.Webkit;

namespace EvidenceFit.Android;

/// <summary>
/// Shows the page's window.confirm and window.alert as Android dialogs. Without this, an Android web view shows
/// nothing and answers "Cancel" to every confirm, so restoring a backup, deleting a profile, removing an exercise
/// and clearing entered sets all silently did nothing. Set on the web view in MainPage.cs.
/// </summary>
internal sealed class PageDialogs : WebChromeClient
{
    public override bool OnJsConfirm(global::Android.Webkit.WebView? view, string? url, string? message, JsResult? result) =>
        Show(message, result, canCancel: true);

    public override bool OnJsAlert(global::Android.Webkit.WebView? view, string? url, string? message, JsResult? result) =>
        Show(message, result, canCancel: false);

    /// <summary>
    /// Always answers the page exactly once: it is stopped at the confirm until then. Back and a tap outside count
    /// as Cancel. True tells Android that the dialog is handled here.
    /// </summary>
    private static bool Show(string? message, JsResult? result, bool canCancel)
    {
        if (result is null || Platform.CurrentActivity is not { IsFinishing: false } activity) return false;

        var dialog = new AlertDialog.Builder(activity);
        dialog.SetMessage(message);
        dialog.SetPositiveButton(global::Android.Resource.String.Ok, (_, _) => result.Confirm());
        if (canCancel) dialog.SetNegativeButton(global::Android.Resource.String.Cancel, (_, _) => result.Cancel());
        dialog.SetOnCancelListener(new OnCancel(result));
        dialog.Show();
        return true;
    }

    private sealed class OnCancel(JsResult result) : Java.Lang.Object, global::Android.Content.IDialogInterfaceOnCancelListener
    {
        void global::Android.Content.IDialogInterfaceOnCancelListener.OnCancel(global::Android.Content.IDialogInterface? dialog) => result.Cancel();
    }
}
