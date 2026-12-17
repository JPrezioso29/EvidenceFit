# Starts a packaged desktop app and checks it from outside (docs/DECISIONS.md, ADR-021). Used by CI on GitHub's
# Windows, Linux and macOS machines, which is how the Linux and Mac builds get run without owning those systems.
#
#   ./scripts/smoke-test-desktop.ps1 -Package artifacts/desktop/EvidenceFit-0.1.0-linux-x64.tar.gz
#
# Passes when: the app starts and stays running with its window open, serves the screens, serves the
# licences, and refuses data requests that lack the launch secret. Uses a temporary data folder and does not
# contact PubMed. On Linux without a display it runs under xvfb-run (a virtual screen).
param([Parameter(Mandatory)][string]$Package)
$ErrorActionPreference = "Stop"

# Status and body of a GET, without throwing on 4xx (works in Windows PowerShell 5.1 and PowerShell 7).
function Get-Page([string]$url) {
    try {
        $r = Invoke-WebRequest $url -UseBasicParsing -MaximumRedirection 0
        return @{ Status = [int]$r.StatusCode; Content = [string]$r.Content }
    } catch {
        if ($_.Exception.Response) { return @{ Status = [int]$_.Exception.Response.StatusCode; Content = "" } }
        throw
    }
}

$work = Join-Path ([IO.Path]::GetTempPath()) ("evidencefit-smoke-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory $work | Out-Null
try {
    # Unpack as a user would. tar keeps the executable mark on macOS and Linux.
    if ($Package.EndsWith(".zip")) { Expand-Archive $Package -DestinationPath "$work/app" }
    else { New-Item -ItemType Directory "$work/app" | Out-Null; tar -xzf $Package -C "$work/app"; if ($LASTEXITCODE) { throw "tar failed" } }

    $exe = @("$work/app/EvidenceFit.exe", "$work/app/EvidenceFit/EvidenceFit", "$work/app/EvidenceFit.app/Contents/MacOS/EvidenceFit") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $exe) { throw "No EvidenceFit program found in the package." }

    $appArgs = @("--Local:DataDirectory=$work/data", "--Evidence:VerifyOnStartup=false")
    $file, $argList = $exe, $appArgs
    if ($IsLinux -and -not $env:DISPLAY) { $file, $argList = "xvfb-run", (@("-a", $exe) + $appArgs) }
    $proc = Start-Process $file -ArgumentList $argList -PassThru -RedirectStandardOutput "$work/out.txt" -RedirectStandardError "$work/err.txt"

    $address = $null
    for ($i = 0; $i -lt 120 -and -not $address; $i++) {
        Start-Sleep -Milliseconds 500
        if ($proc.HasExited) { break }
        $line = Get-Content "$work/out.txt" -ErrorAction SilentlyContinue | Select-String "listening on (http://\S+)" | Select-Object -First 1
        if ($line) { $address = $line.Matches[0].Groups[1].Value }
    }
    if (-not $address) {
        Get-Content "$work/out.txt", "$work/err.txt" -ErrorAction SilentlyContinue | Write-Host
        throw "The app did not start (exited: $($proc.HasExited))."
    }
    Write-Host "Started: $address"

    $page = Get-Page "$address/"
    if ($page.Status -ne 200 -or $page.Content -notmatch 'id="root"') { throw "The screens were not served ($($page.Status))." }
    $licences = Get-Page "$address/api/licenses"
    if ($licences.Status -ne 200 -or $licences.Content -notmatch "Photino") { throw "The licences were not served ($($licences.Status))." }
    $data = Get-Page "$address/api/profiles"
    if ($data.Status -ne 401) { throw "Data was not refused without the launch secret ($($data.Status))." }

    # The window itself: a missing system library (WebKitGTK on Linux) crashes the app shortly after start.
    Start-Sleep -Seconds 5
    if ($proc.HasExited) {
        Get-Content "$work/err.txt" -ErrorAction SilentlyContinue | Write-Host
        throw "The app stopped after starting; see the errors above."
    }
    Write-Host "Smoke test passed: $(Split-Path $Package -Leaf)"
}
finally {
    if ($proc -and -not $proc.HasExited) {
        if ($IsLinux) { & pkill -f "$work/app" } else { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
    }
    Start-Sleep -Seconds 1
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
