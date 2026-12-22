namespace EvidenceFit.App.Bridge;

/// <summary>
/// What the request router needs from the app around it (the Android app's MauiShell.cs). Kept as an interface so
/// the router has no MAUI dependency and the ordinary test suite can run it.
/// </summary>
public interface IAppShell
{
    /// <summary>Opens an http(s) address in the phone's own browser (cited papers, licence pages).</summary>
    Task OpenLinkAsync(Uri uri);

    /// <summary>A text file packaged with the app (for example "licenses/index.json"), or null if it is missing.</summary>
    Task<string?> ReadPackagedTextAsync(string relativePath);
}
