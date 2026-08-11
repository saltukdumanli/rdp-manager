#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
APP_NAME="${APP_NAME:-RdpManager}"
BUNDLE_ID="${BUNDLE_ID:-com.local.rdpmanager}"
CONFIGURATION="${CONFIGURATION:-Release}"
RUNTIME="${RUNTIME:-}"
SELF_CONTAINED="${SELF_CONTAINED:-true}"
BACKEND_MODE="${BACKEND_MODE:-publish}"
OLD_BACKEND_DIR="$ROOT_DIR/oldBackend"
API_PROJECT="$OLD_BACKEND_DIR/RdpManager.Api/RdpManager.Api.csproj"
CORE_PROJECT="$OLD_BACKEND_DIR/RdpManager.Core/RdpManager.Core.csproj"
INFRASTRUCTURE_PROJECT="$OLD_BACKEND_DIR/RdpManager.Infrastructure/RdpManager.Infrastructure.csproj"
BACKEND_BUILD_DIR="${BACKEND_BUILD_DIR:-$OLD_BACKEND_DIR/RdpManager.Api/bin/Debug/net8.0}"
FRONTEND_DIR="$ROOT_DIR/frontend"
WWWROOT_DIR="$OLD_BACKEND_DIR/RdpManager.Api/wwwroot"
ARTIFACTS_DIR="$ROOT_DIR/artifacts/macos"
PUBLISH_DIR="$ARTIFACTS_DIR/publish"
APP_DIR="$ARTIFACTS_DIR/$APP_NAME.app"
APP_CONTENTS_DIR="$APP_DIR/Contents"
APP_RESOURCES_DIR="$APP_CONTENTS_DIR/Resources"
APP_API_DIR="$APP_RESOURCES_DIR/RdpManager.Api"
APP_BIN_DIR="$APP_RESOURCES_DIR/bin"
APP_LIB_DIR="$APP_RESOURCES_DIR/lib"
APP_OPENSSL_MODULES_DIR="$APP_LIB_DIR/ossl-modules"
APP_OPENSSL_CONF="$APP_RESOURCES_DIR/openssl.cnf"
APP_FRONTEND_DIR="$APP_RESOURCES_DIR/frontend"
APP_MACOS_DIR="$APP_CONTENTS_DIR/MacOS"
APP_EXECUTABLE="$APP_MACOS_DIR/$APP_NAME"
APP_LAUNCHER_SCRIPT="$APP_RESOURCES_DIR/launcher.sh"
APP_URL="${APP_URL:-http://127.0.0.1:5088}"
UI_URL="${UI_URL:-http://127.0.0.1:5173}"
ALLOW_MISSING_FREERDP="${ALLOW_MISSING_FREERDP:-false}"

. "$ROOT_DIR/scripts/node-env.sh"

if [ "$(uname -s)" != "Darwin" ]; then
  echo "This package script builds the macOS-only app bundle and must run on macOS." >&2
  exit 1
fi

if [ -z "$RUNTIME" ]; then
  case "$(uname -m)" in
    arm64) RUNTIME="osx-arm64" ;;
    x86_64) RUNTIME="osx-x64" ;;
    *)
      echo "Unsupported macOS architecture: $(uname -m)" >&2
      exit 1
      ;;
  esac
fi

echo "Building frontend..."
cd "$FRONTEND_DIR"
npm ci
npm run build

echo "Preparing backend wwwroot..."
rm -rf "$WWWROOT_DIR"
mkdir -p "$WWWROOT_DIR"
cp -R "$FRONTEND_DIR/dist/." "$WWWROOT_DIR/"

rm -rf "$PUBLISH_DIR"
mkdir -p "$PUBLISH_DIR"

if [ "$BACKEND_MODE" = "publish" ]; then
  if [ "$SELF_CONTAINED" = "true" ]; then
    echo "Publishing self-contained backend for $RUNTIME..."
    DOTNET_CLI_USE_MSBUILD_SERVER=0 dotnet restore "$API_PROJECT" -r "$RUNTIME" --disable-build-servers /nr:false /p:UseSharedCompilation=false
  else
    echo "Publishing framework-dependent backend..."
    DOTNET_CLI_USE_MSBUILD_SERVER=0 dotnet restore "$API_PROJECT" --disable-build-servers /nr:false /p:UseSharedCompilation=false
  fi

  PUBLISH_ARGS=(
    publish "$API_PROJECT"
    -c "$CONFIGURATION"
    --disable-build-servers
    -o "$PUBLISH_DIR"
    /nr:false
    /p:UseSharedCompilation=false
  )

  if [ "$SELF_CONTAINED" = "true" ]; then
    PUBLISH_ARGS+=(
      -r "$RUNTIME"
      --self-contained true
      /p:PublishSingleFile=true
      /p:IncludeNativeLibrariesForSelfExtract=true
    )
  else
    PUBLISH_ARGS+=(
      --self-contained false
      /p:UseAppHost=true
    )
  fi

  DOTNET_CLI_USE_MSBUILD_SERVER=0 dotnet "${PUBLISH_ARGS[@]}"
