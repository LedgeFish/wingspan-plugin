param(
  [string]$GameDir = "E:\Steam\steamapps\common\Wingspan",
  [string]$ProfileDir = "$env:USERPROFILE\.dsh\profiles\desktop"
)
# NOTE: keep this file ASCII-only. Windows PowerShell 5.1 reads BOM-less .ps1 as
# ANSI, so non-ASCII text in here can break parsing.
$ErrorActionPreference = "Stop"
$Here = Split-Path -Parent $MyInvocation.MyCommand.Path
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Info($m) { Write-Host "[wingspan] $m" }

if (-not (Test-Path -LiteralPath $GameDir)) { throw "Game dir not found: $GameDir (pass -GameDir)" }
$distDll = Join-Path $Here "dist\Doorstop.dll"
if (-not (Test-Path -LiteralPath $distDll)) { throw "Package incomplete: dist\Doorstop.dll missing" }

# 1) game-side injection files
$locked = @()
foreach ($f in @("winhttp.dll", "doorstop_config.ini", "Doorstop.runtimeconfig.json", "Doorstop.dll")) {
  $src = Join-Path "$Here\dist" $f
  $dst = Join-Path $GameDir $f
  try {
    if (Test-Path -LiteralPath $dst) {
      Copy-Item -LiteralPath $dst -Destination ($dst + ".bak-" + (Get-Date -Format "yyyyMMddHHmmss")) -Force -ErrorAction Stop
    }
    Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop
    Info "installed $f"
  } catch {
    $locked += $f
  }
}
if ($locked.Count -gt 0) { Info ("skipped (game running, file locked): " + ($locked -join ", ") + " -- close the game and run again") }
foreach ($f in @("winhttp.dll", "doorstop_config.ini", "Doorstop.runtimeconfig.json", "Doorstop.dll")) {
  if (-not (Test-Path -LiteralPath (Join-Path $GameDir $f))) { throw "Incomplete install: $f not in game dir. Close the game and retry." }
}

# 2) runtime data dir + card DB seed (Steam verify wipes lionfish/)
$lf = Join-Path $GameDir "lionfish"
New-Item -ItemType Directory -Force -Path $lf | Out-Null
$seed = Join-Path $Here "dist\lionfish"
if (Test-Path -LiteralPath $seed) {
  Get-ChildItem -LiteralPath $seed -File | ForEach-Object {
    $dstSeed = Join-Path $lf $_.Name
    if (-not (Test-Path -LiteralPath $dstSeed)) { Copy-Item -LiteralPath $_.FullName -Destination $dstSeed -Force; Info "seeded card db: $($_.Name)" }
  }
}

# 3) pin coreclr path to the newest installed .NET 10 x86 runtime
$ini = Join-Path $GameDir "doorstop_config.ini"
$rt = Get-ChildItem "C:\Program Files (x86)\dotnet\shared\Microsoft.NETCore.App" -Directory -ErrorAction SilentlyContinue |
      Where-Object { $_.Name -like "10.*" } | Sort-Object Name -Descending | Select-Object -First 1
if ($rt) {
  $coreclr = Join-Path $rt.FullName "coreclr.dll"
  if (Test-Path -LiteralPath $coreclr) {
    $iniText = Get-Content -LiteralPath $ini -Raw
    $iniText = [regex]::Replace($iniText, "coreclr_path=.*", "coreclr_path=$coreclr")
    $iniText = [regex]::Replace($iniText, "corlib_dir=.*", "corlib_dir=$($rt.FullName)")
    [IO.File]::WriteAllText($ini, $iniText, (New-Object System.Text.ASCIIEncoding))
    Info "coreclr pinned to $($rt.Name)"
  }
} else { Info "WARNING: .NET 10 runtime not found; injection will fail (install .NET Desktop Runtime 10 x86)" }

