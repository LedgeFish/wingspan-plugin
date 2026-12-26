param(
  [string]$GameDir = "E:\Steam\steamapps\common\Wingspan",
  [string]$ProfileDir = "$env:USERPROFILE\.dsh\profiles\desktop"
)
# ASCII-only on purpose (PowerShell 5.1 reads BOM-less .ps1 as ANSI).
$ErrorActionPreference = "Stop"
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
function Info($m) { Write-Host "[wingspan] $m" }

foreach ($f in @("Doorstop.dll", "Doorstop.runtimeconfig.json", "doorstop_config.ini", "winhttp.dll")) {
  $p = Join-Path $GameDir $f
  if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force; Info "removed $f" }
}
$lf = Join-Path $GameDir "lionfish"
if (Test-Path -LiteralPath $lf) { Remove-Item -LiteralPath $lf -Recurse -Force; Info "removed lionfish runtime dir (saves untouched)" }

$dstPkg = Join-Path $ProfileDir "node_modules\dsh-wingspan"
if (Test-Path -LiteralPath $dstPkg) { Remove-Item -LiteralPath $dstPkg -Recurse -Force; Info "removed dsh-wingspan plugin" }

$patch = Join-Path $ProfileDir "cordis.patch.yml"
if (Test-Path -LiteralPath $patch) {
  Copy-Item -LiteralPath $patch -Destination ($patch + ".bak-" + (Get-Date -Format "yyyyMMddHHmmss")) -Force
  $lines = @(Get-Content -LiteralPath $patch -Encoding UTF8)
  $out = New-Object System.Collections.ArrayList
  $i = 0
  while ($i -lt $lines.Count) {
    $ln = $lines[$i]
    if ($ln -match "^\s+wingspan:\s*$") {
      $i++
      while ($i -lt $lines.Count -and ($lines[$i] -match "^\s{8,}\S" -or $lines[$i] -match "^\s*$")) { $i++ }
      continue
    }
    if ($ln -match "^- id:\s*wingspan-launch\s*$") {
      $i++
      if ($i -lt $lines.Count -and $lines[$i] -match "^\s+name:\s*dsh-wingspan\s*$") { $i++ }
      continue
    }
    [void]$out.Add($ln)
    $i++
  }
  [IO.File]::WriteAllLines($patch, [string[]]$out, $Utf8NoBom)
  Info "removed wingspan config from cordis.patch.yml"
}

$pkgPath = Join-Path $ProfileDir "package.json"
if (Test-Path -LiteralPath $pkgPath) {
  $pkg = Get-Content -LiteralPath $pkgPath -Raw -Encoding UTF8 | ConvertFrom-Json
  if ($pkg.dependencies.PSObject.Properties.Name -contains "dsh-wingspan") {
    $pkg.dependencies.PSObject.Properties.Remove("dsh-wingspan")
    Info "removed dependencies.dsh-wingspan"
  }
  $pkg.dsh.profile.bundles = @($pkg.dsh.profile.bundles | Where-Object { $_ -ne "dsh-wingspan" })
  [IO.File]::WriteAllText($pkgPath, (($pkg | ConvertTo-Json -Depth 20) + [Environment]::NewLine), $Utf8NoBom)
  Info "updated dsh.profile.bundles"
}
Info "done. Restart DSH to take effect."
