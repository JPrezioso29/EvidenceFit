using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceFit.Api.Controllers;

/// <summary>
/// The "Open-source licences" screen's data: the licences folder that ships next to the program (licenses/README.md).
/// Public, like the app's own files, because licence terms must be readable without signing in.
/// </summary>
[ApiController]
[Route("api/licenses")]
[AllowAnonymous]
public sealed class LicensesController : ControllerBase
{
    private static string Folder => Path.Combine(AppContext.BaseDirectory, "licenses");

    [HttpGet]
    public IActionResult Index()
    {
        var index = Path.Combine(Folder, "index.json");
        return System.IO.File.Exists(index)
            ? PhysicalFile(index, "application/json")
            : Problem(title: "The licences folder is missing from this build.", statusCode: StatusCodes.Status500InternalServerError);
    }

    /// <summary>
    /// One licence text. Only names listed in index.json are served: the Apache 2.0 text and EvidenceFit's own
    /// NOTICE.txt from this folder, every third-party file from texts/.
    /// </summary>
    [HttpGet("{name}")]
    public IActionResult Text(string name)
    {
        if (!AllowedNames().Contains(name)) return NotFound();
        var path = TopLevel.Contains(name) ? Path.Combine(Folder, name) : Path.Combine(Folder, "texts", name);
        return System.IO.File.Exists(path) ? PhysicalFile(path, "text/plain; charset=utf-8") : NotFound();
    }

    private static readonly HashSet<string> TopLevel = new(StringComparer.Ordinal) { "Apache-2.0.txt", "NOTICE.txt" };

    private static HashSet<string> AllowedNames()
    {
        var names = new HashSet<string>(TopLevel, StringComparer.Ordinal);
        var index = Path.Combine(Folder, "index.json");
        if (!System.IO.File.Exists(index)) return names;
        var root = JsonNode.Parse(System.IO.File.ReadAllText(index));
        foreach (var c in root?["components"]?.AsArray() ?? [])
            foreach (var f in c?["files"]?.AsArray() ?? [])
                if (f?.GetValue<string>() is { } n) names.Add(n);
        return names;
    }
}
