<p align="center">
  <img src="assets/banner.png" alt="DropBeam v1.1.0 — 275 KB QR AirDrop + Native LocalSend v2.1 + Public IPv6 Cross-Net & Live Clipboard" width="100%"/>
</p>

<p align="center">
  <strong>English</strong> &nbsp;·&nbsp; <a href="README.zh-CN.md"><strong>简体中文</strong></a> &nbsp;·&nbsp; <a href="#türkçe-özet"><strong>Türkçe</strong></a>
</p>

<p align="center">
  <img src="assets/badges/platform-en.svg" alt="Win 10/11 + QR / LocalSend v2.1">
  <img src="assets/badges/size-en.svg" alt="274.5 KB Native EXE">
  <a href="https://github.com/rodvay/DropBeam/releases/latest"><img src="assets/badges/release-en.svg" alt="v1.1.0"></a>
  <img src="assets/badges/deps-en.svg" alt="Zero Cloud / Local LAN">
  <a href="LICENSE"><img src="assets/badges/license-en.svg" alt="MIT License"></a>
  <a href="https://linux.do"><img src="assets/badges/linuxdo-en.svg" alt="LINUX DO Community"></a>
</p>

---

**DropBeam** is a **274.5 KB, single-file, zero-dependency** native Windows 10/11 **Dual-Mode AirDrop & Live Clipboard Bridge** — combining **zero-install phone camera QR transfer** with **full bidirectional `LocalSend Protocol v2.1` interoperability**, **Public IPv6 (`2000::/3`) cross-network P2P direct streaming**, and **Bluetooth OBEX**.

- **Have zero apps installed on the phone?** Point your phone's built-in camera at the QR code and transfer original 4K 60fps videos, RAW/Live Photos, entire folders, 2FA codes, URLs, and Windows screenshots at full Wi-Fi speed (`80–150+ MB/s`).
- **Already use `LocalSend` on iPhone, Android, macOS, or Linux?** DropBeam natively speaks **`LocalSend v2.1`** (ephemeral RSA-2048 X.509 TLS + plain HTTP auto-sensing on port `53317`, `UDP 224.0.0.167:53317` multicast discovery, and `/24` anti-isolation subnet scanning) — send and receive files & text directly without scanning anything!

## Live Desktop ↔ Mobile & LocalSend Showcase

<p align="center">
  <img src="assets/screenshot-hero-zh.png" alt="DropBeam Desktop and Mobile Live Showcase" width="100%"/>
</p>

<table>
  <tr>
    <td align="center" width="50%">
      <img src="assets/screenshot-localsend-zh.png" alt="LocalSend v2.1 & Bluetooth Radar" width="100%"/><br/>
      <sub><b>Native LocalSend v2.1 &amp; Bluetooth</b> — TLS/HTTP Auto-Sense, Multicast Radar &amp; IPv6 Direct</sub>
    </td>
    <td align="center" width="50%">
      <img src="assets/screenshot-share-en.png" alt="Share to Phone (English Dark)" width="100%"/><br/>
      <sub><b>Share to Phone</b> — Files, Streaming Folder ZIP &amp; Ctrl+V Screenshots</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="assets/screenshot-received-zh.png" alt="Received on PC" width="100%"/><br/>
      <sub><b>Received on PC</b> — Multi-GB Auto-Resume &amp; SHA-256 Verification</sub>
    </td>
    <td align="center" width="50%">
      <img src="assets/screenshot-clipboard-zh.png" alt="Live Clipboard Bridge" width="100%"/><br/>
      <sub><b>Live Clipboard Bridge</b> — 1-Tap 2FA Codes &amp; URLs (Phone ↔ PC)</sub>
    </td>
  </tr>
</table>

<p align="center">
  <img src="assets/screenshot-share-tr-light.png" alt="Light Theme (Turkish)" width="88%"/><br/>
  <sub><b>Crisp Light Theme</b> — Per-Monitor V2 High-DPI &amp; Auto EN / TR / 简体中文</sub>
</p>

---

## Why DropBeam v1.1.0 Stands Out

1. **Full Bidirectional `LocalSend Protocol v2.1` Engine (`274.5 KB` Total!):**
   - Generates an ephemeral in-memory **RSA-2048 SHA-256 self-signed X.509 certificate** at startup and runs a `PrependByteStream` **TLS + plain HTTP auto-sensing listener** on port `53317` (`0x16` TLS ClientHello peek).
   - Announces and discovers iOS, Android, macOS, Linux, and Windows `LocalSend` peers via **`UDP 224.0.0.167:53317` multicast** plus a fast **`/24` TCP subnet fallback scanner** when corporate/campus Wi-Fi blocks multicast.
   - Supports full inbound & outbound `/api/localsend/v2/{info,register,prepare-upload,upload,cancel}` including `Transfer-Encoding: chunked` binary streams, `SHA-256` verification, and instant `204 No Content` text-to-clipboard delivery.
