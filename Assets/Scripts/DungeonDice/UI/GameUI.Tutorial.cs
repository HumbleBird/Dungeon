using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 첫 판 안내: 처음 그 상황이 왔을 때 한 번씩 뜨는 안내 카드 (본 것은 PlayerPrefs에 기록).
    /// 순서가 있는 기본 조작(목표 → 선택 → 굴림 → 이동/공격 → 카드 → 턴 종료)과
    /// 상황 안내(적 · 함정 · 횃불 · 밤 · 웨이브 · 웜 · 층)로 나뉜다. 설정에서 다시 볼 수 있다.
    /// </summary>
    public partial class GameUI
    {
        const string TutSeenKey = "tut_seen", TutOffKey = "tut_off";

        static readonly Dictionary<string, (string Title, string Body)> TutText = new Dictionary<string, (string, string)>
        {
            ["goal"] = ("던전에 오신 것을 환영합니다",
                "<b>목표</b>: 던전 깊은 곳의 <color=#ff8a6a>보스</color>를 쓰러뜨리고 보물을 손에 넣으세요.\n" +
                "<b>패배</b>: 아군 본진(소환 제단)이 부서지면 끝납니다.\n" +
                "던전은 여러 층입니다. 계단을 찾아 내려가며 몬스터를 처치하고 카드를 모으세요."),
            ["select"] = ("유닛 고르기",
                "아군 유닛을 <b>클릭</b>해서 고르세요. (Tab: 다음 유닛)\n여러 유닛은 Shift+클릭 / 드래그로 함께 고를 수 있습니다."),
            ["roll"] = ("주사위 굴리기",
                "<b>Space</b>(또는 오른쪽 원형 메뉴의 굴림)로 주사위를 굴리면, 나온 합만큼 <b>AP</b>(행동력)를 얻습니다.\n" +
                "유닛마다 주사위가 다릅니다 — 광전사 1d12는 도박, 기사 4d2는 안정."),
            ["move"] = ("이동과 공격",
                "<color=#cccccc>회색 칸</color>을 클릭하면 이동 (칸당 AP 1, 한 턴에 한 번).\n" +
                "<color=#ff6a5a>빨간 적</color>을 클릭하면 공격. 스킬은 Q/E/F 또는 원형 메뉴의 <b>전투 ▶ 공격</b>.\n" +
                "굴리기 전에 칸/적을 클릭해 두면 <color=#c9a0ff>예약</color>되어 턴 종료 때 알아서 움직입니다."),
            ["cards"] = ("카드",
                "아래 손패의 카드를 클릭(또는 숫자키) → 놓을 칸을 클릭. <b>골드</b>를 씁니다.\n" +
                "유닛 카드는 본진 근처에 소환, 건물 카드는 금광 · 감시탑 같은 시설, 주문 카드는 바로 효과.\n" +
                "카드는 적 처치 · 상자 · 퀘스트로만 다시 얻으니 아껴 쓰세요."),
            ["end"] = ("턴 종료",
                "할 일을 마쳤으면 <b>Enter</b>(오른쪽 아래 버튼)로 턴을 넘깁니다. 그 뒤 적이 움직입니다.\n" +
                "AP가 남은 유닛은 원형 메뉴의 <b>방어</b>(받는 피해 감소) · <b>휴식</b>(다음 턴 회복)으로 쓰세요."),
            ["enemy"] = ("적 발견",
                "공격은 명중-회피 확률로 맞힙니다. 칸에 마우스를 올리면 예상 피해가 보입니다.\n" +
                "<b>매복</b>(B): 적 시야 밖에서 기다리면 다가온 적을 먼저 칩니다 — 적 등 뒤에서는 잘 들키지 않습니다.\n" +
                "적을 처치하면 카드를 얻습니다 (턴당 최대 2장)."),
            ["trap"] = ("함정",
                "<color=#ff8a6a>가시</color> · <color=#7ad86a>독</color> 함정은 지상 유닛이 밟으면 발동합니다. 옆에서 <b>T</b>로 해제할 수 있습니다.\n" +
                "<color=#ffa04a>불 함정</color>은 3턴마다 불길을 뿜습니다 — 달아오르며 깜빡이면 다음 턴에 분출!"),
            ["torch"] = ("횃불과 어둠",
                "던전은 어둡습니다. 횃불 아이템 카드를 유닛에게 끌어다 주면 주변을 밝힙니다.\n" +
                "어둠 속(빛 밖)으로는 한 턴에 한 번만 움직일 수 있습니다. 벽 옆에서 횃불을 벽에 걸 수도 있습니다.\n" +
                "<color=#aaaaaa>전사 · 광전사 · 궁수처럼 고유 두 손 무기를 쓰는 유닛은 횃불을 들 수 없습니다.</color>"),
            ["night"] = ("밤",
                "밤에는 시야가 줄고 적이 강해집니다. 본진 가까이 모여 버티거나 횃불 빛 안에서 싸우세요."),
            ["wave"] = ("몬스터 웨이브",
                "곧 몬스터 무리가 <color=#ff6a5a>붉은 길</color>을 따라 본진으로 몰려옵니다.\n" +
                "길목에 유닛 · 건물을 세워 막으세요. 웨이브는 함정을 웬만하면 피해서 옵니다."),
            ["worm"] = ("거대 웜",
                "예고된 칸을 거대 웜이 층을 세로로 뚫고 지나갑니다. 그 칸의 유닛은 삼켜집니다!\n" +
                "표시된 범위에서 벗어나세요. 뚫린 자리는 낭떠러지가 됩니다."),
            ["floor"] = ("층 이동",
                "계단으로 다른 층에 갈 수 있습니다. 미니맵 위 층 버튼이나 Z/C 회전으로 주변을 살피세요.\n" +
                "<b>테마 방</b>(납골당 · 역병 무덤 · 점액 동굴 · 흡혈 성소 · 도적 소굴)에는 그 테마 몬스터와 함정이 몰려 있습니다."),
        };

        static readonly string[] TutOrder = { "goal", "select", "roll", "move", "cards", "end" };

        Rect endTurnRect;   // 턴 종료 버튼 (튜토리얼 스포트라이트용)
        HashSet<string> tutSeen;
        string tutShow;
        float tutPoll;

        HashSet<string> TutSeen
        {
            get
            {
                if (tutSeen == null)
                    tutSeen = new HashSet<string>(PlayerPrefs.GetString(TutSeenKey, "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries));
                return tutSeen;
            }
        }

        static bool TutOff => PlayerPrefs.GetInt(TutOffKey, 0) == 1;

        /// <summary>안내를 처음부터 다시 (설정 메뉴).</summary>
        public void ResetTutorial()
        {
            PlayerPrefs.DeleteKey(TutSeenKey);
            PlayerPrefs.SetInt(TutOffKey, 0);
            PlayerPrefs.Save();
            tutSeen = null; tutShow = null;
        }

        /// <summary>상황 안내를 띄운다 (GameManager의 알림에서 호출). 이미 봤거나 꺼져 있으면 무시.</summary>
        public void Tutorial(string id)
        {
            if (tutShow == null && !TutOff && TutText.ContainsKey(id) && !TutSeen.Contains(id)) tutShow = id;
        }

        void TutDone(string id)
        {
            TutSeen.Add(id);
            PlayerPrefs.SetString(TutSeenKey, string.Join(",", TutSeen));
            PlayerPrefs.Save();
            tutShow = null;
        }

        /// <summary>지금 상황에 맞는 다음 안내를 고른다 (0.4초마다).</summary>
        void PollTutorial()
        {
            if (tutShow != null || TutOff || GM.Phase != GamePhase.Player || GM.Turn < 1) return;
            if (Time.unscaledTime < tutPoll) return;
            tutPoll = Time.unscaledTime + 0.4f;
            var seen = TutSeen;

            // 기본 조작: 순서대로, 앞 단계를 본 다음에만
            foreach (var id in TutOrder)
            {
                if (seen.Contains(id)) continue;
                var sel = GM.Selected;
                bool ready = id switch
                {
                    "goal" => true,
                    "select" => true,
                    "roll" => sel != null && sel.Controllable && !sel.Rolled,
                    "move" => sel != null && sel.Controllable && sel.Rolled,
                    "cards" => GM.Hand.Count > 0,
                    "end" => true,
                    _ => false,
                };
                if (ready) tutShow = id;
                break;   // 앞 단계가 끝나야 다음 단계
            }
            if (tutShow != null || !seen.Contains("end")) return;

            // 상황 안내
            if (!seen.Contains("enemy"))
                foreach (var u in GM.Units)
                    if (!u.Dead && !u.IsPlayer && !u.IsBuilding && !u.Def.IsObstacle && !u.IsNpc && GM.Seen(u)) { tutShow = "enemy"; return; }
            if (!seen.Contains("trap"))
            {
                foreach (var p in GM.Map.Traps.Keys) if (GM.IsVisible(p)) { tutShow = "trap"; return; }
                foreach (var kv in GM.Map.Gimmicks) if (kv.Value == GimmickType.FireVent && GM.IsVisible(kv.Key)) { tutShow = "trap"; return; }
            }
            if (!seen.Contains("torch"))
            {
                foreach (var it in GM.ItemHand) if (it.Torch) { tutShow = "torch"; return; }
                foreach (var u in GM.Units) if (u.HasTorch) { tutShow = "torch"; return; }
            }
            if (!seen.Contains("floor") && GM.Map.MultiFloor && GM.Turn >= 3) tutShow = "floor";
        }

        void DrawTutorial()
        {
            PollTutorial();
            if (tutShow == null || !TutText.TryGetValue(tutShow, out var t)) return;
            // 명세서 02: 호박색 테두리 안내 상자. '턴 종료' 단계는 버튼에 스포트라이트를 비추고 상자가 그 위에서 가리킨다
            bool spot = tutShow == "end" && endTurnRect.width > 0f;
            float w = Mathf.Min(spot ? 440f : 560f, vw - 40f);
            var body = new GUIContent(t.Body);
            float bh = wrap.CalcHeight(body, w - 28f);
            float h = bh + 104f;
            var r = spot ? new Rect(vw - w - 24f, endTurnRect.y - h - 26f, w, h) : new Rect((vw - w) / 2f, vh * 0.16f, w, h);
            if (spot)
            {
                var s = new Rect(endTurnRect.x - 8, endTurnRect.y - 8, endTurnRect.width + 16, endTurnRect.height + 16);
                var mask = new Color(0.03f, 0.024f, 0.04f, 0.65f);
                Fill(new Rect(0, 0, vw, s.y), mask);
                Fill(new Rect(0, s.yMax, vw, vh - s.yMax), mask);
                Fill(new Rect(0, s.y, s.x, s.height), mask);
                Fill(new Rect(s.xMax, s.y, vw - s.xMax, s.height), mask);
                Frame(s, UiTex.Yellow);
                // 아래를 가리키는 픽셀 화살표
                float ax = Mathf.Clamp(s.center.x, r.x + 20f, r.xMax - 20f);
                for (int i = 0; i < 6; i++) Fill(new Rect(ax - 8 + i * 1.5f, r.yMax + i * 2f, 16 - i * 3f, 2f), UiTex.Amber);
            }
            UiTex.SpecPanel(r, UiTex.Amber, new Color(0.086f, 0.075f, 0.067f, 0.97f));
            Block(r);
            int step = System.Array.IndexOf(TutOrder, tutShow);
            var chip = new Rect(r.x + 14, r.y + 12, 70, 17);
            Fill(chip, new Color(UiTex.Amber.r, UiTex.Amber.g, UiTex.Amber.b, 0.5f));
            Fill(new Rect(chip.x + 1, chip.y + 1, chip.width - 2, chip.height - 2), new Color(0.24f, 0.16f, 0.08f));
            GUI.Label(chip, "<b><color=#d9852a>TUTORIAL</color></b>", tinyC);
            if (step >= 0) GUI.Label(new Rect(r.x, r.y + 12, w - 14, 18), $"<color=#ffd34d>{step + 1}/{TutOrder.Length}</color>", smallR);
            Shadow(new Rect(r.x + 14, r.y + 34, w - 28, 26), $"<b>{t.Title}</b>", label, UiTex.TextHi);
            GUI.Label(new Rect(r.x + 14, r.y + 62, w - 28, bh), body, wrap);
            if (SpecButton(new Rect(r.x + 14, r.yMax - 40, 96, 28), "<b>다음 ▶</b>", true)) TutDone(tutShow);
            var skip = new Rect(r.x + 118, r.yMax - 40, 96, 28);
            if (skip.Contains(Event.current.mousePosition)) uiTip = "안내를 모두 끕니다. 설정에서 다시 볼 수 있습니다.";
            if (SpecButton(skip, "건너뛰기", false))
            {
                PlayerPrefs.SetInt(TutOffKey, 1);
                PlayerPrefs.Save();
                tutShow = null;
            }
        }
    }
}
