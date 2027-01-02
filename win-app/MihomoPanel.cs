using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Mihomo Panel")]
[assembly: AssemblyProduct("Mihomo Panel")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

namespace MihomoPanelWin
{
    static class Native
    {
        public const int WM_NCLBUTTONDOWN = 0xA1;
        public const int HT_CAPTION = 0x2;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWCP_ROUND = 2;

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern int SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyWin11Style(IntPtr hwnd)
        {
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
                int round = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            }
            catch { }
        }
    }

    static class Theme
    {
        // UI/UX Pro Max — Minimalism & Swiss Style · Shield Dark + Connected Green
        public static readonly Color Bg = Color.FromArgb(15, 23, 42);             // #0F172A
        public static readonly Color Surface = Color.FromArgb(25, 33, 52);        // #192134
        public static readonly Color SurfaceHover = Color.FromArgb(33, 44, 69);   // #212C45
        public static readonly Color Inner = Color.FromArgb(16, 25, 46);          // #10192E
        public static readonly Color InputBg = Color.FromArgb(12, 19, 36);        // #0C1324
        public static readonly Color Border = Color.FromArgb(46, 58, 82);         // subtle hairline
        public static readonly Color BorderStrong = Color.FromArgb(68, 84, 114);
        public static readonly Color Accent = Color.FromArgb(34, 197, 94);        // #22C55E
        public static readonly Color AccentSoft = Color.FromArgb(36, 34, 197, 94);
        public static readonly Color AccentBorder = Color.FromArgb(110, 34, 197, 94);
        public static readonly Color AccentInk = Color.FromArgb(15, 23, 42);      // #0F172A
        public static readonly Color Amber = Color.FromArgb(245, 158, 11);        // #F59E0B
        public static readonly Color AmberSoft = Color.FromArgb(32, 245, 158, 11);
        public static readonly Color Danger = Color.FromArgb(239, 68, 68);        // #EF4444
        public static readonly Color DangerSoft = Color.FromArgb(32, 239, 68, 68);
        public static readonly Color Text = Color.FromArgb(248, 250, 252);        // #F8FAFC
        public static readonly Color Muted = Color.FromArgb(148, 163, 184);       // #94A3B8
        public static readonly Color Subtle = Color.FromArgb(100, 116, 139);      // #64748B
        public static readonly Color PillBg = Color.FromArgb(42, 54, 78);

        public static Color DelayColor(int? delay)
        {
            if (!delay.HasValue) return Muted;
            if (delay.Value <= 0) return Danger;
            if (delay.Value < 250) return Accent;
            if (delay.Value < 500) return Amber;
            return Danger;
        }

        public static Color DelayBg(int? delay)
        {
            if (!delay.HasValue) return InputBg;
            if (delay.Value <= 0) return DangerSoft;
            if (delay.Value < 250) return AccentSoft;
            if (delay.Value < 500) return AmberSoft;
            return DangerSoft;
        }

        public static string DelayText(int? delay)
        {
            if (!delay.HasValue) return "--";
            if (delay.Value <= 0) return "超时";
            return delay.Value.ToString();
        }

        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void DrawCatLogo(Graphics g, Rectangle bounds, Color fill, Color cutout)
        {
            float sx = bounds.Width / 18f;
            float sy = bounds.Height / 18f;
            float ox = bounds.X;
            float oy = bounds.Y;
            PointF[] earPts = new PointF[]
            {
                new PointF(ox + 2.2f * sx, oy + 2.4f * sy),
                new PointF(ox + 6.1f * sx, oy + 5.4f * sy),
                new PointF(ox + 11.9f * sx, oy + 5.4f * sy),
                new PointF(ox + 15.8f * sx, oy + 2.4f * sy),
                new PointF(ox + 15.8f * sx, oy + 10.6f * sy),
            };
            using (GraphicsPath body = new GraphicsPath())
            {
                body.AddLines(earPts);
                body.AddBezier(
                    ox + 15.8f * sx, oy + 10.6f * sy,
                    ox + 15.8f * sx, oy + 13.9f * sy,
                    ox + 12.6f * sx, oy + 15.8f * sy,
                    ox + 9.0f * sx, oy + 15.8f * sy
                );
                body.AddBezier(
                    ox + 9.0f * sx, oy + 15.8f * sy,
                    ox + 5.4f * sx, oy + 15.8f * sy,
                    ox + 2.2f * sx, oy + 13.9f * sy,
                    ox + 2.2f * sx, oy + 10.6f * sy
                );
                body.CloseFigure();
                using (SolidBrush br = new SolidBrush(fill))
                    g.FillPath(br, body);
            }
            using (SolidBrush eyeBr = new SolidBrush(cutout))
            {
                PointF[] le = new PointF[]
                {
                    new PointF(ox + 5.1f * sx, oy + 8.8f * sy),
                    new PointF(ox + 7.6f * sx, oy + 9.7f * sy),
                    new PointF(ox + 7.2f * sx, oy + 10.7f * sy),
                    new PointF(ox + 4.8f * sx, oy + 9.8f * sy),
                };
                PointF[] re = new PointF[]
                {
                    new PointF(ox + 12.9f * sx, oy + 8.8f * sy),
                    new PointF(ox + 10.4f * sx, oy + 9.7f * sy),
                    new PointF(ox + 10.8f * sx, oy + 10.7f * sy),
                    new PointF(ox + 13.2f * sx, oy + 9.8f * sy),
                };
                g.FillPolygon(eyeBr, le);
                g.FillPolygon(eyeBr, re);
            }
            using (Pen chPen = new Pen(cutout, Math.Max(1.2f, 1.3f * sx)))
            {
                chPen.StartCap = LineCap.Round;
                chPen.EndCap = LineCap.Round;
                chPen.LineJoin = LineJoin.Round;
                g.DrawLines(chPen, new PointF[]
                {
                    new PointF(ox + 7.6f * sx, oy + 13.0f * sy),
                    new PointF(ox + 9.0f * sx, oy + 11.7f * sy),
                    new PointF(ox + 10.4f * sx, oy + 13.0f * sy),
                });
            }
        }
    }

    class AppSettings
    {
        public string PanelUrl = "http://10.0.0.205:9988";
        public string PanelUser = "admin";
        public string PanelPass = "";
        public int Width = 0;
        public int Height = 0;
        public int Version = 4;

        private static string SettingsPath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "MihomoPanel"
                );
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return Path.Combine(dir, "settings.json");
            }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                string path = SettingsPath;
                if (File.Exists(path))
                {
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8));
                    if (d != null)
                    {
                        if (d.ContainsKey("PanelUrl") && d["PanelUrl"] != null)
                            s.PanelUrl = d["PanelUrl"].ToString().Trim();
                        if (d.ContainsKey("PanelUser") && d["PanelUser"] != null)
                            s.PanelUser = d["PanelUser"].ToString().Trim();
                        if (d.ContainsKey("PanelPass") && d["PanelPass"] != null)
                            s.PanelPass = d["PanelPass"].ToString();
                        int ver = d.ContainsKey("Version") ? ToInt(d["Version"], 1) : 1;
                        if (ver >= 4)
                        {
                            if (d.ContainsKey("Width")) s.Width = ToInt(d["Width"], 0);
                            if (d.ContainsKey("Height")) s.Height = ToInt(d["Height"], 0);
                        }
                    }
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["Version"] = 4;
                d["PanelUrl"] = PanelUrl;
                d["PanelUser"] = PanelUser;
                d["PanelPass"] = PanelPass;
                d["Width"] = Width;
                d["Height"] = Height;
                File.WriteAllText(SettingsPath, js.Serialize(d), Encoding.UTF8);
            }
            catch { }
        }

        public static int ToInt(object o, int def)
        {
            if (o == null) return def;
            int r;
            if (int.TryParse(o.ToString(), out r)) return r;
            double dr;
            if (double.TryParse(o.ToString(), out dr)) return (int)Math.Round(dr);
            return def;
        }
    }

    class ProviderModel
    {
        public string Name;
        public bool Enabled;
        public int ResetDay;
        public double Total;
        public double Used;
        public double Remain;
        public long Expire;
    }

    class GroupModel
    {
        public string Name;
        public string Type;
        public string Now;
        public List<string> Chain = new List<string>();
        public List<string> All = new List<string>();
        public int? Delay;

        public string ActiveLeaf
        {
            get
            {
                if (Chain.Count > 0 && !string.IsNullOrEmpty(Chain[Chain.Count - 1]))
                    return Chain[Chain.Count - 1];
                return Now;
            }
        }

        public string ChainDisplay
        {
            get
            {
                if (Chain.Count > 0) return string.Join(" → ", Chain.ToArray());
                return Now ?? "";
            }
        }
    }

    class NodeModel
    {
        public string Name;
        public string Provider;
        public int? Delay;
    }

    class StateSnapshot
    {
        public bool Online;
        public string Mode = "rule";
        public List<ProviderModel> Providers = new List<ProviderModel>();
        public List<GroupModel> Groups = new List<GroupModel>();
        public Dictionary<string, NodeModel> NodeMap = new Dictionary<string, NodeModel>();
        public Dictionary<string, string> NodeProviderMap = new Dictionary<string, string>();
        public Dictionary<string, int> DelayCache = new Dictionary<string, int>();
    }

    class StatsSnapshot
    {
        public double Up;
        public double Down;
        public double Mem;
        public int Connections;
        public Dictionary<string, double> GroupRates = new Dictionary<string, double>();
    }

    static class Helpers
    {
        public static string BaseUrl(string raw)
        {
            string s = (raw ?? "").Trim();
            while (s.EndsWith("/")) s = s.Substring(0, s.Length - 1);
            if (!s.StartsWith("http://") && !s.StartsWith("https://"))
                s = "http://" + s;
            return s;
        }

        public static string ModeLabel(string m)
        {
            if (m == "rule") return "规则";
            if (m == "global") return "全局";
            if (m == "direct") return "直连";
            return m ?? "规则";
        }

        public static string FormatRate(double bps)
        {
            if (bps < 1024) return ((int)bps).ToString() + " B/s";
            if (bps < 1024 * 1024) return (bps / 1024.0).ToString("0.0") + " KB/s";
            return (bps / (1024.0 * 1024.0)).ToString("0.00") + " MB/s";
        }

        public static string FormatMem(double bytes)
        {
            return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
        }

        public static string FormatQuota(double bytes)
        {
            double gb = bytes / (1024.0 * 1024.0 * 1024.0);
            if (gb >= 1000) return (gb / 1024.0).ToString("0.00") + " TB";
            if (gb >= 10) return gb.ToString("0.0") + " GB";
            return gb.ToString("0.00") + " GB";
        }

        public static string FormatExpire(long ts)
        {
            if (ts <= 0) return "";
            try
            {
                DateTime dt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(ts).ToLocalTime();
                return dt.ToString("yyyy-MM-dd");
            }
            catch { return ""; }
        }

        public static double ToDouble(object o)
        {
            if (o == null) return 0;
            double r;
            if (double.TryParse(o.ToString(), out r)) return r;
            return 0;
        }

        public static long ToLong(object o)
        {
            if (o == null) return 0;
            long r;
            if (long.TryParse(o.ToString(), out r)) return r;
            double dr;
            if (double.TryParse(o.ToString(), out dr)) return (long)dr;
            return 0;
        }

        public static int? ToNullableInt(object o)
        {
            if (o == null) return null;
            int r;
            if (int.TryParse(o.ToString(), out r)) return r;
            double dr;
            if (double.TryParse(o.ToString(), out dr)) return (int)Math.Round(dr);
            return null;
        }

        public static string AuthUser = "admin";
        public static string AuthPass = "";

        private static void ApplyAuth(HttpWebRequest req)
        {
            if (!string.IsNullOrEmpty(AuthPass))
            {
                string u = string.IsNullOrEmpty(AuthUser) ? "admin" : AuthUser.Trim();
                string token = Convert.ToBase64String(Encoding.UTF8.GetBytes(u + ":" + AuthPass));
                req.Headers["Authorization"] = "Basic " + token;
            }
        }

        public static string HttpGet(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            ApplyAuth(req);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        public static string HttpPostJson(string url, Dictionary<string, object> payload, int timeoutMs)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            byte[] bytes = Encoding.UTF8.GetBytes(js.Serialize(payload));
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.ContentLength = bytes.Length;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            ApplyAuth(req);
            using (Stream reqStream = req.GetRequestStream())
                reqStream.Write(bytes, 0, bytes.Length);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (key == null) return false;
                    object val = key.GetValue("MihomoPanel");
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch { return false; }
        }

        public static void SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (enable)
                        key.SetValue("MihomoPanel", "\"" + Application.ExecutablePath + "\"");
                    else
                        key.DeleteValue("MihomoPanel", false);
                }
            }
            catch { }
        }

        public static Icon LoadAppIcon()
        {
            try
            {
                Icon ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (ic != null) return ic;
            }
            catch { }
            return SystemIcons.Application;
        }
    }

    class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelected { get { return Theme.SurfaceHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.SurfaceHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.SurfaceHover; } }
        public override Color MenuItemPressedGradientBegin { get { return Theme.Inner; } }
        public override Color MenuItemPressedGradientEnd { get { return Theme.Inner; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Surface; } }
        public override Color CheckBackground { get { return Theme.AccentSoft; } }
        public override Color CheckSelectedBackground { get { return Color.FromArgb(60, 34, 197, 94); } }
        public override Color CheckPressedBackground { get { return Color.FromArgb(60, 34, 197, 94); } }
    }

    class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Muted;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.Muted;
            base.OnRenderArrow(e);
        }
    }

    class SmoothPanel : Panel
    {
        public SmoothPanel()
        {
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
    }

    class RoundedCard : SmoothPanel
    {
        public Color FillColor = Theme.Surface;
        public Color BorderColor = Theme.Border;
        public int Radius = 9;

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(this.Parent != null ? this.Parent.BackColor : Theme.Bg);
            Rectangle r = new Rectangle(0, 0, Math.Max(1, this.Width - 1), Math.Max(1, this.Height - 1));
            using (GraphicsPath p = Theme.RoundRect(r, Radius))
            using (SolidBrush br = new SolidBrush(FillColor))
            using (Pen pen = new Pen(BorderColor, 1f))
            {
                e.Graphics.FillPath(br, p);
                e.Graphics.DrawPath(pen, p);
            }
        }
    }

    class PillButton : Control
    {
        public bool Active = false;
        public Color ActiveBg = Theme.Accent;
        public Color ActiveFg = Theme.AccentInk;
        public Color InactiveBg = Theme.Surface;
        public Color InactiveFg = Theme.Text;
        public Color HoverBg = Theme.SurfaceHover;
        public int Radius = 8;
        private bool _hover = false;

        public PillButton()
        {
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            e.Graphics.Clear(this.Parent != null ? this.Parent.BackColor : Theme.Bg);

            Color bg = Active ? ActiveBg : (_hover ? HoverBg : InactiveBg);
            Color fg = Active ? ActiveFg : InactiveFg;

            Rectangle r = new Rectangle(0, 0, Math.Max(1, this.Width - 1), Math.Max(1, this.Height - 1));
            using (GraphicsPath p = Theme.RoundRect(r, Radius))
            using (SolidBrush br = new SolidBrush(bg))
            {
                e.Graphics.FillPath(br, p);
                if (!Active)
                {
                    using (Pen pen = new Pen(_hover ? Theme.BorderStrong : Theme.Border, 1f))
                        e.Graphics.DrawPath(pen, p);
                }
            }
            TextRenderer.DrawText(e.Graphics, this.Text, this.Font, r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    class VectorIconButton : Control
    {
        public string IconKind = "refresh"; // refresh, gear, close
        public Color IconColor = Theme.Muted;
        public Color HoverIconColor = Theme.Text;
        private bool _hover = false;

        public VectorIconButton()
        {
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(this.Parent != null ? this.Parent.BackColor : Theme.Inner);

            if (_hover)
            {
                Rectangle bg = new Rectangle(2, 2, this.Width - 5, this.Height - 5);
                using (GraphicsPath bp = Theme.RoundRect(bg, 6))
                using (SolidBrush br = new SolidBrush(Theme.SurfaceHover))
                    g.FillPath(br, bp);
            }

            float cx = this.Width / 2f;
            float cy = this.Height / 2f;
            float r = Math.Min(this.Width, this.Height) * 0.22f;
            Color col = _hover ? HoverIconColor : IconColor;
            using (Pen pen = new Pen(col, Math.Max(1.5f, this.Width * 0.055f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                if (IconKind == "close")
                {
                    g.DrawLine(pen, cx - r, cy - r, cx + r, cy + r);
                    g.DrawLine(pen, cx + r, cy - r, cx - r, cy + r);
                }
                else if (IconKind == "refresh")
                {
                    g.DrawArc(pen, cx - r, cy - r, r * 2, r * 2, -65, 295);
                    float ax = cx + (float)(r * Math.Cos(-65 * Math.PI / 180));
                    float ay = cy + (float)(r * Math.Sin(-65 * Math.PI / 180));
                    g.DrawLine(pen, ax, ay, ax - r * 0.55f, ay - r * 0.1f);
                    g.DrawLine(pen, ax, ay, ax + r * 0.08f, ay - r * 0.58f);
                }
                else if (IconKind == "gear")
                {
                    g.DrawEllipse(pen, cx - r * 0.52f, cy - r * 0.52f, r * 1.04f, r * 1.04f);
                    for (int i = 0; i < 6; i++)
                    {
                        double a = i * Math.PI / 3.0;
                        float x1 = cx + (float)(Math.Cos(a) * r * 0.72f);
                        float y1 = cy + (float)(Math.Sin(a) * r * 0.72f);
                        float x2 = cx + (float)(Math.Cos(a) * r * 1.05f);
                        float y2 = cy + (float)(Math.Sin(a) * r * 1.05f);
                        g.DrawLine(pen, x1, y1, x2, y2);
                    }
                }
            }
        }
    }

    class QuotaBar : Control
    {
        private double _ratio = 1.0;
        private Color _barColor = Theme.Accent;

        public QuotaBar()
        {
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.BackColor = Theme.Surface;
        }

        public void SetProgress(double ratio, Color color)
        {
            _ratio = Math.Min(1.0, Math.Max(0.0, ratio));
            _barColor = color;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(this.Parent != null ? this.Parent.BackColor : Theme.Surface);
            Rectangle r = new Rectangle(0, 0, Math.Max(1, this.Width - 1), Math.Max(1, this.Height - 1));
            int rad = Math.Max(1, r.Height / 2);
            using (GraphicsPath bgp = Theme.RoundRect(r, rad))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(40, 255, 255, 255)))
                e.Graphics.FillPath(bg, bgp);

            int fw = (int)Math.Round(r.Width * _ratio);
            if (fw >= 4)
            {
                Rectangle fr = new Rectangle(0, 0, fw, r.Height);
                using (GraphicsPath fgp = Theme.RoundRect(fr, rad))
                using (SolidBrush fg = new SolidBrush(_barColor))
                    e.Graphics.FillPath(fg, fgp);
            }
        }
    }

    class SparklineCard : RoundedCard
    {
        private readonly List<double> _downHist = new List<double>();
        private readonly List<double> _upHist = new List<double>();
        private const int MaxPoints = 36;
        private float _dpi = 1.0f;

        public SparklineCard(float dpi)
        {
            _dpi = dpi;
            this.FillColor = Theme.Surface;
            this.BorderColor = Theme.Border;
            this.Radius = (int)Math.Round(9 * dpi);
        }

        private int S(int px) { return (int)Math.Round(px * _dpi); }

        public void Push(double down, double up)
        {
            _downHist.Add(down);
            _upHist.Add(up);
            while (_downHist.Count > MaxPoints) _downHist.RemoveAt(0);
            while (_upHist.Count > MaxPoints) _upHist.RemoveAt(0);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int pad = S(10);
            using (Font fLbl = new Font("Microsoft YaHei UI", 7.6f))
            {
                Rectangle titleR = new Rectangle(pad, S(6), this.Width - pad * 2, S(16));
                TextRenderer.DrawText(g, "实时流量曲线", fLbl, titleR, Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

                Rectangle legR = new Rectangle(pad, S(6), this.Width - pad * 2, S(16));
                TextRenderer.DrawText(g, "● 下行  ● 上行", fLbl, legR, Theme.Subtle, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }

            Rectangle chartR = new Rectangle(pad, S(26), Math.Max(10, this.Width - pad * 2), Math.Max(16, this.Height - S(34)));
            using (Pen gridPen = new Pen(Color.FromArgb(24, 255, 255, 255), 1f))
            {
                g.DrawLine(gridPen, chartR.Left, chartR.Top + chartR.Height / 2, chartR.Right, chartR.Top + chartR.Height / 2);
                g.DrawLine(gridPen, chartR.Left, chartR.Bottom, chartR.Right, chartR.Bottom);
            }

            if (_downHist.Count < 2) return;
            double maxV = 1024;
            for (int i = 0; i < _downHist.Count; i++)
            {
                if (_downHist[i] > maxV) maxV = _downHist[i];
                if (_upHist[i] > maxV) maxV = _upHist[i];
            }

            DrawSeries(g, chartR, _downHist, maxV, Theme.Accent, Color.FromArgb(40, 34, 197, 94));
            DrawSeries(g, chartR, _upHist, maxV, Theme.Amber, Color.FromArgb(28, 245, 158, 11));
        }

        private void DrawSeries(Graphics g, Rectangle r, List<double> vals, double maxV, Color lineCol, Color fillCol)
        {
            int n = vals.Count;
            if (n < 2) return;
            PointF[] pts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float x = r.Left + (float)i / (MaxPoints - 1) * r.Width;
                float y = r.Bottom - (float)(vals[i] / maxV) * (r.Height - 2);
                pts[i] = new PointF(x, y);
            }
            using (GraphicsPath area = new GraphicsPath())
            {
                area.AddLines(pts);
                area.AddLine(pts[n - 1].X, r.Bottom, pts[0].X, r.Bottom);
                area.CloseFigure();
                using (SolidBrush ab = new SolidBrush(fillCol))
                    g.FillPath(ab, area);
            }
            using (Pen pen = new Pen(lineCol, Math.Max(1.4f, 1.5f * _dpi)))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, pts);
            }
        }
    }

    class GroupListCanvas : SmoothPanel
    {
        public Action<string> OnToggleGroup;
        public Action<string, string> OnSelectNode;
        public Action<string> OnTestNode;

        private StateSnapshot _state = new StateSnapshot();
        private StatsSnapshot _stats = new StatsSnapshot();
        private string _expanded = null;
        private string _testingNode = null;
        private string _search = "";
        private float _dpi = 1.0f;

        private class HitBox
        {
            public Rectangle Rect;
            public string Kind;
            public string Group;
            public string Target;
        }

        private List<HitBox> _hits = new List<HitBox>();
        private HitBox _hovered = null;

        public GroupListCanvas(float dpi)
        {
            _dpi = dpi;
            this.AutoScroll = true;
            this.BackColor = Theme.Bg;
        }

        private int S(int px) { return (int)Math.Round(px * _dpi); }

        public void UpdateData(StateSnapshot st, StatsSnapshot stats, string expanded, string testingNode, string search)
        {
            _state = st;
            _stats = stats;
            _expanded = expanded;
            _testingNode = testingNode;
            _search = (search ?? "").Trim().ToLowerInvariant();
            RecalcScrollHeight();
            Invalidate();
        }

        private List<GroupModel> FilteredGroups()
        {
            string[] priority = new string[] { "手动选择", "节点选择", "自动优选", "故障转移", "漏网之鱼", "AI服务", "YouTube", "Netflix", "Telegram", "GitHub" };
            List<GroupModel> list = new List<GroupModel>();
            for (int i = 0; i < _state.Groups.Count; i++)
            {
                GroupModel g = _state.Groups[i];
                if (g.Name == "GLOBAL" && _state.Mode != "global") continue;
                if (!string.IsNullOrEmpty(_search))
                {
                    bool hit = g.Name.ToLowerInvariant().Contains(_search);
                    if (!hit)
                    {
                        for (int j = 0; j < g.All.Count; j++)
                        {
                            string n = g.All[j];
                            string prov = _state.NodeProviderMap.ContainsKey(n) ? _state.NodeProviderMap[n] : "";
                            if (n.ToLowerInvariant().Contains(_search) || prov.ToLowerInvariant().Contains(_search))
                            {
                                hit = true;
                                break;
                            }
                        }
                    }
                    if (!hit) continue;
                }
                list.Add(g);
            }
            list.Sort(delegate(GroupModel a, GroupModel b)
            {
                int ia = Array.IndexOf(priority, a.Name);
                int ib = Array.IndexOf(priority, b.Name);
                if (ia < 0) ia = 999;
                if (ib < 0) ib = 999;
                if (ia != ib) return ia.CompareTo(ib);
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private List<string> SortedNodesFor(GroupModel g)
        {
            Dictionary<string, int> provOrder = new Dictionary<string, int>();
            for (int i = 0; i < _state.Providers.Count; i++)
                provOrder[_state.Providers[i].Name] = i;

            List<string> nodes = new List<string>();
            for (int j = 0; j < g.All.Count; j++)
            {
                string n = g.All[j];
                string prov = _state.NodeProviderMap.ContainsKey(n) ? _state.NodeProviderMap[n] : "";
                if (!string.IsNullOrEmpty(_search)
                    && !n.ToLowerInvariant().Contains(_search)
                    && !prov.ToLowerInvariant().Contains(_search)
                    && !g.Name.ToLowerInvariant().Contains(_search))
                    continue;
                nodes.Add(n);
            }
            Dictionary<string, int> origIdx = new Dictionary<string, int>();
            for (int j = 0; j < nodes.Count; j++) origIdx[nodes[j]] = j;
            nodes.Sort(delegate(string a, string b)
            {
                string pA = _state.NodeProviderMap.ContainsKey(a) ? _state.NodeProviderMap[a] : "";
                string pB = _state.NodeProviderMap.ContainsKey(b) ? _state.NodeProviderMap[b] : "";
                int rA = provOrder.ContainsKey(pA) ? provOrder[pA] : 9999;
                int rB = provOrder.ContainsKey(pB) ? provOrder[pB] : 9999;
                if (rA != rB) return rA.CompareTo(rB);
                return origIdx[a].CompareTo(origIdx[b]);
            });
            return nodes;
        }

        private int? DelayFor(string name)
        {
            if (_state.NodeMap.ContainsKey(name))
            {
                int? d = _state.NodeMap[name].Delay;
                if (d.HasValue && d.Value != 0) return d;
            }
            if (_state.DelayCache.ContainsKey(name) && _state.DelayCache[name] != 0)
                return _state.DelayCache[name];
            for (int i = 0; i < _state.Groups.Count; i++)
            {
                if (_state.Groups[i].Name == name && _state.Groups[i].Delay.HasValue && _state.Groups[i].Delay.Value != 0)
                    return _state.Groups[i].Delay;
            }
            return null;
        }

        private int? EffectiveDelay(GroupModel g)
        {
            int? d = DelayFor(g.ActiveLeaf);
            if (d.HasValue) return d;
            d = DelayFor(g.Now);
            if (d.HasValue) return d;
            if (g.Delay.HasValue && g.Delay.Value != 0) return g.Delay;
            if (_state.DelayCache.ContainsKey(g.Name) && _state.DelayCache[g.Name] != 0)
                return _state.DelayCache[g.Name];
            return null;
        }

        private void RecalcScrollHeight()
        {
            List<GroupModel> gs = FilteredGroups();
            int y = S(4);
            int hdrH = S(58);
            int nodeH = S(34);
            for (int i = 0; i < gs.Count; i++)
            {
                int h = hdrH;
                if (gs[i].Name == _expanded)
                {
                    List<string> ns = SortedNodesFor(gs[i]);
                    h += S(6) + ns.Count * (nodeH + S(4)) + S(6);
                }
                y += h + S(8);
            }
            this.AutoScrollMinSize = new Size(0, Math.Max(0, y + S(4)));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecalcScrollHeight();
            Invalidate();
        }

        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            HitBox found = null;
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                if (_hits[i].Rect.Contains(e.Location))
                {
                    found = _hits[i];
                    break;
                }
            }
            bool changed = (found == null) != (_hovered == null)
                || (found != null && _hovered != null && (found.Kind != _hovered.Kind || found.Group != _hovered.Group || found.Target != _hovered.Target));
            if (changed)
            {
                _hovered = found;
                this.Cursor = found != null ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = null;
            this.Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                HitBox hb = _hits[i];
                if (hb.Rect.Contains(e.Location))
                {
                    if (hb.Kind == "delay" && OnTestNode != null) OnTestNode(hb.Target);
                    else if (hb.Kind == "node" && OnSelectNode != null) OnSelectNode(hb.Group, hb.Target);
                    else if (hb.Kind == "group" && OnToggleGroup != null) OnToggleGroup(hb.Group);
                    return;
                }
            }
        }

        private bool IsHovered(string kind, string grp, string target)
        {
            return _hovered != null && _hovered.Kind == kind && _hovered.Group == grp && _hovered.Target == target;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Bg);

            _hits.Clear();
            List<GroupModel> groups = FilteredGroups();

            if (groups.Count == 0)
            {
                using (Font f = new Font("Microsoft YaHei UI", 9f))
                {
                    string msg = _state.Online ? "暂无匹配的策略组" : "等待连接到面板...";
                    TextRenderer.DrawText(g, msg, f, this.ClientRectangle, Theme.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                return;
            }

            int scrollY = this.AutoScrollPosition.Y;
            int padX = S(12);
            int cardW = Math.Max(S(240), this.ClientSize.Width - padX * 2);
            int hdrH = S(58);
            int nodeH = S(34);
            int y = S(4) + scrollY;

            using (Font fTitle = new Font("Microsoft YaHei UI", 9.6f, FontStyle.Bold))
            using (Font fSub = new Font("Microsoft YaHei UI", 8.2f))
            using (Font fMono = new Font("Consolas", 8.4f, FontStyle.Bold))
            using (Font fCount = new Font("Consolas", 7.6f, FontStyle.Bold))
            using (Font fBadge = new Font("Microsoft YaHei UI", 7.2f, FontStyle.Bold))
            using (Font fNode = new Font("Microsoft YaHei UI", 8.7f))
            using (Font fNodeSel = new Font("Microsoft YaHei UI", 8.7f, FontStyle.Bold))
            {
                for (int i = 0; i < groups.Count; i++)
                {
                    GroupModel gm = groups[i];
                    bool exp = (gm.Name == _expanded);
                    List<string> nodes = exp ? SortedNodesFor(gm) : new List<string>();
                    int cardH = hdrH + (exp ? S(6) + nodes.Count * (nodeH + S(4)) + S(6) : 0);

                    if (y + cardH >= -24 && y <= this.ClientSize.Height + 24)
                    {
                        Rectangle cardRect = new Rectangle(padX, y, cardW, cardH);
                        Rectangle hdrRect = new Rectangle(padX, y, cardW, hdrH);
                        bool hdrHov = IsHovered("group", gm.Name, null);

                        using (GraphicsPath cp = Theme.RoundRect(cardRect, S(10)))
                        using (SolidBrush cb = new SolidBrush(hdrHov && !exp ? Theme.SurfaceHover : Theme.Surface))
                        using (Pen cpen = new Pen(exp ? Theme.AccentBorder : (hdrHov ? Theme.BorderStrong : Theme.Border), 1f))
                        {
                            g.FillPath(cb, cp);
                            g.DrawPath(cpen, cp);
                        }

                        // Delay pill
                        int? effDelay = EffectiveDelay(gm);
                        string leaf = gm.ActiveLeaf;
                        Rectangle delayRect = new Rectangle(cardRect.Right - S(68), y + (hdrH - S(26)) / 2, S(56), S(26));
                        using (GraphicsPath dp = Theme.RoundRect(delayRect, S(6)))
                        using (SolidBrush db = new SolidBrush(Theme.DelayBg(effDelay)))
                            g.FillPath(db, dp);
                        string dTxt = (_testingNode == leaf) ? "..." : Theme.DelayText(effDelay);
                        TextRenderer.DrawText(g, dTxt, fMono, delayRect, Theme.DelayColor(effDelay),
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

                        // Live rate
                        double rate = _stats.GroupRates.ContainsKey(gm.Name) ? _stats.GroupRates[gm.Name] : 0;
                        int rightLimit = delayRect.Left - S(8);
                        if (rate > 120)
                        {
                            string rTxt = Helpers.FormatRate(rate);
                            Size rSz = TextRenderer.MeasureText(rTxt, fMono);
                            Rectangle rRect = new Rectangle(delayRect.Left - rSz.Width - S(8), y + (hdrH - rSz.Height) / 2, rSz.Width, rSz.Height);
                            TextRenderer.DrawText(g, rTxt, fMono, rRect, Theme.Accent, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                            rightLimit = rRect.Left - S(6);
                        }

                        // Vector chevron
                        float ax = cardRect.Left + S(16);
                        float ay = y + hdrH / 2f;
                        float asz = S(4);
                        using (Pen ap = new Pen(exp ? Theme.Accent : Theme.Muted, 1.6f))
                        {
                            ap.StartCap = LineCap.Round; ap.EndCap = LineCap.Round; ap.LineJoin = LineJoin.Round;
                            if (exp)
                                g.DrawLines(ap, new PointF[] { new PointF(ax - asz, ay - asz * 0.5f), new PointF(ax, ay + asz * 0.5f), new PointF(ax + asz, ay - asz * 0.5f) });
                            else
                                g.DrawLines(ap, new PointF[] { new PointF(ax - asz * 0.5f, ay - asz), new PointF(ax + asz * 0.5f, ay), new PointF(ax - asz * 0.5f, ay + asz) });
                        }

                        // Title + count pill
                        int textX = cardRect.Left + S(30);
                        int availW = Math.Max(S(80), rightLimit - textX);
                        Size tSz = TextRenderer.MeasureText(gm.Name, fTitle, new Size(availW, S(22)), TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                        Rectangle titleRect = new Rectangle(textX, y + S(9), Math.Min(tSz.Width, availW - S(34)), S(22));
                        TextRenderer.DrawText(g, gm.Name, fTitle, titleRect, Theme.Text,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                        string cStr = gm.All.Count.ToString();
                        Size cSz = TextRenderer.MeasureText(cStr, fCount);
                        Rectangle cntRect = new Rectangle(titleRect.Right + S(4), y + S(12), cSz.Width + S(6), S(16));
                        if (cntRect.Right < rightLimit)
                        {
                            using (GraphicsPath bp = Theme.RoundRect(cntRect, S(4)))
                            using (SolidBrush bb = new SolidBrush(Theme.PillBg))
                                g.FillPath(bb, bp);
                            TextRenderer.DrawText(g, cStr, fCount, cntRect, Theme.Muted,
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        }

                        // Chain subtitle
                        Rectangle subRect = new Rectangle(textX, y + S(32), availW, S(18));
                        TextRenderer.DrawText(g, gm.ChainDisplay, fSub, subRect, Theme.Muted,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                        _hits.Add(new HitBox { Rect = hdrRect, Kind = "group", Group = gm.Name });
                        _hits.Add(new HitBox { Rect = delayRect, Kind = "delay", Group = gm.Name, Target = leaf });

                        if (exp)
                        {
                            using (Pen div = new Pen(Theme.Border, 1f))
                                g.DrawLine(div, cardRect.Left + S(12), y + hdrH, cardRect.Right - S(12), y + hdrH);

                            int ny = y + hdrH + S(6);
                            for (int j = 0; j < nodes.Count; j++)
                            {
                                string nn = nodes[j];
                                Rectangle nRect = new Rectangle(cardRect.Left + S(8), ny, cardW - S(16), nodeH);
                                if (ny + nodeH >= -12 && ny <= this.ClientSize.Height + 12)
                                {
                                    bool sel = (nn == gm.Now);
                                    bool nHov = IsHovered("node", gm.Name, nn);
                                    Color rowBg = sel ? Theme.AccentSoft : (nHov ? Theme.SurfaceHover : Theme.Inner);
                                    using (GraphicsPath np = Theme.RoundRect(nRect, S(7)))
                                    using (SolidBrush nb = new SolidBrush(rowBg))
                                    {
                                        g.FillPath(nb, np);
                                        if (sel)
                                        {
                                            using (Pen sp = new Pen(Theme.AccentBorder, 1f))
                                                g.DrawPath(sp, np);
                                        }
                                    }

                                    // Node delay pill
                                    int? nd = DelayFor(nn);
                                    Rectangle ndRect = new Rectangle(nRect.Right - S(58), ny + (nodeH - S(22)) / 2, S(50), S(22));
                                    using (GraphicsPath ndp = Theme.RoundRect(ndRect, S(5)))
                                    using (SolidBrush ndb = new SolidBrush(Theme.DelayBg(nd)))
                                        g.FillPath(ndb, ndp);
                                    string ndTxt = (_testingNode == nn) ? "..." : Theme.DelayText(nd);
                                    TextRenderer.DrawText(g, ndTxt, fMono, ndRect, Theme.DelayColor(nd),
                                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

                                    // Provider badge
                                    string prov = _state.NodeProviderMap.ContainsKey(nn) ? _state.NodeProviderMap[nn] : "";
                                    int nRight = ndRect.Left - S(8);
                                    if (!string.IsNullOrEmpty(prov))
                                    {
                                        Size pSz = TextRenderer.MeasureText(prov, fBadge);
                                        int bw = pSz.Width + S(8);
                                        int bh = S(17);
                                        Rectangle bRect = new Rectangle(ndRect.Left - bw - S(8), ny + (nodeH - bh) / 2, bw, bh);
                                        using (GraphicsPath bp = Theme.RoundRect(bRect, S(4)))
                                        using (SolidBrush bb = new SolidBrush(Theme.PillBg))
                                            g.FillPath(bb, bp);
                                        TextRenderer.DrawText(g, prov, fBadge, bRect, Theme.Muted,
                                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                                        nRight = bRect.Left - S(8);
                                    }

                                    // Radio indicator
                                    int dotSz = S(9);
                                    Rectangle dotRect = new Rectangle(nRect.Left + S(10), ny + (nodeH - dotSz) / 2, dotSz, dotSz);
                                    if (sel)
                                    {
                                        using (SolidBrush db = new SolidBrush(Theme.Accent))
                                            g.FillEllipse(db, dotRect);
                                    }
                                    else
                                    {
                                        using (Pen dp = new Pen(Theme.Subtle, 1.3f))
                                            g.DrawEllipse(dp, dotRect);
                                    }

                                    // Node name
                                    Rectangle nameRect = new Rectangle(dotRect.Right + S(9), ny, Math.Max(S(50), nRight - dotRect.Right - S(9)), nodeH);
                                    TextRenderer.DrawText(g, nn, sel ? fNodeSel : fNode, nameRect, sel ? Theme.Accent : Theme.Text,
                                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                                    if (gm.Type == "Selector")
                                        _hits.Add(new HitBox { Rect = nRect, Kind = "node", Group = gm.Name, Target = nn });
                                    _hits.Add(new HitBox { Rect = ndRect, Kind = "delay", Group = gm.Name, Target = nn });
                                }
                                ny += nodeH + S(4);
                            }
                        }
                    }
                    y += cardH + S(8);
                }
            }
        }
    }

    class MainForm : Form
    {
        private AppSettings _settings;
        private StateSnapshot _state = new StateSnapshot();
        private StatsSnapshot _stats = new StatsSnapshot();
        private string _expandedGroup = null;
        private string _testingNode = null;
        private string _statusMsg = "";
        private bool _settingsOpen = false;
        private bool _reallyExit = false;
        private float _dpi = 1.0f;

        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _miModeRoot;
        private ToolStripMenuItem _miRule;
        private ToolStripMenuItem _miGlobal;
        private ToolStripMenuItem _miDirect;
        private ToolStripMenuItem _miSubs;
        private ToolStripMenuItem _miProxies;
        private ToolStripMenuItem _miAutoStart;

        private System.Windows.Forms.Timer _statsTimer;
        private System.Windows.Forms.Timer _stateTimer;

        private Panel _brandBox;
        private Label _lblSubTitle;
        private Panel _settingsPanel;
        private TextBox _txtUrl;
        private TextBox _txtUser;
        private TextBox _txtPass;
        private Label _lblConns;
        private Label _lblDown;
        private Label _lblUp;
        private Label _lblMem;
        private SmoothPanel _quotaPanel;
        private PillButton _btnRule;
        private PillButton _btnGlobal;
        private PillButton _btnDirect;
        private TextBox _txtSearch;
        private GroupListCanvas _groupCanvas;
        private SparklineCard _sparkline;
        private Label _lblFooterStatus;

        private bool _resizing = false;
        private Point _resizeStartScreen;
        private Size _resizeStartSize;

        private int S(int px) { return (int)Math.Round(px * _dpi); }

        public MainForm()
        {
            _settings = AppSettings.Load();
            using (Graphics g = this.CreateGraphics())
                _dpi = Math.Max(1.0f, g.DpiX / 96.0f);

            this.AutoScaleMode = AutoScaleMode.None;
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.BackColor = Theme.Bg;
            this.ForeColor = Theme.Text;
            this.Font = new Font("Microsoft YaHei UI", 9f);
            this.Icon = Helpers.LoadAppIcon();
            this.Text = "Mihomo Panel";
            this.DoubleBuffered = true;

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = _settings.Width > 0 ? _settings.Width : S(860);
            int h = _settings.Height > 0 ? _settings.Height : S(520);
            w = Math.Max(S(680), Math.Min(w, wa.Width - S(40)));
            h = Math.Max(S(420), Math.Min(h, wa.Height - S(40)));
            this.Size = new Size(w, h);
            this.StartPosition = FormStartPosition.Manual;

            BuildUI();
            BuildTray();

            this.HandleCreated += delegate { Native.ApplyWin11Style(this.Handle); };
            this.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1f))
                    e.Graphics.DrawRectangle(p, 0, 0, this.Width - 1, this.Height - 1);
            };
            this.Deactivate += delegate { if (!_settingsOpen) this.Hide(); };
            this.FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!_reallyExit) { e.Cancel = true; this.Hide(); }
            };

            _statsTimer = new System.Windows.Forms.Timer();
            _statsTimer.Interval = 2000;
            _statsTimer.Tick += delegate { FetchStatsAsync(); };
            _statsTimer.Start();

            _stateTimer = new System.Windows.Forms.Timer();
            _stateTimer.Interval = 10000;
            _stateTimer.Tick += delegate { FetchStateAsync(); };
            _stateTimer.Start();

            FetchStateAsync();
            FetchStatsAsync();
        }

        private void BuildUI()
        {
            // Footer
            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = S(46);
            footer.BackColor = Theme.Inner;
            footer.Padding = new Padding(S(14), S(4), S(8), S(4));
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1f))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };

            _lblFooterStatus = new Label();
            _lblFooterStatus.Dock = DockStyle.Top;
            _lblFooterStatus.Height = S(14);
            _lblFooterStatus.ForeColor = Theme.Accent;
            _lblFooterStatus.Font = new Font("Microsoft YaHei UI", 7.6f);
            _lblFooterStatus.TextAlign = ContentAlignment.MiddleCenter;
            _lblFooterStatus.Visible = false;

            Panel footerRow = new Panel();
            footerRow.Dock = DockStyle.Fill;

            FlowLayoutPanel leftLinks = new FlowLayoutPanel();
            leftLinks.Dock = DockStyle.Left;
            leftLinks.AutoSize = true;
            leftLinks.FlowDirection = FlowDirection.LeftToRight;
            leftLinks.WrapContents = false;
            leftLinks.Padding = new Padding(0, S(6), 0, 0);

            LinkLabel lnkPanel = MakeFooterLink("打开面板");
            lnkPanel.Margin = new Padding(0, 0, S(14), 0);
            lnkPanel.Click += delegate { OpenUrl(Helpers.BaseUrl(_settings.PanelUrl)); };

            LinkLabel lnkZash = MakeFooterLink("zashboard");
            lnkZash.Click += delegate { OpenZashboard(); };
            leftLinks.Controls.Add(lnkPanel);
            leftLinks.Controls.Add(lnkZash);

            Panel grip = new Panel();
            grip.Dock = DockStyle.Right;
            grip.Width = S(20);
            grip.Cursor = Cursors.SizeNWSE;
            grip.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen gp = new Pen(Theme.Subtle, 1.4f))
                {
                    int w = grip.Width, h = grip.Height;
                    e.Graphics.DrawLine(gp, w - S(4), h - S(12), w - S(12), h - S(4));
                    e.Graphics.DrawLine(gp, w - S(4), h - S(7), w - S(7), h - S(4));
                }
            };
            grip.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    _resizing = true;
                    _resizeStartScreen = Cursor.Position;
                    _resizeStartSize = this.Size;
                    grip.Capture = true;
                }
            };
            grip.MouseMove += delegate
            {
                if (!_resizing) return;
                Point cur = Cursor.Position;
                int nw = Math.Max(S(680), Math.Min(S(1400), _resizeStartSize.Width + (cur.X - _resizeStartScreen.X)));
                int nh = Math.Max(S(420), Math.Min(S(960), _resizeStartSize.Height + (cur.Y - _resizeStartScreen.Y)));
                this.Size = new Size(nw, nh);
            };
            grip.MouseUp += delegate
            {
                if (!_resizing) return;
                _resizing = false;
                grip.Capture = false;
                _settings.Width = this.Width;
                _settings.Height = this.Height;
                _settings.Save();
            };

            LinkLabel lnkQuit = MakeFooterLink("退出");
            lnkQuit.Dock = DockStyle.Right;
            lnkQuit.Width = S(42);
            lnkQuit.TextAlign = ContentAlignment.MiddleRight;
            lnkQuit.LinkColor = Theme.Muted;
            lnkQuit.Click += delegate
            {
                _reallyExit = true;
                _tray.Visible = false;
                Application.Exit();
            };

            footerRow.Controls.Add(leftLinks);
            footerRow.Controls.Add(lnkQuit);
            footerRow.Controls.Add(grip);
            footer.Controls.Add(footerRow);
            footer.Controls.Add(_lblFooterStatus);

            // Header with geometric cat brand logo + crisp vector icon buttons
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = S(60);
            header.BackColor = Theme.Inner;
            header.Padding = new Padding(S(14), 0, S(10), 0);
            header.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1f))
                    e.Graphics.DrawLine(p, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            header.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    Native.ReleaseCapture();
                    Native.SendMessage(this.Handle, Native.WM_NCLBUTTONDOWN, Native.HT_CAPTION, 0);
                }
            };

            _brandBox = new Panel();
            _brandBox.Size = new Size(S(32), S(32));
            _brandBox.Location = new Point(S(14), S(14));
            _brandBox.BackColor = Theme.Inner;
            _brandBox.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle bg = new Rectangle(0, 0, _brandBox.Width - 1, _brandBox.Height - 1);
                using (GraphicsPath bp = Theme.RoundRect(bg, S(8)))
                using (SolidBrush br = new SolidBrush(_state.Online ? Theme.AccentSoft : Theme.DangerSoft))
                using (Pen pen = new Pen(_state.Online ? Theme.AccentBorder : Theme.Danger, 1f))
                {
                    e.Graphics.FillPath(br, bp);
                    e.Graphics.DrawPath(pen, bp);
                }
                Rectangle logoR = new Rectangle(S(6), S(6), _brandBox.Width - S(12), _brandBox.Height - S(12));
                Theme.DrawCatLogo(e.Graphics, logoR, _state.Online ? Theme.Accent : Theme.Danger, Theme.Inner);
            };

            Label lblTitle = new Label();
            lblTitle.Text = "Mihomo Panel";
            lblTitle.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            lblTitle.ForeColor = Theme.Text;
            lblTitle.Location = new Point(S(54), S(11));
            lblTitle.AutoSize = true;

            _lblSubTitle = new Label();
            _lblSubTitle.Text = "正在连接...";
            _lblSubTitle.Font = new Font("Microsoft YaHei UI", 8f);
            _lblSubTitle.ForeColor = Theme.Muted;
            _lblSubTitle.Location = new Point(S(55), S(33));
            _lblSubTitle.AutoSize = true;

            VectorIconButton btnClose = new VectorIconButton();
            btnClose.IconKind = "close";
            btnClose.Size = new Size(S(32), S(32));
            btnClose.Location = new Point(header.Width - S(40), S(14));
            btnClose.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnClose.Click += delegate { this.Hide(); };

            VectorIconButton btnGear = new VectorIconButton();
            btnGear.IconKind = "gear";
            btnGear.Size = new Size(S(32), S(32));
            btnGear.Location = new Point(header.Width - S(76), S(14));
            btnGear.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnGear.Click += delegate
            {
                _settingsOpen = !_settingsOpen;
                _settingsPanel.Visible = _settingsOpen;
                _txtUrl.Text = _settings.PanelUrl;
                _txtUser.Text = _settings.PanelUser;
                _txtPass.Text = _settings.PanelPass;
            };

            VectorIconButton btnRefresh = new VectorIconButton();
            btnRefresh.IconKind = "refresh";
            btnRefresh.Size = new Size(S(32), S(32));
            btnRefresh.Location = new Point(header.Width - S(112), S(14));
            btnRefresh.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnRefresh.Click += delegate
            {
                _statusMsg = "";
                UpdateStatusLabel();
                FetchStateAsync();
                FetchStatsAsync();
            };

            header.Controls.Add(_brandBox);
            header.Controls.Add(lblTitle);
            header.Controls.Add(_lblSubTitle);
            header.Controls.Add(btnRefresh);
            header.Controls.Add(btnGear);
            header.Controls.Add(btnClose);

            // Settings drawer
            _settingsPanel = new Panel();
            _settingsPanel.Dock = DockStyle.Top;
            _settingsPanel.Height = S(106);
            _settingsPanel.BackColor = Theme.Surface;
            _settingsPanel.Visible = false;
            _settingsPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1f))
                    e.Graphics.DrawLine(p, 0, _settingsPanel.Height - 1, _settingsPanel.Width, _settingsPanel.Height - 1);
            };

            Label lblUrl = new Label();
            lblUrl.Text = "面板地址 / 账号密码（免密留空密码）";
            lblUrl.ForeColor = Theme.Muted;
            lblUrl.Font = new Font("Microsoft YaHei UI", 8f);
            lblUrl.Location = new Point(S(14), S(8));
            lblUrl.AutoSize = true;

            _txtUrl = new TextBox();
            _txtUrl.BackColor = Theme.InputBg;
            _txtUrl.ForeColor = Theme.Text;
            _txtUrl.BorderStyle = BorderStyle.FixedSingle;
            _txtUrl.Location = new Point(S(14), S(30));
            _txtUrl.Width = Math.Max(S(200), this.ClientSize.Width - S(98));
            _txtUrl.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            _txtUrl.Text = _settings.PanelUrl;

            _txtUser = new TextBox();
            _txtUser.BackColor = Theme.InputBg;
            _txtUser.ForeColor = Theme.Text;
            _txtUser.BorderStyle = BorderStyle.FixedSingle;
            _txtUser.Location = new Point(S(14), S(64));
            _txtUser.Width = S(120);
            _txtUser.Text = string.IsNullOrEmpty(_settings.PanelUser) ? "admin" : _settings.PanelUser;

            _txtPass = new TextBox();
            _txtPass.BackColor = Theme.InputBg;
            _txtPass.ForeColor = Theme.Text;
            _txtPass.BorderStyle = BorderStyle.FixedSingle;
            _txtPass.UseSystemPasswordChar = true;
            _txtPass.Location = new Point(S(142), S(64));
            _txtPass.Width = Math.Max(S(120), this.ClientSize.Width - S(226));
            _txtPass.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            _txtPass.Text = _settings.PanelPass ?? "";

            Helpers.AuthUser = _settings.PanelUser;
            Helpers.AuthPass = _settings.PanelPass;

            PillButton btnSave = new PillButton();
            btnSave.Text = "保存";
            btnSave.Active = true;
            btnSave.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            btnSave.Size = new Size(S(62), S(27));
            btnSave.Location = new Point(this.ClientSize.Width - S(76), S(62));
            btnSave.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnSave.Click += delegate
            {
                _settings.PanelUrl = Helpers.BaseUrl(_txtUrl.Text);
                _settings.PanelUser = _txtUser.Text.Trim();
                _settings.PanelPass = _txtPass.Text;
                _settings.Save();
                Helpers.AuthUser = _settings.PanelUser;
                Helpers.AuthPass = _settings.PanelPass;
                _settingsOpen = false;
                _settingsPanel.Visible = false;
                FetchStateAsync();
                FetchStatsAsync();
            };

            _settingsPanel.Controls.Add(lblUrl);
            _settingsPanel.Controls.Add(_txtUrl);
            _settingsPanel.Controls.Add(_txtUser);
            _settingsPanel.Controls.Add(_txtPass);
            _settingsPanel.Controls.Add(btnSave);

            // Stats 4-tile bar
            Panel statsWrap = new Panel();
            statsWrap.Dock = DockStyle.Top;
            statsWrap.Height = S(64);
            statsWrap.BackColor = Theme.Bg;
            statsWrap.Padding = new Padding(S(12), S(10), S(12), S(6));

            TableLayoutPanel statsTbl = new TableLayoutPanel();
            statsTbl.Dock = DockStyle.Fill;
            statsTbl.BackColor = Theme.Bg;
            statsTbl.ColumnCount = 4;
            statsTbl.RowCount = 1;
            for (int i = 0; i < 4; i++)
                statsTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

            _lblConns = AddStatTile(statsTbl, 0, "连接", "0", Theme.Text);
            _lblDown = AddStatTile(statsTbl, 1, "下行", "0 B/s", Theme.Accent);
            _lblUp = AddStatTile(statsTbl, 2, "上行", "0 B/s", Theme.Text);
            _lblMem = AddStatTile(statsTbl, 3, "内存", "0.0 MB", Theme.Text);
            statsWrap.Controls.Add(statsTbl);

            // Quota card container
            _quotaPanel = new SmoothPanel();
            _quotaPanel.Dock = DockStyle.Top;
            _quotaPanel.Height = 0;
            _quotaPanel.BackColor = Theme.Bg;
            _quotaPanel.Visible = false;
            _quotaPanel.Resize += delegate { if (_quotaPanel.Visible) RenderQuotas(); };

            // Mode segmented buttons
            Panel modeWrap = new Panel();
            modeWrap.Dock = DockStyle.Top;
            modeWrap.Height = S(48);
            modeWrap.BackColor = Theme.Bg;
            modeWrap.Padding = new Padding(S(12), S(6), S(12), S(6));

            TableLayoutPanel modeTbl = new TableLayoutPanel();
            modeTbl.Dock = DockStyle.Fill;
            modeTbl.ColumnCount = 3;
            for (int i = 0; i < 3; i++)
                modeTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));

            _btnRule = MakeModeBtn("规则模式", "rule");
            _btnGlobal = MakeModeBtn("全局代理", "global");
            _btnDirect = MakeModeBtn("全部直连", "direct");
            modeTbl.Controls.Add(_btnRule, 0, 0);
            modeTbl.Controls.Add(_btnGlobal, 1, 0);
            modeTbl.Controls.Add(_btnDirect, 2, 0);
            modeWrap.Controls.Add(modeTbl);

            // Search box with crisp magnifier icon
            Panel searchWrap = new Panel();
            searchWrap.Dock = DockStyle.Top;
            searchWrap.Height = S(44);
            searchWrap.BackColor = Theme.Bg;
            searchWrap.Padding = new Padding(S(12), S(2), S(12), S(8));

            RoundedCard searchBox = new RoundedCard();
            searchBox.Dock = DockStyle.Fill;
            searchBox.FillColor = Theme.InputBg;
            searchBox.BorderColor = Theme.Border;
            searchBox.Radius = S(8);
            searchBox.Padding = new Padding(S(30), S(6), S(10), S(5));
            searchBox.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(0, 0, searchBox.Width - 1, searchBox.Height - 1);
                using (GraphicsPath bp = Theme.RoundRect(r, searchBox.Radius))
                using (SolidBrush br = new SolidBrush(Theme.InputBg))
                using (Pen pen = new Pen(Theme.Border, 1f))
                {
                    g.FillPath(br, bp);
                    g.DrawPath(pen, bp);
                }
                float cx = S(14);
                float cy = searchBox.Height / 2f - S(1);
                float cr = S(4);
                using (Pen mp = new Pen(Theme.Subtle, 1.5f))
                {
                    mp.StartCap = LineCap.Round; mp.EndCap = LineCap.Round;
                    g.DrawEllipse(mp, cx - cr, cy - cr, cr * 2, cr * 2);
                    g.DrawLine(mp, cx + cr * 0.7f, cy + cr * 0.7f, cx + cr * 1.45f, cy + cr * 1.45f);
                }
            };

            _txtSearch = new TextBox();
            _txtSearch.Dock = DockStyle.Fill;
            _txtSearch.BackColor = Theme.InputBg;
            _txtSearch.ForeColor = Theme.Text;
            _txtSearch.BorderStyle = BorderStyle.None;
            _txtSearch.Font = new Font("Microsoft YaHei UI", 9f);
            _txtSearch.TextChanged += delegate { RefreshGroupCanvas(); };
            searchBox.Controls.Add(_txtSearch);
            searchWrap.Controls.Add(searchBox);

            // Group canvas
            _groupCanvas = new GroupListCanvas(_dpi);
            _groupCanvas.Dock = DockStyle.Fill;
            _groupCanvas.OnToggleGroup = delegate(string gName)
            {
                _expandedGroup = (_expandedGroup == gName) ? null : gName;
                RefreshGroupCanvas();
            };
            _groupCanvas.OnSelectNode = delegate(string gName, string nodeName) { SelectNodeAsync(gName, nodeName); };
            _groupCanvas.OnTestNode = delegate(string nodeName) { TestNodeDelayAsync(nodeName); };

            // Horizontal 2-column body: Left (stats + quotas + mode + sparkline) | Right (search + groups/nodes)
            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Bg;

            Panel leftCol = new Panel();
            leftCol.Dock = DockStyle.Left;
            leftCol.Width = S(360);
            leftCol.BackColor = Theme.Bg;
            leftCol.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1f))
                    e.Graphics.DrawLine(p, leftCol.Width - 1, 0, leftCol.Width - 1, leftCol.Height);
            };

            Panel sparkWrap = new Panel();
            sparkWrap.Dock = DockStyle.Fill;
            sparkWrap.BackColor = Theme.Bg;
            sparkWrap.Padding = new Padding(S(12), S(4), S(12), S(12));
            _sparkline = new SparklineCard(_dpi);
            _sparkline.Dock = DockStyle.Fill;
            sparkWrap.Controls.Add(_sparkline);

            leftCol.Controls.Add(sparkWrap);
            leftCol.Controls.Add(modeWrap);
            leftCol.Controls.Add(_quotaPanel);
            leftCol.Controls.Add(statsWrap);

            Panel rightCol = new Panel();
            rightCol.Dock = DockStyle.Fill;
            rightCol.BackColor = Theme.Bg;
            rightCol.Padding = new Padding(0, S(6), 0, 0);
            rightCol.Controls.Add(_groupCanvas);
            rightCol.Controls.Add(searchWrap);

            body.Controls.Add(rightCol);
            body.Controls.Add(leftCol);

            this.Controls.Add(body);
            this.Controls.Add(_settingsPanel);
            this.Controls.Add(header);
            this.Controls.Add(footer);
        }

        private void BuildTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Renderer = new DarkMenuRenderer();
            _trayMenu.BackColor = Theme.Surface;
            _trayMenu.ForeColor = Theme.Text;
            _trayMenu.Font = new Font("Microsoft YaHei UI", 9f);

            _miModeRoot = new ToolStripMenuItem("出站模式 (规则)");
            _miRule = new ToolStripMenuItem("规则模式", null, delegate { SetModeAsync("rule"); });
            _miGlobal = new ToolStripMenuItem("全局代理", null, delegate { SetModeAsync("global"); });
            _miDirect = new ToolStripMenuItem("全部直连", null, delegate { SetModeAsync("direct"); });
            _miModeRoot.DropDownItems.Add(_miRule);
            _miModeRoot.DropDownItems.Add(_miGlobal);
            _miModeRoot.DropDownItems.Add(_miDirect);

            _miSubs = new ToolStripMenuItem("订阅");
            _miProxies = new ToolStripMenuItem("代理");

            _miAutoStart = new ToolStripMenuItem("开机自启", null, delegate
            {
                bool next = !Helpers.IsAutoStartEnabled();
                Helpers.SetAutoStart(next);
                _miAutoStart.Checked = next;
            });
            _miAutoStart.Checked = Helpers.IsAutoStartEnabled();

            _trayMenu.Items.Add("打开仪表板", null, delegate { OpenUrl(Helpers.BaseUrl(_settings.PanelUrl)); });
            _trayMenu.Items.Add("打开 zashboard", null, delegate { OpenZashboard(); });
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_miModeRoot);
            _trayMenu.Items.Add(_miSubs);
            _trayMenu.Items.Add(_miProxies);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_miAutoStart);
            _trayMenu.Items.Add("退出", null, delegate
            {
                _reallyExit = true;
                _tray.Visible = false;
                Application.Exit();
            });
            _trayMenu.Opening += delegate { RebuildTraySubmenus(); };

            _tray = new NotifyIcon();
            _tray.Icon = Helpers.LoadAppIcon();
            _tray.Text = "Mihomo Panel";
            _tray.ContextMenuStrip = _trayMenu;
            _tray.Visible = true;
            _tray.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) TogglePopup();
            };
        }

        private void RebuildTraySubmenus()
        {
            _miModeRoot.Text = "出站模式 (" + Helpers.ModeLabel(_state.Mode) + ")";
            _miSubs.DropDownItems.Clear();
            if (_state.Providers.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("暂无订阅");
                empty.Enabled = false;
                _miSubs.DropDownItems.Add(empty);
            }
            else
            {
                for (int i = 0; i < _state.Providers.Count; i++)
                {
                    ProviderModel p = _state.Providers[i];
                    string extra = p.Total > 0 ? "  剩 " + Helpers.FormatQuota(p.Remain) + " / " + Helpers.FormatQuota(p.Total) : "";
                    if (p.ResetDay >= 1 && p.ResetDay <= 31) extra += " · " + p.ResetDay.ToString() + "日重置";
                    ToolStripMenuItem mi = new ToolStripMenuItem(p.Name + extra);
                    mi.Enabled = false;
                    _miSubs.DropDownItems.Add(mi);
                }
            }

            _miProxies.DropDownItems.Clear();
            string[] priority = new string[] { "手动选择", "节点选择", "自动优选", "故障转移", "漏网之鱼", "AI服务", "YouTube", "Netflix", "Telegram", "GitHub" };
            List<GroupModel> gs = new List<GroupModel>();
            for (int i = 0; i < _state.Groups.Count; i++)
            {
                GroupModel g = _state.Groups[i];
                if (g.Name == "GLOBAL" && _state.Mode != "global") continue;
                gs.Add(g);
            }
            gs.Sort(delegate(GroupModel a, GroupModel b)
            {
                int ia = Array.IndexOf(priority, a.Name);
                int ib = Array.IndexOf(priority, b.Name);
                if (ia < 0) ia = 999;
                if (ib < 0) ib = 999;
                if (ia != ib) return ia.CompareTo(ib);
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });

            Dictionary<string, int> provOrder = new Dictionary<string, int>();
            for (int i = 0; i < _state.Providers.Count; i++)
                provOrder[_state.Providers[i].Name] = i;

            for (int i = 0; i < gs.Count; i++)
            {
                GroupModel g = gs[i];
                ToolStripMenuItem gm = new ToolStripMenuItem(g.Name);
                if (g.Type == "Selector")
                {
                    List<string> nodes = new List<string>(g.All);
                    Dictionary<string, int> origIdx = new Dictionary<string, int>();
                    for (int j = 0; j < nodes.Count; j++) origIdx[nodes[j]] = j;
                    nodes.Sort(delegate(string a, string b)
                    {
                        string pA = _state.NodeProviderMap.ContainsKey(a) ? _state.NodeProviderMap[a] : "";
                        string pB = _state.NodeProviderMap.ContainsKey(b) ? _state.NodeProviderMap[b] : "";
                        int rA = provOrder.ContainsKey(pA) ? provOrder[pA] : 9999;
                        int rB = provOrder.ContainsKey(pB) ? provOrder[pB] : 9999;
                        if (rA != rB) return rA.CompareTo(rB);
                        return origIdx[a].CompareTo(origIdx[b]);
                    });
                    int maxItems = Math.Min(40, nodes.Count);
                    for (int j = 0; j < maxItems; j++)
                    {
                        string nn = nodes[j];
                        string prov = _state.NodeProviderMap.ContainsKey(nn) ? _state.NodeProviderMap[nn] : "";
                        int? d = _state.DelayCache.ContainsKey(nn) && _state.DelayCache[nn] > 0 ? (int?)_state.DelayCache[nn] : null;
                        string label = nn;
                        if (!string.IsNullOrEmpty(prov)) label += "  [" + prov + "]";
                        if (d.HasValue) label += "  " + d.Value.ToString() + "ms";
                        ToolStripMenuItem ni = new ToolStripMenuItem(label);
                        ni.Checked = (nn == g.Now);
                        string gn = g.Name;
                        string nCopy = nn;
                        ni.Click += delegate { SelectNodeAsync(gn, nCopy); };
                        gm.DropDownItems.Add(ni);
                    }
                }
                else
                {
                    ToolStripMenuItem cur = new ToolStripMenuItem("当前: " + g.ActiveLeaf);
                    cur.Enabled = false;
                    gm.DropDownItems.Add(cur);
                }
                _miProxies.DropDownItems.Add(gm);
            }
        }

        private void TogglePopup()
        {
            if (this.Visible) { this.Hide(); return; }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = wa.Right - this.Width - S(12);
            int y = wa.Bottom - this.Height - S(12);
            if (x < wa.Left + S(8)) x = wa.Left + S(8);
            if (y < wa.Top + S(8)) y = wa.Top + S(8);
            this.Location = new Point(x, y);
            this.Show();
            this.Activate();
            FetchStateAsync();
            FetchStatsAsync();
        }

        private LinkLabel MakeFooterLink(string text)
        {
            LinkLabel l = new LinkLabel();
            l.Text = text;
            l.LinkColor = Theme.Text;
            l.ActiveLinkColor = Theme.Accent;
            l.LinkBehavior = LinkBehavior.HoverUnderline;
            l.AutoSize = true;
            l.Font = new Font("Microsoft YaHei UI", 8.5f);
            return l;
        }

        private Label AddStatTile(TableLayoutPanel tbl, int col, string title, string val, Color valColor)
        {
            RoundedCard tile = new RoundedCard();
            tile.Dock = DockStyle.Fill;
            tile.FillColor = Theme.Surface;
            tile.BorderColor = Theme.Border;
            tile.Radius = S(8);
            tile.Margin = new Padding(col == 0 ? 0 : S(4), 0, col == 3 ? 0 : S(4), 0);

            Label lt = new Label();
            lt.Text = title;
            lt.ForeColor = Theme.Subtle;
            lt.Font = new Font("Microsoft YaHei UI", 7.3f);
            lt.Dock = DockStyle.Top;
            lt.Height = S(18);
            lt.TextAlign = ContentAlignment.BottomCenter;
            lt.BackColor = Color.Transparent;

            Label lv = new Label();
            lv.Text = val;
            lv.ForeColor = valColor;
            lv.Font = new Font("Consolas", 9.3f, FontStyle.Bold);
            lv.Dock = DockStyle.Fill;
            lv.TextAlign = ContentAlignment.MiddleCenter;
            lv.BackColor = Color.Transparent;

            tile.Controls.Add(lv);
            tile.Controls.Add(lt);
            tbl.Controls.Add(tile, col, 0);
            return lv;
        }

        private PillButton MakeModeBtn(string label, string value)
        {
            PillButton b = new PillButton();
            b.Text = label;
            b.Dock = DockStyle.Fill;
            b.Margin = new Padding(S(3), 0, S(3), 0);
            b.Font = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Bold);
            b.Radius = S(8);
            b.Click += delegate { SetModeAsync(value); };
            return b;
        }

        private void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }

        private void OpenZashboard()
        {
            try
            {
                Uri u = new Uri(Helpers.BaseUrl(_settings.PanelUrl));
                OpenUrl("http://" + u.Host + ":9999/ui/");
            }
            catch { }
        }

        private void FetchStateAsync()
        {
            string url = Helpers.BaseUrl(_settings.PanelUrl) + "/api/state";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string raw = Helpers.HttpGet(url, 6000);
                    StateSnapshot snap = ParseState(raw);
                    this.BeginInvoke(new MethodInvoker(delegate
                    {
                        _state = snap;
                        UpdateHeaderAndModes();
                        RenderQuotas();
                        RefreshGroupCanvas();
                        UpdateTrayTooltip();
                    }));
                }
                catch
                {
                    this.BeginInvoke(new MethodInvoker(delegate
                    {
                        _state.Online = false;
                        UpdateHeaderAndModes();
                        UpdateTrayTooltip();
                    }));
                }
            });
        }

        private void FetchStatsAsync()
        {
            string url = Helpers.BaseUrl(_settings.PanelUrl) + "/api/stats";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string raw = Helpers.HttpGet(url, 4000);
                    StatsSnapshot snap = ParseStats(raw);
                    this.BeginInvoke(new MethodInvoker(delegate
                    {
                        _stats = snap;
                        _lblConns.Text = snap.Connections.ToString();
                        _lblDown.Text = Helpers.FormatRate(snap.Down);
                        _lblUp.Text = Helpers.FormatRate(snap.Up);
                        _lblMem.Text = Helpers.FormatMem(snap.Mem);
                        if (_sparkline != null) _sparkline.Push(snap.Down, snap.Up);
                        RefreshGroupCanvas();
                        UpdateTrayTooltip();
                    }));
                }
                catch { }
            });
        }

        private void SetModeAsync(string mode)
        {
            string url = Helpers.BaseUrl(_settings.PanelUrl) + "/api/mode";
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["mode"] = mode;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Helpers.HttpPostJson(url, payload, 6000);
                    this.BeginInvoke(new MethodInvoker(delegate
                    {
                        _state.Mode = mode;
                        _statusMsg = "已切换为" + Helpers.ModeLabel(mode) + "模式";
                        UpdateHeaderAndModes();
                        UpdateStatusLabel();
                        FetchStateAsync();
                    }));
                }
                catch
                {
                    this.BeginInvoke(new MethodInvoker(delegate
                    {
                        _statusMsg = "切换模式失败";
                        UpdateStatusLabel();
                    }));
                }
            });
        }

        private void SelectNodeAsync(string group, string target)
        {
            string url = Helpers.BaseUrl(_settings.PanelUrl) + "/api/proxy";
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["group"] = group;
            payload["target"] = target;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Helpers.HttpPostJson(url, payload, 6000);
                    this.BeginInvoke(new MethodInvoker(delegate
                    {
                        _statusMsg = group + " → " + target;
                        UpdateStatusLabel();
                        FetchStateAsync();
                    }));
                }
                catch
                {
                    this.BeginInvoke(new MethodInvoker(delegate
                    {
                        _statusMsg = "切换节点失败";
                        UpdateStatusLabel();
                    }));
                }
            });
        }

        private void TestNodeDelayAsync(string nodeName)
        {
            _testingNode = nodeName;
            RefreshGroupCanvas();
            string url = Helpers.BaseUrl(_settings.PanelUrl) + "/api/node/delay";
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["name"] = nodeName;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Helpers.HttpPostJson(url, payload, 6000); }
                catch { }
                this.BeginInvoke(new MethodInvoker(delegate
                {
                    _testingNode = null;
                    FetchStateAsync();
                }));
            });
        }

        private StateSnapshot ParseState(string raw)
        {
            StateSnapshot snap = new StateSnapshot();
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(raw);
            if (root == null) return snap;

            snap.Online = root.ContainsKey("online") && Convert.ToBoolean(root["online"]);
            if (root.ContainsKey("mode") && root["mode"] != null) snap.Mode = root["mode"].ToString();

            if (root.ContainsKey("delay_cache") && root["delay_cache"] is Dictionary<string, object>)
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)root["delay_cache"])
                    snap.DelayCache[kv.Key] = AppSettings.ToInt(kv.Value, 0);

            if (root.ContainsKey("node_provider_map") && root["node_provider_map"] is Dictionary<string, object>)
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)root["node_provider_map"])
                    if (kv.Value != null) snap.NodeProviderMap[kv.Key] = kv.Value.ToString();

            if (root.ContainsKey("providers") && root["providers"] is ArrayList)
            {
                foreach (object item in (ArrayList)root["providers"])
                {
                    Dictionary<string, object> d = item as Dictionary<string, object>;
                    if (d == null) continue;
                    ProviderModel pm = new ProviderModel();
                    pm.Name = d.ContainsKey("name") && d["name"] != null ? d["name"].ToString() : "";
                    pm.Enabled = !d.ContainsKey("enabled") || Convert.ToBoolean(d["enabled"]);
                    pm.ResetDay = d.ContainsKey("reset_day") ? AppSettings.ToInt(d["reset_day"], 0) : 0;
                    if (d.ContainsKey("subscription_info") && d["subscription_info"] is Dictionary<string, object>)
                    {
                        Dictionary<string, object> sub = (Dictionary<string, object>)d["subscription_info"];
                        pm.Total = sub.ContainsKey("total") ? Helpers.ToDouble(sub["total"]) : 0;
                        pm.Used = sub.ContainsKey("used") ? Helpers.ToDouble(sub["used"]) : 0;
                        pm.Remain = sub.ContainsKey("remain") ? Helpers.ToDouble(sub["remain"]) : Math.Max(0, pm.Total - pm.Used);
                        pm.Expire = sub.ContainsKey("expire") ? Helpers.ToLong(sub["expire"]) : 0;
                    }
                    snap.Providers.Add(pm);
                }
            }

            if (root.ContainsKey("nodes") && root["nodes"] is ArrayList)
            {
                foreach (object item in (ArrayList)root["nodes"])
                {
                    Dictionary<string, object> d = item as Dictionary<string, object>;
                    if (d == null) continue;
                    NodeModel nm = new NodeModel();
                    nm.Name = d.ContainsKey("name") && d["name"] != null ? d["name"].ToString() : "";
                    nm.Provider = d.ContainsKey("provider") && d["provider"] != null ? d["provider"].ToString() : "";
                    nm.Delay = d.ContainsKey("delay") ? Helpers.ToNullableInt(d["delay"]) : null;
                    if (!string.IsNullOrEmpty(nm.Name)) snap.NodeMap[nm.Name] = nm;
                }
            }

            if (root.ContainsKey("groups") && root["groups"] is ArrayList)
            {
                foreach (object item in (ArrayList)root["groups"])
                {
                    Dictionary<string, object> d = item as Dictionary<string, object>;
                    if (d == null) continue;
                    GroupModel gm = new GroupModel();
                    gm.Name = d.ContainsKey("name") && d["name"] != null ? d["name"].ToString() : "";
                    gm.Type = d.ContainsKey("type") && d["type"] != null ? d["type"].ToString() : "";
                    gm.Now = d.ContainsKey("now") && d["now"] != null ? d["now"].ToString() : "";
                    gm.Delay = d.ContainsKey("delay") ? Helpers.ToNullableInt(d["delay"]) : null;
                    if (d.ContainsKey("chain") && d["chain"] is ArrayList)
                        foreach (object c in (ArrayList)d["chain"])
                            if (c != null) gm.Chain.Add(c.ToString());
                    if (d.ContainsKey("all") && d["all"] is ArrayList)
                        foreach (object a in (ArrayList)d["all"])
                            if (a != null) gm.All.Add(a.ToString());
                    snap.Groups.Add(gm);
                }
            }
            return snap;
        }

        private StatsSnapshot ParseStats(string raw)
        {
            StatsSnapshot snap = new StatsSnapshot();
            JavaScriptSerializer js = new JavaScriptSerializer();
            Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(raw);
            if (d == null) return snap;
            if (d.ContainsKey("up")) snap.Up = Helpers.ToDouble(d["up"]);
            if (d.ContainsKey("down")) snap.Down = Helpers.ToDouble(d["down"]);
            if (d.ContainsKey("mem")) snap.Mem = Helpers.ToDouble(d["mem"]);
            if (d.ContainsKey("connections")) snap.Connections = AppSettings.ToInt(d["connections"], 0);
            if (d.ContainsKey("group_rates") && d["group_rates"] is Dictionary<string, object>)
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)d["group_rates"])
                    snap.GroupRates[kv.Key] = Helpers.ToDouble(kv.Value);
            return snap;
        }

        private void RefreshGroupCanvas()
        {
            _groupCanvas.UpdateData(_state, _stats, _expandedGroup, _testingNode, _txtSearch.Text);
        }

        private void UpdateHeaderAndModes()
        {
            _brandBox.Invalidate();
            string host = Helpers.BaseUrl(_settings.PanelUrl).Replace("http://", "").Replace("https://", "");
            _lblSubTitle.Text = _state.Online ? host + " · " + Helpers.ModeLabel(_state.Mode) + "模式" : "无法连接面板";

            _btnRule.Active = (_state.Mode == "rule"); _btnRule.Invalidate();
            _btnGlobal.Active = (_state.Mode == "global"); _btnGlobal.Invalidate();
            _btnDirect.Active = (_state.Mode == "direct"); _btnDirect.Invalidate();

            _miRule.Checked = _state.Mode == "rule";
            _miGlobal.Checked = _state.Mode == "global";
            _miDirect.Checked = _state.Mode == "direct";
        }

        private void UpdateStatusLabel()
        {
            _lblFooterStatus.Text = _statusMsg ?? "";
            _lblFooterStatus.Visible = !string.IsNullOrEmpty(_statusMsg);
        }

        private void UpdateTrayTooltip()
        {
            string tip = _state.Online
                ? string.Format("Mihomo · {0} · ↓{1} · {2}连接",
                    Helpers.ModeLabel(_state.Mode),
                    Helpers.FormatRate(_stats.Down),
                    _stats.Connections)
                : "Mihomo Panel · 离线";
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            try { _tray.Text = tip; } catch { }
        }

        private void RenderQuotas()
        {
            _quotaPanel.SuspendLayout();
            _quotaPanel.Controls.Clear();
            List<ProviderModel> items = new List<ProviderModel>();
            for (int i = 0; i < _state.Providers.Count; i++)
                if (_state.Providers[i].Enabled && _state.Providers[i].Total > 0) items.Add(_state.Providers[i]);

            if (items.Count == 0)
            {
                _quotaPanel.Visible = false;
                _quotaPanel.Height = 0;
                _quotaPanel.ResumeLayout();
                return;
            }

            _quotaPanel.Visible = true;
            int padX = S(12);
            int cardW = Math.Max(S(200), _quotaPanel.ClientSize.Width - padX * 2);
            int rowH = S(34);
            int gap = S(9);
            int cardH = S(11) * 2 + items.Count * rowH + (items.Count - 1) * gap;

            RoundedCard card = new RoundedCard();
            card.Location = new Point(padX, S(2));
            card.Size = new Size(cardW, cardH);
            card.FillColor = Theme.Surface;
            card.BorderColor = Theme.Border;
            card.Radius = S(9);

            int ry = S(11);
            int innerW = cardW - S(24);
            for (int i = 0; i < items.Count; i++)
            {
                ProviderModel p = items[i];
                double ratio = Math.Min(1.0, Math.Max(0.0, p.Remain / Math.Max(1.0, p.Total)));
                Color col = ratio > 0.35 ? Theme.Accent : (ratio > 0.15 ? Theme.Amber : Theme.Danger);

                Panel row = new Panel();
                row.Location = new Point(S(12), ry);
                row.Size = new Size(innerW, rowH);
                row.BackColor = Color.Transparent;

                string subTag = "";
                if (p.ResetDay >= 1 && p.ResetDay <= 31)
                    subTag = "  每月" + p.ResetDay.ToString() + "日重置";
                else
                {
                    string exp = Helpers.FormatExpire(p.Expire);
                    if (!string.IsNullOrEmpty(exp)) subTag = "  到期 " + exp;
                }

                Label ln = new Label();
                ln.Text = p.Name + subTag;
                ln.ForeColor = Theme.Text;
                ln.Font = new Font("Microsoft YaHei UI", 8.4f, FontStyle.Bold);
                ln.Location = new Point(0, 0);
                ln.AutoSize = true;
                ln.BackColor = Color.Transparent;

                Label lq = new Label();
                lq.Text = "剩 " + Helpers.FormatQuota(p.Remain) + " / " + Helpers.FormatQuota(p.Total);
                lq.ForeColor = col;
                lq.Font = new Font("Consolas", 8.4f, FontStyle.Bold);
                lq.Dock = DockStyle.Right;
                lq.AutoSize = true;
                lq.BackColor = Color.Transparent;

                QuotaBar qb = new QuotaBar();
                qb.Location = new Point(0, S(23));
                qb.Size = new Size(innerW, Math.Max(5, S(6)));
                qb.SetProgress(ratio, col);

                row.Controls.Add(ln);
                row.Controls.Add(lq);
                row.Controls.Add(qb);
                card.Controls.Add(row);
                ry += rowH + gap;
            }
            _quotaPanel.Controls.Add(card);
            _quotaPanel.Height = cardH + S(6);
            _quotaPanel.ResumeLayout();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\MihomoPanelWinTray", out createdNew))
            {
                if (!createdNew) return;
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}
