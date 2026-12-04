using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace DropBeam
{
    internal enum AdapterKind
    {
        PhysicalWifi,
        MobileHotspot,
        PhysicalEthernet,
        PublicIpv6,
        TailscaleOrVpn,
        VirtualOrTunnel
    }

    internal sealed class LanCandidate
    {
        public string InterfaceName;
        public string Description;
        public string IpAddress;
        public AdapterKind Kind;
        public int Score;
        public bool HasGateway;

        public string DisplayLabel(string lang)
        {
            string tag;
            switch (Kind)
            {
                case AdapterKind.PhysicalWifi:
                    tag = Loc.T(lang, "Wi-Fi ★", "Wi-Fi ★", "无线局域网 ★");
                    break;
                case AdapterKind.MobileHotspot:
                    tag = Loc.T(lang, "Mobile Hotspot ★", "Mobil Hotspot ★", "电脑移动热点 ★");
                    break;
                case AdapterKind.PhysicalEthernet:
                    tag = Loc.T(lang, "Ethernet", "Ethernet", "有线局域网");
                    break;
                case AdapterKind.PublicIpv6:
                    tag = Loc.T(lang, "Public IPv6 · Cross-Net", "Genel IPv6 · Ağlar Arası", "公网 IPv6 · 跨网直连");
                    break;
                case AdapterKind.TailscaleOrVpn:
                    tag = Loc.T(lang, "Tailscale / Mesh", "Tailscale / Mesh", "异地组网 / VPN");
                    break;
                default:
                    tag = Loc.T(lang, "Virtual / TUN", "Sanal / TUN", "虚拟网卡 / 代理");
                    break;
            }
            return string.Format("{0}  [{1}]  —  {2}", IpAddress, tag, InterfaceName);
        }
    }

    internal static class NetworkDiscovery
    {
        private static readonly string[] VirtualKeywords = new string[]
        {
            "wsl", "hyper-v", "vethernet", "vmware", "virtualbox", "vbox",
            "clash", "mihomo", "sing-box", "singbox", "nekobox", "v2ray",
            "wintun", "wireguard", "tap-windows", "openvpn", "docker",
            "npcap", "loopback", "teredo", "isatap", "radmin", "hamachi"
        };

        private static readonly string[] MeshKeywords = new string[]
        {
            "tailscale", "zerotier"
        };

        public static List<LanCandidate> DiscoverAdapters(bool includeVirtualFallback)
        {
            List<LanCandidate> all = new List<LanCandidate>();
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    IPInterfaceProperties props;
                    try { props = nic.GetIPProperties(); }
                    catch { continue; }

                    bool hasGw = false;
                    try
                    {
                        foreach (GatewayIPAddressInformation gw in props.GatewayAddresses)
                        {
                            if (gw.Address != null &&
                                gw.Address.AddressFamily == AddressFamily.InterNetwork &&
                                !gw.Address.Equals(IPAddress.Any))
                            {
                                hasGw = true;
                                break;
                            }
                        }
                    }
                    catch { }

                    foreach (UnicastIPAddressInformation uni in props.UnicastAddresses)
                    {
                        if (uni.Address == null) continue;

                        if (uni.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            byte[] b = uni.Address.GetAddressBytes();
                            if (b[0] == 127) continue; // Loopback
                            if (b[0] == 169 && b[1] == 254) continue; // APIPA
                            if (b[0] == 0) continue;

                            LanCandidate cand = ClassifyCandidate(nic.Name ?? "", nic.Description ?? "", nic.NetworkInterfaceType, uni.Address.ToString(), b, hasGw);
                            if (cand != null)
                                all.Add(cand);
                        }
                        else if (uni.Address.AddressFamily == AddressFamily.InterNetworkV6)
                        {
                            byte[] b6 = uni.Address.GetAddressBytes();
                            // Global Unicast 2000::/3 only; skip Teredo (2001:0000::/32) and 6to4 (2002::/16)
                            if ((b6[0] & 0xE0) != 0x20) continue;
                            if (b6[0] == 0x20 && b6[1] == 0x01 && b6[2] == 0x00 && b6[3] == 0x00) continue;
                            if (b6[0] == 0x20 && b6[1] == 0x02) continue;

                            string combined = ((nic.Name ?? "") + " " + (nic.Description ?? "")).ToLowerInvariant();
                            bool isVirt = false;
                            for (int k = 0; k < VirtualKeywords.Length; k++)
                            {
                                if (combined.Contains(VirtualKeywords[k])) { isVirt = true; break; }
                            }
                            if (isVirt) continue;

                            bool preferred = true;
                            try { preferred = (uni.DuplicateAddressDetectionState == DuplicateAddressDetectionState.Preferred); } catch { }

                            string cleanV6 = uni.Address.ToString();
                            int pct = cleanV6.IndexOf('%');
                            if (pct > 0) cleanV6 = cleanV6.Substring(0, pct);

                            all.Add(new LanCandidate
                            {
                                InterfaceName = nic.Name ?? "IPv6",
                                Description = nic.Description ?? "",
                                IpAddress = cleanV6,
                                Kind = AdapterKind.PublicIpv6,
                                Score = preferred ? 66 : 58,
                                HasGateway = hasGw
                            });
                        }
                    }
                }
            }
            catch { }

            all.Sort(delegate(LanCandidate a, LanCandidate b)
            {
                int cmp = b.Score.CompareTo(a.Score);
                if (cmp != 0) return cmp;
                return string.Compare(a.IpAddress, b.IpAddress, StringComparison.Ordinal);
            });

            List<LanCandidate> filtered = new List<LanCandidate>();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Kind != AdapterKind.VirtualOrTunnel || includeVirtualFallback)
                    filtered.Add(all[i]);
            }

            if (filtered.Count == 0 && all.Count > 0)
                return all;

            if (filtered.Count == 0)
            {
                filtered.Add(new LanCandidate
                {
                    InterfaceName = "Localhost",
                    Description = "Loopback Fallback",
                    IpAddress = "127.0.0.1",
                    Kind = AdapterKind.VirtualOrTunnel,
                    Score = -500,
                    HasGateway = false
                });
            }

            return filtered;
        }

        public static LanCandidate ClassifyCandidate(string name, string desc, NetworkInterfaceType nicType, string ipStr, byte[] octets, bool hasGateway)
        {
            string combined = (name + " " + desc).ToLowerInvariant();

            // 1. Clash / Mihomo / Sing-box Fake-IP benchmark range 198.18.0.0/15 -> strictly virtual/TUN
            if (octets[0] == 198 && (octets[1] == 18 || octets[1] == 19))
            {
                return new LanCandidate
                {
                    InterfaceName = name, Description = desc, IpAddress = ipStr,
                    Kind = AdapterKind.VirtualOrTunnel, Score = -300, HasGateway = hasGateway
                };
            }

            // 2. Windows Mobile Hotspot (Wi-Fi Direct Virtual Adapter, typically 192.168.137.1)
            bool isWiFiDirect = combined.Contains("wi-fi direct") ||
                                combined.Contains("hosted network") ||
                                combined.Contains("本地连接*") ||
                                combined.Contains("yerel ağ bağlantısı*") ||
                                combined.Contains("local area connection*") ||
                                (octets[0] == 192 && octets[1] == 168 && octets[2] == 137 && octets[3] == 1);

            if (isWiFiDirect)
            {
                return new LanCandidate
                {
                    InterfaceName = name, Description = desc, IpAddress = ipStr,
                    Kind = AdapterKind.MobileHotspot, Score = 92, HasGateway = hasGateway
                };
            }

            // 3. Tailscale (100.64.0.0/10 CGNAT) / ZeroTier Mesh VPN
            for (int i = 0; i < MeshKeywords.Length; i++)
            {
                if (combined.Contains(MeshKeywords[i]))
                {
                    return new LanCandidate
                    {
                        InterfaceName = name, Description = desc, IpAddress = ipStr,
                        Kind = AdapterKind.TailscaleOrVpn, Score = 35, HasGateway = hasGateway
                    };
                }
            }
            if (octets[0] == 100 && octets[1] >= 64 && octets[1] <= 127)
            {
                return new LanCandidate
                {
                    InterfaceName = name, Description = desc, IpAddress = ipStr,
                    Kind = AdapterKind.TailscaleOrVpn, Score = 30, HasGateway = hasGateway
                };
            }

            // 4. Virtual / Hyper-V / WSL / Docker / VMware / VirtualBox / TUN adapters
            for (int i = 0; i < VirtualKeywords.Length; i++)
            {
                if (combined.Contains(VirtualKeywords[i]))
                {
                    return new LanCandidate
                    {
                        InterfaceName = name, Description = desc, IpAddress = ipStr,
                        Kind = AdapterKind.VirtualOrTunnel, Score = -200, HasGateway = hasGateway
                    };
                }
            }

            // VirtualBox default host-only 192.168.56.1 without gateway
            if (!hasGateway && octets[0] == 192 && octets[1] == 168 && octets[2] == 56 && octets[3] == 1)
            {
                return new LanCandidate
                {
                    InterfaceName = name, Description = desc, IpAddress = ipStr,
                    Kind = AdapterKind.VirtualOrTunnel, Score = -150, HasGateway = false
                };
            }

            bool isRfc1918 = (octets[0] == 192 && octets[1] == 168) ||
                             (octets[0] == 10) ||
                             (octets[0] == 172 && octets[1] >= 16 && octets[1] <= 31);

            int baseScore = hasGateway ? 75 : 40;
            if (isRfc1918) baseScore += 15;

            if (nicType == NetworkInterfaceType.Wireless80211)
            {
                return new LanCandidate
                {
                    InterfaceName = name, Description = desc, IpAddress = ipStr,
                    Kind = AdapterKind.PhysicalWifi, Score = baseScore + 25, HasGateway = hasGateway
                };
            }

            if (nicType == NetworkInterfaceType.Ethernet || nicType == NetworkInterfaceType.GigabitEthernet)
            {
                return new LanCandidate
                {
                    InterfaceName = name, Description = desc, IpAddress = ipStr,
                    Kind = AdapterKind.PhysicalEthernet, Score = baseScore + 12, HasGateway = hasGateway
                };
            }

            return new LanCandidate
            {
                InterfaceName = name, Description = desc, IpAddress = ipStr,
                Kind = hasGateway ? AdapterKind.PhysicalEthernet : AdapterKind.VirtualOrTunnel,
                Score = hasGateway ? baseScore : -50,
                HasGateway = hasGateway
            };
        }
    }

    internal static class SystemHelper
    {
        public const string FirewallRuleName = "DropBeam LAN Transfer";

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SetThreadExecutionState(uint esFlags);

        private const uint ES_CONTINUOUS = 0x80000000;
        private const uint ES_SYSTEM_REQUIRED = 0x00000001;

        public static void SetTransferSleepGuard(bool active)
        {
            try
            {
                if (active)
                    SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED);
                else
                    SetThreadExecutionState(ES_CONTINUOUS);
            }
            catch { }
        }

        public static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal p = new WindowsPrincipal(id);
                    return p.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        public static bool CheckFirewallRuleExists()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "netsh",
                    Arguments = "advfirewall firewall show rule name=\"" + FirewallRuleName + "\"",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    return p.ExitCode == 0 && output.IndexOf(FirewallRuleName, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        public static bool SetFirewallRule(bool enable, string exePath, int port)
        {
            try
            {
                string args;
                if (enable)
                {
                    // Allow DropBeam.exe inbound TCP (QR + LocalSend 53317) and UDP (LocalSend Multicast 53317), 100% removable by rule name
                    args = string.Format(
                        "/c netsh advfirewall firewall delete rule name=\"{0}\" >nul 2>&1 & " +
                        "netsh advfirewall firewall add rule name=\"{0}\" dir=in action=allow program=\"{1}\" protocol=TCP localport={2},53317 profile=private,public & " +
                        "netsh advfirewall firewall add rule name=\"{0}\" dir=in action=allow program=\"{1}\" protocol=UDP localport=53317 profile=private,public",
                        FirewallRuleName, exePath, port);
                }
                else
                {
                    args = string.Format("/c netsh advfirewall firewall delete rule name=\"{0}\"", FirewallRuleName);
                }

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = args,
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                if (!IsAdministrator())
                    psi.Verb = "runas";

                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit(12000);
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BLUETOOTH_FIND_RADIO_PARAMS
        {
            public int dwSize;
        }

        [DllImport("BluetoothAPIs.dll", SetLastError = true)]
        private static extern IntPtr BluetoothFindFirstRadio(ref BLUETOOTH_FIND_RADIO_PARAMS pbtfrp, out IntPtr phRadio);

        [DllImport("BluetoothAPIs.dll", SetLastError = true)]
        private static extern bool BluetoothFindRadioClose(IntPtr hFind);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        public static bool IsBluetoothRadioAvailable()
        {
            try
            {
                BLUETOOTH_FIND_RADIO_PARAMS p = new BLUETOOTH_FIND_RADIO_PARAMS();
                p.dwSize = Marshal.SizeOf(typeof(BLUETOOTH_FIND_RADIO_PARAMS));
                IntPtr hRadio;
                IntPtr hFind = BluetoothFindFirstRadio(ref p, out hRadio);
                if (hFind != IntPtr.Zero)
                {
                    if (hRadio != IntPtr.Zero) CloseHandle(hRadio);
                    BluetoothFindRadioClose(hFind);
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static bool LaunchWindowsBluetoothObex(bool receiveMode)
        {
            try
            {
                string fsquirt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "fsquirt.exe");
                if (!File.Exists(fsquirt)) fsquirt = "fsquirt.exe";
                Process.Start(new ProcessStartInfo
                {
                    FileName = fsquirt,
                    Arguments = receiveMode ? "-receive" : "-send",
                    UseShellExecute = true
                });
                return true;
            }
            catch { return false; }
        }
    }
}
