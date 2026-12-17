using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 첫 판 안내: 처음 그 상황이 왔을 때 한 번씩 뜨는 안내 카드 (본 것은 PlayerPrefs에 기록).
    /// 순서가 있는 기본 조작(목표 → 소환 → 선택 → 굴림 → 이동/공격 → 턴 종료)과
    /// 상황 안내(적 · 함정 · 횃불 · 밤 · 웨이브 · 웜 · 층)로 나뉜다. NEW GAME마다 처음부터, 설정에서도 다시 볼 수 있다.
    /// 기본 조작은 눌러야 할 곳을 화살표와 테두리로 가리키고, 실제로 해 보면 다음 단계로 넘어간다.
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
            ["cards"] = ("유닛 소환하기",
                "손패의 <b>유닛 카드</b>를 골라 본진(소환 제단) 옆 칸에 놓으면 유닛이 나옵니다.\n" +
                "카드는 <b>공짜</b>로 씁니다. 카드를 칸까지 끌어다 놓아도 됩니다.\n" +
                "카드는 적 처치 · 상자 · 퀘스트로만 다시 얻으니 아껴 쓰세요."),
            ["select"] = ("유닛 고르기",
                "명령을 내리려면 먼저 유닛을 골라야 합니다. (Tab: 다음 유닛)\n고른 유닛 둘레에 행동 메뉴가 펼쳐집니다."),
            ["roll"] = ("주사위 굴리기",
                "주사위를 굴려 나온 합만큼 <b>AP</b>(행동력)를 얻습니다.\n" +
                "AP로 이동하고 공격합니다.\n" +
                "유닛마다 주사위가 다릅니다 — 광전사 {dice:berserker}는 도박, 기사 {dice:knight}는 안정."),
            ["move"] = ("이동과 공격",
                "<color=#cccccc>회색 칸</color>을 클릭하면 이동합니다 (칸당 AP 1).\n" +
                "적이 보이면 <color=#ff6a5a>빨간 적</color>을 클릭해 공격하세요.\n" +
                "스킬은 행동 메뉴의 <b>전투 ▶ 공격</b>에 있습니다."),
            ["end"] = ("턴 종료",
                "할 일을 마쳤으면 턴을 넘깁니다. 그 뒤 적이 움직이고 다시 내 턴이 옵니다.\n" +
                "AP가 남은 유닛은 행동 메뉴에서 쓰세요:\n" +
                "<b>방어</b>(받는 피해 감소) · <b>휴식</b>(다음 턴 회복)."),
            ["enemy"] = ("적 발견",
                "공격은 명중-회피 확률로 맞힙니다. 칸에 마우스를 올리면 예상 피해가 보입니다.\n" +
                "<b>매복</b>(B): 적 시야 밖에서 기다리면 다가온 적을 먼저 칩니다 — 적 등 뒤에서는 잘 들키지 않습니다.\n" +
                "적을 처치하면 카드를 얻습니다 (턴당 최대 2장)."),
            ["trap"] = ("함정",
                "<color=#ff8a6a>가시</color> · <color=#7ad86a>독</color> 함정은 지상 유닛이 밟으면 발동합니다. 옆에서 <b>T</b>로 해제할 수 있습니다.\n" +
                "<color=#ffa04a>불 함정</color>은 3턴마다 불길을 뿜습니다 — 달아오르며 깜빡이면 다음 턴에 분출!"),
            ["torch"] = ("횃불과 어둠",
                "던전은 어둡습니다. 횃불 아이템 카드를 유닛에게 끌어다 주면 주변을 밝힙니다.\n" +
                "어둠 속(빛 밖)으로는 한 턴에 한 번만 움직일 수 있습니다. 횃불은 아군 주변 8칸의 벽에 걸 수도 있고, 다시 눌러 회수합니다.\n" +
                "<color=#aaaaaa>전사 · 광전사 · 궁수처럼 고유 두 손 무기를 쓰는 유닛은 횃불을 들 수 없습니다.</color>"),
            ["night"] = ("밤",
                "밤에는 시야가 줄고 적이 강해집니다. 본진 가까이 모여 버티거나 횃불 빛 안에서 싸우세요."),
            ["wave"] = ("몬스터 웨이브",
                "곧 몬스터 무리가 <color=#ff6a5a>붉은 길</color>을 따라 본진으로 몰려옵니다.\n" +
                "길목에 유닛 · 건물을 세워 막으세요. 웨이브는 함정을 웬만하면 피해서 옵니다.\n" +
                "한 마리라도 때리면 무리 전체가 본진 대신 <color=#ffd34d>때린 유닛과 그 파티</color>를 노립니다."),
            ["worm"] = ("거대 웜",
                "예고된 칸을 거대 웜이 층을 세로로 뚫고 지나갑니다. 그 칸의 유닛은 삼켜집니다!\n" +
                "표시된 범위에서 벗어나세요. 뚫린 자리는 낭떠러지가 됩니다."),
            ["floor"] = ("층 이동",
                "계단으로 다른 층에 갈 수 있습니다. 미니맵 위 층 버튼이나 Z/C 회전으로 주변을 살피세요.\n" +
                "<b>테마 방</b>(납골당 · 역병 무덤 · 점액 동굴 · 흡혈 성소 · 도적 소굴)에는 그 테마 몬스터와 함정이 몰려 있습니다."),
        };

        static readonly string[] TutOrder = { "goal", "cards", "select", "roll", "move", "end" };

        Rect endTurnRect;   // 턴 종료 버튼 (튜토리얼 스포트라이트용)
        Rect rollRect;      // 원형 메뉴의 굴림 버튼 (DrawRadial이 채움)
        HashSet<string> tutSeen;
        // 단계가 시작될 때의 상태 (이것과 비교해 실제로 했는지 안다)
        int tutUnits, tutTurn;
        readonly Dictionary<int, Vector2Int> tutPos = new Dictionary<int, Vector2Int>();
        string tutShow;
        Unit tutEnemy;      // "적 발견" 안내가 가리키는 적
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
            ClearTutorialSeen();
            tutSeen = null; tutShow = null;
        }

        public static void ClearTutorialSeen()
        {
            PlayerPrefs.DeleteKey(TutSeenKey);
            PlayerPrefs.SetInt(TutOffKey, 0);
            PlayerPrefs.Save();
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

        // ── 직접 해 보는 단계 ─────────────────────────────
        /// <summary>설명만 읽는 안내가 아니라 실제로 해야 넘어가는 단계인가.</summary>
        static bool TutAction(string id) => id != "goal" && System.Array.IndexOf(TutOrder, id) >= 0;

        static bool TutFree(Unit u) => u.Controllable && !u.Dead && !u.SummonSick && !u.StunnedThisTurn && !u.Locked && !u.Vigil;
        static bool TutCanRoll(Unit u) => TutFree(u) && !u.Rolled;
        bool TutCanMove(Unit u) => TutFree(u) && u.Rolled && !u.MoveSpent && u.Stance == Stance.None && u.Ap > GM.TacticsSystem.MoveApExtra(u);

        Unit TutUnit(System.Predicate<Unit> ok)
        {
            if (GM.Selected != null && ok(GM.Selected)) return GM.Selected;
            foreach (var u in GM.Units) if (ok(u)) return u;
            return null;
        }

        /// <summary>손패에서 지금 쓸 수 있는 첫 유닛 카드 (없으면 -1).</summary>
        int TutCard()
        {
            for (int i = 0; i < GM.Hand.Count; i++)
                if (GM.Hand[i].Type == CardType.Unit && GM.ActionSystem.ReservationAt(i) == null) return i;
            return -1;
        }

        int TutUnitCount()
        {
            int n = 0;
            foreach (var u in GM.Units) if (u.Controllable && !u.Dead) n++;
            return n;
        }

        void TutBegin(string id)
        {
            tutShow = id;
            tutUnits = TutUnitCount();
            tutTurn = GM.Turn;
            tutPos.Clear();
            foreach (var u in GM.Units) if (u.Controllable) tutPos[u.Uid] = u.Pos;
            if (id == "cards") ShowItems = false;
        }

        /// <summary>플레이어가 이 단계에서 하라는 일을 했는가.</summary>
        bool TutCompleted(string id)
        {
            switch (id)
            {
                case "cards":
                    int n = TutUnitCount();
                    if (n > tutUnits) return true;
                    tutUnits = n;   // 유닛이 죽어 줄었으면 거기서부터 다시 센다
                    return false;
                case "select": return GM.Selected != null && GM.Selected.Controllable;
                case "roll": return GM.Selected != null && TutFree(GM.Selected) && GM.Selected.Rolled;
                case "move":
                    foreach (var u in GM.Units)
                        if (u.Controllable && !u.Dead && tutPos.TryGetValue(u.Uid, out var from) && (u.Pos != from || u.MoveSpent)) return true;
                    return false;
                case "end": return GM.Turn > tutTurn;
                default: return false;
            }
        }

        /// <summary>지금 누를 곳 (GUI 좌표)과 할 일 한 줄. 화면 밖이거나 없으면 null.</summary>
        Rect? TutTarget(string id, out string todo, out bool dim)
        {
            todo = null; dim = false;
            float unit = vh / (2f * GM.FogSystem.CameraOrtho);   // 한 칸의 화면 크기
            Rect? At(Vector3 world, float w, float h)
            {
                var c = ScreenOf(world);
                if (!c.HasValue || !new Rect(0, 0, vw, vh).Contains(c.Value)) return null;
                return new Rect(c.Value.x - unit * w / 2f, c.Value.y - unit * h / 2f, unit * w, unit * h);
            }
            Rect? Tile() => GM.InputController.TutorialTile() is Vector2Int p ? At(GameManager.GridToWorld(p), 1.3f, 0.95f) : null;
            Rect? Of(Unit u) => u == null ? null : At(u.transform.position + Vector3.up * (u.VisualHeight * 0.5f), 1.2f, 1.7f);

            switch (id)
            {
                case "cards":
                    if (GM.CardSystem.SelectedCardDef != null && GM.CardSystem.SelectedCardDef.Type == CardType.Unit)
                    {
                        todo = "표시된 칸(본진 옆)을 클릭해 소환하세요.";
                        return Tile();
                    }
                    todo = "화살표가 가리키는 유닛 카드를 클릭하세요.";
                    int i = TutCard();
                    if (i < 0 || i >= handVis.Count) return null;
                    dim = true;
                    return new Rect(handVis[i].X, HandY, CardW, CardH);
                case "select":
                    todo = "화살표가 가리키는 아군을 클릭하세요.";
                    return Of(TutUnit(u => u.Controllable && !u.Dead));
                case "roll":
                    if (rollRect.width > 0f) { todo = "굴림 버튼을 누르세요. (Space)"; dim = true; return rollRect; }
                    todo = "화살표가 가리키는 아군을 클릭하세요.";
                    return Of(TutUnit(TutCanRoll));
                case "move":
                    todo = "표시된 칸을 클릭해 이동하세요.";
                    var t = Tile();
                    if (t.HasValue) return t;
                    todo = "화살표가 가리키는 아군을 고른 뒤 회색 칸을 클릭하세요.";
                    return Of(TutUnit(TutCanMove));
                case "end":
                    todo = "턴 종료 버튼을 누르세요. (Enter)";
                    dim = true;
                    return endTurnRect.width > 0f ? endTurnRect : (Rect?)null;
                default: return null;
            }
        }

        /// <summary>지금 상황에 맞는 다음 안내를 고른다 (0.4초마다).</summary>
        void PollTutorial()
        {
            if (tutShow != null && TutAction(tutShow))
            {
                if (TutCompleted(tutShow)) TutDone(tutShow);
                else if (GM.Turn != tutTurn) tutShow = null;   // 못 한 채 턴이 바뀌었거나 다른 판을 불러옴: 상황을 다시 보고 고른다
            }
            if (tutShow != null || TutOff || !GM.CanControl || GM.Turn < 1) return;
            if (Time.unscaledTime < tutPoll) return;
            tutPoll = Time.unscaledTime + 0.4f;
            var seen = TutSeen;

            // 기본 조작: 순서대로, 앞 단계를 마친 다음에만
            foreach (var id in TutOrder)
            {
                if (seen.Contains(id)) continue;
                // 지금은 할 수 없는 단계에서 막히지 않게 건너뛴다 (살 수 있는 유닛 카드가 없음 · 움직일 AP가 없음)
                if ((id == "cards" && TutCard() < 0) || (id == "move" && TutUnit(TutCanMove) == null)) { TutDone(id); continue; }
                bool ready = id switch
                {
                    "select" => TutUnitCount() > 0,
                    "roll" => TutUnit(TutCanRoll) != null || TutCompleted("roll"),
                    _ => true,
                };
                if (ready) TutBegin(id);
                break;   // 앞 단계가 끝나야 다음 단계
            }
            if (tutShow != null || !seen.Contains("end")) return;

            // 상황 안내
            if (!seen.Contains("enemy"))
                foreach (var u in GM.Units)
                    if (!u.Dead && !u.IsPlayer && !u.IsBuilding && !u.Def.IsObstacle && !u.IsNpc && GM.FogSystem.Seen(u)) { tutShow = "enemy"; tutEnemy = u; GM.FogSystem.LookAtTile(u.Pos); return; }
            if (!seen.Contains("trap"))
            {
                foreach (var p in GM.Map.Traps.Keys) if (GM.FogSystem.IsVisible(p)) { tutShow = "trap"; return; }
                foreach (var kv in GM.Map.Gimmicks) if (kv.Value == GimmickType.FireVent && GM.FogSystem.IsVisible(kv.Key)) { tutShow = "trap"; return; }
            }
            if (!seen.Contains("torch"))
            {
                foreach (var it in GM.ItemSystem.ItemHand) if (it.Torch) { tutShow = "torch"; return; }
                foreach (var u in GM.Units) if (u.HasTorch) { tutShow = "torch"; return; }
            }
            if (!seen.Contains("floor") && GM.Map.MultiFloor && GM.Turn >= 3) tutShow = "floor";
        }

        /// <summary>안내가 칸을 가리킬 때 그 칸의 네 꼭짓점 (화면 좌표). 칸이 아니면 null.</summary>
        Vector2[] TutDiamond(string id)
        {
            bool tile = (id == "cards" && GM.CardSystem.SelectedCardDef != null && GM.CardSystem.SelectedCardDef.Type == CardType.Unit) || id == "move";
            if (!tile || !(GM.InputController.TutorialTile() is Vector2Int p)) return null;
            var w = GameManager.GridToWorld(p);
            var pts = new Vector2[4];
            var offs = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
            for (int i = 0; i < 4; i++)
            {
                var c = ScreenOf(w + offs[i]);
                if (!c.HasValue) return null;
                pts[i] = c.Value;
            }
            return pts;
        }

        /// <summary>네 점을 잇는 테두리 (픽셀 점을 촘촘히 찍는다).</summary>
        void DrawDiamond(Vector2[] pts, Color col, float t)
        {
            for (int i = 0; i < pts.Length; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Length];
                int n = Mathf.Max(2, Mathf.CeilToInt((b - a).magnitude / 1.5f));
                for (int k = 0; k <= n; k++)
                {
                    var q = Vector2.Lerp(a, b, k / (float)n);
                    Fill(new Rect(q.x - t / 2f, q.y - t / 2f, t, t), col);
                }
            }
        }

        void DrawTutorial()
        {
            PollTutorial();
            if (tutShow == null || !TutText.TryGetValue(tutShow, out var t)) return;
            bool action = TutAction(tutShow);
            if (action && (!GM.CanControl || GM.ActionSystem.EndTurnConfirmOpen)) return;   // 주사위 · 이동 연출이나 확인 창이 떠 있는 동안은 비켜 준다
            string todo = null; bool dim = false;
            var target = action ? TutTarget(tutShow, out todo, out dim) : null;
            Vector2[] diamond = action ? TutDiamond(tutShow) : null;   // 칸을 가리킬 때는 사각형 대신 그 칸의 마름모
            if (tutShow == "enemy" && tutEnemy != null && !tutEnemy.Dead)
            {
                var ec = ScreenOf(tutEnemy.transform.position + Vector3.up * (tutEnemy.VisualHeight * 0.5f));
                float eu = vh / (2f * GM.FogSystem.CameraOrtho);
                if (ec.HasValue && new Rect(0, 0, vw, vh).Contains(ec.Value)) target = new Rect(ec.Value.x - eu * 0.6f, ec.Value.y - eu * 0.85f, eu * 1.2f, eu * 1.7f);
            }

            // 명세서 02: 호박색 테두리 안내 상자. 눌러야 할 곳에는 노란 테두리 + 화살표 (화면 버튼이면 나머지를 어둡게)
            float w = Mathf.Min(target.HasValue ? 440f : 560f, vw - 40f);
            var body = new GUIContent(t.Body.Replace("{dice:knight}", Database.Unit("knight")?.DiceText ?? "")
                                            .Replace("{dice:berserker}", Database.Unit("berserker")?.DiceText ?? ""));
            float bh = wrap.CalcHeight(body, w - 28f);
            float todoH = todo != null ? 34f : 0f;
            float h = bh + todoH + 104f;
            var r = new Rect((vw - w) / 2f, vh * 0.16f, w, h);
            if (target.HasValue)
            {
                var s = new Rect(target.Value.x - 8, target.Value.y - 8, target.Value.width + 16, target.Value.height + 16);
                // 안내 상자가 누를 곳(과 유닛 둘레의 행동 메뉴)을 가리면 옆으로 비킨다
                var keep = new Rect(s.x - 90, s.y - 90, s.width + 180, s.height + 180);
                if (r.Overlaps(keep))
                {
                    bool right = s.center.x <= vw / 2f;
                    r.x = right ? vw - w - 16f : 16f;
                    if (right && r.Overlaps(minimapRect)) r.y = MinimapBottom + 8f;   // 미니맵을 가리지 않게
                }
                if (dim)
                {
                    var mask = new Color(0.03f, 0.024f, 0.04f, 0.55f);
                    Fill(new Rect(0, 0, vw, s.y), mask);
                    Fill(new Rect(0, s.yMax, vw, vh - s.yMax), mask);
                    Fill(new Rect(0, s.y, s.x, s.height), mask);
                    Fill(new Rect(s.xMax, s.y, vw - s.xMax, s.height), mask);
                }
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f);
                if (diamond != null) DrawDiamond(diamond, Color.Lerp(UiTex.Amber, UiTex.Yellow, pulse), 3f);
                else Frame(s, Color.Lerp(UiTex.Amber, UiTex.Yellow, pulse), 3f);
                // 아래를 가리키는 픽셀 화살표 (위아래로 통통)
                float ay = s.y - 26f - 8f * pulse;
                Fill(new Rect(s.center.x - 5, ay - 12, 10, 12), UiTex.Yellow);
                for (int i = 0; i < 7; i++) Fill(new Rect(s.center.x - 14 + i * 2f, ay + i * 2f, 28 - i * 4f, 2f), UiTex.Yellow);
            }
            UiTex.SpecPanel(r, UiTex.Amber, new Color(0.086f, 0.075f, 0.067f, 0.97f));
            Block(r);
            int step = System.Array.IndexOf(TutOrder, tutShow);
            var chip = new Rect(r.x + 14, r.y + 12, 70, 17);
            Fill(chip, new Color(UiTex.Amber.r, UiTex.Amber.g, UiTex.Amber.b, 0.5f));
            Fill(new Rect(chip.x + 1, chip.y + 1, chip.width - 2, chip.height - 2), new Color(0.24f, 0.16f, 0.08f));
            LocGUI.Label(chip, "<b><color=#d9852a>TUTORIAL</color></b>", tinyC);
            if (step >= 0) LocGUI.Label(new Rect(r.x, r.y + 12, w - 14, 18), $"<color=#ffd34d>{step + 1}/{TutOrder.Length}</color>", smallR);
            Shadow(new Rect(r.x + 14, r.y + 34, w - 28, 26), $"<b>{t.Title}</b>", label, UiTex.TextHi);
            LocGUI.Label(new Rect(r.x + 14, r.y + 62, w - 28, bh), body, wrap);
            if (todo != null)
            {
                var tr = new Rect(r.x + 14, r.y + 66 + bh, w - 28, 26);
                Fill(tr, new Color(UiTex.Amber.r, UiTex.Amber.g, UiTex.Amber.b, 0.25f));
                Fill(new Rect(tr.x, tr.y, 3, tr.height), UiTex.Yellow);
                LocGUI.Label(new Rect(tr.x + 10, tr.y + 3, tr.width - 14, 20), $"<b><color=#ffd34d>할 일</color>  {todo}</b>", small);
            }
            var nextR = action ? new Rect(r.xMax - 14 - 112, r.yMax - 40, 112, 28) : new Rect(r.x + 14, r.yMax - 40, 112, 28);
            if (SpecButton(nextR, action ? "이 단계 넘기기" : "<b>다음 ▶</b>", !action)) { TutDone(tutShow); return; }
            var skip = new Rect(r.x + 134, r.yMax - 40, 96, 28);
            if (skip.Contains(Event.current.mousePosition)) uiTip = "안내를 모두 끕니다. 설정에서 다시 볼 수 있습니다.";
            if (SpecButton(skip, "모두 끄기", false))
            {
                PlayerPrefs.SetInt(TutOffKey, 1);
                PlayerPrefs.Save();
                tutShow = null;
            }
        }
    }
}
