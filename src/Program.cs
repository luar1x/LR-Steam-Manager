using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace LRSteamManager
{
    static class Program
    {
        public const string Name = "LR Steam Manager";
        public const string AppId = "LRSteamManager";
        public const string Version = "1.0.0";
        public static string DataDir;
        public static string ExePath;
        /// <summary>Brings the panel window to the front (thread-safe).</summary>
        public static Action ShowUi = () => { };
        /// <summary>Runs f on the UI thread with the panel window as owner (null when hidden); used for file dialogs.</summary>
        public static Func<Func<IWin32Window, object>, object> RunOnUi = f => f(null);
        static Mutex mutex;
        static EventWaitHandle showEvent;

        [STAThread]
        static int Main(string[] args)
        {
            // Steam connections run as small child processes: start them before any UI code is touched,
            // so they don't load WinForms and the rest of the app (less memory per running game).
            if (args.Length > 0 && args[0] == "--worker") return SteamWorker.Run(args);
            return RunApp(args);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int RunApp(string[] args)
        {
            ExePath = Application.ExecutablePath;
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            DataDir = Path.Combine(appData, Name);
            string instance = AppId;
            int di = Array.IndexOf(args, "--data");
            if (di >= 0 && di + 1 < args.Length)
            {
                // separate data folder (testing): its own instance, so it can run next to the normal one
                DataDir = Path.GetFullPath(args[di + 1]);
                instance += "_" + Hash(DataDir.ToLowerInvariant());
            }
            else MigrateOldData(Path.Combine(appData, "PlaySim"));
            Directory.CreateDirectory(DataDir);

            try { Win32.SetProcessDpiAwarenessContext((IntPtr)(-4)); } catch { } // per-monitor v2: sharp text and icons

            bool background = Array.IndexOf(args, "--background") >= 0;
            bool noUi = Array.IndexOf(args, "--no-ui") >= 0;
            string webRoot = null;
            int wi = Array.IndexOf(args, "--webroot");
            if (wi >= 0 && wi + 1 < args.Length) webRoot = args[wi + 1];

            bool created;
            mutex = new Mutex(true, "Local\\" + instance + "_SingleInstance", out created);
            if (!created)
            {
                // already running: ask that instance to bring its window to the front
                try { using (var ev = EventWaitHandle.OpenExisting("Local\\" + instance + "_Show")) ev.Set(); } catch { }
                return 0;
            }
            showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\" + instance + "_Show");

            Log.Init();
            Log.Write(Name + " " + Version + " başlatıldı");
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Unhandled: " + e.ExceptionObject);
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            ThreadPool.SetMinThreads(32, 32);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Settings.Load();
            Settings.ApplyAutostart();
            SteamApiDll.Ensure(false);
            ThreadPool.QueueUserWorkItem(_ => { try { Library.GetGames(true); } catch (Exception ex) { Log.Write("Library: " + ex); } });

            var engine = Engine.Instance;
            engine.Load();
            PanelHost.Init(webRoot);
            engine.Start();

            var tray = new TrayApp();
            ShowUi = () => tray.ShowUi(null);
            RunOnUi = tray.RunOnUi;
            new Thread(() => { while (true) { showEvent.WaitOne(); ShowUi(); } }) { IsBackground = true, Name = "show" }.Start();
            if (!background && !noUi) tray.ShowUi(null);
            else if (background && engine.RunningCount > 0) tray.Balloon(Name, engine.RunningCount + " işlem arka planda devam ediyor.");
            Application.Run(tray);

            engine.Shutdown();
            Log.Write("Kapatıldı");
            return 0;
        }

        /// <summary>Copies user data from the folder used by the earlier "PlaySim" builds (one-time).</summary>
        static void MigrateOldData(string oldDir)
        {
            try
            {
                if (Directory.Exists(DataDir) || !Directory.Exists(oldDir)) return;
                Directory.CreateDirectory(DataDir);
                foreach (var f in new[] { "settings.json", "simulations.json", "steam_api64.dll", "steam_api64.source.txt" })
                {
                    var src = Path.Combine(oldDir, f);
                    if (File.Exists(src)) File.Copy(src, Path.Combine(DataDir, f), true);
                }
            }
            catch { }
        }

        static string Hash(string s)
        {
            uint h = 2166136261;
            foreach (char c in s) { h ^= c; h *= 16777619; }
            return h.ToString("x8");
        }
    }

    class TrayApp : ApplicationContext
    {
        const string WebView2Page = "https://developer.microsoft.com/microsoft-edge/webview2/";
        readonly NotifyIcon icon;
        readonly Control invoker;
        MainWindow window;
        TrayMenu menu;

        public TrayApp()
        {
            invoker = new Control();
            invoker.CreateControl();

            icon = new NotifyIcon
            {
                Icon = AppIcon.Get(SystemInformation.SmallIconSize.Width),
                Text = Program.Name,
                Visible = true,
            };
            icon.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) ShowMenu(); };
            icon.DoubleClick += (s, e) => ShowUi(null);

            Engine.Instance.AchievementUnlocked += (sim, a) =>
            {
                if (Settings.D.notifications) Balloon("Başarım kazanıldı", (a.name ?? a.id) + "\n" + sim.name);
            };
            Engine.Instance.SimFinished += sim =>
            {
                if (Settings.D.notifications) Balloon(sim.kind == "time" ? "Oturum tamamlandı" : "Plan tamamlandı", sim.name + " · " + Time.Dur(sim.elapsed));
            };
        }

        /// <summary>Opens the tray pop-up (Steam account, active plans and sessions, actions) next to the cursor.</summary>
        void ShowMenu()
        {
            if (menu == null || menu.IsDisposed) menu = new TrayMenu(ShowUi, () => Engine.Instance.PauseAll(), Quit);
            menu.ShowAt(Cursor.Position);
        }

        public void Balloon(string title, string text)
        {
            Action a = () => { try { icon.ShowBalloonTip(5000, title, text, ToolTipIcon.Info); } catch { } };
            if (invoker.InvokeRequired) invoker.BeginInvoke(a); else a();
        }

        /// <summary>
        /// Shows the native panel window (created on first use), optionally at a page such as "#/plan/list".
        /// Safe to call from any thread.
        /// </summary>
        public void ShowUi(string hash)
        {
            Action a = () =>
            {
                if (window == null || window.IsDisposed)
                {
                    window = new MainWindow();
                    window.Failed += msg => invoker.BeginInvoke((Action)(() =>
                    {
                        if (window != null) { window.CloseForReal(); window = null; }
                        WebView2Missing();
                    }));
                    window.Hidden += () => Balloon(Program.Name, "İşlemler arka planda devam ediyor. Paneli tepsi simgesinden açabilirsin.");
                }
                window.ShowWindow();
                window.Navigate(hash);
            };
            if (invoker.InvokeRequired) invoker.BeginInvoke(a); else a();
        }

        // The window draws its content with Microsoft Edge WebView2 (part of Windows 10/11). Without it there is nothing to show.
        void WebView2Missing()
        {
            var r = MessageBox.Show("Uygulama penceresi açılamadı. Pencere içeriği için Microsoft Edge WebView2 gerekiyor; bu bilgisayarda eksik ya da bozuk olabilir.\n\nİndirme sayfasını açmak ister misin?",
                Program.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r == DialogResult.Yes) try { Process.Start(WebView2Page); } catch { }
        }

        public object RunOnUi(Func<IWin32Window, object> f)
        {
            Func<object> run = () => f(window != null && !window.IsDisposed && window.Visible ? window : null);
            return invoker.InvokeRequired ? invoker.Invoke(run) : run();
        }

        void Quit()
        {
            int n = Engine.Instance.RunningCount;
            if (n > 0)
            {
                var r = MessageBox.Show(n + " işlem çalışıyor. İlerlemeleri kaydedilir, uygulamayı tekrar açınca devam edebilirsin.\n\nÇıkılsın mı?",
                    Program.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) return;
            }
            if (window != null && !window.IsDisposed) window.CloseForReal();
            icon.Visible = false;
            icon.Dispose();
            ExitThread();
        }
    }
}
