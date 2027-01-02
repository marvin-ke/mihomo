using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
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
[assembly: AssemblyVersion("1.0.9.0")]
[assembly: AssemblyFileVersion("1.0.9.0")]

namespace MihomoPanelWin
{
    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(42, 48, 60);           // #2a303c
        public static readonly Color Card = Color.FromArgb(36, 41, 51);         // #242933
        public static readonly Color Inner = Color.FromArgb(31, 36, 45);        // #1f242d
        public static readonly Color Border = Color.FromArgb(55, 63, 78);       // #373f4e
        public static readonly Color Primary = Color.FromArgb(159, 232, 141);   // #9fe88d
        public static readonly Color PrimaryInk = Color.FromArgb(20, 35, 22);   // #142316
        public static readonly Color Amber = Color.FromArgb(244, 184, 96);      // #f4b860
        public static readonly Color Danger = Color.FromArgb(240, 128, 128);    // #f08080
        public static readonly Color Text = Color.FromArgb(226, 232, 240);      // #e2e8f0
        public static readonly Color Muted = Color.FromArgb(139, 149, 167);     // #8b95a7
        public static readonly Color BadgeBg = Color.FromArgb(54, 62, 76);
        public static readonly Color MenuHover = Color.FromArgb(62, 72, 88);

        public static Color DelayColor(int? delay)
        {
            if (!delay.HasValue) return Muted;
            if (delay.Value <= 0) return Danger;
            if (delay.Value < 250) return Primary;
            if (delay.Value < 500) return Amber;
            return Danger;
        }

