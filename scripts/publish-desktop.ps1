# Builds the desktop app for Windows, Linux and macOS, ready to share (docs/DECISIONS.md, ADR-020 and ADR-021).
# Everything is built on this Windows PC; no Mac or Linux machine is needed to build. Free: uses only the .NET SDK
# and the Node.js that ships with Visual Studio.
#
#   .\scripts\publish-desktop.ps1                              # every platform; exports the evidence from MongoDB first
#   .\scripts\publish-desktop.ps1 -SkipExport                  # ship the evidence compiled into the app instead
#   .\scripts\publish-desktop.ps1 -Runtime win-x64             # one platform
#
# Result, in artifacts\desktop\:
#   EvidenceFit-<version>-win-x64.zip          unzip, run EvidenceFit.exe (Windows 10/11 already have WebView2)
#   EvidenceFit-<version>-linux-x64.tar.gz     see README-LINUX.txt inside (needs WebKitGTK 4.1)
#   EvidenceFit-<version>-osx-arm64.tar.gz     Apple Silicon Macs; see README-MAC.txt inside
#   EvidenceFit-<version>-osx-x64.tar.gz       Intel Macs
# and one unpacked folder per platform beside them. Every build includes .NET, so users install nothing else.
param(
    [switch]$SkipExport,
    [string[]]$Runtime = @("win-x64", "linux-x64", "osx-arm64", "osx-x64"),
    [string]$OutDir = "$PSScriptRoot\..\artifacts\desktop"
)
$ErrorActionPreference = "Stop"
$root = Resolve-Path "$PSScriptRoot\.."
$project = "$root\src\EvidenceFit.Desktop\EvidenceFit.Desktop.csproj"
$version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1

# 1. The React app. Node.js from PATH, or the copy bundled with Visual Studio.
$node = (Get-Command node -ErrorAction SilentlyContinue).Source
if (-not $node) {
    $vsNode = Get-ChildItem "C:\Program Files\Microsoft Visual Studio\*\*\MSBuild\Microsoft\VisualStudio\NodeJs\node.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $vsNode) { throw "Node.js not found. Install Node.js or the Visual Studio Node.js workload." }
    $node = $vsNode.FullName
}
# The API project references the React project, whose publish step calls npm: make it findable.
$env:PATH = "$(Split-Path $node);$env:PATH"
Push-Location "$root\src\evidencefit.client"
try {
    & $node node_modules/vite/bin/vite.js build
    if ($LASTEXITCODE -ne 0) { throw "The React build failed." }
} finally { Pop-Location }

# 2. The evidence bundle, shared by every platform.
if (-not $SkipExport) { & "$PSScriptRoot\export-evidence.ps1" }

# 3. Each platform: publish self-contained (includes .NET), then pack (package-desktop.cs keeps the
#    executable mark macOS and Linux need, and builds the macOS .app bundle).
foreach ($rid in $Runtime) {
    $folder = Join-Path $OutDir $rid
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    dotnet publish $project -c Release -r $rid --self-contained -o $folder
    if ($LASTEXITCODE -ne 0) { throw "Publish for $rid failed." }
    dotnet run "$PSScriptRoot\package-desktop.cs" -- $rid $folder $OutDir $version
    if ($LASTEXITCODE -ne 0) { throw "Packing $rid failed." }
}
Write-Host "Done. Packages are in $(Resolve-Path $OutDir)"
