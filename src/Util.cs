using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace LRSteamManager
{
    static class Json
    {
        static JavaScriptSerializer Ser()
        {
            var s = new JavaScriptSerializer();
            s.MaxJsonLength = int.MaxValue;
            s.RecursionLimit = 256;
            return s;
        }

        public static string Write(object o) { return Ser().Serialize(o); }

        public static T Read<T>(string s) { return Ser().Deserialize<T>(s); }

        public static Dictionary<string, object> Obj(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return new Dictionary<string, object>();
            var d = Ser().DeserializeObject(s) as Dictionary<string, object>;
            return d ?? new Dictionary<string, object>();
        }

        public static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v != null) return Convert.ToString(v, CultureInfo.InvariantCulture);
            return null;
        }

        public static double Num(Dictionary<string, object> d, string k, double def)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { }
            }
            return def;
        }

        public static bool Bool(Dictionary<string, object> d, string k, bool def)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v is bool) return (bool)v;
            return def;
        }

        public static List<object> Arr(Dictionary<string, object> d, string k)
        {
            var l = new List<object>();
            object v;
            if (d != null && d.TryGetValue(k, out v) && v != null && !(v is string))
            {
                var e = v as IEnumerable;
                if (e != null) foreach (var x in e) l.Add(x);
            }
            return l;
        }

        public static Dictionary<string, object> Ok() { var d = new Dictionary<string, object>(); d["ok"] = true; return d; }

        public static Dictionary<string, object> Err(string msg)
        {
            var d = new Dictionary<string, object>();
            d["ok"] = false;
            d["error"] = msg;
            return d;
        }

        public static bool IsOk(Dictionary<string, object> d) { return d != null && Bool(d, "ok", false); }
    }

    static class Log
    {
        static readonly object L = new object();
        static string path;

        public static void Init()
        {
            path = Path.Combine(Program.DataDir, "log.txt");
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length > 2000000)
                    File.Delete(path);
            }
            catch { }
        }

        public static void Write(string msg)
        {
            if (path == null) return;
            lock (L)
            {
                try { File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine, Encoding.UTF8); }
                catch { }
            }
        }
    }

    static class Time
    {
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static long Unix() { return (long)(DateTime.UtcNow - Epoch).TotalSeconds; }

        public static string Dur(double seconds)
        {
            long s = (long)Math.Max(0, seconds);
            long h = s / 3600, m = (s % 3600) / 60;
            if (h > 0) return h + " sa " + m.ToString("00") + " dk";
            return m + " dk";
        }
    }
}
