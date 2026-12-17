using System.Text.Json.Nodes;

namespace EvidenceFit.Core.Tests;

/// <summary>Keeps licenses/index.json and licenses/texts in step (licenses/README.md, Apache 2.0 duties 1 and 2).</summary>
public sealed class LicenseInventoryTests
{
    private static string Folder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "licenses", "index.json"))) return Path.Combine(dir.FullName, "licenses");
        throw new DirectoryNotFoundException("licenses/index.json not found above the test folder.");
    }

    private static List<JsonNode> Components() => JsonNode.Parse(File.ReadAllText(Path.Combine(Folder(), "index.json")))!["components"]!.AsArray().Select(c => c!).ToList();

    [Fact]
    public void Every_listed_file_exists_and_every_file_is_listed()
    {
        var listed = Components().SelectMany(c => c["files"]!.AsArray().Select(f => f!.GetValue<string>())).ToHashSet();
        var present = Directory.GetFiles(Path.Combine(Folder(), "texts")).Select(Path.GetFileName).ToHashSet();
        Assert.Empty(listed.Except(present!));
        Assert.Empty(present.Except(listed)!);
    }

    [Fact]
    public void Every_component_names_its_licence_copyright_and_source()
    {
        Assert.All(Components(), c =>
        {
            foreach (var key in new[] { "name", "version", "license", "copyright", "url" })
                Assert.False(string.IsNullOrWhiteSpace(c[key]?.GetValue<string>()), $"{c["name"]} has no {key}");
        });
    }

    [Fact]
    public void The_full_Apache_licence_text_ships_and_Apache_projects_include_it()
    {
        var apache = File.ReadAllText(Path.Combine(Folder(), "Apache-2.0.txt"));
        Assert.Contains("Apache License", apache);
        Assert.Contains("Version 2.0, January 2004", apache);
        foreach (var c in Components().Where(c => c["license"]!.GetValue<string>() == "Apache-2.0"))
            Assert.Contains(c["files"]!.AsArray(), f => File.ReadAllText(Path.Combine(Folder(), "texts", f!.GetValue<string>())).Contains("Apache License"));
    }

    /// <summary>ADR-023: EvidenceFit's own licence and notice, at the repository root and in the shipped copy.</summary>
    [Fact]
    public void EvidenceFit_is_Apache_licensed_and_its_notice_copy_matches()
    {
        var root = Directory.GetParent(Folder())!.FullName;
        Assert.Equal(File.ReadAllText(Path.Combine(Folder(), "Apache-2.0.txt")), File.ReadAllText(Path.Combine(root, "LICENSE")));
        var notice = File.ReadAllText(Path.Combine(root, "NOTICE"));
        Assert.Equal(notice, File.ReadAllText(Path.Combine(Folder(), "NOTICE.txt")));
        Assert.Contains("Copyright 2026 JPrezioso29", notice);
        var app = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Folder(), "index.json")))!["app"]!;
        Assert.Equal("Apache-2.0", app["license"]!.GetValue<string>());
    }
}
