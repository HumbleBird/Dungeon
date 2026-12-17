using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>다국어. 코드의 한국어 문구가 곧 키이고, 그리기 직전에 번역한다 (Resources/DungeonDice/Loc/loc.txt: ko⇥en⇥ja⇥zh-CN⇥zh-TW).
    /// 번역이 없는 문구는 한국어 그대로 나온다. {0} {1} 자리는 숫자 등 값이 들어가는 곳.</summary>
    public static class Loc
    {
        public static readonly string[] Codes = { "ko", "en", "ja", "zh-CN", "zh-TW" };
        public static readonly string[] Names = { "한국어", "English", "日本語", "简体中文", "繁體中文" };

        class Tpl { public string Anchor; public Regex Re; public string Pattern; public string[] Tr; }

        static int lang = -1;
        static bool loaded;
        static readonly Dictionary<string, string[]> exact = new Dictionary<string, string[]>();
        static readonly List<Tpl> tpls = new List<Tpl>();
        static List<KeyValuePair<string, string[]>> frags;
        static readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        static readonly Regex tagRe = new Regex("(<[^>]+>)", RegexOptions.Compiled);
        static readonly Regex phRe = new Regex(@"\{(\d+)\}", RegexOptions.Compiled);

        public static int Lang
        {
            get
            {
                if (lang < 0) lang = Mathf.Clamp(PlayerPrefs.GetInt("dd.lang", Detect()), 0, Codes.Length - 1);
                return lang;
            }
            set { lang = Mathf.Clamp(value, 0, Codes.Length - 1); PlayerPrefs.SetInt("dd.lang", lang); cache.Clear(); }
        }

        public static void Cycle() => Lang = (Lang + 1) % Codes.Length;

        static int Detect() => Application.systemLanguage switch
        {
            SystemLanguage.Korean => 0,
            SystemLanguage.Japanese => 2,
            SystemLanguage.Chinese or SystemLanguage.ChineseSimplified => 3,
            SystemLanguage.ChineseTraditional => 4,
            _ => 1,
        };

        static bool HasHangul(string s) { foreach (var c in s) if (c >= 0xAC00 && c <= 0xD7A3) return true; return false; }

        static void Load()
        {
            loaded = true;
            var ta = Resources.Load<TextAsset>("DungeonDice/Loc/loc");
            if (ta == null) return;
            foreach (var raw in ta.text.Split('\n'))
            {
                var p = raw.TrimEnd('\r').Split('\t');
                if (p.Length < 5 || p[0].Length == 0) continue;
                var tr = new[] { p[1], p[2], p[3], p[4] };
                if (phRe.IsMatch(p[0]))
                {
                    // 가장 긴 고정 문구를 닻으로 삼아, 그 문구가 들어 있는 줄만 정규식을 시험한다
                    string anchor = ""; foreach (var seg in phRe.Split(p[0])) if (seg.Length > anchor.Length && HasHangul(seg)) anchor = seg;
                    var sb = new StringBuilder("^"); int last = 0;
                    foreach (Match m in phRe.Matches(p[0])) { sb.Append(Regex.Escape(p[0].Substring(last, m.Index - last))).Append("(.*?)"); last = m.Index + m.Length; }
                    sb.Append(Regex.Escape(p[0].Substring(last))).Append('$');
                    tpls.Add(new Tpl { Anchor = anchor, Pattern = sb.ToString(), Tr = tr });
                }
                else exact[p[0]] = tr;
            }
            frags = new List<KeyValuePair<string, string[]>>();
            foreach (var kv in exact) if (kv.Key.Length >= 2) frags.Add(kv);
            frags.Sort((a, b) => b.Key.Length.CompareTo(a.Key.Length));
        }

        public static string T(string s)
        {
            if (string.IsNullOrEmpty(s) || Lang == 0 || !HasHangul(s)) return s;
            if (cache.TryGetValue(s, out var hit)) return hit;
            if (!loaded) Load();
            if (cache.Count > 6000) cache.Clear();   // 매 프레임 바뀌는 문구가 쌓이지 않게
            var ls = s.Split('\n');
            for (int i = 0; i < ls.Length; i++) ls[i] = Line(ls[i]);
            return cache[s] = string.Join("\n", ls);
        }

        static string Line(string line)
        {
            if (!HasHangul(line)) return line;
            string t = line.Trim();
            string r = Whole(t);
            if (r != null) return line.Replace(t, r);
            // 태그(<color=...>)로 쪼개 조각마다 번역
            var parts = tagRe.Split(line);
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].StartsWith("<") || !HasHangul(parts[i])) continue;
                string seg = parts[i].Trim();
                string w = Whole(seg);
                if (w == null)
                {
                    w = seg;
                    foreach (var kv in frags) if (w.Contains(kv.Key)) w = w.Replace(kv.Key, kv.Value[Lang - 1]);
                }
                parts[i] = parts[i].Replace(seg, w);
            }
            return string.Concat(parts);
        }

        static string Whole(string t)
        {
            if (exact.TryGetValue(t, out var tr)) return tr[Lang - 1];
            foreach (var p in tpls)
            {
                if (!t.Contains(p.Anchor)) continue;
                p.Re ??= new Regex(p.Pattern, RegexOptions.Singleline);
                var m = p.Re.Match(t);
                if (m.Success) return phRe.Replace(p.Tr[Lang - 1], x => { int g = int.Parse(x.Groups[1].Value) + 1; return g < m.Groups.Count ? T(m.Groups[g].Value) : x.Value; });
            }
            return null;
        }
    }

    /// <summary>GUI.Label / GUI.Button 대신 쓰면 문구가 현재 언어로 번역된다.</summary>
    public static class LocGUI
    {
        public static void Label(Rect r, string s) => GUI.Label(r, Loc.T(s));
        public static void Label(Rect r, string s, GUIStyle st) => GUI.Label(r, Loc.T(s), st);
        public static void Label(Rect r, GUIContent c, GUIStyle st) => GUI.Label(r, c, st);
        public static void Label(Rect r, GUIContent c) => GUI.Label(r, c);
        public static void Label(Rect r, Texture t) => GUI.Label(r, t);
        public static bool Button(Rect r, string s) => GUI.Button(r, Loc.T(s));
        public static bool Button(Rect r, string s, GUIStyle st) => GUI.Button(r, Loc.T(s), st);
        public static bool Button(Rect r, GUIContent c, GUIStyle st) => GUI.Button(r, c, st);
        public static bool Button(Rect r, GUIContent c) => GUI.Button(r, c);
        public static bool Button(Rect r, Texture t, GUIStyle st) => GUI.Button(r, t, st);
        public static bool Button(Rect r, Texture t) => GUI.Button(r, t);
    }
}
