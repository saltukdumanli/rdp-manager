#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CONFIGURATION="${CONFIGURATION:-Release}"
RUNTIME="win-x64"
OLD_BACKEND_DIR="$ROOT_DIR/oldBackend"
API_PROJECT="$OLD_BACKEND_DIR/RdpManager.Api/RdpManager.Api.csproj"
FRONTEND_DIR="$ROOT_DIR/frontend"
WWWROOT_DIR="$OLD_BACKEND_DIR/RdpManager.Api/wwwroot"
ARTIFACTS_DIR="$ROOT_DIR/artifacts/windows-x64"
PUBLISH_DIR="$ARTIFACTS_DIR/publish"
PACKAGE_DIR="$ARTIFACTS_DIR/RdpManager-win-x64"
ZIP_PATH="$ARTIFACTS_DIR/RdpManager-win-x64.zip"

. "$ROOT_DIR/scripts/node-env.sh"

echo "Building frontend..."
cd "$FRONTEND_DIR"
npm ci
npm run build

echo "Preparing backend wwwroot..."
rm -rf "$WWWROOT_DIR"
mkdir -p "$WWWROOT_DIR"
cp -R "$FRONTEND_DIR/dist/." "$WWWROOT_DIR/"

echo "Publishing self-contained backend for $RUNTIME..."
rm -rf "$PUBLISH_DIR" "$PACKAGE_DIR" "$ZIP_PATH"
mkdir -p "$PUBLISH_DIR" "$PACKAGE_DIR"
DOTNET_CLI_USE_MSBUILD_SERVER=0 dotnet restore "$API_PROJECT" -r "$RUNTIME" --disable-build-servers /nr:false /p:UseSharedCompilation=false
DOTNET_CLI_USE_MSBUILD_SERVER=0 dotnet publish "$API_PROJECT" \
  -c "$CONFIGURATION" \
  -r "$RUNTIME" \
  --self-contained true \
  --disable-build-servers \
  -o "$PUBLISH_DIR" \
  /nr:false \
  /p:UseSharedCompilation=false \
  /p:PublishSingleFile=true \
  /p:IncludeNativeLibrariesForSelfExtract=true

cp -R "$PUBLISH_DIR/." "$PACKAGE_DIR/"

if [ -n "${FREERDP_WINDOWS_DIR:-}" ]; then
  if [ ! -d "$FREERDP_WINDOWS_DIR" ]; then
    echo "FREERDP_WINDOWS_DIR does not exist: $FREERDP_WINDOWS_DIR" >&2
    exit 1
  fi

  echo "Copying Windows FreeRDP bundle from $FREERDP_WINDOWS_DIR..."
  mkdir -p "$PACKAGE_DIR/freerdp"
  cp -R "$FREERDP_WINDOWS_DIR/." "$PACKAGE_DIR/freerdp/"
else
  echo "Warning: Windows FreeRDP binaries were not bundled." >&2
  echo "Set FREERDP_WINDOWS_DIR=/path/to/windows/freerdp to include wfreerdp.exe and its DLLs." >&2
fi

cat > "$PACKAGE_DIR/Start-RdpManager.ps1" <<'POWERSHELL'
$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Api = Join-Path $Root "RdpManager.Api.exe"
$FreeRdpRoot = Join-Path $Root "freerdp"
$FreeRdpBin = Join-Path $FreeRdpRoot "bin"

if (Test-Path $FreeRdpRoot) {
  $env:PATH = "$FreeRdpRoot;$env:PATH"
}

if (Test-Path $FreeRdpBin) {
  $env:PATH = "$FreeRdpBin;$env:PATH"
}

$DataDir = Join-Path $env:LOCALAPPDATA "RdpManager"
New-Item -ItemType Directory -Force -Path $DataDir | Out-Null

$Url = "http://127.0.0.1:5088"
$env:ASPNETCORE_URLS = $Url
$env:Urls = $Url
$env:RDP_MANAGER_OPEN_BROWSER = "false"
$env:Database__Path = Join-Path $DataDir "rdp-manager.db"

$Process = Start-Process -FilePath $Api -WorkingDirectory $Root -PassThru

try {
  $Ready = $false
  for ($i = 0; $i -lt 80; $i++) {
    try {
      Invoke-WebRequest "$Url/api/health" -UseBasicParsing -TimeoutSec 1 | Out-Null
      $Ready = $true
      break
    } catch {
      Start-Sleep -Milliseconds 500
    }
  }

  if (-not $Ready) {
    throw "RDP Manager API did not become ready at $Url."
  }

  Start-Process $Url
  Write-Host "RDP Manager is running at $Url"
  Write-Host "Close this window to stop the local backend."
  Wait-Process -Id $Process.Id
} finally {
  if ($Process -and -not $Process.HasExited) {
    Stop-Process -Id $Process.Id -Force
  }
}
POWERSHELL

cat > "$PACKAGE_DIR/Start-RdpManager.cmd" <<'CMD'
@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-RdpManager.ps1"
CMD

chmod +x "$PACKAGE_DIR/Start-RdpManager.cmd"

echo "Creating zip..."
mkdir -p "$ARTIFACTS_DIR"
(cd "$ARTIFACTS_DIR" && zip -qry "$(basename "$ZIP_PATH")" "$(basename "$PACKAGE_DIR")")

echo
echo "Created: $PACKAGE_DIR"
echo "Zip: $ZIP_PATH"
if [ -d "$PACKAGE_DIR/freerdp" ]; then
  echo "FreeRDP: bundled from $FREERDP_WINDOWS_DIR"
else
  echo "FreeRDP: not bundled. Install Windows FreeRDP or rebuild with FREERDP_WINDOWS_DIR."
fi
