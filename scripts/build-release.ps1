# Build standalone Windows 10/11 release package for Fluxer Auto Presence (by ItsZoomi)
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$distDir = Join-Path $repoRoot "dist"
$stageDir = Join-Path $distDir "Fluxer-RPC-Windows"
$zipPath = Join-Path $distDir "Fluxer-RPC-Windows.zip"

$bunCmd = Get-Command bun -ErrorAction SilentlyContinue
$bunExe = if ($bunCmd) { $bunCmd.Source } elseif (Test-Path "C:\Users\ninjo\.mavis\workspace\.tools\bun-windows-x64\bun.exe") { "C:\Users\ninjo\.mavis\workspace\.tools\bun-windows-x64\bun.exe" } else { throw "Bun not found in PATH" }

Write-Host "[1/4] Building fluxer-presence-detector.exe (self-contained win-x64)..." -ForegroundColor Cyan
dotnet publish (Join-Path $repoRoot "apps\presence-detector\FluxerPresenceDetector.csproj") `
    -c Release -r win-x64 --self-contained true `
    -o (Join-Path $distDir "bin-detector")
if ($LASTEXITCODE -ne 0) { throw "presence-detector build failed" }

Write-Host "[2/4] Building FluxerRpcManager.exe (Windows GUI, self-contained win-x64)..." -ForegroundColor Cyan
dotnet publish (Join-Path $repoRoot "apps\desktop-gui\FluxerRpcManager.csproj") `
    -c Release -r win-x64 --self-contained true `
    -o (Join-Path $distDir "bin-gui")
if ($LASTEXITCODE -ne 0) { throw "desktop-gui build failed" }

Write-Host "[3/4] Building fluxer-rpc.exe (baseline x64 + GUI subsystem patch)..." -ForegroundColor Cyan
$rpcDir = Join-Path $repoRoot "apps\fluxer-rpc"
Push-Location $rpcDir
try {
    if (-not (Test-Path (Join-Path $rpcDir "node_modules"))) {
        & $bunExe install --frozen-lockfile
        if ($LASTEXITCODE -ne 0) { throw "bun install failed" }
    }
    $rpcOut = Join-Path $distDir "bin-rpc\fluxer-rpc.exe"
    New-Item -ItemType Directory -Path (Split-Path -Parent $rpcOut) -Force | Out-Null
    & $bunExe build . --compile --target=bun-windows-x64-baseline --define 'IS_WINDOWS=true' --minify --outfile $rpcOut
    if ($LASTEXITCODE -ne 0) { throw "fluxer-rpc compile failed" }
    python (Join-Path $rpcDir "scripts\patch.py") $rpcOut
    if ($LASTEXITCODE -ne 0) { throw "PE patch failed" }
} finally {
    Pop-Location
}

Write-Host "[4/4] Packaging Fluxer-RPC-Windows.zip..." -ForegroundColor Cyan
if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $stageDir "app") -Force | Out-Null

Copy-Item (Join-Path $distDir "bin-gui\FluxerRpcManager.exe") (Join-Path $stageDir "FluxerRpcManager.exe") -Force
Copy-Item (Join-Path $distDir "bin-rpc\fluxer-rpc.exe") (Join-Path $stageDir "app\fluxer-rpc.exe") -Force
Copy-Item (Join-Path $distDir "bin-detector\fluxer-presence-detector.exe") (Join-Path $stageDir "app\fluxer-presence-detector.exe") -Force

$installBat = "@echo off`r`nstart `"`" `"%~dp0FluxerRpcManager.exe`"`r`n"
[System.IO.File]::WriteAllText((Join-Path $stageDir "Install.bat"), $installBat, (New-Object System.Text.UTF8Encoding($false)))

$readmeTxt = @"
============================================================
  Fluxer Auto Presence for Windows 10 / 11 — by ItsZoomi
============================================================

1. Extract this entire ZIP folder first (do not run inside the ZIP).
2. Double-click  FluxerRpcManager.exe  (or Install.bat).
3. Follow the built-in Setup & Account tab to enter & verify
   your Fluxer token, then click "Install / Save & Start".

GitHub: https://github.com/ItsZoomi/fluxer-auto-presence
"@
[System.IO.File]::WriteAllText((Join-Path $stageDir "README.txt"), $readmeTxt, (New-Object System.Text.UTF8Encoding($false)))

if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Compress-Archive -Path $stageDir -DestinationPath $zipPath -CompressionLevel Optimal

$sizeMb = [math]::Round((Get-Item $zipPath).Length / 1MB, 2)
Write-Host ""
Write-Host "Release ready: $zipPath ($sizeMb MB)" -ForegroundColor Green
