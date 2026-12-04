using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DropBeam
{
    internal sealed class LocalSendPeer
    {
        public string Fingerprint;
        public string Alias;
        public string Version;
        public string DeviceModel;
        public string DeviceType;
        public string Ip;
        public int Port;
        public string Protocol; // "https" or "http"
        public DateTime LastSeenUtc;
    }

    internal sealed class PrependByteStream : Stream
    {
        private readonly Stream _inner;
        private byte _first;
        private bool _consumed;

        public PrependByteStream(Stream inner, byte firstByte)
        {
            _inner = inner;
            _first = firstByte;
            _consumed = false;
        }

        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count <= 0) return 0;
            if (!_consumed)
            {
                buffer[offset] = _first;
                _consumed = true;
                if (count == 1) return 1;
                int extra = _inner.Read(buffer, offset + 1, count - 1);
                return extra > 0 ? 1 + extra : 1;
            }
            return _inner.Read(buffer, offset, count);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            _inner.Write(buffer, offset, count);
        }

        public override void Flush() { _inner.Flush(); }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
    }

    /// <summary>
    /// Full Bidirectional LocalSend Protocol v2.1 Engine:
    /// - UDP Multicast 224.0.0.167:53317 announcement &amp; peer discovery + /24 subnet fallback scan
    /// - Ephemeral RSA-2048 SHA-256 self-signed X.509 TLS + Dual HTTPS/HTTP auto-sensing listener on port 53317
    /// - Inbound multi-file &amp; text receiver (supports both Content-Length and Transfer-Encoding: chunked)
    /// - Outbound multi-file &amp; text sender to any LocalSend device on iOS, Android, macOS, Linux, or Windows
    /// </summary>
    internal sealed class LocalSendEngine : IDisposable
    {
        public const string MulticastGroupIp = "224.0.0.167";
        public const int DefaultPort = 53317;

        private readonly DropBeamServer _core;
        private readonly object _lock = new object();
        private readonly Dictionary<string, LocalSendPeer> _peers = new Dictionary<string, LocalSendPeer>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, LsUploadSession> _sessions = new Dictionary<string, LsUploadSession>(StringComparer.Ordinal);

        private X509Certificate2 _tlsCert;
        private string _fingerprint;
        private string _alias;
        private TcpListener _tcpListener;
        private Socket _udpListener;
        private int _boundTcpPort = DefaultPort;
        private volatile bool _running;
        private volatile bool _scanningSubnet;
        private string _statusMessage = "";

        public event Action PeersChanged;

        private sealed class LsPendingFile
        {
            public string FileId;
            public string SafeFileName;
            public long ExpectedSize;
            public string FileType;
            public string ExpectedSha256;
            public string Token;
            public string TempPath;
            public bool Completed;
        }

        private sealed class LsUploadSession
        {
            public string SessionId;
            public string SenderAlias;
            public string SenderModel;
            public string SenderIp;
            public DateTime CreatedUtc;
            public readonly Dictionary<string, LsPendingFile> Files = new Dictionary<string, LsPendingFile>(StringComparer.Ordinal);
        }

        public LocalSendEngine(DropBeamServer core, string customAlias = null)
        {
            _core = core;
            _alias = !string.IsNullOrWhiteSpace(customAlias) ? customAlias : ("DropBeam (" + Environment.MachineName + ")");
            InitEphemeralTlsCertificate();
        }

        public bool IsRunning { get { return _running; } }
        public int Port { get { return _boundTcpPort; } }
        public string Alias { get { return _alias; } set { if (!string.IsNullOrWhiteSpace(value)) _alias = value; } }
        public string Fingerprint { get { return _fingerprint; } }
        public bool IsScanningSubnet { get { return _scanningSubnet; } }
        public string StatusMessage { get { lock (_lock) return _statusMessage; } }

        private void InitEphemeralTlsCertificate()
        {
            try
            {
                using (RSA rsa = RSA.Create(2048))
                {
                    CertificateRequest req = new CertificateRequest("CN=DropBeam LocalSend", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                    using (X509Certificate2 rawCert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5)))
                    {
                        byte[] pfx = rawCert.Export(X509ContentType.Pfx);
                        _tlsCert = new X509Certificate2(pfx, "", X509KeyStorageFlags.Exportable);
                        using (SHA256 sha = SHA256.Create())
                        {
                            _fingerprint = BitConverter.ToString(sha.ComputeHash(_tlsCert.RawData)).Replace("-", "").ToLowerInvariant();
                        }
                    }
                }
            }
            catch
            {
                // Fallback random fingerprint if OS crypto policy restricts cert generation (operates in HTTP mode)
                _tlsCert = null;
                _fingerprint = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            }
        }

        public void SeedDemoPeers()
        {
            lock (_lock)
            {
                _alias = "DropBeam (RODVAY-PC)";
                _peers["192.168.50.18:53317"] = new LocalSendPeer
                {
                    Alias = "Apple iPhone 16 Pro",
                    DeviceModel = "iPhone",
                    DeviceType = "mobile",
                    Ip = "192.168.50.18",
                    Port = 53317,
                    Protocol = "https",
                    Version = "2.1",
                    Fingerprint = "a8f4c2019b77e3d1",
                    LastSeenUtc = DateTime.UtcNow
                };
                _peers["192.168.50.24:53317"] = new LocalSendPeer
                {
                    Alias = "MacBook Air M3",
                    DeviceModel = "macOS",
                    DeviceType = "desktop",
                    Ip = "192.168.50.24",
                    Port = 53317,
                    Protocol = "https",
                    Version = "2.1",
                    Fingerprint = "c491e0827d55a110",
                    LastSeenUtc = DateTime.UtcNow
                };
            }
        }

        public List<LocalSendPeer> GetPeersSnapshot()
        {
            lock (_lock)
            {
                List<LocalSendPeer> res = new List<LocalSendPeer>();
                DateTime cutoff = DateTime.UtcNow.AddMinutes(-8);
                foreach (LocalSendPeer p in _peers.Values)
                {
                    if (p.LastSeenUtc >= cutoff)
                        res.Add(p);
                }
                res.Sort(delegate(LocalSendPeer a, LocalSendPeer b)
                {
                    return string.Compare(a.Alias, b.Alias, StringComparison.OrdinalIgnoreCase);
                });
                return res;
            }
        }

        public void Start(int preferredPort = DefaultPort)
        {
            if (_running) return;

            int[] ports = new int[9];
            ports[0] = preferredPort > 0 ? preferredPort : DefaultPort;
            for (int i = 1; i < 8; i++) ports[i] = DefaultPort + i;
            ports[8] = 0;

            for (int i = 0; i < ports.Length; i++)
            {
                try
                {
                    TcpListener l;
                    try
                    {
                        l = new TcpListener(IPAddress.IPv6Any, ports[i]);
                        l.Server.DualMode = true;
                    }
                    catch
                    {
                        l = new TcpListener(IPAddress.Any, ports[i]);
                    }
                    l.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, false);
                    l.Start(64);
                    _tcpListener = l;
                    _boundTcpPort = ((IPEndPoint)l.LocalEndpoint).Port;
                    _running = true;
                    break;
                }
                catch { }
            }

            if (!_running) return;

            Thread tcpThread = new Thread(TcpAcceptLoop) { IsBackground = true, Name = "DropBeamLocalSendTcp" };
            tcpThread.Start();

            StartUdpMulticastListener();

            Thread beaconThread = new Thread(PeriodicMulticastLoop) { IsBackground = true, Name = "DropBeamLocalSendBeacon" };
            beaconThread.Start();
        }

        public void Stop()
        {
            _running = false;
            TcpListener tl = _tcpListener;
            _tcpListener = null;
            if (tl != null) { try { tl.Stop(); } catch { } }

            Socket ul = _udpListener;
            _udpListener = null;
            if (ul != null) { try { ul.Close(); } catch { } }

            List<LsUploadSession> active;
            lock (_lock)
            {
                active = new List<LsUploadSession>(_sessions.Values);
                _sessions.Clear();
            }
            for (int i = 0; i < active.Count; i++)
            {
                foreach (LsPendingFile pf in active[i].Files.Values)
                {
                    if (!pf.Completed && !string.IsNullOrEmpty(pf.TempPath))
                    {
                        try { if (File.Exists(pf.TempPath)) File.Delete(pf.TempPath); } catch { }
                    }
                }
            }
        }

        public void Dispose()
        {
            Stop();
            if (_tlsCert != null)
            {
                try { _tlsCert.Dispose(); } catch { }
                _tlsCert = null;
            }
        }

        // ── UDP Multicast Discovery (224.0.0.167:53317) + /24 Subnet Scan ──

        private void StartUdpMulticastListener()
        {
            try
            {
                Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                s.ExclusiveAddressUse = false;
                s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                s.Bind(new IPEndPoint(IPAddress.Any, DefaultPort));

                IPAddress mcastAddr = IPAddress.Parse(MulticastGroupIp);
                List<LanCandidate> nics = NetworkDiscovery.DiscoverAdapters(false);
                bool joinedAny = false;
                for (int i = 0; i < nics.Count; i++)
                {
                    IPAddress localIp;
                    if (IPAddress.TryParse(nics[i].IpAddress, out localIp) && localIp.AddressFamily == AddressFamily.InterNetwork)
                    {
                        try
                        {
                            s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(mcastAddr, localIp));
                            joinedAny = true;
                        }
                        catch { }
                    }
                }
                if (!joinedAny)
                {
                    try { s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(mcastAddr)); }
                    catch { }
                }

                _udpListener = s;
                Thread udpThread = new Thread(UdpReceiveLoop) { IsBackground = true, Name = "DropBeamLocalSendUdp" };
                udpThread.Start();
            }
            catch { }
        }

        private void PeriodicMulticastLoop()
        {
            SendMulticastAnnouncement(true);
            int ticks = 0;
            while (_running)
            {
                Thread.Sleep(1000);
                ticks++;
                if (ticks >= 15)
                {
                    ticks = 0;
                    SendMulticastAnnouncement(true);
                }
            }
        }

        public void SendMulticastAnnouncement(bool requestReply)
        {
            if (!_running) return;
            string payload = BuildSelfDeviceJson(requestReply);
            byte[] data = Encoding.UTF8.GetBytes(payload);
            IPEndPoint dest = new IPEndPoint(IPAddress.Parse(MulticastGroupIp), DefaultPort);

            List<LanCandidate> nics = NetworkDiscovery.DiscoverAdapters(false);
            for (int i = 0; i < nics.Count; i++)
            {
                IPAddress localIp;
                if (!IPAddress.TryParse(nics[i].IpAddress, out localIp) || localIp.AddressFamily != AddressFamily.InterNetwork)
                    continue;

                try
                {
                    using (Socket tx = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                    {
                        tx.ExclusiveAddressUse = false;
                        tx.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                        tx.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2);
                        tx.Bind(new IPEndPoint(localIp, 0));
                        tx.SendTo(data, dest);
                    }
                }
                catch { }
            }
        }

        public void TriggerDiscoveryScanAsync(string subnetSampleIp)
        {
            SendMulticastAnnouncement(true);
            if (_scanningSubnet) return;
            _scanningSubnet = true;
            SetStatus("Scanning LAN for LocalSend peers...");
            NotifyPeersChanged();

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    IPAddress baseIp;
                    if (IPAddress.TryParse(subnetSampleIp ?? "", out baseIp) && baseIp.AddressFamily == AddressFamily.InterNetwork)
                    {
                        byte[] b = baseIp.GetAddressBytes();
                        if (b[0] != 127)
                        {
                            string prefix = string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}.", b[0], b[1], b[2]);
                            int selfHost = b[3];
                            // Scan /24 in fast 48-host batches with 300ms TCP connect probe on port 53317
                            for (int batchStart = 1; batchStart <= 254 && _running; batchStart += 48)
                            {
                                int batchEnd = Math.Min(254, batchStart + 47);
                                int pending = batchEnd - batchStart + 1;
                                using (ManualResetEvent done = new ManualResetEvent(false))
                                {
                                    for (int h = batchStart; h <= batchEnd; h++)
                                    {
                                        int hostNum = h;
                                        ThreadPool.QueueUserWorkItem(delegate
                                        {
                                            try
                                            {
                                                if (hostNum != selfHost)
                                                {
                                                    string targetIp = prefix + hostNum.ToString(CultureInfo.InvariantCulture);
                                                    if (QuickTcpProbe(targetIp, DefaultPort, 280))
                                                        ProbeAndRegisterHttpPeer(targetIp, DefaultPort);
                                                }
                                            }
                                            catch { }
                                            finally
                                            {
                                                if (Interlocked.Decrement(ref pending) == 0)
                                                {
                                                    try { done.Set(); } catch { }
                                                }
                                            }
                                        });
                                    }
                                    done.WaitOne(1500);
                                }
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    _scanningSubnet = false;
                    SetStatus("");
                    NotifyPeersChanged();
                }
            });
        }

        private static bool QuickTcpProbe(string ip, int port, int timeoutMs)
        {
            try
            {
                using (Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                {
                    IAsyncResult ar = s.BeginConnect(ip, port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    if (!ok) return false;
                    s.EndConnect(ar);
                    return true;
                }
            }
            catch { return false; }
        }

        private void UdpReceiveLoop()
        {
            byte[] buf = new byte[8192];
            while (_running)
            {
                try
                {
                    Socket s = _udpListener;
                    if (s == null) break;
                    EndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);
                    int len = s.ReceiveFrom(buf, ref remoteEp);
                    if (len <= 0) continue;

                    IPEndPoint ipEp = remoteEp as IPEndPoint;
                    if (ipEp == null) continue;
                    string senderIp = ipEp.Address.ToString();
                    string json = Encoding.UTF8.GetString(buf, 0, len);
                    HandleIncomingDiscoveryPacket(json, senderIp);
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private void HandleIncomingDiscoveryPacket(string json, string senderIp)
        {
            try
            {
                JavaScriptSerializer jss = new JavaScriptSerializer();
                Dictionary<string, object> obj = jss.DeserializeObject(json) as Dictionary<string, object>;
                if (obj == null) return;

                string fp = GetStr(obj, "fingerprint");
                if (string.IsNullOrEmpty(fp) || string.Equals(fp, _fingerprint, StringComparison.OrdinalIgnoreCase))
                    return; // Ignore our own broadcast!

                LocalSendPeer peer = ParsePeerFromDict(obj, senderIp);
                UpsertPeer(peer);

                bool wantsReply = GetBool(obj, "announce") || GetBool(obj, "announcement");
                if (wantsReply)
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        SendRegisterHttpCall(peer);
                        SendUnicastUdpReply(peer.Ip);
                    });
                }
            }
            catch { }
        }

        private void SendUnicastUdpReply(string targetIp)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(BuildSelfDeviceJson(false));
                using (UdpClient u = new UdpClient())
                {
                    u.Send(bytes, bytes.Length, targetIp, DefaultPort);
                }
            }
            catch { }
        }

        private void ProbeAndRegisterHttpPeer(string ip, int port)
        {
            ProbeManualPeer(ip, port);
        }

        public bool ProbeManualPeer(string ip, int port)
        {
            // Try HTTPS first (LocalSend default), then HTTP fallback
            LocalSendPeer p = SendRegisterRequestToEndpoint("https", ip, port);
            if (p == null) p = SendRegisterRequestToEndpoint("http", ip, port);
            if (p != null && !string.Equals(p.Fingerprint, _fingerprint, StringComparison.OrdinalIgnoreCase))
            {
                UpsertPeer(p);
                return true;
            }
            return false;
        }

        private void SendRegisterHttpCall(LocalSendPeer peer)
        {
            LocalSendPeer updated = SendRegisterRequestToEndpoint(peer.Protocol ?? "https", peer.Ip, peer.Port);
            if (updated != null && !string.Equals(updated.Fingerprint, _fingerprint, StringComparison.OrdinalIgnoreCase))
                UpsertPeer(updated);
        }

        private LocalSendPeer SendRegisterRequestToEndpoint(string proto, string ip, int port)
        {
            try
            {
                string body = BuildSelfDeviceJson(false);
                int status;
                string resp = SendRawLocalSendHttp(proto, ip, port, "POST", "/api/localsend/v2/register", body, 2200, out status);
                if (status == 200 && !string.IsNullOrEmpty(resp))
                {
                    JavaScriptSerializer jss = new JavaScriptSerializer();
                    Dictionary<string, object> obj = jss.DeserializeObject(resp) as Dictionary<string, object>;
                    if (obj != null)
                    {
                        LocalSendPeer p = ParsePeerFromDict(obj, ip);
                        p.Port = port;
                        p.Protocol = proto;
                        return p;
                    }
                }
            }
            catch { }
            return null;
        }

        // ── Dual HTTPS / HTTP TCP Server (Port 53317) ──

        private void TcpAcceptLoop()
        {
            while (_running)
            {
                TcpClient client = null;
                try
                {
                    TcpListener l = _tcpListener;
                    if (l == null) break;
                    client = l.AcceptTcpClient();
                    client.NoDelay = true;
                    client.ReceiveBufferSize = 262144;
                    client.SendBufferSize = 262144;
                    client.ReceiveTimeout = 60000;
                    client.SendTimeout = 60000;
                    ThreadPool.QueueUserWorkItem(HandleTcpClient, client);
                }
                catch
                {
                    if (client != null) { try { client.Close(); } catch { } }
                    if (!_running) break;
                }
            }
        }

        private void HandleTcpClient(object state)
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
                        IPAddress a = ep.Address.IsIPv4MappedToIPv6 ? ep.Address.MapToIPv4() : ep.Address;
                        clientIp = a.ToString();
                        int pct = clientIp.IndexOf('%');
                        if (pct > 0) clientIp = clientIp.Substring(0, pct);
                    }
                }
                catch { }

                using (NetworkStream rawNs = client.GetStream())
                {
                    int firstByte = rawNs.ReadByte();
                    if (firstByte < 0) return;

                    PrependByteStream prepended = new PrependByteStream(rawNs, (byte)firstByte);
                    Stream ioStream = prepended;
                    SslStream ssl = null;

                    if (firstByte == 0x16 && _tlsCert != null)
                    {
                        ssl = new SslStream(prepended, false);
                        ssl.AuthenticateAsServer(_tlsCert, false, SslProtocols.Tls12, false);
                        ioStream = ssl;
                    }

                    try
                    {
                        while (_running)
                        {
                            LsHttpReq req = ReadHttpHeader(ioStream, clientIp);
                            if (req == null) break;
                            bool keepAlive = DispatchLocalSendRequest(ioStream, req);
                            if (!keepAlive) break;
                        }
                    }
                    finally
                    {
                        if (ssl != null) { try { ssl.Dispose(); } catch { } }
                    }
                }
            }
            catch { }
            finally
            {
                try { client.Close(); } catch { }
            }
        }

        private sealed class LsHttpReq
        {
            public string Method;
            public string Path;
            public Dictionary<string, string> Query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public long ContentLength = -1;
            public bool IsChunked;
            public string ClientIp;
            public byte[] Prefetched;
        }

        private static LsHttpReq ReadHttpHeader(Stream s, string clientIp)
        {
            byte[] buf = new byte[16384];
            int total = 0;
            int hdrEnd = -1;
            while (total < buf.Length)
            {
                int r;
                try { r = s.Read(buf, total, buf.Length - total); }
                catch { return null; }
                if (r <= 0) return null;
                total += r;

                for (int i = Math.Max(0, total - r - 3); i <= total - 4; i++)
                {
                    if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10)
                    {
                        hdrEnd = i + 4;
                        break;
                    }
                }
                if (hdrEnd >= 0) break;
            }
            if (hdrEnd < 0) return null;

            string text = Encoding.UTF8.GetString(buf, 0, hdrEnd - 4);
            string[] lines = text.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0 || string.IsNullOrWhiteSpace(lines[0])) return null;
            string[] parts = lines[0].Split(' ');
            if (parts.Length < 2) return null;

            LsHttpReq req = new LsHttpReq();
            req.Method = parts[0].Trim().ToUpperInvariant();
            req.ClientIp = clientIp;
            string rawUrl = parts[1].Trim();
            int q = rawUrl.IndexOf('?');
            if (q >= 0)
            {
                req.Path = Uri.UnescapeDataString(rawUrl.Substring(0, q));
                string[] kvs = rawUrl.Substring(q + 1).Split('&');
                for (int i = 0; i < kvs.Length; i++)
                {
                    int eq = kvs[i].IndexOf('=');
                    if (eq > 0)
                        req.Query[Uri.UnescapeDataString(kvs[i].Substring(0, eq))] = Uri.UnescapeDataString(kvs[i].Substring(eq + 1));
                }
            }
            else
            {
                req.Path = Uri.UnescapeDataString(rawUrl);
            }

            for (int i = 1; i < lines.Length; i++)
            {
                int c = lines[i].IndexOf(':');
                if (c > 0)
                    req.Headers[lines[i].Substring(0, c).Trim()] = lines[i].Substring(c + 1).Trim();
            }

            string cl;
            if (req.Headers.TryGetValue("Content-Length", out cl))
            {
                long parsed;
                if (long.TryParse(cl, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) && parsed >= 0)
                    req.ContentLength = parsed;
            }
            string te;
            if (req.Headers.TryGetValue("Transfer-Encoding", out te) && te.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
                req.IsChunked = true;

            int rem = total - hdrEnd;
            req.Prefetched = new byte[rem];
            if (rem > 0) Buffer.BlockCopy(buf, hdrEnd, req.Prefetched, 0, rem);
            return req;
        }

        private bool DispatchLocalSendRequest(Stream s, LsHttpReq req)
        {
            string p = req.Path.ToLowerInvariant();

            // 1. GET /api/localsend/v2/info (or v1/info)
            if (req.Method == "GET" && (p == "/api/localsend/v2/info" || p == "/api/localsend/v1/info"))
            {
                WriteJson(s, 200, "OK", BuildSelfDeviceJson(false));
                return true;
            }

            // 2. POST /api/localsend/v2/register (or v1/register)
            if (req.Method == "POST" && (p == "/api/localsend/v2/register" || p == "/api/localsend/v1/register"))
            {
                string body = ReadUtf8Body(s, req, 32768);
                try
                {
                    JavaScriptSerializer jss = new JavaScriptSerializer();
                    Dictionary<string, object> obj = jss.DeserializeObject(body) as Dictionary<string, object>;
                    if (obj != null)
                    {
                        string fp = GetStr(obj, "fingerprint");
                        if (!string.IsNullOrEmpty(fp) && !string.Equals(fp, _fingerprint, StringComparison.OrdinalIgnoreCase))
                            UpsertPeer(ParsePeerFromDict(obj, req.ClientIp));
                    }
                }
                catch { }
                WriteJson(s, 200, "OK", BuildSelfDeviceJson(false));
                return true;
            }

            // 3. POST /api/localsend/v2/prepare-upload
            if (req.Method == "POST" && (p == "/api/localsend/v2/prepare-upload" || p == "/api/localsend/v1/prepare-upload"))
            {
                string body = ReadUtf8Body(s, req, 2 * 1024 * 1024);
                return HandlePrepareUpload(s, req, body);
            }

            // 4. POST /api/localsend/v2/upload
            if (req.Method == "POST" && (p == "/api/localsend/v2/upload" || p == "/api/localsend/v1/upload"))
            {
                return HandleBinaryUpload(s, req);
            }

            // 5. POST /api/localsend/v2/cancel
            if (req.Method == "POST" && (p == "/api/localsend/v2/cancel" || p == "/api/localsend/v1/cancel"))
            {
                string sid;
                if (req.Query.TryGetValue("sessionId", out sid))
                    CancelSession(sid);
                WriteJson(s, 200, "OK", "{}");
                return true;
            }

            WriteJson(s, 404, "Not Found", "{\"error\":\"Not Found\"}");
            return false;
        }

        private bool HandlePrepareUpload(Stream s, LsHttpReq req, string body)
        {
            try
            {
                JavaScriptSerializer jss = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                Dictionary<string, object> root = jss.DeserializeObject(body) as Dictionary<string, object>;
                if (root == null)
                {
                    WriteJson(s, 400, "Bad Request", "{\"error\":\"Invalid JSON\"}");
                    return true;
                }

                string senderAlias = "LocalSend Peer";
                string senderModel = "LocalSend";
                Dictionary<string, object> info = root.ContainsKey("info") ? root["info"] as Dictionary<string, object> : null;
                if (info != null)
                {
                    senderAlias = GetStr(info, "alias");
                    if (string.IsNullOrEmpty(senderAlias)) senderAlias = "LocalSend Peer";
                    senderModel = GetStr(info, "deviceModel");
                    string fp = GetStr(info, "fingerprint");
                    if (!string.IsNullOrEmpty(fp) && !string.Equals(fp, _fingerprint, StringComparison.OrdinalIgnoreCase))
                        UpsertPeer(ParsePeerFromDict(info, req.ClientIp));
                }

                Dictionary<string, object> filesObj = root.ContainsKey("files") ? root["files"] as Dictionary<string, object> : null;
                if (filesObj == null || filesObj.Count == 0)
                {
                    WriteJson(s, 400, "Bad Request", "{\"error\":\"No files\"}");
                    return true;
                }

                // Special Case per LocalSend v2.1 Spec: Single text/plain message with preview -> push to clipboard & return 204 No Content!
                if (filesObj.Count == 1)
                {
                    foreach (KeyValuePair<string, object> kv in filesObj)
                    {
                        Dictionary<string, object> fMap = kv.Value as Dictionary<string, object>;
                        if (fMap != null)
                        {
                            string ft = GetStr(fMap, "fileType");
                            string prev = GetStr(fMap, "preview");
                            if (string.Equals(ft, "text/plain", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(prev))
                            {
                                _core.ReceiveExternalClipboardText(prev, "LocalSend · " + senderAlias);
                                WriteEmptyStatus(s, 204, "No Content");
                                return true;
                            }
                        }
                    }
                }

                long totalBatchBytes = 0;
                string firstFileName = "";
                foreach (KeyValuePair<string, object> kv in filesObj)
                {
                    Dictionary<string, object> fm = kv.Value as Dictionary<string, object>;
                    if (fm == null) continue;
                    if (string.IsNullOrEmpty(firstFileName)) firstFileName = GetStr(fm, "fileName");
                    totalBatchBytes += GetLong(fm, "size");
                }

                string summaryLabel = filesObj.Count == 1 ? firstFileName : string.Format("{0} (+{1} files)", firstFileName, filesObj.Count - 1);
                if (!_core.CheckExternalUploadApproval(summaryLabel, totalBatchBytes, "LocalSend · " + senderAlias, req.ClientIp))
                {
                    WriteJson(s, 403, "Forbidden", "{\"error\":\"Rejected by user\"}");
                    return true;
                }

                string recvDir = _core.ReceiveDirectory;
                Directory.CreateDirectory(recvDir);

                string sessionId = Guid.NewGuid().ToString("N");
                LsUploadSession sess = new LsUploadSession
                {
                    SessionId = sessionId,
                    SenderAlias = senderAlias,
                    SenderModel = senderModel,
                    SenderIp = req.ClientIp,
                    CreatedUtc = DateTime.UtcNow
                };

                StringBuilder respFiles = new StringBuilder();
                int idx = 0;
                foreach (KeyValuePair<string, object> kv in filesObj)
                {
                    Dictionary<string, object> fm = kv.Value as Dictionary<string, object>;
                    if (fm == null) continue;

                    string fid = GetStr(fm, "id");
                    if (string.IsNullOrEmpty(fid)) fid = kv.Key;
                    string rawName = GetStr(fm, "fileName");
                    string safeName = DropBeamServer.SanitizeFileName(rawName);
                    long fSize = GetLong(fm, "size");
                    string fType = GetStr(fm, "fileType");
                    string fSha = GetStr(fm, "sha256");
                    string fToken = Guid.NewGuid().ToString("N");
                    string tempPath = Path.Combine(recvDir, ".ls_" + sessionId.Substring(0, 8) + "_" + idx + "_" + safeName + ".dropbeam.part");

                    sess.Files[fid] = new LsPendingFile
                    {
                        FileId = fid,
                        SafeFileName = safeName,
                        ExpectedSize = fSize,
                        FileType = fType,
                        ExpectedSha256 = fSha,
                        Token = fToken,
                        TempPath = tempPath
                    };

                    if (idx > 0) respFiles.Append(',');
                    respFiles.Append('"').Append(EscapeJson(fid)).Append("\":\"").Append(fToken).Append('"');
                    idx++;
                }

                lock (_lock)
                {
                    _sessions[sessionId] = sess;
                }

                string respJson = "{\"sessionId\":\"" + sessionId + "\",\"files\":{" + respFiles.ToString() + "}}";
                WriteJson(s, 200, "OK", respJson);
                return true;
            }
            catch (Exception ex)
            {
                WriteJson(s, 500, "Internal Server Error", "{\"error\":\"" + EscapeJson(ex.Message) + "\"}");
                return false;
            }
        }

        private bool HandleBinaryUpload(Stream s, LsHttpReq req)
        {
            string sid, fid, tok;
            if (!req.Query.TryGetValue("sessionId", out sid) ||
                !req.Query.TryGetValue("fileId", out fid) ||
                !req.Query.TryGetValue("token", out tok))
            {
                WriteJson(s, 400, "Bad Request", "{\"error\":\"Missing query parameters\"}");
                return false;
            }

            LsUploadSession sess = null;
            LsPendingFile pf = null;
            lock (_lock)
            {
                if (_sessions.TryGetValue(sid, out sess))
                    sess.Files.TryGetValue(fid, out pf);
            }

            if (sess == null || pf == null || !string.Equals(pf.Token, tok, StringComparison.Ordinal))
            {
                WriteJson(s, 403, "Forbidden", "{\"error\":\"Invalid session or token\"}");
                return false;
            }

            SystemHelper.SetTransferSleepGuard(true);
            try
            {
                string computedShaHex = "";
                long writtenBytes = 0;

                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = new FileStream(pf.TempPath, FileMode.Create, FileAccess.Write, FileShare.None, 262144))
                {
                    writtenBytes = StreamBodyToDestination(s, req, fs, sha);
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    computedShaHex = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                }

                if (!string.IsNullOrEmpty(pf.ExpectedSha256) &&
                    !string.Equals(pf.ExpectedSha256, computedShaHex, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(pf.TempPath); } catch { }
                    WriteJson(s, 422, "Unprocessable Entity", "{\"error\":\"SHA-256 mismatch\"}");
                    return false;
                }

                pf.Completed = true;
                string shaShort = computedShaHex.Length >= 12 ? computedShaHex.Substring(0, 12).ToUpperInvariant() : "LOCALSEND-OK";
                _core.RegisterExternalReceivedFile(pf.TempPath, pf.SafeFileName, writtenBytes, "LocalSend · " + sess.SenderAlias, sess.SenderIp, shaShort);

                WriteEmptyStatus(s, 200, "OK");
                return true;
            }
            catch
            {
                try { if (File.Exists(pf.TempPath)) File.Delete(pf.TempPath); } catch { }
                return false;
            }
            finally
            {
                SystemHelper.SetTransferSleepGuard(false);
            }
        }

        private long StreamBodyToDestination(Stream net, LsHttpReq req, Stream dest, HashAlgorithm hash)
        {
            long totalWritten = 0;
            if (req.IsChunked)
            {
                BufferedPrefetchReader br = new BufferedPrefetchReader(net, req.Prefetched);
                byte[] chunkBuf = new byte[131072];
                while (_running)
                {
                    string sizeLine = br.ReadAsciiLine();
                    if (sizeLine == null) break;
                    int semi = sizeLine.IndexOf(';');
                    if (semi >= 0) sizeLine = sizeLine.Substring(0, semi);
                    int chunkLen;
                    if (!int.TryParse(sizeLine.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out chunkLen))
                        break;
                    if (chunkLen == 0)
                    {
                        br.ReadAsciiLine(); // trailing CRLF
                        break;
                    }
                    int rem = chunkLen;
                    while (rem > 0)
                    {
                        int r = br.Read(chunkBuf, 0, Math.Min(chunkBuf.Length, rem));
                        if (r <= 0) throw new EndOfStreamException();
                        dest.Write(chunkBuf, 0, r);
                        if (hash != null) hash.TransformBlock(chunkBuf, 0, r, null, 0);
                        rem -= r;
                        totalWritten += r;
                        _core.ReportExternalBytesIn(r);
                    }
                    br.ReadAsciiLine(); // chunk CRLF
                }
                return totalWritten;
            }
            else
            {
                long remaining = req.ContentLength >= 0 ? req.ContentLength : 0;
                if (req.Prefetched != null && req.Prefetched.Length > 0 && remaining > 0)
                {
                    int take = (int)Math.Min(req.Prefetched.Length, remaining);
                    dest.Write(req.Prefetched, 0, take);
                    if (hash != null) hash.TransformBlock(req.Prefetched, 0, take, null, 0);
                    remaining -= take;
                    totalWritten += take;
                    _core.ReportExternalBytesIn(take);
                }

                byte[] buf = new byte[131072];
                while (remaining > 0 && _running)
                {
                    int r = net.Read(buf, 0, (int)Math.Min(buf.Length, remaining));
                    if (r <= 0) throw new EndOfStreamException();
                    dest.Write(buf, 0, r);
                    if (hash != null) hash.TransformBlock(buf, 0, r, null, 0);
                    remaining -= r;
                    totalWritten += r;
                    _core.ReportExternalBytesIn(r);
                }
                return totalWritten;
            }
        }

        private sealed class BufferedPrefetchReader
        {
            private readonly Stream _s;
            private readonly byte[] _buf = new byte[65536];
            private int _pos;
            private int _len;

            public BufferedPrefetchReader(Stream s, byte[] prefetched)
            {
                _s = s;
                if (prefetched != null && prefetched.Length > 0)
                {
                    Buffer.BlockCopy(prefetched, 0, _buf, 0, Math.Min(prefetched.Length, _buf.Length));
                    _len = Math.Min(prefetched.Length, _buf.Length);
                }
            }

            public int Read(byte[] dest, int offset, int count)
            {
                if (_pos < _len)
                {
                    int avail = Math.Min(count, _len - _pos);
                    Buffer.BlockCopy(_buf, _pos, dest, offset, avail);
                    _pos += avail;
                    return avail;
                }
                return _s.Read(dest, offset, count);
            }

            public string ReadAsciiLine()
            {
                StringBuilder sb = new StringBuilder(32);
                byte[] one = new byte[1];
                while (true)
                {
                    int r = Read(one, 0, 1);
                    if (r <= 0) return sb.Length > 0 ? sb.ToString() : null;
                    char c = (char)one[0];
                    if (c == '\n') break;
                    if (c != '\r') sb.Append(c);
                }
                return sb.ToString();
            }
        }

        private void CancelSession(string sessionId)
        {
            LsUploadSession sess = null;
            lock (_lock)
            {
                if (_sessions.TryGetValue(sessionId, out sess))
                    _sessions.Remove(sessionId);
            }
            if (sess != null)
            {
                foreach (LsPendingFile pf in sess.Files.Values)
                {
                    if (!pf.Completed && !string.IsNullOrEmpty(pf.TempPath))
                    {
                        try { if (File.Exists(pf.TempPath)) File.Delete(pf.TempPath); } catch { }
                    }
                }
            }
        }

        // ── Outbound LocalSend v2.1 Sender (DropBeam -> LocalSend Device) ──

        public void SendSharedItemsToPeerAsync(LocalSendPeer peer, List<SharedItem> items, Action<bool, string> onDone)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    List<string> filePaths = new List<string>();
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (!items[i].IsFolder && File.Exists(items[i].FullPath))
                            filePaths.Add(items[i].FullPath);
                        else if (items[i].IsFolder && Directory.Exists(items[i].FullPath))
                        {
                            string[] dirFiles = Directory.GetFiles(items[i].FullPath, "*", SearchOption.TopDirectoryOnly);
                            filePaths.AddRange(dirFiles);
                        }
                    }

                    if (filePaths.Count == 0)
                    {
                        if (onDone != null) onDone(false, "No files selected in Share tab.");
                        return;
                    }

                    SetStatus("Connecting to " + peer.Alias + "...");
                    NotifyPeersChanged();

                    StringBuilder filesJson = new StringBuilder();
                    Dictionary<string, string> idToPath = new Dictionary<string, string>(StringComparer.Ordinal);
                    for (int i = 0; i < filePaths.Count; i++)
                    {
                        FileInfo fi = new FileInfo(filePaths[i]);
                        string fid = "f" + i.ToString(CultureInfo.InvariantCulture);
                        idToPath[fid] = fi.FullName;
                        if (i > 0) filesJson.Append(',');
                        filesJson.AppendFormat(CultureInfo.InvariantCulture,
                            "\"{0}\":{{\"id\":\"{0}\",\"fileName\":\"{1}\",\"size\":{2},\"fileType\":\"application/octet-stream\"}}",
                            fid, EscapeJson(fi.Name), fi.Length);
                    }

                    string prepBody = "{\"info\":" + BuildSelfDeviceJson(false) + ",\"files\":{" + filesJson.ToString() + "}}";
                    int prepStatus;
                    string prepResp = SendRawLocalSendHttp(peer.Protocol ?? "https", peer.Ip, peer.Port, "POST", "/api/localsend/v2/prepare-upload", prepBody, 35000, out prepStatus);

                    if (prepStatus == 204)
                    {
                        SetStatus("");
                        NotifyPeersChanged();
                        if (onDone != null) onDone(true, "Completed (204)");
                        return;
                    }
                    if (prepStatus != 200 || string.IsNullOrEmpty(prepResp))
                    {
                        SetStatus("");
                        NotifyPeersChanged();
                        if (onDone != null) onDone(false, "Rejected or unreachable (HTTP " + prepStatus + ")");
                        return;
                    }

                    JavaScriptSerializer jss = new JavaScriptSerializer();
                    Dictionary<string, object> prepObj = jss.DeserializeObject(prepResp) as Dictionary<string, object>;
                    string sessionId = GetStr(prepObj, "sessionId");
                    Dictionary<string, object> tokMap = (prepObj != null && prepObj.ContainsKey("files")) ? prepObj["files"] as Dictionary<string, object> : null;
                    if (string.IsNullOrEmpty(sessionId) || tokMap == null)
                    {
                        SetStatus("");
                        NotifyPeersChanged();
                        if (onDone != null) onDone(false, "Invalid prepare-upload response");
                        return;
                    }

                    int sentFiles = 0;
                    foreach (KeyValuePair<string, string> kv in idToPath)
                    {
                        if (!tokMap.ContainsKey(kv.Key)) continue;
                        string token = Convert.ToString(tokMap[kv.Key], CultureInfo.InvariantCulture);
                        SetStatus(string.Format("Sending {0}/{1}: {2}", sentFiles + 1, idToPath.Count, Path.GetFileName(kv.Value)));
                        NotifyPeersChanged();

                        string upPath = string.Format(CultureInfo.InvariantCulture,
                            "/api/localsend/v2/upload?sessionId={0}&fileId={1}&token={2}",
                            Uri.EscapeDataString(sessionId), Uri.EscapeDataString(kv.Key), Uri.EscapeDataString(token));

                        int upStatus = StreamFileToLocalSendPeer(peer.Protocol ?? "https", peer.Ip, peer.Port, upPath, kv.Value);
                        if (upStatus != 200)
                        {
                            SetStatus("");
                            NotifyPeersChanged();
                            if (onDone != null) onDone(false, "Upload aborted (HTTP " + upStatus + ")");
                            return;
                        }
                        sentFiles++;
                    }

                    SetStatus("");
                    NotifyPeersChanged();
                    if (onDone != null) onDone(true, sentFiles.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception ex)
                {
                    SetStatus("");
                    NotifyPeersChanged();
                    if (onDone != null) onDone(false, ex.Message);
                }
            });
        }

        public void SendTextToPeerAsync(LocalSendPeer peer, string text, Action<bool, string> onDone)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    byte[] utf8 = Encoding.UTF8.GetBytes(text ?? "");
                    string prepBody = string.Format(CultureInfo.InvariantCulture,
                        "{{\"info\":{0},\"files\":{{\"txt0\":{{\"id\":\"txt0\",\"fileName\":\"message.txt\",\"size\":{1},\"fileType\":\"text/plain\",\"preview\":\"{2}\"}}}}}}",
                        BuildSelfDeviceJson(false), utf8.Length, EscapeJson(text ?? ""));

                    int st;
                    string resp = SendRawLocalSendHttp(peer.Protocol ?? "https", peer.Ip, peer.Port, "POST", "/api/localsend/v2/prepare-upload", prepBody, 20000, out st);
                    if (st == 204 || st == 200)
                    {
                        // If peer returned 200 instead of 204, upload the text bytes to complete session cleanly
                        if (st == 200 && !string.IsNullOrEmpty(resp))
                        {
                            JavaScriptSerializer jss = new JavaScriptSerializer();
                            Dictionary<string, object> o = jss.DeserializeObject(resp) as Dictionary<string, object>;
                            string sid = GetStr(o, "sessionId");
                            Dictionary<string, object> fm = (o != null && o.ContainsKey("files")) ? o["files"] as Dictionary<string, object> : null;
                            if (!string.IsNullOrEmpty(sid) && fm != null && fm.ContainsKey("txt0"))
                            {
                                string tok = Convert.ToString(fm["txt0"], CultureInfo.InvariantCulture);
                                string tmp = Path.Combine(Path.GetTempPath(), "db_ls_txt_" + Guid.NewGuid().ToString("N") + ".txt");
                                File.WriteAllBytes(tmp, utf8);
                                try
                                {
                                    StreamFileToLocalSendPeer(peer.Protocol ?? "https", peer.Ip, peer.Port,
                                        string.Format("/api/localsend/v2/upload?sessionId={0}&fileId=txt0&token={1}", Uri.EscapeDataString(sid), Uri.EscapeDataString(tok)),
                                        tmp);
                                }
                                finally { try { File.Delete(tmp); } catch { } }
                            }
                        }
                        if (onDone != null) onDone(true, "Sent");
                    }
                    else
                    {
                        if (onDone != null) onDone(false, "HTTP " + st);
                    }
                }
                catch (Exception ex)
                {
                    if (onDone != null) onDone(false, ex.Message);
                }
            });
        }

        private string SendRawLocalSendHttp(string proto, string ip, int port, string method, string path, string jsonBody, int timeoutMs, out int statusCode)
        {
            statusCode = 0;
            using (TcpClient tc = new TcpClient())
            {
                IAsyncResult ar = tc.BeginConnect(ip, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(Math.Min(timeoutMs, 3000)))
                    throw new TimeoutException("Connect timeout");
                tc.EndConnect(ar);
                tc.ReceiveTimeout = timeoutMs;
                tc.SendTimeout = timeoutMs;

                using (NetworkStream ns = tc.GetStream())
                {
                    Stream io = ns;
                    SslStream ssl = null;
                    if (string.Equals(proto, "https", StringComparison.OrdinalIgnoreCase))
                    {
                        ssl = new SslStream(ns, false, delegate { return true; }); // LocalSend uses ephemeral self-signed certs
                        ssl.AuthenticateAsClient(ip, null, SslProtocols.Tls12, false);
                        io = ssl;
                    }
                    try
                    {
                        byte[] bodyBytes = string.IsNullOrEmpty(jsonBody) ? new byte[0] : Encoding.UTF8.GetBytes(jsonBody);
                        string reqHdr = string.Format(CultureInfo.InvariantCulture,
                            "{0} {1} HTTP/1.1\r\nHost: {2}:{3}\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {4}\r\nConnection: close\r\n\r\n",
                            method, path, DropBeamServer.FormatHostForUrl(ip), port, bodyBytes.Length);
                        byte[] hb = Encoding.ASCII.GetBytes(reqHdr);
                        io.Write(hb, 0, hb.Length);
                        if (bodyBytes.Length > 0) io.Write(bodyBytes, 0, bodyBytes.Length);
                        io.Flush();

                        LsHttpReq resp = ReadResponseAsReq(io, out statusCode);
                        if (resp == null) return "";
                        return ReadUtf8Body(io, resp, 1024 * 1024);
                    }
                    finally
                    {
                        if (ssl != null) { try { ssl.Dispose(); } catch { } }
                    }
                }
            }
        }

        private int StreamFileToLocalSendPeer(string proto, string ip, int port, string pathAndQuery, string filePath)
        {
            FileInfo fi = new FileInfo(filePath);
            using (TcpClient tc = new TcpClient())
            {
                tc.NoDelay = true;
                tc.SendBufferSize = 262144;
                tc.Connect(ip, port);
                tc.ReceiveTimeout = 60000;
                tc.SendTimeout = 60000;

                using (NetworkStream ns = tc.GetStream())
                {
                    Stream io = ns;
                    SslStream ssl = null;
                    if (string.Equals(proto, "https", StringComparison.OrdinalIgnoreCase))
                    {
                        ssl = new SslStream(ns, false, delegate { return true; });
                        ssl.AuthenticateAsClient(ip, null, SslProtocols.Tls12, false);
                        io = ssl;
                    }
                    try
                    {
                        string hdr = string.Format(CultureInfo.InvariantCulture,
                            "POST {0} HTTP/1.1\r\nHost: {1}:{2}\r\nContent-Type: application/octet-stream\r\nContent-Length: {3}\r\nConnection: close\r\n\r\n",
                            pathAndQuery, DropBeamServer.FormatHostForUrl(ip), port, fi.Length);
                        byte[] hb = Encoding.ASCII.GetBytes(hdr);
                        io.Write(hb, 0, hb.Length);

                        using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 262144))
                        {
                            byte[] buf = new byte[131072];
                            int r;
                            while ((r = fs.Read(buf, 0, buf.Length)) > 0 && _running)
                            {
                                io.Write(buf, 0, r);
                                _core.ReportExternalBytesOut(r);
                            }
                        }
                        io.Flush();

                        int code;
                        ReadResponseAsReq(io, out code);
                        return code;
                    }
                    finally
                    {
                        if (ssl != null) { try { ssl.Dispose(); } catch { } }
                    }
                }
            }
        }

        private static LsHttpReq ReadResponseAsReq(Stream s, out int statusCode)
        {
            statusCode = 0;
            byte[] buf = new byte[16384];
            int total = 0;
            int hdrEnd = -1;
            while (total < buf.Length)
            {
                int r;
                try { r = s.Read(buf, total, buf.Length - total); }
                catch { break; }
                if (r <= 0) break;
                total += r;
                for (int i = Math.Max(0, total - r - 3); i <= total - 4; i++)
                {
                    if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10)
                    {
                        hdrEnd = i + 4;
                        break;
                    }
                }
                if (hdrEnd >= 0) break;
            }
            if (hdrEnd < 0) return null;

            string text = Encoding.UTF8.GetString(buf, 0, hdrEnd - 4);
            string[] lines = text.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return null;
            string[] p = lines[0].Split(' ');
            if (p.Length >= 2) int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out statusCode);

            LsHttpReq req = new LsHttpReq();
            for (int i = 1; i < lines.Length; i++)
            {
                int c = lines[i].IndexOf(':');
                if (c > 0) req.Headers[lines[i].Substring(0, c).Trim()] = lines[i].Substring(c + 1).Trim();
            }
            string cl;
            if (req.Headers.TryGetValue("Content-Length", out cl))
            {
                long v;
                if (long.TryParse(cl, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) req.ContentLength = v;
            }
            int rem = total - hdrEnd;
            req.Prefetched = new byte[rem];
            if (rem > 0) Buffer.BlockCopy(buf, hdrEnd, req.Prefetched, 0, rem);
            return req;
        }

        // ── JSON & HTTP Response Helpers ──

        private string BuildSelfDeviceJson(bool announce)
        {
            string proto = (_tlsCert != null) ? "https" : "http";
            return string.Format(CultureInfo.InvariantCulture,
                "{{\"alias\":\"{0}\",\"version\":\"2.1\",\"deviceModel\":\"DropBeam Windows\",\"deviceType\":\"desktop\",\"fingerprint\":\"{1}\",\"port\":{2},\"protocol\":\"{3}\",\"download\":true,\"announce\":{4},\"announcement\":{4}}}",
                EscapeJson(_alias), EscapeJson(_fingerprint), _boundTcpPort, proto, announce ? "true" : "false");
        }

        private static LocalSendPeer ParsePeerFromDict(Dictionary<string, object> obj, string fallbackIp)
        {
            int port = (int)GetLong(obj, "port");
            if (port <= 0 || port > 65535) port = DefaultPort;
            string proto = GetStr(obj, "protocol");
            if (string.IsNullOrEmpty(proto)) proto = "https";
            string alias = GetStr(obj, "alias");
            if (string.IsNullOrEmpty(alias)) alias = fallbackIp;

            return new LocalSendPeer
            {
                Fingerprint = GetStr(obj, "fingerprint"),
                Alias = alias,
                Version = GetStr(obj, "version"),
                DeviceModel = GetStr(obj, "deviceModel"),
                DeviceType = GetStr(obj, "deviceType"),
                Ip = fallbackIp,
                Port = port,
                Protocol = proto.ToLowerInvariant(),
                LastSeenUtc = DateTime.UtcNow
            };
        }

        private void UpsertPeer(LocalSendPeer peer)
        {
            if (peer == null || string.IsNullOrEmpty(peer.Ip)) return;
            string key = peer.Ip + ":" + peer.Port.ToString(CultureInfo.InvariantCulture);
            lock (_lock)
            {
                _peers[key] = peer;
            }
            NotifyPeersChanged();
        }

        private void SetStatus(string msg)
        {
            lock (_lock) _statusMessage = msg ?? "";
        }

        private void NotifyPeersChanged()
        {
            Action h = PeersChanged;
            if (h != null) { try { h(); } catch { } }
        }

        private static string ReadUtf8Body(Stream s, LsHttpReq req, int maxBytes)
        {
            if (req.IsChunked)
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    BufferedPrefetchReader br = new BufferedPrefetchReader(s, req.Prefetched);
                    byte[] buf = new byte[16384];
                    while (true)
                    {
                        string line = br.ReadAsciiLine();
                        if (line == null) break;
                        int semi = line.IndexOf(';');
                        if (semi >= 0) line = line.Substring(0, semi);
                        int len;
                        if (!int.TryParse(line.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out len) || len <= 0)
                        {
                            br.ReadAsciiLine();
                            break;
                        }
                        int rem = len;
                        while (rem > 0)
                        {
                            int r = br.Read(buf, 0, Math.Min(buf.Length, rem));
                            if (r <= 0) break;
                            if (ms.Length + r <= maxBytes) ms.Write(buf, 0, r);
                            rem -= r;
                        }
                        br.ReadAsciiLine();
                    }
                    return Encoding.UTF8.GetString(ms.ToArray());
                }
            }

            long target = req.ContentLength;
            if (target == 0) return "";
            if (target < 0 || target > maxBytes) target = maxBytes;
            byte[] data = new byte[(int)target];
            int copied = 0;
            if (req.Prefetched != null && req.Prefetched.Length > 0)
            {
                copied = Math.Min(req.Prefetched.Length, data.Length);
                Buffer.BlockCopy(req.Prefetched, 0, data, 0, copied);
            }
            while (copied < data.Length)
            {
                if (req.ContentLength < 0 && copied > 0) break;
                int r;
                try { r = s.Read(data, copied, data.Length - copied); }
                catch { break; }
                if (r <= 0) break;
                copied += r;
            }
            return Encoding.UTF8.GetString(data, 0, copied);
        }

        private static void WriteJson(Stream s, int code, string reason, string json)
        {
            byte[] b = Encoding.UTF8.GetBytes(json ?? "{}");
            string hdr = string.Format(CultureInfo.InvariantCulture,
                "HTTP/1.1 {0} {1}\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {2}\r\nConnection: keep-alive\r\n\r\n",
                code, reason, b.Length);
            byte[] hb = Encoding.ASCII.GetBytes(hdr);
            s.Write(hb, 0, hb.Length);
            if (b.Length > 0) s.Write(b, 0, b.Length);
            s.Flush();
        }

        private static void WriteEmptyStatus(Stream s, int code, string reason)
        {
            string hdr = string.Format(CultureInfo.InvariantCulture,
                "HTTP/1.1 {0} {1}\r\nContent-Length: 0\r\nConnection: keep-alive\r\n\r\n", code, reason);
            byte[] hb = Encoding.ASCII.GetBytes(hdr);
            s.Write(hb, 0, hb.Length);
            s.Flush();
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return Convert.ToString(d[key], CultureInfo.InvariantCulture);
        }

        private static long GetLong(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            try { return Convert.ToInt64(d[key], CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return false;
            try { return Convert.ToBoolean(d[key], CultureInfo.InvariantCulture); }
            catch { return false; }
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
    }
}
