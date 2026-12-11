# Usage: .\release.ps1 -Version 1.0.1
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Remove-Item "$root\publish" -Recurse -Force -ErrorAction SilentlyContinue
# self-contained: bundles the .NET runtime so users never get a ".NET required" prompt
dotnet publish "$root\src" -c Release -r win-x64 --self-contained true -p:Version=$Version -p:DebugType=none -o "$root\publish"
# Download previous releases (if any) so Velopack can build delta packages
if (Test-Path "$root\Releases") { } else { New-Item -ItemType Directory "$root\Releases" | Out-Null }
vpk pack --packId IslamicBrowser --packTitle "Islamic Browser" --packVersion $Version `
  --packDir "$root\publish" --mainExe IslamicBrowser.exe --outputDir "$root\Releases" `
  --icon "$root\src\app.ico" --framework webview2
Write-Host "`nDone. Upload everything in $root\Releases to your update source (GitHub Release)."
