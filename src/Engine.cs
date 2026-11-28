using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace LRSteamManager
{
    public class SimAch
    {
        public string id;
        public string name;
        public string icon;
        public double at;        // seconds from simulation start
        public bool done;
        public long doneAt;      // unix
        public bool failed;
        public int attempts;
        public string error;
    }

    public class SimLog
    {
        public long t;
        public string msg;
    }

    public class Sim
    {
        public string id;
        public string kind;          // "plan" (Manager Plan) | "time" (Game Time Manager)
        public uint appid;
        public string name;
        public string mode;          // "online" | "silent"
        public double duration;      // seconds, 0 = unlimited (until stopped)
        public double elapsed;       // seconds
        public string status;        // running | paused | completed | stopped
        public string note;
        public int startPlaytime;    // minutes, at creation
        public long createdAt;
        public long finishedAt;
        public List<SimAch> schedule = new List<SimAch>();
        public List<SimLog> log = new List<SimLog>();
        // live Steam state, filled in snapshots only (not meaningful in the saved file)
        public bool steamSeen;   // Steam reports the game as running
        public bool steamShown;  // this is the game Steam shows on the profile
    }

    /// <summary>Runs simulations: advances the clock, keeps the Steam "game session" alive and unlocks achievements on time.</summary>
    class Engine
    {
        public static readonly Engine Instance = new Engine();

        class Runtime
        {
            public WorkerClient Worker;
            public bool Starting;
            public bool Busy;
            public DateTime NextWorkerTry = DateTime.MinValue;
            public DateTime NextUnlockTry = DateTime.MinValue;
        }

        readonly object sync = new object();
        readonly List<Sim> sims = new List<Sim>();
        readonly Dictionary<string, Runtime> rt = new Dictionary<string, Runtime>();
        Thread thread;
        volatile bool running;
        DateTime lastSave = DateTime.UtcNow;
        bool dirty;
        bool busy; // something is running (its time changes every second)

        // A short-lived Steam connection (Achievement Manager, plan editor) is kept for a few seconds after use,
        // so "list → unlock → refresh" reuses one connection instead of starting a new process each time.
        const int SpareSeconds = 15;
        readonly object spareLock = new object();
        WorkerClient spare;
        DateTime spareUntil;

        const string SteamClosedNote = "Steam kapalı. Steam açılınca devam edecek.";

        public event Action<Sim, SimAch> AchievementUnlocked;
        public event Action<Sim> SimFinished;

        string FilePath { get { return Path.Combine(Program.DataDir, "simulations.json"); } }

        public void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                var list = Json.Read<List<Sim>>(File.ReadAllText(FilePath, Encoding.UTF8));
                if (list == null) return;
                lock (sync)
                {
                    sims.Clear();
                    foreach (var s in list)
                    {
                        if (s.schedule == null) s.schedule = new List<SimAch>();
                        if (s.log == null) s.log = new List<SimLog>();
                        if (s.kind != "time") s.kind = "plan";
                        s.note = null;
                        if (s.status == "running")
                        {
                            if (Settings.D.autoResume) AddLog(s, "Uygulama yeniden açıldı, kaldığı yerden devam ediyor");
                            else { s.status = "paused"; AddLog(s, "Uygulama yeniden açıldı, duraklatıldı"); }
                        }
                        sims.Add(s);
                    }
                }
            }
            catch (Exception ex) { Log.Write("Engine.Load: " + ex); }
        }

        public void Save()
        {
            string text;
            lock (sync) { text = Json.Write(sims); dirty = false; lastSave = DateTime.UtcNow; }
            try
            {
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, text, Encoding.UTF8);
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch (Exception ex) { Log.Write("Engine.Save: " + ex.Message); }
        }

        public void Start()
        {
            running = true;
            thread = new Thread(Loop) { IsBackground = true, Name = "engine" };
            thread.Start();
        }

        public void Shutdown()
        {
            running = false;
            List<Runtime> list;
            lock (sync) list = rt.Values.ToList();
            foreach (var r in list) StopWorker(r);
            DropSpare(0);
            Save();
        }

        void Loop()
        {
            var sw = Stopwatch.StartNew();
            double last = 0;
            while (running)
            {
                Thread.Sleep(1000);
                double now = sw.Elapsed.TotalSeconds;
                double d = now - last;
                last = now;
                if (d > 10 || d < 0) d = 1; // computer slept / clock jump: do not count the gap
                try { Tick(d); } catch (Exception ex) { Log.Write("Tick: " + ex); }
                // write changes soon; while something runs, save its progress every 30 s; when idle, don't touch the disk
                if (dirty && (DateTime.UtcNow - lastSave).TotalSeconds > 5) Save();
                else if (busy && (DateTime.UtcNow - lastSave).TotalSeconds > 30) Save();
                if (spare != null && DateTime.UtcNow > spareUntil) DropSpare(0);
            }
        }

        Runtime Rt(string id)
        {
            Runtime r;
            if (!rt.TryGetValue(id, out r)) { r = new Runtime(); rt[id] = r; }
            return r;
        }

        static void StopWorker(Runtime r)
        {
            var w = r.Worker;
            r.Worker = null;
            if (w != null) ThreadPool.QueueUserWorkItem(_ => w.Dispose());
        }

        void AddLog(Sim s, string msg)
        {
            s.log.Add(new SimLog { t = Time.Unix(), msg = msg });
            if (s.log.Count > 200) s.log.RemoveRange(0, s.log.Count - 200);
            dirty = true;
        }

        void Tick(double d)
        {
            List<Sim> active;
            lock (sync) active = sims.Where(x => x.status == "running").ToList();
            busy = active.Count > 0;
            if (!busy) return; // nothing to advance
            bool steamOk = SteamEnv.IsSteamRunning();
            foreach (var s in active)
            {
                Runtime r;
                lock (sync) r = Rt(s.id);

                if (!steamOk)
                {
                    if (s.note != SteamClosedNote)
                    {
                        s.note = SteamClosedNote;
                        if (r.Worker != null) AddLog(s, "Steam kapandı, bekleniyor");
                    }
                    lock (sync) StopWorker(r);
                    continue;
                }
                if (SteamApiDll.DllPath == null) { s.note = SteamApiDll.Status; continue; }

                if (s.mode == "online")
                {
                    bool alive = r.Worker != null && r.Worker.Alive;
                    if (!alive)
                    {
                        if (r.Worker != null) { lock (sync) StopWorker(r); AddLog(s, "Steam oturumu kapandı, yeniden bağlanılıyor"); }
                        if (!r.Starting && DateTime.UtcNow >= r.NextWorkerTry)
                        {
                            r.Starting = true;
                            if (s.note == null) s.note = "Steam'e bağlanılıyor…";
                            var sim = s; var run = r;
                            ThreadPool.QueueUserWorkItem(_ => StartSession(sim, run));
                        }
                        continue;
                    }
                }

                if (s.note != null && !s.note.StartsWith("Hata")) s.note = null;
                s.elapsed = s.duration > 0 ? Math.Min(s.duration, s.elapsed + d) : s.elapsed + d;

                if (!r.Busy && DateTime.UtcNow >= r.NextUnlockTry)
                {
                    var due = s.schedule.Where(a => !a.done && !a.failed && a.at <= s.elapsed).OrderBy(a => a.at).ToList();
                    if (due.Count > 0)
                    {
                        r.Busy = true;
                        var sim = s; var run = r;
                        ThreadPool.QueueUserWorkItem(_ => ProcessDue(sim, run, due));
                    }
                }

                bool allDone = s.schedule.All(a => a.done || a.failed);
                bool finished = allDone && !r.Busy && ((s.duration > 0 && s.elapsed >= s.duration) || (s.mode == "silent" && s.schedule.Count > 0));
                if (finished)
                {
                    lock (sync)
                    {
                        s.status = "completed";
                        s.finishedAt = Time.Unix();
                        s.note = null;
                        StopWorker(r);
                    }
                    int ok = s.schedule.Count(a => a.done);
                    AddLog(s, s.kind == "time"
                        ? "Tamamlandı · " + Time.Dur(s.elapsed) + " oynama süresi eklendi"
                        : "Plan tamamlandı · " + Time.Dur(s.elapsed) + " · " + ok + "/" + s.schedule.Count + " başarım");
                    var h = SimFinished; if (h != null) try { h(s); } catch { }
                }
            }
        }

        void StartSession(Sim s, Runtime r)
        {
            string err;
            DropSpare(s.appid); // the session gets its own connection
            var w = WorkerClient.Start(s.appid, out err);
            lock (sync)
            {
                if (w != null && s.status == "running")
                {
                    r.Worker = w;
                    s.note = null;
                    AddLog(s, "Steam'de oyun oturumu açıldı");
                }
                else
                {
                    if (w != null) ThreadPool.QueueUserWorkItem(_ => w.Dispose());
                    if (w == null)
                    {
                        r.NextWorkerTry = DateTime.UtcNow.AddSeconds(30);
                        s.note = "Hata: " + err + " · 30 sn sonra yeniden denenecek";
                        AddLog(s, "Steam'e bağlanılamadı: " + err);
                    }
                }
                r.Starting = false;
            }
        }

        void ProcessDue(Sim s, Runtime r, List<SimAch> due)
        {
            try
            {
                if (s.mode == "online")
                {
                    var w = r.Worker;
                    if (w == null || !w.Alive) return;
                    foreach (var a in due) Unlock(w, s, r, a);
                }
                else
                {
                    string err;
                    var w = WorkerClient.Start(s.appid, out err);
                    if (w == null)
                    {
                        foreach (var a in due) Fail(s, r, a, err);
                        return;
                    }
                    try { foreach (var a in due) Unlock(w, s, r, a); }
                    finally { w.Dispose(); }
                }
            }
            catch (Exception ex) { Log.Write("ProcessDue: " + ex); }
            finally { r.Busy = false; }
        }

        void Unlock(WorkerClient w, Sim s, Runtime r, SimAch a)
        {
            var res = w.Send("unlock " + a.id, 20000);
            if (Json.IsOk(res) && Json.Bool(res, "achieved", false))
            {
                lock (sync)
                {
                    a.done = true;
                    a.doneAt = Time.Unix();
                    a.error = null;
                    AddLog(s, "Başarım kazanıldı: " + (a.name ?? a.id) + " (" + Time.Dur(a.at) + ")" + (Json.Bool(res, "already", false) ? " · zaten açıktı" : ""));
                }
                var h = AchievementUnlocked; if (h != null) try { h(s, a); } catch { }
            }
            else Fail(s, r, a, Json.Str(res, "error") ?? "bilinmeyen hata");
        }

        void Fail(Sim s, Runtime r, SimAch a, string err)
        {
            lock (sync)
            {
                a.attempts++;
                a.error = err;
                r.NextUnlockTry = DateTime.UtcNow.AddSeconds(30);
                if (a.attempts >= 5)
                {
                    a.failed = true;
                    AddLog(s, "Başarım 5 denemede açılamadı: " + (a.name ?? a.id) + " · " + err);
                }
                else AddLog(s, "Başarım açılamadı, yeniden denenecek: " + (a.name ?? a.id) + " · " + err);
            }
        }

        // ---------------- public API ----------------

        public List<Sim> Snapshot(string kind)
        {
            List<Sim> copy;
            lock (sync) copy = Json.Read<List<Sim>>(Json.Write(kind == null ? sims : sims.Where(s => s.kind == kind).ToList()));
            uint shown = SteamEnv.ShownAppId;
            foreach (var s in copy)
            {
                bool online = s.status == "running" && s.mode == "online";
                s.steamSeen = online && SteamEnv.IsAppRunning(s.appid);
                s.steamShown = online && shown == s.appid;
            }
            return copy;
        }

        /// <summary>The panel's list as JSON, written in one pass (the panel asks for it every second while something runs).</summary>
        public string SnapshotJson(string kind)
        {
            List<Sim> list;
            lock (sync) list = kind == null ? sims.ToList() : sims.Where(s => s.kind == kind).ToList();
            // live Steam state is read from the registry outside the lock
            uint shown = SteamEnv.ShownAppId;
            var seen = new Dictionary<string, bool>();
            foreach (var s in list) if (s.status == "running" && s.mode == "online") seen[s.id] = SteamEnv.IsAppRunning(s.appid);
            lock (sync)
            {
                foreach (var s in list)
                {
                    bool v;
                    bool online = seen.TryGetValue(s.id, out v) && s.status == "running";
                    s.steamSeen = online && v;
                    s.steamShown = online && shown == s.appid;
                }
                return Json.Write(list);
            }
        }

        /// <summary>Kind ("plan"/"time") of the active (running or paused) item for this game, or null.</summary>
        public string ActiveKind(uint appid)
        {
            lock (sync)
            {
                var s = sims.FirstOrDefault(x => x.appid == appid && (x.status == "running" || x.status == "paused"));
                return s == null ? null : s.kind;
            }
        }

        public Sim Create(Sim s)
        {
            lock (sync)
            {
                s.id = Guid.NewGuid().ToString("N").Substring(0, 12);
                s.createdAt = Time.Unix();
                s.status = "running";
                s.elapsed = 0;
                string dur = s.duration > 0 ? Time.Dur(s.duration) : "süresiz";
                AddLog(s, s.kind == "time"
                    ? "Oturum başlatıldı · " + dur
                    : "Plan başlatıldı · " + dur + " · " + s.schedule.Count + " başarım · " + (s.mode == "online" ? "Steam'de görünür" : "gizli mod"));
                sims.Insert(0, s);
            }
            Save();
            return s;
        }

        public string Action(string id, string action)
        {
            lock (sync)
            {
                var s = sims.FirstOrDefault(x => x.id == id);
                if (s == null) return "İşlem bulunamadı";
                var r = Rt(s.id);
                switch (action)
                {
                    case "pause":
                        if (s.status != "running") return "İşlem çalışmıyor";
                        s.status = "paused"; s.note = null; StopWorker(r);
                        AddLog(s, "Duraklatıldı");
                        break;
                    case "resume":
                        if (s.status != "paused") return "İşlem duraklatılmamış";
                        if (sims.Any(x => x != s && x.appid == s.appid && x.status == "running")) return "Bu oyun için başka bir işlem çalışıyor";
                        s.status = "running";
                        foreach (var a in s.schedule) if (a.failed) { a.failed = false; a.attempts = 0; }
                        r.NextWorkerTry = DateTime.MinValue; r.NextUnlockTry = DateTime.MinValue;
                        AddLog(s, "Devam ettirildi");
                        break;
                    case "stop":
                        if (s.status != "running" && s.status != "paused") return "İşlem zaten bitmiş";
                        s.status = "stopped"; s.note = null; s.finishedAt = Time.Unix(); StopWorker(r);
                        AddLog(s, "Durduruldu · " + Time.Dur(s.elapsed));
                        break;
                    case "remove":
                        StopWorker(r);
                        sims.Remove(s);
                        rt.Remove(s.id);
                        break;
                    default:
                        return "Geçersiz komut";
                }
                dirty = true;
            }
            Save();
            return null;
        }

        /// <summary>
        /// Adds plans and sessions from a backup. Items that already exist (same id) are skipped and active ones
        /// arrive paused, so nothing starts on its own. Returns { plans, sessions, paused, skipped }.
        /// </summary>
        public int[] Import(List<Sim> list)
        {
            int plans = 0, sessions = 0, paused = 0, skipped = 0;
            lock (sync)
            {
                foreach (var s in list)
                {
                    if (s == null || string.IsNullOrEmpty(s.id) || s.appid == 0 || sims.Any(x => x.id == s.id)) { skipped++; continue; }
                    if (s.kind != "time") s.kind = "plan";
                    if (s.mode != "silent") s.mode = "online";
                    if (s.schedule == null) s.schedule = new List<SimAch>();
                    if (s.log == null) s.log = new List<SimLog>();
                    s.schedule.RemoveAll(a => a == null || string.IsNullOrEmpty(a.id));
                    s.schedule = s.schedule.OrderBy(a => a.at).ToList();
                    s.duration = Math.Max(0, s.duration);
                    s.elapsed = Math.Max(0, s.elapsed);
                    s.note = null;
                    s.steamSeen = s.steamShown = false;
                    if (s.status == "running" || s.status == "paused")
                    {
                        s.status = "paused";
                        paused++;
                        AddLog(s, "İçe aktarıldı, duraklatıldı");
                    }
                    else if (s.status != "completed") s.status = "stopped";
                    sims.Add(s);
                    if (s.kind == "plan") plans++; else sessions++;
                }
                sims.Sort((a, b) => b.createdAt.CompareTo(a.createdAt));
                dirty = true;
            }
            Save();
            return new[] { plans, sessions, paused, skipped };
        }

        public void PauseAll()
        {
            List<string> ids;
            lock (sync) ids = sims.Where(s => s.status == "running").Select(s => s.id).ToList();
            foreach (var id in ids) Action(id, "pause");
        }

        public int RunningCount { get { lock (sync) return sims.Count(s => s.status == "running"); } }

        /// <summary>Runs fn against the live session of an online simulation of this game, or a short-lived one.</summary>
        public Dictionary<string, object> WithWorker(uint appid, Func<WorkerClient, Dictionary<string, object>> fn, out string error)
        {
            error = null;
            WorkerClient shared = null;
            lock (sync)
            {
                foreach (var s in sims)
                {
                    if (s.appid != appid || s.status != "running" || s.mode != "online") continue;
                    Runtime r;
                    if (rt.TryGetValue(s.id, out r) && r.Worker != null && r.Worker.Alive) shared = r.Worker;
                }
            }
            if (shared != null) return fn(shared);
            if (!SteamEnv.IsSteamRunning()) { error = "Steam kapalı. Steam'i açıp giriş yap."; return null; }
            var w = TakeSpare(appid) ?? WorkerClient.Start(appid, out error);
            if (w == null) return null;
            try { return fn(w); }
            finally { KeepSpare(w); } // closed after SpareSeconds without blocking this request
        }

        WorkerClient TakeSpare(uint appid)
        {
            WorkerClient hit = null, old = null;
            lock (spareLock)
            {
                if (spare != null)
                {
                    if (spare.AppId == appid && spare.Alive) hit = spare; else old = spare;
                    spare = null;
                }
            }
            if (old != null) DisposeLater(old);
            return hit;
        }

        void KeepSpare(WorkerClient w)
        {
            WorkerClient old = null;
            lock (spareLock)
            {
                if (spare != null && spare != w) old = spare;
                spare = w;
                spareUntil = DateTime.UtcNow.AddSeconds(SpareSeconds);
            }
            if (old != null) DisposeLater(old);
        }

        /// <summary>Closes the kept connection (for this game, or any when appid is 0).</summary>
        void DropSpare(uint appid)
        {
            WorkerClient old = null;
            lock (spareLock)
            {
                if (spare != null && (appid == 0 || spare.AppId == appid)) { old = spare; spare = null; }
            }
            if (old != null) DisposeLater(old);
        }

        static void DisposeLater(WorkerClient w) { ThreadPool.QueueUserWorkItem(_ => w.Dispose()); }
    }
}
