using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LRSteamManager
{
    // ------------------------------------------------------------------------------------------
    // Native window hosting the panel in Microsoft Edge WebView2 (the runtime that ships with
    // Windows). The runtime is loaded directly, so no SDK DLLs need to be shipped with the exe.
    // The panel's files and API are answered from inside the app (WebResourceRequested), so no
    // web server, port or browser is involved.
    // ------------------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("4E8A3389-C9D8-4BD2-B6B5-124FEE6CC14D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IWv2EnvironmentCompletedHandler { [PreserveSig] int Invoke(int hr, IntPtr environment); }

    [ComImport, Guid("6C4819F3-C9B7-4260-8127-C9F5BDE7F68C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IWv2ControllerCompletedHandler { [PreserveSig] int Invoke(int hr, IntPtr controller); }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class EnvironmentHandler : IWv2EnvironmentCompletedHandler
    {
        public Action<int, IntPtr> Callback;
        public int Invoke(int hr, IntPtr environment) { Callback(hr, environment); return 0; }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class ControllerHandler : IWv2ControllerCompletedHandler
    {
        public Action<int, IntPtr> Callback;
        public int Invoke(int hr, IntPtr controller) { Callback(hr, controller); return 0; }
    }

    // ICoreWebView2WebResourceRequestedEventHandler
    [ComImport, Guid("AB00B74C-15F1-4646-80E8-E76341D25D71"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IWv2ResourceRequestedHandler { [PreserveSig] int Invoke(IntPtr sender, IntPtr args); }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class ResourceHandler : IWv2ResourceRequestedHandler
    {
        public Action<IntPtr> Callback;
        public int Invoke(IntPtr sender, IntPtr args)
        {
            try { Callback(args); } catch (Exception ex) { Log.Write("WebResourceRequested: " + ex.Message); }
            return 0;
        }
    }

    /// <summary>Calls COM methods by vtable slot (slot 0 = first method after IUnknown).</summary>
    static class Vt
    {
        public delegate int PtrPtr(IntPtr self, IntPtr a, IntPtr b);
        public delegate int Int(IntPtr self, int v);
        public delegate int OutPtr(IntPtr self, out IntPtr v);
        public delegate int Str(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string s);
        public delegate int Rect(IntPtr self, RECT r);
        public delegate int Void(IntPtr self);
        public delegate int Ptr(IntPtr self, IntPtr p);
        public delegate int StrInt(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string s, int v);
        public delegate int PtrOutToken(IntPtr self, IntPtr handler, out long token);
        public delegate int NewResponse(IntPtr self, IntPtr content, int status, [MarshalAs(UnmanagedType.LPWStr)] string reason,
            [MarshalAs(UnmanagedType.LPWStr)] string headers, out IntPtr response);

        /// <summary>Calls a getter that returns an LPWSTR (freed here).</summary>
        public static string GetString(IntPtr obj, int slot)
        {
            IntPtr p;
            if (Fn<OutPtr>(obj, slot)(obj, out p) < 0 || p == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
        }

        public static T Fn<T>(IntPtr obj, int slot) where T : class
        {
            IntPtr vtbl = Marshal.ReadIntPtr(obj);
            IntPtr fn = Marshal.ReadIntPtr(vtbl, (3 + slot) * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(fn, typeof(T)) as T;
        }
    }

    static class Win32
    {
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true)]
        public static extern IntPtr GetProcAddress(IntPtr h, string name);
        [DllImport("user32")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32")]
        public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32")]
        public static extern int GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32")]
        public static extern int GetSystemMetricsForDpi(int index, int dpi);
        [DllImport("user32")]
        public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("dwmapi")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("shlwapi", EntryPoint = "SHCreateMemStream")]
        public static extern IntPtr CreateMemStream(byte[] data, uint size);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int CreateEnvironmentInternal([MarshalAs(UnmanagedType.I1)] bool checkRunningInstance, int runtimeType,
        [MarshalAs(UnmanagedType.LPWStr)] string userDataFolder, IntPtr environmentOptions, IntPtr handler);

    static class AppIcon
    {
        static byte[] data;

        static byte[] Data
        {
            get
            {
                if (data == null)
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                    {
                        if (s == null) return null;
                        var ms = new MemoryStream();
                        s.CopyTo(ms);
                        data = ms.ToArray();
                    }
                return data;
            }
        }

        /// <summary>The application icon at the requested pixel size (best matching frame, no blurry upscaling).</summary>
        public static Icon Get(int size)
        {
            try { if (Data != null) return new Icon(new MemoryStream(Data), size, size); } catch { }
            try { return Icon.ExtractAssociatedIcon(Program.ExePath); } catch { return SystemIcons.Application; }
        }
    }

    class MainWindow : Form
    {
        const int WM_SETICON = 0x80;
        IntPtr env = IntPtr.Zero;        // ICoreWebView2Environment (creates the responses)
        IntPtr controller = IntPtr.Zero;
        EnvironmentHandler envHandler;
        ControllerHandler ctrlHandler;
        ResourceHandler resHandler;
        int runtimeType = 1;
        bool retried;
        bool reallyClose;
        bool hintShown;
        bool failed;
        bool starting;      // WebView2 is being created
        string pendingHash; // page requested before WebView2 was ready
        string resumeHash;  // page that was open when the content was released
        public event Action<string> Failed;

        // While the window is hidden in the tray the page is told it is invisible (no drawing, timers throttled);
        // after this long hidden, WebView2 is closed completely and its memory returned. Reopening loads it again.
        const int ReleaseAfterMs = 3 * 60 * 1000;
        readonly System.Windows.Forms.Timer releaseTimer = new System.Windows.Forms.Timer { Interval = ReleaseAfterMs };

        static string Url { get { return PanelHost.Origin; } }

        public MainWindow()
        {
            releaseTimer.Tick += (s, e) => { releaseTimer.Stop(); if (!Visible) ReleaseWebView(); };
            Text = Program.Name;
            BackColor = Color.FromArgb(8, 9, 11);
            StartPosition = FormStartPosition.Manual;
            var wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(wa.Width - 40, Math.Max(1100, (int)(wa.Width * 0.8)));
            int h = Math.Min(wa.Height - 40, Math.Max(720, (int)(wa.Height * 0.85)));
            Bounds = new Rectangle(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2, w, h);
            MinimumSize = new Size(960, 640);
            LoadBounds();
        }

        // ---------- window chrome ----------
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyIcons();
            int on = 1, caption = 0x000B0908, text = 0x00F8F5F3;
            try
            {
                Win32.DwmSetWindowAttribute(Handle, 20, ref on, 4);        // dark title bar
                Win32.DwmSetWindowAttribute(Handle, 35, ref caption, 4);   // caption colour (Windows 11)
                Win32.DwmSetWindowAttribute(Handle, 34, ref caption, 4);   // border colour
                Win32.DwmSetWindowAttribute(Handle, 36, ref text, 4);      // caption text colour
            }
            catch { }
            StartWebView();
        }

        void ApplyIcons()
        {
            int dpi = 96;
            try { dpi = Win32.GetDpiForWindow(Handle); } catch { }
            int big = 32, small = 16;
            try { big = Win32.GetSystemMetricsForDpi(11, dpi); small = Win32.GetSystemMetricsForDpi(49, dpi); } catch { }
            var ib = AppIcon.Get(big);
            var ism = AppIcon.Get(small);
            Icon = ib;
            Win32.SendMessage(Handle, WM_SETICON, (IntPtr)1, ib.Handle);
            Win32.SendMessage(Handle, WM_SETICON, (IntPtr)0, ism.Handle);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            ApplyIcons();
        }

        // ---------- WebView2 ----------
        static string FindRuntime()
        {
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                foreach (var key in new[] { @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}", @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" })
                {
                    try
                    {
                        using (var k = root.OpenSubKey(key))
                        {
                            if (k == null) continue;
                            var ver = k.GetValue("pv") as string;
                            var loc = k.GetValue("location") as string;
                            if (string.IsNullOrEmpty(ver) || ver == "0.0.0.0") continue;
                            if (string.IsNullOrEmpty(loc)) loc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\EdgeWebView\Application");
                            var dll = Path.Combine(loc, ver, @"EBWebView\x64\EmbeddedBrowserWebView.dll");
                            if (File.Exists(dll)) return dll;
                        }
                    }
                    catch { }
                }
            }
            return null;
        }

        void StartWebView()
        {
            starting = true;
            try
            {
                var dll = FindRuntime();
                if (dll == null) { Fail("WebView2 çalışma ortamı bulunamadı"); return; }
                var h = Win32.LoadLibraryEx(dll, IntPtr.Zero, 0x8); // LOAD_WITH_ALTERED_SEARCH_PATH
                if (h == IntPtr.Zero) { Fail("WebView2 yüklenemedi: " + Marshal.GetLastWin32Error()); return; }
                var p = Win32.GetProcAddress(h, "CreateWebViewEnvironmentWithOptionsInternal");
                if (p == IntPtr.Zero) { Fail("WebView2 giriş noktası bulunamadı"); return; }
                var create = (CreateEnvironmentInternal)Marshal.GetDelegateForFunctionPointer(p, typeof(CreateEnvironmentInternal));

                Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "FF08090B");
                // the content is the app's own: skip the SmartScreen look-up Edge does for every page
                var extra = Environment.GetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS") ?? "";
                if (extra.IndexOf("msSmartScreenProtection", StringComparison.OrdinalIgnoreCase) < 0)
                    Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", (extra + " --disable-features=msSmartScreenProtection").Trim());
                var dataDir = Path.Combine(Program.DataDir, "WebView2");
                Directory.CreateDirectory(dataDir);

                envHandler = new EnvironmentHandler { Callback = OnEnvironment };
                ctrlHandler = new ControllerHandler { Callback = OnController };
                IntPtr hp = Marshal.GetComInterfaceForObject(envHandler, typeof(IWv2EnvironmentCompletedHandler));
                int hr = create(true, runtimeType, dataDir, IntPtr.Zero, hp);
                Marshal.Release(hp);
                if (hr < 0 && !retried) { retried = true; runtimeType = runtimeType == 1 ? 0 : 1; StartWebView(); return; }
                if (hr < 0) Fail("WebView2 ortamı oluşturulamadı (0x" + hr.ToString("X8") + ")");
            }
            catch (Exception ex) { Fail("WebView2: " + ex.Message); }
        }

        void OnEnvironment(int hr, IntPtr env)
        {
            if (hr < 0 || env == IntPtr.Zero)
            {
                if (!retried) { retried = true; runtimeType = runtimeType == 1 ? 0 : 1; BeginInvoke((Action)StartWebView); return; }
                Fail("WebView2 ortamı hatası (0x" + hr.ToString("X8") + ")");
                return;
            }
            try
            {
                Marshal.AddRef(env);
                this.env = env;
                IntPtr hp = Marshal.GetComInterfaceForObject(ctrlHandler, typeof(IWv2ControllerCompletedHandler));
                int r = Vt.Fn<Vt.PtrPtr>(env, 0)(env, Handle, hp); // ICoreWebView2Environment::CreateCoreWebView2Controller
                Marshal.Release(hp);
                if (r < 0) Fail("WebView2 denetleyicisi oluşturulamadı (0x" + r.ToString("X8") + ")");
            }
            catch (Exception ex) { Fail("WebView2: " + ex.Message); }
        }

        void OnController(int hr, IntPtr ctrl)
        {
            starting = false;
            if (hr < 0 || ctrl == IntPtr.Zero) { Fail("WebView2 denetleyici hatası (0x" + hr.ToString("X8") + ")"); return; }
            try
            {
                Marshal.AddRef(ctrl);
                controller = ctrl;
                IntPtr web;
                Vt.Fn<Vt.OutPtr>(ctrl, 22)(ctrl, out web);                  // get_CoreWebView2
                IntPtr settings;
                Vt.Fn<Vt.OutPtr>(web, 0)(web, out settings);                // get_Settings
                bool dev = Array.IndexOf(Environment.GetCommandLineArgs(), "--devtools") >= 0;
                Vt.Fn<Vt.Int>(settings, 7)(settings, 0);                    // put_IsStatusBarEnabled
                Vt.Fn<Vt.Int>(settings, 9)(settings, dev ? 1 : 0);          // put_AreDevToolsEnabled
                Vt.Fn<Vt.Int>(settings, 11)(settings, dev ? 1 : 0);         // put_AreDefaultContextMenusEnabled
                Vt.Fn<Vt.Int>(settings, 15)(settings, 0);                   // put_IsZoomControlEnabled
                DisableBrowserKeys(settings, dev);
                Marshal.Release(settings);

                // every request for the panel's address (and, once, for the old address) is answered by PanelHost
                resHandler = new ResourceHandler { Callback = OnResource };
                var legacy = PanelHost.Legacy;
                int hr2 = Vt.Fn<Vt.StrInt>(web, 54)(web, Url + "*", 0);                          // AddWebResourceRequestedFilter (all kinds)
                if (hr2 >= 0 && legacy != null) Vt.Fn<Vt.StrInt>(web, 54)(web, legacy + "*", 0);
                IntPtr hp = Marshal.GetComInterfaceForObject(resHandler, typeof(IWv2ResourceRequestedHandler));
                long token;
                if (hr2 >= 0) hr2 = Vt.Fn<Vt.PtrOutToken>(web, 52)(web, hp, out token);           // add_WebResourceRequested
                Marshal.Release(hp);
                if (hr2 < 0) { Marshal.Release(web); Fail("WebView2 istek yönlendirmesi kurulamadı (0x" + hr2.ToString("X8") + ")"); return; }

                FitWebView();
                Vt.Fn<Vt.Int>(ctrl, 1)(ctrl, Visible && WindowState != FormWindowState.Minimized ? 1 : 0); // put_IsVisible
                var start = legacy != null ? legacy + PanelHost.MigratePath : Url;
                Vt.Fn<Vt.Str>(web, 2)(web, start + (pendingHash ?? resumeHash ?? "")); // Navigate
                pendingHash = resumeHash = null;
                Marshal.Release(web);
                Vt.Fn<Vt.Int>(ctrl, 9)(ctrl, 0);                            // MoveFocus(programmatic)
            }
            catch (Exception ex) { Fail("WebView2: " + ex.Message); }
        }

        // ICoreWebView2Settings3::put_AreBrowserAcceleratorKeysEnabled – turns off F5, Ctrl+P, find bar etc.
        static void DisableBrowserKeys(IntPtr settings, bool dev)
        {
            if (dev) return;
            IntPtr s3;
            var iid = new Guid("FDB5AB74-AF33-4854-84F0-0A631DEB5EBA");
            if (Marshal.QueryInterface(settings, ref iid, out s3) == 0 && s3 != IntPtr.Zero)
            {
                try { Vt.Fn<Vt.Int>(s3, 21)(s3, 0); } catch { }
                Marshal.Release(s3);
            }
        }

        // ---------- requests from the panel ----------
        // Raised on the UI thread for each file, image and API call of the panel. The answer is prepared on a worker
        // thread (Steam calls can take seconds) and handed back to WebView2 here, on the UI thread, through a deferral.
        void OnResource(IntPtr args)
        {
            IntPtr req;
            if (Vt.Fn<Vt.OutPtr>(args, 0)(args, out req) < 0 || req == IntPtr.Zero) return;   // get_Request
            string uri, method;
            byte[] body = null;
            try
            {
                uri = Vt.GetString(req, 0);                                                    // get_Uri
                method = Vt.GetString(req, 2) ?? "GET";                                        // get_Method
                if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    IntPtr content;
                    if (Vt.Fn<Vt.OutPtr>(req, 4)(req, out content) >= 0 && content != IntPtr.Zero) // get_Content
                    {
                        try { body = ReadStream(content); } finally { Marshal.Release(content); }
                    }
                }
            }
            finally { Marshal.Release(req); }
            if (uri == null) return;

            IntPtr deferral;
            if (Vt.Fn<Vt.OutPtr>(args, 3)(args, out deferral) < 0 || deferral == IntPtr.Zero) return; // GetDeferral
            Marshal.AddRef(args);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Resp r;
                try { r = PanelHost.Handle(method, uri, body); }
                catch (Exception ex) { Log.Write("Panel " + uri + ": " + ex); r = Resp.Error(500, ex.Message); }
                try { BeginInvoke((Action)(() => Respond(args, deferral, r))); }
                catch { Marshal.Release(deferral); Marshal.Release(args); } // window already gone
            });
        }

        void Respond(IntPtr args, IntPtr deferral, Resp r)
        {
            try
            {
                if (env == IntPtr.Zero) return;
                var body = r.Body ?? new byte[0];
                IntPtr stream = Win32.CreateMemStream(body, (uint)body.Length);
                try
                {
                    IntPtr resp;
                    if (Vt.Fn<Vt.NewResponse>(env, 1)(env, stream, r.Code, r.Reason, r.Headers, out resp) >= 0 && resp != IntPtr.Zero) // CreateWebResourceResponse
                    {
                        Vt.Fn<Vt.Ptr>(args, 2)(args, resp);                                    // put_Response
                        Marshal.Release(resp);
                    }
                }
                finally { if (stream != IntPtr.Zero) Marshal.Release(stream); }
            }
            catch (Exception ex) { Log.Write("Panel yanıtı: " + ex.Message); }
            finally
            {
                try { Vt.Fn<Vt.Void>(deferral, 0)(deferral); } catch { }                      // ICoreWebView2Deferral::Complete
                Marshal.Release(deferral);
                Marshal.Release(args);
            }
        }

        static byte[] ReadStream(IntPtr p)
        {
            var s = (IStream)Marshal.GetObjectForIUnknown(p);
            try
            {
                var ms = new MemoryStream();
                var buf = new byte[65536];
                IntPtr read = Marshal.AllocHGlobal(4);
                try
                {
                    while (true)
                    {
                        s.Read(buf, buf.Length, read);
                        int n = Marshal.ReadInt32(read);
                        if (n <= 0) break;
                        ms.Write(buf, 0, n);
                        if (ms.Length > 16 * 1024 * 1024) break;
                    }
                }
                finally { Marshal.FreeHGlobal(read); }
                return ms.ToArray();
            }
            finally { Marshal.ReleaseComObject(s); }
        }

        /// <summary>Opens a page of the panel, e.g. "#/plan/list". Only the hash changes, so the page is not reloaded.</summary>
        public void Navigate(string hash)
        {
            if (string.IsNullOrEmpty(hash)) return;
            if (controller == IntPtr.Zero) { pendingHash = hash; return; }
            try
            {
                IntPtr web;
                Vt.Fn<Vt.OutPtr>(controller, 22)(controller, out web);     // get_CoreWebView2
                if (web == IntPtr.Zero) return;
                try { Vt.Fn<Vt.Str>(web, 2)(web, Url + hash); }            // Navigate
                finally { Marshal.Release(web); }
            }
            catch (Exception ex) { Log.Write("Pencere: " + ex.Message); }
        }

        void Fail(string msg)
        {
            Log.Write("Pencere: " + msg);
            starting = false;
            if (failed) return;
            failed = true;
            var f = Failed;
            if (f != null) f(msg);
        }

        void FitWebView()
        {
            if (controller == IntPtr.Zero) return;
            var r = ClientRectangle;
            try { Vt.Fn<Vt.Rect>(controller, 3)(controller, new RECT { Left = 0, Top = 0, Right = r.Width, Bottom = r.Height }); } catch { }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            FitWebView();
            if (Visible) SetWebVisible(WindowState != FormWindowState.Minimized); // minimised: nothing to draw
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            releaseTimer.Stop();
            if (Visible) SetWebVisible(WindowState != FormWindowState.Minimized);
            else { SetWebVisible(false); releaseTimer.Start(); }
        }

        // Tells WebView2 whether the page can be seen: hidden pages stop drawing and slow their timers down.
        void SetWebVisible(bool visible)
        {
            if (controller != IntPtr.Zero) try { Vt.Fn<Vt.Int>(controller, 1)(controller, visible ? 1 : 0); } catch { } // put_IsVisible
        }

        // Closes WebView2 while the window stays hidden; the page that was open is restored on the next ShowWindow.
        void ReleaseWebView()
        {
            if (Visible || starting || controller == IntPtr.Zero) return;
            try
            {
                IntPtr web;
                if (Vt.Fn<Vt.OutPtr>(controller, 22)(controller, out web) >= 0 && web != IntPtr.Zero) // get_CoreWebView2
                {
                    var src = Vt.GetString(web, 1);                                                    // get_Source
                    Marshal.Release(web);
                    int i = src == null ? -1 : src.IndexOf('#');
                    resumeHash = i >= 0 && src.StartsWith(Url, StringComparison.OrdinalIgnoreCase) ? src.Substring(i) : null;
                }
            }
            catch { }
            try { Vt.Fn<Vt.Void>(controller, 21)(controller); } catch { }                              // Close
            Marshal.Release(controller);
            controller = IntPtr.Zero;
            if (env != IntPtr.Zero) { Marshal.Release(env); env = IntPtr.Zero; }
            resHandler = null;
            retried = false;
            Log.Write("Pencere gizli: içerik kapatıldı, bellek boşaltıldı");
            Native.TrimMemory();
        }

        protected override void OnMove(EventArgs e)
        {
            base.OnMove(e);
            if (controller != IntPtr.Zero) try { Vt.Fn<Vt.Void>(controller, 20)(controller); } catch { } // NotifyParentWindowPositionChanged
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (controller != IntPtr.Zero) try { Vt.Fn<Vt.Int>(controller, 9)(controller, 0); } catch { }
        }

        // ---------- show / hide ----------
        public void ShowWindow()
        {
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (controller == IntPtr.Zero && !starting && env == IntPtr.Zero && IsHandleCreated) StartWebView(); // released while hidden
            Activate();
            Win32.SetForegroundWindow(Handle);
        }

        public void CloseForReal()
        {
            reallyClose = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveBounds();
            if (reallyClose) releaseTimer.Stop();
            if (!reallyClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!hintShown && Engine.Instance.RunningCount > 0)
                {
                    hintShown = true;
                    var h = Hidden; if (h != null) h();
                }
                return;
            }
            if (controller != IntPtr.Zero)
            {
                try { Vt.Fn<Vt.Void>(controller, 21)(controller); } catch { } // Close
                Marshal.Release(controller);
                controller = IntPtr.Zero;
            }
            if (env != IntPtr.Zero) { Marshal.Release(env); env = IntPtr.Zero; }
            base.OnFormClosing(e);
        }

        public event Action Hidden;

        // ---------- remember size/position ----------
        string BoundsFile { get { return Path.Combine(Program.DataDir, "window.txt"); } }

        void LoadBounds()
        {
            try
            {
                if (!File.Exists(BoundsFile)) return;
                var p = File.ReadAllText(BoundsFile).Split(',');
                var r = new Rectangle(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]));
                bool visible = false;
                foreach (var s in Screen.AllScreens) if (s.WorkingArea.IntersectsWith(r)) visible = true;
                if (visible && r.Width >= 600 && r.Height >= 400) Bounds = r;
                if (p.Length > 4 && p[4] == "1") WindowState = FormWindowState.Maximized;
            }
            catch { }
        }

        void SaveBounds()
        {
            try
            {
                var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                File.WriteAllText(BoundsFile, r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + (WindowState == FormWindowState.Maximized ? "1" : "0"));
            }
            catch { }
        }
    }
}
