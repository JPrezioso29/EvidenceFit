// Packs a published desktop app (scripts/publish-desktop.ps1) into the file people download (ADR-021).
// A .NET 10 file-based program: run it with
//
//   dotnet run scripts/package-desktop.cs -- <runtime> <publish folder> <output folder> <version>
//
//   win-x64              -> EvidenceFit-<version>-win-x64.zip      (the folder, zipped)
//   linux-x64            -> EvidenceFit-<version>-linux-x64.tar.gz (the folder, plus a menu-entry script)
//   osx-x64 / osx-arm64  -> EvidenceFit-<version>-osx-*.tar.gz     (EvidenceFit.app, a macOS app bundle)
//
// Why a program and not Windows' own zip or tar: on macOS and Linux a program only starts if its file is marked
// executable. Windows has no such mark, so archives made there lose it. This writes it explicitly (0755) for
// every native program, and tar.gz keeps it on both systems.

using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

if (args.Length != 4)
{
    Console.Error.WriteLine("Usage: dotnet run scripts/package-desktop.cs -- <runtime> <publish folder> <output folder> <version>");
    return 1;
}

var (runtime, publishDir, outDir, version) = (args[0], Path.GetFullPath(args[1]), Path.GetFullPath(args[2]), args[3]);
Directory.CreateDirectory(outDir);
var name = $"EvidenceFit-{version}-{runtime}";

if (runtime.StartsWith("win-"))
{
    var zip = Path.Combine(outDir, name + ".zip");
    File.Delete(zip);
    ZipFile.CreateFromDirectory(publishDir, zip, CompressionLevel.Optimal, includeBaseDirectory: false);
    Console.WriteLine(zip);
    return 0;
}

// Files in the archive: (path inside the archive, content, executable?)
var files = new List<(string Path, Func<Stream> Open, bool Executable)>();
void AddFolder(string root, string prefix)
{
    foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
    {
        var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
        files.Add(($"{prefix}{relative}", () => File.OpenRead(file), IsNativeProgram(file)));
    }
}
void AddText(string path, string text, bool executable = false) =>
    files.Add((path, () => new MemoryStream(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n"))), executable));

if (runtime.StartsWith("linux-"))
{
    AddFolder(publishDir, "EvidenceFit/");
    AddText("EvidenceFit/add-to-menu.sh", LinuxMenuScript, executable: true);
    AddText("EvidenceFit/README-LINUX.txt", LinuxReadme);
}
else if (runtime.StartsWith("osx-"))
{
    // A macOS app is a folder named *.app: the program and its files in Contents/MacOS, the icon in
    // Contents/Resources, and Info.plist describing it.
    AddFolder(publishDir, "EvidenceFit.app/Contents/MacOS/");
    files.Add(("EvidenceFit.app/Contents/Resources/evidencefit.icns", () => File.OpenRead(Path.Combine(publishDir, "Assets", "evidencefit.icns")), false));
    AddText("EvidenceFit.app/Contents/Info.plist", InfoPlist(version));
    AddText("README-MAC.txt", MacReadme);
}
else
{
    Console.Error.WriteLine($"Unknown runtime {runtime}");
    return 1;
}

var tarGz = Path.Combine(outDir, name + ".tar.gz");
using (var output = File.Create(tarGz))
using (var gzip = new GZipStream(output, CompressionLevel.Optimal))
using (var tar = new TarWriter(gzip, TarEntryFormat.Pax))
{
    var directories = new HashSet<string>();
    foreach (var (path, open, executable) in files)
    {
        // Directory entries first, so extractors create them with normal permissions (0755).
        var parts = path.Split('/');
        for (var i = 1; i < parts.Length; i++)
        {
            var dir = string.Join('/', parts[..i]) + "/";
            if (directories.Add(dir))
                tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, dir) { Mode = Rwxr_xr_x });
        }
        using var content = open();
        tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, path)
        {
            Mode = executable ? Rwxr_xr_x : UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead,
            DataStream = content,
        });
    }
}
Console.WriteLine(tarGz);
return 0;

