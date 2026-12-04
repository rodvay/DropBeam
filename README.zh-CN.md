<p align="center">
  <img src="assets/banner-zh.png" alt="DropBeam v1.1.0 — 手机免装扫码 + 原生兼容 LocalSend v2.1 + 公网 IPv6 双栈跨网直连 · 仅 275 KB" width="100%"/>
</p>

<p align="center">
  <a href="README.md"><strong>English</strong></a> &nbsp;·&nbsp; <strong>简体中文</strong> &nbsp;·&nbsp; <a href="README.md#türkçe-özet"><strong>Türkçe</strong></a>
</p>

<p align="center">
  <img src="assets/badges/platform-zh.svg" alt="相机免装扫码 + LocalSend v2.1">
  <img src="assets/badges/size-zh.svg" alt="274.5 KB 原生零依赖">
  <a href="https://github.com/rodvay/DropBeam/releases/latest"><img src="assets/badges/release-zh.svg" alt="v1.1.0"></a>
  <img src="assets/badges/deps-zh.svg" alt="零云端 · 零依赖">
  <a href="LICENSE"><img src="assets/badges/license-zh.svg" alt="MIT 协议"></a>
  <a href="https://linux.do"><img src="assets/badges/linuxdo-zh.svg" alt="LINUX DO 社区"></a>
</p>

---

**DropBeam v1.1.0** 是一款仅 **274.5 KB**、单文件免安装、零外部依赖的 Windows 10/11 **双模空投与双向实时剪贴板神器** —— 同时融合了 **「手机零安装相机扫码秒传」** 与 **「原生双向兼容 `LocalSend v2.1` 协议」**，并支持 **公网 IPv6 (`2000::/3`) 双栈跨网直连** 与 **系统蓝牙 OBEX 应急互传**！

- **临时设备没装任何 App？** 直接用手机系统相机扫一下屏幕二维码，即可跑满 Wi-Fi 带宽（`80–150+ MB/s`）互传 **4K 原片、实况原图、整个文件夹、2FA 验证码与电脑截图**。
- **主力设备装了 `LocalSend`（iOS / Android / macOS / Linux）？** 无需扫码！切换到 **「✦ LocalSend 与蓝牙」** 标签页，自动发现局域网内所有 LocalSend 设备，一键双向互传多文件与剪贴板文本！

## 电脑端 ↔ 手机端 & LocalSend 实拍预览

<p align="center">
  <img src="assets/screenshot-hero-zh.png" alt="DropBeam 电脑端与手机浏览器双向实拍" width="100%"/>
</p>

<table>
  <tr>
    <td align="center" width="50%">
      <img src="assets/screenshot-localsend-zh.png" alt="LocalSend v2.1 与蓝牙雷达" width="100%"/><br/>
      <sub><b>原生兼容 LocalSend v2.1 与蓝牙</b> — TLS/HTTP 自适应、组播发现与 IPv6 跨网直连</sub>
    </td>
    <td align="center" width="50%">
      <img src="assets/screenshot-share-zh.png" alt="分享到手机" width="100%"/><br/>
      <sub><b>分享到手机</b> — 大文件直传、文件夹流式 ZIP 与 Ctrl+V 截图空投</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="assets/screenshot-received-zh.png" alt="已接收文件" width="100%"/><br/>
      <sub><b>已接收文件</b> — 8 MB 零内存分片断点续传与 SHA-256 完整性校验</sub>
    </td>
    <td align="center" width="50%">
      <img src="assets/screenshot-clipboard-zh.png" alt="实时剪贴板互传" width="100%"/><br/>
      <sub><b>实时剪贴板互传</b> — 手机验证码一键直达电脑剪贴板 / 链接一键打开</sub>
    </td>
  </tr>
</table>

<p align="center">
  <img src="assets/screenshot-share-tr-light.png" alt="清爽浅色主题" width="88%"/><br/>
  <sub><b>三套护眼主题</b> — 原生暗色 / 清爽浅色 / 深蓝 + Per-Monitor V2 高分屏</sub>
</p>

---

## 核心工程亮点（v1.1.0 听劝重磅升级）