else
  echo "Building backend projects for copy mode..."
  DOTNET_CLI_USE_MSBUILD_SERVER=0 dotnet build "$CORE_PROJECT" -c Debug --no-restore --disable-build-servers /nr:false /p:UseSharedCompilation=false
  DOTNET_CLI_USE_MSBUILD_SERVER=0 dotnet build "$INFRASTRUCTURE_PROJECT" -c Debug --no-restore --disable-build-servers /nr:false /p:UseSharedCompilation=false
  DOTNET_CLI_USE_MSBUILD_SERVER=0 dotnet build "$API_PROJECT" -c Debug --no-restore --disable-build-servers /nr:false /p:UseSharedCompilation=false

  echo "Copying backend build from $BACKEND_BUILD_DIR..."
  if [ ! -x "$BACKEND_BUILD_DIR/RdpManager.Api" ]; then
    echo "Backend executable was not found at $BACKEND_BUILD_DIR/RdpManager.Api" >&2
    echo "Run a backend build first, or use BACKEND_MODE=publish if restore/publish is available." >&2
    exit 1
  fi
  cp -R "$BACKEND_BUILD_DIR/." "$PUBLISH_DIR/"
fi

is_system_macho_dependency() {
  case "$1" in
    /usr/lib/*|/System/Library/*)
      return 0
      ;;
  esac
  return 1
}

find_rpath_values() {
  otool -l "$1" 2>/dev/null | awk '
    $1 == "cmd" && $2 == "LC_RPATH" { in_rpath = 1; next }
    in_rpath && $1 == "path" { print $2; in_rpath = 0 }
  '
}

resolve_macho_dependency() {
  local dependency="$1"
  local loader="$2"
  local dependency_name
  dependency_name="$(basename "$dependency")"

  if [[ "$dependency" = /* ]]; then
    [ -f "$dependency" ] && printf '%s\n' "$dependency"
    return
  fi

  if [[ "$dependency" == @loader_path/* ]]; then
    local relative_path="${dependency#@loader_path/}"
    local candidate
    candidate="$(cd "$(dirname "$loader")" && pwd)/$relative_path"
    [ -f "$candidate" ] && printf '%s\n' "$candidate"
    return
  fi

  if [[ "$dependency" == @executable_path/* ]]; then
    return
  fi

  if [[ "$dependency" == @rpath/* ]]; then
    while IFS= read -r rpath; do
      case "$rpath" in
        @loader_path/*)
          local relative_path="${rpath#@loader_path/}"
          local candidate
          candidate="$(cd "$(dirname "$loader")" && pwd)/$relative_path/$dependency_name"
          [ -f "$candidate" ] && printf '%s\n' "$candidate" && return
          ;;
        /*)
          local candidate="$rpath/$dependency_name"
          [ -f "$candidate" ] && printf '%s\n' "$candidate" && return
          ;;
      esac
    done < <(find_rpath_values "$loader")
  fi

  for directory in /opt/homebrew/lib /opt/homebrew/opt/*/lib /usr/local/lib /usr/local/opt/*/lib; do
    [ -d "$directory" ] || continue
    local candidate="$directory/$dependency_name"
    [ -f "$candidate" ] && printf '%s\n' "$candidate" && return
  done
}

copy_macho_dependency_tree() {
  local queue=("$@")
  local index=0
  local seen=":"

  while [ "$index" -lt "${#queue[@]}" ]; do
    local item="${queue[$index]}"
    index=$((index + 1))

    case "$seen" in
      *:"$item":*)
        continue
        ;;
    esac
    seen="$seen$item:"

    while IFS= read -r dependency; do
      [ -n "$dependency" ] || continue
      if is_system_macho_dependency "$dependency"; then
        continue
      fi

      local resolved
      resolved="$(resolve_macho_dependency "$dependency" "$item" || true)"
      [ -n "$resolved" ] || continue

      local target="$APP_LIB_DIR/$(basename "$resolved")"
      if [ ! -f "$target" ]; then
        cp -f "$resolved" "$target"
        chmod u+w "$target"
      fi
      queue+=("$target")
    done < <(otool -L "$item" 2>/dev/null | awk 'NR > 1 { print $1 }')
  done
}

patch_macho_references() {
  local item="$1"
  install_name_tool -add_rpath "@executable_path/../lib" "$item" 2>/dev/null || true

  if [[ "$item" == *.dylib ]]; then
    install_name_tool -id "@executable_path/../lib/$(basename "$item")" "$item" 2>/dev/null || true
  fi

  while IFS= read -r dependency; do
    [ -n "$dependency" ] || continue
    if is_system_macho_dependency "$dependency"; then
      continue
    fi

    local resolved
    resolved="$(resolve_macho_dependency "$dependency" "$item" || true)"
    [ -n "$resolved" ] || continue

    local bundled="@executable_path/../lib/$(basename "$resolved")"
    install_name_tool -change "$dependency" "$bundled" "$item" 2>/dev/null || true
  done < <(otool -L "$item" 2>/dev/null | awk 'NR > 1 { print $1 }')
}

bundle_openssl_modules() {
  local module_sources=()
  if [ -n "${OPENSSL_MODULES_DIR:-}" ]; then
    module_sources+=("$OPENSSL_MODULES_DIR")
  fi

  local openssl_prefix
  openssl_prefix="$(brew --prefix openssl@3 2>/dev/null || true)"
  [ -n "$openssl_prefix" ] && module_sources+=("$openssl_prefix/lib/ossl-modules")
  module_sources+=(
    "/opt/homebrew/opt/openssl@3/lib/ossl-modules"
    "/usr/local/opt/openssl@3/lib/ossl-modules"
  )

  local source_dir=""
  local candidate
  for candidate in "${module_sources[@]}"; do
    if [ -f "$candidate/legacy.dylib" ]; then
      source_dir="$candidate"
      break
    fi
  done

  if [ -z "$source_dir" ]; then
    echo "Warning: OpenSSL legacy provider was not found; NLA/NTLM may fail." >&2
    return
  fi

  mkdir -p "$APP_OPENSSL_MODULES_DIR"
  cp -f "$source_dir"/*.dylib "$APP_OPENSSL_MODULES_DIR/"
  chmod u+w "$APP_OPENSSL_MODULES_DIR"/*.dylib
  copy_macho_dependency_tree "$APP_OPENSSL_MODULES_DIR"/*.dylib

  cat > "$APP_OPENSSL_CONF" <<'OPENSSL_CONF'
openssl_conf = openssl_init

[openssl_init]
providers = provider_sect

[provider_sect]
default = default_sect
legacy = legacy_sect

[default_sect]
activate = 1

[legacy_sect]
activate = 1
OPENSSL_CONF

  echo "Bundled OpenSSL providers from $source_dir"
}

bundle_freerdp() {
  mkdir -p "$APP_BIN_DIR" "$APP_LIB_DIR"

  local binaries=()
  if [ -n "${FREERDP_BINARY_PATH:-}" ]; then
    binaries+=("$FREERDP_BINARY_PATH")
  else
    local name
    for name in MacFreeRDP sdl-freerdp xfreerdp; do
      local resolved
      resolved="$(command -v "$name" 2>/dev/null || true)"
      [ -n "$resolved" ] && binaries+=("$resolved")
    done
  fi

  local copied=()
  local source_binary
  for source_binary in "${binaries[@]}"; do
    [ -x "$source_binary" ] || continue
    local target="$APP_BIN_DIR/$(basename "$source_binary")"
    if [ ! -f "$target" ]; then
      cp -f "$source_binary" "$target"
      chmod 755 "$target"
      copied+=("$target")
    fi
  done

  if [ "${#copied[@]}" -eq 0 ]; then
    if [ "$ALLOW_MISSING_FREERDP" = "true" ]; then
      echo "Warning: no FreeRDP binary found to bundle." >&2
      return
    fi

    echo "FreeRDP binary was not found. Install with: brew install freerdp" >&2
    echo "Or set FREERDP_BINARY_PATH=/path/to/sdl-freerdp." >&2
    exit 1
  fi

  echo "Bundling FreeRDP binaries:"
  printf '  %s\n' "${copied[@]}"
  copy_macho_dependency_tree "${copied[@]}"
  bundle_openssl_modules

  local macho
  while IFS= read -r macho; do
    [ -f "$macho" ] || continue
    patch_macho_references "$macho"
  done < <(find "$APP_BIN_DIR" "$APP_LIB_DIR" -type f)
}

sign_bundled_macho_files() {
  local item
  while IFS= read -r item; do
    [ -f "$item" ] || continue
    codesign --force --sign - "$item" >/dev/null 2>&1 || true
  done < <(find "$APP_BIN_DIR" "$APP_LIB_DIR" -type f)
}

echo "Creating app bundle..."
rm -rf "$APP_DIR"
mkdir -p "$APP_API_DIR" "$APP_FRONTEND_DIR" "$APP_MACOS_DIR" "$APP_BIN_DIR" "$APP_LIB_DIR"
cp -R "$PUBLISH_DIR/." "$APP_API_DIR/"
cp -R "$FRONTEND_DIR/dist/." "$APP_FRONTEND_DIR/"
bundle_freerdp

cat > "$APP_CONTENTS_DIR/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key>
  <string>en</string>
  <key>CFBundleExecutable</key>
  <string>$APP_NAME</string>
  <key>CFBundleIdentifier</key>
  <string>$BUNDLE_ID</string>
  <key>CFBundleInfoDictionaryVersion</key>
  <string>6.0</string>
  <key>CFBundleName</key>
  <string>$APP_NAME</string>
  <key>CFBundleDisplayName</key>
  <string>RDP Manager</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>CFBundleShortVersionString</key>
  <string>1.0.0</string>
  <key>CFBundleVersion</key>
  <string>1</string>
  <key>LSMinimumSystemVersion</key>
  <string>12.0</string>
  <key>NSPrincipalClass</key>
  <string>NSApplication</string>
  <key>NSAppTransportSecurity</key>
  <dict>
    <key>NSAllowsLocalNetworking</key>
    <true/>
  </dict>
</dict>
</plist>
PLIST

printf 'APPL????' > "$APP_CONTENTS_DIR/PkgInfo"

cat > "$APP_RESOURCES_DIR/frontend-server.py" <<'PYTHONSERVER'
#!/usr/bin/env python3
from http.server import ThreadingHTTPServer, SimpleHTTPRequestHandler
from pathlib import Path
from urllib.error import HTTPError
from urllib.parse import urlsplit
from urllib.request import Request, urlopen
import os
import sys


class ProxyOrStaticHandler(SimpleHTTPRequestHandler):
    api_base = ""

    def do_GET(self):
        if self.path.startswith("/api/"):
            self.proxy()
            return
        super().do_GET()

    def do_POST(self):
        if self.path.startswith("/api/"):
            self.proxy()
            return
        self.send_error(404)

    def do_PUT(self):
        if self.path.startswith("/api/"):
            self.proxy()
            return
        self.send_error(404)

    def do_DELETE(self):
        if self.path.startswith("/api/"):
            self.proxy()
            return
        self.send_error(404)

    def proxy(self):
        target = self.api_base + self.path
        length = int(self.headers.get("Content-Length", "0"))
        body = self.rfile.read(length) if length else None
        headers = {
            key: value
            for key, value in self.headers.items()
            if key.lower() not in {"host", "connection", "content-length"}
        }
        request = Request(target, data=body, headers=headers, method=self.command)
        try:
            with urlopen(request, timeout=30) as response:
                payload = response.read()
                self.send_response(response.status)
                for key, value in response.headers.items():
                    if key.lower() not in {"connection", "transfer-encoding"}:
                        self.send_header(key, value)
                self.end_headers()
                self.wfile.write(payload)
        except HTTPError as error:
            payload = error.read()
            self.send_response(error.code)
            for key, value in error.headers.items():
                if key.lower() not in {"connection", "transfer-encoding"}:
                    self.send_header(key, value)
            self.end_headers()
            self.wfile.write(payload)

    def translate_path(self, path):
        split = urlsplit(path)
        requested = Path(super().translate_path(split.path))
        if requested.exists():
            return str(requested)
        return str(Path(os.getcwd()) / "index.html")


if __name__ == "__main__":
    frontend_dir = sys.argv[1]
    host = sys.argv[2]
    port = int(sys.argv[3])
    ProxyOrStaticHandler.api_base = sys.argv[4].rstrip("/")
    os.chdir(frontend_dir)
    ThreadingHTTPServer((host, port), ProxyOrStaticHandler).serve_forever()
PYTHONSERVER

LAUNCHER_SWIFT="$ARTIFACTS_DIR/WebViewLauncher.swift"
cat > "$LAUNCHER_SWIFT" <<'SWIFT_LAUNCHER'
import Cocoa
import Darwin
import Foundation
import WebKit

final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    private var window: NSWindow!
    private var webView: WKWebView!
    private var statusItem: NSStatusItem!
    private var apiProcess: Process?
    private var uiProcess: Process?
    private var logHandles: [FileHandle] = []

    private var apiURL = URL(string: "http://127.0.0.1:5088")!
    private var apiHealthURL = URL(string: "http://127.0.0.1:5088/api/health")!
    private var uiURL = URL(string: "http://127.0.0.1:5173")!
    private let logDirectory = FileManager.default.homeDirectoryForCurrentUser
        .appendingPathComponent("Library/Logs/RdpManager", isDirectory: true)

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.regular)
        createMainMenu()
        configureServiceUrls()
        startServices()
        createWindow()
        createStatusItem()
        loadWhenReady()
        showWindow(nil)
    }

    func applicationWillTerminate(_ notification: Notification) {
        stopServices()
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        false
    }

    func windowShouldClose(_ sender: NSWindow) -> Bool {
        sender.orderOut(nil)
        return false
    }

    @objc private func showWindow(_ sender: Any?) {
        window.makeKeyAndOrderFront(nil)
        window.makeFirstResponder(webView)
        NSApp.activate(ignoringOtherApps: true)
    }

    @objc private func reloadWebView(_ sender: Any?) {
        webView.reload()
        showWindow(nil)
    }

    @objc private func quitApp(_ sender: Any?) {
        NSApp.terminate(nil)
    }

    private func createWindow() {
        let configuration = WKWebViewConfiguration()
        webView = WKWebView(frame: .zero, configuration: configuration)
        webView.allowsBackForwardNavigationGestures = true

        window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 1280, height: 820),
            styleMask: [.titled, .closable, .miniaturizable, .resizable],
            backing: .buffered,
            defer: false
        )
        window.center()
        window.title = "RDP Manager"
        window.contentView = webView
        window.delegate = self
        window.isReleasedWhenClosed = false
        window.initialFirstResponder = webView
    }

    private func createMainMenu() {
        let mainMenu = NSMenu()
        NSApp.mainMenu = mainMenu

        let appMenuItem = NSMenuItem()
        mainMenu.addItem(appMenuItem)

        let appMenu = NSMenu()
        appMenuItem.submenu = appMenu
        appMenu.addItem(NSMenuItem(title: "About RDP Manager", action: #selector(NSApplication.orderFrontStandardAboutPanel(_:)), keyEquivalent: ""))
        appMenu.addItem(.separator())
        appMenu.addItem(NSMenuItem(title: "Hide RDP Manager", action: #selector(NSApplication.hide(_:)), keyEquivalent: "h"))
        appMenu.addItem(NSMenuItem(title: "Hide Others", action: #selector(NSApplication.hideOtherApplications(_:)), keyEquivalent: "h"))
        appMenu.items.last?.keyEquivalentModifierMask = [.command, .option]
        appMenu.addItem(NSMenuItem(title: "Show All", action: #selector(NSApplication.unhideAllApplications(_:)), keyEquivalent: ""))
        appMenu.addItem(.separator())
        appMenu.addItem(NSMenuItem(title: "Quit RDP Manager", action: #selector(quitApp(_:)), keyEquivalent: "q"))

        let editMenuItem = NSMenuItem()
        mainMenu.addItem(editMenuItem)

        let editMenu = NSMenu(title: "Edit")
        editMenuItem.submenu = editMenu
        editMenu.addItem(NSMenuItem(title: "Undo", action: Selector(("undo:")), keyEquivalent: "z"))
        editMenu.addItem(NSMenuItem(title: "Redo", action: Selector(("redo:")), keyEquivalent: "Z"))
        editMenu.addItem(.separator())
        editMenu.addItem(NSMenuItem(title: "Cut", action: Selector(("cut:")), keyEquivalent: "x"))
        editMenu.addItem(NSMenuItem(title: "Copy", action: Selector(("copy:")), keyEquivalent: "c"))
        editMenu.addItem(NSMenuItem(title: "Paste", action: Selector(("paste:")), keyEquivalent: "v"))
        editMenu.addItem(NSMenuItem(title: "Paste and Match Style", action: Selector(("pasteAsPlainText:")), keyEquivalent: "v"))
        editMenu.items.last?.keyEquivalentModifierMask = [.command, .option, .shift]
        editMenu.addItem(NSMenuItem(title: "Delete", action: Selector(("delete:")), keyEquivalent: ""))
        editMenu.addItem(.separator())
        editMenu.addItem(NSMenuItem(title: "Select All", action: Selector(("selectAll:")), keyEquivalent: "a"))

        let viewMenuItem = NSMenuItem()
        mainMenu.addItem(viewMenuItem)

        let viewMenu = NSMenu(title: "View")
        viewMenuItem.submenu = viewMenu
        viewMenu.addItem(NSMenuItem(title: "Reload", action: #selector(reloadWebView(_:)), keyEquivalent: "r"))

        let windowMenuItem = NSMenuItem()
        mainMenu.addItem(windowMenuItem)

        let windowMenu = NSMenu(title: "Window")
        windowMenuItem.submenu = windowMenu
        windowMenu.addItem(NSMenuItem(title: "Minimize", action: #selector(NSWindow.miniaturize(_:)), keyEquivalent: "m"))
        windowMenu.addItem(NSMenuItem(title: "Show RDP Manager", action: #selector(showWindow(_:)), keyEquivalent: "0"))
        NSApp.windowsMenu = windowMenu
    }

    private func createStatusItem() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let button = statusItem.button {
            if let image = NSImage(systemSymbolName: "display", accessibilityDescription: "RDP Manager") {
                image.isTemplate = true
                button.image = image
            } else {
                button.title = "RDP"
            }
        }

        let menu = NSMenu()
        menu.addItem(NSMenuItem(title: "Show RDP Manager", action: #selector(showWindow(_:)), keyEquivalent: "r"))
        menu.addItem(NSMenuItem(title: "Reload", action: #selector(reloadWebView(_:)), keyEquivalent: ""))
        menu.addItem(.separator())
        menu.addItem(NSMenuItem(title: "Quit", action: #selector(quitApp(_:)), keyEquivalent: "q"))
        for item in menu.items {
            item.target = self
        }
        statusItem.menu = menu
    }

    private func configureServiceUrls() {
        let apiPort = availablePort(preferred: 5088)
        let uiPort = availablePort(preferred: 5173, excluding: apiPort)
        apiURL = URL(string: "http://127.0.0.1:\(apiPort)")!
        apiHealthURL = URL(string: "http://127.0.0.1:\(apiPort)/api/health")!
        uiURL = URL(string: "http://127.0.0.1:\(uiPort)")!
    }

    private func availablePort(preferred: UInt16, excluding excluded: UInt16? = nil) -> UInt16 {
        if preferred != excluded && portIsAvailable(preferred) {
            return preferred
        }

        for candidate in 5200...5299 {
            let port = UInt16(candidate)
            if port != excluded && portIsAvailable(port) {
                return port
            }
        }

        return preferred
    }

    private func portIsAvailable(_ port: UInt16) -> Bool {
        let socketDescriptor = socket(AF_INET, SOCK_STREAM, 0)
        if socketDescriptor < 0 {
            return false
        }
        defer {
            close(socketDescriptor)
        }

        var reuseAddress: Int32 = 1
        setsockopt(
            socketDescriptor,
            SOL_SOCKET,
            SO_REUSEADDR,
            &reuseAddress,
            socklen_t(MemoryLayout<Int32>.size)
        )

        var address = sockaddr_in()
        address.sin_len = UInt8(MemoryLayout<sockaddr_in>.size)
        address.sin_family = sa_family_t(AF_INET)
        address.sin_port = port.bigEndian
        address.sin_addr = in_addr(s_addr: inet_addr("127.0.0.1"))

        let result = withUnsafePointer(to: &address) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { socketAddress in
                Darwin.bind(socketDescriptor, socketAddress, socklen_t(MemoryLayout<sockaddr_in>.size))
            }
        }

        return result == 0
    }

    private func logHandle(_ fileName: String) -> FileHandle? {
        try? FileManager.default.createDirectory(at: logDirectory, withIntermediateDirectories: true)
        let url = logDirectory.appendingPathComponent(fileName)
        if !FileManager.default.fileExists(atPath: url.path) {
            FileManager.default.createFile(atPath: url.path, contents: nil)
        }

        guard let handle = try? FileHandle(forWritingTo: url) else {
            return nil
        }

        _ = try? handle.seekToEnd()
        if let marker = "\n--- \(Date()) ---\n".data(using: .utf8) {
            try? handle.write(contentsOf: marker)
        }
        logHandles.append(handle)
        return handle
    }

    private func appendLog(_ fileName: String, _ message: String) {
        let url = logDirectory.appendingPathComponent(fileName)
        try? FileManager.default.createDirectory(at: logDirectory, withIntermediateDirectories: true)
        if !FileManager.default.fileExists(atPath: url.path) {
            FileManager.default.createFile(atPath: url.path, contents: nil)
        }

        guard let handle = try? FileHandle(forWritingTo: url) else {
            return
        }

        defer {
            try? handle.close()
        }
        _ = try? handle.seekToEnd()
        if let data = message.data(using: .utf8) {
            try? handle.write(contentsOf: data)
        }
    }

    private func startServices() {
        let resources = Bundle.main.resourceURL!
        let apiDirectory = resources.appendingPathComponent("RdpManager.Api")
        let apiExecutable = apiDirectory.appendingPathComponent("RdpManager.Api")
        let frontendDirectory = resources.appendingPathComponent("frontend")
        let frontendServer = resources.appendingPathComponent("frontend-server.py")
        let bundledBinDirectory = resources.appendingPathComponent("bin")
        let bundledLibDirectory = resources.appendingPathComponent("lib")
        let bundledOpenSslModulesDirectory = bundledLibDirectory.appendingPathComponent("ossl-modules")
        let bundledOpenSslConfig = resources.appendingPathComponent("openssl.cnf")
        let uiPort = uiURL.port ?? 5173

        var environment = ProcessInfo.processInfo.environment
        environment["ASPNETCORE_URLS"] = apiURL.absoluteString
        environment["Urls"] = apiURL.absoluteString
        environment["RDP_MANAGER_FRONTEND_URL"] = uiURL.absoluteString
        environment["RDP_MANAGER_OPEN_BROWSER"] = "false"
        environment["PATH"] = prependPath(bundledBinDirectory.path, to: environment["PATH"])
        environment["DYLD_LIBRARY_PATH"] = prependPath(bundledLibDirectory.path, to: environment["DYLD_LIBRARY_PATH"])
        environment["OPENSSL_MODULES"] = bundledOpenSslModulesDirectory.path
        environment["OPENSSL_CONF"] = bundledOpenSslConfig.path

        let api = Process()
        api.executableURL = apiExecutable
        api.currentDirectoryURL = apiDirectory
        api.environment = environment
        if let apiOutput = logHandle("api.log") {
            api.standardOutput = apiOutput
        }
        if let apiError = logHandle("api-error.log") {
            api.standardError = apiError
        }
        do {
            try api.run()
            apiProcess = api
            appendLog("launcher.log", "Started API at \(apiURL.absoluteString) with pid \(api.processIdentifier)\n")
        } catch {
            appendLog("api-error.log", "API launch failed: \(error)\n")
        }

        let ui = Process()
        ui.executableURL = URL(fileURLWithPath: "/usr/bin/python3")
        ui.arguments = [
            frontendServer.path,
            frontendDirectory.path,
            "127.0.0.1",
            "\(uiPort)",
            apiURL.absoluteString
        ]
        if let uiOutput = logHandle("ui.log") {
            ui.standardOutput = uiOutput
        }
        if let uiError = logHandle("ui-error.log") {
            ui.standardError = uiError
        }
        do {
            try ui.run()
            uiProcess = ui
            appendLog("launcher.log", "Started UI at \(uiURL.absoluteString) with pid \(ui.processIdentifier)\n")
        } catch {
            appendLog("ui-error.log", "UI launch failed: \(error)\n")
        }
    }

    private func prependPath(_ path: String, to value: String?) -> String {
        guard let value, !value.isEmpty else {
            return path
        }
        return "\(path):\(value)"
    }

    private func stopServices() {
        uiProcess?.terminate()
        apiProcess?.terminate()
        for handle in logHandles {
            try? handle.close()
        }
        logHandles.removeAll()
    }

    private func loadWhenReady() {
        webView.loadHTMLString(loadingHtml(), baseURL: nil)
        var attempts = 0
        Timer.scheduledTimer(withTimeInterval: 0.5, repeats: true) { [weak self] timer in
            guard let self else {
                timer.invalidate()
                return
            }

            attempts += 1
            self.probe(self.apiHealthURL) { apiReady in
                self.probe(self.uiURL) { uiReady in
                    DispatchQueue.main.async {
                        if apiReady && uiReady {
                            timer.invalidate()
                            self.webView.load(URLRequest(url: self.uiURL))
                        } else if attempts >= 80 {
                            timer.invalidate()
                            self.webView.loadHTMLString(self.errorHtml(), baseURL: nil)
                        }
                    }
                }
            }
        }
    }

    private func probe(_ url: URL, completion: @escaping (Bool) -> Void) {
        var request = URLRequest(url: url)
        request.timeoutInterval = 1
        URLSession.shared.dataTask(with: request) { _, response, error in
            guard error == nil, let http = response as? HTTPURLResponse else {
                completion(false)
                return
            }
            completion((200...499).contains(http.statusCode))
        }.resume()
    }

    private func loadingHtml() -> String {
        """
        <!doctype html>
        <html>
          <body style="font: 15px -apple-system, BlinkMacSystemFont, sans-serif; display: grid; min-height: 100vh; place-items: center; margin: 0; color: #334155; background: #f5f7fa;">
            <div style="width: min(420px, calc(100vw - 48px)); background: white; border: 1px solid #dbe4ed; border-radius: 8px; padding: 24px; box-shadow: 0 18px 45px rgba(15,23,42,.08);">
              <div style="font-weight: 700; font-size: 18px; color: #0f172a;">RDP Manager</div>
              <div style="margin-top: 6px; color: #64748b;">Starting local services...</div>
              <div style="height: 6px; margin-top: 18px; border-radius: 999px; overflow: hidden; background: #e2e8f0;">
                <div style="height: 100%; width: 42%; border-radius: inherit; background: #176b5b; animation: progress 1.1s ease-in-out infinite;"></div>
              </div>
            </div>
            <style>
              @keyframes progress {
                0% { transform: translateX(-120%); }
                100% { transform: translateX(260%); }
              }
            </style>
          </body>
        </html>
        """
    }

    private func errorHtml() -> String {
        """
        <!doctype html>
        <html>
          <body style="font: 15px -apple-system, BlinkMacSystemFont, sans-serif; padding: 32px; color: #334155;">
            <h2>RDP Manager could not start</h2>
            <p>The local services did not become ready in time.</p>
            <p>API: \(apiURL.absoluteString)</p>
            <p>UI: \(uiURL.absoluteString)</p>
            <p>Logs: \(logDirectory.path)</p>
          </body>
        </html>
        """
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.run()
SWIFT_LAUNCHER

if ! command -v swiftc >/dev/null 2>&1; then
  echo "swiftc is required to build the macOS WebView launcher." >&2
  exit 1
fi

SWIFT_MODULE_CACHE="$ARTIFACTS_DIR/swift-module-cache"
SWIFT_TARGET="$(uname -m)-apple-macos12.0"
mkdir -p "$SWIFT_MODULE_CACHE"
MACOSX_DEPLOYMENT_TARGET=12.0 CLANG_MODULE_CACHE_PATH="$SWIFT_MODULE_CACHE" swiftc \
  -module-cache-path "$SWIFT_MODULE_CACHE" \
  -target "$SWIFT_TARGET" \
  "$LAUNCHER_SWIFT" \
  -o "$APP_EXECUTABLE" \
  -framework AppKit \
  -framework WebKit
chmod +x "$APP_EXECUTABLE"
chmod +x "$APP_API_DIR/RdpManager.Api"
sign_bundled_macho_files
codesign --force --deep --sign - "$APP_DIR" >/dev/null 2>&1 || true
xattr -dr com.apple.quarantine "$APP_DIR" 2>/dev/null || true
xattr -dr com.apple.provenance "$APP_DIR" 2>/dev/null || true

echo
echo "Created: $APP_DIR"
echo "Run with: open \"$APP_DIR\""
echo "Preferred API URL: $APP_URL"
echo "Preferred UI URL: $UI_URL"
echo "Runtime logs: ~/Library/Logs/RdpManager"
echo
if [ "$BACKEND_MODE" = "copy" ]; then
  echo "Mode: copied existing backend build from $BACKEND_BUILD_DIR"
elif [ "$SELF_CONTAINED" = "true" ]; then
  echo "Mode: self-contained $RUNTIME"
else
  echo "Mode: framework-dependent; this Mac needs the .NET runtime/SDK installed."
fi
if compgen -G "$APP_BIN_DIR/*freerdp*" >/dev/null; then
  echo "FreeRDP: bundled in Contents/Resources/bin with dylibs in Contents/Resources/lib"
else
  echo "FreeRDP: not bundled; install with brew install freerdp"
fi
