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
                    // "{0}장"처럼 한 글자짜리 닻은 "등장" 같은 낱말에 걸리지 않게 숫자만 받는다
                    string slot = anchor.Trim().Length == 1 && p[0].IndexOf(' ') < 0 ? "([^가-힣]*?)" : "(.*?)";
                    var sb = new StringBuilder("^"); int last = 0;
                    foreach (Match m in phRe.Matches(p[0])) { sb.Append(Regex.Escape(p[0].Substring(last, m.Index - last))).Append(slot); last = m.Index + m.Length; }
                    sb.Append(Regex.Escape(p[0].Substring(last))).Append('$');
                    tpls.Add(new Tpl { Anchor = anchor, Pattern = sb.ToString(), Tr = tr });
                }
                else exact[p[0]] = tr;
            }
            frags = new List<KeyValuePair<string, string[]>>();
            foreach (var kv in exact) if (kv.Key.Length >= 2) frags.Add(kv);
            frags.Sort((a, b) => b.Key.Length.CompareTo(a.Key.Length));
        }

        /// <summary>번역 + 바꾼 조작키 반영.</summary>
        public static string T(string s) => KeyBinds.Hint(s, Tr(s));

        static string Tr(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            if (Lang == 0) return Josa(s);
            if (!HasHangul(s)) return s;
            if (cache.TryGetValue(s, out var hit)) return hit;
            if (!loaded) Load();
            if (cache.Count > 6000) cache.Clear();   // 매 프레임 바뀌는 문구가 쌓이지 않게
            var ls = s.Split('\n');
            for (int i = 0; i < ls.Length; i++) ls[i] = Line(ls[i]);
            return cache[s] = string.Join("\n", ls);
        }

        // ── 한국어 조사: "검을(를)"처럼 적어 둔 것을 앞 글자의 받침에 맞게 고른다 (문구 자체는 번역 키라서 그리기 직전에)
        static readonly Regex josaRe = new Regex(@"([^\s<>])((?:<[^>]+>|[)\]'""’”])*)(을\(를\)|이\(가\)|은\(는\)|와\(과\)|과\(와\)|\(으\)로)", RegexOptions.Compiled);

        public static string Josa(string s)
        {
            if (s.IndexOf("(를)", System.StringComparison.Ordinal) < 0 && s.IndexOf("(가)", System.StringComparison.Ordinal) < 0 && s.IndexOf("(는)", System.StringComparison.Ordinal) < 0 &&
                s.IndexOf("(과)", System.StringComparison.Ordinal) < 0 && s.IndexOf("(와)", System.StringComparison.Ordinal) < 0 && s.IndexOf("(으)", System.StringComparison.Ordinal) < 0) return s;
            return josaRe.Replace(s, m =>
            {
                int f = Final(m.Groups[1].Value[0]);
                string j = m.Groups[3].Value;
                bool has = f > 0;
                string pick = j == "(으)로" ? (has && f != 8 ? "으로" : "로")   // ㄹ 받침은 '로'
                    : j[0] == '을' ? (has ? "을" : "를") : j[0] == '이' ? (has ? "이" : "가") : j[0] == '은' ? (has ? "은" : "는") : (has ? "과" : "와");
                return m.Groups[1].Value + m.Groups[2].Value + pick;
            });
        }

        /// <summary>글자의 받침 번호 (0 = 없음, 8 = ㄹ). 숫자와 알파벳은 읽는 소리대로.</summary>
        static int Final(char c)
        {
            if (c >= 0xAC00 && c <= 0xD7A3) return (c - 0xAC00) % 28;
            if ("178lrLR".IndexOf(c) >= 0) return 8;
            return "036mnMN".IndexOf(c) >= 0 ? 1 : 0;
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
                if (m.Success) return phRe.Replace(p.Tr[Lang - 1], x => { int g = int.Parse(x.Groups[1].Value) + 1; return g < m.Groups.Count ? Tr(m.Groups[g].Value) : x.Value; });
            }
            return null;
        }
    }

    /// <summary>GUI.Label / GUI.Button 대신 쓰면 문구가 현재 언어로 번역된다.</summary>
    public static class LocGUI
    {
        public static void Label(Rect r, string s) => GUI.Label(r, UiSkin.Tone(Loc.T(s)));
        public static void Label(Rect r, string s, GUIStyle st) => GUI.Label(Roomy(r, st), UiSkin.Tone(Loc.T(s)), st);

        /// <summary>한 줄 높이보다 낮은 칸은 위아래로 늘려 글자 아래쪽이 잘리지 않게 한다.</summary>
        public static Rect Roomy(Rect r, GUIStyle st)
        {
            float need = st.lineHeight + 3f - r.height;
            if (need <= 0f) return r;
            return st.wordWrap ? new Rect(r.x, r.y, r.width, r.height + need) : new Rect(r.x, r.y - need / 2f, r.width, r.height + need);
        }

        /// <summary>칸을 넘치면 글자 크기를 줄여서 그린다. wordWrap 스타일은 높이, 아니면 폭에 맞춘다.</summary>
        public static void Fit(Rect r, string s, GUIStyle st, int min = 8)
        {
            fit.text = UiSkin.Tone(Loc.T(s));
            int fs = st.fontSize;
            while (st.fontSize > min && (st.wordWrap ? st.CalcHeight(fit, r.width) > r.height + 0.5f : st.CalcSize(fit).x > r.width)) st.fontSize--;
            GUI.Label(Roomy(r, st), fit, st);
            st.fontSize = fs;
        }
        static readonly GUIContent fit = new GUIContent();

        public static void Label(Rect r, GUIContent c, GUIStyle st) => GUI.Label(r, c, st);
        public static void Label(Rect r, GUIContent c) => GUI.Label(r, c);
        public static void Label(Rect r, Texture t) => GUI.Label(r, t);
        public static bool Button(Rect r, string s) => GUI.Button(r, UiSkin.Tone(Loc.T(s)));
        public static bool Button(Rect r, string s, GUIStyle st) => GUI.Button(r, UiSkin.Tone(Loc.T(s)), st);
        public static bool Button(Rect r, GUIContent c, GUIStyle st) => GUI.Button(r, c, st);
        public static bool Button(Rect r, GUIContent c) => GUI.Button(r, c);
        public static bool Button(Rect r, Texture t, GUIStyle st) => GUI.Button(r, t, st);
        public static bool Button(Rect r, Texture t) => GUI.Button(r, t);
    }
}
