using EvidenceFit.Api.Access;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceFit.Api.Controllers;

public sealed class OpenLinkInput
{
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(2000)]
    public string Url { get; set; } = "";
}

/// <summary>
/// Opens a link (a cited paper, a licence) in the person's own web browser. The app's window is not a browser:
/// it has no address bar or back button, so outside pages must not open inside it.
/// Only http and https addresses are accepted, so this cannot be used to start programs or open files.
/// </summary>
[ApiController]
[Route("api/shell")]
[DesktopOnly]
public sealed class ShellController(ILogger<ShellController> log) : ControllerBase
{
    [HttpPost("open")]
    public IActionResult Open(OpenLinkInput input)
    {
        if (!Uri.TryCreate(input.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return Problem(title: "Only web addresses (http or https) can be opened.", statusCode: StatusCodes.Status400BadRequest);
        try
        {
            // UseShellExecute hands the address to the system: the default browser on Windows, "open" on macOS,
            // xdg-open on Linux.
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return NoContent();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            log.LogWarning(ex, "Could not open a link in the browser");
            return Problem(title: "The link could not be opened in your browser.", statusCode: StatusCodes.Status500InternalServerError);
        }
    }
}
