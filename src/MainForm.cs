using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NetInfo
{
    internal class MainForm : Form
    {
        private const int PAD = 16;
        private const int HEADER_H = 62;
        private const int LEFT_W = 300;
        private const int STATUS_H = 96;
        private const int GAP = 14;

        private List<AdapterInfo> _data = new List<AdapterInfo>();
        private string _selectedGuid = "";
        private bool _busy;
        private bool _building;
        private int _bodyWidth = -1;

        private HeaderBar _header;
        private CardPanel _leftCard;
        private CardPanel _infoCard;
        private CardPanel _statusCard;
        private Label _leftTitle;
        private Label _leftCount;
        private Label _infoTitle;
        private Pill _linkPill;
        private Label _infoUpdated;
        private Label _emptyHint;
        private Label _copyright;
        private AdapterListBox _list;
        private InfoBody _body;
        private StatusView _status;
        private FlatButton _btnRefresh;
        private FlatButton _btnRestore;
        private ToolTip _tip;
        private MouseWheelRouter _wheelRouter;

        // 信息行布局参数
        private int _padX, _labelW, _gap, _valW, _y;
        private List<InfoRow> _rows = new List<InfoRow>();

        public MainForm()
        {
            Text = "网络信息查看器";
            BackColor = Theme.Bg;
            Font = Theme.F(9.5f);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.S(1040), Theme.S(740));
            MinimumSize = new Size(Theme.S(900), Theme.S(620));
            KeyPreview = true;
            DoubleBuffered = true;
            try { Icon = AppRes.LoadFormIcon(); }
            catch { }

            BuildUi();

            _wheelRouter = new MouseWheelRouter();
            Application.AddMessageFilter(_wheelRouter);
            FormClosed += delegate { Application.RemoveMessageFilter(_wheelRouter); };

            Load += delegate
            {
                LayoutAll();
                RefreshData();
            };
            Resize += delegate { LayoutAll(); };
            KeyDown += OnKeyDown;
        }

        private AdapterInfo Current
        {
            get { return _list.SelectedItem as AdapterInfo; }
        }

        private void BuildUi()
        {
            _tip = new ToolTip();
            _tip.InitialDelay = 400;

            _header = new HeaderBar();
            _header.Logo = AppRes.Logo(Theme.S(26));
            _header.RightText = "计算机：" + Environment.MachineName;
            Controls.Add(_header);

            // ---------- 左：适配器列表 ----------
            _leftCard = new CardPanel();
            Controls.Add(_leftCard);

            _leftTitle = new Label();
            _leftTitle.Text = "网络适配器";
            _leftTitle.Font = Theme.FB(10.5f);
            _leftTitle.ForeColor = Theme.Text;
            _leftTitle.AutoSize = false;
            _leftTitle.TextAlign = ContentAlignment.MiddleLeft;
            _leftCard.Controls.Add(_leftTitle);

            _leftCount = new Label();
            _leftCount.Text = "";
            _leftCount.Font = Theme.F(8.5f);
            _leftCount.ForeColor = Theme.Muted;
            _leftCount.AutoSize = false;
            _leftCount.TextAlign = ContentAlignment.MiddleRight;
            _leftCard.Controls.Add(_leftCount);

            _list = new AdapterListBox();
            _list.SelectedIndexChanged += OnSelectionChanged;
            _leftCard.Controls.Add(_list);

            _emptyHint = new Label();
            _emptyHint.Text = "未检测到有线或无线网卡";
            _emptyHint.Font = Theme.F(9f);
            _emptyHint.ForeColor = Theme.Muted;
            _emptyHint.AutoSize = false;
            _emptyHint.TextAlign = ContentAlignment.MiddleCenter;
            _emptyHint.Visible = false;
            _leftCard.Controls.Add(_emptyHint);

            // 左下角版权文字（纯文字，不可点击）
            _copyright = new Label();
            _copyright.Text = "Copyright © 2026 YZCC.NET";
            _copyright.Font = Theme.F(8f);
            _copyright.ForeColor = Theme.Muted;
            _copyright.AutoSize = false;
            _copyright.TextAlign = ContentAlignment.MiddleCenter;
            _copyright.BackColor = Theme.Card;
            _leftCard.Controls.Add(_copyright);

            // ---------- 右上：网卡信息 ----------
            _infoCard = new CardPanel();
            Controls.Add(_infoCard);

            _infoTitle = new Label();
            _infoTitle.Text = "网卡信息";
            _infoTitle.Font = Theme.FB(10.5f);
            _infoTitle.ForeColor = Theme.Text;
            _infoTitle.AutoSize = false;
            _infoTitle.TextAlign = ContentAlignment.MiddleLeft;
            _infoCard.Controls.Add(_infoTitle);

            // 标题右侧的链路状态标签：已连接=绿色，未连接/已禁用=粉红色
            _linkPill = new Pill();
            _infoCard.Controls.Add(_linkPill);

            _infoUpdated = new Label();
            _infoUpdated.Text = "";
            _infoUpdated.Font = Theme.F(8.5f);
            _infoUpdated.ForeColor = Theme.Muted;
            _infoUpdated.AutoSize = false;
            _infoUpdated.TextAlign = ContentAlignment.MiddleRight;
            _infoCard.Controls.Add(_infoUpdated);

            _body = new InfoBody();
            _body.SizeChanged += delegate
            {
                if (Math.Abs(_body.ContentWidth - _bodyWidth) > 1)
                {
                    _bodyWidth = _body.ContentWidth;
                    BuildDetails(Current);
                }
            };
            _infoCard.Controls.Add(_body);

            // ---------- 右下：网络状态 + 操作 ----------
            _statusCard = new CardPanel();
            Controls.Add(_statusCard);

            _status = new StatusView();
            _statusCard.Controls.Add(_status);

            _btnRestore = new FlatButton();
            _btnRestore.Text = "网络还原";
            _btnRestore.Normal = Theme.Accent;
            _btnRestore.HoverColor = Theme.AccentDark;
            _btnRestore.DownColor = Theme.AccentDark;
            _btnRestore.TextColor = Color.White;
            _btnRestore.Bold = true;
            _btnRestore.Click += OnRestoreClick;
            _statusCard.Controls.Add(_btnRestore);

            _btnRefresh = new FlatButton();
            _btnRefresh.Text = "刷新";
            _btnRefresh.Normal = Color.White;
            _btnRefresh.HoverColor = Color.FromArgb(246, 248, 251);
            _btnRefresh.DownColor = Color.FromArgb(238, 241, 246);
            _btnRefresh.TextColor = Theme.Text;
            _btnRefresh.LineColor = Theme.BtnLine;
            _btnRefresh.Click += delegate { RefreshData(); };
            _statusCard.Controls.Add(_btnRefresh);

            _tip.SetToolTip(_btnRestore, "把该网卡的 IP 地址与 DNS 改为 DHCP 自动获取，并重启网卡");
            _tip.SetToolTip(_btnRefresh, "重新读取网络适配器信息（F5）");

            UpdateButtons();
        }

        private void LayoutAll()
        {
            if (_header == null) return;
            int w = ClientSize.Width;
            int h = ClientSize.Height;

            _header.SetBounds(0, 0, w, Theme.S(HEADER_H));

            int top = Theme.S(HEADER_H + PAD);
            int leftW = Math.Min(Theme.S(LEFT_W), Math.Max(Theme.S(240), w / 3));

            _leftCard.SetBounds(Theme.S(PAD), top, leftW, h - top - Theme.S(PAD));

            int rx = Theme.S(PAD) + leftW + Theme.S(GAP);
            int rw = w - rx - Theme.S(PAD);
            int statusH = Theme.S(STATUS_H);
            int statusY = h - Theme.S(PAD) - statusH;

            _statusCard.SetBounds(rx, statusY, rw, statusH);
            _infoCard.SetBounds(rx, top, rw, statusY - Theme.S(GAP) - top);

            int lw = _leftCard.ClientSize.Width;
            int lh = _leftCard.ClientSize.Height;
            _leftTitle.SetBounds(Theme.S(20), Theme.S(14), Math.Max(Theme.S(80), lw - Theme.S(110)), Theme.S(24));
            _leftCount.SetBounds(lw - Theme.S(96), Theme.S(15), Theme.S(76), Theme.S(22));
            int copyH = Theme.S(22);
            int listH = Math.Max(Theme.S(60), lh - Theme.S(46) - copyH - Theme.S(6));
            _list.SetBounds(0, Theme.S(46), lw, listH);
            _emptyHint.SetBounds(0, Theme.S(46), lw, listH);
            _copyright.SetBounds(0, lh - copyH - Theme.S(8), lw, copyH);

            int iw = _infoCard.ClientSize.Width;
            int ih = _infoCard.ClientSize.Height;
            Size titleSz = TextRenderer.MeasureText("网卡信息", _infoTitle.Font);
            _infoTitle.SetBounds(Theme.S(20), Theme.S(13), titleSz.Width + Theme.S(6), Theme.S(24));
            _infoUpdated.SetBounds(iw - Theme.S(230), Theme.S(14), Theme.S(210), Theme.S(22));
            _body.SetBounds(Theme.S(1), Theme.S(44), iw - Theme.S(2), Math.Max(Theme.S(60), ih - Theme.S(45)));

            int sw = _statusCard.ClientSize.Width;
            int sh = _statusCard.ClientSize.Height;
            int bh = Theme.S(40);
            _btnRestore.SetBounds(sw - Theme.S(20) - Theme.S(122), (sh - bh) / 2, Theme.S(122), bh);
            _btnRefresh.SetBounds(_btnRestore.Left - Theme.S(10) - Theme.S(94), _btnRestore.Top, Theme.S(94), bh);
            _status.SetBounds(Theme.S(20), 0, Math.Max(Theme.S(120), _btnRefresh.Left - Theme.S(20) - Theme.S(16)), sh);
        }

        // ================= 数据刷新 =================

        private async void RefreshData()
        {
            if (_busy) return;
            _busy = true;
            UpdateButtons();
            _infoUpdated.Text = "正在读取…";

            List<AdapterInfo> data = null;
            string error = null;
            try
            {
                data = await Task.Run(new Func<List<AdapterInfo>>(NetCollector.Collect));
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            if (IsDisposed) return;

            if (data != null)
            {
                Apply(data);
            }
            else
            {
                _infoUpdated.Text = "读取失败";
                _status.SetState(false, "异常", "读取网络信息失败：" + error, false);
            }

            _busy = false;
            UpdateButtons();
        }

        private void Apply(List<AdapterInfo> data)
        {
            _data = data;

            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                foreach (AdapterInfo a in data) _list.Items.Add(a);
            }
            finally
            {
                _list.EndUpdate();
            }

            _leftCount.Text = data.Count.ToString(CultureInfo.InvariantCulture) + " 个";
            _emptyHint.Visible = data.Count == 0;
            _infoUpdated.Text = "更新于 " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

            int idx = -1;
            for (int i = 0; i < data.Count; i++)
            {
                if (data[i].Guid == _selectedGuid) { idx = i; break; }
            }
            if (idx < 0 && data.Count > 0) idx = 0;

            if (idx >= 0)
            {
                if (_list.SelectedIndex != idx) _list.SelectedIndex = idx;
                AdapterInfo a = data[idx];
                _selectedGuid = a.Guid;
                BuildDetails(a);
                UpdateStatus(a);
            }
            else
            {
                BuildDetails(null);
                UpdateStatus(null);
            }
        }

        private void OnSelectionChanged(object sender, EventArgs e)
        {
            AdapterInfo a = Current;
            if (a != null) _selectedGuid = a.Guid;
            BuildDetails(a);
            UpdateStatus(a);
        }

        private void UpdateStatus(AdapterInfo a)
        {
            if (a == null)
            {
                _status.SetState(false, "未知", _data.Count == 0 ? "未检测到有线或无线网卡" : "请在左侧选择一张网卡", false);
            }
            else
            {
                _status.SetState(a.IsOk, a.StatusText, a.StatusDetail, false);
            }
        }

        /// <summary>标题右侧的链路状态标签：已连接=绿色，未连接/已禁用=粉红色</summary>
        private void SetLinkPill(AdapterInfo a)
        {
            if (_linkPill == null || _infoTitle == null) return;
            if (a == null)
            {
                _linkPill.SetTag("", Theme.GreenSoft, Theme.Green);
                return;
            }

            if (!a.Enabled) _linkPill.SetTag("已禁用", Theme.RedSoft, Theme.Red);
            else if (a.Linked) _linkPill.SetTag("已连接", Theme.GreenSoft, Theme.Green);
            else _linkPill.SetTag("未连接", Theme.RedSoft, Theme.Red);

            _linkPill.Location = new Point(_infoTitle.Right + Theme.S(8),
                Theme.S(13) + (Theme.S(24) - _linkPill.Height) / 2);
        }

        private void UpdateButtons()
        {
            _btnRefresh.Enabled = !_busy;
            _btnRestore.Enabled = !_busy && Current != null;
        }

        // ================= 右侧信息渲染 =================

        private void BuildDetails(AdapterInfo a)
        {
            if (_body == null) return;
            if (_building) return;
            _building = true;

            try
            {
                List<InfoRow> rows = new List<InfoRow>();
                _rows = rows;
                _padX = _body.PaddingX;
                _labelW = _body.LabelWidth;
                _gap = _body.GapX;
                _valW = _body.ValueWidth;
                _y = Theme.S(2);
                string empty = "";

                SetLinkPill(a);

                if (a == null)
                {
                    empty = _data.Count == 0
                        ? "未检测到有线或无线网卡，请检查网卡驱动后点击「刷新」重试。"
                        : "请选择左侧的网卡查看详细信息。";
                }
                else
                {
                    Section("基本信息");
                    Row("网卡型号", a.Name, Theme.Text);
                    Row("制造商", a.Manufacturer, Theme.Text);
                    Row("MAC 地址", a.Mac, Theme.Text);
                    Row("连接速度", a.SpeedText(), Theme.Accent);

                    Section("IP 配置");
                    Row("IPv4 地址", a.IPv4.Count > 0 ? string.Join("，", a.IPv4.ToArray()) : "未获取到", a.IPv4.Count > 0 ? Theme.Text : Theme.Muted);
                    Row("子网掩码", string.IsNullOrEmpty(a.Mask) ? "—" : a.Mask, Theme.Text);
                    Row("默认网关", string.IsNullOrEmpty(a.Gateway) ? "—" : a.Gateway, Theme.Text);
                    Row("IP 获取方式", a.DhcpIp ? "自动获取（DHCP）" : "静态配置", a.DhcpIp ? Theme.Green : Theme.Red);

                    Section("DNS 配置");
                    Row("首选 DNS", a.Dns.Count > 0 ? a.Dns[0] : "—", a.Dns.Count > 0 ? Theme.Text : Theme.Muted);
                    Row("备用 DNS", a.Dns.Count > 1 ? a.Dns[1] : "—", a.Dns.Count > 1 ? Theme.Text : Theme.Muted);
                    Row("DNS 获取方式", a.Dns.Count == 0 ? "未配置" : (a.DhcpDns ? "自动获取（DHCP）" : "静态配置"),
                        a.Dns.Count == 0 ? Theme.Red : (a.DhcpDns ? Theme.Green : Theme.Red));

                    Section("DHCP 信息");
                    Row("DHCP 服务器", string.IsNullOrEmpty(a.DhcpServer) ? "—" : a.DhcpServer, Theme.Text);
                    Row("租约获取时间", string.IsNullOrEmpty(a.LeaseObtained) ? "—" : a.LeaseObtained, Theme.Text);
                    Row("租约到期时间", string.IsNullOrEmpty(a.LeaseExpires) ? "—" : a.LeaseExpires, Theme.Text);

                    Section("其他");
                    Row("IPv6 地址", a.IPv6.Count > 0 ? string.Join("，", a.IPv6.ToArray()) : "—", Theme.Text);
                    Row("接口 GUID", string.IsNullOrEmpty(a.Guid) ? "—" : a.Guid, Theme.Text);
                }

                _body.SetRows(rows, _y + Theme.S(8), empty);
            }
            finally
            {
                _building = false;
            }
        }

        private void Section(string title)
        {
            _y += Theme.S(10);
            InfoRow r = new InfoRow();
            r.Section = true;
            r.Key = title;
            r.Top = _y;
            r.Height = Theme.S(20);
            _rows.Add(r);
            _y += Theme.S(26);
        }

        private void Row(string key, string val, Color color)
        {
            string text = string.IsNullOrEmpty(val) ? "—" : val;

            Font vf = Theme.F(9.5f);
            Size sz = TextRenderer.MeasureText(text, vf, new Size(_valW, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl);
            int h = Math.Max(Theme.S(22), sz.Height);

            InfoRow r = new InfoRow();
            r.Key = key;
            r.Value = text;
            r.ValueColor = color;
            r.Top = _y;
            r.Height = h;
            _rows.Add(r);

            _y += h + Theme.S(12);
        }

        // ================= 网络还原 =================

        private async void OnRestoreClick(object sender, EventArgs e)
        {
            AdapterInfo a = Current;
            if (a == null)
            {
                MessageBox.Show(this, "请先在左侧选择一张网卡。", "网络还原", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_busy) return;

            string msg = string.Format(
                "将把「{0}」的 IP 地址和 DNS 服务器都改为自动获取（DHCP），并重启该网卡。\r\n\r\n执行期间网络会短暂中断，是否继续？",
                a.Connection);
            if (MessageBox.Show(this, msg, "网络还原", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;

            _busy = true;
            UpdateButtons();
            _status.SetState(false, "还原中", "正在执行网络还原，请稍候…", true);

            RestoreResult r = null;
            try
            {
                string guid = a.Guid;
                r = await Task.Run(delegate { return RestoreRunner.Elevate(guid); });
            }
            catch (Exception ex)
            {
                r = new RestoreResult();
                r.Code = 1;
                r.Message = ex.Message;
            }
            if (IsDisposed) return;

            _busy = false;
            UpdateButtons();

            if (r != null && r.Code == 0)
            {
                _status.SetState(true, "正常", "已恢复为 DHCP 自动获取，正在重新读取…", false);
                await Task.Delay(2200);
                if (IsDisposed) return;
                RefreshData();
                MessageBox.Show(this,
                    string.Format("「{0}」已恢复为自动获取 IP 地址和 DNS，网卡已重启。", a.Connection),
                    "网络还原", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                UpdateStatus(Current);
                MessageBox.Show(this,
                    (r != null && !string.IsNullOrEmpty(r.Message)) ? r.Message : "网络还原未能完成。",
                    "网络还原", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5 && !_busy)
            {
                RefreshData();
                e.Handled = true;
            }
        }
    }
}