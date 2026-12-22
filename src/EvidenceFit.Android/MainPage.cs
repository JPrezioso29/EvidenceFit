namespace EvidenceFit.Android;

/// <summary>
/// The whole app on screen: a HybridWebView showing the React screens from Resources/Raw/wwwroot (the build copies
/// src/evidencefit.client/dist there, EvidenceFit.Android.csproj). The screens call <see cref="JsBridge"/>'s public
/// methods through window.HybridWebView.InvokeDotNet.
/// </summary>
public sealed class MainPage : ContentPage
{
    private readonly HybridWebView _web;

    public MainPage(JsBridge bridge)
    {
        _web = new HybridWebView { HybridRoot = "wwwroot", DefaultFile = "index.html" };
        _web.SetInvokeJavaScriptTarget(bridge);
        _web.HandlerChanged += (_, _) =>
        {
            // The page's confirm questions need a dialog handler, or Android answers "Cancel" without showing them.
            if (_web.Handler?.PlatformView is global::Android.Webkit.WebView web) web.SetWebChromeClient(new PageDialogs());
        };
        Content = _web;

        // Since .NET 10 a MAUI page on Android is drawn edge to edge, under the status bar and the navigation bar.
        // The screens are an ordinary web page with a header at the top, so keep the whole page clear of the bars
        // and of the on-screen keyboard (found on the Android 16 emulator: the clock overlapped the header).
        SafeAreaEdges = SafeAreaEdges.All;
    }

    /// <summary>Android's back button goes back a screen inside the app, and leaves the app only from the first one.</summary>
    protected override bool OnBackButtonPressed()
    {
        if (_web.Handler?.PlatformView is global::Android.Webkit.WebView web && web.CanGoBack())
        {
            web.GoBack();
            return true;
        }
        return base.OnBackButtonPressed();
    }
}
