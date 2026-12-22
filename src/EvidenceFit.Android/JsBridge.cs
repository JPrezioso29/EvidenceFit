using EvidenceFit.App.Bridge;
using EvidenceFit.App.Services;
using Microsoft.Extensions.Logging;

namespace EvidenceFit.Android;

/// <summary>
/// The C# methods the screens can call (window.HybridWebView.InvokeDotNet). Each returns the JSON of a
/// <see cref="BridgeResponse"/>, which client.ts reads exactly like an HTTP response.
/// <list type="bullet">
///   <item><c>Request</c>: every ordinary API call, answered by <see cref="AppRequestRouter"/>.</item>
///   <item><c>SaveBackup</c> and <c>RestoreBackup</c>: a web view cannot download or upload files, so these open
///   Android's share sheet and file picker instead (the desktop app uses a download link and a file input).</item>
/// </list>
/// Public methods are callable from the page, so this class has no others.
/// </summary>
public sealed class JsBridge(AppRequestRouter router, IServiceProvider services, ILogger<JsBridge> log)
{
    public async Task<string> Request(string method, string path, string? body) =>
        AppRequestRouter.Serialize(await router.HandleAsync(method, path, body));

    /// <summary>Writes a complete backup and offers it to the share sheet (save to Files, Drive, email...).</summary>
    public async Task<string> SaveBackup()
    {
        try
        {
            using var scope = services.CreateScope();
            var bytes = await scope.ServiceProvider.GetRequiredService<DataService>().BackupAsync(CancellationToken.None);
            var path = Path.Combine(FileSystem.CacheDirectory, DataService.BackupFileName());
            await File.WriteAllBytesAsync(path, bytes);
            await MainThread.InvokeOnMainThreadAsync(() => Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "Save your EvidenceFit backup",
                File = new ShareFile(path, "application/json"),
            }));
            return Reply(204, "");
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Backup failed");
            return Problem(500, "The backup could not be saved.");
        }
    }

    /// <summary>
    /// Lets the person pick a backup file, then replaces all data with it (the current data is copied to the
    /// backups folder first). 204 when they cancel.
    /// </summary>
    public async Task<string> RestoreBackup()
    {
        try
        {
            var picked = await MainThread.InvokeOnMainThreadAsync(() =>
                FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose an EvidenceFit backup" }));
            if (picked is null) return Reply(204, "");

            await using var stream = await picked.OpenReadAsync();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            using var scope = services.CreateScope();
            var result = await scope.ServiceProvider.GetRequiredService<DataService>().RestoreAsync(buffer.ToArray(), CancellationToken.None);
            return Reply(200, AppRequestRouter.Serialize(result));
        }
        catch (InvalidDataException ex)
        {
            return Problem(400, ex.Message);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Restore failed");
            return Problem(500, "The backup could not be restored.");
        }
    }

    private static string Reply(int status, string body) =>
        AppRequestRouter.Serialize(new BridgeResponse(status, status == 204 ? "No Content" : "OK", body));

    private static string Problem(int status, string title) =>
        AppRequestRouter.Serialize(new BridgeResponse(status, "", AppRequestRouter.Serialize(new { title, status })));
}
