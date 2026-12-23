using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NetInfo
{
    internal class RestoreResult
    {
        public int Code;
        public string Message = "";
    }

    /// <summary>命令行工具的执行结果</summary>
    internal class ToolResult
    {
        public int Code;
        public string Text = "";
    }

    /// <summary>通过配置管理器（cfgmgr32）启停设备节点，用于「设备管理器」里被停用的网卡</summary>
    internal static class PnpDevice
    {
        private const int CR_SUCCESS = 0;
        private const uint DN_HAS_PROBLEM = 0x00000400;
        private const uint CM_PROB_DISABLED = 22;          // 设备已被停用
        private const uint CM_PROB_HARDWARE_DISABLED = 29; // 硬件被停用

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, int ulFlags);
        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Get_DevNode_Status(out uint pulStatus, out uint pulProblemNumber, uint dnDevInst, int ulFlags);
        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Enable_DevNode(uint dnDevInst, int ulFlags);
        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Disable_DevNode(uint dnDevInst, int ulFlags);

        private static bool Locate(string pnpId, out uint devInst)
        {
            devInst = 0;
            if (string.IsNullOrEmpty(pnpId)) return false;
            try
            {
                return CM_Locate_DevNodeW(out devInst, pnpId, 0) == CR_SUCCESS && devInst != 0;
            }
            catch { return false; }
        }

        /// <summary>设备是否处于「已停用」状态（设备管理器里被禁用）</summary>
        public static bool IsDisabled(string pnpId)
        {
            uint devInst;
            if (!Locate(pnpId, out devInst)) return false;
            try
            {
                uint status, problem;
                if (CM_Get_DevNode_Status(out status, out problem, devInst, 0) != CR_SUCCESS) return false;
                return (status & DN_HAS_PROBLEM) != 0
                    && (problem == CM_PROB_DISABLED || problem == CM_PROB_HARDWARE_DISABLED);
            }
            catch { return false; }
        }

        public static bool Enable(string pnpId)
        {
            uint devInst;
            if (!Locate(pnpId, out devInst)) return false;
            try { return CM_Enable_DevNode(devInst, 0) == CR_SUCCESS; }
            catch { return false; }
        }

        public static bool Disable(string pnpId)
        {
            uint devInst;
            if (!Locate(pnpId, out devInst)) return false;
            try { return CM_Disable_DevNode(devInst, 0) == CR_SUCCESS; }
            catch { return false; }
        }
    }

    /// <summary>网络还原：把 IP 与 DNS 改为 DHCP 自动获取，并重启网卡</summary>
    internal static class RestoreRunner
    {
        public static string LogPath
        {
            get { return Path.Combine(Path.GetTempPath(), "netinfo_restore.log"); }
        }

        /// <summary>以管理员权限启动自身完成还原，返回执行结果</summary>
        public static RestoreResult Elevate(string guid)
        {
            RestoreResult r = new RestoreResult();
            try { if (File.Exists(LogPath)) File.Delete(LogPath); }
            catch { }

            ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath, "/restore \"" + guid + "\"");
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            psi.WorkingDirectory = Path.GetDirectoryName(Application.ExecutablePath);

            try
            {
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit();
                    r.Code = p.ExitCode;
                }
            }
            catch (Win32Exception ex)
            {
                r.Code = ex.NativeErrorCode == 1223 ? 1223 : 1;
                r.Message = ex.NativeErrorCode == 1223
                    ? "已取消：网络还原需要管理员权限。"
                    : "无法启动管理员进程：" + ex.Message;
                return r;
            }
            catch (Exception ex)
            {
                r.Code = 1;
                r.Message = "无法启动管理员进程：" + ex.Message;
                return r;
            }

            if (r.Code != 0)
            {
                try
                {
                    if (File.Exists(LogPath)) r.Message = File.ReadAllText(LogPath).Trim();
                }
                catch { }
                if (string.IsNullOrEmpty(r.Message)) r.Message = "网络还原未能完成，错误码：" + r.Code;
            }
            return r;
        }

        /// <summary>管理员进程内实际执行（从命令行参数进入）</summary>
        public static int RunElevated(string guid)
        {
            string conn = QueryConnection(guid);
            if (string.IsNullOrEmpty(conn))
            {
                WriteLog("未找到该网络适配器（可能已被删除或禁用）。");
                return 2;
            }

            RestoreResult r;
            using (RestoreForm f = new RestoreForm(conn, guid))
            {
                f.ShowDialog();
                r = f.Result;
            }
            if (r == null)
            {
                WriteLog("网络还原被中断。");
                return 1;
            }
            if (r.Code != 0 && !string.IsNullOrEmpty(r.Message)) WriteLog(r.Message);
            return r.Code;
        }

        public static RestoreResult Run(string conn, string guid, Action<string> report)
        {
            StringBuilder log = new StringBuilder();
            RestoreResult r = new RestoreResult();

            // ① 网卡若被禁用（含在「设备管理器」里被停用），先启用，否则后面的设置都不会生效
            if (report != null) report("正在启用网卡…");
            if (!EnsureEnabled(conn, guid, log, report))
            {
                r.Code = 1;
                r.Message = "网络还原未能完成：网卡处于禁用状态，程序无法自动启用。\r\n\r\n"
                    + "请在「设备管理器 → 网络适配器」中找到该网卡，右键选择「启用设备」，然后重新点「网络还原」。"
                    + Detail(log);
                return r;
            }

            if (report != null) report("正在把 IP 地址改为自动获取（DHCP）…");
            // 接口本来就是 DHCP 时 netsh 会返回 1 并提示「已在此接口上启用 DHCP」，属正常，故成败不看退出码
            RunTool("netsh", "interface ipv4 set address name=\"" + conn + "\" source=dhcp", log, true);

            if (report != null) report("正在把 DNS 服务器改为自动获取（DHCP）…");
            RunTool("netsh", "interface ipv4 set dnsservers name=\"" + conn + "\" source=dhcp", log, true);

            // IPv6 失败不视为整体失败（很多网络没有 IPv6 DHCP）
            RunTool("netsh", "interface ipv6 set dnsservers name=\"" + conn + "\" source=dhcp", log, false);

            if (!RestartAdapter(conn, guid, log, report))
            {
                r.Code = 1;
                r.Message = "IP 与 DNS 已改为自动获取，但网卡重启后未能重新启用。\r\n\r\n"
                    + "请在「设备管理器」或「网络连接」中手动启用该网卡后再试。"
                    + Detail(log);
                return r;
            }

            if (report != null) report("正在刷新 DNS 缓存…");
            RunTool("ipconfig", "/flushdns", log, false);

            if (report != null) report("正在核对设置结果…");
            string problem = CheckResult(guid);
            // 刚重启过网卡，配置可能还没完全生效，再多核对几次
            for (int i = 0; i < 3 && problem != null; i++)
            {
                Thread.Sleep(1200);
                problem = CheckResult(guid);
            }
            if (problem != null)
            {
                r.Code = 1;
                r.Message = "网络还原未能全部完成：" + problem + Detail(log);
                return r;
            }

            r.Code = 0;
            return r;
        }

        /// <summary>确保网卡已启用；返回 false 表示无法自动启用</summary>
        private static bool EnsureEnabled(string conn, string guid, StringBuilder log, Action<string> report)
        {
            if (IsEnabled(guid)) return true;

            string pnp = QueryPnpDeviceId(guid);
            for (int i = 0; i < 3; i++)
            {
                // 设备管理器里被停用的网卡，netsh 启不了，要用配置管理器
                if (!string.IsNullOrEmpty(pnp) && PnpDevice.IsDisabled(pnp))
                {
                    if (report != null) report("正在启用网卡（设备管理器中被停用）…");
                    PnpDevice.Enable(pnp);
                }
                RunTool("netsh", "interface set interface name=\"" + conn + "\" admin=enable", log, i == 0);
                if (WaitEnabled(guid, 4000)) return true;
                pnp = QueryPnpDeviceId(guid);
            }
            return false;
        }

        /// <summary>重启网卡；返回 false 表示重启后网卡仍处于禁用状态</summary>
        private static bool RestartAdapter(string conn, string guid, StringBuilder log, Action<string> report)
        {
            if (report != null) report("正在重启网卡…");
            RunTool("netsh", "interface set interface name=\"" + conn + "\" admin=disable", log, false);
            Thread.Sleep(1500);
            RunTool("netsh", "interface set interface name=\"" + conn + "\" admin=enable", log, false);
            // 部分网卡（如 2.5G/5G 有线）启用后要好几秒才恢复，这里多等一会儿
            if (WaitEnabled(guid, 10000)) return true;

            // netsh 启不回来时，改用配置管理器（等同设备管理器里停用再启用）
            string pnp = QueryPnpDeviceId(guid);
            if (!string.IsNullOrEmpty(pnp))
            {
                if (report != null) report("正在通过设备管理器重启网卡…");
                PnpDevice.Disable(pnp);
                Thread.Sleep(1500);
                PnpDevice.Enable(pnp);
                if (WaitEnabled(guid, 12000)) return true;
            }

            RunTool("netsh", "interface set interface name=\"" + conn + "\" admin=enable", log, true);
            return WaitEnabled(guid, 6000);
        }

        /// <summary>核对最终配置状态；返回 null 表示已全部改为 DHCP</summary>
        private static string CheckResult(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            try
            {
                AdapterInfo target = null;
                foreach (AdapterInfo a in NetCollector.Collect())
                {
                    if (string.Equals(a.Guid, guid, StringComparison.OrdinalIgnoreCase))
                    {
                        target = a;
                        break;
                    }
                }
                if (target == null) return null;   // 无法核对时不判失败
                if (!target.Enabled) return "网卡仍处于禁用状态";
                if (!target.DhcpIp) return "IP 地址没有改为自动获取（DHCP）";
                if (NetCollector.HasStaticDns(guid)) return "DNS 服务器没有改为自动获取（DHCP）";
                return null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>网卡当前是否启用（查不到状态时按已启用处理，不阻塞流程）</summary>
        private static bool IsEnabled(string guid)
        {
            bool? en = QueryNetEnabled(guid);
            return en == null || en.Value;
        }

        /// <summary>等待网卡变为启用状态</summary>
        private static bool WaitEnabled(string guid, int timeoutMs)
        {
            int waited = 0;
            bool? last = null;
            while (true)
            {
                last = QueryNetEnabled(guid);
                if (last.HasValue && last.Value) return true;
                if (waited >= timeoutMs) break;
                Thread.Sleep(400);
                waited += 400;
            }
            // 超时但状态未知时不判定失败
            return !(last.HasValue && !last.Value);
        }

        private static bool? QueryNetEnabled(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            try
            {
                using (ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "SELECT NetEnabled FROM Win32_NetworkAdapter WHERE GUID = '" + WmiGuid(guid) + "'"))
                {
                    foreach (ManagementObject mo in se.Get())
                    {
                        using (mo)
                        {
                            object v = mo["NetEnabled"];
                            if (v == null) return null;
                            return Convert.ToBoolean(v, CultureInfo.InvariantCulture);
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static string QueryPnpDeviceId(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return "";
            try
            {
                using (ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "SELECT PNPDeviceID FROM Win32_NetworkAdapter WHERE GUID = '" + WmiGuid(guid) + "'"))
                {
                    foreach (ManagementObject mo in se.Get())
                    {
                        using (mo)
                        {
                            object v = mo["PNPDeviceID"];
                            if (v != null)
                            {
                                string s = Convert.ToString(v, CultureInfo.InvariantCulture);
                                if (!string.IsNullOrEmpty(s)) return s.Trim();
                            }
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        private static string WmiGuid(string guid)
        {
            string g = guid;
            if (!g.StartsWith("{")) g = "{" + g + "}";
            return g.Replace("'", "''");
        }

        private static ToolResult Exec(string exe, string args)
        {
            ToolResult t = new ToolResult();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                using (Process p = Process.Start(psi))
                {
                    string stdout = ReadStreamText(p.StandardOutput.BaseStream);
                    string stderr = ReadStreamText(p.StandardError.BaseStream);
                    p.WaitForExit();
                    t.Code = p.ExitCode;
                    t.Text = Normalize(stdout + " " + stderr);
                }
            }
            catch (Exception ex)
            {
                t.Code = -1;
                t.Text = ex.Message;
            }
            return t;
        }

        private static int RunTool(string exe, string args, StringBuilder log, bool reportError)
        {
            ToolResult t = Exec(exe, args);
            if (t.Code != 0 && reportError && log != null && !IsBenign(t.Text))
            {
                log.AppendLine(exe + " " + args);
                if (t.Text.Length > 0) log.AppendLine(t.Text.Length > 220 ? t.Text.Substring(0, 220) + "…" : t.Text);
            }
            return t.Code;
        }

        /// <summary>netsh 的「本来就是 DHCP」提示属正常情况，不作为错误展示</summary>
        private static bool IsBenign(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf("已在此接口上启用", StringComparison.Ordinal) >= 0
                || text.IndexOf("已经启用", StringComparison.Ordinal) >= 0
                || text.IndexOf("already enabled", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            bool space = false;
            foreach (char ch in s)
            {
                if (ch == '\r' || ch == '\n' || ch == '\t' || ch == ' ')
                {
                    space = true;
                    continue;
                }
                if (space && sb.Length > 0) sb.Append(' ');
                space = false;
                sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        private static string Detail(StringBuilder log)
        {
            if (log == null) return "";
            string detail = log.ToString().Trim();
            if (detail.Length == 0) return "";
            if (detail.Length > 400) detail = detail.Substring(0, 400) + "…";
            return "\r\n\r\n" + detail;
        }

        /// <summary>控制台输出可能是 UTF-8 也可能是本地 ANSI，这里做自适应解码</summary>
        private static string ReadStreamText(System.IO.Stream stream)
        {
            System.IO.MemoryStream ms = new System.IO.MemoryStream();
            byte[] buffer = new byte[4096];
            int n;
            while ((n = stream.Read(buffer, 0, buffer.Length)) > 0) ms.Write(buffer, 0, n);
            byte[] bytes = ms.ToArray();
            if (bytes.Length == 0) return "";
            try { return new UTF8Encoding(false, true).GetString(bytes); }
            catch { }
            try { return Encoding.GetEncoding(936).GetString(bytes); }
            catch { }
            return Encoding.Default.GetString(bytes);
        }

        private static string QueryConnection(string guid)
        {
            try
            {
                string wmiGuid = guid;
                if (!wmiGuid.StartsWith("{")) wmiGuid = "{" + wmiGuid + "}";
                using (ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "SELECT NetConnectionID FROM Win32_NetworkAdapter WHERE GUID = '" + wmiGuid.Replace("'", "''") + "'"))
                {
                    foreach (ManagementObject mo in se.Get())
                    {
                        using (mo)
                        {
                            object v = mo["NetConnectionID"];
                            if (v != null) return Convert.ToString(v, CultureInfo.InvariantCulture);
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        private static void WriteLog(string text)
        {
            try { File.WriteAllText(LogPath, text, Encoding.UTF8); }
            catch { }
        }
    }

    /// <summary>管理员进程内的进度窗口</summary>
    internal class RestoreForm : Form
    {
        public RestoreResult Result;

        private readonly string _conn;
        private readonly string _guid;
        private Label _step;

        public RestoreForm(string conn, string guid)
        {
            _conn = conn;
            _guid = guid;

            Text = "网络还原";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            BackColor = Color.White;
            ClientSize = new Size(Theme.S(460), Theme.S(158));
            Font = Theme.F(9.5f);

            Label title = new Label();
            title.Text = "正在还原网络设置：" + conn;
            title.Font = Theme.FB(10.5f);
            title.ForeColor = Theme.Text;
            title.AutoSize = false;
            title.SetBounds(Theme.S(22), Theme.S(22), Theme.S(400), Theme.S(24));
            Controls.Add(title);

            _step = new Label();
            _step.Text = "正在准备…";
            _step.ForeColor = Theme.Sub;
            _step.AutoSize = false;
            _step.SetBounds(Theme.S(22), Theme.S(56), Theme.S(400), Theme.S(22));
            Controls.Add(_step);

            ProgressBar bar = new ProgressBar();
            bar.Style = ProgressBarStyle.Marquee;
            bar.MarqueeAnimationSpeed = 26;
            bar.SetBounds(Theme.S(22), Theme.S(90), Theme.S(416), Theme.S(8));
            Controls.Add(bar);

            Label hint = new Label();
            hint.Text = "执行期间网络会短暂中断，请勿关闭窗口。";
            hint.ForeColor = Theme.Muted;
            hint.AutoSize = false;
            hint.SetBounds(Theme.S(22), Theme.S(110), Theme.S(400), Theme.S(20));
            Controls.Add(hint);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RunAsync();
        }

        private async void RunAsync()
        {
            RestoreResult r = null;
            try
            {
                r = await Task.Run(delegate
                {
                    return RestoreRunner.Run(_conn, _guid, delegate(string step)
                    {
                        try
                        {
                            if (IsHandleCreated && !IsDisposed)
                            {
                                BeginInvoke((MethodInvoker)delegate
                                {
                                    if (!_step.IsDisposed) _step.Text = step;
                                });
                            }
                        }
                        catch { }
                    });
                });
            }
            catch (Exception ex)
            {
                r = new RestoreResult();
                r.Code = 1;
                r.Message = ex.Message;
            }
            Result = r;
            Close();
        }
    }
}