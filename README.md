# RDP Manager

macOS üzerinde FreeRDP tabanlı Windows RDP connection manager ve launcher.

Bu uygulama RDP protokolünü uygulamaz. Connection profillerini, display ayarlarını, monitor seçimini, macOS Keychain credential kayıtlarını, güvenli FreeRDP argüman üretimini ve connection history kayıtlarını yönetir. FreeRDP kendi penceresini açar.

## macOS-only Paket Mimarisi

Bu repo artık macOS-only paket akışına göre düzenlenmiştir. Eski .NET API kodları `oldBackend/` altında tutulur ve `.app` paketine self-contained macOS runtime çıktısı olarak gömülür. Paket script'i ayrıca bulunan FreeRDP binary'lerini ve non-system `.dylib` bağımlılıklarını `.app/Contents/Resources/bin` ve `.app/Contents/Resources/lib` altına ekler.

## Stack

- Legacy backend: `oldBackend/` altında .NET 8 Minimal API
- UI: React + Vite + TypeScript + Ant Design
- DB: SQLite + EF Core migration
- Credential storage: macOS Keychain, `security` CLI
- RDP engine: paket içinde bundled `sdl-freerdp`/`xfreerdp`/`MacFreeRDP` veya custom binary

## macOS Kurulum

Geliştirme ve paketleme için FreeRDP gerekir; paket script'i kurulu binary'yi `.app` içine kopyalar:

```bash
brew install freerdp
```

.NET 8 SDK ve Node.js gerekir. Geliştirme modunda local API `127.0.0.1:5088`, frontend `127.0.0.1:5173` üzerinde çalışır.

## Çalıştırma

Tek komutla backend ve frontend:

```bash
./scripts/dev.sh
```

Script local UI adresini açar:

[http://localhost:5173](http://localhost:5173)

Ayrı çalıştırmak için:

```bash
cd oldBackend
dotnet run --project RdpManager.Api/RdpManager.Api.csproj
```

```bash
cd frontend
npm install
npm run dev
```

## Build ve Test

```bash
./scripts/build.sh
```

Bu script backend build, backend unit test ve frontend production build çalıştırır.

## Windows x64 Paket

Windows x64 self-contained backend + UI paketi üretmek için:

```bash
./scripts/package-windows-x64.sh
```

Çıktı:

```text
artifacts/windows-x64/RdpManager-win-x64.zip
```

Windows paketinde .NET SDK/runtime gerekmez. `Start-RdpManager.cmd` local API'yi başlatır ve tarayıcıda UI'ı açar.

FreeRDP Windows binary'si bu Mac üzerinde otomatik üretilemez. Hazır bir Windows FreeRDP klasörü varsa pakete dahil etmek için:

```bash
FREERDP_WINDOWS_DIR=/path/to/windows/freerdp ./scripts/package-windows-x64.sh
```

## SQLite DB Path

Varsayılan DB yolu:

```text
~/Library/Application Support/RdpManager/rdp-manager.db
```

`oldBackend/RdpManager.Api/appsettings.json` içindeki `Database:Path` ile override edilebilir.

## Keychain Kullanımı

Şifre SQLite içine yazılmaz. UI'da `Save password to macOS Keychain` seçildiğinde backend şu mantıkla macOS Keychain'e yazar:

```bash
security add-generic-password -a "{username}" -s "RdpManager:{key}" -w "{password}" -U
```

Okuma ve silme işlemleri için aynı `RdpManager:{key}` service adı kullanılır. MVP'de password FreeRDP command-line argümanı olarak verilmez; FreeRDP gerekirse kullanıcıdan password ister. Command preview ve history içinde password bulunmaz.

## FreeRDP Ayarları

UI'da `Settings` ekranından binary seçilir:

- `auto`
- `MacFreeRDP`
- `sdl-freerdp`
- `xfreerdp`
- `custom`

Paketli uygulamada `auto`, önce `.app/Contents/Resources/bin` altındaki bundled FreeRDP binary'lerini bulur. Binary bulunamazsa UI kurulum önerisi olarak `brew install freerdp` gösterir.

## Örnek Connection

UI'da `New connection` ile:

- Name: `Office PC`
- Host: `192.168.1.50`
- Port: `3389`
- Username: `testuser`
- Display mode: `Selected monitors`
- Resolution mode: `Dynamic`
- Clipboard: açık
- Ignore certificate warning: ihtiyaca göre

API örneği:

```bash
curl -X POST http://127.0.0.1:5088/api/connections \
  -H 'Content-Type: application/json' \
  -d '{
    "name": "Office PC",
    "host": "192.168.1.50",
    "port": 3389,
    "username": "testuser",
    "tags": ["office"],
    "savePassword": false,
    "isFavorite": true,
    "displaySettings": {
      "displayMode": "SelectedMonitors",
      "selectedMonitorIds": [0, 1],
      "resolutionMode": "Dynamic",
      "width": 1920,
      "height": 1080,
      "enableClipboard": true,
      "enableAudio": false,
      "enableDriveRedirection": false,
      "enableSmartSizing": false,
      "ignoreCertificateWarning": false
    }
  }'
```

## Multi Monitor

Monitor algılama:

```http
GET /api/monitors
```

Backend seçili FreeRDP binary ile şu argümanı çalıştırır:

```bash
sdl-freerdp /list:monitor
```

Parse edilemeyen çıktı UI'da raw olarak gösterilir. Kullanıcı monitor id'lerini manuel ekleyebilir.

3 monitörden yalnızca 0 ve 1 seçildiğinde üretilen komut mantığı:

```bash
sdl-freerdp /v:192.168.1.50:3389 /u:testuser /f /multimon /monitors:0,1 /dynamic-resolution /clipboard
```

Tüm monitorler seçildiğinde launch sırasında monitor detect yeniden yapılır ve FreeRDP bağlantısı soldan-sağa sorted `/monitors:` listesiyle `SelectedMonitors` gibi açılır:

```bash
sdl-freerdp /v:192.168.1.50:3389 /u:testuser /f /multimon /monitors:1,3,2 /dynamic-resolution /clipboard
```

Single veya Windowed modlarında `/multimon` kullanılmaz.

## Güvenlik Notları

- Shell command string çalıştırılmaz.
- FreeRDP `ProcessStartInfo.ArgumentList` ile başlatılır.
- Host, username, domain ve port backend tarafında validate edilir.
- Password DB'ye yazılmaz, loglanmaz, command preview'a eklenmez.
- Custom FreeRDP args allowlist parser'dan geçer.
- API default olarak `127.0.0.1` üzerinde dinler.
- CORS yalnızca local Vite origin'lerine izin verir.

## API

- `GET /api/connections`
- `GET /api/connections/{id}`
- `POST /api/connections`
- `PUT /api/connections/{id}`
- `DELETE /api/connections/{id}`
- `GET /api/groups`
- `POST /api/groups`
- `PUT /api/groups/{id}`
- `DELETE /api/groups/{id}`
- `GET /api/settings`
- `PUT /api/settings`
- `GET /api/monitors`
- `POST /api/connections/{id}/connect`
- `POST /api/connections/{id}/test-port`
- `GET /api/history`
- `GET /api/history/{connectionId}`
