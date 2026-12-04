using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("DropBeam")]
[assembly: AssemblyDescription("Zero-Install QR LAN AirDrop, LocalSend v2.1, Dual-Stack IPv6 & Live Clipboard Bridge")]
[assembly: AssemblyCompany("rodvay")]
[assembly: AssemblyProduct("DropBeam")]
[assembly: AssemblyCopyright("Copyright © 2026 rodvay (MIT)")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace DropBeam
{
    internal sealed class LaunchOptions
    {
        public bool DemoMode;
        public string ForceLang;
        public string ForceTheme;
        public int InitialTab = 0;
        public string ScreenshotPath;
        public bool StartMinimized;
        public readonly List<string> InitialSharePaths = new List<string>();

        public static LaunchOptions Parse(string[] args)
        {
            LaunchOptions o = new LaunchOptions();
            if (args == null) return o;
            for (int i = 0; i < args.Length; i++)
            {
                string a = (args[i] ?? "").Trim();
                if (string.IsNullOrEmpty(a)) continue;
                if (string.Equals(a, "--demo", StringComparison.OrdinalIgnoreCase)) o.DemoMode = true;
                else if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase)) o.StartMinimized = true;
                else if (a.StartsWith("--lang=", StringComparison.OrdinalIgnoreCase)) o.ForceLang = a.Substring(7).Trim().ToLowerInvariant();
                else if (a.StartsWith("--theme=", StringComparison.OrdinalIgnoreCase)) o.ForceTheme = a.Substring(8).Trim().ToLowerInvariant();
                else if (a.StartsWith("--shot=", StringComparison.OrdinalIgnoreCase)) o.ScreenshotPath = a.Substring(7).Trim().Trim('"');
                else if (a.StartsWith("--tab=", StringComparison.OrdinalIgnoreCase))
                {
                    int t;
                    if (int.TryParse(a.Substring(6).Trim(), out t) && t >= 0 && t <= 3) o.InitialTab = t;
                }
                else if (File.Exists(a) || Directory.Exists(a))
                {
                    o.InitialSharePaths.Add(a);
                }
            }
            return o;
        }
    }

    internal sealed class ThemePalette
    {
        public string Id;
        public bool IsDark;
        public Color Bg;
        public Color Surface;
        public Color SurfaceAlt;
        public Color Hover;
        public Color Border;
        public Color Text;
        public Color Muted;
        public Color Subtle;
        public Color Accent;
        public Color Good;
        public Color Warn;
        public Color Danger;
        public Color Violet;

        public static ThemePalette Get(string id)
        {
            if (id == "light")
            {
                return new ThemePalette
                {
                    Id = "light", IsDark = false,
                    Bg = Color.FromArgb(241, 245, 249),
                    Surface = Color.FromArgb(255, 255, 255),
                    SurfaceAlt = Color.FromArgb(248, 250, 252),
                    Hover = Color.FromArgb(226, 232, 240),
                    Border = Color.FromArgb(203, 213, 225),
                    Text = Color.FromArgb(15, 23, 42),
                    Muted = Color.FromArgb(71, 85, 105),
                    Subtle = Color.FromArgb(100, 116, 139),
                    Accent = Color.FromArgb(2, 132, 199),
                    Good = Color.FromArgb(5, 150, 105),
                    Warn = Color.FromArgb(217, 119, 6),
                    Danger = Color.FromArgb(220, 38, 38),
                    Violet = Color.FromArgb(124, 58, 237)
                };
            }
            if (id == "slate")
            {
                return new ThemePalette
                {
                    Id = "slate", IsDark = true,
                    Bg = Color.FromArgb(15, 23, 42),
                    Surface = Color.FromArgb(30, 41, 59),
                    SurfaceAlt = Color.FromArgb(39, 52, 73),
                    Hover = Color.FromArgb(51, 65, 85),
                    Border = Color.FromArgb(62, 79, 105),
                    Text = Color.FromArgb(248, 250, 252),
                    Muted = Color.FromArgb(148, 163, 184),
                    Subtle = Color.FromArgb(100, 116, 139),
                    Accent = Color.FromArgb(56, 189, 248),
                    Good = Color.FromArgb(52, 211, 153),
                    Warn = Color.FromArgb(251, 191, 36),
                    Danger = Color.FromArgb(248, 113, 113),
                    Violet = Color.FromArgb(167, 139, 250)
                };
            }
            // Default: Fluent Dark
            return new ThemePalette
            {
                Id = "fluent", IsDark = true,
                Bg = Color.FromArgb(11, 15, 23),
                Surface = Color.FromArgb(18, 24, 36),
                SurfaceAlt = Color.FromArgb(24, 32, 48),
                Hover = Color.FromArgb(32, 43, 64),
                Border = Color.FromArgb(39, 53, 77),
                Text = Color.FromArgb(241, 245, 249),
                Muted = Color.FromArgb(148, 163, 184),
                Subtle = Color.FromArgb(100, 116, 139),
                Accent = Color.FromArgb(56, 189, 248),
                Good = Color.FromArgb(52, 211, 153),
                Warn = Color.FromArgb(251, 191, 36),
                Danger = Color.FromArgb(248, 113, 113),
                Violet = Color.FromArgb(167, 139, 250)
            };
        }
    }

    internal static class GdiDraw
    {
        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180f, 90f);
            p.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            p.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            p.CloseFigure();
            return p;
        }

        public static void FillRounded(Graphics g, RectangleF r, float rad, Color fill)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = RoundedRect(r, rad))
            using (SolidBrush b = new SolidBrush(fill))
                g.FillPath(b, p);
        }

        public static void DrawRounded(Graphics g, RectangleF r, float rad, Color stroke, float width)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = RoundedRect(r, rad))
            using (Pen pen = new Pen(stroke, width))
                g.DrawPath(pen, p);
        }
    }

    internal sealed class MainForm : Form
    {
        public const string AppVersion = "1.1.0";

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        private readonly LaunchOptions _opts;
        private readonly DropBeamServer _server;
        private readonly LocalSendEngine _localSend;
        private readonly string _settingsFile;
        private readonly string _clipTempDir;

        private string _lang;
        private ThemePalette _theme;
        private int _activeTab;
        private float _scale = 1.0f;
        private bool _firewallAllowed;
        private bool _btAvailable;
        private bool _dragHovering;

        private List<LanCandidate> _adapters = new List<LanCandidate>();
        private int _selectedAdapterIdx = 0;
        private Bitmap _qrBitmap;
        private string _lastQrPayload = "";

        private int _scrollOffset = 0;
        private int _maxScroll = 0;
        private string _hoverId = "";
        private readonly Dictionary<string, Rectangle> _hitMap = new Dictionary<string, Rectangle>(StringComparer.Ordinal);

        private string _toastMsg = "";
        private Color _toastColor = Color.FromArgb(52, 211, 153);
        private DateTime _toastUntil = DateTime.MinValue;

        private System.Windows.Forms.Timer _uiTimer;
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private ContextMenuStrip _adapterMenu;

        // Tracked GDI fonts (disposed cleanly on DPI/close -> 0 GDI leaks)
        private Font _fBrand;
        private Font _fSub;
        private Font _fSecTitle;
        private Font _fBody;
        private Font _fBodyBold;
        private Font _fSmall;
        private Font _fMono;
        private Font _fPin;

        public MainForm(LaunchOptions opts)
        {
            _opts = opts;
            _activeTab = opts.InitialTab;

            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DropBeam");
            try { Directory.CreateDirectory(appData); } catch { }
            _settingsFile = Path.Combine(appData, "settings.ini");
            _clipTempDir = Path.Combine(Path.GetTempPath(), "DropBeamClips");

            string defaultRecv = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "DropBeam");
            string savedLang = "";
            string savedTheme = "fluent";
            string savedRecv = defaultRecv;
            bool savedPinLock = true;
            bool savedAutoCopy = true;
            bool savedAskApproval = false;

            LoadSettings(ref savedLang, ref savedTheme, ref savedRecv, ref savedPinLock, ref savedAutoCopy, ref savedAskApproval);

            _lang = !string.IsNullOrEmpty(opts.ForceLang) ? opts.ForceLang : (!string.IsNullOrEmpty(savedLang) ? savedLang : Loc.DetectSystemLang());
            _theme = ThemePalette.Get(!string.IsNullOrEmpty(opts.ForceTheme) ? opts.ForceTheme : savedTheme);

            _server = new DropBeamServer(savedRecv);
            _server.RequirePinOrQr = savedPinLock;
            _server.AutoCopyIncomingText = savedAutoCopy;
            _server.RequirePcApproval = savedAskApproval;
            _server.StateChanged += OnServerStateChanged;
            _server.IncomingTextReceived += OnIncomingPhoneText;
            _server.UploadApprovalCallback = OnConfirmIncomingUpload;

            _localSend = new LocalSendEngine(_server);
            _localSend.PeersChanged += OnServerStateChanged;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AutoScaleMode = AutoScaleMode.None;
            AllowDrop = true;
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterScreen;
            Text = "DropBeam — QR LAN AirDrop, LocalSend v2.1 & Live Clipboard";

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            UpdateDpiScale(false);
            ClientSize = new Size(S(1080), S(690));
            MinimumSize = new Size(S(920), S(590));
            BackColor = _theme.Bg;

            InitTrayAndMenus();

            RefreshAdapters();
            try
            {
                _server.Start(DropBeamServer.DefaultPreferredPort);
                _localSend.Start(LocalSendEngine.DefaultPort);
            }
            catch (Exception ex)
            {
                ShowToast("Port Error: " + ex.Message, _theme.Danger);
            }

            if (_opts.DemoMode)
            {
                _server.SeedDemoData();
                _localSend.SeedDemoPeers();
                _firewallAllowed = true;
                _btAvailable = true;
            }
            else
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    _firewallAllowed = SystemHelper.CheckFirewallRuleExists();
                    _btAvailable = SystemHelper.IsBluetoothRadioAvailable();
                    SafeInvalidate();
                });
            }

            for (int i = 0; i < _opts.InitialSharePaths.Count; i++)
                _server.AddSharedPath(_opts.InitialSharePaths[i]);

            RebuildQrIfNeeded();

            NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;

            _uiTimer = new System.Windows.Forms.Timer();
            _uiTimer.Interval = 900;
            _uiTimer.Tick += OnUiTimerTick;
            _uiTimer.Start();

            if (_opts.StartMinimized)
            {
                WindowState = FormWindowState.Minimized;
                ShowInTaskbar = false;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDarkTitleBar();
            UpdateDpiScale(true);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!string.IsNullOrEmpty(_opts.ScreenshotPath))
            {
                System.Windows.Forms.Timer shotTimer = new System.Windows.Forms.Timer();
                shotTimer.Interval = 450;
                shotTimer.Tick += delegate
                {
                    shotTimer.Stop();
                    shotTimer.Dispose();
                    CaptureSelfScreenshot(_opts.ScreenshotPath);
                    Close();
                };
                shotTimer.Start();
            }
        }

        private void CaptureSelfScreenshot(string outPath)
        {
            try
            {
                string dir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                using (Bitmap bmp = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        PaintDashboard(g, ClientRectangle);
                    }
                    bmp.Save(outPath, ImageFormat.Png);
                }
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_DPICHANGED = 0x02E0;
            if (m.Msg == WM_DPICHANGED)
            {
                int newDpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                float nextScale = Math.Max(1.0f, newDpi / 96.0f);
                if (Math.Abs(nextScale - _scale) > 0.01f)
                {
                    _scale = nextScale;
                    RebuildFonts();
                    _lastQrPayload = "";
                    RebuildQrIfNeeded();
                    Invalidate();
                }
            }
            base.WndProc(ref m);
        }

        private int S(float v) { return (int)Math.Round(v * _scale); }

        private void UpdateDpiScale(bool resizeIfChanged)
        {
            float next = 1.0f;
            try
            {
                if (IsHandleCreated)
                {
                    uint dpi = GetDpiForWindow(Handle);
                    if (dpi >= 72) next = dpi / 96.0f;
                }
                else
                {
                    using (Graphics g = CreateGraphics())
                        next = g.DpiX / 96.0f;
                }
            }
            catch { }

            if (next < 1.0f) next = 1.0f;
            bool changed = Math.Abs(next - _scale) > 0.01f;
            _scale = next;
            RebuildFonts();
            if (changed && resizeIfChanged)
            {
                ClientSize = new Size(S(1080), S(690));
                MinimumSize = new Size(S(920), S(590));
            }
        }

        private void RebuildFonts()
        {
            DisposeFonts();
            string uiFamily = (_lang == "zh") ? "Microsoft YaHei UI" : "Segoe UI";
            _fBrand = new Font(uiFamily, 14.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _fSub = new Font(uiFamily, 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _fSecTitle = new Font(uiFamily, 13.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _fBody = new Font(uiFamily, 12.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _fBodyBold = new Font(uiFamily, 12.5f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _fSmall = new Font(uiFamily, 11.2f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _fMono = new Font("Consolas", 12.2f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
            _fPin = new Font("Consolas", 15.0f * _scale, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        private void DisposeFonts()
        {
            if (_fBrand != null) { _fBrand.Dispose(); _fBrand = null; }
            if (_fSub != null) { _fSub.Dispose(); _fSub = null; }
            if (_fSecTitle != null) { _fSecTitle.Dispose(); _fSecTitle = null; }
            if (_fBody != null) { _fBody.Dispose(); _fBody = null; }
            if (_fBodyBold != null) { _fBodyBold.Dispose(); _fBodyBold = null; }
            if (_fSmall != null) { _fSmall.Dispose(); _fSmall = null; }
            if (_fMono != null) { _fMono.Dispose(); _fMono = null; }
            if (_fPin != null) { _fPin.Dispose(); _fPin = null; }
        }

        private void ApplyDarkTitleBar()
        {
            if (!IsHandleCreated) return;
            try
            {
                int dark = _theme.IsDark ? 1 : 0;
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
                DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
            }
            catch { }
        }

        private void InitTrayAndMenus()
        {
            _adapterMenu = new ContextMenuStrip();
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Opening += delegate
            {
                _trayMenu.Items.Clear();
                _trayMenu.Items.Add(T("Open DropBeam", "DropBeam'i Aç", "打开 DropBeam 主界面"), null, delegate { RestoreFromTray(); });
                _trayMenu.Items.Add(T("Share Clipboard Now", "Panoyu Şimdi Paylaş", "立即推送当前剪贴板"), null, delegate { ShareCurrentWindowsClipboard(); });
                _trayMenu.Items.Add(new ToolStripSeparator());
                _trayMenu.Items.Add(T("Exit Completely", "Tamamen Çık", "完全退出"), null, delegate
                {
                    Close();
                });
            };

            _trayIcon = new NotifyIcon();
            try { _trayIcon.Icon = Icon ?? SystemIcons.Application; } catch { }
            _trayIcon.Text = "DropBeam — QR LAN AirDrop";
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { RestoreFromTray(); };
        }

        private void RestoreFromTray()
        {
            Show();
            ShowInTaskbar = true;
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Activate();
        }

        private void OnNetworkAddressChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            try { BeginInvoke((MethodInvoker)delegate { RefreshAdapters(); RebuildQrIfNeeded(); Invalidate(); }); }
            catch { }
        }

        private void RefreshAdapters()
        {
            string prevIp = CurrentSelectedIp();
            if (_opts.DemoMode)
            {
                _adapters = new List<LanCandidate>
                {
                    new LanCandidate { InterfaceName = "Wi-Fi 6E", Description = "Intel Wi-Fi 6E AX211", IpAddress = "192.168.50.8", Kind = AdapterKind.PhysicalWifi, Score = 115, HasGateway = true },
                    new LanCandidate { InterfaceName = "Hotspot", Description = "Microsoft Wi-Fi Direct", IpAddress = "192.168.137.1", Kind = AdapterKind.MobileHotspot, Score = 92, HasGateway = false }
                };
                _selectedAdapterIdx = 0;
                return;
            }

            _adapters = NetworkDiscovery.DiscoverAdapters(false);
            _selectedAdapterIdx = 0;
            for (int i = 0; i < _adapters.Count; i++)
            {
                if (_adapters[i].IpAddress == prevIp)
                {
                    _selectedAdapterIdx = i;
                    break;
                }
            }
        }

        private string CurrentSelectedIp()
        {
            if (_adapters == null || _adapters.Count == 0) return "127.0.0.1";
            if (_selectedAdapterIdx < 0 || _selectedAdapterIdx >= _adapters.Count) _selectedAdapterIdx = 0;
            return _adapters[_selectedAdapterIdx].IpAddress;
        }

        private void RebuildQrIfNeeded()
        {
            string url = _server.BuildQrUrl(CurrentSelectedIp());
            string key = url + "|" + _scale.ToString("0.00");
            if (key == _lastQrPayload && _qrBitmap != null) return;
            _lastQrPayload = key;

            if (_qrBitmap != null) { _qrBitmap.Dispose(); _qrBitmap = null; }
            try
            {
                QrCodeMatrix qr = QrCodeMatrix.EncodeText(url, QrEccLevel.Medium);
                _qrBitmap = qr.RenderBitmap(S(212), 4, Color.FromArgb(12, 18, 28), Color.White);
            }
            catch { }
        }

        private void OnUiTimerTick(object sender, EventArgs e)
        {
            if (!_opts.DemoMode)
                _server.SampleThroughputTick();
            Invalidate();
        }

        private void OnServerStateChanged()
        {
            SafeInvalidate();
        }

        private void OnIncomingPhoneText(string text, string senderDevice)
        {
            if (IsDisposed) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (_server.AutoCopyIncomingText && !string.IsNullOrEmpty(text))
                    {
                        try { Clipboard.SetText(text); } catch { }
                        ShowToast(T("Copied from ", "Panoya kopyalandı: ", "已自动复制来自 ") + senderDevice, _theme.Good);
                    }
                    else
                    {
                        ShowToast(T("New text from ", "Yeni metin geldi: ", "收到新文本：") + senderDevice, _theme.Accent);
                    }
                    Invalidate();
                });
            }
            catch { }
        }

        private bool OnConfirmIncomingUpload(string fileName, long sizeBytes, string device, string ip)
        {
            bool accepted = false;
            try
            {
                Invoke((MethodInvoker)delegate
                {
                    RestoreFromTray();
                    string msg = string.Format(
                        T("Accept incoming file from {0} ({1})?\n\nFile: {2}\nSize: {3}",
                          "{0} ({1}) cihazından gelen dosya kabul edilsin mi?\n\nDosya: {2}\nBoyut: {3}",
                          "是否接收来自 {0} ({1}) 的文件？\n\n文件名：{2}\n大小：{3}"),
                        device, ip, fileName, Loc.FormatBytes(sizeBytes));
                    DialogResult dr = MessageBox.Show(this, msg, "DropBeam — " + T("Incoming Transfer", "Gelen Dosya Onayı", "接收文件确认"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    accepted = (dr == DialogResult.Yes);
                });
            }
            catch { accepted = false; }
            return accepted;
        }

        private void SafeInvalidate()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((MethodInvoker)delegate { RebuildQrIfNeeded(); Invalidate(); }); }
            catch { }
        }

        private string T(string en, string tr, string zh)
        {
            return Loc.T(_lang, en, tr, zh);
        }

        private void ShowToast(string msg, Color color)
        {
            _toastMsg = msg;
            _toastColor = color;
            _toastUntil = DateTime.UtcNow.AddSeconds(2.6);
            Invalidate();
        }

        // ── Drag & Drop + Keyboard Shortcuts ──

        protected override void OnDragEnter(DragEventArgs drgevent)
        {
            base.OnDragEnter(drgevent);
            if (drgevent.Data != null && (drgevent.Data.GetDataPresent(DataFormats.FileDrop) || drgevent.Data.GetDataPresent(DataFormats.UnicodeText)))
            {
                drgevent.Effect = DragDropEffects.Copy;
                _dragHovering = true;
                Invalidate();
            }
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            _dragHovering = false;
            Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs drgevent)
        {
            base.OnDragDrop(drgevent);
            _dragHovering = false;
            if (drgevent.Data == null) return;

            if (drgevent.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] paths = drgevent.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null && paths.Length > 0)
                {
                    int added = 0;
                    for (int i = 0; i < paths.Length; i++)
                    {
                        if (_server.AddSharedPath(paths[i]) != null) added++;
                    }
                    _activeTab = 0;
                    ShowToast(string.Format(T("Ready to download on phone ({0} item)", "{0} öğe telefona indirmeye hazır", "已添加 {0} 项，手机端可立即下载"), added), _theme.Good);
                }
            }
            else if (drgevent.Data.GetDataPresent(DataFormats.UnicodeText))
            {
                string txt = drgevent.Data.GetData(DataFormats.UnicodeText) as string;
                if (!string.IsNullOrWhiteSpace(txt))
                {
                    _server.PushPcClipboardText(txt);
                    _activeTab = 2;
                    ShowToast(T("Text pushed to phone!", "Metin telefona gönderildi!", "文本已推送到手机端！"), _theme.Good);
                }
            }
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control && e.KeyCode == Keys.V)
            {
                ShareCurrentWindowsClipboard();
                e.Handled = true;
            }
        }

        private void ShareCurrentWindowsClipboard()
        {
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    StringCollection files = Clipboard.GetFileDropList();
                    int n = 0;
                    foreach (string f in files)
                    {
                        if (_server.AddSharedPath(f) != null) n++;
                    }
                    _activeTab = 0;
                    ShowToast(string.Format(T("Shared {0} clipboard file(s)", "Panodan {0} dosya paylaşıldı", "已从剪贴板添加 {0} 个文件"), n), _theme.Good);
                }
                else if (Clipboard.ContainsImage())
                {
                    using (Image img = Clipboard.GetImage())
                    {
                        if (img != null)
                        {
                            Directory.CreateDirectory(_clipTempDir);
                            string shotFile = Path.Combine(_clipTempDir, "Clipboard_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
                            img.Save(shotFile, ImageFormat.Png);
                            _server.AddSharedPath(shotFile);
                            _activeTab = 0;
                            ShowToast(T("Clipboard screenshot shared as PNG!", "Ekran görüntüsü PNG olarak paylaşıldı!", "剪贴板截图已转为 PNG 分享至手机！"), _theme.Good);
                        }
                    }
                }
                else if (Clipboard.ContainsText())
                {
                    string txt = Clipboard.GetText();
                    if (!string.IsNullOrWhiteSpace(txt))
                    {
                        _server.PushPcClipboardText(txt);
                        _activeTab = 2;
                        ShowToast(T("Clipboard text beamed to phone!", "Pano metni telefona ışınlandı!", "剪贴板文本已实时同步至手机！"), _theme.Good);
                    }
                }
                else
                {
                    ShowToast(T("Clipboard is empty", "Pano boş", "当前剪贴板为空"), _theme.Warn);
                }
            }
            catch (Exception ex)
            {
                ShowToast(ex.Message, _theme.Danger);
            }
        }

        // ── Custom Fluent Painting ──

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintDashboard(e.Graphics, ClientRectangle);
        }

        private void PaintDashboard(Graphics g, Rectangle bounds)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(_theme.Bg);

            _hitMap.Clear();

            int pad = S(16);
            int topH = S(58);

            // ── TOP BAR ──
            Rectangle topRect = new Rectangle(0, 0, bounds.Width, topH);
            using (SolidBrush sb = new SolidBrush(_theme.Surface))
                g.FillRectangle(sb, topRect);
            using (Pen bp = new Pen(_theme.Border, 1f))
                g.DrawLine(bp, 0, topH - 1, bounds.Width, topH - 1);

            // Brand Icon
            Rectangle logoRect = new Rectangle(pad, S(12), S(34), S(34));
            using (LinearGradientBrush lg = new LinearGradientBrush(logoRect, _theme.Accent, _theme.Good, 45f))
            using (GraphicsPath lp = GdiDraw.RoundedRect(logoRect, S(9)))
                g.FillPath(lg, lp);
            DrawBoltGlyph(g, logoRect, Color.FromArgb(8, 16, 26));

            string title = "DropBeam";
            SizeF titleSz = g.MeasureString(title, _fBrand);
            using (SolidBrush tb = new SolidBrush(_theme.Text))
                g.DrawString(title, _fBrand, tb, logoRect.Right + S(10), S(10));

            Rectangle verPill = new Rectangle(logoRect.Right + S(14) + (int)titleSz.Width, S(13), S(48), S(19));
            GdiDraw.FillRounded(g, verPill, S(6), Color.FromArgb(38, _theme.Accent));
            DrawCenteredText(g, "v" + AppVersion, _fSmall, _theme.Accent, verPill);

            // Server Status Pill
            bool live = _server.IsRunning;
            string statStr = live
                ? (T("LIVE · Port ", "AKTİF · Port ", "服务运行中 · 端口 ") + _server.Port)
                : T("PAUSED", "DURAKLATILDI", "已暂停监听");
            int statW = MeasurePillWidth(g, statStr, _fSmall, S(22));
            Rectangle statPill = new Rectangle(verPill.Right + S(8), S(13), statW, S(19));
            Color statCol = live ? _theme.Good : _theme.Warn;
            GdiDraw.FillRounded(g, statPill, S(6), Color.FromArgb(35, statCol));
            DrawCenteredText(g, statStr, _fSmall, statCol, statPill);

            string subtitle = T(
                "Zero-Install QR AirDrop · LocalSend v2.1 Protocol · Dual-Stack IPv4/IPv6 · Live Clipboard",
                "Kurulumsuz QR Aktarım · LocalSend v2.1 Uyumlu · Çift Yığın IPv4/IPv6 · Canlı Pano",
                "免装扫码空投 · 原生兼容 LocalSend v2.1 · 公网 IPv6 双栈跨网直连 · 实时剪贴板");
            using (SolidBrush mb = new SolidBrush(_theme.Muted))
                g.DrawString(subtitle, _fSmall, mb, logoRect.Right + S(10), S(33));

            // Right Header Controls: Language | Theme | Firewall
            int rx = bounds.Width - pad;
            string[] langs = new string[] { "zh", "tr", "en" };
            string[] langLbls = new string[] { "中文", "TR", "EN" };
            for (int i = 0; i < langs.Length; i++)
            {
                int bw = S(i == 0 ? 44 : 34);
                rx -= bw;
                Rectangle lr = new Rectangle(rx, S(15), bw, S(28));
                bool active = (_lang == langs[i]);
                GdiDraw.FillRounded(g, lr, S(6), active ? _theme.Accent : (_hoverId == "lang_" + langs[i] ? _theme.Hover : _theme.SurfaceAlt));
                GdiDraw.DrawRounded(g, lr, S(6), _theme.Border, 1f);
                DrawCenteredText(g, langLbls[i], _fBodyBold, active ? Color.FromArgb(8, 18, 28) : _theme.Text, lr);
                _hitMap["lang_" + langs[i]] = lr;
                rx -= S(4);
            }

            rx -= S(6);
            string themeLbl = T("Theme: ", "Tema: ", "主题：") + (_theme.Id == "fluent" ? T("Dark", "Koyu", "暗色") : (_theme.Id == "light" ? T("Light", "Açık", "浅色") : T("Slate", "Arduvaz", "深蓝")));
            int thW = MeasurePillWidth(g, themeLbl, _fBodyBold, S(22));
            rx -= thW;
            Rectangle thRect = new Rectangle(rx, S(15), thW, S(28));
            DrawButton(g, thRect, themeLbl, "btn_theme", false, _theme.SurfaceAlt, _theme.Text);
            rx -= S(8);

            string fwLbl = _firewallAllowed
                ? T("✓ LAN Firewall Ready", "✓ Güvenlik Duvarı Açık", "✓ 防火墙已放行")
                : T("+ Allow LAN Firewall", "+ Duvar İzni Ver", "+ 一键放行防火墙");
            int fwW = MeasurePillWidth(g, fwLbl, _fBodyBold, S(24));
            rx -= fwW;
            Rectangle fwRect = new Rectangle(rx, S(15), fwW, S(28));
            DrawButton(g, fwRect, fwLbl, "btn_firewall", false, _firewallAllowed ? Color.FromArgb(32, _theme.Good) : _theme.SurfaceAlt, _firewallAllowed ? _theme.Good : _theme.Warn);

            // ── MAIN BODY COLUMNS ──
            int bodyY = topH + pad;
            int bodyH = bounds.Height - bodyY - pad;
            int leftW = S(316);

            Rectangle leftCard = new Rectangle(pad, bodyY, leftW, bodyH);
            PaintLeftQrPanel(g, leftCard);

            int rightX = leftCard.Right + pad;
            int rightW = bounds.Width - rightX - pad;
            Rectangle rightArea = new Rectangle(rightX, bodyY, rightW, bodyH);
            PaintRightWorkspace(g, rightArea);

            // Drag Overlay
            if (_dragHovering)
            {
                Rectangle dropOv = new Rectangle(pad, bodyY, bounds.Width - pad * 2, bodyH);
                using (SolidBrush ov = new SolidBrush(Color.FromArgb(215, _theme.Bg)))
                    g.FillRectangle(ov, dropOv);
                GdiDraw.DrawRounded(g, dropOv, S(14), _theme.Accent, 2.5f);
                DrawCenteredText(g, T("Drop Files, Folders, or Text Anywhere to Beam Instantly!", "Dosya, Klasör veya Metni Bırakın — Telefona Anında Işınlansın!", "松开鼠标即可分享文件、整个文件夹或文本至手机！"), _fBrand, _theme.Accent, dropOv);
            }

            // Toast Notification
            if (DateTime.UtcNow < _toastUntil && !string.IsNullOrEmpty(_toastMsg))
            {
                int tw = MeasurePillWidth(g, _toastMsg, _fBodyBold, S(34));
                Rectangle tr = new Rectangle((bounds.Width - tw) / 2, bounds.Height - S(48), tw, S(32));
                GdiDraw.FillRounded(g, tr, S(16), _toastColor);
                DrawCenteredText(g, _toastMsg, _fBodyBold, Color.FromArgb(8, 16, 24), tr);
            }
        }

        private void PaintLeftQrPanel(Graphics g, Rectangle card)
        {
            GdiDraw.FillRounded(g, card, S(12), _theme.Surface);
            GdiDraw.DrawRounded(g, card, S(12), _theme.Border, 1f);

            int p = S(14);
            int y = card.Y + p;

            // Header
            using (SolidBrush ab = new SolidBrush(_theme.Accent))
                g.FillRectangle(ab, card.X + p, y + S(2), S(4), S(15));
            using (SolidBrush tb = new SolidBrush(_theme.Text))
                g.DrawString(T("Scan with Phone Camera", "Telefon Kamerasıyla Okut", "手机相机扫码直连（免装 App）"), _fSecTitle, tb, card.X + p + S(10), y);
            y += S(26);

            // Adapter Selector Button
            string nicText = (_adapters.Count > 0) ? _adapters[_selectedAdapterIdx].DisplayLabel(_lang) : "127.0.0.1";
            Rectangle nicRect = new Rectangle(card.X + p, y, card.Width - p * 2, S(30));
            GdiDraw.FillRounded(g, nicRect, S(8), _hoverId == "btn_adapter" ? _theme.Hover : _theme.SurfaceAlt);
            GdiDraw.DrawRounded(g, nicRect, S(8), _theme.Border, 1f);
            DrawTrimmedText(g, "● " + nicText, _fSmall, _theme.Text, new Rectangle(nicRect.X + S(10), nicRect.Y, nicRect.Width - S(32), nicRect.Height));
            using (SolidBrush arrowBr = new SolidBrush(_theme.Muted))
                g.DrawString("▾", _fBodyBold, arrowBr, nicRect.Right - S(18), nicRect.Y + S(6));
            _hitMap["btn_adapter"] = nicRect;
            y += S(38);

            // Crisp White QR Card
            int qrBoxSz = S(214);
            Rectangle qrBox = new Rectangle(card.X + (card.Width - qrBoxSz) / 2, y, qrBoxSz, qrBoxSz);
            GdiDraw.FillRounded(g, qrBox, S(12), Color.White);
            GdiDraw.DrawRounded(g, qrBox, S(12), _theme.Border, 1f);
            if (_qrBitmap != null)
            {
                int qPad = S(6);
                Rectangle dest = new Rectangle(qrBox.X + qPad, qrBox.Y + qPad, qrBox.Width - qPad * 2, qrBox.Height - qPad * 2);
                InterpolationMode prev = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(_qrBitmap, dest);
                g.InterpolationMode = prev;
            }
            _hitMap["btn_copy_qr_url"] = qrBox;
            y += qrBoxSz + S(10);

            // Clickable Short URL Pill
            string shortUrl = _server.BuildShortUrl(CurrentSelectedIp());
            Rectangle urlRect = new Rectangle(card.X + p, y, card.Width - p * 2, S(28));
            GdiDraw.FillRounded(g, urlRect, S(7), _hoverId == "btn_open_url" ? _theme.Hover : _theme.SurfaceAlt);
            DrawCenteredText(g, shortUrl + "  [Copy]", _fMono, _theme.Accent, urlRect);
            _hitMap["btn_open_url"] = urlRect;
            y += S(34);

            // PIN Lock & Rotate Row
            int halfW = (card.Width - p * 2 - S(8)) / 2;
            Rectangle pinRect = new Rectangle(card.X + p, y, halfW + S(18), S(30));
            bool pinOn = _server.RequirePinOrQr;
            GdiDraw.FillRounded(g, pinRect, S(7), _hoverId == "btn_toggle_pin" ? _theme.Hover : _theme.SurfaceAlt);
            GdiDraw.DrawRounded(g, pinRect, S(7), pinOn ? Color.FromArgb(90, _theme.Good) : _theme.Border, 1f);
            string pinTxt = pinOn ? ("PIN: " + _server.PinCode) : T("Open LAN", "PIN Kapalı", "免密局域网");
            DrawCenteredText(g, pinTxt, _fPin, pinOn ? _theme.Good : _theme.Warn, pinRect);
            _hitMap["btn_toggle_pin"] = pinRect;

            Rectangle rotRect = new Rectangle(pinRect.Right + S(8), y, card.Right - p - (pinRect.Right + S(8)), S(30));
            DrawButton(g, rotRect, "↻ " + T("New QR", "Yenile", "换新码"), "btn_rotate", false, _theme.SurfaceAlt, _theme.Text);
            y += S(38);

            // Live Speed & Peers Telemetry Box
            int remH = card.Bottom - p - y - S(38);
            if (remH >= S(64))
            {
                Rectangle teleRect = new Rectangle(card.X + p, y, card.Width - p * 2, remH);
                GdiDraw.FillRounded(g, teleRect, S(9), _theme.SurfaceAlt);
                GdiDraw.DrawRounded(g, teleRect, S(9), _theme.Border, 1f);

                string upLine = string.Format("↑ {0}   ({1})", Loc.FormatSpeed(_server.SpeedOutBytesPerSec), Loc.FormatBytes(_server.TotalBytesOut));
                string dnLine = string.Format("↓ {0}   ({1})", Loc.FormatSpeed(_server.SpeedInBytesPerSec), Loc.FormatBytes(_server.TotalBytesIn));
                using (SolidBrush gb = new SolidBrush(_theme.Good))
                    g.DrawString(upLine, _fMono, gb, teleRect.X + S(12), teleRect.Y + S(10));
                using (SolidBrush ab = new SolidBrush(_theme.Accent))
                    g.DrawString(dnLine, _fMono, ab, teleRect.X + S(12), teleRect.Y + S(32));

                List<ConnectedPeer> peers = _server.GetPeersSnapshot();
                string peerTxt = peers.Count > 0
                    ? string.Format(T("● {0} connected ({1})", "● {0} bağlı ({1})", "● 已连接：{0} ({1})"), peers[0].DeviceName, peers.Count)
                    : T("○ Waiting for phone scan...", "○ Telefon taraması bekleniyor...", "○ 等待手机扫码连接...");
                DrawTrimmedText(g, peerTxt, _fSmall, peers.Count > 0 ? _theme.Good : _theme.Muted,
                    new Rectangle(teleRect.X + S(12), teleRect.Y + S(56), teleRect.Width - S(24), S(20)));

                y = teleRect.Bottom + S(8);
            }

            // Start / Pause Server Button at bottom
            Rectangle srvBtn = new Rectangle(card.X + p, card.Bottom - p - S(30), card.Width - p * 2, S(30));
            if (_server.IsRunning)
                DrawButton(g, srvBtn, T("■ Pause LAN Server", "■ Sunucuyu Duraklat", "■ 暂停局域网传输服务"), "btn_toggle_srv", false, _theme.SurfaceAlt, _theme.Muted);
            else
                DrawButton(g, srvBtn, T("▶ Resume LAN Server", "▶ Sunucuyu Başlat", "▶ 恢复开启传输服务"), "btn_toggle_srv", true, _theme.Good, Color.FromArgb(6, 20, 14));
        }

        private void PaintRightWorkspace(Graphics g, Rectangle area)
        {
            List<SharedItem> shared = _server.GetSharedSnapshot();
            List<ReceivedItem> received = _server.GetReceivedSnapshot();
            List<ActiveUploadSession> uploads = _server.GetActiveUploadsSnapshot();
            List<ClipboardNote> notes = _server.GetNotesSnapshot();
            List<LocalSendPeer> lsPeers = _localSend.GetPeersSnapshot();

            // ── TABS BAR (4 Tabs) ──
            int tabH = S(38);
            string[] tabTitles = new string[]
            {
                string.Format(T("▲ Share ({0})", "▲ Gönder ({0})", "▲ 分享到手机 ({0})"), shared.Count),
                string.Format(T("▼ Received ({0})", "▼ Gelenler ({0})", "▼ 已接收文件 ({0})"), received.Count + uploads.Count),
                string.Format(T("◆ Clipboard ({0})", "◆ Canlı Pano ({0})", "◆ 剪贴板互传 ({0})"), notes.Count),
                string.Format(T("✦ LocalSend & BT ({0})", "✦ LocalSend & BT ({0})", "✦ LocalSend 与蓝牙 ({0})"), lsPeers.Count)
            };

            int tx = area.X;
            for (int i = 0; i < tabTitles.Length; i++)
            {
                int tw = MeasurePillWidth(g, tabTitles[i], _fBodyBold, S(24));
                Rectangle tr = new Rectangle(tx, area.Y, tw, tabH);
                bool on = (_activeTab == i);
                GdiDraw.FillRounded(g, tr, S(9), on ? _theme.Surface : (_hoverId == "tab_" + i ? _theme.Hover : _theme.SurfaceAlt));
                GdiDraw.DrawRounded(g, tr, S(9), on ? _theme.Accent : _theme.Border, on ? 1.6f : 1f);
                DrawCenteredText(g, tabTitles[i], _fBodyBold, on ? _theme.Accent : _theme.Muted, tr);
                _hitMap["tab_" + i] = tr;
                tx += tw + S(7);
            }

            // Main Tab Card
            Rectangle card = new Rectangle(area.X, area.Y + tabH + S(10), area.Width, area.Height - tabH - S(10));
            GdiDraw.FillRounded(g, card, S(12), _theme.Surface);
            GdiDraw.DrawRounded(g, card, S(12), _theme.Border, 1f);

            if (_activeTab == 0)
                PaintShareTab(g, card, shared);
            else if (_activeTab == 1)
                PaintReceivedTab(g, card, uploads, received);
            else if (_activeTab == 2)
                PaintClipboardTab(g, card, notes);
            else
                PaintLocalSendTab(g, card, lsPeers, shared.Count);
        }

        private void PaintShareTab(Graphics g, Rectangle card, List<SharedItem> shared)
        {
            int p = S(14);
            int y = card.Y + p;
            int x = card.X + p;

            // Toolbar Buttons
            x += DrawAutoButton(g, x, y, "+ " + T("Add Files", "Dosya Ekle", "选择文件"), "act_add_files", _theme.Accent, Color.FromArgb(6, 18, 28)) + S(8);
            x += DrawAutoButton(g, x, y, "+ " + T("Add Folder", "Klasör Ekle", "选择文件夹 (流式ZIP)"), "act_add_folder", _theme.Good, Color.FromArgb(6, 22, 16)) + S(8);
            x += DrawAutoButton(g, x, y, T("Share Clipboard (Ctrl+V)", "Panoyu Paylaş (Ctrl+V)", "分享剪贴板截图/文件 (Ctrl+V)"), "act_paste_clip", _theme.SurfaceAlt, _theme.Text) + S(8);
            if (shared.Count > 0)
                DrawAutoButton(g, card.Right - p - S(74), y, T("Clear", "Temizle", "清空列表"), "act_clear_shared", _theme.SurfaceAlt, _theme.Muted, S(74));

            y += S(40);

            // Drop Hint Strip
            Rectangle dropStrip = new Rectangle(card.X + p, y, card.Width - p * 2, S(44));
            GdiDraw.FillRounded(g, dropStrip, S(9), _theme.SurfaceAlt);
            using (Pen dp = new Pen(_theme.Border, 1f) { DashStyle = DashStyle.Dash })
            using (GraphicsPath gp = GdiDraw.RoundedRect(dropStrip, S(9)))
                g.DrawPath(dp, gp);
            DrawCenteredText(g,
                T("Drag & drop 4K videos, photos, or entire folders here — phone downloads directly over Wi-Fi with zero cloud!",
                  "4K videoları, fotoğrafları veya tüm klasörleri buraya sürükleyin — telefon bulutsuz doğrudan Wi-Fi hızında indirir!",
                  "将任意大文件、原图或整个文件夹拖入此处 —— 手机扫码即可跑满局域网带宽直接下载（零云端、零压缩画质）！"),
                _fSmall, _theme.Muted, dropStrip);
            y += S(54);

            // List Viewport
            Rectangle listRect = new Rectangle(card.X + p, y, card.Width - p * 2, card.Bottom - p - y);
            if (shared.Count == 0)
            {
                DrawCenteredText(g, T("No files shared yet. Drop files here or click '+ Add Files'.", "Henüz paylaşılan dosya yok. Dosya sürükleyin veya '+ Dosya Ekle'ye tıklayın.", "当前暂无分享文件，拖入文件/文件夹或点击上方按钮即可秒级投送。"), _fBody, _theme.Subtle, listRect);
                _maxScroll = 0;
                return;
            }

            int rowH = S(54);
            int gap = S(8);
            int totalH = shared.Count * (rowH + gap);
            _maxScroll = Math.Max(0, totalH - listRect.Height);
            if (_scrollOffset > _maxScroll) _scrollOffset = _maxScroll;

            Region oldClip = g.Clip;
            g.SetClip(listRect);

            for (int i = 0; i < shared.Count; i++)
            {
                int ry = listRect.Y + i * (rowH + gap) - _scrollOffset;
                if (ry + rowH < listRect.Y || ry > listRect.Bottom) continue;

                SharedItem it = shared[i];
                Rectangle row = new Rectangle(listRect.X, ry, listRect.Width, rowH);
                GdiDraw.FillRounded(g, row, S(9), _theme.SurfaceAlt);
                GdiDraw.DrawRounded(g, row, S(9), _theme.Border, 1f);

                string badgeTxt = it.IsFolder ? "ZIP DIR" : (it.MimeType.StartsWith("video/") ? "VIDEO" : (it.MimeType.StartsWith("image/") ? "IMAGE" : "FILE"));
                Color badgeCol = it.IsFolder ? _theme.Warn : (it.MimeType.StartsWith("video/") ? _theme.Violet : (it.MimeType.StartsWith("image/") ? _theme.Good : _theme.Accent));
                Rectangle bRect = new Rectangle(row.X + S(10), row.Y + S(14), S(62), S(26));
                GdiDraw.FillRounded(g, bRect, S(6), Color.FromArgb(35, badgeCol));
                DrawCenteredText(g, badgeTxt, _fSmall, badgeCol, bRect);

                int textLeft = bRect.Right + S(12);
                int rmW = S(68);
                Rectangle rmRect = new Rectangle(row.Right - S(12) - rmW, row.Y + S(13), rmW, S(28));
                DrawButton(g, rmRect, T("Remove", "Kaldır", "移除"), "rm_shared_" + it.Id, false, _theme.Surface, _theme.Muted);

                DrawTrimmedText(g, it.DisplayName, _fBodyBold, _theme.Text, new Rectangle(textLeft, row.Y + S(8), rmRect.Left - textLeft - S(10), S(20)));
                string meta = it.IsFolder
                    ? string.Format("{0} · {1} {2} · {3}: {4}×", Loc.FormatBytes(it.SizeBytes), it.FileCount, T("files", "dosya", "个文件"), T("Downloads", "İndirme", "已下载"), it.DownloadCount)
                    : string.Format("{0} · {1}: {2}× · {3}", Loc.FormatBytes(it.SizeBytes), T("Downloads", "İndirme", "已下载"), it.DownloadCount, it.FullPath);
                DrawTrimmedText(g, meta, _fSmall, _theme.Muted, new Rectangle(textLeft, row.Y + S(29), rmRect.Left - textLeft - S(10), S(18)));
            }

            g.Clip = oldClip;
        }

        private void PaintReceivedTab(Graphics g, Rectangle card, List<ActiveUploadSession> uploads, List<ReceivedItem> received)
        {
            int p = S(14);
            int y = card.Y + p;
            int x = card.X + p;

            x += DrawAutoButton(g, x, y, "▶ " + T("Open Folder", "Klasörü Aç", "打开接收目录"), "act_open_recv_dir", _theme.Accent, Color.FromArgb(6, 18, 28)) + S(8);
            x += DrawAutoButton(g, x, y, T("Change Folder...", "Klasör Seç...", "更改保存位置..."), "act_pick_recv_dir", _theme.SurfaceAlt, _theme.Text) + S(8);

            string askLbl = (_server.RequirePcApproval ? "☑ " : "☐ ") + T("Confirm Before Receiving", "Almadan Önce Sor", "接收前弹窗确认");
            x += DrawAutoButton(g, x, y, askLbl, "act_toggle_approval", _server.RequirePcApproval ? Color.FromArgb(36, _theme.Warn) : _theme.SurfaceAlt, _server.RequirePcApproval ? _theme.Warn : _theme.Muted) + S(8);

            if (received.Count > 0)
                DrawAutoButton(g, card.Right - p - S(74), y, T("Clear", "Temizle", "清空记录"), "act_clear_recv", _theme.SurfaceAlt, _theme.Muted, S(74));

            y += S(38);
            string shownSavePath = _opts.DemoMode ? @"C:\Users\Public\Downloads\DropBeam" : _server.ReceiveDirectory;
            DrawTrimmedText(g, T("Save Path: ", "Kayıt Klasörü: ", "当前保存目录：") + shownSavePath, _fSmall, _theme.Muted, new Rectangle(card.X + p, y, card.Width - p * 2, S(18)));
            y += S(24);

            Rectangle listRect = new Rectangle(card.X + p, y, card.Width - p * 2, card.Bottom - p - y);
            if (uploads.Count == 0 && received.Count == 0)
            {
                DrawCenteredText(g, T("Files sent from your phone will stream directly into your Receive Folder.", "Telefondan gönderdiğiniz fotoğraf ve videolar doğrudan bu klasöre kaydedilir.", "手机端发送的原图、4K 视频与大文件将自动断点续传并保存在此。"), _fBody, _theme.Subtle, listRect);
                _maxScroll = 0;
                return;
            }

            int rowH = S(58);
            int gap = S(8);
            int totalRows = uploads.Count + received.Count;
            _maxScroll = Math.Max(0, totalRows * (rowH + gap) - listRect.Height);
            if (_scrollOffset > _maxScroll) _scrollOffset = _maxScroll;

            Region oldClip = g.Clip;
            g.SetClip(listRect);

            int idx = 0;
            for (int i = 0; i < uploads.Count; i++, idx++)
            {
                int ry = listRect.Y + idx * (rowH + gap) - _scrollOffset;
                ActiveUploadSession u = uploads[i];
                Rectangle row = new Rectangle(listRect.X, ry, listRect.Width, rowH);
                GdiDraw.FillRounded(g, row, S(9), _theme.SurfaceAlt);
                GdiDraw.DrawRounded(g, row, S(9), _theme.Accent, 1.2f);

                float pct = u.TotalBytes > 0 ? Math.Min(1f, (float)u.ReceivedBytes / u.TotalBytes) : 1f;
                DrawTrimmedText(g, "⚡ " + u.FileName, _fBodyBold, _theme.Text, new Rectangle(row.X + S(12), row.Y + S(8), row.Width - S(110), S(20)));
                string progTxt = string.Format("{0:0.0}% · {1} / {2} · {3}", pct * 100f, Loc.FormatBytes(u.ReceivedBytes), Loc.FormatBytes(u.TotalBytes), u.SenderDevice);
                DrawTrimmedText(g, progTxt, _fSmall, _theme.Accent, new Rectangle(row.X + S(12), row.Y + S(28), row.Width - S(110), S(18)));

                Rectangle barBg = new Rectangle(row.X + S(12), row.Bottom - S(8), row.Width - S(110), S(4));
                GdiDraw.FillRounded(g, barBg, S(2), _theme.Border);
                Rectangle barFg = new Rectangle(barBg.X, barBg.Y, (int)(barBg.Width * pct), barBg.Height);
                if (barFg.Width > 2) GdiDraw.FillRounded(g, barFg, S(2), _theme.Good);

                Rectangle cBtn = new Rectangle(row.Right - S(84), row.Y + S(15), S(72), S(28));
                DrawButton(g, cBtn, T("Cancel", "İptal", "取消"), "cancel_up_" + u.Uid, false, _theme.Surface, _theme.Danger);
            }

            for (int i = 0; i < received.Count; i++, idx++)
            {
                int ry = listRect.Y + idx * (rowH + gap) - _scrollOffset;
                if (ry + rowH < listRect.Y || ry > listRect.Bottom) continue;

                ReceivedItem r = received[i];
                Rectangle row = new Rectangle(listRect.X, ry, listRect.Width, rowH);
                GdiDraw.FillRounded(g, row, S(9), _theme.SurfaceAlt);
                GdiDraw.DrawRounded(g, row, S(9), _theme.Border, 1f);

                Rectangle badge = new Rectangle(row.X + S(10), row.Y + S(16), S(54), S(26));
                Color bc = r.IsExecutableWarning ? _theme.Warn : _theme.Good;
                GdiDraw.FillRounded(g, badge, S(6), Color.FromArgb(35, bc));
                DrawCenteredText(g, r.IsExecutableWarning ? "EXEC!" : "SAVED", _fSmall, bc, badge);

                Rectangle revBtn = new Rectangle(row.Right - S(92), row.Y + S(15), S(80), S(28));
                DrawButton(g, revBtn, T("Folder", "Klasör", "定位文件"), "rev_recv_" + r.Id, false, _theme.Surface, _theme.Text);

                Rectangle openBtn = new Rectangle(revBtn.Left - S(72), row.Y + S(15), S(64), S(28));
                DrawButton(g, openBtn, T("Open", "Aç", "打开"), "open_recv_" + r.Id, false, Color.FromArgb(35, _theme.Accent), _theme.Accent);

                int txLeft = badge.Right + S(12);
                DrawTrimmedText(g, r.FileName, _fBodyBold, _theme.Text, new Rectangle(txLeft, row.Y + S(9), openBtn.Left - txLeft - S(10), S(20)));
                string sub = string.Format("{0} · {1} ({2}) · SHA: {3} · {4}", Loc.FormatBytes(r.SizeBytes), r.SenderDevice, r.SenderIp, r.Sha256Short, r.CompletedAt.ToString("HH:mm:ss"));
                DrawTrimmedText(g, sub, _fSmall, _theme.Muted, new Rectangle(txLeft, row.Y + S(31), openBtn.Left - txLeft - S(10), S(18)));
            }

            g.Clip = oldClip;
        }

        private void PaintClipboardTab(Graphics g, Rectangle card, List<ClipboardNote> notes)
        {
            int p = S(14);
            int y = card.Y + p;
            int x = card.X + p;

            x += DrawAutoButton(g, x, y, "▲ " + T("Push PC Clipboard", "PC Panosunu Gönder", "推送当前剪贴板"), "act_push_pc_clip", _theme.Accent, Color.FromArgb(6, 18, 28)) + S(8);
            x += DrawAutoButton(g, x, y, "+ " + T("Type Text / Link...", "Metin / Link Yaz...", "输入文本或链接..."), "act_type_note", _theme.Good, Color.FromArgb(6, 22, 16)) + S(8);

            string autoLbl = (_server.AutoCopyIncomingText ? "☑ " : "☐ ") + T("Auto-Copy Phone Text", "Oto-Pano Kopyala", "自动写入电脑剪贴板");
            x += DrawAutoButton(g, x, y, autoLbl, "act_toggle_autocopy", _server.AutoCopyIncomingText ? Color.FromArgb(35, _theme.Good) : _theme.SurfaceAlt, _server.AutoCopyIncomingText ? _theme.Good : _theme.Muted);

            if (notes.Count > 0)
                DrawAutoButton(g, card.Right - p - S(74), y, T("Clear", "Temizle", "清空"), "act_clear_notes", _theme.SurfaceAlt, _theme.Muted, S(74));

            y += S(42);

            Rectangle listRect = new Rectangle(card.X + p, y, card.Width - p * 2, card.Bottom - p - y);
            if (notes.Count == 0)
            {
                DrawCenteredText(g, T("Send 2FA codes, URLs, or snippets between Phone and PC in 1 tap.", "2FA kodlarını, linkleri ve metinleri Telefon ↔ PC arasında tek tıkla aktarın.", "在手机网页输入验证码/链接即可直达电脑剪贴板，或点击上方按钮将电脑剪贴板推送至手机。"), _fBody, _theme.Subtle, listRect);
                _maxScroll = 0;
                return;
            }

            int rowH = S(68);
            int gap = S(8);
            _maxScroll = Math.Max(0, notes.Count * (rowH + gap) - listRect.Height);
            if (_scrollOffset > _maxScroll) _scrollOffset = _maxScroll;

            Region oldClip = g.Clip;
            g.SetClip(listRect);

            for (int i = 0; i < notes.Count; i++)
            {
                int ry = listRect.Y + i * (rowH + gap) - _scrollOffset;
                if (ry + rowH < listRect.Y || ry > listRect.Bottom) continue;

                ClipboardNote n = notes[i];
                Rectangle row = new Rectangle(listRect.X, ry, listRect.Width, rowH);
                GdiDraw.FillRounded(g, row, S(9), _theme.SurfaceAlt);
                GdiDraw.DrawRounded(g, row, S(9), _theme.Border, 1f);

                bool fromPhone = (n.Direction == "phone2pc");
                string hdr = (fromPhone ? "▼ [Phone] " + n.Sender + " → PC" : "▲ [PC] " + n.Sender + " → Phone") + "   ·   " + n.CreatedAt.ToString("HH:mm:ss");
                using (SolidBrush hb = new SolidBrush(fromPhone ? _theme.Good : _theme.Accent))
                    g.DrawString(hdr, _fSmall, hb, row.X + S(12), row.Y + S(8));

                Rectangle cpBtn = new Rectangle(row.Right - S(82), row.Y + S(20), S(70), S(28));
                DrawButton(g, cpBtn, T("Copy", "Kopyala", "复制"), "copy_note_" + n.Id, false, _theme.Surface, _theme.Text);

                int rightEdge = cpBtn.Left - S(8);
                string trimmed = n.Text.Trim();
                if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    Rectangle urlBtn = new Rectangle(cpBtn.Left - S(74), row.Y + S(20), S(66), S(28));
                    DrawButton(g, urlBtn, T("Open", "Aç", "打开"), "url_note_" + n.Id, false, Color.FromArgb(35, _theme.Accent), _theme.Accent);
                    rightEdge = urlBtn.Left - S(8);
                }

                string singleLine = n.Text.Replace("\r", " ").Replace("\n", " ↵ ");
                DrawTrimmedText(g, singleLine, _fMono, _theme.Text, new Rectangle(row.X + S(12), row.Y + S(31), rightEdge - (row.X + S(12)), S(24)));
            }

            g.Clip = oldClip;
        }

        private void PaintLocalSendTab(Graphics g, Rectangle card, List<LocalSendPeer> peers, int sharedCount)
        {
            int p = S(14);
            int y = card.Y + p;
            int x = card.X + p;

            string scanLbl = _localSend.IsScanningSubnet
                ? T("↻ Scanning /24...", "↻ Ağ Taranıyor...", "↻ 正在扫描子网...")
                : ("↻ " + T("Scan LocalSend", "LocalSend Tara", "扫描 LocalSend 设备"));
            x += DrawAutoButton(g, x, y, scanLbl, "act_ls_scan", _theme.Accent, Color.FromArgb(6, 18, 28)) + S(8);
            x += DrawAutoButton(g, x, y, "+ " + T("Direct IP / IPv6...", "IP / IPv6 Bağlan...", "输入 IP 跨网直连..."), "act_ls_manual", _theme.Good, Color.FromArgb(6, 22, 16)) + S(8);

            // Bluetooth OBEX Quick Controls
            x += DrawAutoButton(g, x, y, T("BT Send", "BT Gönder", "蓝牙发送"), "act_bt_send", _theme.SurfaceAlt, _btAvailable ? _theme.Text : _theme.Muted) + S(6);
            x += DrawAutoButton(g, x, y, T("BT Receive", "BT Al", "蓝牙接收"), "act_bt_recv", _theme.SurfaceAlt, _btAvailable ? _theme.Text : _theme.Muted);

            y += S(40);

            // Protocol Status Strip
            Rectangle infoBox = new Rectangle(card.X + p, y, card.Width - p * 2, S(46));
            GdiDraw.FillRounded(g, infoBox, S(9), _theme.SurfaceAlt);
            GdiDraw.DrawRounded(g, infoBox, S(9), _theme.Border, 1f);

            string lsStat = _localSend.IsRunning
                ? string.Format(T("● LocalSend v2.1 Active on Port {0} (HTTPS TLS + HTTP Dual-Mode) · Visible as \"{1}\"",
                                  "● LocalSend v2.1 Aktif — Port {0} (HTTPS TLS + HTTP Çift Mod) · Ad: \"{1}\"",
                                  "● LocalSend v2.1 已就绪 · 端口 {0} (自签名 TLS / HTTP 双模自适应) · 本机名称: \"{1}\""),
                                _localSend.Port, _localSend.Alias)
                : T("○ LocalSend listener paused", "○ LocalSend duraklatıldı", "○ LocalSend 监听已暂停");
            DrawTrimmedText(g, lsStat, _fSmall, _localSend.IsRunning ? _theme.Good : _theme.Warn, new Rectangle(infoBox.X + S(12), infoBox.Y + S(5), infoBox.Width - S(24), S(18)));

            string subHint = !string.IsNullOrEmpty(_localSend.StatusMessage)
                ? ("⚡ " + _localSend.StatusMessage)
                : T("UDP 224.0.0.167:53317 Multicast + /24 Subnet Scan · Supports Tailscale & Global IPv6 Direct IP · Bluetooth OBEX Fallback",
                    "UDP 224.0.0.167:53317 Multicast + /24 Tarama · Tailscale & Genel IPv6 Doğrudan IP Desteği · Bluetooth OBEX Yedek Kanalı",
                    "支持 UDP 224.0.0.167:53317 组播自动发现与 /24 防隔离扫描 · 支持输入公网 IPv6 / Tailscale IP 跨网直传 · 附带系统蓝牙 OBEX 通道");
            DrawTrimmedText(g, subHint, _fSmall, !string.IsNullOrEmpty(_localSend.StatusMessage) ? _theme.Accent : _theme.Muted, new Rectangle(infoBox.X + S(12), infoBox.Y + S(24), infoBox.Width - S(24), S(18)));

            y += S(56);

            Rectangle listRect = new Rectangle(card.X + p, y, card.Width - p * 2, card.Bottom - p - y);
            if (peers.Count == 0)
            {
                DrawCenteredText(g,
                    T("Open LocalSend on any iPhone, Android, Mac, or Linux device — it will appear here automatically (or send directly to DropBeam!).",
                      "iPhone, Android, Mac veya Linux cihazınızda LocalSend'i açın — otomatik burada görünür (veya doğrudan DropBeam'e gönderebilirsiniz!).",
                      "在手机 / Mac / Linux 打开 LocalSend 即可在此自动浮现（对方也可直接在 LocalSend 列表点击本机免扫码发送文件与文本）！"),
                    _fBody, _theme.Subtle, listRect);
                _maxScroll = 0;
                return;
            }

            int rowH = S(58);
            int gap = S(8);
            _maxScroll = Math.Max(0, peers.Count * (rowH + gap) - listRect.Height);
            if (_scrollOffset > _maxScroll) _scrollOffset = _maxScroll;

            Region oldClip = g.Clip;
            g.SetClip(listRect);

            for (int i = 0; i < peers.Count; i++)
            {
                int ry = listRect.Y + i * (rowH + gap) - _scrollOffset;
                if (ry + rowH < listRect.Y || ry > listRect.Bottom) continue;

                LocalSendPeer peer = peers[i];
                Rectangle row = new Rectangle(listRect.X, ry, listRect.Width, rowH);
                GdiDraw.FillRounded(g, row, S(9), _theme.SurfaceAlt);
                GdiDraw.DrawRounded(g, row, S(9), _theme.Border, 1f);

                bool isMob = string.Equals(peer.DeviceType, "mobile", StringComparison.OrdinalIgnoreCase);
                Color bc = isMob ? _theme.Good : _theme.Accent;
                Rectangle badge = new Rectangle(row.X + S(10), row.Y + S(16), S(66), S(26));
                GdiDraw.FillRounded(g, badge, S(6), Color.FromArgb(35, bc));
                DrawCenteredText(g, isMob ? "MOBILE" : "DESKTOP", _fSmall, bc, badge);

                int txtBtnW = S(82);
                Rectangle txtBtn = new Rectangle(row.Right - S(12) - txtBtnW, row.Y + S(15), txtBtnW, S(28));
                DrawButton(g, txtBtn, T("Send Text", "Metin At", "发文本"), "ls_txt_" + i, false, _theme.Surface, _theme.Text);

                string sendFilesLbl = string.Format(T("Send Files ({0})", "Dosya Gönder ({0})", "发送分享文件 ({0})"), sharedCount);
                int sfW = MeasurePillWidth(g, sendFilesLbl, _fBodyBold, S(20));
                Rectangle sfBtn = new Rectangle(txtBtn.Left - S(8) - sfW, row.Y + S(15), sfW, S(28));
                DrawButton(g, sfBtn, sendFilesLbl, "ls_send_" + i, true, _theme.Accent, Color.FromArgb(6, 18, 28));

                int leftX = badge.Right + S(12);
                DrawTrimmedText(g, peer.Alias, _fBodyBold, _theme.Text, new Rectangle(leftX, row.Y + S(9), sfBtn.Left - leftX - S(10), S(20)));
                string meta = string.Format("{0}:{1} · {2} v{3} · {4}",
                    DropBeamServer.FormatHostForUrl(peer.Ip), peer.Port, (peer.Protocol ?? "https").ToUpperInvariant(),
                    string.IsNullOrEmpty(peer.Version) ? "2.1" : peer.Version,
                    string.IsNullOrEmpty(peer.DeviceModel) ? "LocalSend Peer" : peer.DeviceModel);
                DrawTrimmedText(g, meta, _fSmall, _theme.Muted, new Rectangle(leftX, row.Y + S(31), sfBtn.Left - leftX - S(10), S(18)));
            }

            g.Clip = oldClip;
        }

        // ── Drawing Primitives ──

        private int DrawAutoButton(Graphics g, int x, int y, string text, string id, Color bg, Color fg, int fixedWidth = 0)
        {
            int w = fixedWidth > 0 ? fixedWidth : MeasurePillWidth(g, text, _fBodyBold, S(24));
            Rectangle r = new Rectangle(x, y, w, S(30));
            DrawButton(g, r, text, id, bg == _theme.Accent || bg == _theme.Good, bg, fg);
            return w;
        }

        private void DrawButton(Graphics g, Rectangle r, string text, string id, bool solidAccent, Color bg, Color fg)
        {
            bool hov = (_hoverId == id);
            Color fill = hov ? (solidAccent ? ControlPaint.Light(bg, 0.12f) : _theme.Hover) : bg;
            GdiDraw.FillRounded(g, r, S(7), fill);
            if (!solidAccent)
                GdiDraw.DrawRounded(g, r, S(7), _theme.Border, 1f);
            DrawCenteredText(g, text, _fBodyBold, fg, r);
            _hitMap[id] = r;
        }

        private static int MeasurePillWidth(Graphics g, string s, Font f, int padX)
        {
            SizeF sz = g.MeasureString(s ?? "", f, 2000, StringFormat.GenericTypographic);
            return (int)Math.Ceiling(sz.Width) + padX + 4;
        }

        private static void DrawCenteredText(Graphics g, string s, Font f, Color c, Rectangle r)
        {
            if (string.IsNullOrEmpty(s) || r.Width <= 0 || r.Height <= 0) return;
            using (SolidBrush b = new SolidBrush(c))
            using (StringFormat sf = new StringFormat(StringFormat.GenericDefault))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(s, f, b, new RectangleF(r.X, r.Y + 0.5f, r.Width, r.Height), sf);
            }
        }

        private static void DrawTrimmedText(Graphics g, string s, Font f, Color c, Rectangle r)
        {
            if (string.IsNullOrEmpty(s) || r.Width <= 0 || r.Height <= 0) return;
            using (SolidBrush b = new SolidBrush(c))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(s, f, b, new RectangleF(r.X, r.Y + 0.5f, r.Width, r.Height), sf);
            }
        }

        private static void DrawBoltGlyph(Graphics g, Rectangle box, Color color)
        {
            PointF[] pts = new PointF[]
            {
                new PointF(box.X + box.Width * 0.56f, box.Y + box.Height * 0.16f),
                new PointF(box.X + box.Width * 0.28f, box.Y + box.Height * 0.54f),
                new PointF(box.X + box.Width * 0.48f, box.Y + box.Height * 0.54f),
                new PointF(box.X + box.Width * 0.42f, box.Y + box.Height * 0.84f),
                new PointF(box.X + box.Width * 0.72f, box.Y + box.Height * 0.46f),
                new PointF(box.X + box.Width * 0.52f, box.Y + box.Height * 0.46f)
            };
            using (SolidBrush b = new SolidBrush(color))
                g.FillPolygon(b, pts);
        }

        // ── Mouse Interaction ──

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string found = "";
            foreach (KeyValuePair<string, Rectangle> kv in _hitMap)
            {
                if (kv.Value.Contains(e.Location))
                {
                    found = kv.Key;
                    break;
                }
            }
            if (found != _hoverId)
            {
                _hoverId = found;
                Cursor = string.IsNullOrEmpty(found) ? Cursors.Default : Cursors.Hand;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_maxScroll <= 0) return;
            _scrollOffset -= Math.Sign(e.Delta) * S(44);
            if (_scrollOffset < 0) _scrollOffset = 0;
            if (_scrollOffset > _maxScroll) _scrollOffset = _maxScroll;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;

            string hit = "";
            foreach (KeyValuePair<string, Rectangle> kv in _hitMap)
            {
                if (kv.Value.Contains(e.Location)) { hit = kv.Key; break; }
            }
            if (string.IsNullOrEmpty(hit)) return;

            if (hit.StartsWith("lang_"))
            {
                _lang = hit.Substring(5);
                RebuildFonts();
                SaveSettings();
                Invalidate();
                return;
            }
            if (hit == "btn_theme")
            {
                string next = _theme.Id == "fluent" ? "light" : (_theme.Id == "light" ? "slate" : "fluent");
                _theme = ThemePalette.Get(next);
                BackColor = _theme.Bg;
                ApplyDarkTitleBar();
                SaveSettings();
                Invalidate();
                return;
            }
            if (hit == "btn_firewall")
            {
                ToggleFirewallRuleInteractive();
                return;
            }
            if (hit == "btn_adapter")
            {
                ShowAdapterMenu();
                return;
            }
            if (hit == "btn_copy_qr_url" || hit == "btn_open_url")
            {
                string fullLink = _server.BuildQrUrl(CurrentSelectedIp());
                try { Clipboard.SetText(fullLink); } catch { }
                ShowToast(T("Copied connection URL to clipboard!", "Bağlantı adresi panoya kopyalandı!", "已复制直连地址到剪贴板！"), _theme.Good);
                return;
            }
            if (hit == "btn_toggle_pin")
            {
                _server.RequirePinOrQr = !_server.RequirePinOrQr;
                RebuildQrIfNeeded();
                SaveSettings();
                Invalidate();
                return;
            }
            if (hit == "btn_rotate")
            {
                _server.RotateSecurityCredentials();
                RebuildQrIfNeeded();
                ShowToast(T("Generated fresh QR token & PIN", "Yeni QR anahtarı ve PIN üretildi", "已生成新二维码密钥与 PIN 码"), _theme.Accent);
                Invalidate();
                return;
            }
            if (hit == "btn_toggle_srv")
            {
                if (_server.IsRunning)
                {
                    _server.Stop();
                    _localSend.Stop();
                }
                else
                {
                    _server.Start(DropBeamServer.DefaultPreferredPort);
                    _localSend.Start(LocalSendEngine.DefaultPort);
                }
                RebuildQrIfNeeded();
                Invalidate();
                return;
            }
            if (hit.StartsWith("tab_"))
            {
                _activeTab = int.Parse(hit.Substring(4));
                _scrollOffset = 0;
                Invalidate();
                return;
            }

            // Tab 0 actions
            if (hit == "act_add_files")
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Multiselect = true;
                    ofd.Title = T("Select files to beam to phone", "Telefona gönderilecek dosyaları seçin", "选择要分享到手机的文件");
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        for (int i = 0; i < ofd.FileNames.Length; i++)
                            _server.AddSharedPath(ofd.FileNames[i]);
                    }
                }
                return;
            }
            if (hit == "act_add_folder")
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    fbd.Description = T("Select folder to stream as ZIP to phone", "Telefona ZIP akışı olarak gönderilecek klasörü seçin", "选择要流式打包分享到手机的文件夹");
                    if (fbd.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(fbd.SelectedPath))
                        _server.AddSharedPath(fbd.SelectedPath);
                }
                return;
            }
            if (hit == "act_paste_clip" || hit == "act_push_pc_clip")
            {
                ShareCurrentWindowsClipboard();
                return;
            }
            if (hit == "act_clear_shared")
            {
                _server.ClearSharedItems();
                return;
            }
            if (hit.StartsWith("rm_shared_"))
            {
                _server.RemoveSharedItem(hit.Substring("rm_shared_".Length));
                return;
            }

            // Tab 1 actions
            if (hit == "act_open_recv_dir")
            {
                try
                {
                    Directory.CreateDirectory(_server.ReceiveDirectory);
                    Process.Start("explorer.exe", "\"" + _server.ReceiveDirectory + "\"");
                }
                catch { }
                return;
            }
            if (hit == "act_pick_recv_dir")
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    fbd.SelectedPath = _server.ReceiveDirectory;
                    if (fbd.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(fbd.SelectedPath))
                    {
                        _server.ReceiveDirectory = fbd.SelectedPath;
                        SaveSettings();
                    }
                }
                return;
            }
            if (hit == "act_toggle_approval")
            {
                _server.RequirePcApproval = !_server.RequirePcApproval;
                SaveSettings();
                Invalidate();
                return;
            }
            if (hit == "act_clear_recv")
            {
                _server.ClearReceivedHistory();
                return;
            }
            if (hit.StartsWith("cancel_up_"))
            {
                _server.CancelUploadSession(hit.Substring("cancel_up_".Length));
                return;
            }
            if (hit.StartsWith("open_recv_"))
            {
                string id = hit.Substring("open_recv_".Length);
                List<ReceivedItem> list = _server.GetReceivedSnapshot();
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Id == id && File.Exists(list[i].SavedPath))
                    {
                        if (list[i].IsExecutableWarning)
                        {
                            DialogResult dr = MessageBox.Show(this,
                                T("This file is an executable script/program. Run it?", "Bu dosya çalıştırılabilir bir program. Çalıştırılsın mı?", "该文件为可执行程序/脚本，确定要直接运行吗？"),
                                "DropBeam Security", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                            if (dr != DialogResult.Yes) return;
                        }
                        try { Process.Start(new ProcessStartInfo(list[i].SavedPath) { UseShellExecute = true }); } catch { }
                        break;
                    }
                }
                return;
            }
            if (hit.StartsWith("rev_recv_"))
            {
                string id = hit.Substring("rev_recv_".Length);
                List<ReceivedItem> list = _server.GetReceivedSnapshot();
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Id == id && File.Exists(list[i].SavedPath))
                    {
                        try { Process.Start("explorer.exe", "/select,\"" + list[i].SavedPath + "\""); } catch { }
                        break;
                    }
                }
                return;
            }

            // Tab 2 actions
            if (hit == "act_type_note")
            {
                PromptAndSendTextNote();
                return;
            }
            if (hit == "act_toggle_autocopy")
            {
                _server.AutoCopyIncomingText = !_server.AutoCopyIncomingText;
                SaveSettings();
                Invalidate();
                return;
            }
            if (hit == "act_clear_notes")
            {
                _server.ClearNotes();
                return;
            }
            if (hit.StartsWith("copy_note_"))
            {
                string id = hit.Substring("copy_note_".Length);
                List<ClipboardNote> notes = _server.GetNotesSnapshot();
                for (int i = 0; i < notes.Count; i++)
                {
                    if (notes[i].Id == id)
                    {
                        try { Clipboard.SetText(notes[i].Text); } catch { }
                        ShowToast(T("Copied to Windows clipboard!", "Windows panosuna kopyalandı!", "已复制到电脑剪贴板！"), _theme.Good);
                        break;
                    }
                }
                return;
            }
            if (hit.StartsWith("url_note_"))
            {
                string id = hit.Substring("url_note_".Length);
                List<ClipboardNote> notes = _server.GetNotesSnapshot();
                for (int i = 0; i < notes.Count; i++)
                {
                    if (notes[i].Id == id)
                    {
                        string u = notes[i].Text.Trim();
                        if (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        {
                            try { Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); } catch { }
                        }
                        break;
                    }
                }
            }

            // Tab 3 (LocalSend & Bluetooth) actions
            if (hit == "act_ls_scan")
            {
                _localSend.TriggerDiscoveryScanAsync(CurrentSelectedIp());
                ShowToast(T("Multicast + /24 LocalSend scan started...", "LocalSend ağ taraması başlatıldı...", "已发起组播与局域网子网扫描..."), _theme.Accent);
                return;
            }
            if (hit == "act_ls_manual")
            {
                PromptManualLocalSendPeer();
                return;
            }
            if (hit == "act_bt_send")
            {
                if (!SystemHelper.LaunchWindowsBluetoothObex(false))
                    ShowToast(T("Bluetooth OBEX wizard unavailable", "Bluetooth sihirbazı açılamadı", "无法启动系统蓝牙向导"), _theme.Danger);
                return;
            }
            if (hit == "act_bt_recv")
            {
                if (!SystemHelper.LaunchWindowsBluetoothObex(true))
                    ShowToast(T("Bluetooth OBEX wizard unavailable", "Bluetooth sihirbazı açılamadı", "无法启动系统蓝牙向导"), _theme.Danger);
                return;
            }
            if (hit.StartsWith("ls_send_"))
            {
                int idx = int.Parse(hit.Substring("ls_send_".Length));
                List<LocalSendPeer> peers = _localSend.GetPeersSnapshot();
                if (idx >= 0 && idx < peers.Count)
                {
                    List<SharedItem> shared = _server.GetSharedSnapshot();
                    if (shared.Count == 0)
                    {
                        ShowToast(T("Add files in 'Share' tab first!", "Önce 'Gönder' sekmesine dosya ekleyin!", "请先在「分享到手机」标签页拖入要发送的文件！"), _theme.Warn);
                        return;
                    }
                    LocalSendPeer target = peers[idx];
                    ShowToast(T("Beaming to ", "Gönderiliyor: ", "正在通过 LocalSend 协议发送至 ") + target.Alias + "...", _theme.Accent);
                    _localSend.SendSharedItemsToPeerAsync(target, shared, delegate(bool ok, string msg)
                    {
                        try
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                ShowToast(ok
                                    ? (T("Sent to ", "Gönderildi: ", "已成功发送至 ") + target.Alias + "!")
                                    : ("LocalSend: " + msg), ok ? _theme.Good : _theme.Danger);
                            });
                        }
                        catch { }
                    });
                }
                return;
            }
            if (hit.StartsWith("ls_txt_"))
            {
                int idx = int.Parse(hit.Substring("ls_txt_".Length));
                List<LocalSendPeer> peers = _localSend.GetPeersSnapshot();
                if (idx >= 0 && idx < peers.Count)
                    PromptAndSendLocalSendText(peers[idx]);
            }
        }

        private void ShowAdapterMenu()
        {
            _adapterMenu.Items.Clear();
            List<LanCandidate> all = NetworkDiscovery.DiscoverAdapters(true);
            _adapters = all;
            for (int i = 0; i < all.Count; i++)
            {
                int captureIdx = i;
                ToolStripMenuItem mi = new ToolStripMenuItem(all[i].DisplayLabel(_lang));
                mi.Checked = (all[i].IpAddress == CurrentSelectedIp());
                mi.Click += delegate
                {
                    _selectedAdapterIdx = captureIdx;
                    RebuildQrIfNeeded();
                    Invalidate();
                };
                _adapterMenu.Items.Add(mi);
            }
            _adapterMenu.Items.Add(new ToolStripSeparator());
            _adapterMenu.Items.Add("↻ " + T("Rescan Network Interfaces", "Ağ Adaptörlerini Yeniden Tara", "重新扫描局域网网卡"), null, delegate
            {
                RefreshAdapters();
                RebuildQrIfNeeded();
                Invalidate();
            });

            Rectangle r;
            if (_hitMap.TryGetValue("btn_adapter", out r))
                _adapterMenu.Show(this, new Point(r.Left, r.Bottom + 2));
        }

        private void ToggleFirewallRuleInteractive()
        {
            if (_firewallAllowed)
            {
                DialogResult dr = MessageBox.Show(this,
                    T("Remove the DropBeam inbound LAN firewall rule from Windows Defender Firewall?",
                      "Windows Güvenlik Duvarı'ndaki DropBeam yerel ağ izni kaldırılsın mı?",
                      "确定要从 Windows 防火墙中移除 DropBeam 局域网放行规则吗？（100% 无残留还原）"),
                    "DropBeam Firewall", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr == DialogResult.Yes)
                {
                    if (SystemHelper.SetFirewallRule(false, Application.ExecutablePath, _server.Port))
                    {
                        _firewallAllowed = false;
                        ShowToast(T("Firewall rule cleanly removed", "Güvenlik duvarı kuralı temizlendi", "防火墙规则已干净移除"), _theme.Accent);
                    }
                }
            }
            else
            {
                if (SystemHelper.SetFirewallRule(true, Application.ExecutablePath, _server.Port))
                {
                    _firewallAllowed = true;
                    ShowToast(T("LAN Firewall allowed! Phone can connect freely.", "Yerel ağ izni verildi! Telefon rahatça bağlanabilir.", "局域网防火墙已放行，手机可顺畅扫码连接！"), _theme.Good);
                }
            }
            Invalidate();
        }

        private void PromptAndSendTextNote()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = T("Beam Text or Link to Phone", "Telefona Metin veya Link Gönder", "向手机推送文本或链接");
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(S(460), S(210));
                dlg.BackColor = _theme.Surface;
                dlg.ForeColor = _theme.Text;

                TextBox tb = new TextBox();
                tb.Multiline = true;
                tb.ScrollBars = ScrollBars.Vertical;
                tb.Font = _fBody;
                tb.BackColor = _theme.SurfaceAlt;
                tb.ForeColor = _theme.Text;
                tb.SetBounds(S(14), S(14), S(432), S(136));

                Button btnOk = new Button();
                btnOk.Text = T("Send to Phone", "Telefona Gönder", "立即推送");
                btnOk.DialogResult = DialogResult.OK;
                btnOk.FlatStyle = FlatStyle.Flat;
                btnOk.BackColor = _theme.Accent;
                btnOk.ForeColor = Color.FromArgb(6, 18, 28);
                btnOk.Font = _fBodyBold;
                btnOk.SetBounds(S(326), S(162), S(120), S(34));

                dlg.Controls.Add(tb);
                dlg.Controls.Add(btnOk);

                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(tb.Text))
                {
                    _server.PushPcClipboardText(tb.Text);
                    ShowToast(T("Sent to phone!", "Telefona gönderildi!", "已推送至手机端！"), _theme.Good);
                }
            }
        }

        private void PromptManualLocalSendPeer()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = T("Connect to LocalSend IP / Public IPv6 / Tailscale", "LocalSend IP / IPv6 / Tailscale Bağlantısı", "输入对方 IP / 公网 IPv6 / Tailscale 地址直连");
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(S(430), S(140));
                dlg.BackColor = _theme.Surface;
                dlg.ForeColor = _theme.Text;

                Label lbl = new Label();
                lbl.Text = T("Target IP or [IPv6] (default port 53317):", "Hedef IP veya [IPv6] (varsayılan port 53317):", "对方局域网 IP、Tailscale IP 或公网 IPv6（默认端口 53317）：");
                lbl.Font = _fSmall;
                lbl.ForeColor = _theme.Muted;
                lbl.SetBounds(S(14), S(14), S(400), S(20));

                TextBox tb = new TextBox();
                tb.Font = _fMono;
                tb.BackColor = _theme.SurfaceAlt;
                tb.ForeColor = _theme.Text;
                tb.Text = "192.168.";
                tb.SetBounds(S(14), S(40), S(400), S(28));

                Button btnOk = new Button();
                btnOk.Text = T("Probe & Add", "Bağlan & Ekle", "探测并添加");
                btnOk.DialogResult = DialogResult.OK;
                btnOk.FlatStyle = FlatStyle.Flat;
                btnOk.BackColor = _theme.Accent;
                btnOk.ForeColor = Color.FromArgb(6, 18, 28);
                btnOk.Font = _fBodyBold;
                btnOk.SetBounds(S(294), S(86), S(120), S(34));

                dlg.Controls.Add(lbl);
                dlg.Controls.Add(tb);
                dlg.Controls.Add(btnOk);

                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(tb.Text))
                {
                    string raw = tb.Text.Trim();
                    string host = raw;
                    int port = LocalSendEngine.DefaultPort;
                    if (raw.StartsWith("["))
                    {
                        int rb = raw.IndexOf(']');
                        if (rb > 1)
                        {
                            host = raw.Substring(1, rb - 1);
                            if (rb + 2 < raw.Length && raw[rb + 1] == ':')
                                int.TryParse(raw.Substring(rb + 2), out port);
                        }
                    }
                    else
                    {
                        int firstColon = raw.IndexOf(':');
                        int lastColon = raw.LastIndexOf(':');
                        if (firstColon > 0 && firstColon == lastColon)
                        {
                            host = raw.Substring(0, firstColon);
                            int.TryParse(raw.Substring(firstColon + 1), out port);
                        }
                    }

                    ShowToast(T("Probing LocalSend peer ", "LocalSend cihazı aranıyor: ", "正在探测 LocalSend 节点 ") + host + "...", _theme.Accent);
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        bool found = _localSend.ProbeManualPeer(host, port);
                        try
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                ShowToast(found
                                    ? T("LocalSend device connected!", "LocalSend cihazı eklendi!", "已成功发现并添加该 LocalSend 设备！")
                                    : T("No LocalSend response on that IP/port", "Bu IP/portta LocalSend yanıtı yok", "未在该地址探测到在线的 LocalSend 服务"),
                                    found ? _theme.Good : _theme.Danger);
                                Invalidate();
                            });
                        }
                        catch { }
                    });
                }
            }
        }

        private void PromptAndSendLocalSendText(LocalSendPeer peer)
        {
            using (Form dlg = new Form())
            {
                dlg.Text = T("Send Text via LocalSend to ", "LocalSend ile Metin Gönder: ", "通过 LocalSend 发送文本至 ") + peer.Alias;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(S(460), S(210));
                dlg.BackColor = _theme.Surface;
                dlg.ForeColor = _theme.Text;

                TextBox tb = new TextBox();
                tb.Multiline = true;
                tb.ScrollBars = ScrollBars.Vertical;
                tb.Font = _fBody;
                tb.BackColor = _theme.SurfaceAlt;
                tb.ForeColor = _theme.Text;
                try { if (Clipboard.ContainsText()) tb.Text = Clipboard.GetText(); } catch { }
                tb.SetBounds(S(14), S(14), S(432), S(136));

                Button btnOk = new Button();
                btnOk.Text = T("Send Now", "Şimdi Gönder", "立即发送");
                btnOk.DialogResult = DialogResult.OK;
                btnOk.FlatStyle = FlatStyle.Flat;
                btnOk.BackColor = _theme.Good;
                btnOk.ForeColor = Color.FromArgb(6, 22, 16);
                btnOk.Font = _fBodyBold;
                btnOk.SetBounds(S(326), S(162), S(120), S(34));

                dlg.Controls.Add(tb);
                dlg.Controls.Add(btnOk);

                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(tb.Text))
                {
                    string txt = tb.Text;
                    _localSend.SendTextToPeerAsync(peer, txt, delegate(bool ok, string msg)
                    {
                        try
                        {
                            BeginInvoke((MethodInvoker)delegate
                            {
                                ShowToast(ok ? T("Sent via LocalSend!", "LocalSend ile gönderildi!", "已通过 LocalSend 送达对方设备！") : ("Error: " + msg), ok ? _theme.Good : _theme.Danger);
                            });
                        }
                        catch { }
                    });
                }
            }
        }

        // ── Settings & Clean Shutdown ──

        private void LoadSettings(ref string lang, ref string theme, ref string recvDir, ref bool pinLock, ref bool autoCopy, ref bool askApproval)
        {
            try
            {
                if (!File.Exists(_settingsFile)) return;
                string[] lines = File.ReadAllLines(_settingsFile);
                for (int i = 0; i < lines.Length; i++)
                {
                    int eq = lines[i].IndexOf('=');
                    if (eq <= 0) continue;
                    string k = lines[i].Substring(0, eq).Trim();
                    string v = lines[i].Substring(eq + 1).Trim();
                    if (k == "lang") lang = v;
                    else if (k == "theme") theme = v;
                    else if (k == "recvDir" && !string.IsNullOrWhiteSpace(v)) recvDir = v;
                    else if (k == "pinLock") pinLock = (v == "1");
                    else if (k == "autoCopy") autoCopy = (v == "1");
                    else if (k == "askApproval") askApproval = (v == "1");
                }
            }
            catch { }
        }

        private void SaveSettings()
        {
            try
            {
                string[] lines = new string[]
                {
                    "lang=" + _lang,
                    "theme=" + _theme.Id,
                    "recvDir=" + _server.ReceiveDirectory,
                    "pinLock=" + (_server.RequirePinOrQr ? "1" : "0"),
                    "autoCopy=" + (_server.AutoCopyIncomingText ? "1" : "0"),
                    "askApproval=" + (_server.RequirePcApproval ? "1" : "0")
                };
                File.WriteAllLines(_settingsFile, lines);
            }
            catch { }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized && _trayIcon != null)
            {
                ShowInTaskbar = false;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
            if (_uiTimer != null) { _uiTimer.Stop(); _uiTimer.Dispose(); _uiTimer = null; }
            if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); _trayIcon = null; }
            if (_trayMenu != null) { _trayMenu.Dispose(); _trayMenu = null; }
            if (_adapterMenu != null) { _adapterMenu.Dispose(); _adapterMenu = null; }
            if (_qrBitmap != null) { _qrBitmap.Dispose(); _qrBitmap = null; }

            _localSend.Dispose();
            _server.Dispose();
            DisposeFonts();

            // Clean up temporary clipboard screenshots created during session
            try
            {
                if (Directory.Exists(_clipTempDir))
                    Directory.Delete(_clipTempDir, true);
            }
            catch { }

            base.OnFormClosing(e);
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            LaunchOptions opts = LaunchOptions.Parse(args);
            bool allowMulti = opts.DemoMode || !string.IsNullOrEmpty(opts.ScreenshotPath);

            bool createdNew = true;
            Mutex mutex = null;
            if (!allowMulti)
            {
                mutex = new Mutex(true, "Local\\Rodvay_DropBeam_SingleInstance_v1", out createdNew);
                if (!createdNew)
                {
                    MessageBox.Show("DropBeam is already running (check your taskbar or system tray).", "DropBeam", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }

            try
            {
                Application.Run(new MainForm(opts));
            }
            finally
            {
                if (mutex != null)
                {
                    try { mutex.ReleaseMutex(); } catch { }
                    mutex.Dispose();
                }
            }
        }
    }
}
