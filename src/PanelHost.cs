using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;

namespace LRSteamManager
{
    class Req
    {
        public string Method, Path, Query;
        public byte[] Body = new byte[0];
        public string Text { get { return Encoding.UTF8.GetString(Body); } }
        public Dictionary<string, object> JsonBody { get { return Json.Obj(Text); } }

        public string Q(string key)
        {
            if (string.IsNullOrEmpty(Query)) return null;
            foreach (var part in Query.Split('&'))
            {
                var kv = part.Split(new[] { '=' }, 2);
                if (Uri.UnescapeDataString(kv[0]) == key) return kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "";
            }
            return null;
        }
    }

    class Resp
    {
        public int Code = 200;
        public string Type = "application/json; charset=utf-8";
        public byte[] Body = new byte[0];
        public bool Cache;

        public static Resp J(object o) { return J(200, o); }
        public static Resp J(int code, object o) { return new Resp { Code = code, Body = Encoding.UTF8.GetBytes(Json.Write(o)) }; }
        public static Resp Error(int code, string msg) { return J(code, new Dictionary<string, object> { { "error", msg } }); }

        public string Reason
        {
            get
            {
                switch (Code)
                {
                    case 200: return "OK";
                    case 400: return "Bad Request";
                    case 404: return "Not Found";
                    case 409: return "Conflict";
                    default: return Code >= 500 ? "Internal Server Error" : "Status";
                }
            }
        }

        /// <summary>Response headers in the "Name: value" lines WebView2 expects.</summary>
        public string Headers
        {
            get { return "Content-Type: " + Type + "\r\nCache-Control: " + (Cache ? "max-age=86400" : "no-store") + "\r\nX-Content-Type-Options: nosniff"; }
        }
    }

    /// <summary>
    /// Answers the panel's requests inside the app window. WebView2 hands every request for <see cref="Origin"/> to
    /// <see cref="Handle"/>, which returns the embedded UI files, Steam images and the JSON API.
    /// Nothing listens on the network: there is no port and no IP address.
    /// </summary>
    static class PanelHost
    {
        /// <summary>The panel's private address inside the window. It is never looked up on the network.</summary>
        public const string Origin = "https://app.lrsteammanager.example/";

        /// <summary>--webroot: UI files are read from this folder instead of the exe (development).</summary>
        public static string WebRoot;

        public static Resp Handle(string method, string url, byte[] body)
        {
            var legacy = Legacy;
            if (legacy != null && url.StartsWith(legacy, StringComparison.OrdinalIgnoreCase)) return Migrate(method, body);
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return Resp.Error(400, "bad url");
            var q = new Req
            {
                Method = (method ?? "GET").ToUpperInvariant(),
                Path = Uri.UnescapeDataString(u.AbsolutePath),
                Query = u.Query.TrimStart('?'),
                Body = body ?? new byte[0],
            };
            if (q.Path.StartsWith("/api/")) return Api.Handle(q);
            if (q.Method != "GET") return Resp.Error(404, "not found");
            if (q.Path.StartsWith("/steam/")) return SteamImage(q.Path);
            return Static(q.Path == "/" ? "index.html" : q.Path.TrimStart('/'));
        }

        static readonly Dictionary<string, string> Mime = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { ".html", "text/html; charset=utf-8" },
            { ".css", "text/css; charset=utf-8" },
            { ".js", "text/javascript; charset=utf-8" },
            { ".png", "image/png" },
            { ".svg", "image/svg+xml" },
            { ".ico", "image/x-icon" },
            { ".woff2", "font/woff2" },
        };

