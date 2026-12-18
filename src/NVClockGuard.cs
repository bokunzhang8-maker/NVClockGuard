using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace NVClockGuard
{
    static class Program
    {
        public const string AppName = "NVClockGuard";
        public const string AppVersion = "v1.0";
        public const string TaskName = "NVClockGuard_AutoLock";
        public const string LegacyTaskName = "RTX4060_AutoLock_1560MHz";
        public const int MinClock = 210;
        public const int DefaultMaxClock = 1560;

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        public static string ExePath
        {
            get { return Process.GetCurrentProcess().MainModule.FileName; }
        }

        public static string LogPath
        {
            get { return Path.Combine(Path.GetDirectoryName(ExePath), "nvclockguard.log"); }
        }

        public static string NvidiaSmiPath
        {
            get
            {
                string p = @"C:\Windows\System32\nvidia-smi.exe";
                return File.Exists(p) ? p : "nvidia-smi";
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--apply", StringComparison.OrdinalIgnoreCase))
                    {
                        int target = DefaultMaxClock;
                        if (i + 1 < args.Length)
                        {
                            int parsed;
                            if (int.TryParse(args[i + 1], out parsed) && parsed >= 450 && parsed <= 4000)
                            {
                                target = parsed;
                            }
                        }
                        return RunSilentApply(target, 8, 5000);
                    }
                    if (string.Equals(args[i], "--reset", StringComparison.OrdinalIgnoreCase))
                    {
                        string outText;
                        int code = RunProcess(NvidiaSmiPath, "-rgc", out outText, 10000);
                        AppendLog(code == 0 ? "RESET OK (--reset)" : ("RESET FAIL: " + outText));
                        return code;
                    }
                }
            }

            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        public static int RunSilentApply(int maxClock, int maxRetries, int retryDelayMs)
        {
            string lastOut = "";
            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                int code = RunProcess(NvidiaSmiPath, string.Format("-lgc {0},{1}", MinClock, maxClock), out lastOut, 10000);
                if (code == 0)
                {
                    Thread.Sleep(650);
                    string live;
                    RunProcess(NvidiaSmiPath, "--query-gpu=clocks.gr,temperature.gpu,power.draw --format=csv,noheader", out live, 6000);
                    AppendLog(string.Format("OK: Locked {0}-{1} MHz | Live: {2}", MinClock, maxClock, live.Trim()));
                    return 0;
                }
                if (attempt < maxRetries)
                {
                    Thread.Sleep(retryDelayMs);
                }
            }
            AppendLog(string.Format("FAIL: Could not lock {0}-{1} MHz after {2} tries | {3}", MinClock, maxClock, maxRetries, lastOut.Trim()));
            return 1;
        }

        public static int RegisterAutoLockTask(int maxClock, out string output)
        {
            output = "";
            string tempXml = Path.Combine(Path.GetTempPath(), "nvclockguard_task_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                // Clean legacy task name if present so there are never duplicate tasks
                string ignoreOut;
                RunProcess("schtasks.exe", string.Format("/Delete /TN \"{0}\" /F", LegacyTaskName), out ignoreOut, 5000);

                string escapedCmd = SecurityElement.Escape(ExePath);
                string xml =
                    "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                    "<Task version=\"1.3\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                    "  <RegistrationInfo>\r\n" +
                    "    <Description>NVClockGuard auto-lock NVIDIA GPU max clock to " + maxClock + " MHz at boot, logon, and sleep wake</Description>\r\n" +
                    "  </RegistrationInfo>\r\n" +
                    "  <Triggers>\r\n" +
                    "    <BootTrigger>\r\n" +
                    "      <Enabled>true</Enabled>\r\n" +
                    "      <Delay>PT10S</Delay>\r\n" +
                    "    </BootTrigger>\r\n" +
                    "    <LogonTrigger>\r\n" +
                    "      <Enabled>true</Enabled>\r\n" +
                    "      <Delay>PT5S</Delay>\r\n" +
                    "    </LogonTrigger>\r\n" +
                    "    <EventTrigger>\r\n" +
                    "      <Enabled>true</Enabled>\r\n" +
                    "      <Subscription>&lt;QueryList&gt;&lt;Query Id=\"0\" Path=\"System\"&gt;&lt;Select Path=\"System\"&gt;*[System[(Provider[@Name=\"Microsoft-Windows-Power-Troubleshooter\"] and EventID=1) or (Provider[@Name=\"Microsoft-Windows-Kernel-Power\"] and EventID=507)]]&lt;/Select&gt;&lt;/Query&gt;&lt;/QueryList&gt;</Subscription>\r\n" +
                    "      <Delay>PT5S</Delay>\r\n" +
                    "    </EventTrigger>\r\n" +
                    "  </Triggers>\r\n" +
                    "  <Principals>\r\n" +
                    "    <Principal id=\"Author\">\r\n" +
                    "      <UserId>S-1-5-18</UserId>\r\n" +
                    "      <RunLevel>HighestAvailable</RunLevel>\r\n" +
                    "    </Principal>\r\n" +
                    "  </Principals>\r\n" +
                    "  <Settings>\r\n" +
                    "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                    "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                    "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                    "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                    "    <StartWhenAvailable>true</StartWhenAvailable>\r\n" +
                    "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
                    "    <IdleSettings>\r\n" +
                    "      <Duration>PT10M</Duration>\r\n" +
                    "      <WaitTimeout>PT1H</WaitTimeout>\r\n" +
                    "      <StopOnIdleEnd>false</StopOnIdleEnd>\r\n" +
                    "      <RestartOnIdle>false</RestartOnIdle>\r\n" +
                    "    </IdleSettings>\r\n" +
                    "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
                    "    <Enabled>true</Enabled>\r\n" +
                    "    <Hidden>false</Hidden>\r\n" +
                    "    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n" +
                    "    <DisallowStartOnRemoteAppSession>false</DisallowStartOnRemoteAppSession>\r\n" +
                    "    <UseUnifiedSchedulingEngine>true</UseUnifiedSchedulingEngine>\r\n" +
                    "    <WakeToRun>false</WakeToRun>\r\n" +
                    "    <ExecutionTimeLimit>PT5M</ExecutionTimeLimit>\r\n" +
                    "    <Priority>7</Priority>\r\n" +
                    "  </Settings>\r\n" +
                    "  <Actions Context=\"Author\">\r\n" +
                    "    <Exec>\r\n" +
                    "      <Command>" + escapedCmd + "</Command>\r\n" +
                    "      <Arguments>--apply " + maxClock + "</Arguments>\r\n" +
                    "    </Exec>\r\n" +
                    "  </Actions>\r\n" +
                    "</Task>\r\n";

                File.WriteAllText(tempXml, xml, Encoding.Unicode);
                return RunProcess("schtasks.exe", string.Format("/Create /TN \"{0}\" /XML \"{1}\" /F", TaskName, tempXml), out output, 10000);
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return -1;
            }
            finally
            {
                try { if (File.Exists(tempXml)) File.Delete(tempXml); } catch { }
            }
        }

        public static int RunProcess(string fileName, string arguments, out string output, int timeoutMs)
        {
            output = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = fileName;
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardInput = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                StringBuilder sb = new StringBuilder();
                object sync = new object();

                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null)
                        {
                            lock (sync) { sb.AppendLine(e.Data); }
                        }
                    };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null)
                        {
                            lock (sync) { sb.AppendLine(e.Data); }
                        }
                    };

                    p.Start();
                    try { p.StandardInput.Close(); } catch { }
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();

                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        output = "Process timed out.";
                        return -1;
                    }
                    p.WaitForExit();
                    lock (sync) { output = sb.ToString().Trim(); }
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return -1;
            }
        }

        public static void AppendLog(string message)
        {
            try
            {
                string line = string.Format("[{0}] {1}{2}", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), message, Environment.NewLine);
                File.AppendAllText(LogPath, line, Encoding.UTF8);
            }
            catch { }
        }
    }

    static class GfxHelper
    {
        public static GraphicsPath CreateRoundRect(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    class RoundedCard : Panel
    {
        public int CornerRadius { get; set; }
        public Color FillColor { get; set; }
        public Color BorderColor { get; set; }

        public RoundedCard()
        {
            CornerRadius = 12;
            FillColor = Color.FromArgb(22, 27, 34);
            BorderColor = Color.FromArgb(38, 45, 56);
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.BackColor = Color.FromArgb(13, 17, 23);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            using (GraphicsPath path = GfxHelper.CreateRoundRect(rect, CornerRadius))
            using (SolidBrush fill = new SolidBrush(FillColor))
            using (Pen border = new Pen(BorderColor, 1f))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }
        }
    }

    class StatusBadge : Control
    {
        public Color DotColor { get; set; }
        public Color PillBg { get; set; }
        public Color PillBorder { get; set; }
        public Color PillText { get; set; }

        public StatusBadge()
        {
            DotColor = Color.FromArgb(139, 148, 158);
            PillBg = Color.FromArgb(28, 35, 45);
            PillBorder = Color.FromArgb(48, 54, 61);
            PillText = Color.FromArgb(201, 209, 217);
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.BackColor = Color.FromArgb(13, 17, 23);
        }

        public void SetState(string text, Color dot, Color bg, Color border, Color fg)
        {
            this.Text = text;
            DotColor = dot;
            PillBg = bg;
            PillBorder = border;
            PillText = fg;
            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            using (GraphicsPath path = GfxHelper.CreateRoundRect(r, this.Height / 2))
            using (SolidBrush bg = new SolidBrush(PillBg))
            using (Pen border = new Pen(PillBorder, 1f))
            {
                e.Graphics.FillPath(bg, path);
                e.Graphics.DrawPath(border, path);
            }
            int dotSize = 8;
            int dotY = (this.Height - dotSize) / 2;
            using (SolidBrush db = new SolidBrush(DotColor))
            {
                e.Graphics.FillEllipse(db, 11, dotY, dotSize, dotSize);
            }
            Rectangle textRect = new Rectangle(24, 0, this.Width - 30, this.Height);
            TextRenderer.DrawText(e.Graphics, this.Text, this.Font, textRect, PillText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    class MetricTile : Control
    {
        public string Caption { get; set; }
        public string ValueText { get; set; }
        public string SubText { get; set; }
        public Color ValueColor { get; set; }
        public Color BarColor { get; set; }
        public float Progress { get; set; }

        public MetricTile()
        {
            Caption = "";
            ValueText = "--";
            SubText = "";
            ValueColor = Color.FromArgb(240, 246, 252);
            BarColor = Color.FromArgb(34, 197, 94);
            Progress = 0f;
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.BackColor = Color.FromArgb(13, 17, 23);
        }

        public void UpdateMetric(string val, string sub, float progress, Color valColor, Color barColor)
        {
            ValueText = val;
            SubText = sub;
            Progress = Math.Max(0f, Math.Min(1f, progress));
            ValueColor = valColor;
            BarColor = barColor;
            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle r = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            using (GraphicsPath path = GfxHelper.CreateRoundRect(r, 12))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(22, 27, 34)))
            using (Pen border = new Pen(Color.FromArgb(38, 45, 56), 1f))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }

            int pad = 14;
            using (Font fCap = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular))
            using (Font fVal = new Font("Consolas", 16f, FontStyle.Bold))
            using (Font fSub = new Font("Microsoft YaHei UI", 7.8f, FontStyle.Regular))
            {
                TextRenderer.DrawText(g, Caption, fCap, new Rectangle(pad, 10, this.Width - pad * 2, 20),
                    Color.FromArgb(139, 148, 158), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

                TextRenderer.DrawText(g, ValueText, fVal, new Rectangle(pad, 34, this.Width - pad * 2, 30),
                    ValueColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

                TextRenderer.DrawText(g, SubText, fSub, new Rectangle(pad, 66, this.Width - pad * 2, 18),
                    Color.FromArgb(110, 118, 129), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }

            int barY = this.Height - 16;
            int barH = 6;
            int barW = this.Width - pad * 2;
            Rectangle trackRect = new Rectangle(pad, barY, barW, barH);
            using (GraphicsPath tPath = GfxHelper.CreateRoundRect(trackRect, 3))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(13, 17, 23)))
            {
                g.FillPath(tb, tPath);
            }

            int fillW = (int)(barW * Progress);
            if (fillW >= 6)
            {
                Rectangle fillRect = new Rectangle(pad, barY, fillW, barH);
                using (GraphicsPath fPath = GfxHelper.CreateRoundRect(fillRect, 3))
                using (SolidBrush fb = new SolidBrush(BarColor))
                {
                    g.FillPath(fb, fPath);
                }
            }
        }
    }

    class ModernSlider : Control
    {
        private int _min = 900;
        private int _max = 3105;
        private int _step = 15;
        private int _val = 1560;
        private bool _dragging = false;
        private bool _hover = false;

        public event EventHandler ValueChanged;

        public int Minimum { get { return _min; } set { _min = value; Invalidate(); } }
        public int Maximum { get { return _max; } set { _max = value; Invalidate(); } }
        public int Step { get { return _step; } set { _step = Math.Max(1, value); } }

        public int Value
        {
            get { return _val; }
            set
            {
                int snapped = Snap(value);
                if (snapped != _val)
                {
                    _val = snapped;
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
                }
            }
        }

        public ModernSlider()
        {
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            this.BackColor = Color.FromArgb(22, 27, 34);
            this.Cursor = Cursors.Hand;
        }

        private int Snap(int v)
        {
            if (v < _min) v = _min;
            if (v > _max) v = _max;
            int offset = (int)Math.Round((double)(v - _min) / _step) * _step;
            int res = _min + offset;
            if (res < _min) res = _min;
            if (res > _max) res = _max;
            return res;
        }

        private void UpdateFromMouse(int x)
        {
            int pad = 10;
            int usable = Math.Max(1, this.Width - pad * 2);
            double ratio = (double)(x - pad) / usable;
            if (ratio < 0) ratio = 0;
            if (ratio > 1) ratio = 1;
            int raw = _min + (int)Math.Round(ratio * (_max - _min));
            this.Value = raw;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!this.Enabled) return;
            this.Focus();
            _dragging = true;
            UpdateFromMouse(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging && this.Enabled) UpdateFromMouse(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(this.BackColor);

            int pad = 10;
            int trackH = 6;
            int trackY = (this.Height - trackH) / 2;
            int trackW = Math.Max(10, this.Width - pad * 2);

            Rectangle trackRect = new Rectangle(pad, trackY, trackW, trackH);
            using (GraphicsPath tp = GfxHelper.CreateRoundRect(trackRect, 3))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(13, 17, 23)))
            {
                g.FillPath(tb, tp);
            }

            double ratio = (_max > _min) ? (double)(_val - _min) / (_max - _min) : 0;
            int thumbX = pad + (int)Math.Round(ratio * trackW);
            int fillW = Math.Max(0, thumbX - pad);

            Color activeColor = this.Enabled ? Color.FromArgb(34, 197, 94) : Color.FromArgb(75, 85, 99);
            if (fillW >= 4)
            {
                Rectangle fillRect = new Rectangle(pad, trackY, fillW, trackH);
                using (GraphicsPath fp = GfxHelper.CreateRoundRect(fillRect, 3))
                using (SolidBrush fb = new SolidBrush(activeColor))
                {
                    g.FillPath(fb, fp);
                }
            }

            int thumbD = (_hover || _dragging) ? 18 : 16;
            int tx = thumbX - thumbD / 2;
            int ty = (this.Height - thumbD) / 2;

            if (_hover || _dragging)
            {
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(55, 34, 197, 94)))
                {
                    g.FillEllipse(glow, tx - 4, ty - 4, thumbD + 8, thumbD + 8);
                }
            }

            using (SolidBrush outer = new SolidBrush(Color.FromArgb(240, 246, 252)))
            using (SolidBrush inner = new SolidBrush(activeColor))
            {
                g.FillEllipse(outer, tx, ty, thumbD, thumbD);
                g.FillEllipse(inner, tx + 3, ty + 3, thumbD - 6, thumbD - 6);
            }
        }
    }

    class PillButton : Control
    {
        public int CornerRadius { get; set; }
        public Color NormalBg { get; set; }
        public Color HoverBg { get; set; }
        public Color PressBg { get; set; }
        public Color BorderColor { get; set; }
        public Color ActiveBorderColor { get; set; }
        public Color TextColor { get; set; }
        public bool IsActive { get; set; }

        private bool _hover = false;
        private bool _pressed = false;

        public PillButton()
        {
            CornerRadius = 9;
            NormalBg = Color.FromArgb(33, 38, 45);
            HoverBg = Color.FromArgb(48, 54, 61);
            PressBg = Color.FromArgb(22, 27, 34);
            BorderColor = Color.FromArgb(48, 54, 61);
            ActiveBorderColor = Color.FromArgb(34, 197, 94);
            TextColor = Color.FromArgb(240, 246, 252);
            IsActive = false;
            this.Cursor = Cursors.Hand;
            this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (this.Parent != null)
            {
                Color pBg = this.Parent.BackColor;
                RoundedCard rc = this.Parent as RoundedCard;
                if (rc != null) pBg = rc.FillColor;
                g.Clear(pBg);
            }

            Color bg = NormalBg;
            Color fg = TextColor;
            Color bd = IsActive ? ActiveBorderColor : BorderColor;
            if (!this.Enabled)
            {
                bg = Color.FromArgb(30, 35, 42);
                fg = Color.FromArgb(100, 110, 122);
                bd = Color.FromArgb(42, 48, 56);
            }
            else if (_pressed) bg = PressBg;
            else if (_hover) bg = HoverBg;

            Rectangle r = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            using (GraphicsPath path = GfxHelper.CreateRoundRect(r, CornerRadius))
            using (SolidBrush fill = new SolidBrush(bg))
            using (Pen pen = new Pen(bd, IsActive ? 1.5f : 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            TextRenderer.DrawText(g, this.Text, this.Font, r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    public class MainForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private Label lblGpuName;
        private StatusBadge badgeState;
        private MetricTile tileClock;
        private MetricTile tileTemp;
        private MetricTile tilePower;
        private Panel dotTask;
        private Label lblTaskStatus;

        private Label lblTargetClockVal;
        private Label lblTargetPct;
        private PillButton btnMinus;
        private PillButton btnPlus;
        private ModernSlider sliderClock;
        private PillButton[] presetBtns = new PillButton[4];
        private int[] presetValues = new int[] { 1410, 1560, 1680, 1800 };

        private PillButton btnInstallLock;
        private PillButton btnResetOnce;
        private PillButton btnUninstall;
        private Label lblStatusBar;
        private LinkLabel lnkLog;

        private System.Windows.Forms.Timer refreshTimer;
        private volatile bool isPolling = false;
        private volatile bool isBusy = false;

        private int detectedMaxClock = 3105;
        private double detectedDefaultTdp = 115.0;
        private int lastLockedTarget = -1;

        public MainForm()
        {
            InitializeUi();
            ApplyDarkChrome();
            DetectGpuCapabilitiesAsync();
            CheckTaskStatusAsync();
            PollGpuAsync();

            refreshTimer = new System.Windows.Forms.Timer();
            refreshTimer.Interval = 2000;
            refreshTimer.Tick += delegate { PollGpuAsync(); };
            refreshTimer.Start();
        }

        private void ApplyDarkChrome()
        {
            try
            {
                Icon ico = Icon.ExtractAssociatedIcon(Program.ExePath);
                if (ico != null) this.Icon = ico;
            }
            catch { }

            this.HandleCreated += delegate
            {
                try
                {
                    int dark = 1;
                    if (DwmSetWindowAttribute(this.Handle, 20, ref dark, 4) != 0)
                    {
                        DwmSetWindowAttribute(this.Handle, 19, ref dark, 4);
                    }
                    int round = 2; // DWMWCP_ROUND
                    DwmSetWindowAttribute(this.Handle, 33, ref round, 4);
                }
                catch { }
            };
        }

        private void InitializeUi()
        {
            this.Text = Program.AppName;
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(13, 17, 23);
            this.ForeColor = Color.FromArgb(240, 246, 252);
            this.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular);
            this.AutoScaleMode = AutoScaleMode.Font;
            this.DoubleBuffered = true;
            this.ClientSize = new Size(580, 566);

            // Header
            Label lblBrand = new Label();
            lblBrand.Text = Program.AppName;
            lblBrand.Font = new Font("Segoe UI", 16f, FontStyle.Bold);
            lblBrand.ForeColor = Color.FromArgb(240, 246, 252);
            lblBrand.AutoSize = true;
            lblBrand.Location = new Point(22, 14);
            this.Controls.Add(lblBrand);

            Label lblVer = new Label();
            lblVer.Text = Program.AppVersion;
            lblVer.Font = new Font("Consolas", 8.5f, FontStyle.Bold);
            lblVer.ForeColor = Color.FromArgb(34, 197, 94);
            lblVer.BackColor = Color.FromArgb(20, 42, 32);
            lblVer.TextAlign = ContentAlignment.MiddleCenter;
            lblVer.Location = new Point(192, 22);
            lblVer.Size = new Size(42, 20);
            this.Controls.Add(lblVer);

            lblGpuName = new Label();
            lblGpuName.Text = "正在检测 NVIDIA 独立显卡...";
            lblGpuName.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular);
            lblGpuName.ForeColor = Color.FromArgb(139, 148, 158);
            lblGpuName.Location = new Point(23, 47);
            lblGpuName.Size = new Size(375, 20);
            lblGpuName.AutoEllipsis = true;
            this.Controls.Add(lblGpuName);

            badgeState = new StatusBadge();
            badgeState.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            badgeState.Location = new Point(416, 22);
            badgeState.Size = new Size(142, 30);
            badgeState.SetState("检测状态中...", Color.FromArgb(139, 148, 158),
                Color.FromArgb(28, 35, 45), Color.FromArgb(48, 54, 61), Color.FromArgb(201, 209, 217));
            this.Controls.Add(badgeState);

            Panel divider = new Panel();
            divider.BackColor = Color.FromArgb(33, 38, 45);
            divider.Location = new Point(22, 76);
            divider.Size = new Size(536, 1);
            this.Controls.Add(divider);

            // 3 Live Telemetry Metric Tiles
            tileClock = new MetricTile();
            tileClock.Caption = "核心频率";
            tileClock.Location = new Point(22, 90);
            tileClock.Size = new Size(170, 110);
            this.Controls.Add(tileClock);

            tileTemp = new MetricTile();
            tileTemp.Caption = "显卡温度";
            tileTemp.Location = new Point(205, 90);
            tileTemp.Size = new Size(170, 110);
            this.Controls.Add(tileTemp);

            tilePower = new MetricTile();
            tilePower.Caption = "实时功耗";
            tilePower.Location = new Point(388, 90);
            tilePower.Size = new Size(170, 110);
            this.Controls.Add(tilePower);

            // Auto-Lock Task Status Bar Card
            RoundedCard cardTask = new RoundedCard();
            cardTask.Location = new Point(22, 212);
            cardTask.Size = new Size(536, 40);
            cardTask.CornerRadius = 10;
            this.Controls.Add(cardTask);

            dotTask = new Panel();
            dotTask.Size = new Size(8, 8);
            dotTask.Location = new Point(16, 16);
            dotTask.BackColor = Color.FromArgb(139, 148, 158);
            dotTask.Paint += delegate(object s, PaintEventArgs pe)
            {
                pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                pe.Graphics.Clear(cardTask.FillColor);
                using (SolidBrush b = new SolidBrush(dotTask.BackColor))
                {
                    pe.Graphics.FillEllipse(b, 0, 0, 7, 7);
                }
            };
            cardTask.Controls.Add(dotTask);

            lblTaskStatus = new Label();
            lblTaskStatus.Text = "开机自动锁频任务：检测中...";
            lblTaskStatus.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular);
            lblTaskStatus.ForeColor = Color.FromArgb(139, 148, 158);
            lblTaskStatus.BackColor = cardTask.FillColor;
            lblTaskStatus.Location = new Point(32, 10);
            lblTaskStatus.Size = new Size(490, 20);
            lblTaskStatus.AutoEllipsis = true;
            cardTask.Controls.Add(lblTaskStatus);

            // Frequency Control Card
            RoundedCard cardFreq = new RoundedCard();
            cardFreq.Location = new Point(22, 264);
            cardFreq.Size = new Size(536, 134);
            cardFreq.CornerRadius = 12;
            this.Controls.Add(cardFreq);

            Label lblFreqTitle = new Label();
            lblFreqTitle.Text = "目标最高频率上限";
            lblFreqTitle.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            lblFreqTitle.ForeColor = Color.FromArgb(230, 237, 243);
            lblFreqTitle.BackColor = cardFreq.FillColor;
            lblFreqTitle.AutoSize = true;
            lblFreqTitle.Location = new Point(16, 16);
            cardFreq.Controls.Add(lblFreqTitle);

            btnMinus = CreateStepButton("-15", 268, 12, 46, 28, cardFreq);
            btnMinus.Click += delegate { sliderClock.Value = sliderClock.Value - 15; };

            lblTargetClockVal = new Label();
            lblTargetClockVal.Text = "1560 MHz";
            lblTargetClockVal.Font = new Font("Consolas", 13.5f, FontStyle.Bold);
            lblTargetClockVal.ForeColor = Color.FromArgb(34, 197, 94);
            lblTargetClockVal.BackColor = cardFreq.FillColor;
            lblTargetClockVal.TextAlign = ContentAlignment.MiddleCenter;
            lblTargetClockVal.Location = new Point(318, 11);
            lblTargetClockVal.Size = new Size(102, 30);
            cardFreq.Controls.Add(lblTargetClockVal);

            btnPlus = CreateStepButton("+15", 424, 12, 46, 28, cardFreq);
            btnPlus.Click += delegate { sliderClock.Value = sliderClock.Value + 15; };

            lblTargetPct = new Label();
            lblTargetPct.Text = "50%";
            lblTargetPct.Font = new Font("Consolas", 9.5f, FontStyle.Bold);
            lblTargetPct.ForeColor = Color.FromArgb(139, 148, 158);
            lblTargetPct.BackColor = cardFreq.FillColor;
            lblTargetPct.TextAlign = ContentAlignment.MiddleRight;
            lblTargetPct.Location = new Point(474, 15);
            lblTargetPct.Size = new Size(46, 22);
            cardFreq.Controls.Add(lblTargetPct);

            sliderClock = new ModernSlider();
            sliderClock.Minimum = 900;
            sliderClock.Maximum = detectedMaxClock;
            sliderClock.Step = 15;
            sliderClock.Value = Program.DefaultMaxClock;
            sliderClock.Location = new Point(16, 50);
            sliderClock.Size = new Size(504, 28);
            sliderClock.ValueChanged += delegate { SyncClockReadout(); };
            cardFreq.Controls.Add(sliderClock);

            string[] labels = new string[] { "1410 低温", "1560 推荐", "1680 均衡", "1800 性能" };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                PillButton pb = new PillButton();
                pb.Text = labels[i];
                pb.Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular);
                pb.CornerRadius = 8;
                pb.Location = new Point(16 + i * 128, 88);
                pb.Size = new Size(118, 30);
                pb.NormalBg = Color.FromArgb(28, 35, 45);
                pb.HoverBg = Color.FromArgb(38, 48, 62);
                pb.PressBg = Color.FromArgb(20, 26, 34);
                pb.BorderColor = Color.FromArgb(48, 54, 61);
                pb.ActiveBorderColor = Color.FromArgb(34, 197, 94);
                pb.TextColor = Color.FromArgb(201, 209, 217);
                pb.Click += delegate { sliderClock.Value = presetValues[idx]; };
                cardFreq.Controls.Add(pb);
                presetBtns[i] = pb;
            }
            SyncClockReadout();

            // 3-in-1 Action Buttons
            btnInstallLock = new PillButton();
            btnInstallLock.Text = "开启开机自动锁频  并立即生效";
            btnInstallLock.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            btnInstallLock.CornerRadius = 10;
            btnInstallLock.Location = new Point(22, 412);
            btnInstallLock.Size = new Size(536, 48);
            btnInstallLock.NormalBg = Color.FromArgb(22, 163, 74);
            btnInstallLock.HoverBg = Color.FromArgb(34, 197, 94);
            btnInstallLock.PressBg = Color.FromArgb(21, 128, 61);
            btnInstallLock.BorderColor = Color.FromArgb(34, 197, 94);
            btnInstallLock.TextColor = Color.White;
            btnInstallLock.Click += BtnInstallLock_Click;
            this.Controls.Add(btnInstallLock);

            btnResetOnce = new PillButton();
            btnResetOnce.Text = "恢复默认满血（仅本次）";
            btnResetOnce.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            btnResetOnce.CornerRadius = 10;
            btnResetOnce.Location = new Point(22, 470);
            btnResetOnce.Size = new Size(262, 42);
            btnResetOnce.NormalBg = Color.FromArgb(33, 38, 45);
            btnResetOnce.HoverBg = Color.FromArgb(48, 54, 61);
            btnResetOnce.PressBg = Color.FromArgb(22, 27, 34);
            btnResetOnce.BorderColor = Color.FromArgb(56, 64, 74);
            btnResetOnce.TextColor = Color.FromArgb(230, 237, 243);
            btnResetOnce.Click += BtnResetOnce_Click;
            this.Controls.Add(btnResetOnce);

            btnUninstall = new PillButton();
            btnUninstall.Text = "取消开机自启并恢复默认";
            btnUninstall.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            btnUninstall.CornerRadius = 10;
            btnUninstall.Location = new Point(296, 470);
            btnUninstall.Size = new Size(262, 42);
            btnUninstall.NormalBg = Color.FromArgb(45, 22, 26);
            btnUninstall.HoverBg = Color.FromArgb(68, 28, 34);
            btnUninstall.PressBg = Color.FromArgb(35, 16, 20);
            btnUninstall.BorderColor = Color.FromArgb(127, 29, 29);
            btnUninstall.TextColor = Color.FromArgb(252, 165, 165);
            btnUninstall.Click += BtnUninstall_Click;
            this.Controls.Add(btnUninstall);

            // Footer
            lblStatusBar = new Label();
            lblStatusBar.Text = "仅限制 NVIDIA 独显频率上限 · 不影响 CPU 睿频与科学计算";
            lblStatusBar.Font = new Font("Microsoft YaHei UI", 8.3f, FontStyle.Regular);
            lblStatusBar.ForeColor = Color.FromArgb(139, 148, 158);
            lblStatusBar.Location = new Point(22, 528);
            lblStatusBar.Size = new Size(455, 22);
            lblStatusBar.AutoEllipsis = true;
            this.Controls.Add(lblStatusBar);

            lnkLog = new LinkLabel();
            lnkLog.Text = "查看日志";
            lnkLog.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            lnkLog.LinkColor = Color.FromArgb(88, 166, 255);
            lnkLog.ActiveLinkColor = Color.FromArgb(121, 192, 255);
            lnkLog.VisitedLinkColor = Color.FromArgb(88, 166, 255);
            lnkLog.LinkBehavior = LinkBehavior.HoverUnderline;
            lnkLog.AutoSize = true;
            lnkLog.Location = new Point(496, 528);
            lnkLog.LinkClicked += LnkLog_LinkClicked;
            this.Controls.Add(lnkLog);
        }

        private PillButton CreateStepButton(string text, int x, int y, int w, int h, Control parent)
        {
            PillButton b = new PillButton();
            b.Text = text;
            b.Font = new Font("Consolas", 9.5f, FontStyle.Bold);
            b.CornerRadius = 7;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.NormalBg = Color.FromArgb(28, 35, 45);
            b.HoverBg = Color.FromArgb(42, 52, 66);
            b.PressBg = Color.FromArgb(18, 24, 32);
            b.BorderColor = Color.FromArgb(48, 54, 61);
            b.TextColor = Color.FromArgb(201, 209, 217);
            parent.Controls.Add(b);
            return b;
        }

        private void SyncClockReadout()
        {
            int v = sliderClock.Value;
            lblTargetClockVal.Text = v + " MHz";
            int pct = (detectedMaxClock > 0) ? (int)Math.Round(100.0 * v / detectedMaxClock) : 50;
            lblTargetPct.Text = pct + "%";

            for (int i = 0; i < presetBtns.Length; i++)
            {
                bool active = (v == presetValues[i]);
                presetBtns[i].IsActive = active;
                presetBtns[i].NormalBg = active ? Color.FromArgb(20, 48, 34) : Color.FromArgb(28, 35, 45);
                presetBtns[i].TextColor = active ? Color.FromArgb(74, 222, 128) : Color.FromArgb(201, 209, 217);
                presetBtns[i].Invalidate();
            }
        }

        private void SetBusy(bool busy, string statusText, Color statusColor)
        {
            isBusy = busy;
            btnInstallLock.Enabled = !busy;
            btnResetOnce.Enabled = !busy;
            btnUninstall.Enabled = !busy;
            sliderClock.Enabled = !busy;
            btnMinus.Enabled = !busy;
            btnPlus.Enabled = !busy;
            for (int i = 0; i < presetBtns.Length; i++) presetBtns[i].Enabled = !busy;
            lblStatusBar.Text = statusText;
            lblStatusBar.ForeColor = statusColor;
        }

        private void SafeUi(Action action)
        {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            try { this.BeginInvoke(action); } catch { }
        }

        private int Snap15(double raw)
        {
            return (int)Math.Round(raw / 15.0) * 15;
        }

        private void DetectGpuCapabilitiesAsync()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string outText;
                int code = Program.RunProcess(Program.NvidiaSmiPath,
                    "--query-gpu=name,clocks.max.graphics,power.default_limit --format=csv,noheader", out outText, 6000);
                if (code == 0 && !string.IsNullOrEmpty(outText))
                {
                    string[] parts = outText.Split(',');
                    string name = parts.Length > 0 ? parts[0].Trim() : "NVIDIA GPU";
                    int maxClk = 3105;
                    if (parts.Length > 1)
                    {
                        Match m = Regex.Match(parts[1], @"\d+");
                        if (m.Success) int.TryParse(m.Value, out maxClk);
                    }
                    double tdp = 115.0;
                    if (parts.Length > 2)
                    {
                        Match m2 = Regex.Match(parts[2], @"\d+(\.\d+)?");
                        if (m2.Success) double.TryParse(m2.Value, out tdp);
                    }
                    if (maxClk < 1200) maxClk = 2100;
                    if (tdp < 20) tdp = 100.0;

                    int p0 = Snap15(maxClk * 0.45);
                    int p1 = Snap15(maxClk * 0.50);
                    int p2 = Snap15(maxClk * 0.54);
                    int p3 = Snap15(maxClk * 0.58);

                    SafeUi(delegate
                    {
                        detectedMaxClock = maxClk;
                        detectedDefaultTdp = tdp;
                        lblGpuName.Text = name;
                        sliderClock.Maximum = maxClk;
                        sliderClock.Minimum = Math.Min(900, p0 - 150);

                        presetValues = new int[] { p0, p1, p2, p3 };
                        presetBtns[0].Text = p0 + " 低温";
                        presetBtns[1].Text = p1 + " 推荐";
                        presetBtns[2].Text = p2 + " 均衡";
                        presetBtns[3].Text = p3 + " 性能";

                        if (lastLockedTarget > 0)
                        {
                            sliderClock.Value = lastLockedTarget;
                        }
                        else
                        {
                            sliderClock.Value = p1;
                        }
                        SyncClockReadout();
                    });
                }
                else
                {
                    SafeUi(delegate { lblGpuName.Text = "未检测到 NVIDIA 显卡或驱动未就绪"; });
                }
            });
        }

        private void PollGpuAsync()
        {
            if (isPolling) return;
            isPolling = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string outText;
                    int code = Program.RunProcess(Program.NvidiaSmiPath,
                        "--query-gpu=clocks.gr,temperature.gpu,power.draw --format=csv,noheader", out outText, 5000);
                    if (code == 0 && !string.IsNullOrEmpty(outText))
                    {
                        string[] parts = outText.Split(',');
                        if (parts.Length >= 3)
                        {
                            string clkStr = parts[0].Trim();
                            string tmpRaw = parts[1].Trim();
                            string pwrStr = parts[2].Trim();

                            int clkVal = 0;
                            Match mc = Regex.Match(clkStr, @"\d+");
                            if (mc.Success) int.TryParse(mc.Value, out clkVal);

                            int tmpVal = 0;
                            Match mt = Regex.Match(tmpRaw, @"\d+");
                            if (mt.Success) int.TryParse(mt.Value, out tmpVal);

                            double pwrVal = 0;
                            Match mp = Regex.Match(pwrStr, @"\d+(\.\d+)?");
                            if (mp.Success) double.TryParse(mp.Value, out pwrVal);

                            SafeUi(delegate
                            {
                                bool looksLocked = (clkVal > 0 && clkVal <= Math.Max(1950, (int)(detectedMaxClock * 0.65)));
                                Color clkColor = looksLocked ? Color.FromArgb(74, 222, 128) : Color.FromArgb(251, 191, 36);
                                tileClock.UpdateMetric(
                                    clkVal + " MHz",
                                    "满血上限 " + detectedMaxClock + " MHz",
                                    detectedMaxClock > 0 ? (float)clkVal / detectedMaxClock : 0f,
                                    clkColor, clkColor);

                                Color tmpColor = tmpVal < 65 ? Color.FromArgb(56, 189, 248) : (tmpVal < 80 ? Color.FromArgb(251, 191, 36) : Color.FromArgb(248, 113, 113));
                                string tmpSub = tmpVal < 65 ? "温度健康" : (tmpVal < 80 ? "负载偏温" : "注意散热");
                                tileTemp.UpdateMetric(
                                    tmpVal + " °C",
                                    tmpSub,
                                    (float)tmpVal / 95f,
                                    tmpColor, tmpColor);

                                Color pwrColor = Color.FromArgb(167, 139, 250);
                                tilePower.UpdateMetric(
                                    pwrVal.ToString("0.0") + " W",
                                    "默认上限 " + detectedDefaultTdp.ToString("0") + " W",
                                    detectedDefaultTdp > 0 ? (float)(pwrVal / detectedDefaultTdp) : 0f,
                                    Color.FromArgb(240, 246, 252), pwrColor);

                                if (looksLocked)
                                {
                                    badgeState.SetState("低压锁频保护中", Color.FromArgb(34, 197, 94),
                                        Color.FromArgb(16, 42, 28), Color.FromArgb(22, 101, 52), Color.FromArgb(74, 222, 128));
                                }
                                else
                                {
                                    badgeState.SetState("默认满血运行中", Color.FromArgb(245, 158, 11),
                                        Color.FromArgb(46, 34, 16), Color.FromArgb(146, 64, 14), Color.FromArgb(251, 191, 36));
                                }
                            });
                        }
                    }
                    else
                    {
                        SafeUi(delegate
                        {
                            tileClock.UpdateMetric("读取失败", "检查 nvidia-smi", 0f, Color.FromArgb(248, 113, 113), Color.FromArgb(248, 113, 113));
                        });
                    }
                }
                finally
                {
                    isPolling = false;
                }
            });
        }

        private void CheckTaskStatusAsync()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string xmlOut;
                int code = Program.RunProcess("schtasks.exe", string.Format("/Query /TN \"{0}\" /XML", Program.TaskName), out xmlOut, 6000);
                bool isLegacy = false;
                if (code != 0)
                {
                    code = Program.RunProcess("schtasks.exe", string.Format("/Query /TN \"{0}\" /XML", Program.LegacyTaskName), out xmlOut, 6000);
                    isLegacy = (code == 0);
                }

                SafeUi(delegate
                {
                    if (code == 0)
                    {
                        Match m = Regex.Match(xmlOut, @"--apply\s+(\d+)");
                        int parsed = 0;
                        if (m.Success && int.TryParse(m.Groups[1].Value, out parsed))
                        {
                            lastLockedTarget = parsed;
                        }
                        string targetStr = m.Success ? (m.Groups[1].Value + " MHz") : "已配置";
                        string suffix = isLegacy ? " · 建议重新点下方按钮升级" : " · 开机/登录/唤醒生效";
                        lblTaskStatus.Text = "开机自动锁频：已开启（上限 " + targetStr + suffix + "）";
                        lblTaskStatus.ForeColor = Color.FromArgb(74, 222, 128);
                        dotTask.BackColor = Color.FromArgb(34, 197, 94);
                        dotTask.Invalidate();
                    }
                    else
                    {
                        lblTaskStatus.Text = "开机自动锁频：未开启（重启电脑后将恢复显卡默认满血）";
                        lblTaskStatus.ForeColor = Color.FromArgb(139, 148, 158);
                        dotTask.BackColor = Color.FromArgb(110, 118, 129);
                        dotTask.Invalidate();
                    }
                });
            });
        }

        private void BtnInstallLock_Click(object sender, EventArgs e)
        {
            if (isBusy) return;
            int targetClock = sliderClock.Value;
            SetBusy(true, string.Format("正在配置开机/唤醒自动锁频并锁定至 {0} MHz...", targetClock), Color.FromArgb(88, 166, 255));

            ThreadPool.QueueUserWorkItem(delegate
            {
                string taskOut;
                int taskCode = Program.RegisterAutoLockTask(targetClock, out taskOut);
                int applyCode = Program.RunSilentApply(targetClock, 2, 1000);

                SafeUi(delegate
                {
                    if (taskCode == 0 && applyCode == 0)
                    {
                        lastLockedTarget = targetClock;
                        SetBusy(false, string.Format("已完成：已锁定上限 {0} MHz，并开启开机/登录/唤醒自动生效。", targetClock), Color.FromArgb(74, 222, 128));
                    }
                    else
                    {
                        string err = taskCode != 0 ? ("任务注册失败：" + taskOut) : "锁频执行失败，请查看日志。";
                        SetBusy(false, err, Color.FromArgb(248, 113, 113));
                        MessageBox.Show(err, "执行异常", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    CheckTaskStatusAsync();
                    PollGpuAsync();
                });
            });
        }

        private void BtnResetOnce_Click(object sender, EventArgs e)
        {
            if (isBusy) return;
            SetBusy(true, "正在恢复显卡默认满血频率...", Color.FromArgb(88, 166, 255));

            ThreadPool.QueueUserWorkItem(delegate
            {
                string outText;
                int code = Program.RunProcess(Program.NvidiaSmiPath, "-rgc", out outText, 10000);
                Thread.Sleep(650);
                Program.AppendLog(code == 0 ? "RESET ONCE: Restored default clocks" : ("RESET FAIL: " + outText));

                SafeUi(delegate
                {
                    if (code == 0)
                    {
                        SetBusy(false, "已恢复本次默认满血频率（下次重启/唤醒仍自动锁频保护）。", Color.FromArgb(251, 191, 36));
                    }
                    else
                    {
                        SetBusy(false, "恢复失败：" + outText, Color.FromArgb(248, 113, 113));
                    }
                    PollGpuAsync();
                });
            });
        }

        private void BtnUninstall_Click(object sender, EventArgs e)
        {
            if (isBusy) return;
            SetBusy(true, "正在卸载开机自动锁频任务并恢复默认...", Color.FromArgb(88, 166, 255));

            ThreadPool.QueueUserWorkItem(delegate
            {
                string delOut;
                Program.RunProcess("schtasks.exe", string.Format("/Delete /TN \"{0}\" /F", Program.TaskName), out delOut, 8000);
                Program.RunProcess("schtasks.exe", string.Format("/Delete /TN \"{0}\" /F", Program.LegacyTaskName), out delOut, 5000);

                string rgcOut;
                int rgcCode = Program.RunProcess(Program.NvidiaSmiPath, "-rgc", out rgcOut, 10000);
                Thread.Sleep(650);
                Program.AppendLog("UNINSTALL: Removed scheduled task & restored default clocks.");

                SafeUi(delegate
                {
                    if (rgcCode == 0)
                    {
                        lastLockedTarget = -1;
                        SetBusy(false, "已取消开机自动锁频，并恢复显卡默认满血频率。", Color.FromArgb(251, 191, 36));
                    }
                    else
                    {
                        SetBusy(false, "任务已移除，但恢复默认频率异常：" + rgcOut, Color.FromArgb(248, 113, 113));
                    }
                    CheckTaskStatusAsync();
                    PollGpuAsync();
                });
            });
        }

        private void LnkLog_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            try
            {
                if (!File.Exists(Program.LogPath))
                {
                    File.WriteAllText(Program.LogPath, "暂无执行日志。" + Environment.NewLine, Encoding.UTF8);
                }
                Process.Start("notepad.exe", Program.LogPath);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开日志：" + ex.Message);
            }
        }
    }
}
