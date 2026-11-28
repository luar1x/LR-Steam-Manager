using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace LRSteamManager
{
    static class Native
    {
        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr LoadLibrary(string path);

        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        public static extern IntPtr GetProcAddress(IntPtr h, string name);

        [DllImport("kernel32")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32")]
        static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

        /// <summary>Hands memory the process isn't using back to Windows (after start-up work, when idle).</summary>
        public static void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect();
                SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }
    }

    /// <summary>
    /// Small JSON writer for the worker's replies (dictionaries, lists, strings, numbers, booleans), so the
    /// Steam connection processes don't need to load the full serializer.
    /// </summary>
    static class WireJson
    {
        public static string Write(object o) { var sb = new StringBuilder(); Value(sb, o); return sb.ToString(); }

        static void Value(StringBuilder sb, object o)
        {
            if (o == null) { sb.Append("null"); return; }
            var s = o as string;
            if (s != null) { Str(sb, s); return; }
            if (o is bool) { sb.Append((bool)o ? "true" : "false"); return; }
            if (o is int || o is long || o is uint || o is ulong || o is short || o is byte) { sb.Append(Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture)); return; }
            if (o is double || o is float) { sb.Append(Convert.ToDouble(o).ToString("R", System.Globalization.CultureInfo.InvariantCulture)); return; }
            var d = o as IDictionary<string, object>;
            if (d != null)
            {
                sb.Append('{');
                bool first = true;
                foreach (var kv in d) { if (!first) sb.Append(','); first = false; Str(sb, kv.Key); sb.Append(':'); Value(sb, kv.Value); }
                sb.Append('}');
                return;
            }
            var e = o as System.Collections.IEnumerable;
            if (e != null)
            {
                sb.Append('[');
                bool first = true;
                foreach (var x in e) { if (!first) sb.Append(','); first = false; Value(sb, x); }
                sb.Append(']');
                return;
            }
            Str(sb, o.ToString());
        }

        static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20 || c == (char)0x2028 || c == (char)0x2029) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] delegate bool D_Bool();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int D_InitFlat(IntPtr errMsg);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void D_Void();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr D_Ptr();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] delegate bool D_SelfBool(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint D_SelfU32(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr D_NameIdx(IntPtr self, uint i);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] delegate bool D_SelfName(IntPtr self, byte[] name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] delegate bool D_AchTime(IntPtr self, byte[] name, out byte achieved, out uint time);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr D_Attr(IntPtr self, byte[] name, byte[] key);

    /// <summary>Thin wrapper around the Steamworks flat C API (steam_api64.dll).</summary>
    class FlatApi
    {
        IntPtr h, stats;
        D_Void runCallbacks, shutdown;
        D_SelfBool requestCurrentStats, storeStats;
        D_SelfU32 numAch;
        D_NameIdx achName;
        D_AchTime achTime;
        D_Attr attr;
        D_SelfName setAch, clearAch;

        T Get<T>(string name, bool required) where T : class
        {
            var p = Native.GetProcAddress(h, name);
            if (p == IntPtr.Zero)
            {
                if (required) throw new Exception(name + " fonksiyonu DLL'de yok");
                return null;
            }
            return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        public static byte[] Z(string s) { var b = Encoding.UTF8.GetBytes(s ?? ""); var r = new byte[b.Length + 1]; Buffer.BlockCopy(b, 0, r, 0, b.Length); return r; }

        public static string Utf8(IntPtr p)
        {
            if (p == IntPtr.Zero) return null;
            int len = 0;
            while (Marshal.ReadByte(p, len) != 0) len++;
            var b = new byte[len];
            Marshal.Copy(p, b, 0, len);
            return Encoding.UTF8.GetString(b);
        }

        public bool Load(string dll, out string err)
        {
            err = null;
            h = Native.LoadLibrary(dll);
            if (h == IntPtr.Zero) { err = "steam_api64.dll yüklenemedi (hata " + Marshal.GetLastWin32Error() + ")"; return false; }
            return true;
        }

        public bool Init(out string err)
        {
            err = null;
            var initFlat = Get<D_InitFlat>("SteamAPI_InitFlat", false);
            if (initFlat != null)
            {
                IntPtr buf = Marshal.AllocHGlobal(1024);
                try
                {
                    for (int i = 0; i < 1024; i++) Marshal.WriteByte(buf, i, 0);
                    int r = initFlat(buf);
                    if (r != 0) { err = "Steam'e bağlanılamadı (kod " + r + "): " + Utf8(buf); return false; }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            else
            {
                var init = Get<D_Bool>("SteamAPI_Init", false) ?? Get<D_Bool>("SteamAPI_InitSafe", false);
                if (init == null) { err = "SteamAPI_Init bulunamadı"; return false; }
                if (!init()) { err = "Steam'e bağlanılamadı. Steam'in açık ve oyunun kütüphanende olduğundan emin ol."; return false; }
            }
            runCallbacks = Get<D_Void>("SteamAPI_RunCallbacks", true);
            shutdown = Get<D_Void>("SteamAPI_Shutdown", true);
            var acc = Get<D_Ptr>("SteamAPI_SteamUserStats_v013", false)
                   ?? Get<D_Ptr>("SteamAPI_SteamUserStats_v012", false)
                   ?? Get<D_Ptr>("SteamAPI_SteamUserStats_v011", false);
            if (acc == null) { err = "ISteamUserStats bulunamadı (DLL çok eski)"; return false; }
            stats = acc();
            if (stats == IntPtr.Zero) { err = "ISteamUserStats alınamadı"; return false; }
            requestCurrentStats = Get<D_SelfBool>("SteamAPI_ISteamUserStats_RequestCurrentStats", false);
            numAch = Get<D_SelfU32>("SteamAPI_ISteamUserStats_GetNumAchievements", true);
            achName = Get<D_NameIdx>("SteamAPI_ISteamUserStats_GetAchievementName", true);
            achTime = Get<D_AchTime>("SteamAPI_ISteamUserStats_GetAchievementAndUnlockTime", true);
            attr = Get<D_Attr>("SteamAPI_ISteamUserStats_GetAchievementDisplayAttribute", true);
            setAch = Get<D_SelfName>("SteamAPI_ISteamUserStats_SetAchievement", true);
            clearAch = Get<D_SelfName>("SteamAPI_ISteamUserStats_ClearAchievement", true);
            storeStats = Get<D_SelfBool>("SteamAPI_ISteamUserStats_StoreStats", true);
            return true;
        }

        public void Pump() { runCallbacks(); }

        public void Pump(int ms)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms) { runCallbacks(); Thread.Sleep(50); }
        }

        public bool WaitStats(int timeoutMs)
        {
            if (requestCurrentStats != null) requestCurrentStats(stats);
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                runCallbacks();
                if (numAch(stats) > 0)
                {
                    var nm = Utf8(achName(stats, 0));
                    byte a; uint t;
                    if (nm != null && achTime(stats, Z(nm), out a, out t)) return true;
                }
                Thread.Sleep(50);
            }
            return false;
        }

        public uint Count { get { return numAch(stats); } }

        public List<Dictionary<string, object>> List()
        {
            var l = new List<Dictionary<string, object>>();
            uint n = numAch(stats);
            for (uint i = 0; i < n; i++)
            {
                var id = Utf8(achName(stats, i));
                if (id == null) continue;
                var zid = Z(id);
                byte a; uint t;
                bool ok = achTime(stats, zid, out a, out t);
                var d = new Dictionary<string, object>();
                d["id"] = id;
                d["name"] = Utf8(attr(stats, zid, Z("name")));
                d["desc"] = Utf8(attr(stats, zid, Z("desc")));
                d["hidden"] = Utf8(attr(stats, zid, Z("hidden"))) == "1";
                d["achieved"] = ok && a != 0;
                d["unlockTime"] = ok && a != 0 ? (long)t : 0L;
                l.Add(d);
            }
            return l;
        }

        public Dictionary<string, object> Set(string id, bool unlock)
        {
            var zid = Z(id);
            byte a; uint t;
            if (!achTime(stats, zid, out a, out t)) return Json.Err("Başarım bulunamadı: " + id);
            if ((a != 0) == unlock)
            {
                var r0 = Json.Ok(); r0["achieved"] = a != 0; r0["unlockTime"] = (long)t; r0["already"] = true;
                return r0;
            }
            bool ok = unlock ? setAch(stats, zid) : clearAch(stats, zid);
            if (!ok) return Json.Err((unlock ? "SetAchievement" : "ClearAchievement") + " başarısız");
            if (!storeStats(stats)) return Json.Err("StoreStats başarısız");
            Pump(1200);
            achTime(stats, zid, out a, out t);
            var r = Json.Ok();
            r["achieved"] = a != 0;
            r["unlockTime"] = (long)t;
            return r;
        }

        /// <summary>
        /// Unlocks or re-locks several achievements with a single StoreStats, so a bulk action waits for Steam once
        /// instead of once per achievement. Returns { results: [ { id, ok, achieved, unlockTime, already?, error? } ] }.
        /// </summary>
        public Dictionary<string, object> SetMany(string[] ids, bool unlock)
        {
            var results = new List<Dictionary<string, object>>();
            bool changed = false;
            foreach (var id in ids)
            {
                if (string.IsNullOrEmpty(id)) continue;
                var zid = Z(id);
                byte a; uint t;
                Dictionary<string, object> r;
                if (!achTime(stats, zid, out a, out t)) r = Json.Err("Başarım bulunamadı: " + id);
                else if ((a != 0) == unlock) { r = Json.Ok(); r["already"] = true; }
                else if (!(unlock ? setAch(stats, zid) : clearAch(stats, zid))) r = Json.Err((unlock ? "SetAchievement" : "ClearAchievement") + " başarısız");
                else { r = Json.Ok(); changed = true; }
                r["id"] = id;
                results.Add(r);
            }
            if (changed)
            {
                if (storeStats(stats)) Pump(1200);
                else foreach (var r in results) if (Json.IsOk(r) && !Json.Bool(r, "already", false)) { r["ok"] = false; r["error"] = "StoreStats başarısız"; }
            }
            foreach (var r in results)
            {
                if (!Json.IsOk(r)) continue;
                byte a; uint t;
                achTime(stats, Z((string)r["id"]), out a, out t);
                r["achieved"] = a != 0;
                r["unlockTime"] = (long)t;
            }
            var res = Json.Ok();
            res["results"] = results;
            return res;
        }

        public void Shutdown()
        {
            try { Pump(800); shutdown(); } catch { }
        }
    }

    /// <summary>
    /// Child-process side. Started as "LRSteamManager.exe --worker &lt;appid&gt; &lt;dll&gt;" with SteamAppId set,
    /// so that Steam treats this process as the game. Talks JSON lines over stdin/stdout.
    /// </summary>
    static class SteamWorker
    {
        public static int Run(string[] args)
        {
            var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
            output.AutoFlush = true;
            Action<int, Dictionary<string, object>> send = (seq, d) =>
            {
                d["seq"] = seq;
                lock (output) output.WriteLine(WireJson.Write(d));
            };
            if (args.Length < 3) { send(0, Json.Err("eksik argüman")); return 1; }
            uint appId;
            if (!uint.TryParse(args[1], out appId)) { send(0, Json.Err("geçersiz appid")); return 1; }
            Environment.SetEnvironmentVariable("SteamAppId", appId.ToString());
            Environment.SetEnvironmentVariable("SteamGameId", appId.ToString());

            var api = new FlatApi();
            string err;
            try
            {
                if (!api.Load(args[2], out err) || !api.Init(out err)) { send(0, Json.Err(err)); return 2; }
            }
            catch (Exception ex) { send(0, Json.Err(ex.Message)); return 2; }

            bool statsReady = api.WaitStats(10000);
            var ready = Json.Ok();
            ready["event"] = "ready";
            ready["count"] = (long)api.Count;
            ready["statsReady"] = statsReady;
            send(0, ready);
            Native.TrimMemory(); // start-up done; the process now mostly waits

            var queue = new BlockingCollection<string>();
            var reader = new Thread(() =>
            {
                try
                {
                    var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
                    string line;
                    while ((line = input.ReadLine()) != null) queue.Add(line);
                }
                catch { }
                queue.Add("0 exit");
            });
            reader.IsBackground = true;
            reader.Start();

            while (true)
            {
                string line;
                if (queue.TryTake(out line, 100))
                {
                    int sp1 = line.IndexOf(' ');
                    int seq = 0;
                    if (sp1 > 0) int.TryParse(line.Substring(0, sp1), out seq);
                    string rest = sp1 > 0 ? line.Substring(sp1 + 1) : line;
                    int sp2 = rest.IndexOf(' ');
                    string verb = sp2 > 0 ? rest.Substring(0, sp2) : rest;
                    string arg = sp2 > 0 ? rest.Substring(sp2 + 1) : "";
                    if (verb == "exit") { api.Shutdown(); send(seq, Json.Ok()); return 0; }
                    try
                    {
                        Dictionary<string, object> r;
                        switch (verb)
                        {
                            case "ping": r = Json.Ok(); break;
                            case "list":
                                if (api.Count == 0) api.WaitStats(4000);
                                r = Json.Ok();
                                r["achievements"] = api.List();
                                break;
                            case "unlock": r = api.Set(arg, true); break;
                            case "lock": r = api.Set(arg, false); break;
                            case "unlockmany": r = api.SetMany(arg.Split(' '), true); break;
                            case "lockmany": r = api.SetMany(arg.Split(' '), false); break;
                            default: r = Json.Err("bilinmeyen komut " + verb); break;
                        }
                        send(seq, r);
                    }
                    catch (Exception ex) { send(seq, Json.Err(ex.Message)); }
                }
                try { api.Pump(); } catch { }
            }
        }
    }

    /// <summary>Parent-process side handle to a worker.</summary>
    class WorkerClient : IDisposable
    {
        Process proc;
        StreamWriter stdin;
        readonly BlockingCollection<string> lines = new BlockingCollection<string>();
        readonly object io = new object();
        int seq;
        public uint AppId;
        public long Count;

        public bool Alive
        {
            get { try { return proc != null && !proc.HasExited; } catch { return false; } }
        }

        public static WorkerClient Start(uint appId, out string error)
        {
            error = null;
            var dll = SteamApiDll.DllPath;
            if (dll == null) { error = SteamApiDll.Status; return null; }
            var psi = new ProcessStartInfo(Program.ExePath, "--worker " + appId + " \"" + dll + "\"");
            psi.UseShellExecute = false;
            psi.RedirectStandardInput = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.WorkingDirectory = Program.DataDir;
            psi.EnvironmentVariables["SteamAppId"] = appId.ToString();
            psi.EnvironmentVariables["SteamGameId"] = appId.ToString();
            var c = new WorkerClient();
            c.AppId = appId;
            try { c.proc = Process.Start(psi); }
            catch (Exception ex) { error = "Süreç başlatılamadı: " + ex.Message; return null; }
            c.stdin = new StreamWriter(c.proc.StandardInput.BaseStream, new UTF8Encoding(false));
            c.stdin.AutoFlush = true;
            var p = c.proc;
            var t = new Thread(() =>
            {
                try { string l; while ((l = p.StandardOutput.ReadLine()) != null) c.lines.Add(l); } catch { }
                try { c.lines.CompleteAdding(); } catch { }
            });
            t.IsBackground = true;
            t.Start();
            p.ErrorDataReceived += (s, e) => { };
            try { p.BeginErrorReadLine(); } catch { }

            var r = c.Read(0, 30000);
            if (!Json.IsOk(r))
            {
                error = r == null ? "Steam yanıt vermedi" : Json.Str(r, "error");
                c.Dispose();
                return null;
            }
            c.Count = (long)Json.Num(r, "count", 0);
            return c;
        }

        Dictionary<string, object> Read(int wantSeq, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (true)
            {
                int left = timeoutMs - (int)sw.ElapsedMilliseconds;
                if (left <= 0) return null;
                string l;
                try { if (!lines.TryTake(out l, left)) return null; }
                catch (InvalidOperationException) { return null; }
                if (!l.StartsWith("{")) continue;
                Dictionary<string, object> d;
                try { d = Json.Obj(l); } catch { continue; }
                if ((int)Json.Num(d, "seq", -1) == wantSeq) return d;
            }
        }

        public Dictionary<string, object> Send(string cmd, int timeoutMs)
        {
            lock (io)
            {
                if (!Alive) return Json.Err("Steam oturumu kapalı");
                int s = Interlocked.Increment(ref seq);
                try { stdin.WriteLine(s + " " + cmd); }
                catch (Exception ex) { return Json.Err(ex.Message); }
                return Read(s, timeoutMs) ?? Json.Err("Steam zamanında yanıt vermedi");
            }
        }

        public void Dispose()
        {
            try
            {
                if (proc == null) return;
                lock (io)
                {
                    if (Alive)
                    {
                        try { stdin.WriteLine("0 exit"); } catch { }
                    }
                }
                if (!proc.WaitForExit(5000)) { try { proc.Kill(); } catch { } }
                proc.Dispose();
            }
            catch { }
        }
    }
}
