using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Microsoft.Win32;

namespace NetInfo
{
    /// <summary>单张网卡的信息模型</summary>
    internal class AdapterInfo
    {
        public string Guid = "";
        public string Name = "";
        public string Connection = "";
        /// <summary>网卡类型：有线（以太网）/ 无线（Wi-Fi）</summary>
        public string KindText = "";
        public string Manufacturer = "";
        public string Mac = "";
        public long SpeedBps;
        public bool Linked;
        /// <summary>网卡是否已在系统中启用（禁用状态下无法获取 IP）</summary>
        public bool Enabled = true;
        public string MediaText = "未连接";

        public List<string> IPv4 = new List<string>();
        public string Mask = "";
        public string Gateway = "";
        public List<string> Dns = new List<string>();
        public List<string> IPv6 = new List<string>();

        public bool DhcpIp;
        public bool DhcpDns;
        public string DhcpServer = "";
        public string LeaseObtained = "";
        public string LeaseExpires = "";

        public bool IsOk;
        public string StatusText = "异常";
        public string StatusDetail = "";

        public string SpeedText()
        {
            if (!Linked || SpeedBps <= 0) return "—";
            double v = SpeedBps;
            if (v >= 1000000000d) return Num(v / 1000000000d) + " Gbps";
            if (v >= 1000000d) return Num(v / 1000000d) + " Mbps";
            if (v >= 1000d) return Num(v / 1000d) + " Kbps";
            return SpeedBps.ToString(CultureInfo.InvariantCulture) + " bps";
        }

        private static string Num(double d)
        {
            if (Math.Abs(d - Math.Floor(d)) < 0.05) return d.ToString("0", CultureInfo.InvariantCulture);
            return d.ToString("0.#", CultureInfo.InvariantCulture);
        }

        /// <summary>状态判定：网卡已连接、IP 与 DNS 均为 DHCP 自动获取，才算正常</summary>
        public void ComputeStatus()
        {
            List<string> issues = new List<string>();
            if (!Enabled)
            {
                issues.Add("网卡已禁用（「网络还原」会自动启用）");
            }
            else if (!Linked)
            {
                issues.Add("网卡未连接");
            }
            else
            {
                if (IPv4.Count == 0) issues.Add("未获取到 IPv4 地址");
                else if (!DhcpIp) issues.Add("IP 地址为静态配置");
                if (Dns.Count == 0) issues.Add("未配置 DNS 服务器");
                else if (!DhcpDns) issues.Add("DNS 为静态配置");
            }
            IsOk = issues.Count == 0;
            StatusText = IsOk ? "正常" : "异常";
            StatusDetail = IsOk ? "IP 地址与 DNS 均由 DHCP 自动获取" : string.Join("；", issues.ToArray());
        }

        /// <summary>列表右侧的简短状态文字</summary>
        public string ShortStatus()
        {
            if (!Enabled) return "已禁用";
            if (!Linked) return "未连接";
            return IsOk ? "正常" : "异常";
        }
    }

    /// <summary>WMI 网卡配置快照</summary>
    internal class CfgRec
    {
        public bool DhcpEnabled;
        public bool IpEnabled;
        public string DhcpServer = "";
        public List<string> Ip = new List<string>();
        public List<string> Subnet = new List<string>();
        public List<string> Gateway = new List<string>();
        public List<string> Dns = new List<string>();
        public string LeaseObtained = "";
        public string LeaseExpires = "";
    }

    internal static class NetCollector
    {
        public static List<AdapterInfo> Collect()
        {
            List<AdapterInfo> list = new List<AdapterInfo>();

            Dictionary<string, NetworkInterface> nics = new Dictionary<string, NetworkInterface>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    try { nics[ni.Id.ToLowerInvariant()] = ni; }
                    catch { }
                }
            }
            catch { }