2. **Dual-Stack `IPv4 + Public IPv6 (2000::/3)` Cross-Network Direct + Fake-NIC Immunity:**
   - Listens on a `DualMode` `IPv6Any` socket and automatically detects **Global Unicast Public IPv6 (`2000::/3`)** and **Tailscale/ZeroTier** addresses — enabling **direct peer-to-peer transfers across networks** (e.g., 5G cellular IPv6 ↔ home broadband IPv6) with **zero third-party WebRTC signaling servers** and **zero browser memory ceiling**.
   - Filters out `198.18.0.0/15` Clash/Mihomo/Sing-box TUNs, `vEthernet (WSL)`, Hyper-V, Docker, VMware, and VirtualBox host-only adapters while prioritizing **Physical Wi-Fi** and **Windows Mobile Hotspot (`192.168.137.1`)**.
3. **iOS Safari OOM-Proof `8 MB` `File.slice()` Resumable Streaming + Folder ZIP:**
   - Slices multi-GB uploads into **`8 MB` binary chunks** (`< 16 MB` RAM even for a 20 GB 4K ProRes video) and **automatically resumes from the exact byte offset** if Wi-Fi blips mid-transfer.
   - Dropping an **entire folder** onto DropBeam streams an **on-the-fly `.zip` archive** directly over HTTP (`0` temp disk space), with full **RFC 7233 `HTTP 206 Range`** resume and **RFC 5987 UTF-8** filenames.
4. **Live Bi-Directional Clipboard, `Win+Shift+S` Screenshot Beam & Bluetooth OBEX:**
   - Push 2FA codes or links Phone ↔ PC in 1 tap, press `Ctrl+V` on Windows to beam clipboard screenshots as lossless PNGs, or use native Windows **Bluetooth OBEX (`BluetoothAPIs.dll` + `fsquirt`)** for offline air-gapped micro-transfers when zero Wi-Fi/hotspot is available.
5. **Shared Wi-Fi Security & Reversible Firewall Helper:**
   - **128-bit CSPRNG ephemeral QR token** + **4-digit PIN** (`HTTP 429` brute-force lockout), 1-click **New QR** session revocation, optional **Confirm Before Receiving**, strict filename sanitization, and a **1-click reversible Windows Firewall helper** covering both DropBeam HTTP and LocalSend TCP/UDP `53317`.

---

## Download & Zero-SDK Build

- **Direct Portable Download (`v1.1.0`, `274.5 KB`):** [**DropBeam.exe (Releases)**](https://github.com/rodvay/DropBeam/releases/latest)
  - `SHA-256`: `3C009CDE579E5A613B011F7DF56FCD146A20A1477A9EDF62B766A68475A69D33`
- **Or install via [ZeroBox](https://github.com/rodvay/ZeroBox)** (`~83 KB`) — the official modular hub for all 8 native zero-bloat tools.
- **Compile from source in 2 seconds** (uses only Windows 10/11 built-in `.NET Framework 4.x` `csc.exe`, zero Visual Studio/SDK needed):
  ```bat
  git clone https://github.com/rodvay/DropBeam.git
  cd DropBeam
  build.bat
  ```

---

<a id="türkçe-özet"></a>

## Türkçe Özet

**DropBeam v1.1.0**, Windows 10/11 ile **iPhone, Android, iPad, Mac ve Linux** arasında hem **telefona hiçbir uygulama kurmadan kamera ile QR okutarak** hem de **yerleşik çift yönlü `LocalSend v2.1` protokolüyle** tam yerel hızda (`80–150+ MB/s`) dosya, klasör, ekran görüntüsü ve canlı pano aktarımı sağlayan **`274.5 KB` tek dosyalık** açık kaynaklı bir araçtır:

- **Çift Yönlü `LocalSend v2.1` Uyumu:** Bellekte anlık RSA-2048 X.509 TLS sertifikası üretir, `53317` portunda HTTPS/HTTP otomatik algılar ve `UDP 224.0.0.167:53317` çoklu yayın + `/24` alt ağ taramasıyla ağdaki tüm LocalSend cihazlarıyla doğrudan dosya ve metin alışverişi yapar.
- **Çift Yığın `IPv4 + Genel IPv6 (2000::/3)` Ağlar Arası Doğrudan Bağlantı & Bluetooth OBEX:** Üçüncü taraf sunucu olmadan 5G ↔ Ev IPv6 veya Tailscale üzerinden doğrudan aktarım sağlar; Wi-Fi olmayan ortamlarda yerleşik Windows Bluetooth OBEX kanalını sunar.
- **iOS Safari Çökme Korumalı `8 MB` Dilimli Kesintisiz Yükleme & Klasör ZIP Akışı:** Çoklu GB 4K videolarda bağlantı kopsa bile kaldığı bayttan devam eder; klasörleri geçici dosya oluşturmadan anlık ZIP akışı olarak indirir.

---

## Community & License

- Friendly community & open-source discussion: **[LINUX DO](https://linux.do)** — Special thanks to `@kzhsw` and the LINUX DO community for the protocol interoperability feedback!
- [MIT License](LICENSE) © 2026 [rodvay](https://github.com/rodvay)