# 4) DSH launcher plugin package
$nm = Join-Path $ProfileDir "node_modules"
if (-not (Test-Path -LiteralPath $nm)) { throw "DSH profile not found: $ProfileDir" }
$dstPkg = Join-Path $nm "dsh-wingspan"
if (-not (Test-Path -LiteralPath $dstPkg)) { New-Item -ItemType Directory -Force -Path $dstPkg | Out-Null }
$srcPkg = Join-Path $Here "dsh-wingspan"
$copied = 0
Get-ChildItem -LiteralPath $srcPkg -File -Recurse | ForEach-Object {
  $rel = $_.FullName.Substring($srcPkg.Length).TrimStart("\")
  $dstFile = Join-Path $dstPkg $rel
  $dstDir = Split-Path -Parent $dstFile
  if (-not (Test-Path -LiteralPath $dstDir)) { New-Item -ItemType Directory -Force -Path $dstDir | Out-Null }
  Copy-Item -LiteralPath $_.FullName -Destination $dstFile -Force
  $copied++
}
if ($copied -lt 3) { throw "Plugin copy failed: only $copied files (source $srcPkg)" }
Info "installed DSH plugin dsh-wingspan ($copied files)"

# 5) register MCP server in cordis.patch.yml (idempotent, backup, UTF-8 no BOM)
$patch = Join-Path $ProfileDir "cordis.patch.yml"
if (-not (Test-Path -LiteralPath $patch)) { throw "Missing $patch" }
Copy-Item -LiteralPath $patch -Destination ($patch + ".bak-" + (Get-Date -Format "yyyyMMddHHmmss")) -Force
$lines = @(Get-Content -LiteralPath $patch -Encoding UTF8)
$flat = $lines -join [Environment]::NewLine
if ($flat -notmatch "(?m)^\s+wingspan:\s*$") {
  $idx = -1
  for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match "^\s+servers:\s*$") { $idx = $i; break } }
  if ($idx -lt 0) { throw "No 'servers:' line under mcp-manager in cordis.patch.yml; add the wingspan server by hand" }
  $block = @("      wingspan:", "        transport: streamable-http", "        url: http://127.0.0.1:18081/mcp", "        enabled: true")
  if ($idx -lt $lines.Count - 1) { $lines = @($lines[0..$idx]) + $block + @($lines[($idx + 1)..($lines.Count - 1)]) }
  else { $lines = @($lines) + $block }
  Info "registered MCP server wingspan -> http://127.0.0.1:18081/mcp"
} else { Info "MCP server wingspan already registered" }
[IO.File]::WriteAllLines($patch, $lines, $Utf8NoBom)
$headY = [IO.File]::ReadAllBytes($patch)
if ($headY[0] -eq 0xEF) { throw "cordis.patch.yml written with BOM; aborting" }

# 6) register launcher plugin in profile package.json (BOM-free, validated)
$pkgPath = Join-Path $ProfileDir "package.json"
if (-not (Test-Path -LiteralPath $pkgPath)) { throw "Missing $pkgPath" }
Copy-Item -LiteralPath $pkgPath -Destination ($pkgPath + ".bak-" + (Get-Date -Format "yyyyMMddHHmmss")) -Force
$pkg = Get-Content -LiteralPath $pkgPath -Raw -Encoding UTF8 | ConvertFrom-Json
$depUrl = "file:" + ($dstPkg -replace "\\", "/")
if (-not ($pkg.dependencies.PSObject.Properties.Name -contains "dsh-wingspan")) {
  $pkg.dependencies | Add-Member -NotePropertyName "dsh-wingspan" -NotePropertyValue $depUrl
  Info "added dependencies.dsh-wingspan"
}
$bundles = @($pkg.dsh.profile.bundles)
if ($bundles -notcontains "dsh-wingspan") {
  $pkg.dsh.profile.bundles = @($bundles) + "dsh-wingspan"
  Info "added dsh.profile.bundles entry"
}
[IO.File]::WriteAllText($pkgPath, (($pkg | ConvertTo-Json -Depth 20) + [Environment]::NewLine), $Utf8NoBom)
$headJ = [IO.File]::ReadAllBytes($pkgPath)
if ($headJ.Length -ge 3 -and $headJ[0] -eq 0xEF -and $headJ[1] -eq 0xBB -and $headJ[2] -eq 0xBF) { throw "package.json written with BOM: DSH would crash on startup" }
try { $null = Get-Content -LiteralPath $pkgPath -Raw | ConvertFrom-Json } catch { throw "package.json is not valid JSON: $($_.Exception.Message)" }
Info "profile manifest validated (no BOM, parses)"

Info "done. Restart DSH to load wingspan_* tools, or use wingspan_launch(action=start)"
Info "note: Steam 'verify files' removes the 4 injection files; re-run this script afterwards"
