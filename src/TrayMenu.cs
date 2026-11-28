using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LRSteamManager
{
    /// <summary>
    /// Tray pop-up drawn in the panel's visual style (colours from app.css). Shows the connected Steam account,
    /// the active plans and sessions, and the app actions. Opened by right-clicking the tray icon.
    /// </summary>
    class TrayMenu : Form
    {
        // ---------- palette (app.css) ----------
        static readonly Color CBg = Color.FromArgb(16, 18, 22);          // --surface
        static readonly Color CCard = Color.FromArgb(20, 23, 28);        // --surface-2
        static readonly Color CCardLine = Color.FromArgb(39, 42, 46);    // --border over --surface-2
        static readonly Color CHover = Color.FromArgb(30, 34, 41);       // --raised-2
        static readonly Color CThumb = Color.FromArgb(25, 28, 34);       // --surface-3
        static readonly Color CLine = Color.FromArgb(35, 37, 41);        // --border over --surface
        static readonly Color CEdge = Color.FromArgb(45, 47, 51);        // --border-2 over --surface
        static readonly Color CText = Color.FromArgb(243, 245, 248);
        static readonly Color CText2 = Color.FromArgb(201, 208, 219);
        static readonly Color CMuted = Color.FromArgb(152, 157, 168);
        static readonly Color CFaint = Color.FromArgb(111, 118, 132);
        static readonly Color CBlue = Color.FromArgb(76, 141, 255);
        static readonly Color CBlueLight = Color.FromArgb(179, 209, 255);
        static readonly Color CBlueSoft = Color.FromArgb(23, 33, 50);    // --blue-soft over --surface
        static readonly Color CGreen = Color.FromArgb(74, 222, 128);
        static readonly Color CYellow = Color.FromArgb(250, 204, 21);
        static readonly Color CYellowText = Color.FromArgb(253, 230, 138);
        static readonly Color CRed = Color.FromArgb(248, 113, 113);
        static readonly Color CRedText = Color.FromArgb(252, 165, 165);
        static readonly Color CRedSoft = Color.FromArgb(38, 23, 25);     // --red-soft over --surface
        const int EdgeBgr = 0x00332F2D;                                 // CEdge as COLORREF (window border on Windows 11)

        const int BaseWidth = 320;
        const int MaxRows = 3; // per section; the rest is reachable through "Tümünü gör"

        enum Kind { Brand, Account, Section, Sim, More, Empty, Separator, Item }

        class Block
        {
            public Kind Kind;
            public Rectangle R;
            public string Key, Text, Icon;
            public int Count;
            public Sim Sim;
            public bool Click, Enabled = true, Danger;
            public Action Run;
        }

        readonly Action<string> openUi;
        readonly Action pauseAll, quit;
        readonly List<Block> blocks = new List<Block>();
        readonly Timer refresh = new Timer { Interval = 1000 };
        readonly Timer watch = new Timer { Interval = 100 };
        readonly Dictionary<uint, Bitmap> thumbs = new Dictionary<uint, Bitmap>();
        Bitmap avatar;
        uint avatarAcct;
        bool avatarTried;
        Icon brandIcon;
        int dpi;
        float k = 1;
        Font fBrand, fName, fTitle, fSmall, fLabel, fItem, fPill;
        Size menuSize;
        Point anchor;
        string hotKey;
        bool dwmRound;

        // data shown in the menu
        List<Sim> plans = new List<Sim>(), sessions = new List<Sim>();
        int running;
        bool steamRunning;
        uint acct;
        string persona;

        public TrayMenu(Action<string> openUi, Action pauseAll, Action quit)
        {
            this.openUi = openUi;
            this.pauseAll = pauseAll;
            this.quit = quit;
            Text = Program.Name;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = CBg;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            refresh.Tick += (s, e) => { LoadData(false); Rebuild(); };
            watch.Tick += (s, e) => CheckOutsideClick();
            SetDpi(96);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                cp.ExStyle |= 0x80;       // WS_EX_TOOLWINDOW: no taskbar button, not in Alt+Tab
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1, round = 2, edge = EdgeBgr;
                Win32.DwmSetWindowAttribute(Handle, 20, ref dark, 4);              // dark mode
                dwmRound = Win32.DwmSetWindowAttribute(Handle, 33, ref round, 4) == 0; // rounded corners (Windows 11 only)
                if (dwmRound) Win32.DwmSetWindowAttribute(Handle, 34, ref edge, 4);  // border colour
            }
            catch { }
        }

        // ---------------- show / hide ----------------

        /// <summary>Shows the menu next to the given screen point (the cursor), like a context menu.</summary>
        public void ShowAt(Point pt)
        {
            anchor = pt;
            SetDpi(MonitorDpi(pt));
            if (avatar == null) avatarTried = false;
            LoadData(true);
            hotKey = null;
            Build();
            Place();
            if (!Visible) Show();
            Activate();
            Win32.SetForegroundWindow(Handle);
            Invalidate();
            refresh.Start();
            watch.Start();
        }

        void HideMenu()
        {
            refresh.Stop();
            watch.Stop();
            hotKey = null;
            if (Visible) Hide();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            HideMenu();
        }

        // Closes the menu on a click elsewhere even if Windows did not let it take the focus.
        void CheckOutsideClick()
        {
            if (!Visible) { watch.Stop(); return; }
            bool down = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;
            if (down && !Bounds.Contains(Cursor.Position)) HideMenu();
        }

        void Place()
        {
            var wa = Screen.FromPoint(anchor).WorkingArea;
            int w = menuSize.Width, h = Math.Min(menuSize.Height, wa.Height);
            int x = anchor.X, y = anchor.Y;
            if (x + w > wa.Right) x = anchor.X - w;   // open to the left near the right edge (tray area)
            if (y + h > wa.Bottom) y = anchor.Y - h;  // open upwards above a bottom taskbar
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - w));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - h));
            var r = new Rectangle(x, y, w, h);
            if (Bounds != r) Bounds = r;
        }

        void Rebuild()
        {
            var old = menuSize;
            Build();
            if (menuSize != old) Place();
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0) // WM_DPICHANGED: redraw at the new scale instead of letting WinForms rescale
            {
                int d = (int)((long)m.WParam & 0xFFFF);
                if (d != dpi) { SetDpi(d); Build(); Place(); Invalidate(); }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        // ---------------- data ----------------

        void LoadData(bool account)
        {
            List<Sim> live;
            try { live = Engine.Instance.Snapshot(null).Where(s => s.status == "running" || s.status == "paused").ToList(); }
            catch (Exception ex) { Log.Write("TrayMenu: " + ex.Message); live = new List<Sim>(); }
            Func<IEnumerable<Sim>, List<Sim>> order = l => l.OrderBy(s => s.status == "running" ? 0 : 1).ThenByDescending(s => s.createdAt).ToList();
            plans = order(live.Where(s => s.kind == "plan"));
            sessions = order(live.Where(s => s.kind == "time"));
            running = live.Count(s => s.status == "running");
            bool was = steamRunning;
            steamRunning = SteamEnv.IsSteamRunning();
            if (account || was != steamRunning)
            {
                acct = SteamEnv.AccountId();
                persona = acct == 0 ? null : SteamEnv.PersonaName(acct);
            }
        }

        // ---------------- layout ----------------

        int S(float v) { return (int)Math.Round(v * k); }

        Block Add(Kind kind, int x, ref int y, int w, int h)
        {
            var b = new Block { Kind = kind, R = new Rectangle(x, y, w, h) };
            blocks.Add(b);
            y += h;
            return b;
        }

        void Build()
        {
            blocks.Clear();
            int w = S(BaseWidth), pad = S(6), x = pad, iw = w - pad * 2, y = pad;
            Add(Kind.Brand, x, ref y, iw, S(30));
            Add(Kind.Account, x, ref y, iw, S(56));
            y += S(6);
            Section("Aktif planlar", "plan", plans, "#/plan/list", "Çalışan plan yok", x, ref y, iw);
            Section("Aktif oturumlar", "oturum", sessions, "#/time/sessions", "Çalışan oturum yok", x, ref y, iw);
            Add(Kind.Separator, x, ref y, iw, S(9));
            Item("panel", "Paneli aç", true, false, () => openUi(null), x, ref y, iw);
            Item("pause", "Tümünü duraklat", running > 0, false, pauseAll, x, ref y, iw);
            Item("exit", "Çıkış", true, true, quit, x, ref y, iw);
            y += pad;
            menuSize = new Size(w, y);
        }

        void Section(string title, string noun, List<Sim> list, string hash, string none, int x, ref int y, int w)
        {
            var head = Add(Kind.Section, x, ref y, w, S(28));
            head.Text = title;
            head.Count = list.Count;
            if (list.Count == 0) Add(Kind.Empty, x, ref y, w, S(24)).Text = none;
            foreach (var s in list.Take(MaxRows))
            {
                var b = Add(Kind.Sim, x, ref y, w, S(50));
                b.Sim = s;
                b.Click = true;
                b.Key = "sim:" + s.id;
                b.Run = () => openUi(hash);
            }
            if (list.Count > MaxRows)
            {
                var m = Add(Kind.More, x, ref y, w, S(28));
                m.Text = "+" + (list.Count - MaxRows) + " " + noun + " daha";
                m.Click = true;
                m.Key = "more:" + hash;
                m.Run = () => openUi(hash);
            }
            y += S(4);
        }

        void Item(string icon, string text, bool enabled, bool danger, Action run, int x, ref int y, int w)
        {
            var b = Add(Kind.Item, x, ref y, w, S(34));
            b.Icon = icon;
            b.Text = text;
            b.Enabled = enabled;
            b.Danger = danger;
            b.Click = true;
            b.Key = "item:" + icon;
            b.Run = run;
        }

        // ---------------- input ----------------

        int HitIndex(Point p)
        {
            for (int i = 0; i < blocks.Count; i++)
                if (blocks[i].Click && blocks[i].Enabled && blocks[i].R.Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = HitIndex(e.Location);
            string key = i < 0 ? null : blocks[i].Key;
            if (key != hotKey) { hotKey = key; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hotKey != null) { hotKey = null; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int i = HitIndex(e.Location);
            if (i >= 0) Run(blocks[i]);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape: HideMenu(); return true;
                case Keys.Down: MoveHot(1); return true;
                case Keys.Up: MoveHot(-1); return true;
                case Keys.Enter:
                case Keys.Space:
                    var b = blocks.FirstOrDefault(x => x.Click && x.Enabled && x.Key == hotKey);
                    if (b != null) Run(b);
                    return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void MoveHot(int dir)
        {
            var list = blocks.Where(b => b.Click && b.Enabled).ToList();
            if (list.Count == 0) return;
            int i = list.FindIndex(b => b.Key == hotKey);
            i = i < 0 ? (dir > 0 ? 0 : list.Count - 1) : (i + dir + list.Count) % list.Count;
            hotKey = list[i].Key;
            Invalidate();
        }

        void Run(Block b)
        {
            HideMenu();
            if (b.Run == null) return;
            try { b.Run(); } catch (Exception ex) { Log.Write("TrayMenu: " + ex); }
        }

        // ---------------- painting ----------------

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(CBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var b in blocks) Draw(g, b, b.Key != null && b.Key == hotKey);
            if (!dwmRound) // Windows 10: no DWM border, draw our own
            {
                g.SmoothingMode = SmoothingMode.None;
                using (var p = new Pen(CEdge)) g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }
        }

        void Draw(Graphics g, Block b, bool hot)
        {
            var r = b.R;
            switch (b.Kind)
            {
                case Kind.Brand:
                {
                    int ic = S(16);
                    var ir = new Rectangle(r.X + S(8), r.Y + (r.Height - ic) / 2, ic, ic);
                    if (brandIcon == null) brandIcon = AppIcon.Get(ic);
                    g.DrawIcon(brandIcon, ir);
                    Txt(g, Program.Name, fBrand, CText2, new Rectangle(ir.Right + S(8), r.Y, r.Right - ir.Right - S(16), r.Height));
                    break;
                }
                case Kind.Account:
                {
                    FillRound(g, r, S(10), CCard);
                    StrokeRound(g, r, S(10), CCardLine);
                    int av = S(38);
                    var ar = new Rectangle(r.X + S(9), r.Y + (r.Height - av) / 2, av, av);
                    var img = Avatar(av);
                    if (img != null) FillImage(g, img, ar, S(10)); else FillRound(g, ar, S(10), CHover);
                    int tx = ar.Right + S(11), tw = r.Right - S(12) - tx;
                    bool known = persona != null;
                    Txt(g, known ? persona : "Steam hesabı bulunamadı", fName, CText, new Rectangle(tx, r.Y + S(9), tw, S(20)));
                    int dot = S(7), ly = r.Y + S(31), lh = S(16);
                    Dot(g, new Rectangle(tx, ly + (lh - dot) / 2, dot, dot), known && steamRunning ? CGreen : CRed);
                    Txt(g, !known ? "Steam'i açıp giriş yap" : steamRunning ? "Steam açık" : "Steam kapalı", fSmall, CMuted,
                        new Rectangle(tx + dot + S(7), ly, tw - dot - S(7), lh));
                    break;
                }
                case Kind.Section:
                    Txt(g, b.Text, fLabel, CMuted, new Rectangle(r.X + S(8), r.Y, r.Width - S(16), r.Height));
                    if (b.Count > 0) Pill(g, b.Count.ToString(), r.Right - S(8), r.Y + r.Height / 2);
                    break;
                case Kind.Empty:
                    Txt(g, b.Text, fSmall, CFaint, new Rectangle(r.X + S(8), r.Y, r.Width - S(16), r.Height));
                    break;
                case Kind.Sim:
                    DrawSim(g, b.Sim, r, hot);
                    break;
                case Kind.More:
                    if (hot) FillRound(g, r, S(8), CHover);
                    Txt(g, b.Text, fSmall, CMuted, new Rectangle(r.X + S(44), r.Y, r.Width - S(54), r.Height));
                    Txt(g, "Tümünü gör", fSmall, hot ? CText : CBlueLight, new Rectangle(r.X, r.Y, r.Width - S(10), r.Height), true);
                    break;
                case Kind.Separator:
                {
                    var sm = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.None;
                    int ly = r.Y + r.Height / 2;
                    using (var p = new Pen(CLine)) g.DrawLine(p, r.X + S(4), ly, r.Right - S(4), ly);
                    g.SmoothingMode = sm;
                    break;
                }
                case Kind.Item:
                {
                    bool en = b.Enabled, h = hot && en;
                    if (h) FillRound(g, r, S(8), b.Danger ? CRedSoft : CHover);
                    Color fg = !en ? CFaint : h ? (b.Danger ? CRedText : CText) : CText2;
                    Color ic = !en ? CFaint : h ? (b.Danger ? CRedText : CText) : CMuted;
                    int isz = S(16);
                    var ir = new Rectangle(r.X + S(10), r.Y + (r.Height - isz) / 2, isz, isz);
                    Glyph(g, b.Icon, ir, ic);
                    Txt(g, b.Text, fItem, fg, new Rectangle(ir.Right + S(10), r.Y, r.Right - ir.Right - S(20), r.Height));
                    break;
                }
            }
        }

        // One active plan or session: cover, name, status, progress and times (same data as the panel's rows).
        void DrawSim(Graphics g, Sim s, Rectangle r, bool hot)
        {
            if (hot) FillRound(g, r, S(8), CHover);
            var cr = new Rectangle(r.X + S(8), r.Y + (r.Height - S(38)) / 2, S(26), S(38));
            var th = Thumb(s.appid, cr.Size);
            if (th != null) FillImage(g, th, cr, S(5));
            else
            {
                FillRound(g, cr, S(5), CThumb);
                Txt(g, string.IsNullOrEmpty(s.name) ? "?" : s.name.Substring(0, 1).ToUpperInvariant(), fTitle, CFaint, cr, false, true);
            }

            int tx = cr.Right + S(10), right = r.Right - S(10), tw = right - tx;
            bool run = s.status == "running";
            string st = run ? "Çalışıyor" : "Duraklatıldı";
            int ly = r.Y + S(5), lh = S(18), dot = S(6);
            int stw = Measure(g, st, fSmall), sx = right - stw;
            Dot(g, new Rectangle(sx - dot - S(5), ly + (lh - dot) / 2, dot, dot), run ? CBlue : CYellow);
            Txt(g, st, fSmall, run ? CBlueLight : CYellowText, new Rectangle(sx, ly, stw + S(2), lh));
            Txt(g, s.name, fTitle, CText, new Rectangle(tx, ly, sx - dot - S(13) - tx, lh));

            var pr = new Rectangle(tx, r.Y + S(26), tw, Math.Max(2, S(4)));
            FillRound(g, pr, pr.Height / 2, CHover);
            if (s.duration > 0)
            {
                double f = Math.Max(0, Math.Min(1, s.elapsed / s.duration));
                int fw = (int)Math.Round(pr.Width * f);
                if (fw > 0) FillRound(g, new Rectangle(pr.X, pr.Y, Math.Max(fw, pr.Height), pr.Height), pr.Height / 2, run ? CBlue : CFaint);
            }

            string left, rightText;
            if (s.kind == "plan")
            {
                left = Clock(s.elapsed) + " / " + Clock(s.duration);
                rightText = s.schedule.Count(a => a.done) + "/" + s.schedule.Count + " başarım";
            }
            else if (s.duration > 0)
            {
                left = Clock(s.elapsed) + " / " + Clock(s.duration);
                rightText = Clock(s.duration - s.elapsed) + " kaldı";
            }
            else
            {
                left = Clock(s.elapsed) + " eklendi";
                rightText = "Süresiz";
            }
            var nr = new Rectangle(tx, r.Y + S(32), tw, S(16));
            int lw = Measure(g, left, fSmall);
            Txt(g, left, fSmall, CText2, new Rectangle(nr.X, nr.Y, lw + S(2), nr.Height));
            bool warn = !string.IsNullOrEmpty(s.note);
            Txt(g, warn ? s.note : rightText, fSmall, warn ? CYellowText : CMuted,
                new Rectangle(nr.X + lw + S(10), nr.Y, nr.Width - lw - S(10), nr.Height), true);
        }

        void Pill(Graphics g, string text, int right, int cy)
        {
            int h = S(18), w = Math.Max(h, Measure(g, text, fPill) + S(10));
            var pr = new Rectangle(right - w, cy - h / 2, w, h);
            FillRound(g, pr, h / 2, CBlueSoft);
            Txt(g, text, fPill, CBlueLight, pr, false, true);
        }

        // Line icons on a 24 px grid, matching the panel's SVG icons (stroke width 2, round caps).
        static void Glyph(Graphics g, string name, Rectangle r, Color c)
        {
            float k = r.Width / 24f;
            var st = g.Save();
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(k, k);
            using (var p = new Pen(c, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (name)
                {
                    case "panel":
                        using (var path = Round(new RectangleF(3, 4, 18, 16), 2.5f)) g.DrawPath(p, path);
                        g.DrawLine(p, 3, 9, 21, 9);
                        break;
                    case "pause":
                        g.DrawLine(p, 9, 6, 9, 18);
                        g.DrawLine(p, 15, 6, 15, 18);
                        break;
                    case "exit":
                        g.DrawArc(p, 4.5f, 5f, 15f, 15f, -60f, 300f);
                        g.DrawLine(p, 12, 3, 12, 11);
                        break;
                }
            }
            g.Restore(st);
        }

        // ---------------- drawing helpers ----------------

        static string Clock(double sec)
        {
            long s = (long)Math.Max(0, Math.Floor(sec));
            return (s / 3600) + ":" + ((s % 3600) / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        const TextFormatFlags TextBase = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

        static void Txt(Graphics g, string s, Font f, Color c, Rectangle r, bool alignRight = false, bool center = false)
        {
            if (r.Width <= 0) return;
            var fl = TextBase | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            fl |= center ? TextFormatFlags.HorizontalCenter : alignRight ? TextFormatFlags.Right : TextFormatFlags.Left;
            TextRenderer.DrawText(g, s ?? "", f, r, c, fl);
        }

        static int Measure(Graphics g, string s, Font f)
        {
            return TextRenderer.MeasureText(g, s ?? "", f, new Size(int.MaxValue, int.MaxValue), TextBase).Width;
        }

        static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void FillRound(Graphics g, Rectangle r, int radius, Color c)
        {
            using (var p = Round(r, radius))
            using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        static void StrokeRound(Graphics g, Rectangle r, int radius, Color c)
        {
            using (var p = Round(new RectangleF(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1), radius))
            using (var pen = new Pen(c)) g.DrawPath(pen, p);
        }

        static void Dot(Graphics g, Rectangle r, Color c)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, r);
        }

        static void FillImage(Graphics g, Bitmap img, Rectangle r, int radius)
        {
            using (var p = Round(r, radius))
            using (var tb = new TextureBrush(img, WrapMode.Clamp))
            {
                tb.TranslateTransform(r.X, r.Y);
                if (img.Width != r.Width || img.Height != r.Height) tb.ScaleTransform(r.Width / (float)img.Width, r.Height / (float)img.Height);
                g.FillPath(tb, p);
            }
        }

        // ---------------- images & fonts ----------------

        Bitmap Thumb(uint appid, Size size)
        {
            Bitmap b;
            if (thumbs.TryGetValue(appid, out b)) return b;
            b = null;
            try
            {
                string cdn;
                var f = Library.Image(appid, "capsule", out cdn);
                if (f != null && File.Exists(f)) b = LoadScaled(f, size);
            }
            catch { }
            thumbs[appid] = b;
            return b;
        }

        Bitmap Avatar(int size)
        {
            if (avatarTried && avatarAcct == acct) return avatar;
            if (avatar != null) { avatar.Dispose(); avatar = null; }
            avatarAcct = acct;
            avatarTried = true;
            try
            {
                var sp = SteamEnv.SteamPath;
                if (sp != null && acct != 0)
                {
                    var f = Path.Combine(sp, "config", "avatarcache", (SteamEnv.SteamId64Base + acct) + ".png");
                    if (File.Exists(f)) avatar = LoadScaled(f, new Size(size, size));
                }
            }
            catch { }
            return avatar;
        }

        // Loads an image without locking the file and scales it to fill the size (cropped like CSS object-fit: cover).
        static Bitmap LoadScaled(string file, Size size)
        {
            using (var ms = new MemoryStream(File.ReadAllBytes(file)))
            using (var src = Image.FromStream(ms))
            {
                var dst = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(dst))
                using (var ia = new ImageAttributes())
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    float sr = src.Width / (float)src.Height, dr = size.Width / (float)size.Height;
                    RectangleF from = sr > dr
                        ? new RectangleF((src.Width - src.Height * dr) / 2f, 0, src.Height * dr, src.Height)
                        : new RectangleF(0, (src.Height - src.Width / dr) / 2f, src.Width, src.Width / dr);
                    g.DrawImage(src, new Rectangle(0, 0, size.Width, size.Height), from.X, from.Y, from.Width, from.Height, GraphicsUnit.Pixel, ia);
                }
                return dst;
            }
        }

        void SetDpi(int value)
        {
            if (value <= 0) value = 96;
            if (value == dpi) return;
            dpi = value;
            k = dpi / 96f;
            DisposeFonts();
            fBrand = MakeFont(12f, true);
            fName = MakeFont(13.5f, true);
            fTitle = MakeFont(12.5f, true);
            fSmall = MakeFont(11.5f, false);
            fLabel = MakeFont(12f, true);
            fItem = MakeFont(13f, false);
            fPill = MakeFont(10.5f, true);
            DisposeImages();
        }

        Font MakeFont(float px, bool semibold)
        {
            if (semibold)
            {
                var f = new Font("Segoe UI Semibold", px * k, FontStyle.Regular, GraphicsUnit.Pixel);
                if (f.Name == "Segoe UI Semibold") return f;
                f.Dispose();
                return new Font("Segoe UI", px * k, FontStyle.Bold, GraphicsUnit.Pixel);
            }
            return new Font("Segoe UI", px * k, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        void DisposeFonts()
        {
            foreach (var f in new[] { fBrand, fName, fTitle, fSmall, fLabel, fItem, fPill }) if (f != null) f.Dispose();
        }

        void DisposeImages()
        {
            foreach (var b in thumbs.Values) if (b != null) b.Dispose();
            thumbs.Clear();
            if (avatar != null) { avatar.Dispose(); avatar = null; }
            avatarTried = false;
            if (brandIcon != null) { brandIcon.Dispose(); brandIcon = null; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                refresh.Dispose();
                watch.Dispose();
                DisposeFonts();
                DisposeImages();
            }
            base.Dispose(disposing);
        }

        // ---------------- native ----------------

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        [DllImport("user32")]
        static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

        [DllImport("shcore")]
        static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

        [DllImport("user32")]
        static extern short GetAsyncKeyState(int key);

        static int MonitorDpi(Point p)
        {
            try
            {
                uint x, y;
                var m = MonitorFromPoint(new POINT { X = p.X, Y = p.Y }, 2); // MONITOR_DEFAULTTONEAREST
                if (m != IntPtr.Zero && GetDpiForMonitor(m, 0, out x, out y) == 0 && x > 0) return (int)x;
            }
            catch { }
            return 96;
        }
    }
}
