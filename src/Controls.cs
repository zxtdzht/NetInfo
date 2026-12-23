using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NetInfo
{
    /// <summary>把滚轮消息转发给鼠标下方的控件（自绘面板不在焦点时也能滚动）</summary>
    internal class MouseWheelRouter : IMessageFilter
    {
        private const int WM_MOUSEWHEEL = 0x020A;

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT pt);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_MOUSEWHEEL) return false;
            try
            {
                POINT pt = new POINT();
                pt.X = Cursor.Position.X;
                pt.Y = Cursor.Position.Y;
                IntPtr target = WindowFromPoint(pt);
                if (target != IntPtr.Zero && target != m.HWnd)
                {
                    SendMessage(target, WM_MOUSEWHEEL, m.WParam, m.LParam);
                    return true;
                }
            }
            catch { }
            return false;
        }
    }
    /// <summary>圆角卡片容器</summary>
    internal class CardPanel : Panel
    {
        public int Radius = 10;

        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(Theme.Bg))
            {
                g.FillRectangle(bg, ClientRectangle);
            }
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.Round(r, Theme.S(Radius)))
            {
                using (SolidBrush b = new SolidBrush(Theme.Card))
                {
                    g.FillPath(b, path);
                }
                using (Pen p = new Pen(Theme.Border))
                {
                    g.DrawPath(p, path);
                }
            }
        }
    }

    /// <summary>圆角扁平按钮</summary>
    internal class FlatButton : Button
    {
        public Color Normal = Theme.Accent;
        public Color HoverColor = Theme.AccentDark;
        public Color DownColor = Theme.AccentDark;
        public Color TextColor = Color.White;
        public Color LineColor = Color.Empty;
        public int Radius = 8;
        public bool Bold;

        private bool _hover;
        private bool _down;

        public FlatButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush clear = new SolidBrush(Parent != null ? Parent.BackColor : Theme.Card))
            {
                g.FillRectangle(clear, ClientRectangle);
            }
            Color fill;
            Color text;
            if (!Enabled)
            {
                fill = Color.FromArgb(241, 243, 246);
                text = Theme.Muted;
            }
            else
            {
                fill = _down ? DownColor : (_hover ? HoverColor : Normal);
                text = TextColor;
            }

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Theme.Round(r, Theme.S(Radius)))
            {
                using (SolidBrush b = new SolidBrush(fill))
                {
                    g.FillPath(b, path);
                }
                if (LineColor != Color.Empty && Enabled)
                {
                    using (Pen p = new Pen(LineColor))
                    {
                        g.DrawPath(p, path);
                    }
                }
            }

            Font f = Bold ? Theme.FB(9.5f) : Theme.F(9.5f);
            Theme.Draw(g, Text, f, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    /// <summary>左侧适配器列表（自绘）</summary>
    internal class AdapterListBox : ListBox
    {
        private int _hover = -1;

        public AdapterListBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            BorderStyle = BorderStyle.None;
            IntegralHeight = false;
            ItemHeight = Theme.S(58);
            Font = Theme.F(9.5f);
            BackColor = Theme.Card;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = IndexFromPoint(e.Location);
            if (idx != _hover)
            {
                _hover = idx;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover != -1)
            {
                _hover = -1;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            AdapterInfo a = Items[e.Index] as AdapterInfo;
            if (a == null) return;

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = e.Bounds;
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            Color back = selected ? Theme.AccentSoft : (e.Index == _hover ? Theme.Hover : Theme.Card);
            using (SolidBrush b = new SolidBrush(back))
            {
                g.FillRectangle(b, r);
            }
            if (selected)
            {
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                {
                    g.FillRectangle(b, new Rectangle(r.X, r.Y, Theme.S(3), r.Height));
                }
            }

            Color dotColor = a.IsOk ? Theme.Green : Theme.Red;
            int dotSize = Theme.S(8);
            int dx = r.X + Theme.S(18);
            int dy = r.Y + Theme.S(22);
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(46, dotColor)))
            {
                g.FillEllipse(halo, dx - Theme.S(4), dy - Theme.S(4), dotSize + Theme.S(8), dotSize + Theme.S(8));
            }
            using (SolidBrush b = new SolidBrush(dotColor))
            {
                g.FillEllipse(b, dx, dy, dotSize, dotSize);
            }

            int tx = dx + dotSize + Theme.S(13);
            int rightPad = Theme.S(14);
            int lineW = r.Right - tx - rightPad;
            if (lineW < Theme.S(20)) lineW = Theme.S(20);

            string title = string.IsNullOrEmpty(a.Connection) ? "未命名连接" : a.Connection;
            Rectangle r1 = new Rectangle(tx, r.Y + Theme.S(11), lineW, Theme.S(20));
            Theme.Draw(g, title, Theme.FB(9.5f), r1, Theme.Text, Theme.Left);

            string sub = a.Name;
            Rectangle r2 = new Rectangle(tx, r.Y + Theme.S(32), lineW, Theme.S(18));
            Theme.Draw(g, sub, Theme.F(8.5f), r2, Theme.Sub, Theme.Left);

            // 右侧状态文字
            string right = a.ShortStatus();
            Rectangle rr = new Rectangle(r.Right - Theme.S(64), r.Y + Theme.S(11), Theme.S(50), Theme.S(20));
            Theme.Draw(g, right, Theme.F(8.5f), rr, dotColor, Theme.Right);
        }
    }

    /// <summary>状态标签（圆角药丸：背景色 + 文字）</summary>
    internal class Pill : Control
    {
        public Color TagBack = Theme.GreenSoft;
        public Color TagText = Theme.Green;
        private int _padX = 10;

        public Pill()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = Theme.F(8.5f);
            BackColor = Theme.Card;
            Visible = false;
        }

        /// <summary>设置标签文字与配色，并按文字宽度自适应尺寸</summary>
        public void SetTag(string text, Color back, Color fore)
        {
            TagBack = back;
            TagText = fore;
            Text = text == null ? "" : text;
            if (Text.Length == 0)
            {
                Visible = false;
                Invalidate();
                return;
            }
            Size ts = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            int w = ts.Width + Theme.S(_padX) * 2;
            if (w < Theme.S(48)) w = Theme.S(48);
            Size = new Size(w, Theme.S(22));
            Visible = true;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush pb = new SolidBrush(BackColor))
            {
                g.FillRectangle(pb, ClientRectangle);
            }
            Rectangle r = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            int radius = Math.Min(ClientSize.Height / 2, ClientSize.Width / 2);
            using (GraphicsPath p = Theme.Round(r, radius))
            {
                using (SolidBrush b = new SolidBrush(TagBack))
                {
                    g.FillPath(b, p);
                }
            }
            Theme.Draw(g, Text, Font, ClientRectangle, TagText, Theme.Center);
        }
    }

    /// <summary>信息行</summary>
    internal class InfoRow
    {
        public bool Section;
        public string Key = "";
        public string Value = "";
        public Color ValueColor = Theme.Text;
        public int Top;
        public int Height;
    }

    /// <summary>可滚动的信息正文区（自绘，滚动稳定）</summary>
    internal class InfoBody : Control
    {
        private readonly VScrollBar _bar;
        private List<InfoRow> _rows = new List<InfoRow>();
        private int _contentH;
        private int _hover = -1;
        private string _emptyText = "";

        public InfoBody()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;

            _bar = new VScrollBar();
            _bar.Visible = false;
            _bar.TabStop = false;
            _bar.Scroll += delegate { Invalidate(); };
            _bar.ValueChanged += delegate { Invalidate(); };
            Controls.Add(_bar);
        }

        public int PaddingX { get { return Theme.S(20); } }
        public int LabelWidth { get { return Theme.S(102); } }
        public int GapX { get { return Theme.S(14); } }

        /// <summary>去掉滚动条后可用于排版的宽度</summary>
        public int ContentWidth { get { return Width - _bar.Width - 1; } }

        public int ValueWidth
        {
            get
            {
                int w = ContentWidth - PaddingX * 2 - LabelWidth - GapX;
                return Math.Max(Theme.S(80), w);
            }
        }

        public void SetRows(List<InfoRow> rows, int contentHeight, string emptyText)
        {
            _rows = rows;
            _contentH = contentHeight;
            _emptyText = emptyText == null ? "" : emptyText;
            _hover = -1;
            LayoutBar(true);
            Invalidate();
        }

        private void LayoutBar(bool resetScroll)
        {
            int barW = SystemInformation.VerticalScrollBarWidth;
            bool need = _contentH > Height;
            _bar.Visible = need;
            _bar.SetBounds(Width - barW, 0, barW, Height);
            if (need)
            {
                _bar.LargeChange = Math.Max(1, Height - Theme.S(10));
                _bar.Maximum = Math.Max(0, _contentH - 1);
                _bar.SmallChange = Theme.S(24);
                if (resetScroll) _bar.Value = 0;
            }
            else
            {
                _bar.Maximum = 0;
                _bar.Value = 0;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutBar(false);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_bar.Visible)
            {
                int v = _bar.Value - Math.Sign(e.Delta) * Theme.S(48);
                int min = _bar.Minimum;
                int max = Math.Max(min, _bar.Maximum - _bar.LargeChange + 1);
                if (v < min) v = min;
                if (v > max) v = max;
                _bar.Value = v;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitTest(e.Y);
            if (idx != _hover)
            {
                _hover = idx;
                Cursor = (idx >= 0 && !_rows[idx].Section) ? Cursors.IBeam : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }

        private int HitTest(int clientY)
        {
            int y = clientY + _bar.Value;
            for (int i = 0; i < _rows.Count; i++)
            {
                InfoRow r = _rows[i];
                if (r.Section) continue;
                if (y >= r.Top && y <= r.Top + r.Height) return i;
            }
            return -1;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int idx = HitTest(e.Y);
            if (idx >= 0) CopyValue(_rows[idx].Value);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right)
            {
                int idx = HitTest(e.Y);
                if (idx >= 0)
                {
                    ContextMenuStrip menu = new ContextMenuStrip();
                    string val = _rows[idx].Value;
                    menu.Items.Add("复制该值", null, delegate { CopyValue(val); });
                    menu.Show(this, e.Location);
                }
            }
        }

        private void CopyValue(string text)
        {
            if (string.IsNullOrEmpty(text) || text == "—") return;
            try { Clipboard.SetText(text); }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush bg = new SolidBrush(Theme.Card))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            Font fk = Theme.F(9.5f);
            Font fs = Theme.FB(8.8f);
            int offset = _bar.Value;
            int padX = PaddingX;
            int labelW = LabelWidth;
            int gap = GapX;
            int valW = ValueWidth;

            g.SetClip(new Rectangle(0, 0, ContentWidth, Height));

            if (_rows.Count == 0)
            {
                if (_emptyText.Length > 0)
                {
                    Theme.Draw(g, _emptyText, Theme.F(9.5f),
                        new Rectangle(padX, Theme.S(18), ContentWidth - padX * 2, Theme.S(40)), Theme.Muted,
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
                }
                g.ResetClip();
                return;
            }

            foreach (InfoRow r in _rows)
            {
                int y = r.Top - offset;
                if (y + r.Height < -Theme.S(30)) continue;
                if (y > Height + Theme.S(30)) break;

                if (r.Section)
                {
                    Theme.Draw(g, r.Key, fs, new Rectangle(padX, y, ContentWidth - padX * 2, r.Height), Theme.Muted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    continue;
                }

                if (r == null) continue;
                int idx = _rows.IndexOf(r);
                if (idx == _hover && !string.IsNullOrEmpty(r.Value) && r.Value != "—")
                {
                    using (SolidBrush hb = new SolidBrush(Theme.Hover))
                    {
                        g.FillRectangle(hb, new Rectangle(padX - Theme.S(6), y - Theme.S(2), ContentWidth - padX * 2 + Theme.S(12), r.Height + Theme.S(4)));
                    }
                }

                Theme.Draw(g, r.Key, fk, new Rectangle(padX, y, labelW, r.Height), Theme.Sub,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, r.Value, fk,
                    new Rectangle(padX + labelW + gap, y, valW, r.Height), r.ValueColor,
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                using (Pen p = new Pen(Theme.Line))
                {
                    g.DrawLine(p, padX, y + r.Height + Theme.S(4), padX + labelW + gap + valW, y + r.Height + Theme.S(4));
                }
            }

            g.ResetClip();
        }
    }

    /// <summary>顶部标题栏</summary>
    internal class HeaderBar : Panel
    {
        public Image Logo;
        public string Title = "网络信息查看器";
        public string Version = "v2.6.1";
        public string RightText = "";

        public HeaderBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Height = Theme.S(62);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Color.White))
            {
                g.FillRectangle(b, ClientRectangle);
            }
            using (Pen p = new Pen(Theme.Border))
            {
                g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            }

            int x = Theme.S(20);
            int cy = Height / 2;
            int iconSize = Theme.S(26);
            if (Logo != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Logo, new Rectangle(x, cy - iconSize / 2, iconSize, iconSize));
            }
            x += iconSize + Theme.S(10);

            Font ft = Theme.FB(13f);
            Size ts = TextRenderer.MeasureText(g, Title, ft);
            Rectangle tr = new Rectangle(x, 0, ts.Width + Theme.S(4), Height);
            Theme.Draw(g, Title, ft, tr, Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            x += ts.Width + Theme.S(9);

            Font fv = Theme.F(8.5f);
            string ver = Version;
            Size vs = TextRenderer.MeasureText(g, ver, fv);
            int chipW = vs.Width + Theme.S(14);
            int chipH = Theme.S(19);
            Rectangle chip = new Rectangle(x, cy - chipH / 2, chipW, chipH);
            using (GraphicsPath path = Theme.Round(chip, Theme.S(9)))
            {
                using (SolidBrush b = new SolidBrush(Theme.Chip))
                {
                    g.FillPath(b, path);
                }
            }
            Theme.Draw(g, ver, fv, chip, Color.FromArgb(90, 100, 115),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            if (!string.IsNullOrEmpty(RightText))
            {
                Rectangle rr = new Rectangle(Width - Theme.S(20) - Theme.S(320), 0, Theme.S(320), Height);
                Theme.Draw(g, RightText, Theme.F(9f), rr, Theme.Muted, Theme.Right);
            }
        }
    }

    /// <summary>右下角网络状态显示</summary>
    internal class StatusView : Panel
    {
        public bool Ok = true;
        public string State = "正常";
        public string Detail = "";
        public bool Busy;

        public StatusView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
        }

        public void SetState(bool ok, string state, string detail, bool busy)
        {
            Ok = ok; State = state; Detail = detail; Busy = busy;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color main = Busy ? Theme.Accent : (Ok ? Theme.Green : Theme.Red);
            Color soft = Busy ? Theme.AccentSoft : (Ok ? Theme.GreenSoft : Theme.RedSoft);

            Font fl = Theme.F(9.5f);
            Font fv = Theme.FB(11f);
            Font fd = Theme.F(8.5f);

            int line1 = Theme.S(26);
            int line2 = Theme.S(20);
            int gap = Theme.S(4);
            int total = line1 + gap + line2;
            int top = (Height - total) / 2;
            if (top < 0) top = 0;

            string label = "网络状态：";
            Size ls = TextRenderer.MeasureText(g, label, fl);
            int dotSize = Theme.S(9);
            int x = 0;
            int dotY = top + (line1 - dotSize) / 2;
            using (SolidBrush halo = new SolidBrush(Color.FromArgb(56, main)))
            {
                g.FillEllipse(halo, x - Theme.S(4), dotY - Theme.S(4), dotSize + Theme.S(8), dotSize + Theme.S(8));
            }
            using (SolidBrush b = new SolidBrush(main))
            {
                g.FillEllipse(b, x, dotY, dotSize, dotSize);
            }
            x += dotSize + Theme.S(9);

            Rectangle lr = new Rectangle(x, top, ls.Width + Theme.S(2), line1);
            Theme.Draw(g, label, fl, lr, Theme.Sub, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            x += ls.Width + Theme.S(4);

            Size vs = TextRenderer.MeasureText(g, State, fv);
            int pillH = Theme.S(24);
            Rectangle pill = new Rectangle(x, top + (line1 - pillH) / 2, vs.Width + Theme.S(18), pillH);
            using (GraphicsPath path = Theme.Round(pill, Theme.S(6)))
            {
                using (SolidBrush b = new SolidBrush(soft))
                {
                    g.FillPath(b, path);
                }
            }
            Theme.Draw(g, State, fv, pill, main,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            if (!string.IsNullOrEmpty(Detail))
            {
                Rectangle dr = new Rectangle(Theme.S(18), top + line1 + gap, Width - Theme.S(18), line2);
                Theme.Draw(g, Detail, fd, dr, Theme.Muted, Theme.Left);
            }
        }
    }
}

