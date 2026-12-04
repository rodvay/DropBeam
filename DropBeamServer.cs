using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DropBeam
{
    internal sealed class SharedItem
    {
        public string Id;
        public string FullPath;
        public string DisplayName;
        public bool IsFolder;
        public long SizeBytes;
        public int FileCount;
        public DateTime AddedAt;
        public int DownloadCount;
        public string MimeType;
    }

    internal sealed class ReceivedItem
    {
        public string Id;
        public string SavedPath;
        public string FileName;
        public long SizeBytes;
        public string SenderDevice;
        public string SenderIp;
        public string Sha256Short;
        public DateTime CompletedAt;
        public bool IsExecutableWarning;
    }

    internal sealed class ActiveUploadSession
    {
        public string Uid;
        public string FileName;
        public string TempPath;
        public long TotalBytes;
        public long ReceivedBytes;
        public long LastModifiedMs;
        public string SenderIp;
        public string SenderDevice;
        public DateTime StartedAtUtc;
        public DateTime LastChunkUtc;
        public readonly object SyncRoot = new object();
        public volatile bool Cancelled;
    }

    internal sealed class ClipboardNote
    {
        public string Id;
        public string Direction; // "pc2phone" or "phone2pc"
        public string Sender;
        public string Text;
        public DateTime CreatedAt;
    }

    internal sealed class ConnectedPeer
    {
        public string Ip;
        public string DeviceName;
        public DateTime LastSeenUtc;
    }

    /// <summary>
    /// Tracks position without buffering in RAM so System.IO.Compression.ZipArchive can stream
    /// multi-gigabyte folders directly over chunked HTTP with zero temporary disk usage.
    /// </summary>
    internal sealed class ChunkedHttpZipStream : Stream
    {
        private readonly Stream _net;
        private readonly byte[] _buf;
        private int _bufPos;
        private long _totalWritten;
        private readonly Action<int> _onBytesSent;

        public ChunkedHttpZipStream(Stream netStream, Action<int> onBytesSent)
        {
            _net = netStream;
            _buf = new byte[65536];
            _bufPos = 0;
            _onBytesSent = onBytesSent;
        }

        public override bool CanRead { get { return false; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position
        {
            get { return _totalWritten; }
            set { throw new NotSupportedException(); }
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            _totalWritten += count;
            while (count > 0)
            {
                int space = _buf.Length - _bufPos;
                int take = Math.Min(space, count);
                Buffer.BlockCopy(buffer, offset, _buf, _bufPos, take);
                _bufPos += take;
                offset += take;
                count -= take;
                if (_bufPos == _buf.Length)
                    FlushBufferChunk();
            }
        }

        private void FlushBufferChunk()
        {
            if (_bufPos <= 0) return;
            byte[] hdr = Encoding.ASCII.GetBytes(_bufPos.ToString("X") + "\r\n");
            _net.Write(hdr, 0, hdr.Length);
            _net.Write(_buf, 0, _bufPos);
            _net.Write( CrLf, 0, 2 );
            if (_onBytesSent != null) _onBytesSent(_bufPos);
            _bufPos = 0;
        }

        private static readonly byte[] CrLf = new byte[] { 13, 10 };
        private static readonly byte[] EndChunk = Encoding.ASCII.GetBytes("0\r\n\r\n");

        public void FinishChunked()
        {
            FlushBufferChunk();
            _net.Write(EndChunk, 0, EndChunk.Length);
            _net.Flush();
        }

        public override void Flush()
        {
            FlushBufferChunk();
        }

        public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
    }

    internal sealed class DropBeamServer : IDisposable
    {
        public const int DefaultPreferredPort = 58420;
        public const int RecommendedChunkBytes = 8 * 1024 * 1024; // 8 MB slice

        private TcpListener _listener;
        private volatile bool _running;
        private int _port;

        private string _urlToken;
        private string _pinCode;
        private string _sessionCookieVal;
        private bool _requirePinOrQr = true;
        private bool _requirePcApproval = false;
        private bool _autoCopyIncomingText = true;
        private string _receiveDirectory;
        private string _machineLabel = Environment.MachineName;

        private readonly object _lock = new object();
        private readonly List<SharedItem> _shared = new List<SharedItem>();
        private readonly List<ReceivedItem> _received = new List<ReceivedItem>();
        private readonly Dictionary<string, ActiveUploadSession> _uploads = new Dictionary<string, ActiveUploadSession>(StringComparer.Ordinal);
        private readonly List<ClipboardNote> _notes = new List<ClipboardNote>();
        private readonly Dictionary<string, ConnectedPeer> _peers = new Dictionary<string, ConnectedPeer>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<DateTime>> _failedPins = new Dictionary<string, List<DateTime>>(StringComparer.Ordinal);
        private readonly HashSet<string> _trustedUploadIps = new HashSet<string>(StringComparer.Ordinal);

        // Live throughput meters (1-second sliding window)
        private long _totalBytesOut;
        private long _totalBytesIn;
        private long _winBytesOut;
        private long _winBytesIn;
        private double _speedOutBps;
        private double _speedInBps;
        private long _lastSpeedTickMs = Environment.TickCount;
        private int _activeTransferCount;

        public event Action StateChanged;
        public event Action<string, string> IncomingTextReceived; // (text, senderDevice)
        public Func<string, long, string, string, bool> UploadApprovalCallback; // (fileName, bytes, device, ip) => allow

        public DropBeamServer(string initialReceiveDir)
        {
            _receiveDirectory = initialReceiveDir;
            RotateSecurityCredentials();
        }

        public bool IsRunning { get { return _running; } }
        public int Port { get { return _port; } }
        public string UrlToken { get { lock (_lock) return _urlToken; } }
        public string PinCode { get { lock (_lock) return _pinCode; } }

        public bool RequirePinOrQr
        {
            get { lock (_lock) return _requirePinOrQr; }
            set { lock (_lock) _requirePinOrQr = value; NotifyChanged(); }
        }

        public bool RequirePcApproval
        {
            get { lock (_lock) return _requirePcApproval; }
            set { lock (_lock) _requirePcApproval = value; NotifyChanged(); }
        }

        public bool AutoCopyIncomingText
        {
            get { lock (_lock) return _autoCopyIncomingText; }
            set { lock (_lock) _autoCopyIncomingText = value; NotifyChanged(); }
        }

        public string ReceiveDirectory
        {
            get { lock (_lock) return _receiveDirectory; }
            set
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    lock (_lock) _receiveDirectory = value;
                    try { Directory.CreateDirectory(value); } catch { }
                    NotifyChanged();
                }
            }
        }

        public long TotalBytesOut { get { return Interlocked.Read(ref _totalBytesOut); } }
        public long TotalBytesIn { get { return Interlocked.Read(ref _totalBytesIn); } }
        public double SpeedOutBytesPerSec { get { lock (_lock) return _speedOutBps; } }
        public double SpeedInBytesPerSec { get { lock (_lock) return _speedInBps; } }
        public int ActiveTransferCount { get { return Math.Max(0, _activeTransferCount); } }

        public void SampleThroughputTick()
        {
            long now = Environment.TickCount;
            long outDelta = Interlocked.Exchange(ref _winBytesOut, 0);
            long inDelta = Interlocked.Exchange(ref _winBytesIn, 0);
            lock (_lock)
            {
                long elapsedMs = unchecked(now - _lastSpeedTickMs);
                if (elapsedMs < 200) elapsedMs = 200;
                _lastSpeedTickMs = now;
                double sec = elapsedMs / 1000.0;
                double instOut = outDelta / sec;
                double instIn = inDelta / sec;
                _speedOutBps = (outDelta == 0 && _activeTransferCount == 0) ? 0 : (_speedOutBps * 0.35 + instOut * 0.65);
                _speedInBps = (inDelta == 0 && _activeTransferCount == 0) ? 0 : (_speedInBps * 0.35 + instIn * 0.65);
                if (_speedOutBps < 512 && outDelta == 0) _speedOutBps = 0;
                if (_speedInBps < 512 && inDelta == 0) _speedInBps = 0;
            }
            SystemHelper.SetTransferSleepGuard(_activeTransferCount > 0);
        }

        public void RotateSecurityCredentials()
        {
            byte[] rnd = new byte[24];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(rnd);
            }
            const string alphabet = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            char[] tok = new char[18];
            for (int i = 0; i < tok.Length; i++)
                tok[i] = alphabet[rnd[i] % alphabet.Length];

            int pinVal = 1000 + (((rnd[18] << 8) | rnd[19]) % 9000);
            byte[] sidBytes = new byte[16];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(sidBytes);
            }

            lock (_lock)
            {
                _urlToken = new string(tok);
                _pinCode = pinVal.ToString(CultureInfo.InvariantCulture);
                _sessionCookieVal = BitConverter.ToString(sidBytes).Replace("-", "").ToLowerInvariant();
                _peers.Clear();
                _trustedUploadIps.Clear();
            }
            NotifyChanged();
        }

        public static string FormatHostForUrl(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return "127.0.0.1";
            if (ip.IndexOf(':') >= 0 && !ip.StartsWith("[", StringComparison.Ordinal))
                return "[" + ip + "]";
            return ip;
        }

        public string BuildQrUrl(string ip)
        {
            string host = FormatHostForUrl(ip);
            lock (_lock)
            {
                if (!_requirePinOrQr)
                    return string.Format("http://{0}:{1}/", host, _port);
                return string.Format("http://{0}:{1}/s/{2}", host, _port, _urlToken);
            }
        }

        public string BuildShortUrl(string ip)
        {
            return string.Format("http://{0}:{1}", FormatHostForUrl(ip), _port);
        }

        public void Start(int preferredPort)
        {
            if (_running) return;
            try { Directory.CreateDirectory(_receiveDirectory); } catch { }

            int[] candidates = new int[17];
            candidates[0] = preferredPort > 0 ? preferredPort : DefaultPreferredPort;
            for (int i = 1; i < 16; i++) candidates[i] = DefaultPreferredPort + i;
            candidates[16] = 0; // OS-assigned fallback

            Exception lastErr = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    TcpListener l;
                    try
                    {
                        // Dual-stack IPv4 + Global IPv6 listener on one single port!
                        l = new TcpListener(IPAddress.IPv6Any, candidates[i]);
                        l.Server.DualMode = true;
                    }
                    catch
                    {
                        l = new TcpListener(IPAddress.Any, candidates[i]);
                    }
                    l.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, false);
                    l.Start(128);
                    _listener = l;
                    _port = ((IPEndPoint)l.LocalEndpoint).Port;
                    _running = true;
                    break;
                }
                catch (Exception ex)
                {
                    lastErr = ex;
                }
            }

            if (!_running)
                throw new InvalidOperationException("Failed to bind TCP port: " + (lastErr != null ? lastErr.Message : "unknown"));

            Thread acceptThread = new Thread(AcceptLoop);
            acceptThread.IsBackground = true;
            acceptThread.Name = "DropBeamAccept";
            acceptThread.Start();
            NotifyChanged();
        }

        public void Stop()
        {
            _running = false;
            TcpListener l = _listener;
            _listener = null;
            if (l != null)
            {
                try { l.Stop(); } catch { }
            }

            List<ActiveUploadSession> abandoned;
            lock (_lock)
            {
                abandoned = new List<ActiveUploadSession>(_uploads.Values);
                _uploads.Clear();
            }
            for (int i = 0; i < abandoned.Count; i++)
            {
                abandoned[i].Cancelled = true;
                try { if (File.Exists(abandoned[i].TempPath)) File.Delete(abandoned[i].TempPath); } catch { }
            }

            SystemHelper.SetTransferSleepGuard(false);
            NotifyChanged();
        }

        public void Dispose()
        {
            Stop();
        }

        // ── Desktop State Management Methods ──

        public SharedItem AddSharedPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            string full = Path.GetFullPath(path);
            bool isDir = Directory.Exists(full);
            bool isFile = !isDir && File.Exists(full);
            if (!isDir && !isFile) return null;

            lock (_lock)
            {
                for (int i = 0; i < _shared.Count; i++)
                {
                    if (string.Equals(_shared[i].FullPath, full, StringComparison.OrdinalIgnoreCase))
                        return _shared[i];
                }
            }

            long totalBytes = 0;
            int fileCount = isDir ? 0 : 1;
            string displayName = Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(displayName)) displayName = full;

            if (isFile)
            {
                FileInfo fi = new FileInfo(full);
                totalBytes = fi.Length;
            }

            SharedItem item = new SharedItem
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 12),
                FullPath = full,
                DisplayName = displayName,
                IsFolder = isDir,
                SizeBytes = totalBytes,
                FileCount = fileCount,
                AddedAt = DateTime.Now,
                DownloadCount = 0,
                MimeType = isDir ? "application/zip" : GuessMimeType(displayName)
            };

            lock (_lock)
            {
                _shared.Insert(0, item);
            }
            NotifyChanged();

            if (isDir)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    long dirBytes = 0;
                    int dirCount = 0;
                    ComputeDirectoryStatsSafe(full, ref dirBytes, ref dirCount);
                    lock (_lock)
                    {
                        item.SizeBytes = dirBytes;
                        item.FileCount = dirCount;
                    }
                    NotifyChanged();
                });
            }

            return item;
        }

        public void RemoveSharedItem(string id)
        {
            lock (_lock)
            {
                _shared.RemoveAll(delegate(SharedItem s) { return s.Id == id; });
            }
            NotifyChanged();
        }

        public void ClearSharedItems()
        {
            lock (_lock) _shared.Clear();
            NotifyChanged();
        }

        public void ClearReceivedHistory()
        {
            lock (_lock) _received.Clear();
            NotifyChanged();
        }

        public void PushPcClipboardText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (text.Length > 256000) text = text.Substring(0, 256000);
            lock (_lock)
            {
                _notes.Insert(0, new ClipboardNote
                {
                    Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                    Direction = "pc2phone",
                    Sender = _machineLabel,
                    Text = text,
                    CreatedAt = DateTime.Now
                });
                if (_notes.Count > 50) _notes.RemoveAt(_notes.Count - 1);
            }
            NotifyChanged();
        }

        public void ClearNotes()
        {
            lock (_lock) _notes.Clear();
            NotifyChanged();
        }

        public void ReportExternalBytesIn(int bytes)
        {
            if (bytes > 0)
            {
                Interlocked.Add(ref _totalBytesIn, bytes);
                Interlocked.Add(ref _winBytesIn, bytes);
            }
        }

        public void ReportExternalBytesOut(int bytes)
        {
            if (bytes > 0)
            {
                Interlocked.Add(ref _totalBytesOut, bytes);
                Interlocked.Add(ref _winBytesOut, bytes);
            }
        }

        public void ReceiveExternalClipboardText(string text, string senderLabel)
        {
            if (string.IsNullOrEmpty(text)) return;
            lock (_lock)
            {
                _notes.Insert(0, new ClipboardNote
                {
                    Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                    Direction = "phone2pc",
                    Sender = senderLabel,
                    Text = text,
                    CreatedAt = DateTime.Now
                });
                if (_notes.Count > 50) _notes.RemoveAt(_notes.Count - 1);
            }
            Action<string, string> cb = IncomingTextReceived;
            if (cb != null)
            {
                try { cb(text, senderLabel); } catch { }
            }
            NotifyChanged();
        }

        public ReceivedItem RegisterExternalReceivedFile(string tempPath, string desiredSafeName, long sizeBytes, string senderDevice, string senderIp, string sha256Short)
        {
            string finalPath;
            lock (_lock)
            {
                Directory.CreateDirectory(_receiveDirectory);
                finalPath = ResolveCollisionSafePath(_receiveDirectory, desiredSafeName);
                try
                {
                    File.Move(tempPath, finalPath);
                }
                catch
                {
                    finalPath = Path.Combine(_receiveDirectory, Guid.NewGuid().ToString("N").Substring(0, 6) + "_" + desiredSafeName);
                    File.Move(tempPath, finalPath);
                }
            }

            string finalFileName = Path.GetFileName(finalPath);
            string ext = (Path.GetExtension(finalFileName) ?? "").ToLowerInvariant();
            bool execWarn = ext == ".exe" || ext == ".bat" || ext == ".cmd" || ext == ".ps1" ||
                            ext == ".vbs" || ext == ".scr" || ext == ".msi" || ext == ".lnk";

            ReceivedItem rec = new ReceivedItem
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 12),
                SavedPath = finalPath,
                FileName = finalFileName,
                SizeBytes = sizeBytes,
                SenderDevice = senderDevice,
                SenderIp = senderIp,
                Sha256Short = string.IsNullOrEmpty(sha256Short) ? "LOCALSEND-OK" : sha256Short,
                CompletedAt = DateTime.Now,
                IsExecutableWarning = execWarn
            };

            lock (_lock)
            {
                _received.Insert(0, rec);
                if (_received.Count > 200) _received.RemoveAt(_received.Count - 1);
            }
            NotifyChanged();
            return rec;
        }

        public bool CheckExternalUploadApproval(string fileName, long totalBytes, string deviceName, string clientIp)
        {
            bool needApproval;
            bool alreadyTrusted;
            lock (_lock)
            {
                needApproval = _requirePcApproval;
                alreadyTrusted = _trustedUploadIps.Contains(clientIp);
            }
            if (!needApproval || alreadyTrusted || UploadApprovalCallback == null) return true;

            bool allowed = false;
            try { allowed = UploadApprovalCallback(fileName, totalBytes, deviceName, clientIp); }
            catch { allowed = false; }
            if (allowed)
            {
                lock (_lock) _trustedUploadIps.Add(clientIp);
            }
            return allowed;
        }

        public List<SharedItem> GetSharedSnapshot()
        {
            lock (_lock) return new List<SharedItem>(_shared);
        }

        public List<ReceivedItem> GetReceivedSnapshot()
        {
            lock (_lock) return new List<ReceivedItem>(_received);
        }

        public List<ActiveUploadSession> GetActiveUploadsSnapshot()
        {
            lock (_lock) return new List<ActiveUploadSession>(_uploads.Values);
        }

        public List<ClipboardNote> GetNotesSnapshot()
        {
            lock (_lock) return new List<ClipboardNote>(_notes);
        }

        public List<ConnectedPeer> GetPeersSnapshot()
        {
            lock (_lock)
            {
                List<ConnectedPeer> res = new List<ConnectedPeer>();
                DateTime cutoff = DateTime.UtcNow.AddMinutes(-10);
                foreach (ConnectedPeer p in _peers.Values)
                {
                    if (p.LastSeenUtc >= cutoff)
                        res.Add(p);
                }
                return res;
            }
        }

        public void SeedDemoData()
        {
            lock (_lock)
            {
                _machineLabel = "RODVAY-PC";
                _pinCode = "8420";
                _receiveDirectory = Path.Combine(Path.GetTempPath(), "DropBeamDemoRecv");
                try { Directory.CreateDirectory(_receiveDirectory); } catch { }
                if (_shared.Count == 0)
                {
                    _shared.Add(new SharedItem { Id = "demo1", DisplayName = "4K_Drone_Footage_HDR.mp4", FullPath = "C:\\Demo\\4K_Drone_Footage_HDR.mp4", IsFolder = false, SizeBytes = 1845493760L, FileCount = 1, AddedAt = DateTime.Now.AddMinutes(-3), DownloadCount = 2, MimeType = "video/mp4" });
                    _shared.Add(new SharedItem { Id = "demo2", DisplayName = "Project_Release_Assets", FullPath = "C:\\Demo\\Project_Release_Assets", IsFolder = true, SizeBytes = 148291584L, FileCount = 24, AddedAt = DateTime.Now.AddMinutes(-2), DownloadCount = 1, MimeType = "application/zip" });
                    _shared.Add(new SharedItem { Id = "demo3", DisplayName = "Clipboard_Screenshot_2026.png", FullPath = "C:\\Demo\\Clipboard_Screenshot_2026.png", IsFolder = false, SizeBytes = 2418920L, FileCount = 1, AddedAt = DateTime.Now.AddMinutes(-1), DownloadCount = 3, MimeType = "image/png" });
                }
                if (_received.Count == 0)
                {
                    _received.Add(new ReceivedItem { Id = "r1", FileName = "IMG_8492_ProRAW.DNG", SavedPath = Path.Combine(_receiveDirectory, "IMG_8492_ProRAW.DNG"), SizeBytes = 48912640L, SenderDevice = "iPhone 16 Pro", SenderIp = "192.168.50.18", Sha256Short = "9F4A1C8E20B7", CompletedAt = DateTime.Now.AddMinutes(-1) });
                    _received.Add(new ReceivedItem { Id = "r2", FileName = "VID_20261203_60fps.mp4", SavedPath = Path.Combine(_receiveDirectory, "VID_20261203_60fps.mp4"), SizeBytes = 642819072L, SenderDevice = "iPhone 16 Pro", SenderIp = "192.168.50.18", Sha256Short = "STREAM-VERIFIED", CompletedAt = DateTime.Now });
                }
                if (_notes.Count == 0)
                {
                    _notes.Add(new ClipboardNote { Id = "n1", Direction = "phone2pc", Sender = "iPhone 16 Pro", Text = "849204  (GitHub 2FA Verification Code)", CreatedAt = DateTime.Now });
                    _notes.Add(new ClipboardNote { Id = "n2", Direction = "pc2phone", Sender = _machineLabel, Text = "https://github.com/rodvay/DropBeam/releases/latest", CreatedAt = DateTime.Now.AddMinutes(-2) });
                }
                _peers["192.168.50.18"] = new ConnectedPeer { Ip = "192.168.50.18", DeviceName = "iPhone 16 Pro", LastSeenUtc = DateTime.UtcNow };
                _speedOutBps = 96.4 * 1024 * 1024;
                _speedInBps = 74.8 * 1024 * 1024;
                _totalBytesOut = 1996204264L;
                _totalBytesIn = 691731712L;
            }
        }

        // ── Core Async Socket Loop & HTTP/1.1 Engine ──

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client = null;
                try
                {
                    TcpListener l = _listener;
                    if (l == null) break;
                    client = l.AcceptTcpClient();
                    client.NoDelay = true;
                    client.ReceiveBufferSize = 262144;
                    client.SendBufferSize = 262144;
                    client.ReceiveTimeout = 45000;
                    client.SendTimeout = 45000;

                    ThreadPool.QueueUserWorkItem(HandleClientWorkItem, client);
                }
                catch
                {
                    if (client != null) { try { client.Close(); } catch { } }
                    if (!_running) break;
                }
            }
        }

        private void HandleClientWorkItem(object state)
        {
            TcpClient client = (TcpClient)state;
            try
            {
                string clientIp = "0.0.0.0";
                try
                {
                    IPEndPoint ep = client.Client.RemoteEndPoint as IPEndPoint;
                    if (ep != null && ep.Address != null)
                    {
                        IPAddress addr = ep.Address.IsIPv4MappedToIPv6 ? ep.Address.MapToIPv4() : ep.Address;
                        clientIp = addr.ToString();
                        int pct = clientIp.IndexOf('%');
                        if (pct > 0) clientIp = clientIp.Substring(0, pct);
                    }
                }
                catch { }

                using (NetworkStream ns = client.GetStream())
                {
                    // Support unlimited persistent HTTP/1.1 keep-alive chunks for multi-100GB transfers
                    while (_running)
                    {
                        HttpReq req = ReadHttpRequestHeader(ns, clientIp);
                        if (req == null) break;

                        bool keepAlive = HandleSingleHttpRequest(ns, req);
                        if (!keepAlive) break;
                    }
                }
            }
            catch { }
            finally
            {
                try { client.Close(); } catch { }
            }
        }

        private sealed class HttpReq
        {
            public string Method;
            public string RawUrl;
            public string Path;
            public Dictionary<string, string> Query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public long ContentLength;
            public string ClientIp;
            public byte[] PrefetchedBody;
        }

        private static HttpReq ReadHttpRequestHeader(NetworkStream ns, string clientIp)
        {
            byte[] buf = new byte[16384];
            int total = 0;
            int headerEnd = -1;

            while (total < buf.Length)
            {
                int read;
                try { read = ns.Read(buf, total, buf.Length - total); }
                catch { return null; }
                if (read <= 0) return null;
                total += read;

                for (int i = Math.Max(0, total - read - 3); i <= total - 4; i++)
                {
                    if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10)
                    {
                        headerEnd = i + 4;
                        break;
                    }
                }
                if (headerEnd >= 0) break;
            }

            if (headerEnd < 0) return null;

            string headerText = Encoding.UTF8.GetString(buf, 0, headerEnd - 4);
            string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0 || string.IsNullOrWhiteSpace(lines[0])) return null;

            string[] parts = lines[0].Split(' ');
            if (parts.Length < 2) return null;

            HttpReq req = new HttpReq();
            req.Method = parts[0].Trim().ToUpperInvariant();
            req.RawUrl = parts[1].Trim();
            req.ClientIp = clientIp;

            int qIdx = req.RawUrl.IndexOf('?');
            if (qIdx >= 0)
            {
                req.Path = SafeUnescape(req.RawUrl.Substring(0, qIdx));
                ParseQueryString(req.RawUrl.Substring(qIdx + 1), req.Query);
            }
            else
            {
                req.Path = SafeUnescape(req.RawUrl);
            }

            for (int i = 1; i < lines.Length; i++)
            {
                int c = lines[i].IndexOf(':');
                if (c > 0)
                {
                    string k = lines[i].Substring(0, c).Trim();
                    string v = lines[i].Substring(c + 1).Trim();
                    req.Headers[k] = v;
                }
            }

            string clStr;
            if (req.Headers.TryGetValue("Content-Length", out clStr))
            {
                long cl;
                if (long.TryParse(clStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out cl) && cl >= 0)
                    req.ContentLength = cl;
            }

            int leftover = total - headerEnd;
            if (leftover > 0)
            {
                req.PrefetchedBody = new byte[leftover];
                Buffer.BlockCopy(buf, headerEnd, req.PrefetchedBody, 0, leftover);
            }
            else
            {
                req.PrefetchedBody = new byte[0];
            }

            return req;
        }

        private bool HandleSingleHttpRequest(NetworkStream ns, HttpReq req)
        {
            string ua = "";
            req.Headers.TryGetValue("User-Agent", out ua);
            string deviceName = IdentifyDeviceFromUserAgent(ua);

            // 1. Magic QR Token Entry Route: /s/<token>
            if (req.Path.StartsWith("/s/", StringComparison.OrdinalIgnoreCase))
            {
                DrainSmallBody(ns, req);
                string candidateTok = req.Path.Substring(3).Trim('/');
                string expectedTok;
                string cookieVal;
                lock (_lock)
                {
                    expectedTok = _urlToken;
                    cookieVal = _sessionCookieVal;
                }

                if (ConstantTimeEquals(candidateTok, expectedTok))
                {
                    RegisterPeer(req.ClientIp, deviceName);
                    string setCookie = "Set-Cookie: db_auth=" + cookieVal + "; Path=/; HttpOnly; SameSite=Lax\r\n";
                    WriteRedirect(ns, "/", setCookie);
                    return true;
                }
                else
                {
                    WriteJsonResponse(ns, 403, "Forbidden", "{\"ok\":false,\"error\":\"Expired QR token. Please rescan current QR code on PC.\"}", null);
                    return false;
                }
            }

            // 2. Root Mobile Web App HTML (always served; if locked, JS shows sleek PIN entry modal)
            if (req.Method == "GET" && (req.Path == "/" || req.Path == "/index.html"))
            {
                DrainSmallBody(ns, req);
                byte[] htmlBytes = MobileWebUi.GetHtmlBytes();
                WriteBytesResponse(ns, 200, "OK", "text/html; charset=utf-8", htmlBytes, "Cache-Control: no-store\r\n");
                return true;
            }

            // 3. Favicon (inline SVG icon)
            if (req.Method == "GET" && req.Path == "/favicon.ico")
            {
                DrainSmallBody(ns, req);
                WriteBytesResponse(ns, 204, "No Content", "image/x-icon", new byte[0], null);
                return true;
            }

            // 4. PIN Authentication Endpoint: POST /api/auth
            if (req.Method == "POST" && req.Path == "/api/auth")
            {
                string body = ReadSmallUtf8Body(ns, req, 4096);
                if (IsPinRateLimited(req.ClientIp))
                {
                    WriteJsonResponse(ns, 429, "Too Many Requests", "{\"ok\":false,\"error\":\"Too many wrong PIN attempts. Wait 60s.\"}", null);
                    return true;
                }

                string submittedPin = ExtractJsonStringField(body, "pin").Trim();
                string expectedPin;
                string cookieVal;
                lock (_lock)
                {
                    expectedPin = _pinCode;
                    cookieVal = _sessionCookieVal;
                }

                if (ConstantTimeEquals(submittedPin, expectedPin))
                {
                    ClearPinFailures(req.ClientIp);
                    RegisterPeer(req.ClientIp, deviceName);
                    string setCookie = "Set-Cookie: db_auth=" + cookieVal + "; Path=/; HttpOnly; SameSite=Lax\r\n";
                    WriteJsonResponse(ns, 200, "OK", "{\"ok\":true}", setCookie);
                }
                else
                {
                    RecordPinFailure(req.ClientIp);
                    WriteJsonResponse(ns, 401, "Unauthorized", "{\"ok\":false,\"error\":\"Invalid PIN\"}", null);
                }
                return true;
            }

            // 5. Enforce Session Auth for all /api/* routes when RequirePinOrQr is enabled
            if (!IsRequestAuthorized(req))
            {
                DrainSmallBody(ns, req);
                WriteJsonResponse(ns, 401, "Unauthorized", "{\"ok\":false,\"locked\":true}", null);
                return true;
            }

            RegisterPeer(req.ClientIp, deviceName);

            // 6. Live State Poll: GET /api/state
            if (req.Method == "GET" && req.Path == "/api/state")
            {
                DrainSmallBody(ns, req);
                string json = BuildMobileStateJson();
                WriteJsonResponse(ns, 200, "OK", json, "Cache-Control: no-store\r\n");
                return true;
            }

            // 7. Single File or Folder ZIP Download: GET / HEAD /api/download/{id}
            if ((req.Method == "GET" || req.Method == "HEAD") && req.Path.StartsWith("/api/download/", StringComparison.OrdinalIgnoreCase))
            {
                DrainSmallBody(ns, req);
                string id = req.Path.Substring("/api/download/".Length).Trim('/');
                int slash = id.IndexOf('/');
                if (slash > 0) id = id.Substring(0, slash);
                return ServeSharedItem(ns, req, id);
            }

            // 8. Download All Shared Items as Streaming ZIP: GET / HEAD /api/download-all.zip
            if ((req.Method == "GET" || req.Method == "HEAD") && req.Path == "/api/download-all.zip")
            {
                DrainSmallBody(ns, req);
                return ServeAllAsZip(ns, req.Method == "HEAD");
            }

            // 9. Resumable Slice Upload Init: POST /api/upload/init
            if (req.Method == "POST" && req.Path == "/api/upload/init")
            {
                string body = ReadSmallUtf8Body(ns, req, 16384);
                return HandleUploadInit(ns, req, body, deviceName);
            }

            // 10. Resumable Slice Upload Chunk: PUT /api/upload/chunk
            if (req.Method == "PUT" && req.Path == "/api/upload/chunk")
            {
                return HandleUploadChunk(ns, req);
            }

            // 11. Resumable Slice Upload Finish: POST /api/upload/finish
            if (req.Method == "POST" && req.Path == "/api/upload/finish")
            {
                DrainSmallBody(ns, req);
                return HandleUploadFinish(ns, req);
            }

            // 12. Resumable Slice Upload Cancel: POST /api/upload/cancel
            if (req.Method == "POST" && req.Path == "/api/upload/cancel")
            {
                DrainSmallBody(ns, req);
                string uid;
                if (req.Query.TryGetValue("uid", out uid))
                    CancelUploadSession(uid);
                WriteJsonResponse(ns, 200, "OK", "{\"ok\":true}", null);
                return true;
            }

            // 13. Bi-Directional Clipboard / Text Push: POST /api/text
            if (req.Method == "POST" && req.Path == "/api/text")
            {
                string body = ReadSmallUtf8Body(ns, req, 300000);
                string text = ExtractJsonStringField(body, "text");
                if (string.IsNullOrEmpty(text))
                {
                    WriteJsonResponse(ns, 400, "Bad Request", "{\"ok\":false,\"error\":\"Empty text\"}", null);
                    return true;
                }

                lock (_lock)
                {
                    _notes.Insert(0, new ClipboardNote
                    {
                        Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                        Direction = "phone2pc",
                        Sender = deviceName,
                        Text = text,
                        CreatedAt = DateTime.Now
                    });
                    if (_notes.Count > 50) _notes.RemoveAt(_notes.Count - 1);
                }

                Action<string, string> cb = IncomingTextReceived;
                if (cb != null)
                {
                    try { cb(text, deviceName); } catch { }
                }
                NotifyChanged();
                WriteJsonResponse(ns, 200, "OK", "{\"ok\":true}", null);
                return true;
            }

            DrainSmallBody(ns, req);
            WriteJsonResponse(ns, 404, "Not Found", "{\"ok\":false,\"error\":\"Not found\"}", null);
            return false;
        }

        private bool ServeSharedItem(NetworkStream ns, HttpReq req, string id)
        {
            SharedItem item = null;
            lock (_lock)
            {
                for (int i = 0; i < _shared.Count; i++)
                {
                    if (_shared[i].Id == id) { item = _shared[i]; break; }
                }
            }

            if (item == null)
            {
                WriteJsonResponse(ns, 404, "Not Found", "{\"ok\":false,\"error\":\"File removed from share list\"}", null);
                return true;
            }

            if (item.IsFolder)
            {
                if (!Directory.Exists(item.FullPath))
                {
                    WriteJsonResponse(ns, 404, "Not Found", "{\"ok\":false,\"error\":\"Directory missing\"}", null);
                    return true;
                }
                return StreamDirectoryAsZip(ns, item.FullPath, item.DisplayName + ".zip", item, req.Method == "HEAD");
            }

            if (!File.Exists(item.FullPath))
            {
                WriteJsonResponse(ns, 404, "Not Found", "{\"ok\":false,\"error\":\"File missing on disk\"}", null);
                return true;
            }

            bool inlinePreview = false;
            string inl;
            if (req.Query.TryGetValue("inline", out inl) && inl == "1")
                inlinePreview = true;

            Interlocked.Increment(ref _activeTransferCount);
            SystemHelper.SetTransferSleepGuard(true);
            try
            {
                using (FileStream fs = new FileStream(item.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 262144))
                {
                    long fileLen = fs.Length;
                    long start = 0;
                    long end = fileLen > 0 ? fileLen - 1 : 0;
                    bool isPartial = false;

                    string rangeHdr;
                    if (fileLen > 0 && req.Headers.TryGetValue("Range", out rangeHdr) && rangeHdr.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
                    {
                        string spec = rangeHdr.Substring(6).Trim();
                        int dash = spec.IndexOf('-');
                        if (dash >= 0)
                        {
                            string sPart = spec.Substring(0, dash).Trim();
                            string ePart = spec.Substring(dash + 1).Trim();
                            long parsedS, parsedE;
                            if (sPart.Length > 0 && long.TryParse(sPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedS))
                            {
                                start = parsedS;
                                if (ePart.Length > 0 && long.TryParse(ePart, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedE))
                                    end = Math.Min(fileLen - 1, parsedE);
                                else
                                    end = fileLen - 1;
                                isPartial = true;
                            }
                            else if (sPart.Length == 0 && ePart.Length > 0 && long.TryParse(ePart, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedE))
                            {
                                start = Math.Max(0, fileLen - parsedE);
                                end = fileLen - 1;
                                isPartial = true;
                            }
                        }

                        if (start < 0 || start >= fileLen || start > end)
                        {
                            string hdr416 = string.Format("HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: bytes */{0}\r\nContent-Length: 0\r\nConnection: keep-alive\r\n\r\n", fileLen);
                            byte[] b416 = Encoding.ASCII.GetBytes(hdr416);
                            ns.Write(b416, 0, b416.Length);
                            return true;
                        }
                    }

                    long sendLen = (fileLen == 0) ? 0 : (end - start + 1);
                    string disp = BuildContentDisposition(inlinePreview, item.DisplayName);

                    StringBuilder sb = new StringBuilder(512);
                    sb.Append(isPartial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n");
                    sb.Append("Content-Type: ").Append(item.MimeType).Append("\r\n");
                    sb.Append("Content-Length: ").Append(sendLen.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                    sb.Append("Accept-Ranges: bytes\r\n");
                    if (isPartial)
                        sb.AppendFormat(CultureInfo.InvariantCulture, "Content-Range: bytes {0}-{1}/{2}\r\n", start, end, fileLen);
                    sb.Append("Content-Disposition: ").Append(disp).Append("\r\n");
                    sb.Append("Cache-Control: no-cache\r\n");
                    sb.Append("Connection: keep-alive\r\n\r\n");

                    byte[] hdrBytes = Encoding.ASCII.GetBytes(sb.ToString());
                    ns.Write(hdrBytes, 0, hdrBytes.Length);

                    if (req.Method == "HEAD" || sendLen == 0)
                        return true;

                    if (start == 0)
                    {
                        lock (_lock) item.DownloadCount++;
                        NotifyChanged();
                    }

                    if (start > 0) fs.Seek(start, SeekOrigin.Begin);

                    byte[] copyBuf = new byte[262144];
                    long remaining = sendLen;
                    while (remaining > 0 && _running)
                    {
                        int toRead = (int)Math.Min(copyBuf.Length, remaining);
                        int r = fs.Read(copyBuf, 0, toRead);
                        if (r <= 0) break;
                        ns.Write(copyBuf, 0, r);
                        remaining -= r;
                        Interlocked.Add(ref _totalBytesOut, r);
                        Interlocked.Add(ref _winBytesOut, r);
                    }
                    ns.Flush();
                }
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                Interlocked.Decrement(ref _activeTransferCount);
            }
        }

        private bool ServeAllAsZip(NetworkStream ns, bool headOnly)
        {
            List<SharedItem> items = GetSharedSnapshot();
            if (items.Count == 0)
            {
                WriteJsonResponse(ns, 404, "Not Found", "{\"ok\":false,\"error\":\"No files shared yet\"}", null);
                return true;
            }

            string zipName = "DropBeam_Bundle_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip";
            if (headOnly)
            {
                string headResp = "HTTP/1.1 200 OK\r\n" +
                                  "Content-Type: application/zip\r\n" +
                                  "Content-Length: 0\r\n" +
                                  "Content-Disposition: " + BuildContentDisposition(false, zipName) + "\r\n" +
                                  "Cache-Control: no-store\r\n" +
                                  "Connection: keep-alive\r\n\r\n";
                byte[] hBytes = Encoding.ASCII.GetBytes(headResp);
                ns.Write(hBytes, 0, hBytes.Length);
                ns.Flush();
                return true;
            }

            Interlocked.Increment(ref _activeTransferCount);
            SystemHelper.SetTransferSleepGuard(true);
            try
            {
                string hdr = "HTTP/1.1 200 OK\r\n" +
                             "Content-Type: application/zip\r\n" +
                             "Transfer-Encoding: chunked\r\n" +
                             "Content-Disposition: " + BuildContentDisposition(false, zipName) + "\r\n" +
                             "Cache-Control: no-store\r\n" +
                             "Connection: keep-alive\r\n\r\n";
                byte[] hb = Encoding.ASCII.GetBytes(hdr);
                ns.Write(hb, 0, hb.Length);

                ChunkedHttpZipStream chunkStream = new ChunkedHttpZipStream(ns, delegate(int sent)
                {
                    Interlocked.Add(ref _totalBytesOut, sent);
                    Interlocked.Add(ref _winBytesOut, sent);
                });

                using (ZipArchive zip = new ZipArchive(chunkStream, ZipArchiveMode.Create, true, Encoding.UTF8))
                {
                    HashSet<string> usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < items.Count; i++)
                    {
                        SharedItem it = items[i];
                        if (it.IsFolder && Directory.Exists(it.FullPath))
                        {
                            AddDirectoryToZip(zip, it.FullPath, it.DisplayName, usedNames);
                            lock (_lock) it.DownloadCount++;
                        }
                        else if (!it.IsFolder && File.Exists(it.FullPath))
                        {
                            string entryName = MakeUniqueZipEntry(it.DisplayName, usedNames);
                            WriteFileToZipEntry(zip, it.FullPath, entryName);
                            lock (_lock) it.DownloadCount++;
                        }
                    }
                }

                chunkStream.FinishChunked();
                NotifyChanged();
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                Interlocked.Decrement(ref _activeTransferCount);
            }
        }

        private bool StreamDirectoryAsZip(NetworkStream ns, string folderPath, string zipDownloadName, SharedItem ownerItem, bool headOnly)
        {
            if (headOnly)
            {
                string headResp = "HTTP/1.1 200 OK\r\n" +
                                  "Content-Type: application/zip\r\n" +
                                  "Content-Length: 0\r\n" +
                                  "Content-Disposition: " + BuildContentDisposition(false, zipDownloadName) + "\r\n" +
                                  "Cache-Control: no-store\r\n" +
                                  "Connection: keep-alive\r\n\r\n";
                byte[] hBytes = Encoding.ASCII.GetBytes(headResp);
                ns.Write(hBytes, 0, hBytes.Length);
                ns.Flush();
                return true;
            }

            Interlocked.Increment(ref _activeTransferCount);
            SystemHelper.SetTransferSleepGuard(true);
            try
            {
                string hdr = "HTTP/1.1 200 OK\r\n" +
                             "Content-Type: application/zip\r\n" +
                             "Transfer-Encoding: chunked\r\n" +
                             "Content-Disposition: " + BuildContentDisposition(false, zipDownloadName) + "\r\n" +
                             "Cache-Control: no-store\r\n" +
                             "Connection: keep-alive\r\n\r\n";
                byte[] hb = Encoding.ASCII.GetBytes(hdr);
                ns.Write(hb, 0, hb.Length);

                ChunkedHttpZipStream chunkStream = new ChunkedHttpZipStream(ns, delegate(int sent)
                {
                    Interlocked.Add(ref _totalBytesOut, sent);
                    Interlocked.Add(ref _winBytesOut, sent);
                });

                using (ZipArchive zip = new ZipArchive(chunkStream, ZipArchiveMode.Create, true, Encoding.UTF8))
                {
                    HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    string prefix = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    AddDirectoryToZip(zip, folderPath, prefix, used);
                }

                chunkStream.FinishChunked();
                if (ownerItem != null)
                {
                    lock (_lock) ownerItem.DownloadCount++;
                    NotifyChanged();
                }
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                Interlocked.Decrement(ref _activeTransferCount);
            }
        }

        private void AddDirectoryToZip(ZipArchive zip, string dirPath, string relPrefix, HashSet<string> usedNames)
        {
            string[] files = new string[0];
            try { files = Directory.GetFiles(dirPath); } catch { }
            for (int i = 0; i < files.Length && _running; i++)
            {
                string rel = (string.IsNullOrEmpty(relPrefix) ? "" : relPrefix + "/") + Path.GetFileName(files[i]);
                rel = MakeUniqueZipEntry(rel, usedNames);
                WriteFileToZipEntry(zip, files[i], rel);
            }

            string[] subDirs = new string[0];
            try { subDirs = Directory.GetDirectories(dirPath); } catch { }
            for (int i = 0; i < subDirs.Length && _running; i++)
            {
                DirectoryInfo di = new DirectoryInfo(subDirs[i]);
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue; // Skip symlinks/junctions safely
                string subRel = (string.IsNullOrEmpty(relPrefix) ? "" : relPrefix + "/") + di.Name;
                AddDirectoryToZip(zip, subDirs[i], subRel, usedNames);
            }
        }

        private static string MakeUniqueZipEntry(string desired, HashSet<string> used)
        {
            if (used.Add(desired)) return desired;
            string ext = Path.GetExtension(desired);
            string stem = desired.Substring(0, desired.Length - ext.Length);
            for (int n = 1; n < 10000; n++)
            {
                string cand = stem + " (" + n + ")" + ext;
                if (used.Add(cand)) return cand;
            }
            return Guid.NewGuid().ToString("N") + ext;
        }

        private void WriteFileToZipEntry(ZipArchive zip, string filePath, string entryName)
        {
            try
            {
                // Use NoCompression (Store) for pre-compressed media/archives for 100+ MB/s zero-CPU streaming
                string ext = (Path.GetExtension(filePath) ?? "").ToLowerInvariant();
                bool alreadyCompressed = ext == ".mp4" || ext == ".mov" || ext == ".mkv" || ext == ".jpg" ||
                                         ext == ".jpeg" || ext == ".png" || ext == ".webp" || ext == ".heic" ||
                                         ext == ".zip" || ext == ".7z" || ext == ".rar" || ext == ".gz" ||
                                         ext == ".mp3" || ext == ".flac" || ext == ".pdf" || ext == ".apk" || ext == ".ipa";

                CompressionLevel level = alreadyCompressed ? CompressionLevel.NoCompression : CompressionLevel.Fastest;
                ZipArchiveEntry entry = zip.CreateEntry(entryName, level);
                try { entry.LastWriteTime = File.GetLastWriteTime(filePath); } catch { }

                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 131072))
                using (Stream es = entry.Open())
                {
                    byte[] buf = new byte[131072];
                    int r;
                    while ((r = fs.Read(buf, 0, buf.Length)) > 0 && _running)
                        es.Write(buf, 0, r);
                }
            }
            catch { }
        }

        // ── Resumable Slice Upload Handlers (Phone -> PC) ──

        private bool HandleUploadInit(NetworkStream ns, HttpReq req, string body, string deviceName)
        {
            string rawName = ExtractJsonStringField(body, "name");
            long totalSize = ExtractJsonLongField(body, "size", -1);
            long lastMod = ExtractJsonLongField(body, "lastModified", 0);

            if (string.IsNullOrWhiteSpace(rawName) || totalSize < 0)
            {
                WriteJsonResponse(ns, 400, "Bad Request", "{\"ok\":false,\"error\":\"Missing name or size\"}", null);
                return true;
            }

            string safeName = SanitizeFileName(rawName);
            string recvDir;
            bool needApproval;
            bool alreadyTrusted;

            lock (_lock)
            {
                recvDir = _receiveDirectory;
                needApproval = _requirePcApproval;
                alreadyTrusted = _trustedUploadIps.Contains(req.ClientIp);
            }

            // Check if an identical resumable upload session already exists for this peer & file
            lock (_lock)
            {
                foreach (ActiveUploadSession existing in _uploads.Values)
                {
                    if (!existing.Cancelled &&
                        existing.SenderIp == req.ClientIp &&
                        existing.FileName == safeName &&
                        existing.TotalBytes == totalSize &&
                        existing.LastModifiedMs == lastMod &&
                        File.Exists(existing.TempPath))
                    {
                        long existingLen = new FileInfo(existing.TempPath).Length;
                        existing.ReceivedBytes = existingLen;
                        existing.LastChunkUtc = DateTime.UtcNow;
                        string resumeJson = string.Format(CultureInfo.InvariantCulture,
                            "{{\"ok\":true,\"uid\":\"{0}\",\"offset\":{1},\"chunkSize\":{2}}}",
                            existing.Uid, existingLen, RecommendedChunkBytes);
                        WriteJsonResponse(ns, 200, "OK", resumeJson, null);
                        return true;
                    }
                }
            }

            // Optional PC Confirmation Prompt
            if (needApproval && !alreadyTrusted && UploadApprovalCallback != null)
            {
                bool allowed = false;
                try { allowed = UploadApprovalCallback(safeName, totalSize, deviceName, req.ClientIp); }
                catch { allowed = false; }

                if (!allowed)
                {
                    WriteJsonResponse(ns, 403, "Forbidden", "{\"ok\":false,\"error\":\"Transfer declined on PC\"}", null);
                    return true;
                }
                lock (_lock) _trustedUploadIps.Add(req.ClientIp);
            }

            try
            {
                Directory.CreateDirectory(recvDir);
                string root = Path.GetPathRoot(Path.GetFullPath(recvDir));
                if (!string.IsNullOrEmpty(root))
                {
                    DriveInfo di = new DriveInfo(root);
                    if (di.IsReady && di.AvailableFreeSpace < totalSize + (32L * 1024 * 1024))
                    {
                        WriteJsonResponse(ns, 507, "Insufficient Storage", "{\"ok\":false,\"error\":\"Not enough free disk space on PC\"}", null);
                        return true;
                    }
                }
            }
            catch { }

            string uid = Guid.NewGuid().ToString("N").Substring(0, 16);
            string tempPath = Path.Combine(recvDir, "." + uid + "_" + safeName + ".dropbeam.part");

            try
            {
                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                {
                    // Pre-created cleanly
                }
            }
            catch (Exception ex)
            {
                WriteJsonResponse(ns, 500, "Internal Server Error", "{\"ok\":false,\"error\":\"" + EscapeJson(ex.Message) + "\"}", null);
                return true;
            }

            ActiveUploadSession sess = new ActiveUploadSession
            {
                Uid = uid,
                FileName = safeName,
                TempPath = tempPath,
                TotalBytes = totalSize,
                ReceivedBytes = 0,
                LastModifiedMs = lastMod,
                SenderIp = req.ClientIp,
                SenderDevice = deviceName,
                StartedAtUtc = DateTime.UtcNow,
                LastChunkUtc = DateTime.UtcNow
            };

            lock (_lock)
            {
                _uploads[uid] = sess;
            }
            NotifyChanged();

            string resp = string.Format(CultureInfo.InvariantCulture,
                "{{\"ok\":true,\"uid\":\"{0}\",\"offset\":0,\"chunkSize\":{1}}}",
                uid, RecommendedChunkBytes);
            WriteJsonResponse(ns, 200, "OK", resp, null);
            return true;
        }

        private bool HandleUploadChunk(NetworkStream ns, HttpReq req)
        {
            string uid;
            string offStr;
            long offset = 0;
            if (!req.Query.TryGetValue("uid", out uid) ||
                !req.Query.TryGetValue("offset", out offStr) ||
                !long.TryParse(offStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out offset) ||
                offset < 0)
            {
                DrainSmallBody(ns, req);
                WriteJsonResponse(ns, 400, "Bad Request", "{\"ok\":false,\"error\":\"Invalid chunk params\"}", null);
                return false;
            }

            ActiveUploadSession sess = null;
            lock (_lock)
            {
                _uploads.TryGetValue(uid, out sess);
            }

            if (sess == null || sess.Cancelled)
            {
                DrainSmallBody(ns, req);
                WriteJsonResponse(ns, 404, "Not Found", "{\"ok\":false,\"error\":\"Upload session expired or cancelled\"}", null);
                return false;
            }

            long contentLen = req.ContentLength;
            if (contentLen < 0 || offset + contentLen > sess.TotalBytes)
            {
                DrainSmallBody(ns, req);
                WriteJsonResponse(ns, 400, "Bad Request", "{\"ok\":false,\"error\":\"Chunk exceeds declared file size\"}", null);
                return false;
            }

            Interlocked.Increment(ref _activeTransferCount);
            SystemHelper.SetTransferSleepGuard(true);
            try
            {
                lock (sess.SyncRoot)
                {
                    using (FileStream fs = new FileStream(sess.TempPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read, 262144))
                    {
                        fs.Seek(offset, SeekOrigin.Begin);
                        long remaining = contentLen;

                        if (req.PrefetchedBody != null && req.PrefetchedBody.Length > 0)
                        {
                            int take = (int)Math.Min(req.PrefetchedBody.Length, remaining);
                            fs.Write(req.PrefetchedBody, 0, take);
                            remaining -= take;
                            Interlocked.Add(ref _totalBytesIn, take);
                            Interlocked.Add(ref _winBytesIn, take);
                        }

                        byte[] buf = new byte[131072];
                        while (remaining > 0)
                        {
                            if (sess.Cancelled || !_running) return false;
                            int toRead = (int)Math.Min(buf.Length, remaining);
                            int r = ns.Read(buf, 0, toRead);
                            if (r <= 0) return false;
                            fs.Write(buf, 0, r);
                            remaining -= r;
                            sess.ReceivedBytes = offset + (contentLen - remaining);
                            sess.LastChunkUtc = DateTime.UtcNow;
                            Interlocked.Add(ref _totalBytesIn, r);
                            Interlocked.Add(ref _winBytesIn, r);
                        }
                        fs.Flush();
                        sess.ReceivedBytes = offset + contentLen;
                    }
                }

                string json = string.Format(CultureInfo.InvariantCulture,
                    "{{\"ok\":true,\"received\":{0}}}", sess.ReceivedBytes);
                WriteJsonResponse(ns, 200, "OK", json, null);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                Interlocked.Decrement(ref _activeTransferCount);
            }
        }

        private bool HandleUploadFinish(NetworkStream ns, HttpReq req)
        {
            string uid;
            if (!req.Query.TryGetValue("uid", out uid))
            {
                WriteJsonResponse(ns, 400, "Bad Request", "{\"ok\":false,\"error\":\"Missing uid\"}", null);
                return true;
            }

            ActiveUploadSession sess = null;
            lock (_lock)
            {
                if (_uploads.TryGetValue(uid, out sess))
                    _uploads.Remove(uid);
            }

            if (sess == null || sess.Cancelled || !File.Exists(sess.TempPath))
            {
                WriteJsonResponse(ns, 404, "Not Found", "{\"ok\":false,\"error\":\"Session not found\"}", null);
                return true;
            }

            FileInfo partFi = new FileInfo(sess.TempPath);
            if (partFi.Length != sess.TotalBytes)
            {
                try { File.Delete(sess.TempPath); } catch { }
                NotifyChanged();
                WriteJsonResponse(ns, 400, "Bad Request", "{\"ok\":false,\"error\":\"Incomplete byte count\"}", null);
                return true;
            }

            string shaShort = "STREAM-OK";
            if (sess.TotalBytes <= 256L * 1024 * 1024)
            {
                try
                {
                    using (SHA256 sha = SHA256.Create())
                    using (FileStream fs = new FileStream(sess.TempPath, FileMode.Open, FileAccess.Read, FileShare.Read, 262144))
                    {
                        byte[] hash = sha.ComputeHash(fs);
                        shaShort = BitConverter.ToString(hash, 0, 6).Replace("-", "");
                    }
                }
                catch { }
            }

            string finalPath;
            lock (_lock)
            {
                finalPath = ResolveCollisionSafePath(_receiveDirectory, sess.FileName);
                try
                {
                    File.Move(sess.TempPath, finalPath);
                }
                catch
                {
                    finalPath = Path.Combine(_receiveDirectory, Guid.NewGuid().ToString("N").Substring(0, 6) + "_" + sess.FileName);
                    File.Move(sess.TempPath, finalPath);
                }
            }

            if (sess.LastModifiedMs > 946684800000L && sess.LastModifiedMs < 4102444800000L)
            {
                try
                {
                    DateTime dtUtc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(sess.LastModifiedMs);
                    File.SetLastWriteTimeUtc(finalPath, dtUtc);
                }
                catch { }
            }

            string finalFileName = Path.GetFileName(finalPath);
            string ext = (Path.GetExtension(finalFileName) ?? "").ToLowerInvariant();
            bool execWarn = ext == ".exe" || ext == ".bat" || ext == ".cmd" || ext == ".ps1" ||
                            ext == ".vbs" || ext == ".scr" || ext == ".msi" || ext == ".lnk";

            ReceivedItem rec = new ReceivedItem
            {
                Id = uid,
                SavedPath = finalPath,
                FileName = finalFileName,
                SizeBytes = sess.TotalBytes,
                SenderDevice = sess.SenderDevice,
                SenderIp = sess.SenderIp,
                Sha256Short = shaShort,
                CompletedAt = DateTime.Now,
                IsExecutableWarning = execWarn
            };

            lock (_lock)
            {
                _received.Insert(0, rec);
                if (_received.Count > 200) _received.RemoveAt(_received.Count - 1);
            }

            NotifyChanged();
            string resp = string.Format(CultureInfo.InvariantCulture,
                "{{\"ok\":true,\"savedAs\":\"{0}\",\"sha256\":\"{1}\"}}",
                EscapeJson(finalFileName), EscapeJson(shaShort));
            WriteJsonResponse(ns, 200, "OK", resp, null);
            return true;
        }

        public void CancelUploadSession(string uid)
        {
            ActiveUploadSession sess = null;
            lock (_lock)
            {
                if (_uploads.TryGetValue(uid, out sess))
                    _uploads.Remove(uid);
            }
            if (sess != null)
            {
                sess.Cancelled = true;
                try { if (File.Exists(sess.TempPath)) File.Delete(sess.TempPath); } catch { }
                NotifyChanged();
            }
        }

        // ── Security, Sanitization & Formatting Helpers ──

        public static string SanitizeFileName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName)) return "unnamed_file.bin";
            string s = rawName.Replace('\\', '/');
            int lastSlash = s.LastIndexOf('/');
            if (lastSlash >= 0) s = s.Substring(lastSlash + 1);

            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c < 32 || c == ':' || Array.IndexOf(invalid, c) >= 0)
                    sb.Append('_');
                else
                    sb.Append(c);
            }

            string clean = sb.ToString().Trim().TrimEnd('.', ' ');
            if (string.IsNullOrEmpty(clean) || clean == "." || clean == "..")
                clean = "unnamed_file.bin";

            string ext = Path.GetExtension(clean);
            string stem = Path.GetFileNameWithoutExtension(clean);
            if (string.IsNullOrEmpty(stem)) stem = "file";

            // Guard Windows reserved DOS device names (CON, PRN, AUX, NUL, COM1..9, LPT1..9)
            string upperStem = stem.ToUpperInvariant();
            if (upperStem == "CON" || upperStem == "PRN" || upperStem == "AUX" || upperStem == "NUL" ||
                (upperStem.Length == 4 && (upperStem.StartsWith("COM") || upperStem.StartsWith("LPT")) && char.IsDigit(upperStem[3])))
            {
                stem = "_" + stem;
            }

            if (stem.Length > 150)
            {
                stem = stem.Substring(0, 150);
                if (stem.Length > 0 && char.IsHighSurrogate(stem[stem.Length - 1]))
                    stem = stem.Substring(0, stem.Length - 1);
            }
            if (ext.Length > 24)
            {
                ext = ext.Substring(0, 24);
                if (ext.Length > 0 && char.IsHighSurrogate(ext[ext.Length - 1]))
                    ext = ext.Substring(0, ext.Length - 1);
            }
            return stem + ext;
        }

        private static string ResolveCollisionSafePath(string dir, string safeName)
        {
            string candidate = Path.Combine(dir, safeName);
            if (!File.Exists(candidate)) return candidate;

            string ext = Path.GetExtension(safeName);
            string stem = Path.GetFileNameWithoutExtension(safeName);
            for (int n = 1; n < 10000; n++)
            {
                string next = Path.Combine(dir, string.Format("{0} ({1}){2}", stem, n, ext));
                if (!File.Exists(next)) return next;
            }
            return Path.Combine(dir, Guid.NewGuid().ToString("N").Substring(0, 8) + "_" + safeName);
        }

        private bool IsRequestAuthorized(HttpReq req)
        {
            string expectedCookie;
            string expectedTok;
            bool needAuth;
            lock (_lock)
            {
                needAuth = _requirePinOrQr;
                expectedCookie = _sessionCookieVal;
                expectedTok = _urlToken;
            }
            if (!needAuth) return true;

            string qTok;
            if (req.Query.TryGetValue("token", out qTok) && ConstantTimeEquals(qTok, expectedTok))
                return true;

            string cookieHdr;
            if (req.Headers.TryGetValue("Cookie", out cookieHdr) && !string.IsNullOrEmpty(cookieHdr))
            {
                string[] pairs = cookieHdr.Split(';');
                for (int i = 0; i < pairs.Length; i++)
                {
                    string p = pairs[i].Trim();
                    if (p.StartsWith("db_auth=", StringComparison.Ordinal))
                    {
                        string val = p.Substring(8).Trim();
                        if (ConstantTimeEquals(val, expectedCookie)) return true;
                    }
                }
            }
            return false;
        }

        private bool IsPinRateLimited(string ip)
        {
            lock (_lock)
            {
                List<DateTime> list;
                if (!_failedPins.TryGetValue(ip, out list)) return false;
                DateTime cutoff = DateTime.UtcNow.AddSeconds(-60);
                list.RemoveAll(delegate(DateTime t) { return t < cutoff; });
                return list.Count >= 5;
            }
        }

        private void RecordPinFailure(string ip)
        {
            lock (_lock)
            {
                List<DateTime> list;
                if (!_failedPins.TryGetValue(ip, out list))
                {
                    list = new List<DateTime>();
                    _failedPins[ip] = list;
                }
                list.Add(DateTime.UtcNow);
            }
        }

        private void ClearPinFailures(string ip)
        {
            lock (_lock) _failedPins.Remove(ip);
        }

        private void RegisterPeer(string ip, string device)
        {
            bool isNew = false;
            lock (_lock)
            {
                ConnectedPeer p;
                if (!_peers.TryGetValue(ip, out p))
                {
                    p = new ConnectedPeer { Ip = ip, DeviceName = device, LastSeenUtc = DateTime.UtcNow };
                    _peers[ip] = p;
                    isNew = true;
                }
                else
                {
                    p.DeviceName = device;
                    p.LastSeenUtc = DateTime.UtcNow;
                }
            }
            if (isNew) NotifyChanged();
        }

        private string BuildMobileStateJson()
        {
            StringBuilder sb = new StringBuilder(2048);
            lock (_lock)
            {
                sb.Append("{\"ok\":true,\"pcName\":\"").Append(EscapeJson(_machineLabel)).Append("\",");
                sb.Append("\"chunkSize\":").Append(RecommendedChunkBytes.ToString(CultureInfo.InvariantCulture)).Append(",");
                sb.Append("\"shared\":[");
                for (int i = 0; i < _shared.Count; i++)
                {
                    SharedItem s = _shared[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"id\":\"").Append(EscapeJson(s.Id)).Append("\",");
                    sb.Append("\"name\":\"").Append(EscapeJson(s.DisplayName)).Append("\",");
                    sb.Append("\"isFolder\":").Append(s.IsFolder ? "true" : "false").Append(",");
                    sb.Append("\"size\":").Append(s.SizeBytes.ToString(CultureInfo.InvariantCulture)).Append(",");
                    sb.Append("\"files\":").Append(s.FileCount.ToString(CultureInfo.InvariantCulture)).Append(",");
                    sb.Append("\"mime\":\"").Append(EscapeJson(s.MimeType)).Append("\"}");
                }
                sb.Append("],\"notes\":[");
                for (int i = 0; i < _notes.Count && i < 20; i++)
                {
                    ClipboardNote n = _notes[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"id\":\"").Append(EscapeJson(n.Id)).Append("\",");
                    sb.Append("\"dir\":\"").Append(EscapeJson(n.Direction)).Append("\",");
                    sb.Append("\"sender\":\"").Append(EscapeJson(n.Sender)).Append("\",");
                    sb.Append("\"time\":\"").Append(n.CreatedAt.ToString("HH:mm:ss")).Append("\",");
                    sb.Append("\"text\":\"").Append(EscapeJson(n.Text)).Append("\"}");
                }
                sb.Append("]}");
            }
            return sb.ToString();
        }

        private static bool ConstantTimeEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
                diff |= a[i] ^ b[i];
            return diff == 0;
        }

        private static string BuildContentDisposition(bool inline, string fileName)
        {
            StringBuilder asciiFallback = new StringBuilder(fileName.Length);
            for (int i = 0; i < fileName.Length; i++)
            {
                char c = fileName[i];
                if (c >= 32 && c <= 126 && c != '"' && c != '\\' && c != ';')
                    asciiFallback.Append(c);
                else
                    asciiFallback.Append('_');
            }
            string encodedUtf8 = Uri.EscapeDataString(fileName);
            return string.Format("{0}; filename=\"{1}\"; filename*=UTF-8''{2}",
                inline ? "inline" : "attachment", asciiFallback.ToString(), encodedUtf8);
        }

        private static void DrainSmallBody(NetworkStream ns, HttpReq req)
        {
            long rem = req.ContentLength - (req.PrefetchedBody != null ? req.PrefetchedBody.Length : 0);
            if (rem <= 0 || rem > 1048576) return;
            byte[] buf = new byte[8192];
            while (rem > 0)
            {
                int r = ns.Read(buf, 0, (int)Math.Min(buf.Length, rem));
                if (r <= 0) break;
                rem -= r;
            }
        }

        private static string ReadSmallUtf8Body(NetworkStream ns, HttpReq req, int maxBytes)
        {
            int totalLen = (int)Math.Min(req.ContentLength, maxBytes);
            if (totalLen <= 0) return "";

            byte[] data = new byte[totalLen];
            int copied = 0;
            if (req.PrefetchedBody != null && req.PrefetchedBody.Length > 0)
            {
                copied = Math.Min(req.PrefetchedBody.Length, totalLen);
                Buffer.BlockCopy(req.PrefetchedBody, 0, data, 0, copied);
            }

            while (copied < totalLen)
            {
                int r = ns.Read(data, copied, totalLen - copied);
                if (r <= 0) break;
                copied += r;
            }
            return Encoding.UTF8.GetString(data, 0, copied);
        }

        private static void WriteRedirect(NetworkStream ns, string location, string extraHeaders)
        {
            string hdr = "HTTP/1.1 302 Found\r\nLocation: " + location + "\r\nContent-Length: 0\r\n" +
                         (extraHeaders ?? "") + "Connection: keep-alive\r\n\r\n";
            byte[] b = Encoding.ASCII.GetBytes(hdr);
            ns.Write(b, 0, b.Length);
            ns.Flush();
        }

        private static void WriteJsonResponse(NetworkStream ns, int code, string reason, string json, string extraHeaders)
        {
            byte[] body = Encoding.UTF8.GetBytes(json ?? "{}");
            WriteBytesResponse(ns, code, reason, "application/json; charset=utf-8", body, extraHeaders);
        }

        private static void WriteBytesResponse(NetworkStream ns, int code, string reason, string contentType, byte[] body, string extraHeaders)
        {
            string hdr = string.Format(CultureInfo.InvariantCulture,
                "HTTP/1.1 {0} {1}\r\nContent-Type: {2}\r\nContent-Length: {3}\r\n{4}Connection: keep-alive\r\n\r\n",
                code, reason, contentType, body.Length, extraHeaders ?? "");
            byte[] hb = Encoding.ASCII.GetBytes(hdr);
            ns.Write(hb, 0, hb.Length);
            if (body.Length > 0) ns.Write(body, 0, body.Length);
            ns.Flush();
        }

        private static void ParseQueryString(string qs, Dictionary<string, string> target)
        {
            string[] pairs = qs.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                if (string.IsNullOrEmpty(pairs[i])) continue;
                int eq = pairs[i].IndexOf('=');
                if (eq > 0)
                {
                    string k = SafeUnescape(pairs[i].Substring(0, eq));
                    string v = SafeUnescape(pairs[i].Substring(eq + 1));
                    target[k] = v;
                }
            }
        }

        private static string SafeUnescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            try { return Uri.UnescapeDataString(s.Replace('+', ' ')); }
            catch { return s; }
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", (int)c);
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        public static Dictionary<string, string> ParseFlatJsonObject(string json)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(json)) return map;

            int i = 0;
            int n = json.Length;
            while (i < n && json[i] != '{') i++;
            if (i >= n) return map;
            i++; // skip '{'

            while (i < n)
            {
                while (i < n && (char.IsWhiteSpace(json[i]) || json[i] == ',')) i++;
                if (i >= n || json[i] == '}') break;

                if (json[i] != '"') break;
                string key = ReadJsonStringToken(json, ref i);
                while (i < n && char.IsWhiteSpace(json[i])) i++;
                if (i >= n || json[i] != ':') break;
                i++; // skip ':'
                while (i < n && char.IsWhiteSpace(json[i])) i++;
                if (i >= n) break;

                if (json[i] == '"')
                {
                    map[key] = ReadJsonStringToken(json, ref i);
                }
                else
                {
                    int start = i;
                    int depth = 0;
                    while (i < n)
                    {
                        char c = json[i];
                        if (c == '"') { ReadJsonStringToken(json, ref i); continue; }
                        if (c == '{' || c == '[') depth++;
                        else if (c == '}' || c == ']')
                        {
                            if (depth == 0) break;
                            depth--;
                        }
                        else if (c == ',' && depth == 0) break;
                        i++;
                    }
                    map[key] = json.Substring(start, i - start).Trim();
                }
            }
            return map;
        }

        private static string ReadJsonStringToken(string json, ref int i)
        {
            int n = json.Length;
            if (i >= n || json[i] != '"') return "";
            i++; // skip opening quote
            StringBuilder sb = new StringBuilder();
            while (i < n)
            {
                char c = json[i++];
                if (c == '"') break;
                if (c == '\\' && i < n)
                {
                    char esc = json[i++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 <= n)
                            {
                                int code;
                                if (int.TryParse(json.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                {
                                    sb.Append((char)code);
                                    i += 4;
                                }
                            }
                            break;
                        default: sb.Append(esc); break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static string ExtractJsonStringField(string json, string key)
        {
            Dictionary<string, string> map = ParseFlatJsonObject(json);
            string val;
            return map.TryGetValue(key, out val) ? (val ?? "") : "";
        }

        private static long ExtractJsonLongField(string json, string key, long fallback)
        {
            Dictionary<string, string> map = ParseFlatJsonObject(json);
            string raw;
            if (!map.TryGetValue(key, out raw) || string.IsNullOrEmpty(raw)) return fallback;
            long val;
            if (long.TryParse(raw.Trim('"'), NumberStyles.Integer, CultureInfo.InvariantCulture, out val))
                return val;
            return fallback;
        }

        private static string IdentifyDeviceFromUserAgent(string ua)
        {
            if (string.IsNullOrEmpty(ua)) return "LAN Browser";
            if (ua.IndexOf("iPhone", StringComparison.OrdinalIgnoreCase) >= 0) return "iPhone";
            if (ua.IndexOf("iPad", StringComparison.OrdinalIgnoreCase) >= 0) return "iPad";
            if (ua.IndexOf("Android", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (ua.IndexOf("Xiaomi", StringComparison.OrdinalIgnoreCase) >= 0 || ua.IndexOf("Mi ", StringComparison.OrdinalIgnoreCase) >= 0) return "Xiaomi / Android";
                if (ua.IndexOf("Samsung", StringComparison.OrdinalIgnoreCase) >= 0 || ua.IndexOf("SM-", StringComparison.OrdinalIgnoreCase) >= 0) return "Galaxy / Android";
                if (ua.IndexOf("Huawei", StringComparison.OrdinalIgnoreCase) >= 0 || ua.IndexOf("Harmony", StringComparison.OrdinalIgnoreCase) >= 0) return "Huawei / HarmonyOS";
                return "Android Phone";
            }
            if (ua.IndexOf("Macintosh", StringComparison.OrdinalIgnoreCase) >= 0) return "Mac";
            if (ua.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) >= 0) return "Windows PC";
            if (ua.IndexOf("Linux", StringComparison.OrdinalIgnoreCase) >= 0) return "Linux";
            return "Browser";
        }

        private static void ComputeDirectoryStatsSafe(string dir, ref long bytes, ref int count)
        {
            try
            {
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    try { bytes += new FileInfo(files[i]).Length; count++; } catch { }
                }
                string[] sub = Directory.GetDirectories(dir);
                for (int i = 0; i < sub.Length; i++)
                {
                    DirectoryInfo di = new DirectoryInfo(sub[i]);
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    ComputeDirectoryStatsSafe(sub[i], ref bytes, ref count);
                }
            }
            catch { }
        }

        private static string GuessMimeType(string name)
        {
            string ext = (Path.GetExtension(name) ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".png": return "image/png";
                case ".gif": return "image/gif";
                case ".webp": return "image/webp";
                case ".svg": return "image/svg+xml";
                case ".heic": return "image/heic";
                case ".mp4":
                case ".m4v": return "video/mp4";
                case ".mov": return "video/quicktime";
                case ".webm": return "video/webm";
                case ".mp3": return "audio/mpeg";
                case ".wav": return "audio/wav";
                case ".m4a": return "audio/mp4";
                case ".pdf": return "application/pdf";
                case ".txt":
                case ".log":
                case ".md":
                case ".csv": return "text/plain; charset=utf-8";
                case ".json": return "application/json; charset=utf-8";
                case ".zip": return "application/zip";
                default: return "application/octet-stream";
            }
        }

        private void NotifyChanged()
        {
            Action h = StateChanged;
            if (h != null)
            {
                try { h(); } catch { }
            }
        }
    }
}
