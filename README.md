<p align="center">
  <img src="assets/banner.png" alt="DropBeam v1.0.0 — 230 KB Zero-Install QR LAN AirDrop, Resumable Multi-GB Stream & Live Clipboard" width="100%"/>
</p>

<p align="center">
  <strong>English</strong> &nbsp;·&nbsp; <a href="README.zh-CN.md"><strong>简体中文</strong></a> &nbsp;·&nbsp; <a href="#türkçe-özet"><strong>Türkçe</strong></a>
</p>

<p align="center">
  <img src="assets/badges/platform-en.svg" alt="Windows 10/11 + iOS/Android">
  <img src="assets/badges/size-en.svg" alt="230.5 KB Native EXE">
  <a href="https://github.com/rodvay/DropBeam/releases/latest"><img src="assets/badges/release-en.svg" alt="v1.0.0"></a>
  <img src="assets/badges/deps-en.svg" alt="Zero Cloud / Local LAN">
  <a href="LICENSE"><img src="assets/badges/license-en.svg" alt="MIT License"></a>
  <a href="https://linux.do"><img src="assets/badges/linuxdo-en.svg" alt="LINUX DO Community"></a>
</p>

---

**DropBeam** is a **230.5 KB, single-file, zero-dependency** native Windows 10/11 **QR LAN AirDrop & Live Bi-Directional Clipboard Bridge** — engineered so **iPhone, Android, iPad, macOS, and Linux devices require ZERO app installation**.

Double-click `DropBeam.exe`, point your phone's built-in camera at the QR code, and transfer **original 4K 60fps videos, RAW/Live Photos, entire folders, 2FA verification codes, URLs, and Windows screenshots** directly at full local Wi-Fi speed (`80–150+ MB/s`) with **zero cloud servers and zero quality loss**.

## Live Desktop ↔ Mobile Showcase

<p align="center">
  <img src="assets/screenshot-hero-zh.png" alt="DropBeam Desktop and Mobile Live Showcase" width="100%"/>
</p>

<table>
  <tr>
    <td align="center" width="50%">
      <img src="assets/screenshot-share-en.png" alt="Share to Phone (English Dark)" width="100%"/><br/>
      <sub><b>Share to Phone</b> — Files, Streaming Folder ZIP &amp; Ctrl+V Screenshots</sub>
    </td>
    <td align="center" width="50%">
      <img src="assets/screenshot-received-zh.png" alt="Received on PC" width="100%"/><br/>
      <sub><b>Received on PC</b> — Multi-GB Auto-Resume &amp; SHA-256 Verification</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="assets/screenshot-clipboard-zh.png" alt="Live Clipboard Bridge" width="100%"/><br/>
      <sub><b>Live Clipboard Bridge</b> — 1-Tap 2FA Codes &amp; URLs (Phone ↔ PC)</sub>
    </td>
    <td align="center" width="50%">
      <img src="assets/screenshot-share-tr-light.png" alt="Light Theme (Turkish)" width="100%"/><br/>
      <sub><b>Crisp Light Theme</b> — Per-Monitor V2 High-DPI &amp; Auto EN / TR / 中文</sub>
    </td>
  </tr>
</table>

---

## Why DropBeam Solves What Other QR Tools Break

1. **Zero Phone App Install & Zero Administrator Required (`asInvoker`):**
   - Unlike `HttpListener`-based tools that crash with `Error 5: Access Denied` without `netsh http add urlacl` elevation, DropBeam runs a custom async `TcpListener` HTTP/1.1 streaming server + pure C# **ISO/IEC 18004** QR encoder (`GF(256)` Reed-Solomon, 8-mask penalty scoring) — **zero admin rights, zero external DLLs, zero online QR APIs**.
2. **Clash TUN / Mihomo / Sing-box / WSL2 Fake-NIC Immunity + Hotspot Priority:**
   - Automatically filters out `198.18.0.0/15` proxy TUNs, `vEthernet (WSL)`, Hyper-V, Docker, VMware, and VirtualBox host-only adapters so your QR code **never** points to an unreachable virtual IP — while prioritizing **Physical Wi-Fi**, **Windows Mobile Hotspot (`192.168.137.1`)**, and optional **Tailscale/ZeroTier** mesh interfaces.