// A native program (ELF on Linux, Mach-O on macOS) with no file extension: the app and .NET's createdump.
// Libraries (.so, .dylib) are loaded, not started, so they need no executable mark.
static bool IsNativeProgram(string file)
{
    if (Path.HasExtension(file)) return false;
    Span<byte> magic = stackalloc byte[4];
    using var s = File.OpenRead(file);
    if (s.Read(magic) < 4) return false;
    return (magic[0] == 0x7F && magic[1] == (byte)'E' && magic[2] == (byte)'L' && magic[3] == (byte)'F')
        || (magic[0] == 0xCF && magic[1] == 0xFA && magic[2] == 0xED && magic[3] == 0xFE)   // Mach-O 64-bit
        || (magic[0] == 0xCA && magic[1] == 0xFE && magic[2] == 0xBA && magic[3] == 0xBE);  // universal
}

static string InfoPlist(string version) => $"""
    <?xml version="1.0" encoding="UTF-8"?>
    <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
    <plist version="1.0">
    <dict>
      <key>CFBundleName</key><string>EvidenceFit</string>
      <key>CFBundleDisplayName</key><string>EvidenceFit</string>
      <key>CFBundleIdentifier</key><string>app.evidencefit.desktop</string>
      <key>CFBundleExecutable</key><string>EvidenceFit</string>
      <key>CFBundleIconFile</key><string>evidencefit.icns</string>
      <key>CFBundlePackageType</key><string>APPL</string>
      <key>CFBundleShortVersionString</key><string>{version}</string>
      <key>CFBundleVersion</key><string>{version}</string>
      <key>LSMinimumSystemVersion</key><string>15.0</string>
      <key>NSHighResolutionCapable</key><true/>
      <key>NSHumanReadableCopyright</key><string>Copyright 2026 JPrezioso29. Apache License 2.0.</string>
      <!-- The window shows the app from http://127.0.0.1 on this Mac. App Transport Security blocks plain
           http unless local addresses are allowed; nothing else is. -->
      <key>NSAppTransportSecurity</key>
      <dict><key>NSAllowsLocalNetworking</key><true/></dict>
    </dict>
    </plist>
    """;

partial class Program
{
    const UnixFileMode Rwxr_xr_x = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    const string LinuxMenuScript = """
        #!/bin/sh
        # Adds EvidenceFit to your applications menu (for your user only; no administrator rights needed).
        # Run it again after moving this folder.
        set -e
        here="$(cd "$(dirname "$0")" && pwd)"
        mkdir -p "$HOME/.local/share/applications"
        cat > "$HOME/.local/share/applications/evidencefit.desktop" <<EOF
        [Desktop Entry]
        Type=Application
        Name=EvidenceFit
        Comment=Evidence-based workout planning and tracking
        Exec="$here/EvidenceFit"
        Icon=$here/Assets/evidencefit.png
        Terminal=false
        Categories=Utility;Sports;
        EOF
        echo "Added EvidenceFit to your applications menu."
        """;

    const string LinuxReadme = """
        EvidenceFit for Linux (64-bit Intel/AMD)

        Start it:   ./EvidenceFit
        Add it to your applications menu:   ./add-to-menu.sh

        It needs WebKitGTK 4.1, GTK 3 and libnotify, which most desktop Linux systems already have. If it does not
        start, install them:
          Ubuntu 22.04 or newer, Debian 13 or newer:   sudo apt install libwebkit2gtk-4.1-0 libgtk-3-0 libnotify4
          Fedora:                                      sudo dnf install webkit2gtk4.1 gtk3 libnotify

        Your data is stored in ~/Documents/EvidenceFit (or ~/EvidenceFit if there is no Documents folder).
        The "Your data" page in the app shows the exact place and makes backups.
        The licences of the open-source software included are in the licenses folder.
        """;

    const string MacReadme = """
        EvidenceFit for macOS (15 Sequoia or newer)

        1. Drag EvidenceFit.app into your Applications folder.
        2. The first time, macOS says it cannot check the app for malicious software, because the app is not
           notarized by Apple (that needs a paid Apple developer membership). To open it anyway:
           open System Settings > Privacy & Security, scroll down to the message about EvidenceFit, and click
           "Open Anyway". This is needed once.

        Your data is stored in Documents/EvidenceFit. The "Your data" page in the app shows the exact place and
        makes backups. The licences of the open-source software included are in
        EvidenceFit.app/Contents/MacOS/licenses.
        """;
}
