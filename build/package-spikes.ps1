<#
.SYNOPSIS
  Publishes the technical spike test build for Windows (wheel, bridge, orbit-beats + UXP test panel).

.PARAMETER Version
  Version string used in file names, e.g. 0.1.0-beta.1.

.PARAMETER OutDir
  Folder that receives the zip and .ccx. The unzipped build stays in out/spikes.
#>
param(
  [Parameter(Mandatory = $true)][string]$Version,
  [string]$OutDir = "out/dist",
  [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $root

$stage = "out/spikes"
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $stage, $OutDir | Out-Null

$numeric = ($Version -split '-')[0]
foreach ($p in "spikes/Orbit.Spikes.Wheel", "spikes/Orbit.Spikes.Bridge", "src/Orbit.Beats.Cli") {
  dotnet publish $p -c Release -r $Runtime --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:Version=$Version -p:FileVersion=$numeric -p:AssemblyVersion=$numeric -o $stage
  if ($LASTEXITCODE -ne 0) { throw "publish $p failed" }
}
Get-ChildItem $stage -Filter *.pdb | Remove-Item
Copy-Item spikes/uxp-plugin "$stage/uxp-plugin" -Recurse
Copy-Item spikes/README.md "$stage/README.md"
Copy-Item docs/beat-markers.md "$stage/beat-markers.md"
Copy-Item LICENSE "$stage/LICENSE.txt"

Compress-Archive -Path "$stage/*" -DestinationPath (Join-Path $OutDir "Orbit-$Version-spikes-$Runtime.zip") -Force

# A .ccx is a zip of the plugin folder, with manifest.json at its root.
$ccxZip = Join-Path $OutDir "OrbitSpike.zip"
Compress-Archive -Path "spikes/uxp-plugin/*" -DestinationPath $ccxZip -Force
Move-Item $ccxZip (Join-Path $OutDir "OrbitSpike-$Version.ccx") -Force