        /// <summary>The panel files: from --webroot when given (development), otherwise embedded in the exe.</summary>
        static Resp Static(string rel)
        {
            string type;
            if (rel.Contains("..") || rel.Contains("\\") || rel.Contains(":") || !Mime.TryGetValue(Path.GetExtension(rel), out type))
                return Resp.Error(404, "not found");
            byte[] data = null;
            if (WebRoot != null)
            {
                var f = Path.Combine(WebRoot, rel.Replace('/', '\\'));
                if (File.Exists(f)) data = File.ReadAllBytes(f);
            }
            if (data == null)
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("web/" + rel))
                {
                    if (s == null) return Resp.Error(404, "not found");
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    data = ms.ToArray();
                }
            }
            if (rel == "index.html") data = WithMovedDrafts(data);
            return new Resp { Type = type, Body = data, Cache = WebRoot == null && (type.StartsWith("image/") || type.StartsWith("font/")) };
        }

        /// <summary>/steam/avatar and /steam/&lt;appid&gt;/&lt;capsule|hero|logo|header&gt; from Steam's local cache, else from Steam's CDN.</summary>
        static Resp SteamImage(string p)
        {
            var seg = p.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (seg.Length == 2 && seg[1] == "avatar")
            {
                var sp = SteamEnv.SteamPath;
                uint acct = SteamEnv.AccountId();
                if (sp != null && acct != 0)
                {
                    var f = Path.Combine(sp, "config", "avatarcache", (SteamEnv.SteamId64Base + acct) + ".png");
                    if (File.Exists(f)) return new Resp { Type = "image/png", Body = File.ReadAllBytes(f), Cache = true };
                }
                return Resp.Error(404, "no avatar");
            }
            uint appid;
            if (seg.Length != 3 || !uint.TryParse(seg[1], out appid)) return Resp.Error(404, "bad image");
            string cdnName;
            var local = Library.Image(appid, seg[2], out cdnName);
            if (local != null && File.Exists(local))
                return new Resp { Type = local.EndsWith(".png") ? "image/png" : "image/jpeg", Body = File.ReadAllBytes(local), Cache = true };
            if (cdnName == null) return Resp.Error(404, "unknown kind");
            return FromCdn("https://cdn.cloudflare.steamstatic.com/steam/apps/" + appid + "/" + cdnName);
        }

        static readonly Dictionary<string, Resp> cdn = new Dictionary<string, Resp>();

        // Images the local Steam cache doesn't have; kept for the session (missing ones too, so they aren't asked for again).
        static Resp FromCdn(string url)
        {
            lock (cdn) { Resp c; if (cdn.TryGetValue(url, out c)) return c; }
            Resp r;
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                req.UserAgent = "LRSteamManager/" + Program.Version;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var s = resp.GetResponseStream())
                {
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    r = new Resp { Type = string.IsNullOrEmpty(resp.ContentType) ? "image/jpeg" : resp.ContentType, Body = ms.ToArray(), Cache = true };
                }
            }
            catch (WebException ex)
            {
                var hr = ex.Response as HttpWebResponse;
                r = Resp.Error(404, "no image");
                if (hr == null || (int)hr.StatusCode != 404) return r; // network trouble: try again next time
            }
            catch (Exception) { return Resp.Error(404, "no image"); }
            lock (cdn) { if (cdn.Count < 1000) cdn[url] = r; }
            return r;
        }

        // ---------- one-time move of panel drafts from the old address ----------
        // Earlier versions served the panel from http://127.0.0.1:<port>/, so its saved drafts (localStorage) belong to
        // that address. On the first start of this version the window opens that address once – it is answered here,
        // nothing listens on it – reads the drafts and continues to the new address, where they are put back.

        /// <summary>Old panel address whose drafts still have to be moved (first start after the update), or null.</summary>
        public static string Legacy;
        public const string MigratePath = "__lr_migrate";
        static string DraftsFile { get { return Path.Combine(Program.DataDir, "ui-drafts.json"); } }

        public static void Init(string webRoot)
        {
            WebRoot = webRoot;
            try
            {
                var marker = Path.Combine(Program.DataDir, "ui-address.txt");
                var portFile = Path.Combine(Program.DataDir, "port.txt");
                if (File.Exists(marker)) return;
                int port;
                if (File.Exists(portFile) && int.TryParse(File.ReadAllText(portFile).Trim(), out port) && port > 0 && port < 65536)
                    Legacy = "http://127.0.0.1:" + port + "/";
                File.WriteAllText(marker, Origin);
                File.Delete(portFile);
            }
            catch (Exception ex) { Log.Write("PanelHost.Init: " + ex.Message); }
        }

        static Resp Migrate(string method, byte[] body)
        {
            if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var keep = new Dictionary<string, object>();
                    foreach (var kv in Json.Obj(Encoding.UTF8.GetString(body ?? new byte[0])))
                        if (kv.Key.StartsWith("lr.") && kv.Value is string) keep[kv.Key] = kv.Value;
                    if (keep.Count > 0) File.WriteAllText(DraftsFile, Json.Write(keep), Encoding.UTF8);
                    Log.Write("Panel taslakları yeni adrese taşındı: " + keep.Count);
                }
                catch (Exception ex) { Log.Write("Taslak taşıma: " + ex.Message); }
                Legacy = null;
                return Resp.J(Json.Ok());
            }
            return new Resp
            {
                Type = "text/html; charset=utf-8",
                Body = Encoding.UTF8.GetBytes("<!doctype html><meta charset=\"utf-8\"><body style=\"background:#08090b\"><script>" +
                    "var d={};try{for(var i=0;i<localStorage.length;i++){var k=localStorage.key(i);if(k.indexOf('lr.')===0)d[k]=localStorage.getItem(k);}}catch(e){}" +
                    "fetch('/" + MigratePath + "',{method:'POST',body:JSON.stringify(d)}).catch(function(){}).then(function(){location.replace('" + Origin + "'+location.hash);});" +
                    "</script>"),
            };
        }

        // Puts the moved drafts into the new address's storage before the panel scripts run (only once).
        static byte[] WithMovedDrafts(byte[] html)
        {
            Dictionary<string, object> d;
            try
            {
                if (!File.Exists(DraftsFile)) return html;
                d = Json.Obj(File.ReadAllText(DraftsFile, Encoding.UTF8));
                File.Delete(DraftsFile);
            }
            catch { return html; }
            var data = Json.Write(d).Replace("</", "<\\/");
            var script = "<script>(function(d){try{for(var k in d)if(localStorage.getItem(k)===null)localStorage.setItem(k,d[k]);}catch(e){}})(" + data + ");</script>";
            var text = Encoding.UTF8.GetString(html);
            int i = text.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            return Encoding.UTF8.GetBytes(i < 0 ? script + text : text.Insert(i, script));
        }
    }

    /// <summary>JSON API used by the panel.</summary>
    static class Api
    {
        const string IconBase = "https://cdn.cloudflare.steamstatic.com/steamcommunity/public/images/apps/";

        public static Resp Handle(Req q)
        {
            var seg = q.Path.Substring(5).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (seg.Length == 0) return Resp.Error(404, "not found");
            string m = q.Method;

            switch (seg[0])
            {
                case "status":
                    return Resp.J(Status());

                case "games":
                    if (seg.Length == 1 && m == "GET") return Resp.J(Library.GetGames(q.Q("refresh") == "1"));
                    if (seg.Length == 2 && seg[1] == "add" && m == "POST") return AddGame(q.JsonBody);
                    uint appid;
                    if (seg.Length >= 3 && uint.TryParse(seg[1], out appid) && seg[2] == "achievements")
                    {
                        if (seg.Length == 3 && m == "GET") return q.Q("quick") == "1" ? QuickAchievements(appid) : Achievements(appid);
                        if (seg.Length == 4 && m == "POST" && (seg[3] == "unlock" || seg[3] == "lock")) return SetAch(appid, seg[3], q.JsonBody);
                    }
                    break;

                case "sims":
                    if (seg.Length == 1 && m == "GET") return new Resp { Body = Encoding.UTF8.GetBytes(Engine.Instance.SnapshotJson(q.Q("kind"))) };
                    if (seg.Length == 1 && m == "POST") return CreateSim(q.JsonBody);
                    if (seg.Length == 3 && m == "POST")
                    {
                        var err = Engine.Instance.Action(seg[1], seg[2]);
                        return err == null ? Resp.J(Json.Ok()) : Resp.Error(400, err);
                    }
                    break;

                case "settings":
                    if (m == "GET") return Resp.J(Settings.D);
                    if (m == "POST")
                    {
                        var b = q.JsonBody;
                        Settings.D.autoResume = Json.Bool(b, "autoResume", Settings.D.autoResume);
                        Settings.D.startWithWindows = Json.Bool(b, "startWithWindows", Settings.D.startWithWindows);
                        Settings.D.notifications = Json.Bool(b, "notifications", Settings.D.notifications);
                        Settings.Save();
                        return Resp.J(Settings.D);
                    }
                    break;

                case "dll":
                    if (seg.Length == 2 && seg[1] == "rescan" && m == "POST")
                    {
                        SteamApiDll.Ensure(true);
                        return Resp.J(Status());
                    }
                    break;

                case "backup":
                    if (seg.Length == 2 && m == "POST" && (seg[1] == "export" || seg[1] == "import"))
                    {
                        string err;
                        Dictionary<string, object> r;
                        if (seg[1] == "export")
                        {
                            var drafts = new Dictionary<string, string>();
                            var body = q.JsonBody;
                            var d = body.ContainsKey("drafts") ? body["drafts"] as Dictionary<string, object> : null;
                            if (d != null) foreach (var kv in d) if (kv.Value is string) drafts[kv.Key] = (string)kv.Value;
                            r = Backup.Export(drafts, out err);
                        }
                        else r = Backup.Import(out err);
                        return r == null ? Resp.Error(400, err) : Resp.J(r);
                    }
                    break;

                case "open-data":
                    if (m == "POST") { try { Process.Start("explorer.exe", "\"" + Program.DataDir + "\""); } catch { } return Resp.J(Json.Ok()); }
                    break;
            }
            return Resp.Error(404, "not found");
        }

        static object Status()
        {
            uint acct = SteamEnv.AccountId();
            return new Dictionary<string, object>
            {
                { "steamRunning", SteamEnv.IsSteamRunning() },
                { "steamPath", SteamEnv.SteamPath },
                { "accountId", acct },
                { "steamId64", acct == 0 ? "" : (SteamEnv.SteamId64Base + acct).ToString() },
                { "persona", SteamEnv.PersonaName(acct) },
                { "dllReady", SteamApiDll.DllPath != null },
                { "dllStatus", SteamApiDll.Status },
                { "dllSource", SteamApiDll.Source },
                { "dataDir", Program.DataDir },
                { "running", Engine.Instance.RunningCount },
                { "version", Program.Version },
            };
        }

        static Resp AddGame(Dictionary<string, object> b)
        {
            uint id = (uint)Json.Num(b, "appid", 0);
            if (id == 0) return Resp.Error(400, "Geçerli bir AppID gir");
            if (!Settings.D.extraApps.Contains(id)) { Settings.D.extraApps.Add(id); Settings.Save(); }
            return Resp.J(Library.GetGames(true));
        }

        static string Icon(uint appid, string file) { return string.IsNullOrEmpty(file) ? null : IconBase + appid + "/" + file; }

        // last known unlock state per game, so lists can be shown instantly before Steam answers
        static string StateFile(uint appid) { return Path.Combine(Program.DataDir, "cache", "ach_" + appid + ".json"); }

        static Dictionary<string, object> LoadState(uint appid)
        {
            try { var f = StateFile(appid); return File.Exists(f) ? Json.Obj(File.ReadAllText(f, Encoding.UTF8)) : null; } catch { return null; }
        }

        static void SaveState(uint appid, List<Dictionary<string, object>> items)
        {
            try
            {
                var map = new Dictionary<string, object>();
                foreach (var d in items) map[Json.Str(d, "id")] = new object[] { Json.Bool(d, "achieved", false), (long)Json.Num(d, "unlockTime", 0) };
                Directory.CreateDirectory(Path.GetDirectoryName(StateFile(appid)));
                File.WriteAllText(StateFile(appid), Json.Write(map), Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>Instant list from the local schema + last known state (no Steam connection).</summary>
        static Resp QuickAchievements(uint appid)
        {
            var schema = Library.ReadSchema(appid);
            var pct = Library.CachedPercents(appid);
            var state = LoadState(appid);
            var items = new List<Dictionary<string, object>>();
            if (schema != null)
                foreach (var sa in schema.achs)
                {
                    double pv;
                    object achieved = null, time = 0L;
                    object st;
                    var arr = state != null && state.TryGetValue(sa.id, out st) ? st as System.Collections.IList : null;
                    if (arr != null && arr.Count == 2) { achieved = arr[0] is bool ? arr[0] : null; time = arr[1]; }
                    items.Add(new Dictionary<string, object>
                    {
                        { "id", sa.id }, { "name", sa.name }, { "desc", sa.desc }, { "hidden", sa.hidden },
                        { "achieved", achieved }, { "unlockTime", time },
                        { "icon", Icon(appid, sa.icon) }, { "iconGray", Icon(appid, sa.iconGray) },
                        { "percent", pct.TryGetValue(sa.id, out pv) ? (object)pv : null },
                    });
                }
            return Resp.J(new Dictionary<string, object>
            {
                { "appid", appid }, { "live", false }, { "quick", true }, { "error", null },
                { "playtime", Library.Playtime(appid) }, { "achievements", items },
            });
        }

        static Resp Achievements(uint appid)
        {
            // global percentages are fetched while the Steam connection is being made
            Dictionary<string, double> pct = null;
            var pctThread = new System.Threading.Thread(() => { pct = Library.GlobalPercents(appid); }) { IsBackground = true };
            pctThread.Start();
            string err;
            var res = Engine.Instance.WithWorker(appid, w => w.Send("list", 30000), out err);
            if (res != null && !Json.IsOk(res)) err = Json.Str(res, "error");
            var schema = Library.ReadSchema(appid);
            pctThread.Join(7000);
            if (pct == null) pct = new Dictionary<string, double>();
            var smap = new Dictionary<string, SchemaAch>();
            if (schema != null) foreach (var a in schema.achs) smap[a.id] = a;

            var items = new List<Dictionary<string, object>>();
            bool live = Json.IsOk(res);
            if (live)
            {
                foreach (var o in Json.Arr(res, "achievements"))
                {
                    var d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    var id = Json.Str(d, "id");
                    SchemaAch sa;
                    smap.TryGetValue(id, out sa);
                    if (string.IsNullOrEmpty(Json.Str(d, "name")) && sa != null) d["name"] = sa.name;
                    if (string.IsNullOrEmpty(Json.Str(d, "desc")) && sa != null) d["desc"] = sa.desc;
                    d["icon"] = sa != null ? Icon(appid, sa.icon) : null;
                    d["iconGray"] = sa != null ? Icon(appid, sa.iconGray) : null;
                    double pv;
                    d["percent"] = pct.TryGetValue(id, out pv) ? (object)pv : null;
                    items.Add(d);
                }
            }
            else if (schema != null)
            {
                foreach (var sa in schema.achs)
                {
                    double pv;
                    items.Add(new Dictionary<string, object>
                    {
                        { "id", sa.id }, { "name", sa.name }, { "desc", sa.desc }, { "hidden", sa.hidden },
                        { "achieved", null }, { "unlockTime", 0 },
                        { "icon", Icon(appid, sa.icon) }, { "iconGray", Icon(appid, sa.iconGray) },
                        { "percent", pct.TryGetValue(sa.id, out pv) ? (object)pv : null },
                    });
                }
            }
            if (live) SaveState(appid, items);
            return Resp.J(new Dictionary<string, object>
            {
                { "appid", appid },
                { "live", live },
                { "error", live ? null : err },
                { "playtime", Library.Playtime(appid) },
                { "achievements", items },
            });
        }

        static Resp SetAch(uint appid, string verb, Dictionary<string, object> b)
        {
            var ids = Json.Arr(b, "ids").Select(x => Convert.ToString(x)).Where(x => !string.IsNullOrEmpty(x)).ToList();
            if (ids.Count == 0) return Resp.Error(400, "Başarım seçilmedi");
            string err;
            var results = new List<object>();
            // several achievements: one command and one save on Steam's side instead of one per achievement
            bool batch = ids.Count > 1 && ids.All(x => x.IndexOfAny(new[] { ' ', '\t', '\r', '\n' }) < 0);
            var res = Engine.Instance.WithWorker(appid, w =>
            {
                if (batch)
                {
                    var r = w.Send(verb + "many " + string.Join(" ", ids), 20000 + ids.Count * 100);
                    if (Json.IsOk(r)) { results.AddRange(Json.Arr(r, "results")); return Json.Ok(); }
                    foreach (var id in ids) { var e = Json.Err(Json.Str(r, "error") ?? "bilinmeyen hata"); e["id"] = id; results.Add(e); }
                    return Json.Ok();
                }
                foreach (var id in ids)
                {
                    var r = w.Send(verb + " " + id, 20000);
                    r["id"] = id;
                    results.Add(r);
                }
                return Json.Ok();
            }, out err);
            if (res == null) return Resp.Error(409, err ?? "Steam'e bağlanılamadı");
            return Resp.J(new Dictionary<string, object> { { "results", results } });
        }

        static Resp CreateSim(Dictionary<string, object> b)
        {
            uint appid = (uint)Json.Num(b, "appid", 0);
            if (appid == 0) return Resp.Error(400, "Oyun seçilmedi");
            string kind = Json.Str(b, "kind") == "time" ? "time" : "plan";
            string mode = kind == "plan" && Json.Str(b, "mode") == "silent" ? "silent" : "online";
            double durMin = Json.Num(b, "duration", 0);
            string active = Engine.Instance.ActiveKind(appid);
            if (active != null)
                return Resp.Error(409, active == "time"
                    ? "Bu oyun Game Time Manager'da zaten çalışıyor"
                    : "Bu oyun için Manager Plan'da aktif bir plan var");

            var sim = new Sim { appid = appid, kind = kind, mode = mode, name = Json.Str(b, "name") ?? ("App " + appid), startPlaytime = Library.Playtime(appid) };
            if (kind == "time")
            {
                if (durMin < 0) durMin = 0; // 0 = until stopped
                if (durMin > 24 * 60 * 365) return Resp.Error(400, "Süre çok uzun");
                sim.duration = durMin * 60;
                return Resp.J(Engine.Instance.Create(sim));
            }
            double maxAt = 0;
            foreach (var o in Json.Arr(b, "schedule"))
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                var id = Json.Str(d, "id");
                double at = Json.Num(d, "at", -1);
                if (string.IsNullOrEmpty(id) || at < 0) continue;
                sim.schedule.Add(new SimAch { id = id, name = Json.Str(d, "name"), icon = Json.Str(d, "icon"), at = at * 60 });
                maxAt = Math.Max(maxAt, at);
            }
            sim.schedule = sim.schedule.OrderBy(a => a.at).ToList();
            if (mode == "online")
            {
                if (durMin <= 0) return Resp.Error(400, "Oynama süresi sıfırdan büyük olmalı");
                if (maxAt > durMin) return Resp.Error(400, "Bazı başarımların zamanı plan süresini aşıyor");
            }
            else
            {
                if (sim.schedule.Count == 0) return Resp.Error(400, "Gizli modda en az bir başarım planlamalısın");
                durMin = Math.Max(durMin, maxAt);
                if (durMin <= 0) durMin = 1;
            }
            if (durMin > 24 * 60 * 365) return Resp.Error(400, "Süre çok uzun");
            sim.duration = durMin * 60;
            return Resp.J(Engine.Instance.Create(sim));
        }
    }
}
