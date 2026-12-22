using EvidenceFit.App.Bridge;

namespace EvidenceFit.Android;

/// <summary>What the request router needs from the phone: the browser, and files packaged with the app.</summary>
public sealed class MauiShell : IAppShell
{
    public Task OpenLinkAsync(Uri uri) =>
        MainThread.InvokeOnMainThreadAsync(() => Browser.Default.OpenAsync(uri, BrowserLaunchMode.External));

    public async Task<string?> ReadPackagedTextAsync(string relativePath)
    {
        try
        {
            await using var stream = await FileSystem.OpenAppPackageFileAsync(relativePath);
            using var reader = new StreamReader(stream);
            return await reader.ReadToEndAsync();
        }
        catch (Exception ex) when (ex is FileNotFoundException or Java.IO.FileNotFoundException)
        {
            return null;
        }
    }
}
