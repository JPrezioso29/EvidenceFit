# Writes the evidence bundle the installed app ships with (docs/DECISIONS.md, ADR-020):
# sources, claims (not retired ones), the developer's rules and the exercise catalog, from the server's MongoDB.
# Personal data is never exported. Run before every desktop release; publish-desktop.ps1 runs it for you.
#
#   .\scripts\export-evidence.ps1                      # from the "evidencefit" database in appsettings.json
#   .\scripts\export-evidence.ps1 -Database other_db
param(
    [string]$Database = "",
    [string]$OutFile = "$PSScriptRoot\..\src\EvidenceFit.Desktop\evidence.json"
)
$ErrorActionPreference = "Stop"
if ($Database) { $env:Mongo__Database = $Database }
# No PubMed check during an export: the bundle carries each source's last check result as it is.
$env:Evidence__VerifyOnStartup = "false"
dotnet run --project "$PSScriptRoot\..\src\EvidenceFit.Api" --no-launch-profile -- --export-evidence $OutFile
if ($LASTEXITCODE -ne 0) { throw "Export failed. Is MongoDB running?" }
