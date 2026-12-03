<p align="center">
  <img src="assets/banner-zh.png" alt="DropBeam v1.0.0 — 手机免装 App！230 KB 扫码局域网空投 · 超大文件断点续传 · 实时剪贴板互传" width="100%"/>
</p>

<p align="center">
  <a href="README.md"><strong>English</strong></a> &nbsp;·&nbsp; <strong>简体中文</strong> &nbsp;·&nbsp; <a href="README.md#türkçe-özet"><strong>Türkçe</strong></a>
</p>

<p align="center">
  <img src="assets/badges/platform-zh.svg" alt="Win 10/11 + 手机免装扫码">
  <img src="assets/badges/size-zh.svg" alt="230.5 KB 原生单文件">
  <a href="https://github.com/rodvay/DropBeam/releases/latest"><img src="assets/badges/release-zh.svg" alt="v1.0.0"></a>
  <img src="assets/badges/deps-zh.svg" alt="零云端 · 零依赖">
  <a href="LICENSE"><img src="assets/badges/license-zh.svg" alt="MIT 协议"></a>
  <a href="https://linux.do"><img src="assets/badges/linuxdo-zh.svg" alt="LINUX DO 社区"></a>
</p>

---

**DropBeam** 是一款仅 **230.5 KB**、单文件免安装、零外部依赖的 Windows 10/11 **扫码局域网空投与双向实时剪贴板桥** —— **手机端（iPhone / Android / iPad / Mac / Linux）无需安装任何 App**，直接用系统相机扫一下屏幕二维码，即可跑满本地 Wi-Fi 带宽（`80–150+ MB/s`）双向无损互传 **4K 原片视频、实况/RAW 原图、整个文件夹、2FA 验证码、长链接与电脑屏幕截图**！

## 电脑端 ↔ 手机端实拍预览

<p align="center">
  <img src="assets/screenshot-hero-zh.png" alt="DropBeam 电脑端与手机浏览器双向实拍" width="100%"/>
</p>

<table>
  <tr>
    <td align="center" width="50%">
      <img src="assets/screenshot-share-zh.png" alt="分享到手机" width="100%"/><br/>
      <sub><b>分享到手机</b> — 大文件直传、文件夹流式 ZIP 与 Ctrl+V 截图空投</sub>
    </td>
    <td align="center" width="50%">
      <img src="assets/screenshot-received-zh.png" alt="已接收文件" width="100%"/><br/>
      <sub><b>已接收文件</b> — 8 MB 零内存分片断点续传与 SHA-256 完整性校验</sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="assets/screenshot-clipboard-zh.png" alt="实时剪贴板互传" width="100%"/><br/>
      <sub><b>实时剪贴板互传</b> — 手机验证码一键直达电脑剪贴板 / 链接一键打开</sub>
    </td>
    <td align="center" width="50%">
      <img src="assets/screenshot-share-tr-light.png" alt="清爽浅色主题" width="100%"/><br/>
      <sub><b>三套护眼主题</b> — 原生暗色 / 清爽浅色 / 深蓝 + Per-Monitor V2 高分屏</sub>
    </td>
  </tr>
</table>

---

## 核心工程亮点（深度解决网页局域网传输痛点）

1. **手机零安装扫码秒连 + 智能过滤 Clash TUN / WSL 虚拟网卡：**
   - 摒弃需要管理员 `URLACL` 权限的 `HttpListener`，纯 C# 从零实现异步 `TcpListener` HTTP/1.1 流式服务器与标准 **ISO/IEC 18004 二维码引擎**（无需管理员权限，无任何外部 DLL 或联网二维码接口）。
   - 内置 **物理网卡智能评分算法**：自动识别并剔除 **Clash / Mihomo / Sing-box (`198.18.0.0/15`)**、`WSL2 (vEthernet)`、`Hyper-V`、`Docker`、`VMware`、`VirtualBox` 等虚拟网卡，绝不生成连不上的假二维码；优先匹配物理 Wi-Fi 与 **Windows 电脑移动热点 (`192.168.137.1`)**（无路由器环境下开电脑热点同样满速互传），同时支持手动切换 **Tailscale / ZeroTier** 异地组网网卡！
2. **专治 iOS Safari 大文件内存崩溃：`8 MB` `File.slice()` 分片断点续传 + 文件夹流式 ZIP：**
   - 普通网页上传几个 GB 的 4K 视频极易触发手机浏览器内存溢出 (`OOM`) 或网络抖动重头再来。DropBeam 采用 **`8 MB` 分片流式直写**（传 20 GB 视频手机与电脑内存占用均 `< 16 MB`），Wi-Fi 瞬断后 **自动从精确字节偏移处无感续传**，并集成移动端防息屏锁 (`Screen Wake Lock`) 与电脑端防休眠守护 (`SetThreadExecutionState`)。
   - 电脑端直接拖入 **整个文件夹**（或手机点击 **「一键打包下载 (ZIP)」**），零临时磁盘占用实时流式生成 ZIP，完整支持 **HTTP `206 Range` 断点下载/视频流播** 与 **RFC 5987 中文/多语言文件名无乱码**。
3. **双向实时剪贴板 + `Win+Shift+S` 截图一键投送：**
   - 手机粘贴短信 2FA 验证码、登录链接或代码片段，点击发送即可 **自动写入 Windows 剪贴板**。
   - 电脑端按下 `Ctrl+V`：若是文本/链接即刻同步至手机（完美兼容非 HTTPS 局域网 IP 下的一键复制！）；若是刚用 `Win+Shift+S` 截好的画面，自动无损转为高清 PNG 挂入分享列表供手机秒存！
4. **公司 / 校园公共 Wi-Fi 安全防护 + 一键可逆防火墙：**
   - 每次启动生成 **128-bit 加密随机二维码令牌** 与 **4 位 PIN 码**（连续输错 5 次自动触发 `HTTP 429` 防爆破锁定），支持 **一键换新码踢出旧连接** 与 **「接收前弹窗确认」** 模式；严格过滤路径穿越 (`..`) 与保留设备名，并提供一键放行 / 无残留移除 Windows 局域网防火墙按钮，**关闭窗口即彻底停止监听，零后台残留**。

---

## 下载与 2 秒本地自编译

- **直接下载单文件便携版 (`v1.0.0`，仅 `230.5 KB`)：** [**前往 Releases 下载 DropBeam.exe**](https://github.com/rodvay/DropBeam/releases/latest)
  - `SHA-256`：`F38DC130F102D43CBF59DAD8EFCABBAD46293EFBAAC65BE87DC1CA195333744A`
- **模块化工具箱一键安装：** 支持通过 [**ZeroBox**](https://github.com/rodvay/ZeroBox) 按需安装、SHA-256 校验更新与统一托盘启动。
- **零 SDK 源码自编译**（仅使用 Windows 10/11 自带 `.NET Framework 4.x` 编译器 `csc.exe`，无需安装 Visual Studio）：
  ```bat
  git clone https://github.com/rodvay/DropBeam.git
  cd DropBeam
  build.bat
  ```

---

## 社区与开源协议

- 感谢 **[LINUX DO](https://linux.do)** 社区的开源分享氛围与各位佬友的支持与建议！
- 基于 **[MIT License](LICENSE)** 完整开源 © 2026 [rodvay](https://github.com/rodvay)