1. **原生完整双向兼容 `LocalSend v2.1` 协议（总程序仍仅 `274.5 KB`！）：**
   - 启动时纯内存动态生成 **RSA-2048 SHA-256 自签名 X.509 证书**，在标准端口 `53317` 首字节智能嗅探（`PrependByteStream`），**同端口无缝兼容 HTTPS (TLS) 与明文 HTTP**。
   - 同时支持 **`UDP 224.0.0.167:53317` 多播自动发现** 与 **`/24` 子网并发探测兜底**（彻底解决部分路由器/校园网屏蔽组播导致搜不到设备的痛点）。
   - 完整实现 `/api/localsend/v2/{info,register,prepare-upload,upload,cancel}` 双向收发，兼容 Flutter 客户端 `Transfer-Encoding: chunked` 流式传输、SHA-256 指纹校验以及 `text/plain` 文本免文件直达剪贴板（`204 No Content`）。
2. **真双栈 `IPv4 + 公网 IPv6 (2000::/3)` 无中介跨网直连 + 虚拟网卡过滤：**
   - 底层升级为 `IPv6Any DualMode` 双栈套接字，自动识别本机 **全球单播公网 IPv6 (`2000::/3`)** 与 **Tailscale / ZeroTier** 节点 —— 手机 5G 流量与电脑宽带只要有公网 IPv6，**无需任何第三方信令服务器（零隐私泄露、无 WebRTC 浏览器内存上限）** 即可扫码或输入 IP 跨网满速点对点直连！
   - 智能剔除 **Clash / Mihomo / Sing-box (`198.18.0.0/15`)**、`WSL2`、`Hyper-V`、`Docker`、`VMware` 等假网卡，优先选中物理 Wi-Fi 与 **Windows 移动热点 (`192.168.137.1`)**。
3. **专治 iOS Safari 大文件崩溃：`8 MB` `File.slice()` 分片断点续传 + 文件夹流式 ZIP：**
   - 采用 **`8 MB` 分片流式直写**（传 20 GB 4K 原片视频内存占用 `< 16 MB`），Wi-Fi 波动自动从精确字节偏移处续传；电脑端拖入 **整个文件夹** 零临时磁盘空间实时流式生成 ZIP，支持 `HTTP 206 Range` 断点下载。
4. **双向实时剪贴板、`Win+Shift+S` 截图投送 + 系统蓝牙 OBEX 应急通道：**
   - 手机验证码一键直达电脑剪贴板，电脑按 `Ctrl+V` 秒推文本或将刚截好的屏幕截图无损转为 PNG 投送手机；内置 Windows 原生蓝牙射频检测（`BluetoothAPIs.dll`）与一键蓝牙 OBEX 收发，在完全无网环境下也能应急传小文件。
5. **公共 Wi-Fi 防护 + 一键可逆双端口防火墙：**
   - 每次启动生成 **128-bit 随机二维码令牌** + **4 位 PIN 防爆破**（`HTTP 429`），支持一键换新码踢出旧会话与「接收前弹窗确认」；内置一键放行 / 无残留移除防火墙规则（自动覆盖扫码端口与 LocalSend `53317` TCP/UDP 端口），关闭窗口即彻底退出。

---

## 下载与 2 秒本地自编译

- **直接下载单文件便携版 (`v1.1.0`，仅 `274.5 KB`)：** [**前往 Releases 下载 DropBeam.exe**](https://github.com/rodvay/DropBeam/releases/latest)
  - `SHA-256`：`3C009CDE579E5A613B011F7DF56FCD146A20A1477A9EDF62B766A68475A69D33`
- **模块化工具箱一键安装：** 支持通过 [**ZeroBox**](https://github.com/rodvay/ZeroBox) 按需安装、SHA-256 校验更新与统一托盘启动。
- **零 SDK 源码自编译**（仅使用 Windows 10/11 自带 `.NET Framework 4.x` 编译器 `csc.exe`，无需安装 Visual Studio）：
  ```bat
  git clone https://github.com/rodvay/DropBeam.git
  cd DropBeam
  build.bat
  ```

---

## 社区与开源协议

- 感谢 **[LINUX DO](https://linux.do)** 社区的开源分享氛围，特别鸣谢 `@kzhsw` 佬友提出的协议互通与跨网直连宝贵建议！
- 基于 **[MIT License](LICENSE)** 完整开源 © 2026 [rodvay](https://github.com/rodvay)
