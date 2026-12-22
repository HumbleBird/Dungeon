using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>한 줄의 대사. Player = 아군(왼쪽), 아니면 NPC(오른쪽).</summary>
    public class DialogLine
    {
        public bool Player;
        public string Text;
    }

    /// <summary>
    /// NPC 대화 (연애 시뮬레이션식): 대사가 한 줄씩 타자기처럼 나오고, 클릭/Space로 넘긴다.
    /// 마지막 줄까지 읽으면 선택지가 나온다. 선택지를 고르면 아군이 그 말을 하고 NPC가 대답한다.
    /// 대화를 끝내는 선택(떠난다/영입/통행료/싸움)은 마지막 대사를 보여 준 뒤 닫힌다.
    /// </summary>
    public class DialogSystem
    {
        readonly GameManager gm;
        public DialogSystem(GameManager gm) { this.gm = gm; }

        public readonly List<DialogLine> Dialog = new List<DialogLine>();
        public int DialogIndex { get; internal set; }
        public float DialogLineAt { get; internal set; }
        internal bool npcEnding;

        /// <summary>타자기 속도 (글자/초).</summary>
        public const float DialogCharsPerSec = 42f;

        public DialogLine CurrentLine => DialogIndex >= 0 && DialogIndex < Dialog.Count ? Dialog[DialogIndex] : null;
        public bool DialogEnding => npcEnding;

        /// <summary>지금 줄이 다 찍혔는가.</summary>
        public bool LineShown
        {
            get
            {
                var l = CurrentLine;
                return l == null || (Time.unscaledTime - DialogLineAt) * DialogCharsPerSec >= PlainLength(Loc.Josa(l.Text));
            }
        }

        /// <summary>선택지를 고를 차례인가 (마지막 줄까지 다 읽음).</summary>
        public bool DialogChoosing => gm.WorldSystem.ActiveNpc != null && !npcEnding && DialogIndex >= Dialog.Count - 1 && LineShown;

        internal void PlayerSay(string text)
        {
            if (gm.WorldSystem.ActiveNpc == null || string.IsNullOrEmpty(text)) return;
            Dialog.Add(new DialogLine { Player = true, Text = text });
        }

        /// <summary>클릭/Space: 줄이 찍히는 중이면 바로 다 보여 주고, 아니면 다음 줄 (마지막이면 대화 종료 또는 선택지).</summary>
        public void AdvanceDialog()
        {
            if (gm.WorldSystem.ActiveNpc == null) return;
            if (!LineShown) { DialogLineAt = -999f; return; }
            if (DialogIndex < Dialog.Count - 1)
            {
                DialogIndex++;
                DialogLineAt = Time.unscaledTime;
                AudioManager.Sfx(Sounds.Click, 0.25f);
                return;
            }
            if (npcEnding) gm.WorldSystem.CloseNpc();
        }

        /// <summary>남은 대사를 건너뛰고 선택지로 (끝나는 대화면 닫기).</summary>
        public void SkipDialog()
        {
            if (gm.WorldSystem.ActiveNpc == null) return;
            if (npcEnding) { gm.WorldSystem.CloseNpc(); return; }
            DialogIndex = Mathf.Max(0, Dialog.Count - 1);
            DialogLineAt = -999f;
        }

        /// <summary>리치 텍스트 태그를 뺀 글자 수.</summary>
        public static int PlainLength(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            int n = 0;
            bool tag = false;
            foreach (char c in s)
            {
                if (c == '<') tag = true;
                else if (c == '>') tag = false;
                else if (!tag) n++;
            }
            return n;
        }

        /// <summary>타자기 효과: 처음 count글자만 (태그는 깨지지 않게 그대로 둔다).</summary>
        public static string TypeOut(string s, int count)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder();
            int n = 0;
            bool tag = false;
            var open = new Stack<string>();
            int tagStart = -1;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '<') { tag = true; tagStart = i; continue; }
                if (tag)
                {
                    if (c != '>') continue;
                    tag = false;
                    string t = s.Substring(tagStart, i - tagStart + 1);
                    sb.Append(t);
                    if (t.StartsWith("</")) { if (open.Count > 0) open.Pop(); }
                    else
                    {
                        int eq = t.IndexOfAny(new[] { '=', '>' });
                        open.Push("</" + t.Substring(1, eq - 1) + ">");
                    }
                    continue;
                }
                if (n >= count) break;
                sb.Append(c);
                n++;
            }
            while (open.Count > 0) sb.Append(open.Pop());
            return sb.ToString();
        }

        // ── 대사 ──────────────────────────────────────────
        internal string PlayerOpener(Unit n)
        {
            switch (n.Def.Npc)
            {
                case NpcKind.Merchant: return Pick("이봐, 상인 양반. 물건 좀 볼 수 있겠소?", "이런 깊은 곳에서 장사라니... 뭘 파는 거요?");
                case NpcKind.DarkMerchant: return Pick("...수상한 냄새가 나는 가게로군.", "당신, 사람이긴 한 거요?");
                case NpcKind.QuestGiver: return gm.WorldSystem.QuestOf(n) != null ? "의뢰는 잘 진행되고 있소." : Pick("얼굴이 어둡군. 무슨 곤란한 일이라도 있소?", "우리를 찾았다고 들었소.");
                case NpcKind.Recruit: return Pick("거기, 혼자서 던전을 떠도는 건가?", "그 검 솜씨, 예사롭지 않군.");
                case NpcKind.Pilgrim: return Pick("순례자여, 이런 깊은 곳까지 무슨 일로?", "잠시 쉬어 가도 되겠소?");
                default: return null;   // 도적: 먼저 시비를 건다 · 비석: 말이 없다
            }
        }

        internal IEnumerable<string> NpcSmallTalk(Unit n)
        {
            switch (n.Def.Npc)
            {
                case NpcKind.Merchant:
                    yield return Pick(
                        "요즘 던전이 시끄러워. 오크들이 떼로 몰려다닌다더군. 몸조심하게.",
                        "값은 좀 나가지만, 목숨값보다 비싼 물건은 없다네. 허허.",
                        "지난번 손님은 함정에 걸려서... 아니, 이 얘긴 하지 말지.");
                    if (gm.TacticsSystem.GemsOn) yield return "아, 다운잼도 있네. 부하들 배곯게 하면 등에 칼 꽂히는 수가 있지.";
                    break;
                case NpcKind.DarkMerchant:
                    if (n.Stock != null && n.Stock.Count > 0)
                    {
                        yield return Pick("힘이 필요하지 않나? 보스를 쓰러뜨릴 만한 힘이...", "누구나 무언가를 내주고 무언가를 얻지. 그게 이 던전의 법칙이야.");
                        yield return "(검은 천 아래에서 무언가가 꿈틀거린다...)";
                    }
                    break;
                case NpcKind.QuestGiver:
                    if (gm.WorldSystem.QuestOf(n) == null) yield return Pick("보수는 섭섭지 않게 쳐 주겠네. 이 던전에서 믿을 건 그대들뿐이야.", "부탁하네. 다른 모험가들은 다 돌아가 버렸어.");
                    break;
                case NpcKind.Recruit:
                    yield return Pick("내 칼은 싸게 팔지 않아. 하지만 그대들의 깃발은 마음에 드는군.", "보스를 잡으러 간다고? 재미있겠군.");
                    break;
                case NpcKind.Pilgrim:
                    if (n.NpcCooldown <= 0) yield return "어둠이 깊을수록 빛은 더 밝게 빛나는 법이지요.";
                    break;
                case NpcKind.Bandit:
                    yield return "(도적들이 칼자루에 손을 얹고 이쪽을 노려본다...)";
                    break;
            }
        }

        internal string PlayerLineFor(string id, Unit n)
        {
            if (n.Def.IsPortal) return null;
            if (id.StartsWith("pact") && int.TryParse(id.Substring(4), out int pi) && n.Stock != null && pi < n.Stock.Count)
                return Pick($"{gm.DarkMerchantSystem.PactInfo(n.Stock[pi], gm.WorldSystem.NpcTalker).name}... 좋소. 그 대가, 치르겠소.", "힘을 얻을 수 있다면... 하겠소.");
            if (id.StartsWith("buy") && int.TryParse(id.Substring(3), out int iidx) && n.Stock != null && iidx < n.Stock.Count && ItemDb.Get(n.Stock[iidx]) != null)
                return $"그 {ItemDb.Get(n.Stock[iidx]).Name}, 내가 사겠소.";
            if (id.StartsWith("buy") && int.TryParse(id.Substring(3), out int idx) && n.Stock != null && idx < n.Stock.Count && Database.TryCard(n.Stock[idx], out var c))
                return Pick($"그 {c.Name} 카드, 내가 사겠소.", $"{c.Name}... 좋아, 그걸로 주시오.");
            switch (id)
            {
                case "potion": return "회복 물약 하나 주시오. 상처가 꽤 깊군.";
                case "gems": return "다운잼을 좀 사고 싶소. 녀석들이 배를 곯고 있어서.";
                case "reroll": return "다른 물건은 없소?";
                case "accept":
                {
                    string kind = n.Stock != null && n.Stock.Count > 0 ? n.Stock[0] : "escort";
                    return kind == "escort" ? "좋소. 마차는 우리가 지키겠소." : kind == "slay" ? "좋소. 눈에 띄는 대로 베겠소." : kind == "scout" ? "좋소. 우리가 먼저 가 보겠소." : "그 괴물, 우리가 처리하겠소.";
                }
                case "recruit": return "우리와 함께 가세. 자네 같은 검이 필요하네.";
                case "pray": return "동료들의 상처를 돌봐 주시겠소?";
                case "bless": return "(비석에 손을 얹고 조용히 기도한다)";
                case "toll": return "...여기 있다. 길을 비켜라.";
                case "fight": return "통행료? 웃기지 마라. 칼로 받아 가라!";
                case "leave":
                    switch (n.Def.Npc)
                    {
                        case NpcKind.Merchant: return "다음에 또 들르겠소.";
                        case NpcKind.DarkMerchant: return "...사양하겠소.";
                        case NpcKind.QuestGiver: return gm.WorldSystem.QuestOf(n) != null ? "곧 좋은 소식을 가져오겠소." : "생각해 보겠소.";
                        case NpcKind.Recruit: return "아직은 됐네.";
                        case NpcKind.Pilgrim: return "고맙소. 몸조심하시오.";
                        case NpcKind.Bandit: return "......";
                        case NpcKind.Shrine: return "(조용히 물러난다)";
                    }
                    return "이만 가 보겠소.";
            }
            return null;
        }

        internal string NpcFarewell(Unit n)
        {
            if (n.Def.IsPortal) return "불꽃이 다시 잔잔해집니다.";
            if (EncounterSystem.Is(n)) return gm.EncounterSystem.Farewell(n);
            switch (n.Def.Npc)
            {
                case NpcKind.Merchant: return "살아서 또 보세, 모험가.";
                case NpcKind.DarkMerchant: return "언제든 오게. 대가만 치를 수 있다면... 크크크.";
                case NpcKind.QuestGiver: return gm.WorldSystem.QuestOf(n) != null ? "믿고 기다리겠네." : "마음이 바뀌면 다시 오게.";
                case NpcKind.Recruit: return "흥, 언제든 부르게. 여기서 기다리지.";
                case NpcKind.Pilgrim: return "빛이 그대들의 길을 비추기를.";
                case NpcKind.Bandit: return "다음엔 이렇게 쉽게 못 지나갈 거다.";
                case NpcKind.Shrine: return "비석의 빛이 조용히 일렁입니다.";
            }
            return "...";
        }

        internal static string Pick(params string[] s) => s[Random.Range(0, s.Length)];
    }
}
