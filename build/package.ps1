<#
.SYNOPSIS
  Builds the Orbit helper, packages the UXP plugin and compiles the Windows installer.

.PARAMETER Version
  Semantic version, e.g. 0.1.0 or 0.2.0-beta.1.

.PARAMETER AllowMissingHelper
  CI only: if the helper project does not exist yet, stage a placeholder so the
  installer script can still be compiled and checked.
#>
param(
  [Parameter(Mandatory = $true)][string]$Version,
  [string]$HelperProject = "src/Orbit.Helper/Orbit.Helper.csproj",
  [string]$PluginDir = "plugin",
  [string]$Runtime = "win-x64",
  [switch]$AllowMissingHelper
)

$ErrorActionPreference = "Stop"
$root  = Resolve-Path (Join-Path $PSScriptRoot "..")
$out   = Join-Path $root "out"
$stage = Join-Path $out "stage"
$dist  = Join-Path $out "dist"

Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path "$stage/helper", "$stage/plugin", $dist | Out-Null

# 1. Helper app -----------------------------------------------------------
$helperPath = Join-Path $root $HelperProject
if (Test-Path $helperPath) {
  # Numeric part only for assembly/file version (e.g. 0.2.0-beta.1 -> 0.2.0).
  $numeric = ($Version -split '-')[0]
  dotnet publish $helperPath -c Release -r $Runtime --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:Version=$Version -p:FileVersion=$numeric -p:AssemblyVersion=$numeric `
    -o "$stage/helper"
  if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
  Get-ChildItem "$stage/helper" -Filter *.pdb | Remove-Item
} elseif ($AllowMissingHelper) {
  Write-Warning "Helper project not found at $HelperProject; staging a placeholder (CI check only)."
  Set-Content "$stage/helper/Orbit.exe" "placeholder"
} else {
  throw "Helper project not found at $HelperProject. Nothing to release yet."
}

# 2. UXP plugin (.ccx is a zip of the plugin folder) ------------------------
$pluginPath = Join-Path $root $PluginDir
if (Test-Path (Join-Path $pluginPath "manifest.json")) {
  $ccxZip = Join-Path $out "Orbit.zip"
  # Copy the plugin, leaving out the developer README, and stamp the release version
  # (numeric part only; UXP manifests need x.y.z) so Creative Cloud sees upgrades.
  $pluginStage = Join-Path $out "plugin-src"
  New-Item -ItemType Directory -Force -Path $pluginStage | Out-Null
  Get-ChildItem $pluginPath | Where-Object Name -ne "README.md" | Copy-Item -Destination $pluginStage -Recurse
  $manifestPath = Join-Path $pluginStage "manifest.json"
  $numericVersion = ($Version -split '-')[0]
  (Get-Content $manifestPath -Raw) -replace '"version"\s*:\s*"[^"]*"', ('"version": "' + $numericVersion + '"') |
    Set-Content $manifestPath -Encoding utf8NoBOM -NoNewline
  # manifest.json must sit at the root of the .ccx.
  Compress-Archive -Path (Join-Path $pluginStage "*") -DestinationPath $ccxZip -Force
  Move-Item $ccxZip "$stage/plugin/Orbit.ccx"
  Copy-Item "$stage/plugin/Orbit.ccx" (Join-Path $dist "Orbit-$Version.ccx")

  # The same panel unpacked, for UXP Developer Tool (Add Plugin > manifest.json) when the
  # Creative Cloud install does not work: installed as {app}\panel and attached to releases.
  Copy-Item $pluginStage "$stage/panel" -Recurse
  Compress-Archive -Path (Join-Path $pluginStage "*") -DestinationPath (Join-Path $dist "Orbit-panel-$Version.zip") -Force
} else {
  Write-Warning "No $PluginDir/manifest.json; the installer will not include the Premiere Pro panel."
}

# 3. Installer ----------------------------------------------------------------
$iscc = Get-Command iscc.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
if (-not $iscc) {
  $iscc = Get-ChildItem "${env:ProgramFiles(x86)}\Inno Setup *\ISCC.exe", "$env:ProgramFiles\Inno Setup *\ISCC.exe" `
    -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $iscc) { throw "Inno Setup compiler (ISCC.exe) not found. Install it with: choco install innosetup" }

& $iscc "/DAppVersion=$Version" "/DSourceDir=$stage" "/DOutputDir=$dist" (Join-Path $root "installer/Orbit.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed" }

# 4. Portable zip -------------------------------------------------------------
Compress-Archive -Path "$stage/*" -DestinationPath (Join-Path $dist "Orbit-$Version-$Runtime-portable.zip") -Force

# 5. Checksums ----------------------------------------------------------------
Push-Location $dist
Get-ChildItem -File | Where-Object Name -ne "SHA256SUMS.txt" | ForEach-Object {
  "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name
} | Set-Content "SHA256SUMS.txt" -Encoding ascii
Pop-Location

Write-Host "Artifacts:"
Get-ChildItem $dist | Format-Table Name, Length
