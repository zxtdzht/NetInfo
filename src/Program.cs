using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace NetInfo
{
    internal static class AppRes
    {
        private static Stream Open(string name)
        {
            try
            {
                return typeof(AppRes).Assembly.GetManifestResourceStream(name);
            }
            catch { return null; }
        }

        public static Icon LoadFormIcon()
        {
            try
            {
                using (Stream s = Open("NetInfo.icon"))
                {
                    if (s != null) return new Icon(s, new Size(32, 32));
                }
            }
            catch { }
            return SystemIcons.Application;
        }

        public static Image Logo(int size)
        {
            try
            {
                using (Stream s = Open("NetInfo.png"))
                {
                    if (s == null) return null;
                    using (Image img = Image.FromStream(s))
                    {
                        return new Bitmap(img, new Size(size, size));
                    }
                }
            }
            catch { }
            return null;
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                MessageBox.Show("程序出现异常：" + e.Exception.Message, "网络信息查看器",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            Theme.Init();

            // 管理员进程：执行网络还原
            if (args != null && args.Length >= 2 && string.Equals(args[0], "/restore", StringComparison.OrdinalIgnoreCase))
            {
                int code = 1;
                try { code = RestoreRunner.RunElevated(args[1]); }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "网络还原", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                Environment.Exit(code);
                return;
            }

            Application.Run(new MainForm());
        }
    }
}