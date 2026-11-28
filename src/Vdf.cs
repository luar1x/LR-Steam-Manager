using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace LRSteamManager
{
    /// <summary>Valve KeyValues node (text VDF, binary KV, appinfo.vdf).</summary>
    public class KV
    {
        public string Key;
        public string Value;
        public List<KV> Children = new List<KV>();

        public KV this[string k]
        {
            get
            {
                foreach (var c in Children)
                    if (string.Equals(c.Key, k, StringComparison.OrdinalIgnoreCase)) return c;
                return null;
            }
        }

        public string Str(string k) { var c = this[k]; return c == null ? null : c.Value; }

        public KV Path(params string[] keys)
        {
            KV cur = this;
            foreach (var k in keys) { if (cur == null) return null; cur = cur[k]; }
            return cur;
        }

        // ---------- text VDF ----------
        public static KV ParseText(string t)
        {
            var root = new KV { Key = "" };
            var stack = new Stack<KV>();
            stack.Push(root);
            int i = 0;
            string pendingKey = null;
            while (i < t.Length)
            {
                char c = t[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '/' && i + 1 < t.Length && t[i + 1] == '/') { while (i < t.Length && t[i] != '\n') i++; continue; }
                if (c == '{')
                {
                    var n = new KV { Key = pendingKey ?? "" };
                    stack.Peek().Children.Add(n);
                    stack.Push(n);
                    pendingKey = null; i++; continue;
                }
                if (c == '}')
                {
                    if (stack.Count > 1) stack.Pop();
                    pendingKey = null; i++; continue;
                }
                string tok;
                if (c == '"')
                {
                    var sb = new StringBuilder();
                    i++;
                    while (i < t.Length && t[i] != '"')
                    {
                        if (t[i] == '\\' && i + 1 < t.Length)
                        {
                            i++;
                            char e = t[i];
                            sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e);
                        }
                        else sb.Append(t[i]);
                        i++;
                    }
                    i++;
                    tok = sb.ToString();
                }
                else
                {
                    int s = i;
                    while (i < t.Length && !char.IsWhiteSpace(t[i]) && t[i] != '{' && t[i] != '}' && t[i] != '"') i++;
                    tok = t.Substring(s, i - s);
                    if (tok.StartsWith("[")) continue; // conditional like [$WIN32] – ignore
                }
                if (pendingKey == null) pendingKey = tok;
                else { stack.Peek().Children.Add(new KV { Key = pendingKey, Value = tok }); pendingKey = null; }
            }
            return root;
        }

        // ---------- binary KV ----------
        public static KV ParseBinary(byte[] d)
        {
            int p = 0;
            var root = new KV { Key = "" };
            ReadBin(d, ref p, root, null);
            return root;
        }

        internal static void ReadBin(byte[] d, ref int p, KV parent, string[] table)
        {
            while (p < d.Length)
            {
                byte type = d[p++];
                if (type == 0x08 || type == 0x0B) return;
                string key;
                if (table != null)
                {
                    int idx = BitConverter.ToInt32(d, p); p += 4;
                    key = (idx >= 0 && idx < table.Length) ? table[idx] : "";
                }
                else key = ReadCStr(d, ref p);
                var n = new KV { Key = key };
                switch (type)
                {
                    case 0x00: ReadBin(d, ref p, n, table); break;
                    case 0x01: n.Value = ReadCStr(d, ref p); break;
                    case 0x02: n.Value = BitConverter.ToInt32(d, p).ToString(CultureInfo.InvariantCulture); p += 4; break;
                    case 0x03: n.Value = BitConverter.ToSingle(d, p).ToString(CultureInfo.InvariantCulture); p += 4; break;
                    case 0x04:
                    case 0x06: n.Value = BitConverter.ToUInt32(d, p).ToString(CultureInfo.InvariantCulture); p += 4; break;
                    case 0x05:
                        {
                            int s = p;
                            while (p + 1 < d.Length && (d[p] != 0 || d[p + 1] != 0)) p += 2;
                            n.Value = Encoding.Unicode.GetString(d, s, p - s);
                            p += 2;
                            break;
                        }
                    case 0x07: n.Value = BitConverter.ToUInt64(d, p).ToString(CultureInfo.InvariantCulture); p += 8; break;
                    case 0x0A: n.Value = BitConverter.ToInt64(d, p).ToString(CultureInfo.InvariantCulture); p += 8; break;
                    default: throw new InvalidDataException("Bilinmeyen KV tipi " + type);
                }
                parent.Children.Add(n);
            }
        }

        internal static string ReadCStr(byte[] d, ref int p)
        {
            int s = p;
            while (p < d.Length && d[p] != 0) p++;
            string r = Encoding.UTF8.GetString(d, s, p - s);
            p++;
            return r;
        }
    }

    /// <summary>Reads Steam's appcache/appinfo.vdf (v27/v28/v29) for app names and types.</summary>
    static class AppInfoReader
    {
        public class Info { public string Name; public string Type; }

        public static Dictionary<uint, Info> Read(string path, HashSet<uint> want)
        {
            var res = new Dictionary<uint, Info>();
            if (!File.Exists(path)) return res;
            byte[] d;
            try { d = File.ReadAllBytes(path); } catch { return res; }
            if (d.Length < 16) return res;
            uint magic = BitConverter.ToUInt32(d, 0);
            int p;
            string[] table = null;
            int headerLen;
            if (magic == 0x07564429)
            {
                long off = BitConverter.ToInt64(d, 8);
                p = 16;
                headerLen = 60;
                try { table = ReadTable(d, off); } catch { return res; }
            }
            else if (magic == 0x07564428) { p = 8; headerLen = 60; }
            else if (magic == 0x07564427) { p = 8; headerLen = 40; }
            else return res;

            while (p + 8 <= d.Length)
            {
                uint appid = BitConverter.ToUInt32(d, p); p += 4;
                if (appid == 0) break;
                uint size = BitConverter.ToUInt32(d, p); p += 4;
                int end = p + (int)size;
                if (end > d.Length || end < p) break;
                if (want == null || want.Contains(appid))
                {
                    try
                    {
                        int kp = p + headerLen;
                        var root = new KV();
                        KV.ReadBin(d, ref kp, root, table);
                        var common = root.Path("appinfo", "common");
                        if (common != null)
                            res[appid] = new Info { Name = common.Str("name"), Type = (common.Str("type") ?? "").ToLowerInvariant() };
                    }
                    catch { }
                }
                p = end;
            }
            return res;
        }

        static string[] ReadTable(byte[] d, long off)
        {
            int p = (int)off;
            uint count = BitConverter.ToUInt32(d, p); p += 4;
            var t = new string[count];
            for (uint i = 0; i < count; i++) t[i] = KV.ReadCStr(d, ref p);
            return t;
        }
    }
}