3. **iOS Safari OOM-Proof `8 MB` `File.slice()` Resumable Streaming + Folder ZIP:**
   - Mobile browsers crash with Out-Of-Memory when buffering monolithic multi-GB `multipart/form-data` uploads. DropBeam slices files on flash storage into **`8 MB` binary chunks** (`< 16 MB` RAM even for a 20 GB 4K ProRes video!) and **automatically resumes from the exact byte offset** if Wi-Fi blips mid-transfer.
   - Dropping an **entire folder** onto DropBeam streams an **on-the-fly `.zip` archive** directly over chunked HTTP (`0` temp disk space, `< 4 MB` RAM), with full **RFC 7233 `HTTP 206 Range`** resume and **RFC 5987 UTF-8** filenames (`中文 / Türkçe / Emoji`).
4. **Bi-Directional Live Clipboard & `Win+Shift+S` Screenshot AirDrop:**
   - Paste a 2FA code or link on your phone to push it straight into the Windows Clipboard; press `Ctrl+V` in DropBeam on Windows to push text/URLs (with plain-HTTP LAN copy compatibility!) or beam a **`Win+Shift+S` clipboard screenshot** as a lossless PNG to your phone in 1 second.
5. **Shared Office / Campus Wi-Fi Security & Reversible Firewall Helper:**
   - Every session generates a **128-bit CSPRNG ephemeral QR token** (`/s/<token>` -> `HttpOnly` session cookie) plus a **4-digit PIN** with brute-force rate-limiting (`HTTP 429`), 1-click **New QR** session revocation, optional **Confirm on PC Before Receiving**, path-traversal / NTFS ADS / DOS device sanitization, and a **1-click reversible Windows Firewall helper**.

---

## Download & Zero-SDK Build

- **Direct Portable Download (`v1.0.0`, `230.5 KB`):** [**DropBeam.exe (Releases)**](https://github.com/rodvay/DropBeam/releases/latest)
  - `SHA-256`: `F38DC130F102D43CBF59DAD8EFCABBAD46293EFBAAC65BE87DC1CA195333744A`
- **Or install via [ZeroBox](https://github.com/rodvay/ZeroBox)** (`~85 KB`) — the official modular hub for all 8 native zero-bloat tools.
- **Compile from source in 2 seconds** (uses only Windows 10/11 built-in `.NET Framework 4.x` `csc.exe`, zero Visual Studio/SDK needed):
  ```bat
  git clone https://github.com/rodvay/DropBeam.git
  cd DropBeam
  build.bat
  ```

---

<a id="türkçe-özet"></a>

## Türkçe Özet

**DropBeam v1.0.0**, Windows 10/11 ile **iPhone, Android, iPad, Mac ve Linux** arasında **telefona hiçbir uygulama kurmadan** sadece kamera ile QR okutarak tam yerel Wi-Fi hızında (`80–150+ MB/s`) dosya, klasör, ekran görüntüsü ve canlı pano aktarımı sağlayan **`230.5 KB` tek dosyalık** açık kaynaklı bir araçtır:

- **Sıfır Bulut & Sıfır Kalite Kaybı:** 4K 60fps videolar ve orijinal fotoğraflar WhatsApp/Telegram sıkıştırması olmadan doğrudan yerel ağ üzerinden akar.
- **iOS Safari Çökme Korumalı `8 MB` Dilimli Kesintisiz Yükleme:** Wi-Fi anlık kopsa bile kaldığı bayttan otomatik devam eder; klasörleri diskte geçici dosya oluşturmadan anlık **ZIP akışı** olarak telefona indirir.
- **Çift Yönlü Canlı Pano & `Ctrl+V` Ekran Görüntüsü Işınlama:** Telefondan gönderdiğiniz 2FA doğrulama kodu veya link doğrudan Windows panosuna kopyalanır; PC'de `Win+Shift+S` ile aldığınız ekran görüntüsü `Ctrl+V` ile anında telefona PNG olarak düşer.
- **Akıllı Ağ Filtresi & Güvenlik:** Clash/WSL/VMware sanal adaptörlerini otomatik eler, 128-bit tek kullanımlık QR anahtarı + 4 haneli PIN koruması ve tek tık geri alınabilir güvenlik duvarı izni sunar.

---

## Community & License

- Friendly community & open-source discussion: **[LINUX DO](https://linux.do)** — Thank you to the LINUX DO community for the inspiration and feedback!
- [MIT License](LICENSE) © 2026 [rodvay](https://github.com/rodvay)
