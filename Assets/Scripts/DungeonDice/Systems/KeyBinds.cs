using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>바꿀 수 있는 조작. 저장에 이름을 쓰므로 이름은 바꾸지 말 것.</summary>
    public enum KeyAct
    {
        CamUp, CamDown, CamLeft, CamRight, RotateLeft, RotateRight,
        Roll, Skill1, Skill2, Skill3, Skill4, NextUnit, CancelOrder, EndTurn,
        Guard, Rest, Ambush, Normal, Vigil, Lock, Skip, Disarm, Push,
        Items, Upkeep, Speed, AutoPass, QuickSave, QuickLoad,
    }

    public enum KeyCat { Camera, Unit, Stance, System, Fixed }

    /// <summary>조작 하나의 설명 (설정 → 조작키 화면에 나온다).</summary>
    public class KeyInfo
    {
        public string Id, Name, Short, Desc;
        public KeyCat Cat;
        public KeyAct? Act;      // null = 바꿀 수 없는 고정 조작
        public int Default;
    }

    /// <summary>
    /// 조작키 배정. 키는 정수 하나로 다룬다: 키보드 = Key 값, 마우스 버튼 = MouseBase + 번호 (3 휠, 4 · 5 옆 버튼).
    /// 기본값과 다른 것만 PlayerPrefs에 저장한다. Esc · 숫자 · Ctrl · Alt · Shift · 방향키는 고정.
    /// </summary>
    public static class KeyBinds
    {
        const string Pref = "dd.keys";
        public const int MouseBase = 1000;

        public static readonly KeyInfo[] All =
        {
            A(KeyAct.CamUp, Key.W, KeyCat.Camera, "카메라 위로", "위로", "누르고 있으면 화면이 위쪽으로 움직입니다. 방향키 ↑도 같습니다."),
            A(KeyAct.CamDown, Key.S, KeyCat.Camera, "카메라 아래로", "아래로", "누르고 있으면 화면이 아래쪽으로 움직입니다. 방향키 ↓도 같습니다."),
            A(KeyAct.CamLeft, Key.A, KeyCat.Camera, "카메라 왼쪽으로", "왼쪽", "누르고 있으면 화면이 왼쪽으로 움직입니다. 방향키 ←도 같습니다."),
            A(KeyAct.CamRight, Key.D, KeyCat.Camera, "카메라 오른쪽으로", "오른쪽", "누르고 있으면 화면이 오른쪽으로 움직입니다. 방향키 →도 같습니다."),
            A(KeyAct.RotateLeft, Key.Z, KeyCat.Camera, "왼쪽으로 돌려 보기", "왼 회전", "던전을 왼쪽으로 90도 돌려 봅니다. 벽 뒤를 볼 때 씁니다."),
            A(KeyAct.RotateRight, Key.C, KeyCat.Camera, "오른쪽으로 돌려 보기", "오른 회전", "던전을 오른쪽으로 90도 돌려 봅니다. 벽 뒤를 볼 때 씁니다."),

            A(KeyAct.Roll, Key.Space, KeyCat.Unit, "주사위 굴리기", "주사위", "선택한 유닛의 주사위를 굴립니다. 나온 눈만큼 AP를 얻어 움직이고 공격합니다."),
            A(KeyAct.Skill1, Key.Q, KeyCat.Unit, "기술 1 (일반 공격)", "기술 1", "첫 번째 기술을 고릅니다. 그다음 색이 칠해진 칸이나 적을 클릭합니다."),
            A(KeyAct.Skill2, Key.E, KeyCat.Unit, "기술 2", "기술 2", "두 번째 기술을 고릅니다. 그다음 색이 칠해진 칸이나 대상을 클릭합니다."),
            A(KeyAct.Skill3, Key.F, KeyCat.Unit, "기술 3", "기술 3", "세 번째 기술을 고릅니다. 그다음 색이 칠해진 칸이나 대상을 클릭합니다."),
            A(KeyAct.Skill4, Key.R, KeyCat.Unit, "기술 4 / 설치 회전", "기술 4", "네 번째 기술을 고릅니다. 유닛이나 건물 카드를 놓는 중에는 놓을 방향을 돌립니다."),
            A(KeyAct.NextUnit, Key.Tab, KeyCat.Unit, "다음 유닛", "다음", "아직 행동할 수 있는 다음 아군을 고릅니다."),
            A(KeyAct.CancelOrder, Key.Backspace, KeyCat.Unit, "예약 취소", "예약 취소", "선택한 유닛에게 예약해 둔 이동이나 공격을 취소합니다."),
            A(KeyAct.EndTurn, Key.Enter, KeyCat.Unit, "턴 종료", "턴 종료", "내 턴을 끝냅니다. 아직 행동하지 않은 유닛이 있으면 한 번 더 묻습니다."),

            A(KeyAct.Guard, Key.G, KeyCat.Stance, "방어", "방어", "막는 자세를 잡아 받는 피해를 줄입니다."),
            A(KeyAct.Rest, Key.V, KeyCat.Stance, "휴식", "휴식", "이번 턴을 쉬고 HP와 MP를 회복합니다."),
            A(KeyAct.Ambush, Key.B, KeyCat.Stance, "매복", "매복", "적이 못 보는 곳에 숨어 있다가 다가온 적을 먼저 칩니다. 궁수와 도적 계열만 쓸 수 있습니다."),
            A(KeyAct.Normal, Key.N, KeyCat.Stance, "일반 태세", "일반", "방어 · 휴식 · 매복을 풀고 보통 자세로 돌아갑니다."),
            A(KeyAct.Vigil, Key.K, KeyCat.Stance, "경계", "경계", "풀 때까지 그 자리를 지킵니다. 공격을 받으면 다음 내 턴에 스스로 반격합니다."),
            A(KeyAct.Lock, Key.L, KeyCat.Stance, "잠금", "잠금", "풀 때까지 이 유닛은 매 턴 행동을 마친 것으로 봅니다. 지금 자세는 그대로 유지합니다."),
            A(KeyAct.Skip, Key.X, KeyCat.Stance, "행동 넘기기", "넘기기", "남은 AP를 버리고 이 유닛의 행동을 끝냅니다."),
            A(KeyAct.Disarm, Key.T, KeyCat.Stance, "함정 해제", "함정", "옆 칸의 함정을 해제합니다. 실패하면 피해를 두 배로 받습니다."),
            A(KeyAct.Push, Key.P, KeyCat.Stance, "상자 밀기", "밀기", "옆 칸의 상자를 반대쪽으로 한 칸 밉니다."),

            A(KeyAct.Items, Key.I, KeyCat.System, "카드 / 아이템 전환", "아이템", "아래 손패를 카드와 아이템으로 번갈아 바꿉니다."),
            A(KeyAct.Upkeep, Key.U, KeyCat.System, "유지비 창", "유지비", "다운잼을 어느 유닛에게 줄지 정하는 창을 엽니다. 어려움 난이도에서만 나옵니다."),
            A(KeyAct.Speed, Key.F2, KeyCat.System, "배속", "배속", "게임 속도를 1배, 2배, 3배로 바꿉니다."),
            A(KeyAct.AutoPass, Key.F3, KeyCat.System, "자동 턴 넘기기", "자동 턴", "할 일이 없으면 바로 턴을 넘기고, 적의 턴은 빠르게 진행합니다."),
            A(KeyAct.QuickSave, Key.F5, KeyCat.System, "빠른 저장", "저장", "지금 슬롯에 바로 저장합니다."),
            A(KeyAct.QuickLoad, Key.F9, KeyCat.System, "빠른 불러오기", "불러오기", "지금 슬롯의 저장을 바로 불러옵니다. 저장한 뒤의 진행은 사라집니다."),
        };

        /// <summary>바꿀 수 없는 조작 (그림에서 설명만 보여 준다).</summary>
        public static readonly KeyInfo
            Esc = F("esc", "닫기 / 메뉴", "메뉴", "열린 창을 닫거나 고른 것을 취소합니다. 닫을 것이 없으면 메뉴를 엽니다."),
            Cards = F("cards", "손패 카드 고르기", "카드", "숫자 순서대로 손패의 카드를 고릅니다. 대화 중에는 선택지를 고릅니다."),
            Digit0 = F("ctrl", "10번 부대", "부대", "Ctrl과 함께 누르면 10번 부대로 지정하고, Alt와 함께 누르면 그 부대를 부릅니다."),
            Ctrl = F("ctrl", "Ctrl + 숫자: 부대 지정", "부대 지정", "선택한 유닛들을 그 번호의 부대로 묶습니다."),
            Alt = F("alt", "Alt + 숫자: 부대 부르기", "부대", "그 번호의 부대를 고르고 카메라를 그곳으로 옮깁니다."),
            Shift = F("shift", "Shift + 클릭: 함께 고르기", "함께 선택", "클릭한 아군을 지금 고른 무리에 넣거나 뺍니다."),
            Arrows = F("arrows", "방향키: 카메라 이동", "카메라", "누르고 있으면 화면이 그쪽으로 움직입니다."),
            Left = F("click", "왼쪽 클릭", "선택", "아군을 누르면 고르고, 바닥을 누르면 이동하고, 적을 누르면 공격합니다."),
            Right = F("cancel", "오른쪽 클릭", "취소", "고른 카드나 기술을 취소합니다. 유닛의 아이템 칸에서는 아이템을 도로 꺼냅니다."),
            Wheel = F("wheel", "휠 굴리기", "확대", "화면을 확대하거나 축소합니다."),
            Drag = F("drag", "왼쪽 누르고 끌기", "여러 명", "상자를 그려 그 안의 아군을 한꺼번에 고릅니다.");

        static KeyInfo A(KeyAct a, Key k, KeyCat c, string name, string shortName, string desc) =>
            new KeyInfo { Id = a.ToString(), Act = a, Default = (int)k, Cat = c, Name = name, Short = shortName, Desc = desc };
        static KeyInfo F(string id, string name, string shortName, string desc) =>
            new KeyInfo { Id = id, Cat = KeyCat.Fixed, Name = name, Short = shortName, Desc = desc };

        // ── 배정 ─────────────────────────────────────────
        static int[] code;

        static int[] Codes
        {
            get
            {
                if (code != null) return code;
                code = Defaults();
                foreach (var part in PlayerPrefs.GetString(Pref, "").Split(','))
                {
                    var kv = part.Split('=');
                    if (kv.Length == 2 && System.Enum.TryParse(kv[0], out KeyAct a) && System.Enum.IsDefined(typeof(KeyAct), a) && int.TryParse(kv[1], out int c) && Allowed(c)) code[(int)a] = c;
                }
                // 저장이 손상되어 한 키에 조작 두 개가 걸리면 기본값으로
                if (new HashSet<int>(code).Count != code.Length) code = Defaults();
                RebuildHints();
                return code;
            }
        }

        static int[] Defaults()
        {
            var d = new int[All.Length];
            foreach (var i in All) d[(int)i.Act.Value] = i.Default;
            return d;
        }

        public static KeyInfo Info(KeyAct a) => System.Array.Find(All, i => i.Act == a);
        public static int CodeOf(KeyAct a) => Codes[(int)a];
        public static bool IsDefault(KeyAct a) => CodeOf(a) == Info(a).Default;
        public static bool AllDefault => System.Array.TrueForAll(All, i => IsDefault(i.Act.Value));
        public static KeyInfo OnCode(int c) => System.Array.Find(All, i => CodeOf(i.Act.Value) == c);

        /// <summary>조작에 쓸 수 있는 키인가 (화면의 키보드 그림에 있고 고정 키가 아닌 것, 마우스 휠 · 옆 버튼).</summary>
        public static bool Allowed(int c)
        {
            if (c > MouseBase) return c >= MouseBase + 3 && c <= MouseBase + 5;
            var k = (Key)c;
            return (k >= Key.A && k <= Key.Z) || (k >= Key.F2 && k <= Key.F12) || Names.ContainsKey(k);
        }

        /// <summary>키를 배정한다. 다른 조작이 쓰던 키면 서로 바꾸고, 그 조작을 돌려준다.</summary>
        public static KeyInfo Assign(KeyAct a, int c)
        {
            if (!Allowed(c) || CodeOf(a) == c) return null;
            var other = OnCode(c);
            if (other != null) Codes[(int)other.Act.Value] = CodeOf(a);
            Codes[(int)a] = c;
            Save();
            return other;
        }

        public static void ResetAll()
        {
            code = Defaults();
            Save();
        }

        static void Save()
        {
            var sb = new StringBuilder();
            foreach (var i in All) if (!IsDefault(i.Act.Value)) sb.Append(sb.Length > 0 ? "," : "").Append(i.Act.Value).Append('=').Append(CodeOf(i.Act.Value));
            if (sb.Length > 0) PlayerPrefs.SetString(Pref, sb.ToString()); else PlayerPrefs.DeleteKey(Pref);
            PlayerPrefs.Save();
            RebuildHints();
        }

        // ── 입력 ─────────────────────────────────────────
        public static bool Pressed(KeyAct a)
        {
            int c = CodeOf(a);
            if (c > MouseBase) { var m = Button(c); return m != null && m.wasPressedThisFrame; }
            var kb = Keyboard.current;
            return kb != null && (kb[(Key)c].wasPressedThisFrame || (c == (int)Key.Enter && kb.numpadEnterKey.wasPressedThisFrame));
        }

        public static bool Held(KeyAct a)
        {
            int c = CodeOf(a);
            if (c > MouseBase) { var m = Button(c); return m != null && m.isPressed; }
            var kb = Keyboard.current;
            return kb != null && kb[(Key)c].isPressed;
        }

        static UnityEngine.InputSystem.Controls.ButtonControl Button(int c)
        {
            var m = Mouse.current;
            return m == null ? null : c == MouseBase + 3 ? m.middleButton : c == MouseBase + 4 ? m.backButton : m.forwardButton;
        }

        /// <summary>이번 프레임에 눌린 키 (없으면 0). 고정 키도 돌려주므로 Allowed로 확인할 것.</summary>
        public static int AnyPressed()
        {
            for (int c = MouseBase + 3; c <= MouseBase + 5; c++) { var m = Button(c); if (m != null && m.wasPressedThisFrame) return c; }
            var kb = Keyboard.current;
            if (kb == null || !kb.anyKey.wasPressedThisFrame) return 0;
            foreach (var k in kb.allKeys) if (k != null && k.wasPressedThisFrame) return k.keyCode == Key.NumpadEnter ? (int)Key.Enter : (int)k.keyCode;
            return 0;
        }

        // ── 이름 ─────────────────────────────────────────
        static readonly Dictionary<Key, string> Names = new Dictionary<Key, string>
        {
            { Key.Space, "Space" }, { Key.Enter, "Enter" }, { Key.Tab, "Tab" }, { Key.Backspace, "Backspace" }, { Key.CapsLock, "Caps" },
            { Key.Backquote, "`" }, { Key.Minus, "-" }, { Key.Equals, "=" }, { Key.LeftBracket, "[" }, { Key.RightBracket, "]" }, { Key.Backslash, "\\" },
            { Key.Semicolon, ";" }, { Key.Quote, "'" }, { Key.Comma, "," }, { Key.Period, "." }, { Key.Slash, "/" },
            { Key.Insert, "Ins" }, { Key.Delete, "Del" }, { Key.Home, "Home" }, { Key.End, "End" }, { Key.PageUp, "PgUp" }, { Key.PageDown, "PgDn" },
        };

        public static string Label(int c) => c > MouseBase ? "M" + (c - MouseBase) : Names.TryGetValue((Key)c, out var n) ? n : ((Key)c).ToString();
        public static string Label(KeyAct a) => Label(CodeOf(a));

        // ── 안내 문구 속 키 이름 ───────────────────────────
        // 문구에는 기본 키가 적혀 있다: "먼저 주사위를 굴리세요. (Space)". 키를 바꾸면 그리기 직전에 지금 키로 고쳐 적는다.
        static readonly Dictionary<string, string> renamed = new Dictionary<string, string>();   // 기본 키 이름 → 지금 키 이름 (바뀐 것만)
        static readonly Dictionary<string, string> hintCache = new Dictionary<string, string>();
        static readonly Regex hintRe = new Regex(@"(?<=[\[(（])(?:Space|Enter|Tab|Backspace|F[2359]|[A-Z])(?=[\])）:：])|(?<=[(（])Space(?= )|\bG/V/B/X/L\b|\bZ ?/ ?C\b|(?<= / )U(?=[:：])", RegexOptions.Compiled);
        static readonly Regex wordRe = new Regex(@"[A-Za-z0-9]+", RegexOptions.Compiled);

        static void RebuildHints()
        {
            renamed.Clear();
            hintCache.Clear();
            foreach (var i in All) if (code[(int)i.Act.Value] != i.Default) renamed[Label(i.Default)] = Label(code[(int)i.Act.Value]);
            if (renamed.TryGetValue("Enter", out var enter)) renamed["ENTER"] = enter.ToUpperInvariant();
        }

        /// <summary>기본 키 이름 하나를 지금 키 이름으로 ("Q" 또는 "Q 베기"처럼 뒤에 글이 붙은 것).</summary>
        public static string Rename(string key)
        {
            if (string.IsNullOrEmpty(key) || Codes == null || renamed.Count == 0) return key;
            int sp = key.IndexOf(' ');
            string head = sp < 0 ? key : key.Substring(0, sp);
            return renamed.TryGetValue(head, out var n) ? n + key.Substring(head.Length) : key;
        }

        /// <summary>문구 속 키 안내를 지금 키로. source = 번역하기 전 문구.</summary>
        public static string Hint(string source, string text)
        {
            if (string.IsNullOrEmpty(text) || Codes == null || renamed.Count == 0) return text;
            if (hintCache.TryGetValue(text, out var hit)) return hit;
            if (source.Contains("▼ 계속") || source.Contains("<b>출정</b>(Space)")) return text;   // 대화 넘기기 · 캠프 출정의 Space는 고정
            if (hintCache.Count > 4000) hintCache.Clear();
            var re = hintRe;
            string keys = null;
            foreach (var (phrase, key) in Phrases) if (source.Contains(phrase)) keys = keys == null ? key : keys + "|" + key;
            if (keys != null) re = new Regex(hintRe + "|(?<![A-Za-z0-9])(?:" + keys + ")(?![A-Za-z0-9])");   // 한 번에 바꿔야 서로 바꾼 키가 두 번 바뀌지 않는다
            return hintCache[text] = re.Replace(text, m => wordRe.Replace(m.Value, w => renamed.TryGetValue(w.Value, out var n) ? n : w.Value));
        }

        /// <summary>괄호 없이 키가 적힌 문구: (원문에 들어 있는 말, 그 안의 기본 키).</summary>
        static readonly (string, string)[] Phrases =
        {
            ("— Space", "Space"), ("[ENTER]", "ENTER"), ("K로 해제", "K"), ("공격은 Q", "Q"), ("<b>T</b>로", "T"), ("· R 회전", "R"), ("· R: 회전", "R"),
            ("F2 배속", "F2"), ("F3 자동", "F3"), ("◀ C", "C"), ("Z ▶", "Z"),
        };
    }
}