            Dictionary<int, CfgRec> cfgs = new Dictionary<int, CfgRec>();
            try
            {
                using (ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "SELECT Index,DHCPEnabled,IPEnabled,DHCPServer,IPAddress,IPSubnet,DefaultIPGateway,DNSServerSearchOrder,DHCPLeaseObtained,DHCPLeaseExpires FROM Win32_NetworkAdapterConfiguration"))
                {
                    foreach (ManagementObject mo in se.Get())
                    {
                        using (mo)
                        {
                            int idx = ToInt(mo["Index"], -1);
                            if (idx < 0) continue;
                            CfgRec c = new CfgRec();
                            c.DhcpEnabled = ToBool(mo["DHCPEnabled"]);
                            c.IpEnabled = ToBool(mo["IPEnabled"]);
                            c.DhcpServer = ToStr(mo["DHCPServer"]);
                            c.Ip = ToStrArray(mo["IPAddress"]);
                            c.Subnet = ToStrArray(mo["IPSubnet"]);
                            c.Gateway = ToStrArray(mo["DefaultIPGateway"]);
                            c.Dns = ToStrArray(mo["DNSServerSearchOrder"]);
                            c.LeaseObtained = ToDate(mo["DHCPLeaseObtained"]);
                            c.LeaseExpires = ToDate(mo["DHCPLeaseExpires"]);
                            cfgs[idx] = c;
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "SELECT Name,NetConnectionID,Manufacturer,MACAddress,Speed,GUID,Index,NetConnectionStatus,AdapterTypeID,NetEnabled FROM Win32_NetworkAdapter WHERE NetConnectionID IS NOT NULL"))
                {
                    foreach (ManagementObject mo in se.Get())
                    {
                        using (mo)
                        {
                            AdapterInfo a = new AdapterInfo();
                            a.Name = ToStr(mo["Name"]);
                            a.Connection = ToStr(mo["NetConnectionID"]);
                            a.Manufacturer = ToStr(mo["Manufacturer"]);
                            a.Guid = ToStr(mo["GUID"]);
                            a.Mac = FormatMac(ToStr(mo["MACAddress"]));
                            a.SpeedBps = ToLong(mo["Speed"], 0);
                            int status = ToInt(mo["NetConnectionStatus"], 0);
                            int idx = ToInt(mo["Index"], -1);

                            if (string.IsNullOrEmpty(a.Name)) continue;

                            NetworkInterface ni = null;
                            if (!string.IsNullOrEmpty(a.Guid))
                            {
                                nics.TryGetValue(a.Guid.ToLowerInvariant(), out ni);
                            }

                            // 只列出有线网卡与无线网卡：排除蓝牙 PAN、各类虚拟/隧道网卡
                            int adapterType = ToInt(mo["AdapterTypeID"], -1);
                            bool wireless = false;
                            if (!IsWiredOrWireless(ni, adapterType, out wireless)) continue;
                            if (HasExcludedWord(a.Name + " " + a.Connection + " " + a.Manufacturer)) continue;
                            a.KindText = wireless ? "无线（Wi-Fi）" : "有线（以太网）";

                            object ne = mo["NetEnabled"];
                            a.Enabled = ne == null || ToBool(ne);

                            if (ni != null)
                            {
                                a.Linked = ni.OperationalStatus == OperationalStatus.Up;
                                if (a.SpeedBps <= 0) a.SpeedBps = ni.Speed;
                                a.MediaText = a.Linked ? "已连接" : "未连接";
                            }
                            else
                            {
                                a.Linked = status == 2;
                                a.MediaText = a.Linked ? "已连接" : "未连接";
                            }
                            if (!a.Enabled) a.MediaText = "已禁用";

                            CfgRec c = null;
                            if (idx >= 0) cfgs.TryGetValue(idx, out c);

                            if (c != null)
                            {
                                FillFromCfg(a, c);
                            }
                            else if (ni != null)
                            {
                                FillFromNi(a, ni);
                            }

                            if (a.IPv6.Count == 0 && ni != null) FillIPv6(a, ni);
                            if (a.Dns.Count == 0) a.DhcpDns = false;
                            else a.DhcpDns = !HasStaticDns(a.Guid);

                            a.ComputeStatus();
                            list.Add(a);
                        }
                    }
                }
            }
            catch
            {
            }

            list.Sort(delegate(AdapterInfo x, AdapterInfo y)
            {
                int c = y.Linked.CompareTo(x.Linked);
                if (c != 0) return c;
                return string.Compare(x.Connection, y.Connection, StringComparison.CurrentCulture);
            });