        public static string DelayText(int? delay)
        {
            if (!delay.HasValue) return "--";
            if (delay.Value <= 0) return "超时";
            return delay.Value.ToString();
        }
    }

    class AppSettings
    {
        public string PanelUrl = "http://10.0.0.205:9988";
        public int Width = 430;
        public int Height = 680;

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
                        if (d.ContainsKey("PanelUrl") && d["PanelUrl"] != null) s.PanelUrl = d["PanelUrl"].ToString().Trim();
                        if (d.ContainsKey("Width")) s.Width = Clamp(ToInt(d["Width"], 430), 360, 760);
                        if (d.ContainsKey("Height")) s.Height = Clamp(ToInt(d["Height"], 680), 420, 1000);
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
                d["PanelUrl"] = PanelUrl;
                d["Width"] = Width;
                d["Height"] = Height;
                File.WriteAllText(SettingsPath, js.Serialize(d), Encoding.UTF8);
            }
            catch { }
        }

        public static int Clamp(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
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

        public static string HttpGet(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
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
            using (Stream reqStream = req.GetRequestStream())
            {
                reqStream.Write(bytes, 0, bytes.Length);
            }
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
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
        public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Border; } }
        public override Color MenuItemSelected { get { return Theme.MenuHover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.MenuHover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.MenuHover; } }
        public override Color MenuItemPressedGradientBegin { get { return Theme.Inner; } }
        public override Color MenuItemPressedGradientEnd { get { return Theme.Inner; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Card; } }
        public override Color CheckBackground { get { return Color.FromArgb(50, 159, 232, 141); } }
        public override Color CheckSelectedBackground { get { return Color.FromArgb(70, 159, 232, 141); } }
        public override Color CheckPressedBackground { get { return Color.FromArgb(70, 159, 232, 141); } }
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

    class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
    }

    class QuotaBar : Control
    {
        private double _ratio = 1.0;
        private Color _barColor = Theme.Primary;

        public QuotaBar()
        {
            this.DoubleBuffered = true;
            this.Height = 5;
            this.BackColor = Theme.Card;
        }

        public void SetProgress(double ratio, Color color)
        {
            if (ratio < 0) ratio = 0;
            if (ratio > 1) ratio = 1;
            _ratio = ratio;
            _barColor = color;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Math.Max(1, this.Width - 1), Math.Max(1, this.Height - 1));
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(40, 255, 255, 255)))
            {
                FillRoundRect(e.Graphics, bg, rect, 2);
            }
            int fw = (int)Math.Round(rect.Width * _ratio);
            if (fw > 2)
            {
                Rectangle fr = new Rectangle(0, 0, fw, rect.Height);
                using (SolidBrush fg = new SolidBrush(_barColor))
                {
                    FillRoundRect(e.Graphics, fg, fr, 2);
                }
            }
        }

        private static void FillRoundRect(Graphics g, Brush b, Rectangle r, int rad)
        {
            using (GraphicsPath p = new GraphicsPath())
            {
                int d = rad * 2;
                p.AddArc(r.X, r.Y, d, d, 180, 90);
                p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure();
                g.FillPath(b, p);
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

        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _miModeRoot;
        private ToolStripMenuItem _miRule;
        private ToolStripMenuItem _miGlobal;
        private ToolStripMenuItem _miDirect;
        private ToolStripMenuItem _miSubs;
        private ToolStripMenuItem _miProxies;
        private ToolStripMenuItem _miAutoStart;
        private float _dpiScale = 1.0f;

        private int S(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }

        private System.Windows.Forms.Timer _statsTimer;
        private System.Windows.Forms.Timer _stateTimer;

        private Panel _dotStatus;
        private Label _lblSubTitle;
        private Panel _settingsPanel;
        private TextBox _txtUrl;
        private Label _lblConns;
        private Label _lblDown;
        private Label _lblUp;
        private Label _lblMem;
        private Panel _quotaPanel;
        private Button _btnRule;
        private Button _btnGlobal;
        private Button _btnDirect;
        private TextBox _txtSearch;
        private Panel _groupList;
        private Label _lblFooterStatus;
        private bool _settingsOpen = false;
        private bool _reallyExit = false;

        public MainForm()
        {
            _settings = AppSettings.Load();
            using (Graphics g = this.CreateGraphics())
            {
                _dpiScale = Math.Max(1.0f, g.DpiX / 96.0f);
            }

            this.AutoScaleMode = AutoScaleMode.None;
            this.Text = "Mihomo Panel";
            this.Icon = Helpers.LoadAppIcon();
            this.BackColor = Theme.Bg;
            this.ForeColor = Theme.Text;
            this.Font = new Font("Microsoft YaHei UI", 9f);
            this.FormBorderStyle = FormBorderStyle.SizableToolWindow;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.MinimumSize = new Size(S(380), S(480));
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int initW = Math.Min(Math.Max(S(430), _settings.Width), Math.Max(S(430), wa.Width - S(40)));
            int initH = Math.Min(Math.Max(S(640), _settings.Height), Math.Max(S(520), wa.Height - S(40)));
            this.Size = new Size(initW, initH);
            this.StartPosition = FormStartPosition.Manual;

            BuildUI();
            BuildTray();

            this.Deactivate += delegate
            {
                if (!_settingsOpen) this.Hide();
            };
            this.ResizeEnd += delegate
            {
                if (this.Visible && this.WindowState == FormWindowState.Normal)
                {
                    _settings.Width = this.Width;
                    _settings.Height = this.Height;
                    _settings.Save();
                }
            };
            this.FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!_reallyExit)
                {
                    e.Cancel = true;
                    this.Hide();
                }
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
            // Footer (dock bottom)
            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = S(52);
            footer.BackColor = Theme.Card;
            footer.Padding = new Padding(S(12), S(4), S(12), S(6));

            _lblFooterStatus = new Label();
            _lblFooterStatus.Dock = DockStyle.Top;
            _lblFooterStatus.Height = S(18);
            _lblFooterStatus.ForeColor = Theme.Primary;
            _lblFooterStatus.Font = new Font("Microsoft YaHei UI", 8f);
            _lblFooterStatus.TextAlign = ContentAlignment.MiddleCenter;
            _lblFooterStatus.Text = "";

            Panel footerBtns = new Panel();
            footerBtns.Dock = DockStyle.Fill;

            FlowLayoutPanel leftLinks = new FlowLayoutPanel();
            leftLinks.Dock = DockStyle.Fill;
            leftLinks.FlowDirection = FlowDirection.LeftToRight;
            leftLinks.WrapContents = false;
            leftLinks.Padding = new Padding(0, S(3), 0, 0);

            LinkLabel lnkPanel = MakeFooterLink("打开面板");
            lnkPanel.Margin = new Padding(0, 0, S(12), 0);
            lnkPanel.Click += delegate { OpenUrl(Helpers.BaseUrl(_settings.PanelUrl)); };

            LinkLabel lnkZash = MakeFooterLink("zashboard");
            lnkZash.Click += delegate { OpenZashboard(); };

            leftLinks.Controls.Add(lnkPanel);
            leftLinks.Controls.Add(lnkZash);

            LinkLabel lnkQuit = MakeFooterLink("退出");
            lnkQuit.Dock = DockStyle.Right;
            lnkQuit.Width = S(46);
            lnkQuit.TextAlign = ContentAlignment.MiddleRight;
            lnkQuit.LinkColor = Theme.Muted;
            lnkQuit.Click += delegate
            {
                _reallyExit = true;
                _tray.Visible = false;
                Application.Exit();
            };

            footerBtns.Controls.Add(leftLinks);
            footerBtns.Controls.Add(lnkQuit);
            footer.Controls.Add(footerBtns);
            footer.Controls.Add(_lblFooterStatus);

            // Header (dock top)
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = S(58);
            header.BackColor = Theme.Card;
            header.Padding = new Padding(S(12), S(8), S(10), S(6));

            _dotStatus = new Panel();
            _dotStatus.Size = new Size(S(10), S(10));
            _dotStatus.Location = new Point(S(12), S(24));
            _dotStatus.BackColor = Theme.Danger;
            _dotStatus.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.Clear(Theme.Card);
                using (SolidBrush b = new SolidBrush(_state.Online ? Theme.Primary : Theme.Danger))
                    e.Graphics.FillEllipse(b, 0, 0, S(9), S(9));
            };

            Label lblTitle = new Label();
            lblTitle.Text = "Mihomo Panel";
            lblTitle.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            lblTitle.ForeColor = Theme.Text;
            lblTitle.Location = new Point(S(28), S(8));
            lblTitle.AutoSize = true;

            _lblSubTitle = new Label();
            _lblSubTitle.Text = "正在连接...";
            _lblSubTitle.Font = new Font("Microsoft YaHei UI", 8f);
            _lblSubTitle.ForeColor = Theme.Muted;
            _lblSubTitle.Location = new Point(S(29), S(32));
            _lblSubTitle.AutoSize = true;

            Button btnGear = MakeIconButton("⚙");
            btnGear.Dock = DockStyle.Right;
            btnGear.Click += delegate
            {
                _settingsOpen = !_settingsOpen;
                _settingsPanel.Visible = _settingsOpen;
                _txtUrl.Text = _settings.PanelUrl;
            };

            Button btnRefresh = MakeIconButton("↻");
            btnRefresh.Dock = DockStyle.Right;
            btnRefresh.Click += delegate
            {
                _statusMsg = "";
                UpdateStatusLabel();
                FetchStateAsync();
                FetchStatsAsync();
            };

            header.Controls.Add(lblTitle);
            header.Controls.Add(_lblSubTitle);
            header.Controls.Add(_dotStatus);
            header.Controls.Add(btnRefresh);
            header.Controls.Add(btnGear);

            // Settings drawer (hidden by default)
            _settingsPanel = new Panel();
            _settingsPanel.Dock = DockStyle.Top;
            _settingsPanel.Height = S(72);
            _settingsPanel.BackColor = Theme.Inner;
            _settingsPanel.Visible = false;
            _settingsPanel.Padding = new Padding(S(12), S(8), S(12), S(8));

            Label lblUrl = new Label();
            lblUrl.Text = "面板地址";
            lblUrl.ForeColor = Theme.Muted;
            lblUrl.Font = new Font("Microsoft YaHei UI", 8f);
            lblUrl.Location = new Point(S(12), S(8));
            lblUrl.AutoSize = true;

            _txtUrl = new TextBox();
            _txtUrl.BackColor = Theme.Bg;
            _txtUrl.ForeColor = Theme.Text;
            _txtUrl.BorderStyle = BorderStyle.FixedSingle;
            _txtUrl.Location = new Point(S(12), S(30));
            _txtUrl.Width = Math.Max(S(200), this.ClientSize.Width - S(96));
            _txtUrl.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            _txtUrl.Text = _settings.PanelUrl;

            Button btnSave = new Button();
            btnSave.Text = "保存";
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.BackColor = Theme.Primary;
            btnSave.ForeColor = Theme.PrimaryInk;
            btnSave.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            btnSave.Size = new Size(S(64), S(28));
            btnSave.Location = new Point(this.ClientSize.Width - S(76), S(28));
            btnSave.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnSave.Click += delegate
            {
                _settings.PanelUrl = Helpers.BaseUrl(_txtUrl.Text);
                _settings.Save();
                _settingsOpen = false;
                _settingsPanel.Visible = false;
                FetchStateAsync();
                FetchStatsAsync();
            };

            _settingsPanel.Controls.Add(lblUrl);
            _settingsPanel.Controls.Add(_txtUrl);
            _settingsPanel.Controls.Add(btnSave);

            // Stats row
            TableLayoutPanel statsTbl = new TableLayoutPanel();
            statsTbl.Dock = DockStyle.Top;
            statsTbl.Height = S(56);
            statsTbl.BackColor = Theme.Inner;
            statsTbl.ColumnCount = 4;
            statsTbl.RowCount = 1;
            for (int i = 0; i < 4; i++)
                statsTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));

            _lblConns = AddStatCell(statsTbl, 0, "连接", "0", Theme.Text);
            _lblDown = AddStatCell(statsTbl, 1, "下行", "0 B/s", Theme.Primary);
            _lblUp = AddStatCell(statsTbl, 2, "上行", "0 B/s", Theme.Text);
            _lblMem = AddStatCell(statsTbl, 3, "内存", "0.0 MB", Theme.Text);

            // Quota section
            _quotaPanel = new Panel();
            _quotaPanel.Dock = DockStyle.Top;
            _quotaPanel.AutoSize = false;
            _quotaPanel.Height = 0;
            _quotaPanel.BackColor = Theme.Card;
            _quotaPanel.Padding = new Padding(S(12), S(8), S(12), S(8));
            _quotaPanel.Visible = false;
            _quotaPanel.Resize += delegate { if (_quotaPanel.Visible) RenderQuotas(); };

            // Mode buttons
            TableLayoutPanel modeTbl = new TableLayoutPanel();
            modeTbl.Dock = DockStyle.Top;
            modeTbl.Height = S(50);
            modeTbl.BackColor = Theme.Bg;
            modeTbl.Padding = new Padding(S(10), S(8), S(10), S(8));
            modeTbl.ColumnCount = 3;
            for (int i = 0; i < 3; i++)
                modeTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));

            _btnRule = MakeModeButton("规则模式", "rule");
            _btnGlobal = MakeModeButton("全局代理", "global");
            _btnDirect = MakeModeButton("全部直连", "direct");
            modeTbl.Controls.Add(_btnRule, 0, 0);
            modeTbl.Controls.Add(_btnGlobal, 1, 0);
            modeTbl.Controls.Add(_btnDirect, 2, 0);

            // Search bar
            Panel searchWrap = new Panel();
            searchWrap.Dock = DockStyle.Top;
            searchWrap.Height = S(40);
            searchWrap.BackColor = Theme.Bg;
            searchWrap.Padding = new Padding(S(12), S(2), S(12), S(8));

            _txtSearch = new TextBox();
            _txtSearch.Dock = DockStyle.Fill;
            _txtSearch.BackColor = Theme.Inner;
            _txtSearch.ForeColor = Theme.Text;
            _txtSearch.BorderStyle = BorderStyle.FixedSingle;
            _txtSearch.Font = new Font("Microsoft YaHei UI", 9f);
            _txtSearch.TextChanged += delegate { RenderGroups(); };
            searchWrap.Controls.Add(_txtSearch);

            // Scrollable group list
            _groupList = new DoubleBufferedPanel();
            _groupList.Dock = DockStyle.Fill;
            _groupList.AutoScroll = true;
            _groupList.BackColor = Theme.Bg;
            _groupList.Padding = new Padding(S(10), S(2), S(10), S(8));
            _groupList.Resize += delegate { RenderGroups(); };

            // Add in Dock order
            this.Controls.Add(_groupList);
            this.Controls.Add(searchWrap);
            this.Controls.Add(modeTbl);
            this.Controls.Add(_quotaPanel);
            this.Controls.Add(statsTbl);
            this.Controls.Add(_settingsPanel);
            this.Controls.Add(header);
            this.Controls.Add(footer);
        }

        private void BuildTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Renderer = new DarkMenuRenderer();
            _trayMenu.BackColor = Theme.Card;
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
                    string extra = p.Total > 0
                        ? "  剩 " + Helpers.FormatQuota(p.Remain) + " / " + Helpers.FormatQuota(p.Total)
                        : "";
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
                        int? d = DelayForItem(nn);
                        string label = nn;
                        if (!string.IsNullOrEmpty(prov)) label += "  [" + prov + "]";
                        if (d.HasValue && d.Value > 0) label += "  " + d.Value.ToString() + "ms";
                        ToolStripMenuItem ni = new ToolStripMenuItem(label);
                        ni.Checked = (nn == g.Now);
                        string gNameCopy = g.Name;
                        string nCopy = nn;
                        ni.Click += delegate { SelectNodeAsync(gNameCopy, nCopy); };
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
            if (this.Visible)
            {
                this.Hide();
                return;
            }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = wa.Right - this.Width - 12;
            int y = wa.Bottom - this.Height - 12;
            if (x < wa.Left) x = wa.Left + 8;
            if (y < wa.Top) y = wa.Top + 8;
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
            l.ActiveLinkColor = Theme.Primary;
            l.LinkBehavior = LinkBehavior.HoverUnderline;
            l.AutoSize = true;
            l.Font = new Font("Microsoft YaHei UI", 8.5f);
            return l;
        }

        private Button MakeIconButton(string text)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.ForeColor = Theme.Text;
            b.BackColor = Theme.Card;
            b.Width = S(34);
            b.Font = new Font("Segoe UI Symbol", 11.5f);
            b.Cursor = Cursors.Hand;
            return b;
        }

        private Label AddStatCell(TableLayoutPanel tbl, int col, string title, string val, Color valColor)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            Label lt = new Label();
            lt.Text = title;
            lt.ForeColor = Theme.Muted;
            lt.Font = new Font("Microsoft YaHei UI", 7.5f);
            lt.Dock = DockStyle.Top;
            lt.Height = S(20);
            lt.TextAlign = ContentAlignment.BottomCenter;

            Label lv = new Label();
            lv.Text = val;
            lv.ForeColor = valColor;
            lv.Font = new Font("Consolas", 9.5f, FontStyle.Bold);
            lv.Dock = DockStyle.Fill;
            lv.TextAlign = ContentAlignment.MiddleCenter;

            p.Controls.Add(lv);
            p.Controls.Add(lt);
            tbl.Controls.Add(p, col, 0);
            return lv;
        }

        private Button MakeModeButton(string label, string modeValue)
        {
            Button b = new Button();
            b.Text = label;
            b.Tag = modeValue;
            b.Dock = DockStyle.Fill;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Margin = new Padding(3, 0, 3, 0);
            b.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            b.Cursor = Cursors.Hand;
            b.Click += delegate { SetModeAsync(modeValue); };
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
                        RenderGroups();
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
            RenderGroups();
            string url = Helpers.BaseUrl(_settings.PanelUrl) + "/api/node/delay";
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["name"] = nodeName;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Helpers.HttpPostJson(url, payload, 6000);
                }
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
            {
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)root["delay_cache"])
                {
                    snap.DelayCache[kv.Key] = AppSettings.ToInt(kv.Value, 0);
                }
            }

            if (root.ContainsKey("node_provider_map") && root["node_provider_map"] is Dictionary<string, object>)
            {
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)root["node_provider_map"])
                {
                    if (kv.Value != null) snap.NodeProviderMap[kv.Key] = kv.Value.ToString();
                }
            }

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
                    {
                        foreach (object c in (ArrayList)d["chain"])
                            if (c != null) gm.Chain.Add(c.ToString());
                    }
                    if (d.ContainsKey("all") && d["all"] is ArrayList)
                    {
                        foreach (object a in (ArrayList)d["all"])
                            if (a != null) gm.All.Add(a.ToString());
                    }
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
            {
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)d["group_rates"])
                    snap.GroupRates[kv.Key] = Helpers.ToDouble(kv.Value);
            }
            return snap;
        }

        private int? DelayForItem(string name)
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
            int? d = DelayForItem(g.ActiveLeaf);
            if (d.HasValue) return d;
            d = DelayForItem(g.Now);
            if (d.HasValue) return d;
            if (g.Delay.HasValue && g.Delay.Value != 0) return g.Delay;
            if (_state.DelayCache.ContainsKey(g.Name) && _state.DelayCache[g.Name] != 0)
                return _state.DelayCache[g.Name];
            return null;
        }

        private void UpdateHeaderAndModes()
        {
            _dotStatus.Invalidate();
            string host = Helpers.BaseUrl(_settings.PanelUrl).Replace("http://", "").Replace("https://", "");
            _lblSubTitle.Text = _state.Online
                ? host + " · " + Helpers.ModeLabel(_state.Mode) + "模式"
                : "无法连接面板";

            StyleModeBtn(_btnRule, _state.Mode == "rule");
            StyleModeBtn(_btnGlobal, _state.Mode == "global");
            StyleModeBtn(_btnDirect, _state.Mode == "direct");

            _miRule.Checked = _state.Mode == "rule";
            _miGlobal.Checked = _state.Mode == "global";
            _miDirect.Checked = _state.Mode == "direct";
        }

        private void StyleModeBtn(Button b, bool active)
        {
            b.BackColor = active ? Theme.Primary : Theme.Card;
            b.ForeColor = active ? Theme.PrimaryInk : Theme.Text;
        }

        private void UpdateStatusLabel()
        {
            _lblFooterStatus.Text = _statusMsg ?? "";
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
            {
                ProviderModel p = _state.Providers[i];
                if (p.Enabled && p.Total > 0) items.Add(p);
            }
            if (items.Count == 0)
            {
                _quotaPanel.Visible = false;
                _quotaPanel.ResumeLayout();
                return;
            }
            _quotaPanel.Visible = true;
            int y = S(8);
            int w = Math.Max(S(200), _quotaPanel.ClientSize.Width - S(24));
            int rowH = S(34);
            for (int i = 0; i < items.Count; i++)
            {
                ProviderModel p = items[i];
                double ratio = Math.Min(1.0, Math.Max(0.0, p.Remain / Math.Max(1.0, p.Total)));
                Color col = ratio > 0.35 ? Theme.Primary : (ratio > 0.15 ? Theme.Amber : Theme.Danger);

                Panel row = new Panel();
                row.Location = new Point(S(12), y);
                row.Size = new Size(w, rowH);
                row.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;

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
                ln.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
                ln.Location = new Point(0, 0);
                ln.AutoSize = true;

                Label lq = new Label();
                lq.Text = "剩 " + Helpers.FormatQuota(p.Remain) + " / " + Helpers.FormatQuota(p.Total);
                lq.ForeColor = col;
                lq.Font = new Font("Consolas", 8.5f, FontStyle.Bold);
                lq.Dock = DockStyle.Right;
                lq.AutoSize = true;
                lq.TextAlign = ContentAlignment.TopRight;

                QuotaBar qb = new QuotaBar();
                qb.Location = new Point(0, S(24));
                qb.Size = new Size(w, Math.Max(4, S(5)));
                qb.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
                qb.SetProgress(ratio, col);

                row.Controls.Add(ln);
                row.Controls.Add(lq);
                row.Controls.Add(qb);
                _quotaPanel.Controls.Add(row);
                y += rowH + S(8);
            }
            _quotaPanel.Height = y + S(2);
            _quotaPanel.ResumeLayout();
        }

        private void RenderGroups()
        {
            string q = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();
            string[] priority = new string[] { "手动选择", "节点选择", "自动优选", "故障转移", "漏网之鱼", "AI服务", "YouTube", "Netflix", "Telegram", "GitHub" };
            List<GroupModel> list = new List<GroupModel>();
            for (int i = 0; i < _state.Groups.Count; i++)
            {
                GroupModel g = _state.Groups[i];
                if (g.Name == "GLOBAL" && _state.Mode != "global") continue;
                if (!string.IsNullOrEmpty(q))
                {
                    bool hit = g.Name.ToLowerInvariant().Contains(q);
                    if (!hit)
                    {
                        for (int j = 0; j < g.All.Count; j++)
                        {
                            string n = g.All[j];
                            string prov = _state.NodeProviderMap.ContainsKey(n) ? _state.NodeProviderMap[n] : "";
                            if (n.ToLowerInvariant().Contains(q) || prov.ToLowerInvariant().Contains(q))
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

            Dictionary<string, int> provOrder = new Dictionary<string, int>();
            for (int i = 0; i < _state.Providers.Count; i++)
                provOrder[_state.Providers[i].Name] = i;

            int scrollPos = -_groupList.AutoScrollPosition.Y;
            _groupList.SuspendLayout();
            _groupList.Controls.Clear();

            int cardW = Math.Max(S(240), _groupList.ClientSize.Width - S(22));
            int y = S(4);
            int hdrH = S(56);
            int nodeH = S(32);

            for (int i = 0; i < list.Count; i++)
            {
                GroupModel g = list[i];
                bool expanded = _expandedGroup == g.Name;
                int? effDelay = EffectiveDelay(g);
                string leaf = g.ActiveLeaf;

                Panel card = new Panel();
                card.Location = new Point(S(10), y);
                card.Width = cardW;
                card.BackColor = Theme.Card;
                card.BorderStyle = BorderStyle.FixedSingle;

                // Header row
                Panel hdr = new Panel();
                hdr.Location = new Point(0, 0);
                hdr.Size = new Size(cardW - 2, hdrH);
                hdr.Cursor = Cursors.Hand;

                Label arrow = new Label();
                arrow.Text = expanded ? "▾" : "▸";
                arrow.ForeColor = Theme.Muted;
                arrow.Location = new Point(S(10), S(18));
                arrow.Size = new Size(S(16), S(20));

                Label nameLbl = new Label();
                nameLbl.Text = g.Name + "  (" + g.All.Count.ToString() + ")";
                nameLbl.ForeColor = Theme.Text;
                nameLbl.Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold);
                nameLbl.Location = new Point(S(28), S(8));
                nameLbl.Size = new Size(cardW - S(118), S(22));
                nameLbl.AutoEllipsis = true;

                Label chainLbl = new Label();
                chainLbl.Text = g.ChainDisplay;
                chainLbl.ForeColor = Theme.Muted;
                chainLbl.Font = new Font("Microsoft YaHei UI", 8f);
                chainLbl.Location = new Point(S(28), S(30));
                chainLbl.Size = new Size(cardW - S(118), S(20));
                chainLbl.AutoEllipsis = true;

                Button delayBtn = new Button();
                delayBtn.Text = (_testingNode == leaf) ? "..." : Theme.DelayText(effDelay);
                delayBtn.ForeColor = Theme.DelayColor(effDelay);
                delayBtn.BackColor = Theme.Inner;
                delayBtn.FlatStyle = FlatStyle.Flat;
                delayBtn.FlatAppearance.BorderSize = 0;
                delayBtn.Font = new Font("Consolas", 8.5f, FontStyle.Bold);
                delayBtn.Size = new Size(S(58), S(28));
                delayBtn.Location = new Point(cardW - S(70), S(14));
                delayBtn.Cursor = Cursors.Hand;
                string leafCopy = leaf;
                delayBtn.Click += delegate { TestNodeDelayAsync(leafCopy); };

                string gNameCopy = g.Name;
                EventHandler toggle = delegate
                {
                    _expandedGroup = (_expandedGroup == gNameCopy) ? null : gNameCopy;
                    RenderGroups();
                };
                hdr.Click += toggle;
                arrow.Click += toggle;
                nameLbl.Click += toggle;
                chainLbl.Click += toggle;

                hdr.Controls.Add(arrow);
                hdr.Controls.Add(nameLbl);
                hdr.Controls.Add(chainLbl);
                hdr.Controls.Add(delayBtn);
                card.Controls.Add(hdr);

                int cardH = hdrH + 2;
                if (expanded)
                {
                    List<string> nodes = new List<string>();
                    for (int j = 0; j < g.All.Count; j++)
                    {
                        string n = g.All[j];
                        string prov = _state.NodeProviderMap.ContainsKey(n) ? _state.NodeProviderMap[n] : "";
                        if (!string.IsNullOrEmpty(q)
                            && !n.ToLowerInvariant().Contains(q)
                            && !prov.ToLowerInvariant().Contains(q)
                            && !g.Name.ToLowerInvariant().Contains(q))
                            continue;
                        nodes.Add(n);
                    }
                    // Stable sort by provider order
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

                    int ny = hdrH + 2;
                    for (int j = 0; j < nodes.Count; j++)
                    {
                        string nodeName = nodes[j];
                        bool sel = nodeName == g.Now;
                        int? nd = DelayForItem(nodeName);
                        string prov = _state.NodeProviderMap.ContainsKey(nodeName) ? _state.NodeProviderMap[nodeName] : "";

                        Panel nrow = new Panel();
                        nrow.Location = new Point(S(4), ny);
                        nrow.Size = new Size(cardW - S(10), nodeH);
                        nrow.BackColor = sel ? Color.FromArgb(30, 159, 232, 141) : Theme.Inner;
                        nrow.Cursor = Cursors.Hand;

                        string display = (sel ? "● " : "○ ") + nodeName;
                        if (!string.IsNullOrEmpty(prov)) display += "  [" + prov + "]";

                        Label nl = new Label();
                        nl.Text = display;
                        nl.ForeColor = sel ? Theme.Primary : Theme.Text;
                        nl.Font = new Font("Microsoft YaHei UI", 8.2f, sel ? FontStyle.Bold : FontStyle.Regular);
                        nl.Location = new Point(S(8), S(6));
                        nl.Size = new Size(cardW - S(82), nodeH - S(10));
                        nl.AutoEllipsis = true;

                        Button ndBtn = new Button();
                        ndBtn.Text = (_testingNode == nodeName) ? "..." : Theme.DelayText(nd);
                        ndBtn.ForeColor = Theme.DelayColor(nd);
                        ndBtn.BackColor = Theme.Bg;
                        ndBtn.FlatStyle = FlatStyle.Flat;
                        ndBtn.FlatAppearance.BorderSize = 0;
                        ndBtn.Font = new Font("Consolas", 8f, FontStyle.Bold);
                        ndBtn.Size = new Size(S(52), S(24));
                        ndBtn.Location = new Point(cardW - S(68), S(4));
                        ndBtn.Cursor = Cursors.Hand;
                        string nCopy = nodeName;
                        ndBtn.Click += delegate { TestNodeDelayAsync(nCopy); };

                        string gType = g.Type;
                        string gn = g.Name;
                        EventHandler pick = delegate
                        {
                            if (gType == "Selector") SelectNodeAsync(gn, nCopy);
                        };
                        nrow.Click += pick;
                        nl.Click += pick;

                        nrow.Controls.Add(nl);
                        nrow.Controls.Add(ndBtn);
                        card.Controls.Add(nrow);
                        ny += nodeH + S(3);
                    }
                    cardH = ny + S(6);
                }

                card.Height = cardH;
                _groupList.Controls.Add(card);
                y += cardH + S(8);
            }

            _groupList.ResumeLayout();
            try { _groupList.AutoScrollPosition = new Point(0, scrollPos); } catch { }
        }
    }

    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\MihomoPanelWinTray", out createdNew))
            {
                if (!createdNew) return;
                try { SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}
