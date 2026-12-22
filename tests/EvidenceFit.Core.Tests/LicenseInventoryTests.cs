using System.Text.Json.Nodes;

namespace EvidenceFit.Core.Tests;

/// <summary>
/// Keeps the licence lists (licenses/index.json for the desktop app, licenses/android/index.json for the Android app)
/// and licenses/texts in step (licenses/README.md, Apache 2.0 duties 1 and 2).
/// </summary>
public sealed class LicenseInventoryTests
{
    private static string Folder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "licenses", "index.json"))) return Path.Combine(dir.FullName, "licenses");
        throw new DirectoryNotFoundException("licenses/index.json not found above the test folder.");
    }

    /// <summary>The desktop app's list, and the Android app's (it bundles MAUI and AndroidX instead of Photino).</summary>
    public static TheoryData<string> Indexes => new() { "index.json", Path.Combine("android", "index.json") };

    private static List<JsonNode> Components(string index) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Folder(), index)))!["components"]!.AsArray().Select(c => c!).ToList();

    /// <summary>Apache-2.0.txt and NOTICE.txt sit in the folder itself; every other file in texts/.</summary>
    private static string PathOf(string file) =>
        file is "Apache-2.0.txt" or "NOTICE.txt" ? Path.Combine(Folder(), file) : Path.Combine(Folder(), "texts", file);

    private static IEnumerable<string> Files(JsonNode component) => component["files"]!.AsArray().Select(f => f!.GetValue<string>());

    [Theory]
    [MemberData(nameof(Indexes))]
    public void Every_listed_file_exists(string index)
    {
        Assert.All(Components(index).SelectMany(Files), f => Assert.True(File.Exists(PathOf(f)), $"{index} lists {f}, which is missing"));
    }

    [Fact]
    public void Every_file_in_texts_is_listed_by_one_of_the_apps()
    {
        var listed = new[] { "index.json", Path.Combine("android", "index.json") }.SelectMany(i => Components(i).SelectMany(Files)).ToHashSet();
        var present = Directory.GetFiles(Path.Combine(Folder(), "texts")).Select(f => Path.GetFileName(f)!);
        Assert.Empty(present.Except(listed));
    }

    [Theory]
    [MemberData(nameof(Indexes))]
    public void Every_component_names_its_licence_copyright_and_source(string index)
    {
        Assert.All(Components(index), c =>
        {
            foreach (var key in new[] { "name", "version", "license", "copyright", "url" })
                Assert.False(string.IsNullOrWhiteSpace(c[key]?.GetValue<string>()), $"{c["name"]} has no {key}");
        });
    }

    [Theory]
    [MemberData(nameof(Indexes))]
    public void The_full_Apache_licence_text_ships_and_Apache_projects_include_it(string index)
    {
        var apache = File.ReadAllText(Path.Combine(Folder(), "Apache-2.0.txt"));
        Assert.Contains("Apache License", apache);
        Assert.Contains("Version 2.0, January 2004", apache);
        foreach (var c in Components(index).Where(c => c["license"]!.GetValue<string>().StartsWith("Apache-2.0")))
            Assert.Contains(Files(c), f => File.ReadAllText(PathOf(f)).Contains("Apache License"));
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