            return list;
        }

        /// <summary>是否为有线或无线网卡（wireless 返回是否为无线）</summary>
        private static bool IsWiredOrWireless(NetworkInterface ni, int adapterTypeId, out bool wireless)
        {
            wireless = false;
            if (ni != null)
            {
                NetworkInterfaceType t = ni.NetworkInterfaceType;
                if (t == NetworkInterfaceType.Wireless80211)
                {
                    wireless = true;
                    return true;
                }
                if (t == NetworkInterfaceType.Ethernet
                    || t == NetworkInterfaceType.GigabitEthernet
                    || t == NetworkInterfaceType.FastEthernetFx
                    || t == NetworkInterfaceType.FastEthernetT
                    || t == NetworkInterfaceType.Ethernet3Megabit)
                {
                    return true;
                }
                return false;
            }
            // 拿不到 NetworkInterface 时退回 WMI 的 AdapterTypeID：0=以太网 9=无线
            if (adapterTypeId == 9)
            {
                wireless = true;
                return true;
            }
            return adapterTypeId == 0;
        }

        /// <summary>蓝牙、虚拟网卡、隧道网卡等不展示</summary>
        private static readonly string[] ExcludedWords = new string[]
        {
            "bluetooth", "蓝牙", "personal area network",
            "virtual", "虚拟", "vmware", "virtualbox", "hyper-v", "vethernet",
            "tap-", "tunnel", "loopback", "wan miniport", "pseudo", "npcap", "wireguard", "openvpn"
        };

        private static bool HasExcludedWord(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.ToLowerInvariant();
            for (int i = 0; i < ExcludedWords.Length; i++)
            {
                if (s.IndexOf(ExcludedWords[i], StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static void FillFromCfg(AdapterInfo a, CfgRec c)
        {
            for (int i = 0; i < c.Ip.Count; i++)
            {
                string ip = c.Ip[i];
                if (ip == null) continue;
                if (ip.IndexOf(':') >= 0)
                {
                    if (!IsLinkLocalV6(ip)) a.IPv6.Add(ip);
                }
                else
                {
                    a.IPv4.Add(ip);
                    if (a.Mask.Length == 0 && i < c.Subnet.Count) a.Mask = c.Subnet[i];
                }
            }
            foreach (string gw in c.Gateway)
            {
                if (gw == null) continue;
                if (gw.IndexOf(':') < 0 && a.Gateway.Length == 0) a.Gateway = gw;
            }
            foreach (string d in c.Dns)
            {
                if (d != null && d.Length > 0) a.Dns.Add(d);
            }
            a.DhcpIp = c.DhcpEnabled;
            a.DhcpServer = c.DhcpServer;
            a.LeaseObtained = c.LeaseObtained;
            a.LeaseExpires = c.LeaseExpires;
        }

        private static void FillFromNi(AdapterInfo a, NetworkInterface ni)
        {
            try
            {
                IPInterfaceProperties props = ni.GetIPProperties();
                foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                {
                    string ip = ua.Address.ToString();
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        a.IPv4.Add(ip);
                        if (a.Mask.Length == 0 && ua.IPv4Mask != null) a.Mask = ua.IPv4Mask.ToString();
                        if (ua.PrefixOrigin == PrefixOrigin.Dhcp) a.DhcpIp = true;
                    }
                    else if (ua.Address.AddressFamily == AddressFamily.InterNetworkV6)
                    {
                        if (!IsLinkLocalV6(ip)) a.IPv6.Add(ip);
                    }
                }
                foreach (GatewayIPAddressInformation gw in props.GatewayAddresses)
                {
                    if (gw.Address.AddressFamily == AddressFamily.InterNetwork && a.Gateway.Length == 0)
                    {
                        a.Gateway = gw.Address.ToString();
                    }
                }
                foreach (System.Net.IPAddress dns in props.DnsAddresses)
                {
                    a.Dns.Add(dns.ToString());
                }
            }
            catch { }
        }

        private static void FillIPv6(AdapterInfo a, NetworkInterface ni)
        {
            try
            {
                foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetworkV6) continue;
                    string ip = ua.Address.ToString();
                    if (IsLinkLocalV6(ip)) continue;
                    if (!a.IPv6.Contains(ip)) a.IPv6.Add(ip);
                }
            }
            catch { }
        }

        private static bool IsLinkLocalV6(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return true;
            return ip.StartsWith("fe80", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>注册表 NameServer 有值即视为静态配置 DNS</summary>
        public static bool HasStaticDns(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return false;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + guid))
                {
                    if (k == null) return false;
                    string ns = k.GetValue("NameServer") as string;
                    if (!string.IsNullOrEmpty(ns) && ns.Trim().Length > 0) return true;
                }
            }
            catch { }
            return false;
        }

        public static string FormatMac(string mac)
        {
            if (string.IsNullOrEmpty(mac)) return "—";
            StringBuilder sb = new StringBuilder();
            int n = 0;
            foreach (char ch in mac)
            {
                if (Uri.IsHexDigit(ch))
                {
                    if (n > 0 && n % 2 == 0) sb.Append('-');
                    sb.Append(char.ToUpperInvariant(ch));
                    n++;
                }
            }
            if (sb.Length == 0) return "—";
            return sb.ToString();
        }

        public static string ToStr(object o)
        {
            if (o == null) return "";
            try { return Convert.ToString(o, CultureInfo.InvariantCulture).Trim(); }
            catch { return ""; }
        }

        public static int ToInt(object o, int def)
        {
            try
            {
                if (o == null) return def;
                return Convert.ToInt32(o, CultureInfo.InvariantCulture);
            }
            catch { return def; }
        }

        public static long ToLong(object o, long def)
        {
            try
            {
                if (o == null) return def;
                return Convert.ToInt64(o, CultureInfo.InvariantCulture);
            }
            catch { return def; }
        }

        public static bool ToBool(object o)
        {
            try
            {
                if (o == null) return false;
                return Convert.ToBoolean(o, CultureInfo.InvariantCulture);
            }
            catch { return false; }
        }

        public static List<string> ToStrArray(object o)
        {
            List<string> r = new List<string>();
            if (o == null) return r;
            string[] arr = o as string[];
            if (arr != null)
            {
                foreach (string s in arr)
                {
                    if (!string.IsNullOrEmpty(s)) r.Add(s);
                }
            }
            else
            {
                string s = o as string;
                if (!string.IsNullOrEmpty(s)) r.Add(s);
            }
            return r;
        }

        public static string ToDate(object o)
        {
            if (o == null) return "";
            try
            {
                if (o is DateTime)
                {
                    DateTime d0 = (DateTime)o;
                    if (d0.Year < 1950 || d0.Year > 2200) return "";
                    return d0.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                }
                string s = o as string;
                if (string.IsNullOrEmpty(s)) return "";
                DateTime d = ManagementDateTimeConverter.ToDateTime(s);
                if (d.Year < 1950 || d.Year > 2200) return "";
                return d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            }
            catch { return ""; }
        }
    }
}