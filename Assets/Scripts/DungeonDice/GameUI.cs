using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>IMGUI 기반 HUD. 세로 900 가상 해상도 기준으로 스케일된다.</summary>
    public partial class GameUI : MonoBehaviour
    {
        public GameManager GM;
        public bool ShowHelp = true;

        const float RefHeight = 900f;
        const float CardW = 128f, CardH = 206f, CardGap = 8f;
        const float CardArtH = 80f;           // 카드 상단 그림 높이 (그림은 60x40을 2배로)

        float scale = 1f, vw, vh;
        bool stylesReady;
        Font font;
        GUIStyle label, labelC, small, smallC, smallR, tinyWrap, tiny, tinyC, title, wrap, popup, popupBig, bigC, diceNum, cardName, cardText;

        readonly List<Rect> blockers = new List<Rect>();

        static readonly Color PanelColor = new Color(0.06f, 0.055f, 0.08f, 0.9f);
        static readonly Color Gold = new Color(1f, 0.82f, 0.3f);
        static readonly Color UnitCardCol = new Color(0.22f, 0.42f, 0.85f);
        static readonly Color BuildingCardCol = new Color(0.78f, 0.5f, 0.18f);
        static readonly Color SkillCardCol = new Color(0.58f, 0.3f, 0.82f);
        static readonly string[] AbilityKeyNames = { "Q", "E", "F", "R" };

        public bool IsPointerOverUI()
        {
            var pp = TouchInput.PointerPosition();
            if (!pp.HasValue) return false;
            Vector2 p = pp.Value;
            p.y = Screen.height - p.y;
            p /= scale;
            foreach (var r in blockers) if (r.Contains(p)) return true;
            return false;
        }

        void InitStyles()
        {
            font = Font.CreateDynamicFontFromOSFont(
                new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "AppleGothic", "Noto Sans CJK KR", "Noto Sans KR", "Arial" }, 16);
            GUI.skin.font = font;

            label = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true, wordWrap = false };
            label.normal.textColor = Color.white;
            labelC = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            small = new GUIStyle(label) { fontSize = 12 };
            smallC = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
            smallR = new GUIStyle(small) { alignment = TextAnchor.UpperRight };
            tinyWrap = new GUIStyle(label) { fontSize = 11, wordWrap = true };
            tiny = new GUIStyle(label) { fontSize = 11 };
            tinyC = new GUIStyle(tiny) { alignment = TextAnchor.MiddleCenter };
            wrap = new GUIStyle(small) { wordWrap = true };
            title = new GUIStyle(label) { fontSize = 18, fontStyle = FontStyle.Bold };
            popup = new GUIStyle(labelC) { fontSize = 19, fontStyle = FontStyle.Bold };
            popupBig = new GUIStyle(labelC) { fontSize = 27, fontStyle = FontStyle.Bold };
            cardName = new GUIStyle(label) { fontSize = 15, fontStyle = FontStyle.Bold, clipping = TextClipping.Clip };
            cardText = new GUIStyle(label) { fontSize = 12, wordWrap = true };
            bigC = new GUIStyle(labelC) { fontSize = 34, fontStyle = FontStyle.Bold };
            diceNum = new GUIStyle(labelC) { fontSize = 40, richText = false };
            if (UiTex.PixelFont != null) diceNum.font = UiTex.PixelFont;
            stylesReady = true;
        }

        void Start()
        {
            CardPortraits.Ensure(gameObject);
            CardPortraits.Prewarm();
        }

        void OnGUI()
        {
            if (GM == null || GM.Map == null) return;
            if (!stylesReady) InitStyles();
            GUI.skin.font = font;

            scale = Mathf.Clamp(Screen.height / RefHeight, 0.6f, 3f);
            vw = Screen.width / scale;
            vh = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            if (Event.current.type == EventType.Repaint) blockers.Clear();
            uiTip = null;

            DrawWorldLabels();
            if (MenuOpen)
            {
                // 메뉴가 열려 있으면 다른 HUD는 그리지 않는다 (뒤쪽 버튼이 클릭되지 않게)
                DrawMenu();
                DrawAchievementToast();
                return;
            }
            DrawFloorOverlay();
            DrawPathMarkers();
            // NPC 대화: 연애 시뮬레이션식 대화창만 (다른 HUD는 숨김)
            bool modal = GM.ActiveNpc != null;
            if (modal)
            {
                DrawTopBar();
                DrawNpcDialog();
                DrawTooltip();
                DrawAchievementToast();
                return;
            }
            DrawTopBar();
            DrawBossBar();
            DrawMinimap();
            DrawSynergies();
            DrawQuestTracker();
            DrawBossAlert();
            DrawWorldAlert();
            float y = DrawUnitPanel();
            y = DrawItemSlots(y);
            if (GM.GemsOn) y = DrawUpkeepStrip(y);
            if (ShowHelp && !DevOpen) DrawHelp(y + 8);
            DrawLog();
            DrawDevPanel();
            if (GM.GemsOn) DrawUpkeepPanel();
            DrawHand();
            DrawEndTurn();
            DrawTouchButtons();
            if (!modal) DrawRadial();
            DrawEndTurnConfirm();
            DrawModeBanner();
            DrawDragBox();
            DrawDice();
            DrawTooltip();
            DrawGameOver();
            DrawAchievementToast();
        }

        // ── 기본 도우미 ───────────────────────────────────
        void Block(Rect r)
        {
            if (Event.current.type == EventType.Repaint) blockers.Add(r);
        }

        /// <summary>현재 GUI.color(알파 페이드 포함)에 곱해서 채운다.</summary>
        static void Fill(Rect r, Color c) => UiTex.Fill(r, c);

        static void Frame(Rect r, Color c, float t = 2f) => UiTex.Frame(r, c, t);

        void Panel(Rect r)
        {
            Fill(r, PanelColor);
            Fill(new Rect(r.x, r.y, r.width, 2), new Color(1f, 1f, 1f, 0.08f));
            Block(r);
        }

        static void Shadow(Rect r, string text, GUIStyle style, Color color)
        {
            var old = style.normal.textColor;
            style.normal.textColor = new Color(0, 0, 0, color.a * 0.85f);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);
            style.normal.textColor = color;
            GUI.Label(r, text, style);
            style.normal.textColor = old;
        }

        bool Button(Rect r, string text, Color bg, bool enabled = true, GUIStyle style = null)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            var c = enabled ? (hover ? bg * 1.3f : bg) : new Color(0.22f, 0.22f, 0.24f);
            c.a = 1f;
            Fill(r, c);
            Shadow(r, text, style ?? labelC, enabled ? Color.white : new Color(0.55f, 0.55f, 0.55f));
            Block(r);
            return GUI.Button(r, GUIContent.none, GUIStyle.none) && enabled;
        }

        void HpBar(Rect r, int hp, int max, Color color, int shield = 0)
        {
            Fill(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), new Color(0, 0, 0, 0.85f));
            Fill(r, new Color(0.25f, 0.08f, 0.08f));
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01((float)hp / max), r.height), color);
            if (shield > 0)
                Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01((float)shield / max), r.height * 0.4f), new Color(0.6f, 0.85f, 1f));
        }

        /// <summary>
        /// 체력바 위 미리보기: 공격으로 사라질 부분은 깜빡이고(치명 시 추가로 사라질 부분은 옅게), 회복으로 찰 부분은 연두색.
        /// 바 위에 "-5" / "+4" / "공격 +2" 같은 숫자.
        /// </summary>
        void DrawHpPreview(Rect r, Unit u, EffectPreview p)
        {
            float max = Mathf.Max(1, u.MaxHp);
            float blink = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 10f);
            string label = null;
            Color labelCol = Color.white;
            if (p.Dmg > 0)
            {
                int loss = GameManager.HpLoss(u, p.Dmg), lossC = GameManager.HpLoss(u, p.CritDmg);
                if (lossC > loss)
                    Fill(new Rect(r.x + r.width * (u.Hp - lossC) / max, r.y, r.width * (lossC - loss) / max, r.height), new Color(1f, 0.85f, 0.3f, 0.35f + 0.25f * blink));
                if (loss > 0)
                    Fill(new Rect(r.x + r.width * (u.Hp - loss) / max, r.y, r.width * loss / max, r.height), new Color(1f, 1f, 1f, 0.35f + 0.6f * blink));
                if (u.Shield > 0)
                    Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(Mathf.Min(u.Shield, p.Dmg) / max), r.height * 0.4f), new Color(1f, 1f, 1f, 0.5f * blink));
                label = loss >= u.Hp ? $"-{loss} 처치" : lossC > loss ? $"-{loss}~{lossC}" : $"-{loss}";
                if (p.HitPct < 100) label += $" {p.HitPct}%";
                labelCol = loss >= u.Hp ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.55f, 0.45f);
            }
            else if (p.Heal > 0)
            {
                int gain = Mathf.Min(p.Heal, u.MaxHp - u.Hp);
                if (gain > 0) Fill(new Rect(r.x + r.width * u.Hp / max, r.y, r.width * gain / max, r.height), new Color(0.55f, 1f, 0.6f, 0.4f + 0.5f * blink));
                label = $"+{gain}";
                labelCol = new Color(0.55f, 1f, 0.6f);
            }
            var extra = new List<string>();
            if (p.Atk > 0) extra.Add($"공격+{p.Atk}");
            if (p.Shield > 0) extra.Add($"보호막+{p.Shield}");
            if (p.Ap > 0) extra.Add($"AP+{p.Ap}");
            if (p.DotTotal > 0) extra.Add($"지속 {p.DotTotal}");
            if (p.Stun) extra.Add("기절");
            if (extra.Count > 0) { label = (label != null ? label + " " : "") + string.Join(" ", extra); if (p.Dmg <= 0 && p.Heal <= 0) labelCol = new Color(1f, 0.85f, 0.4f); }
            if (label != null) Shadow(new Rect(r.x - 40, r.y - 17, r.width + 80, 15), $"<b>{label}</b>", tinyC, labelCol);
        }

        static Color CardColor(CardType t) =>
            t == CardType.Unit ? UnitCardCol : t == CardType.Building ? BuildingCardCol : SkillCardCol;

        static string CardTypeName(CardType t) =>
            t == CardType.Unit ? "유닛" : t == CardType.Building ? "건물" : "스킬";

        // ── 월드 라벨 ─────────────────────────────────────
        void DrawWorldLabels()
        {
            var cam = GM.Cam;
            if (cam == null) return;

            // 거대 웜 예고: 길 가운데에 남은 턴
            var wt = GM.WormLabelTile;
            if (wt.HasValue && GM.Map.FloorOf(wt.Value) == GM.ViewFloor)
            {
                var wp = cam.WorldToScreenPoint(GameManager.GridToWorld(wt.Value) + Vector3.up * 0.6f);
                if (wp.z > 0)
                {
                    var wg = new Vector2(wp.x / scale, (Screen.height - wp.y) / scale);
                    int left = GM.WormTurnsLeft;
                    bool blink = left <= 1 && ((int)(Time.time * 3f)) % 2 == 0;
                    Shadow(new Rect(wg.x - 80, wg.y - 10, 160, 20), left <= 1 ? "거대 웜 — 이번 턴 끝!" : $"거대 웜 — {left}턴 뒤", smallC, blink ? Color.white : new Color(1f, 0.5f, 0.3f));
                }
            }

            foreach (var u in GM.Units)
            {
                if (!GM.Seen(u)) continue;   // 어둠 속의 적은 표시하지 않음
                // 멀쩡한 방해물은 다쳤거나 마우스를 올렸을 때만 표시 (화면이 복잡해지지 않도록)
                if (u.Def.IsObstacle && u.Hp >= u.MaxHp && GM.HoverUnit != u) continue;
                var sp = cam.WorldToScreenPoint(u.transform.position + Vector3.up * (u.VisualHeight + 0.2f));
                if (sp.z < 0 || sp.x < -50 || sp.y < -50 || sp.x > Screen.width + 50 || sp.y > Screen.height + 50) continue;
                var g = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
                if (u.Flying && GM.UnitAtLayer(u.Pos, false) != null) g.y -= 34;   // 지상 유닛과 겹친 공중 유닛은 라벨을 위로

                var barCol = u.IsNeutral ? new Color(0.75f, 0.6f, 0.4f) :
                    u.IsPlayer ? (u.IsBuilding ? new Color(0.4f, 0.7f, 1f) : new Color(0.3f, 0.85f, 0.4f)) : new Color(0.95f, 0.3f, 0.25f);
                HpBar(new Rect(g.x - 25, g.y, 50, 6), u.Hp, u.MaxHp, barCol, u.Shield);
                Shadow(new Rect(g.x - 30, g.y + 6, 60, 15), u.Shield > 0 ? $"{u.Hp}+{u.Shield}" : $"{u.Hp}/{u.MaxHp}", tinyC, Color.white);
                if (GM.HpPreviews.TryGetValue(u, out var pv)) DrawHpPreview(new Rect(g.x - 25, g.y, 50, 6), u, pv);

                var st = u.StatusText();
                if (st.Length > 0) Shadow(new Rect(g.x - 80, g.y + 19, 160, 15), st, tinyC, new Color(0.8f, 1f, 0.6f));

                string tag = null;
                Color tagColor = Color.white;
                if (u.IsPlayer && !u.IsBuilding)
                {
                    if (u.StunnedThisTurn) { tag = "기절"; tagColor = new Color(0.6f, 0.75f, 1f); }
                    else if (u.Vigil) { tag = u.Order != null && u.Order.Target != null ? $"경계 → {u.Order.Target.Def.Name}" : "경계"; tagColor = new Color(1f, 0.75f, 0.45f); }
                    else if (!u.Rolled) { tag = u.BonusAp > 0 ? $"주사위 ● (+{u.BonusAp})" : "주사위 ●"; tagColor = new Color(0.7f, 0.8f, 1f); }
                    else if (u.Ap > 0) { tag = $"AP {u.Ap}"; tagColor = Gold; }
                    else { tag = "행동 완료"; tagColor = new Color(0.6f, 0.6f, 0.6f); }
                }
                else if (u.Team == Team.Enemy && u.Aggro && !u.IsBuilding) { tag = "!"; tagColor = new Color(1f, 0.4f, 0.3f); }
                else if (u.Broken) { tag = $"{u.Def.Name} (망가짐)"; tagColor = new Color(1f, 0.6f, 0.4f); }
                else if (u.Def.IsObstacle) { tag = u.Def.Name; tagColor = new Color(0.8f, 0.7f, 0.55f); }
                else if (u.IsBuilding) { tag = u.Def.Name; tagColor = new Color(0.85f, 0.85f, 0.9f); }
                if (tag != null) Shadow(new Rect(g.x - 60, g.y - 17, 120, 15), tag, tinyC, tagColor);
                var hk = GameManager.HotkeyLabel(u);   // 숫자 단축키
                if (hk != null) { Fill(new Rect(g.x - 40, g.y - 3, 13, 13), new Color(0.1f, 0.15f, 0.3f, 0.85f)); Shadow(new Rect(g.x - 40, g.y - 4, 13, 14), hk, tinyC, new Color(0.75f, 0.88f, 1f)); }
            }

            foreach (var p in GM.Popups)
            {
                if (!GM.IsVisibleWorld(p.World)) continue;
                var sp = cam.WorldToScreenPoint(p.World);
                if (sp.z < 0) continue;
                var g = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
                var c = p.Color;
                c.a = Mathf.Clamp01(1.4f - p.Age);
                if (p.Big)
                {
                    // 치명타: 크게 튀어나왔다가 줄어듦
                    float pop = 1f + 0.5f * Mathf.Exp(-p.Age * 9f);
                    var oldM = GUI.matrix;
                    GUIUtility.ScaleAroundPivot(new Vector2(pop, pop), g * scale);
                    Shadow(new Rect(g.x - 160, g.y - 20, 320, 40), p.Text, popupBig, c);
                    GUI.matrix = oldM;
                }
                else Shadow(new Rect(g.x - 110, g.y - 14, 220, 28), p.Text, popup, c);
            }
        }

        // ── HUD ───────────────────────────────────────────
        void DrawTopBar()
        {
            var r = new Rect(0, 0, vw, 38);
            Panel(r);
            string phase = GM.Phase switch
            {
                GamePhase.Player => "<color=#7fb2ff>플레이어 턴</color>",
                GamePhase.Enemy => "<color=#ff7a6a>적의 턴</color>",
                GamePhase.Victory => "<color=#ffd34d>클리어!</color>",
                _ => "<color=#999999>패배</color>",
            };
            string treasure = GM.TreasureTaken ? "<color=#ffd34d>획득</color>" : "미획득";
            string portal = GM.PortalUnit != null && !GM.PortalUnit.Dead ? $"{GM.PortalUnit.Hp}/{GM.PortalUnit.MaxHp}" : "<color=#ff6060>파괴</color>";
            int idle = GM.TurnsWithoutFight;
            string calm = GM.Stalker != null ? " · <color=#c080ff>추적자 출현!</color>"
                : idle >= Database.StalemateWarn ? $" · <color=#c080ff>대치 {idle}/{Database.StalemateTurns}턴</color>" : "";
            string time = GM.IsNight ? $"<color=#8fa8ff>☾ 밤 {GM.TurnsLeftInPhase}</color>" : $"<color=#ffd890>☀ 낮 {GM.TurnsLeftInPhase}</color>";
            var timeRect = new Rect(110, 4, 190, 30);
            if (timeRect.Contains(Event.current.mousePosition)) uiTip = GM.TimeEffectsText();   // 낮/밤 효과 설명
            int eta = GM.WaveEta, waveAlive = GM.WaveUnitsAlive;
            string wave = eta >= 0 ? $" · <color=#ff7a5a>웨이브 {(eta == 0 ? "곧" : eta + "턴")}</color>" : "";
            if (waveAlive > 0) wave += $" · <color=#ff7a5a>행군 {waveAlive}</color>";
            GUI.Label(new Rect(14, 8, GM.GemsOn ? vw - 690 : vw - 560, 24),
                $"턴 {GM.Turn} {time} · {phase} · <color=#ffd34d>골드 {GM.Gold}</color>{(GM.NextIncome > 0 ? $" (+{GM.NextIncome})" : "")} · " +
                $"보너스 {GM.BonusCardsThisTurn}/{Database.MaxBonusCardsPerTurn} · 적 {GM.EnemyCount} · 보물 {treasure} · 본진 {portal}{calm}{wave}",
                label);

            if (GM.GemsOn)
            {
                // 다운잼 (유지비) — 클릭하면 유지비 설정 창
                var gemRect = new Rect(vw - 676, 5, 124, 28);
                int upkeep = GM.TotalUpkeep;
                bool shortGems = GM.Gems < upkeep;
                if (Button(gemRect, $"<color=#d9b3ff>다운잼 {GM.Gems}</color> <size=11><color={(shortGems ? "#ff7a7a" : "#b9a0d8")}>-{upkeep}/턴</color></size>",
                        GM.UpkeepOpen ? new Color(0.35f, 0.22f, 0.45f) : new Color(0.2f, 0.15f, 0.27f), true, smallC))
                    GM.UpkeepOpen = !GM.UpkeepOpen;
                if (gemRect.Contains(Event.current.mousePosition))
                    uiTip = $"다운잼 — 유닛/건물의 유지비. 매 턴 시작에 자동으로 나눠 줍니다 (이번 턴 +{GM.GemsGainedThisTurn}).\n" +
                            $"본진의 다운잼 샘: 매 턴 +{Database.GemIncome}. 못 받은 유닛은 {Database.StarveGrace}턴까지 배고픔만, 그 뒤로 굶주림 1단계마다 체력·공격·방어 -10%, {Database.StarveMax}단계면 소멸. 다시 먹어도 {Database.StarveRecoverTurns}턴에 1단계씩만 회복.\n" +
                            "얻는 법: 몬스터 처치(가장 많이) · 퀘스트 · 상인 · 다운잼 주머니 카드 · 다운잼 결정/조각 채취\n클릭 / U: 누구에게 줄지 설정" +
                            (shortGems ? "\n<color=#ff7a7a>다음 턴 유지비가 모자랍니다!</color>" : "");
            }

            // 오른쪽 위: 던전 자원 + 플레이 타임
            var resRect = new Rect(vw - 548, 4, 210, 30);
            if (resRect.Contains(Event.current.mousePosition))
                uiTip = "던전 자원 — 판이 끝나면 캠프로 가져가 건물을 짓고 강화합니다.\n승리: 100% · 패배/중도 귀환: 50%\n처치·상자·방해물·둥지·웨이브 격퇴·상인 구출로 얻습니다.";
            GUI.Label(new Rect(resRect.x, 9, resRect.width, 22),
                $"<color=#d9a066>목재 {GM.RunWood}</color> <color=#c8ccd8>석재 {GM.RunStone}</color> <color=#8fd8ff>마정석 {GM.RunCrystal}</color>", small);
            var timeR = new Rect(vw - 334, 5, 100, 28);
            Fill(timeR, new Color(0f, 0f, 0f, 0.45f));
            // 시간 제한은 타임 어택에서만. 평소에는 플레이 타임만 보여 준다 (한 판 약 30분 분량으로 설계)
            bool late = GM.TimeLimitOn && GM.PlayTime >= Database.RunWarnMinutes * 60f;
            if (late) Fill(timeR, new Color(0.6f, 0.15f, 0.05f, 0.35f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f)));
            Shadow(timeR, late ? $"<size=11>남은</size> {GameManager.FormatTime(GM.RunTimeLeft)}" : $"<size=11>TIME</size> {GameManager.FormatTime(GM.PlayTime)}",
                labelC, late ? new Color(1f, 0.6f, 0.4f) : new Color(0.85f, 0.92f, 1f));
            if (timeR.Contains(Event.current.mousePosition))
                uiTip = GM.TimeLimitOn
                    ? $"타임 어택: {Database.RunWarnMinutes:0}분에 경고, {Database.RunLimitMinutes:0}분이 되면 던전이 무너져 자동 귀환 (자원 50%)\n보스는 {GenTuning.BossWakeMinutes}분이 지나면 시간만으로도 깨어납니다."
                    : $"플레이 타임 (메뉴가 열려 있는 동안은 멈춤)\n시간 제한은 없습니다. 한 판은 약 {Database.TargetRunMinutes:0}분 안에 깰 수 있는 분량입니다.";

            if (Button(new Rect(vw - 118, 5, 108, 28), "메뉴  [Esc]", new Color(0.3f, 0.25f, 0.35f), true, smallC))
                MenuOpen = true;
            if (Button(new Rect(vw - 226, 5, 50, 28), "◀ C", new Color(0.22f, 0.25f, 0.32f), true, smallC))
                GM.RotateCamera(-1);
            if (Button(new Rect(vw - 172, 5, 50, 28), "Z ▶", new Color(0.22f, 0.25f, 0.32f), true, smallC))
                GM.RotateCamera(1);
        }

        /// <summary>보스 전투 중에는 보스 체력바, 그 전에는 각성 게이지(처치 + 턴)와 해골.</summary>
        void DrawBossBar()
        {
            Unit boss = null;
            foreach (var u in GM.Units) if (u.Def.Boss && !u.Dead) { boss = u; break; }
            if (boss == null) return;
            if (!GM.BossBattle) { DrawWakeGauge(); return; }
            float w = Mathf.Clamp(vw - 760f, 200f, 420f);
            var r = new Rect((vw - w) / 2f, 44, w, 30);
            Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(0, 0, 0, 0.75f));
            Shadow(new Rect(r.x, r.y - 1, r.width, 16), $"<b>{boss.Def.Name}</b>  {boss.Hp}/{boss.MaxHp}", tinyC, new Color(1f, 0.75f, 0.55f));
            HpBar(new Rect(r.x + 6, r.y + 17, r.width - 12, 8), boss.Hp, boss.MaxHp, new Color(0.85f, 0.35f, 0.15f), boss.Shield);
            string sub;
            if (GM.BossState == BossPhase.Dormant)
                sub = "<color=#a0a0b0>잠들어 있음</color> — " + string.Join(" · ", GM.BossWakeParts());
            else if (GM.PortalUnit != null && !GM.PortalUnit.Dead)
                sub = $"<color=#ff7050>진군 중</color> — 본진까지 {GM.Map.FloorDist(boss.Pos, GM.PortalUnit.Pos)}칸" + (GM.Map.MultiFloor ? $" ({GM.Map.FloorName(GM.Map.FloorOf(boss.Pos))})" : "");
            else sub = "";
            Shadow(new Rect(r.x - 60, r.y + 30, r.width + 120, 15), sub, tinyC, new Color(1f, 0.75f, 0.6f));
        }

        /// <summary>보스가 깨어난 순간 화면 중앙에 크게 알림.</summary>
        void DrawBossAlert()
        {
            float t = Time.time - GM.BossAlertTime;
            if (t < 0f || t > 3.2f || string.IsNullOrEmpty(GM.BossAlert)) return;
            float a = t < 0.2f ? t / 0.2f : t > 2.6f ? (3.2f - t) / 0.6f : 1f;
            bool blink = ((int)(t * 6f)) % 2 == 0 && t < 1f;
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, a);
            var r = new Rect(0, vh * 0.28f, vw, 96);
            Fill(r, new Color(0.25f, 0.03f, 0.02f, 0.75f));
            Fill(new Rect(0, r.y, vw, 3), new Color(1f, 0.35f, 0.2f));
            Fill(new Rect(0, r.yMax - 3, vw, 3), new Color(1f, 0.35f, 0.2f));
            Shadow(new Rect(0, r.y + 10, vw, 46), "!!  보스 전투  !!", bigC, blink ? Color.white : new Color(1f, 0.55f, 0.35f));
            Shadow(new Rect(0, r.y + 58, vw, 26), $"{GM.BossAlert} — 오크 족장이 본진으로 진군합니다!", labelC, new Color(1f, 0.85f, 0.75f));
            GUI.color = old;
        }

        // ── 미니맵 ────────────────────────────────────────
        Rect minimapRect;

        /// <summary>
        /// 오른쪽 위 로그 아래의 미니맵. 클릭/드래그로 카메라 이동.
        /// 다층 던전이면 지금 보고 있는 층만 보여 주고, 위쪽 층 탭(B1/1F/2F)으로 다른 층을 본다.
        /// </summary>
        void DrawMinimap()
        {
            var tex = GM.Minimap;
            if (tex == null) return;
            var area = GM.MinimapArea;
            float max = 200f;
            float s = max / Mathf.Max(area.width, area.height);
            float w = area.width * s, h = area.height * s;
            var panel = new Rect(vw - 10 - max - 12, 46 + 10 * 18 + 16 + 8, max + 12, max + 30);
            Panel(panel);
            GUI.Label(new Rect(panel.x + 8, panel.y + 3, panel.width, 18), "<b>미니맵</b>", tiny);
            int floors = GM.FloorCount;
            if (floors > 1)
            {
                // 층 탭: 위층이 오른쪽. 아군이 있는 층은 초록 점, 웨이브/교전 층은 붉은 점
                float tw = 34f;
                for (int f = 0; f < floors; f++)
                {
                    var tr = new Rect(panel.xMax - 6 - (floors - f) * (tw + 2), panel.y + 2, tw, 17);
                    bool on = f == GM.ViewFloor;
                    if (Button(tr, on ? $"<b>{GM.FloorName(f)}</b>" : GM.FloorName(f), on ? new Color(0.25f, 0.45f, 0.6f) : new Color(0.18f, 0.18f, 0.24f), true, tinyC))
                        GM.ShowFloor(f);
                    bool ally = false, foe = f == GM.OffscreenBattleFloor && Time.unscaledTime - GM.OffscreenBattleTime < 8f;
                    foreach (var u in GM.Units) if (u.Controllable && !u.Dead && GM.Map.FloorOf(u.Pos) == f) { ally = true; break; }
                    if (ally) Fill(new Rect(tr.x + 2, tr.y + 2, 4, 4), new Color(0.35f, 1f, 0.45f));
                    if (foe) Fill(new Rect(tr.xMax - 6, tr.y + 2, 4, 4), ((int)(Time.time * 4f)) % 2 == 0 ? new Color(1f, 0.3f, 0.2f) : Color.white);
                    if (tr.Contains(Event.current.mousePosition))
                        uiTip = $"{GM.FloorName(f)} 보기" + (f == GM.Map.FloorOf(GM.Map.Portal) ? " (본진)" : "") + (f == GM.Map.FloorOf(GM.Map.BossSpawn) ? " (오크 족장)" : "") + (ally ? "\n아군이 있는 층" : "");
                }
            }
            var r = new Rect(panel.x + 6 + (max - w) / 2f, panel.y + 22 + (max - h) / 2f, w, h);
            minimapRect = r;
            Fill(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), new Color(0, 0, 0, 1));
            // 텍스처는 맵 전체 (아래가 0행): 이 층 영역만 잘라서 그린다
            float W = GM.Map.Width, H = GM.Map.Height;
            var uv = new Rect(area.x / W, (H - area.yMax) / H, area.width / W, area.height / H);
            GUI.DrawTextureWithTexCoords(r, tex, uv, false);

            bool InArea(Vector2Int p) => area.Contains(p);
            Vector2 ToMini(Vector2Int p) => new Vector2(r.x + (p.x - area.x + 0.5f) * s, r.y + (p.y - area.y + 0.5f) * s);
            float dot = Mathf.Max(2f, s * 1.4f);
            foreach (var u in GM.Units)
            {
                if (!InArea(u.Pos)) continue;
                bool boss = u.Def.Boss && GM.BossState == BossPhase.Awake;
                if (!GM.Seen(u) && !boss) continue;
                var c = u.IsNeutral ? new Color(0.6f, 0.5f, 0.38f) :
                    u.IsPlayer ? (u.IsBuilding ? new Color(0.4f, 0.7f, 1f) : new Color(0.35f, 1f, 0.45f)) : new Color(1f, 0.25f, 0.2f);
                float d = dot;
                if (u.Def.IsObstacle) d = dot * 0.7f;
                if (boss)
                {
                    c = ((int)(Time.time * 4f)) % 2 == 0 ? new Color(1f, 0.55f, 0.1f) : Color.white;   // 보스 경보: 깜빡임
                    d = dot * 2f;
                }
                if (u.Def.IsPortal) d = dot * 1.8f;
                var m = ToMini(u.Pos);
                Fill(new Rect(m.x - d / 2f, m.y - d / 2f, d, d), c);
            }

            // 웨이브 경로 (붉은 점) / 출발 지점
            foreach (var (spawn, path, spawned) in GM.WaveRoutes())
            {
                var pc = new Color(1f, 0.3f, 0.2f, spawned ? 0.55f : 0.9f);
                for (int i = 0; i < path.Count; i += 2)
                {
                    if (!InArea(path[i])) continue;
                    var pm = ToMini(path[i]);
                    Fill(new Rect(pm.x - 1f, pm.y - 1f, 2f, 2f), pc);
                }
                if (!spawned && InArea(spawn))
                {
                    var sm = ToMini(spawn);
                    float sd = dot * 2.4f;
                    Fill(new Rect(sm.x - sd / 2f, sm.y - sd / 2f, sd, sd), ((int)(Time.time * 3f)) % 2 == 0 ? new Color(1f, 0.2f, 0.1f) : Color.white);
                }
            }
            if (GM.EventMerchant != null && InArea(GM.EventMerchant.Pos))
            {
                var mm = ToMini(GM.EventMerchant.Pos);
                float md = dot * 2f;
                Fill(new Rect(mm.x - md / 2f, mm.y - md / 2f, md, md), GM.MerchantUnderAttack && ((int)(Time.time * 3f)) % 2 == 0 ? Color.white : new Color(1f, 0.8f, 0.3f));
            }

            // 카메라 위치
            if (InArea(GM.CameraTile))
            {
                var cm = ToMini(GM.CameraTile);
                float cw = GM.CameraOrtho * 2.4f * s, ch = GM.CameraOrtho * 2f * s;
                Frame(new Rect(cm.x - cw / 2f, cm.y - ch / 2f, cw, ch), new Color(1f, 1f, 1f, 0.8f), 1f);
            }

            var e = Event.current;
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && r.Contains(e.mousePosition))
            {
                GM.LookAtTile(new Vector2Int(area.x + Mathf.FloorToInt((e.mousePosition.x - r.x) / s), area.y + Mathf.FloorToInt((e.mousePosition.y - r.y) / s)));
                e.Use();
            }
        }

        /// <summary>층을 옮길 때 화면이 잠깐 어두워짐 + 다른 층 교전 알림.</summary>
        void DrawFloorOverlay()
        {
            float t = Time.unscaledTime - GM.FloorFadeTime;
            if (t >= 0f && t < 0.35f)
            {
                float a = t < 0.08f ? 0.85f : Mathf.Lerp(0.85f, 0f, (t - 0.08f) / 0.27f);
                Fill(new Rect(0, 0, vw, vh), new Color(0f, 0f, 0f, a));
            }
            if (GM.FloorCount <= 1) return;
            // 지금 층 이름 (화면 왼쪽 아래 손패 위)
            Shadow(new Rect(12, vh - 232, 200, 22), $"<b>{GM.FloorName(GM.ViewFloor)}</b> <size=11>/ {GM.FloorCount}층</size>", labelC, new Color(0.7f, 0.88f, 1f));
            int bf = GM.OffscreenBattleFloor;
            if (bf >= 0 && bf != GM.ViewFloor && Time.unscaledTime - GM.OffscreenBattleTime < 8f)
            {
                bool upper = bf > GM.ViewFloor;
                var br = new Rect(vw / 2f - 110, upper ? 82 : vh - 260, 220, 28);
                if (Button(br, $"{(upper ? "▲" : "▼")} {GM.FloorName(bf)} 교전 중  (클릭: 이동)", new Color(0.55f, 0.15f, 0.1f, 0.9f), true, smallC))
                    GM.GoToOffscreenBattle();
            }
        }

        /// <summary>선택된 유닛/건물 정보와 스킬 버튼. 패널 아래쪽 y를 돌려준다.</summary>
        float DrawUnitPanel()
        {
            var u = GM.Selected;
            if (u == null || u.Dead)
            {
                var r0 = new Rect(10, 46, 280, 50);
                Panel(r0);
                GUI.Label(new Rect(r0.x + 12, r0.y + 8, r0.width - 24, 40), "유닛을 클릭해서 선택하세요. (Tab: 다음 유닛 · 적을 누르면 적 정보)", wrap);
                return r0.yMax;
            }

            var abilities = u.Def.Abilities;
            const float PW = 280f, IW = PW - 24f;
            // 긴 설명은 줄바꿈: 미리 높이를 재서 패널 크기에 반영 (잘리지 않게)
            float extra = 0f;
            string bText = null;
            float bTextH = 0f;
            var abDescH = new float[abilities.Length];
            string stText = u.StatusText();
            float stH = stText.Length > 0 ? Mathf.Max(18f, tinyWrap.CalcHeight(new GUIContent(stText), IW)) : 18f;
            string sumText = u.IsPlayer ? $"<color=#9a9a9a>이번 턴:</color> <color=#dddddd>{u.TurnSummary()}</color>" : "";
            float sumH = u.IsPlayer ? Mathf.Max(18f, tinyWrap.CalcHeight(new GUIContent(sumText), IW)) : 18f;
            string extraLine = UnitExtraLine(u);
            float extraH = extraLine != null ? tinyWrap.CalcHeight(new GUIContent(extraLine), IW) + 2f : 0f;
            if (u.IsBuilding && !u.Broken)
            {
                string hint = u.IsPlayer && !u.Def.IsPortal ? "\n<color=#888888>체력이 0이 되면 망가짐 (재건/철거 가능)</color>" : "";
                string range = u.Def.AtkAura > 0 ? $"\n<color=#ffb070>효과 범위: {u.Def.AuraRange}칸 이내</color>" : u.Def.HealAura > 0 ? $"\n<color=#9fe89f>효과 범위: {u.Def.HealAuraRange}칸 이내</color>" : "";
                string npc = u.IsNpc ? $"\n<color=#9fe0d0>{GM.NpcHint(u)}</color>" : "";
                string mine = u.Def.Income > 0 && u.IsPlayer ? $"\n<color=#ffd34d>남은 수입 {Mathf.Max(0, Database.MinePayouts - u.IncomePaid)}/{Database.MinePayouts}번</color>" : "";
                bText = $"<color=#bbbbbb>{u.Def.Desc}</color>{mine}{range}{hint}{npc}";
                bTextH = wrap.CalcHeight(new GUIContent(bText), IW);
            }
            else if (!u.IsBuilding)
            {
                for (int i = 0; i < abilities.Length; i++)
                {
                    abDescH[i] = Mathf.Max(18f, tinyWrap.CalcHeight(new GUIContent(Database.Ability(abilities[i]).Desc), IW - 16));
                    extra += abDescH[i] - 18f;
                }
                extra += stH - 18f + sumH - 18f + extraH;
            }
            // 태세 / 거리 강화 / 밤 보정 문구
            var sParts = new List<string>();
            if (u.IsPlayer)
                sParts.Add(u.Stance == Stance.None ? "<color=#999999>태세: 일반 — 유닛 옆 [전투] 메뉴에서 방어·휴식·매복</color>"
                    : $"<color=#cfe3ff>태세: {GameManager.StanceName(u.Stance)} — {GameManager.StanceDesc(u.Def, u.Stance)}</color>" + (u.StanceLocked ? " <color=#ff9a7a>[고정]</color>" : ""));
            else if (u.Stance != Stance.None) sParts.Add($"<color=#cfe3ff>태세: {GameManager.StanceName(u.Stance)}</color>");
            if (u.Team == Team.Enemy && !u.IsBuilding)
            {
                // 적 정보: 상태 · 순찰 · 감지
                string wake = u.Def.Boss ? (GM.BossState == BossPhase.Dormant ? "잠듦" : "깨어남") : u.Aggro ? "<color=#ff8a7a>추적 중</color>" : "대기";
                sParts.Add($"<color=#cccccc>상태: {wake}{(u.PatrolPoints != null && !u.Aggro ? " · 순찰" : "")}{(u.WaveId > 0 ? " · 웨이브" : "")}{(u.Def.Flying ? " · 공중" : "")}{(u.Def.Unstoppable ? " · 밀쳐내기 면역" : "")}</color>");
                if (!string.IsNullOrEmpty(u.Def.Desc)) sParts.Add($"<color=#aaaaaa>{u.Def.Desc}</color>");
            }
            int sp = GM.DistStrengthPct(u);
            if (sp > 0) sParts.Add($"<color=#ff9a6a>{(GM.Map.MultiFloor ? $"{GM.Map.FloorName(GM.Map.FloorOf(u.Pos))} · 깊은 곳" : "본진에서 먼")} 개체: 체력 +{sp}% · 공격 +{Mathf.RoundToInt(sp * Database.DistAtkScale / Database.DistHpScale)}%</color> <color=#ffd34d>(보상 +{GM.DistRewardPct(u)}%)</color>");
            if (GM.IsNight && u.Team == Team.Enemy) sParts.Add($"<color=#8fa8ff>밤: 공격력 +{Database.NightEnemyAtk}</color>");
            string stanceText = string.Join("\n", sParts);
            float stanceH = sParts.Count > 0 ? tinyWrap.CalcHeight(new GUIContent(stanceText), IW) : 0f;
            float h = 120 + (u.IsBuilding ? (u.Broken ? 104 : bTextH - 14f) : 50 + abilities.Length * 46 + 18 + 18 + 18 + 34 + 52 + (u.MaxMp > 0 ? 16 : 0) + extra);
            if (!u.IsBuilding) h += -12 - abilities.Length * 4 - 86 + stanceH + 8;   // 버튼 대신 정보만

            var r = new Rect(10, 46, PW, h);
            Panel(r);

            float x = r.x + 12, y = r.y + 8, w = r.width - 24;
            // 등급: 패널 왼쪽 띠 + 오른쪽 위 배지 (유닛 테두리도 같은 색)
            if (!u.IsBuilding)
            {
                var gc = Grades.Color(u.Grade);
                Fill(new Rect(r.x, r.y, 4, r.height), u.Grade > 0 ? gc : new Color(0.4f, 0.4f, 0.42f));
                var badge = new Rect(r.xMax - 62, r.y + 8, 52, 20);
                Fill(badge, new Color(gc.r * 0.3f, gc.g * 0.3f, gc.b * 0.3f, 0.95f));
                Frame(badge, gc, 1f);
                Shadow(badge, Grades.Name(u.Grade), tinyC, gc);
                if (badge.Contains(Event.current.mousePosition)) uiTip = $"{Grades.Tag(u.Grade)} 등급: {Grades.Summary(u.Grade)}";
            }
            GUI.Label(new Rect(x, y, w - 60, 26), u.Def.RoomBoss ? $"{u.Def.Name} <size=12><color=#ff9a6a>룸 보스</color></size>"
                : u.Def.AreaBoss ? $"{u.Def.Name} <size=12><color=#ff6a4a>에어리어 보스</color></size>" : u.Def.Name, title);
            y += 28;
            HpBar(new Rect(x, y + 4, 180, 10), u.Hp, u.MaxHp, u.IsNeutral ? new Color(0.75f, 0.6f, 0.4f) : new Color(0.3f, 0.85f, 0.4f), u.Shield);
            GUI.Label(new Rect(x + 190, y - 2, 80, 20), u.Shield > 0 ? $"{u.Hp}/{u.MaxHp} +{u.Shield}" : $"{u.Hp}/{u.MaxHp}", small);
            y += 20;

            if (u.Broken)
            {
                GUI.Label(new Rect(x, y, w, 40), "<color=#ff9a6a>망가짐</color> <color=#bbbbbb>— 효과가 모두 꺼진 방해물. 공격해서 완전히 부술 수도 있습니다.</color>", wrap);
                y += 40;
                int cost = Database.RebuildCost(u.Def);
                bool canRebuild = GM.CanRebuild(u, out _), canDemolish = GM.CanDemolish(u, out _);
                float bw = (w - 6) / 2f;
                if (Button(new Rect(x, y, bw, 40), $"재건\n<size=11><color=#ffd34d>{cost} 골드</color> · 체력 가득</size>", new Color(0.25f, 0.45f, 0.3f), canRebuild, smallC))
                    GM.RebuildBuilding(u);
                if (Button(new Rect(x + bw + 6, y, bw, 40), $"철거\n<size=11><color=#ffd34d>{Database.DemolishCost} 골드</color> · 치우기</size>", new Color(0.45f, 0.3f, 0.22f), canDemolish, smallC))
                    GM.DemolishBuilding(u);
                y += 44;
                GUI.Label(new Rect(x, y, w, 18), $"<color=#888888>원래 효과: {u.Def.Desc}</color>", tiny);
                return r.yMax;
            }
            if (u.IsBuilding)
            {
                GUI.Label(new Rect(x, y, w, bTextH + 4), bText, wrap);
                return r.yMax;
            }

            if (u.MaxMp > 0)
            {
                HpBar(new Rect(x, y + 3, 180, 8), u.Mp, u.MaxMp, new Color(0.35f, 0.55f, 1f));
                GUI.Label(new Rect(x + 190, y - 3, 80, 20), $"<color=#8fb0ff>MP {u.Mp}/{u.MaxMp}</color>", small);
                y += 16;
            }

            int atk = GM.EffectiveAtk(u);
            string atkText = atk != u.Def.Atk ? $"{atk} <color=#ffd34d>(+{atk - u.Def.Atk})</color>" : atk.ToString();
            GUI.Label(new Rect(x, y, w, 20), $"공격력 {atkText}  <color=#9fc4ff>방어 {GM.Defense(u)}</color>  <color=#aaaaaa>주사위</color> <color=#ffd34d>{u.Def.DiceText}</color>", small);
            y += 18;
            GUI.Label(new Rect(x, y, w, 18), $"<color=#aab4c8>{GM.CombatStatText(u)}</color>", tiny);
            y += 18;
            GUI.Label(new Rect(x, y, w, stH + 2), stText.Length > 0 ? $"<color=#cfff99>{stText}</color>" : "<color=#888888>상태 이상 없음</color>", stText.Length > 0 ? tinyWrap : small);
            y += stH;
            // 이번 턴 행동 요약
            if (u.IsPlayer)
                GUI.Label(new Rect(x, y, w, sumH + 2), sumText, tinyWrap);
            y += sumH + 6;
            if (extraLine != null)
            {
                GUI.Label(new Rect(x, y - 4, w, extraH + 2), extraLine, tinyWrap);
                y += extraH;
            }

            // 상태 (행동 버튼은 유닛 옆 원형 메뉴로 옮김 — 여기는 정보만)
            var rollRect = new Rect(x, y, w, 28);
            string state; Color stCol; Color stBg = new Color(0.15f, 0.13f, 0.1f);
            if (u.StunnedThisTurn) { state = "기절 — 이번 턴 행동 불가"; stCol = new Color(0.7f, 0.8f, 1f); stBg = new Color(0.15f, 0.18f, 0.28f); }
            else if (u.Locked) { state = "잠김 — 풀기 전까지 행동 완료 (L)"; stCol = new Color(0.75f, 0.8f, 0.95f); }
            else if (u.SummonSick) { state = "소환됨 — 다음 턴부터 행동 (예약 가능)"; stCol = Color.gray; }
            else if (!u.IsPlayer) { state = $"주사위 {u.Def.DiceText}"; stCol = Color.gray; }
            else if (!u.Rolled) { state = $"주사위 대기 ({u.Def.DiceText})" + (u.BonusAp > 0 ? $" +{u.BonusAp}" : "") + "  — Space"; stCol = new Color(0.6f, 0.75f, 1f); }
            else { state = u.Ap > 0 ? $"남은 AP  <b>{u.Ap}</b>" : "행동 완료"; stCol = u.Ap > 0 ? Gold : Color.gray; }
            Fill(rollRect, stBg);
            Shadow(rollRect, state, labelC, stCol);
            y += 34;

            // 스킬 (정보)
            for (int i = 0; i < abilities.Length; i++)
            {
                var ab = Database.Ability(abilities[i]);
                var br = new Rect(x, y, w, 38 + abDescH[i] - 18f);
                bool active = GM.SelectedAbility == i;
                bool clickable = u.Controllable && GM.CanControl;
                bool hov = clickable && br.Contains(Event.current.mousePosition);
                var bg = active ? new Color(0.45f, 0.3f, 0.12f) : i == 0 ? new Color(0.17f, 0.18f, 0.22f) : new Color(0.22f, 0.15f, 0.27f);
                Fill(br, hov && !active ? bg * 1.45f : bg);
                if (hov) Frame(br, new Color(1f, 0.85f, 0.4f, 0.7f), 1f);
                // 마우스로도 스킬 선택 (키보드 Q/E/F/R과 같음 · 두 번 누르면 연속 지정)
                if (clickable && GUI.Button(br, GUIContent.none, GUIStyle.none)) GM.SelectAbility(i);
                string key = u.IsPlayer && i < AbilityKeyNames.Length ? $"<color=#ffd34d>[{AbilityKeyNames[i]}]</color> " : "";
                string kind = i == 0 ? "일반" : "특수";
                GUI.Label(new Rect(br.x + 8, br.y + 2, br.width - 16, 20),
                    $"{key}<b>{ab.Name}</b>  <color=#bbbbbb>{kind}</color>", small);
                string cost = ab.MpCost > 0 ? $"<color=#ffd34d>AP {GM.ApCostOf(ab, u)}</color> <color=#8fb0ff>MP {ab.MpCost}</color>" : $"<color=#ffd34d>AP {GM.ApCostOf(ab, u)}</color>";
                if (!u.IsPlayer) cost += $" <color=#aaaaaa>사거리 {ab.Range}</color>";
                GUI.Label(new Rect(br.x + br.width - 150, br.y + 2, 144, 20), cost, smallR);
                GUI.Label(new Rect(br.x + 8, br.y + 19, br.width - 16, abDescH[i] + 2), $"<color=#cccccc>{ab.Desc}</color>", tinyWrap);
                y += br.height + 4;
            }

            // 태세 / 거리 강화 (정보)
            GUI.Label(new Rect(x, y, w, stanceH + 2), stanceText, tinyWrap);
            return r.yMax;
        }

        // ── 턴 종료 확인 ──────────────────────────────────
        void DrawEndTurnConfirm()
        {
            if (!GM.EndTurnConfirmOpen) return;
            var idle = GM.IdleUnits();
            if (idle.Count == 0) { GM.ConfirmEndTurn(); return; }
            const int PerPage = 6;
            int pages = (idle.Count + PerPage - 1) / PerPage;
            confirmPage = Mathf.Clamp(confirmPage, 0, pages - 1);
            int rows = Mathf.Min(idle.Count, PerPage);
            var r = new Rect(vw / 2f - 200, vh / 2f - 60 - rows * 15, 400, 110 + rows * 30 + (pages > 1 ? 30 : 0));
            Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.35f));
            Block(new Rect(0, 0, vw, vh));
            Panel(r);
            int never = idle.FindAll(x => !GameManager.ActedThisTurn(x)).Count;
            GUI.Label(new Rect(r.x, r.y + 10, r.width, 24), never > 0
                ? $"<b>한 번도 행동하지 않은 유닛이 있습니다</b> <color=#aaaaaa>({never}명{(idle.Count > never ? $" · AP 남음 {idle.Count - never}명" : "")})</color>"
                : $"<b>AP가 남은 유닛이 있습니다</b> <color=#aaaaaa>({idle.Count}명)</color>", labelC);
            float y = r.y + 40;
            for (int i = confirmPage * PerPage; i < Mathf.Min(idle.Count, (confirmPage + 1) * PerPage); i++)
            {
                var u = idle[i];
                string state = !GameManager.ActedThisTurn(u) ? (!u.Rolled ? "행동 안 함 (주사위 안 굴림)" : $"행동 안 함 (AP {u.Ap})") : $"AP {u.Ap} 남음";
                if (Button(new Rect(r.x + 16, y, r.width - 32, 26), $"{u.Def.Name}  <color=#ffd34d>{state}</color>  <color=#999999>— 클릭해서 이동</color>",
                        new Color(0.2f, 0.2f, 0.26f), true, smallC))
                    GM.FocusUnit(u);
                y += 30;
            }
            if (pages > 1)
            {
                y = r.y + 40 + rows * 30;
                if (Button(new Rect(r.x + 16, y, 44, 24), "◀", new Color(0.28f, 0.28f, 0.36f), confirmPage > 0, smallC)) confirmPage--;
                GUI.Label(new Rect(r.x, y, r.width, 24), $"{confirmPage + 1} / {pages}", labelC);
                if (Button(new Rect(r.xMax - 60, y, 44, 24), "▶", new Color(0.28f, 0.28f, 0.36f), confirmPage < pages - 1, smallC)) confirmPage++;
                var ev = Event.current;
                if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.LeftArrow && confirmPage > 0) { confirmPage--; ev.Use(); }
                if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.RightArrow && confirmPage < pages - 1) { confirmPage++; ev.Use(); }
            }
            float bw = (r.width - 44) / 2f;
            if (Button(new Rect(r.x + 16, r.yMax - 44, bw, 32), "그래도 턴 종료  [Enter]", new Color(0.6f, 0.25f, 0.2f))) GM.ConfirmEndTurn();
            if (Button(new Rect(r.x + 28 + bw, r.yMax - 44, bw, 32), "돌아가기  [Esc]", new Color(0.3f, 0.3f, 0.35f))) GM.CancelEndTurn();
        }

        void DrawHelp(float top)
        {
            var r = new Rect(10, top, 280, 600);
            if (r.yMax > vh - CardH - 64) return;   // 공간이 없으면 생략 (손패 + 손패 개수 줄 위)
            Panel(r);
            GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 24, r.height - 16),
                "<b>조작법</b>  <color=#888888>(H: 숨기기)</color>\n" +
                "• 카드 클릭/숫자키 → 대상 칸 클릭 (골드 소모)\n" +
                "• 유닛 선택 → Space: 삼각 주사위 2개 → 합만큼 AP\n" +
                "• <color=#cccccc>회색 칸</color> 이동(칸당 AP 1, <b>턴당 1번</b>) · <color=#ff6a5a>빨간 적</color> 일반 공격\n" +
                "• 굴리기 전 바닥/적 클릭: <color=#c9a0ff>이동/공격 예약</color> (턴 종료 시 자동)\n" +
                "• 유닛 오른쪽 원형 메뉴: 굴림 · 전투▶ · 넘김 · 특수▶ · 잠금 · 경계 · 취소\n  (전투: 공격/스킬/방어/휴식/매복, 특수: 함정/대화)\n" +
                "• 예약 후 Space: 굴리고 AP만큼 목적지로 이동 · ☀낮/☾밤은 위 표시에 마우스\n" +
                "• Shift+클릭/드래그: 여러 유닛 선택 → 함께 굴리기·이동·공격\n" +
                "• L 잠금 · T 함정 해제 · P 상자 밀기 · Backspace 예약 취소 · Esc 메뉴 · F1 개발자\n" +
                "• F2 배속 · F3 자동 턴 넘기기 · U 다운잼(유지비) 설정 · 행동을 마친 유닛도 바닥/적 클릭으로 다음 턴 예약\n" +
                "• 방어/휴식: 이동 후에도 가능 (공격·피격·버프가 없었을 때), 회복은 다음 내 턴 시작에\n  매복: 적의 시야 밖에서만 · 카드 설치 중 R: 회전\n" +
                "• Q/E/F: 스킬 선택 → 주황 칸 클릭\n" +
                "• Enter: 턴 종료 · Tab: 다음 유닛 · X: 행동 넘기기\n" +
                "• 태세 N 일반 · G 방어 · V 휴식 · B 매복 (언제든 전환,\n  태세 중 피격/버프 등 변화가 생기면 고정)\n" +
                "• 유닛마다 주사위(예: 1d12 도박, 4d2 안정)와 태세 수치가 다름\n" +
                "• 카드 Shift+클릭/골드 부족: 카드 예약 · F5 저장 · F9 불러오기\n" +
                "• 우클릭/Esc: 취소 · WASD/휠: 카메라\n" +
                "• Z/C: 화면 중앙 기준 90° 회전 · 미니맵 클릭: 이동\n\n" +
                "<b>카드</b>: 시작 5장(유닛 60% 이상) · 이후 적 처치(턴당 최대 2장) · 퀘스트 · 거래 · 상자로만\n" +
                $"손패 최대 {Database.MaxHand}장, 넘치면 가장 왼쪽 카드 파괴\n" +
                "<b>상자</b>: 일반 = 골드+카드 · <color=#c080ff>저주</color> = 시련을 버티면 영구 강화\n" +
                "<b>함정</b>: 가시/독 — 지상 유닛만 발동\n" +
                "<b>공중 유닛</b>: 낭떠러지 위를 날고, 지상 유닛과 한 칸에 겹칠 수 있음\n" +
                "<b>전투</b>: 명중-회피 확률로 맞힘 · 치명타는 피해 배율 · 기절은 저항으로 막음\n" +
                "<b>건물</b>: 체력 0 → <color=#ff9a6a>망가짐</color> (선택해서 재건/철거, 공격해서 파괴)\n" +
                "<b>방해물</b>: 임시 벽/상자가 길을 막음 — 공격해서 부수기\n" +
                "<b>시너지</b>: 같은 태그 유닛이 서로 3칸 안에 모여 있어야 발동\n" +
                "<b>NPC</b>: 아군을 옆에 두고 클릭 — 상인/의뢰인/검객/순례자/도적\n" +
                "<b>둥지</b>: 가까이 가면 깨어나 몬스터를 낳음 · 오래 안 싸우면 추적자 출현\n" +
                "<b>시야</b>: 아군 주변만 보임. 어둠 속 적은 보이지 않음\n" +
                "<b>보스</b>: 보스룸 진입/적 처치/턴 경과 시 깨어나 벽을 부수며 본진으로!\n" +
                "<b>목표</b>: 오크 족장 처치 + 보물 획득 · <b>패배</b>: 본진 파괴",
                wrap);
        }

        int logScroll;   // 위로 올린 줄 수 (휠)

        /// <summary>오른쪽 위 로그. 긴 줄은 줄바꿈되고, 마우스 휠로 지난 기록을 볼 수 있다.</summary>
        void DrawLog()
        {
            const float H = 10 * 18 + 16;
            var r = new Rect(vw - 340, 46, 330, H);
            Panel(r);
            var e = Event.current;
            if (e.type == EventType.ScrollWheel && r.Contains(e.mousePosition))
            {
                logScroll = Mathf.Clamp(logScroll + (e.delta.y < 0 ? 1 : -1), 0, Mathf.Max(0, GM.Log.Count - 1));
                e.Use();
            }
            logScroll = Mathf.Clamp(logScroll, 0, Mathf.Max(0, GM.Log.Count - 1));
            float inner = r.width - 20;
            float y = r.yMax - 8;
            int last = GM.Log.Count - 1 - logScroll;
            var style = wrap;
            var old = style.normal.textColor;
            GUI.BeginGroup(new Rect(r.x, r.y + 6, r.width, r.height - 12));
            float gy = r.height - 12;
            for (int i = last, k = 0; i >= 0 && gy > 0; i--, k++)
            {
                var c = new GUIContent(GM.Log[i]);
                float h = style.CalcHeight(c, inner);
                gy -= h;
                style.normal.textColor = new Color(1, 1, 1, Mathf.Lerp(1f, 0.5f, k / 9f));
                GUI.Label(new Rect(10, gy, inner, h), c, style);
                gy -= 2;
            }
            GUI.EndGroup();
            style.normal.textColor = old;
            if (logScroll > 0)
            {
                var br = new Rect(r.xMax - 70, r.yMax - 20, 62, 16);
                if (Button(br, $"▼ 최신", new Color(0.3f, 0.3f, 0.4f), true, tinyC)) logScroll = 0;
            }
            else if (GM.Log.Count > 10) GUI.Label(new Rect(r.xMax - 92, r.y + 2, 88, 14), "<color=#666666>휠: 지난 기록</color>", tiny);
        }

        // ── 손패 (왼쪽부터 획득 순서대로) ─────────────────
        const float HandX = 12f;
        const float DrawAnimTime = 0.38f;     // 획득: 아래에서 솟아오르며 등장
        const float UseAnimTime = 0.5f;       // 사용: 위로 떠오르며 빛나고 사라짐
        const float CrackTime = 0.28f;        // 파괴: 금이 가는 시간
        const float ShatterTime = 1.1f;       // 파괴: 파편이 흩어지는 시간

        /// <summary>손패 한 장의 화면상 위치 (부드럽게 자기 칸으로 이동).</summary>
        class CardVis
        {
            public float X;
            public float Born;
        }

        struct Piece { public Rect Src; public Vector2 Vel; }
        struct Shard { public Vector2 Pos, Vel; public float Rot, Spin, Size; public Color Col; }

        /// <summary>손패에서 빠진 카드의 연출 (사용 / 파괴).</summary>
        class CardFx
        {
            public CardDef Def;
            public Rect From;
            public float Start;
            public bool Shatter;
            public Vector2 Impact;                // 파괴: 금이 시작되는 점 (카드 기준)
            public List<Vector2[]> Cracks;        // 파괴: 금 (꺾인 선)
            public Piece[] Pieces;
            public Shard[] Shards;
            public float Duration => Shatter ? CrackTime + ShatterTime : UseAnimTime;
        }

        readonly List<CardVis> handVis = new List<CardVis>();
        readonly List<CardFx> cardFx = new List<CardFx>();

        static float SlotX(int i) => HandX + i * (CardW + CardGap);
        float HandY => vh - CardH - 12;

        public void ResetHand()
        {
            handVis.Clear();
            cardFx.Clear();
        }

        /// <summary>GameManager가 손패에 카드를 넣은 직후 호출.</summary>
        public void OnCardAdded(int index)
        {
            index = Mathf.Clamp(index, 0, handVis.Count);
            handVis.Insert(index, new CardVis { X = SlotX(index) + 180f, Born = Time.time });
        }

        /// <summary>GameManager가 손패에서 카드를 뺀 직후 호출. shatter = 넘쳐서 파괴됨, 아니면 사용.</summary>
        public void OnCardRemoved(int index, CardDef def, bool shatter)
        {
            if (index < 0 || index >= handVis.Count) return;
            var v = handVis[index];
            handVis.RemoveAt(index);
            float y = vh > 0 ? HandY : 600f;
            var from = new Rect(v.X, shatter ? y : y - 16f, CardW, CardH);
            cardFx.Add(shatter ? MakeShatter(def, from) : new CardFx { Def = def, From = from, Start = Time.time });
        }

        static CardFx MakeShatter(CardDef def, Rect from)
        {
            var fx = new CardFx { Def = def, From = from, Start = Time.time, Shatter = true };
            fx.Impact = new Vector2(Random.Range(0.35f, 0.65f) * CardW, Random.Range(0.3f, 0.6f) * CardH);

            // 충격점에서 바깥으로 뻗는 금
            fx.Cracks = new List<Vector2[]>();
            int cracks = 7;
            for (int i = 0; i < cracks; i++)
            {
                float ang = (i + Random.Range(-0.3f, 0.3f)) / cracks * Mathf.PI * 2f;
                var pts = new Vector2[4];
                pts[0] = fx.Impact;
                var p = fx.Impact;
                for (int k = 1; k < pts.Length; k++)
                {
                    ang += Random.Range(-0.5f, 0.5f);
                    p += new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Random.Range(18f, 34f);
                    p.x = Mathf.Clamp(p.x, 0f, CardW);
                    p.y = Mathf.Clamp(p.y, 0f, CardH);
                    pts[k] = p;
                }
                fx.Cracks.Add(pts);
            }

            // 카드 조각 (격자) — 충격점에서 멀어지는 방향으로 튄다
            const int cols = 3, rows = 4;
            float pw = CardW / cols, ph = CardH / rows;
            fx.Pieces = new Piece[cols * rows];
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                var src = new Rect(x * pw, y * ph, pw, ph);
                var dir = (src.center - fx.Impact).normalized;
                if (dir == Vector2.zero) dir = Vector2.up;
                fx.Pieces[y * cols + x] = new Piece
                {
                    Src = src,
                    Vel = dir * Random.Range(90f, 220f) + new Vector2(Random.Range(-30f, 30f), -Random.Range(160f, 300f)),
                };
            }

            // 작은 삼각 파편
            var tc = CardColor(def.Type);
            fx.Shards = new Shard[16];
            for (int i = 0; i < fx.Shards.Length; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                fx.Shards[i] = new Shard
                {
                    Pos = fx.Impact,
                    Vel = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Random.Range(140f, 360f) + Vector2.down * 120f,
                    Rot = Random.Range(0f, 360f),
                    Spin = Random.Range(-720f, 720f),
                    Size = Random.Range(6f, 14f),
                    Col = i % 3 == 0 ? new Color(0.95f, 0.95f, 1f) : i % 3 == 1 ? tc : new Color(0.2f, 0.18f, 0.25f),
                };
            }
            return fx;
        }

        void Update()
        {
            float k = 1f - Mathf.Exp(-Time.deltaTime * 14f);
            for (int i = 0; i < handVis.Count; i++)
                handVis[i].X = Mathf.Lerp(handVis[i].X, SlotX(i), k);
            float now = Time.time;
            cardFx.RemoveAll(f => now - f.Start > f.Duration);
        }

        /// <summary>손패 목록과 연출 목록 개수가 어긋나면 맞춘다 (안전장치).</summary>
        void SyncHandVis()
        {
            int n = GM.Hand.Count;
            while (handVis.Count < n) handVis.Add(new CardVis { X = SlotX(handVis.Count), Born = -10f });
            while (handVis.Count > n) handVis.RemoveAt(handVis.Count - 1);
        }

        string hoverCardTip;

        void DrawHand()
        {
            hoverCardTip = null;
            DrawHandToggle();
            // 교체 연출: 지금 손패는 뒤로 물러나며 어두워지고, 뒤의 손패가 아래에서 위로 올라온다
            float k = (Time.unscaledTime - handSwapAt) / HandSwapTime;
            if (k < 1f)
            {
                var m = GUI.matrix; var oc = GUI.color; bool oe = GUI.enabled;
                GUI.enabled = false;
                float back = Mathf.Clamp01(k * 1.6f);
                GUIUtility.ScaleAroundPivot(Vector2.one * Mathf.Lerp(1f, 0.82f, back), new Vector2(vw * 0.3f, vh));
                GUI.matrix = Matrix4x4.Translate(new Vector3(0f, -40f * back, 0f)) * GUI.matrix;
                float dim = 1f - 0.6f * back;
                GUI.color = new Color(dim, dim, dim, 1f - back);
                DrawHandMode(!ShowItems);
                float rise = Mathf.Clamp01((k - 0.15f) / 0.85f);
                float ease = 1f - Mathf.Pow(1f - rise, 3f);
                GUI.matrix = Matrix4x4.Translate(new Vector3(0f, (1f - ease) * (CardH + 80f), 0f)) * m;
                GUI.color = new Color(oc.r, oc.g, oc.b, Mathf.Lerp(0.3f, 1f, ease));
                DrawHandMode(ShowItems);
                GUI.matrix = m; GUI.color = oc; GUI.enabled = oe;
                return;
            }
            DrawHandMode(ShowItems);
        }

        void DrawHandMode(bool items)
        {
            if (items) DrawItemHand(); else DrawCardHand();
        }

        void DrawCardHand()
        {
            int n = GM.Hand.Count;
            float y = HandY;
            float now = Time.time;
            SyncHandVis();

            if (n == 0 && cardFx.Count == 0)
            {
                var r0 = new Rect(HandX, vh - 50, 240, 36);
                Panel(r0);
                GUI.Label(r0, "손패가 비었습니다", labelC);
                return;
            }

            // 손패 개수
            bool full = n >= Database.MaxHand;
            string countText = full
                ? $"손패 {n}/{Database.MaxHand}  <color=#ff8a70>가득 참 — 다음 카드를 얻으면 가장 왼쪽 카드가 파괴됩니다</color>"
                : $"손패 {n}/{Database.MaxHand}";
            Shadow(new Rect(HandX + 2, y - 46, 700, 18), countText, small, new Color(0.85f, 0.85f, 0.9f));

            var oldColor = GUI.color;
            for (int i = 0; i < n; i++)
            {
                var c = GM.Hand[i];
                var v = handVis[i];
                bool sel = GM.SelectedCard == i;
                bool afford = GM.Gold >= c.Cost;
                bool usable = GM.CanControl && afford;

                float age = now - v.Born;
                float t = Mathf.Clamp01(age / DrawAnimTime);
                float ease = 1f - (1f - t) * (1f - t) * (1f - t);
                var r = new Rect(v.X, (sel ? y - 16 : y) + (1f - ease) * (CardH + 30f), CardW, CardH);
                bool hover = t >= 1f && r.Contains(Event.current.mousePosition);
                if (hover && !sel) r.y -= 6;

                GUI.color = new Color(1, 1, 1, Mathf.Lerp(0.15f, 1f, ease));
                DrawCardFace(r, c, i, sel, hover, usable, afford);

                // 획득 반짝임: 하얀 빛 + 퍼지는 금색 테두리
                float glow = Mathf.Clamp01(1f - (age - DrawAnimTime * 0.6f) / 0.7f);
                if (glow > 0f && age >= 0f)
                {
                    Fill(r, new Color(1f, 0.97f, 0.85f, 0.4f * glow * glow));
                    float grow = (1f - glow) * 10f + 2f;
                    Frame(new Rect(r.x - grow, r.y - grow, r.width + grow * 2, r.height + grow * 2), new Color(Gold.r, Gold.g, Gold.b, glow), 3f);
                    Shadow(new Rect(r.x, r.y - 22 - (1f - glow) * 10f, r.width, 18), "NEW", smallC, new Color(Gold.r, Gold.g, Gold.b, glow));
                }

                // 가득 찼을 때 가장 왼쪽 카드 경고 (붉게 깜빡임)
                if (full && i == 0)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(now * 6f);
                    Frame(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), new Color(1f, 0.3f, 0.2f, 0.5f + 0.5f * pulse), 3f);
                    Fill(r, new Color(1f, 0.15f, 0.1f, 0.12f * pulse));
                }
                if (GM.ReservationAt(i) != null)
                {
                    Fill(r, new Color(0.45f, 0.2f, 0.7f, 0.35f));
                    Frame(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(0.8f, 0.55f, 1f), 3f);
                    Fill(new Rect(r.x, r.y + r.height / 2f - 13, r.width, 26), new Color(0.25f, 0.08f, 0.4f, 0.9f));
                    Shadow(new Rect(r.x, r.y + r.height / 2f - 13, r.width, 26), "예약됨", labelC, new Color(0.9f, 0.75f, 1f));
                }
                GUI.color = oldColor;

                Block(r);
                if (hover) hoverCardTip = CardTip(c);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) GM.SelectCard(i);
            }

            foreach (var fx in cardFx)
            {
                if (fx.Shatter) DrawShatterFx(fx, now);
                else DrawUseFx(fx, now);
            }
            GUI.color = oldColor;
        }

        /// <summary>카드 앞면. index &lt; 0이면 단축키 번호를 그리지 않는다 (연출용 복사본).</summary>
        /// <summary>
        /// 카드 앞면: 이름 줄 → 상단 그림(캐릭터/건물/스킬 이펙트) → 하단 설명 → 시너지 태그.
        /// </summary>
        void DrawCardFace(Rect r, CardDef c, int index, bool sel, bool hover, bool usable, bool afford)
        {
            var tc = CardColor(c.Type);
            Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4),
                sel ? Gold : c.Grade > 0 ? Grades.Color(c.Grade) * (hover ? 1f : 0.8f) : c.Unique ? new Color(0.95f, 0.75f, 0.25f) : hover ? new Color(0.6f, 0.6f, 0.7f) : new Color(0.12f, 0.12f, 0.15f));
            Fill(r, usable ? new Color(0.12f, 0.11f, 0.15f) : new Color(0.09f, 0.09f, 0.1f));
            var head = tc * (usable ? 0.9f : 0.45f);
            head.a = 1f;
            Fill(new Rect(r.x, r.y, r.width, 28), head);

            // 비용 (금화) + 이름
            var coin = new Rect(r.x + 4, r.y + 3, 22, 22);
            Fill(coin, afford ? Gold : new Color(0.5f, 0.4f, 0.2f));
            Shadow(coin, c.Cost.ToString(), labelC, new Color(0.2f, 0.12f, 0f));
            Shadow(new Rect(r.x + 30, r.y + 4, r.width - 32, 20), (c.Unique ? "★" : "") + c.Name, cardName, Color.white);

            // 그림
            var art = new Rect(r.x + 4, r.y + 30, r.width - 8, CardArtH);
            var bg = tc * 0.22f;
            bg.a = 1f;
            Fill(art, bg);
            var tex = CardPortraits.Get(c);
            if (tex != null)
            {
                var oldC = GUI.color;
                if (!usable) GUI.color = new Color(oldC.r * 0.55f, oldC.g * 0.55f, oldC.b * 0.55f, oldC.a);
                GUI.DrawTexture(art, tex, ScaleMode.StretchToFill, false);
                GUI.color = oldC;
            }
            else Shadow(art, "···", labelC, new Color(1f, 1f, 1f, 0.35f));
            // 아래쪽을 어둡게 해 종류 표시가 잘 보이도록
            Fill(new Rect(art.x, art.yMax - 16, art.width, 16), new Color(0f, 0f, 0f, 0.45f));
            GUI.Label(new Rect(art.x + 4, art.yMax - 16, art.width - 8, 16), $"<color=#dddddd>{CardTypeName(c.Type)}</color>", tiny);
            if (c.Type == CardType.Unit)
                GUI.Label(new Rect(art.x + 4, art.yMax - 16, art.width - 8, 16), $"<b>{Grades.Tag(c.Grade)}</b>", new GUIStyle(tiny) { alignment = TextAnchor.UpperRight });
            Frame(art, new Color(0f, 0f, 0f, 0.8f), 1f);

            // 설명
            float ty = art.yMax + 4;
            GUI.Label(new Rect(r.x + 6, ty, r.width - 12, r.yMax - ty - 38), $"<color=#cccccc>{Database.CardDesc(c)}</color>", cardText);

            // 시너지 태그 (유닛 카드)
            if (c.Type == CardType.Unit) DrawTagChips(new Rect(r.x + 5, r.yMax - 36, r.width - 10, 15), Database.Unit(c.Ref));

            if (index >= 0) GUI.Label(new Rect(r.x + r.width - 18, r.y + r.height - 18, 16, 16), $"<color=#888888>{index + 1}</color>", tiny);
            if (!afford) Shadow(new Rect(r.x, r.y + r.height - 19, r.width - 18, 16), "골드 부족", tinyC, new Color(1f, 0.6f, 0.4f));
        }

        /// <summary>시너지 태그 칩. 지금 발동 중인 시너지는 밝게.</summary>
        void DrawTagChips(Rect r, UnitDef u)
        {
            if (u == null || u.Tags.Length == 0) return;
            float x = r.x;
            foreach (var id in u.Tags)
            {
                var s = Database.Synergy(id);
                if (s == null) continue;
                bool on = GM.SynergyTiers.TryGetValue(id, out int t) && t >= 0;
                float cw = tinyC.CalcSize(new GUIContent(s.Name)).x + 8;
                if (x + cw > r.xMax) break;
                var chip = new Rect(x, r.y, cw, r.height);
                var col = s.Color * (on ? 0.75f : 0.32f);
                col.a = 1f;
                Fill(chip, col);
                if (on) Frame(chip, s.Color, 1f);
                Shadow(chip, s.Name, tinyC, on ? Color.white : new Color(0.85f, 0.85f, 0.85f));
                x += cw + 3;
            }
        }

        /// <summary>카드에 마우스를 올리면: 시너지 태그 설명.</summary>
        string CardTip(CardDef c)
        {
            if (c != null && c.Type == CardType.Skill)
            {
                var note = GM.CardTimeNote(c);
                return note != null ? $"<b>{c.Name}</b>  {Database.Ability(c.Ref).Desc}\n{note}" : null;
            }
            if (c == null || c.Type != CardType.Unit) return null;
            var u = Database.Unit(c.Ref);
            if (u == null) return null;
            var sb = new System.Text.StringBuilder();
            sb.Append($"<b>{u.Name}</b>  <color=#aaaaaa>{u.Desc}</color>\n");
            sb.Append($"{Grades.Tag(c.Grade)} 등급 — <color=#cccccc>{Grades.Summary(c.Grade)}</color>\n");
            sb.Append($"<color=#aab4c8>명중 {u.Accuracy} · 회피 {u.Evasion} · 치명 {u.CritChance}% (x{u.CritDamage / 100f:0.##})" +
                      (u.StunChance > 0 ? $" · 기절 {u.StunChance}%" : "") + $" · 기절 저항 {u.StunResist}%</color>");
            foreach (var id in u.Tags)
            {
                var s = Database.Synergy(id);
                if (s == null) continue;
                GM.SynergyCounts.TryGetValue(id, out int n);
                bool mine = false;
                foreach (var x in GM.Units) if (x.IsPlayer && x.Def == u) { mine = true; break; }
                string hex = ColorUtility.ToHtmlStringRGB(s.Color);
                sb.Append($"\n<color=#{hex}><b>{s.Name}</b></color> <color=#999999>(현재 {n}종{(mine ? "" : $", 소환하면 {n + 1}종")})</color>");
                for (int i = 0; i < s.Tiers.Length; i++)
                    sb.Append($"\n   {(n >= s.Need[i] ? "<color=#ffffff>" : "<color=#888888>")}{s.Need[i]}종: {s.Tiers[i].Desc}</color>");
            }
            return sb.ToString();
        }

        // ── 시너지 패널 (미니맵 아래) ─────────────────────
        void DrawSynergies()
        {
            var rows = new List<SynergyDef>();
            foreach (var s in Database.Synergies)
                if (GM.SynergyCounts.TryGetValue(s.Id, out int n) && n > 0) rows.Add(s);
            rows.Sort((a, b) => GM.SynergyTiers[b.Id].CompareTo(GM.SynergyTiers[a.Id]));

            float top = 46 + 10 * 18 + 16 + 8 + 230 + 8;
            float bottom = vh - CardH - 60;
            float w = 212f;
            float rowH = 30f;
            int fit = Mathf.FloorToInt((bottom - top - 26) / rowH);
            if (fit <= 0) return;
            int shown = Mathf.Min(rows.Count, fit);
            var r = new Rect(vw - 10 - w, top, w, 26 + Mathf.Max(1, shown) * rowH);
            Panel(r);
            GUI.Label(new Rect(r.x + 8, r.y + 4, r.width, 18), "<b>시너지</b>  <color=#888888>(서로 다른 유닛 종류 수)</color>", tiny);
            if (rows.Count == 0)
            {
                GUI.Label(new Rect(r.x + 8, r.y + 24, r.width - 16, 30), "<color=#888888>유닛 카드 아래의 태그가 같은 유닛을 모으면 발동</color>", tinyWrap);
                return;
            }
            float y = r.y + 24;
            for (int i = 0; i < shown; i++)
            {
                var s = rows[i];
                int n = GM.SynergyCounts[s.Id], tier = GM.SynergyTiers[s.Id];
                bool on = tier >= 0;
                int next = tier + 1 < s.Need.Length ? s.Need[tier + 1] : -1;
                var bar = new Rect(r.x + 6, y, 4, rowH - 4);
                Fill(bar, on ? s.Color : new Color(0.3f, 0.3f, 0.32f));
                string hex = ColorUtility.ToHtmlStringRGB(on ? s.Color : new Color(0.6f, 0.6f, 0.6f));
                string count = next > 0 ? $"{n}/{next}" : $"{n} (최대)";
                GUI.Label(new Rect(r.x + 14, y - 1, r.width - 20, 16), $"<color=#{hex}><b>{s.Name}</b></color>  <color=#cccccc>{count}</color>", small);
                string desc = on ? s.Tiers[tier].Desc : $"{s.Need[0]}종: {s.Tiers[0].Desc}";
                GUI.Label(new Rect(r.x + 14, y + 13, r.width - 20, 15), on ? $"<color=#dddddd>{desc}</color>" : $"<color=#777777>{desc}</color>", tiny);
                y += rowH;
            }
        }

        /// <summary>사용: 위로 떠오르며 커지고 금빛으로 빛난 뒤 사라진다.</summary>
        void DrawUseFx(CardFx fx, float now)
        {
            float t = Mathf.Clamp01((now - fx.Start) / UseAnimTime);
            float e = 1f - (1f - t) * (1f - t);
            float a = 1f - t * t;
            var r = fx.From;
            r.y -= 110f * e;
            float s = 1f + 0.2f * e;

            var oldM = GUI.matrix;
            var oldC = GUI.color;
            GUIUtility.ScaleAroundPivot(new Vector2(s, s), r.center * scale);
            GUI.color = new Color(1, 1, 1, a);
            DrawCardFace(r, fx.Def, -1, true, false, true, true);
            Fill(r, new Color(1f, 0.9f, 0.55f, 0.55f * (1f - t)));
            GUI.matrix = oldM;

            // 금빛 불꽃 몇 개
            for (int i = 0; i < 8; i++)
            {
                float ang = i / 8f * Mathf.PI * 2f + fx.Start;
                var p = r.center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (CardW * 0.4f + 90f * e);
                float sz = 6f * (1f - t) + 2f;
                Fill(new Rect(p.x - sz / 2, p.y - sz / 2, sz, sz), new Color(1f, 0.85f, 0.35f, a));
            }
            GUI.color = oldC;
        }

        /// <summary>파괴: 흔들리며 금이 가고 → 하얗게 번쩍이며 조각나 흩어진다.</summary>
        void DrawShatterFx(CardFx fx, float now)
        {
            float age = now - fx.Start;
            var oldC = GUI.color;
            var r0 = fx.From;

            if (age < CrackTime)
            {
                float t = age / CrackTime;
                float shake = Mathf.Sin(age * 95f) * 5f * (0.4f + t);
                var r = new Rect(r0.x + shake, r0.y, r0.width, r0.height);
                DrawCardFace(r, fx.Def, -1, false, false, false, true);
                Fill(r, new Color(1f, 0.1f, 0.05f, 0.35f * t));

                // 금이 충격점에서 점점 뻗어나간다
                foreach (var crack in fx.Cracks)
                {
                    int segs = crack.Length - 1;
                    float reach = t * segs * 1.3f;
                    for (int k = 0; k < segs && k < reach; k++)
                    {
                        float part = Mathf.Clamp01(reach - k);
                        var a = crack[k];
                        var b = Vector2.Lerp(crack[k], crack[k + 1], part);
                        DrawLine(new Vector2(r.x, r.y) + a, new Vector2(r.x, r.y) + b, new Color(1f, 0.95f, 0.85f, 0.95f), 2f);
                    }
                }
                GUI.color = oldC;
                return;
            }

            float tb = age - CrackTime;
            float fade = Mathf.Clamp01(1f - tb / ShatterTime);
            const float gravity = 1100f;

            // 조각: 카드 앞면을 잘라서 그린다
            foreach (var pc in fx.Pieces)
            {
                var pos = new Vector2(r0.x, r0.y) + pc.Src.position + pc.Vel * tb + Vector2.up * (0.5f * gravity * tb * tb);
                GUI.color = new Color(1, 1, 1, fade);
                GUI.BeginGroup(new Rect(pos.x, pos.y, pc.Src.width, pc.Src.height));
                DrawCardFace(new Rect(-pc.Src.x, -pc.Src.y, CardW, CardH), fx.Def, -1, false, false, false, true);
                Fill(new Rect(0, 0, pc.Src.width, pc.Src.height), new Color(1f, 0.1f, 0.05f, 0.3f));
                Frame(new Rect(0, 0, pc.Src.width, pc.Src.height), new Color(1f, 0.95f, 0.85f, 0.8f), 1.5f);
                GUI.EndGroup();
            }

            // 삼각 파편 (회전)
            var oldM = GUI.matrix;
            foreach (var sh in fx.Shards)
            {
                var p = new Vector2(r0.x, r0.y) + sh.Pos + sh.Vel * tb + Vector2.up * (0.5f * gravity * tb * tb);
                GUI.matrix = oldM;
                GUIUtility.RotateAroundPivot(sh.Rot + sh.Spin * tb, p * scale);
                GUI.color = new Color(1, 1, 1, fade);
                UiTex.Tex(new Rect(p.x - sh.Size / 2, p.y - sh.Size / 2, sh.Size, sh.Size), UiTex.Triangle, sh.Col);
            }
            GUI.matrix = oldM;

            // 깨지는 순간의 섬광
            float flash = Mathf.Clamp01(1f - tb / 0.12f);
            if (flash > 0f)
            {
                GUI.color = Color.white;
                Fill(new Rect(r0.x - 6, r0.y - 6, r0.width + 12, r0.height + 12), new Color(1f, 1f, 1f, 0.85f * flash));
            }
            GUI.color = oldC;
        }

        void DrawLine(Vector2 a, Vector2 b, Color c, float width)
        {
            var d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            var oldM = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a * scale);
            Fill(new Rect(a.x, a.y - width / 2f, len, width), c);
            GUI.matrix = oldM;
        }

        /// <summary>모바일: 키보드 대신 쓰는 화면 버튼 (오른쪽, 턴 종료 버튼 위).</summary>
        void DrawTouchButtons()
        {
            if (!TouchInput.ShowButtons) return;
            const float bw = 64f, bh = 44f, gap = 6f;
            var items = new (string label, string tip, System.Action act, bool on)[]
            {
                ("메뉴", "메뉴 (Esc)", () => MenuOpen = true, true),
                ("⟲", "카메라 왼쪽으로 돌리기 (Z)", () => GM.RotateCamera(1), true),
                ("⟳", "카메라 오른쪽으로 돌리기 (C)", () => GM.RotateCamera(-1), true),
                ("다음", "다음 유닛 (Tab)", GM.NextUnit, GM.CanControl),
                ("취소", "취소 · 뒤로 (Esc / 길게 누르기)", GM.EscapePressed, true),
                ("굴림", "주사위 굴리기 (Space)", GM.RollSelected, GM.CanControl && GM.Selected != null && GM.Selected.Controllable && !GM.Selected.Rolled),
            };
            float x = vw - bw - 12f, y = vh - 74f - 30f - 10f - items.Length * (bh + gap);
            foreach (var it in items)
            {
                var r = new Rect(x, y, bw, bh);
                if (Button(r, it.label, new Color(0.2f, 0.22f, 0.3f, 0.92f), it.on, smallC)) it.act();
                if (r.Contains(Event.current.mousePosition)) uiTip = it.tip;
                y += bh + gap;
            }
        }

        void DrawEndTurn()
        {
            var r = new Rect(vw - 170, vh - 74, 158, 58);
            if (Button(r, GM.Phase == GamePhase.Enemy ? "적 행동 중..." : "턴 종료  [Enter]", new Color(0.6f, 0.25f, 0.2f), GM.CanControl))
                GM.RequestEndTurn();
            // 배속 / 자동 턴 넘기기
            var sr = new Rect(r.x, r.y - 30, 76, 26);
            if (Button(sr, $"<b>x{GM.SpeedMult:0}</b> <size=10>[F2]</size>", GM.SpeedIndex > 0 ? new Color(0.45f, 0.38f, 0.15f) : new Color(0.22f, 0.24f, 0.3f), true, smallC))
                GM.CycleSpeed();
            if (sr.Contains(Event.current.mousePosition)) uiTip = "배속: x1 → x2 → x3 (F2)";
            var ar = new Rect(r.x + 82, r.y - 30, 76, 26);
            float pulse = GM.AutoPass ? 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f) : 1f;
            if (Button(ar, GM.AutoPass ? "<b>자동 ▶▶</b>" : "자동 <size=10>[F3]</size>", GM.AutoPass ? new Color(0.2f, 0.45f, 0.6f) * pulse : new Color(0.22f, 0.24f, 0.3f), true, smallC))
                GM.ToggleAutoPass();
            if (ar.Contains(Event.current.mousePosition))
                uiTip = "자동 턴 넘기기 (F3): 굴릴 유닛·남은 AP가 없으면 바로 턴을 넘기고(예약 행동은 자동 실행), 적의 턴은 2배 빠르게 진행합니다.";
        }

        void DrawModeBanner()
        {
            string text = null;
            var card = GM.SelectedCardDef;
            if (card != null)
            {
                text = card.Type switch
                {
                    CardType.Unit => $"{card.Name} 소환: 파란 칸을 클릭",
                    CardType.Building => $"{card.Name} 건설: 주황 칸을 클릭",
                    _ => Database.Ability(card.Ref).Target == TargetKind.None
                        ? $"{card.Name}: 카드를 한 번 더 누르면 사용"
                        : $"{card.Name}: 대상을 클릭",
                };
            }
            else if (GM.SelectedAbilityDef != null) text = $"{GM.SelectedAbilityDef.Name} (AP {GM.ApCostOf(GM.SelectedAbilityDef, GM.Selected)}): 대상을 클릭";
            else if (GM.DisarmMode) text = "함정 해제: 옆 칸의 노란 함정을 클릭";
            else if (GM.PushMode) text = "상자 밀기: 옆 칸의 노란 상자를 클릭";
            else if (GM.DevSpawnDef != null) text = $"[개발자] {GM.DevSpawnDef.Name} 소환: 빈 칸 클릭 (계속 소환 가능) · R 회전";
            else if (GM.DevKillMode) text = "[개발자] 처치할 유닛을 클릭";
            if (card != null && card.Type == CardType.Building)
            {
                var bd = Database.Unit(card.Ref);
                if (bd.NeedsEmptyRoom) text += " — 몬스터가 없는 빈 방 (아군이 들어가 있는 방)에만";
                else if (bd.AtkAura > 0) text += $" — 효과는 {bd.AuraRange}칸 안의 아군에게만";
                else if (bd.HealAura > 0) text += $" — 효과는 {bd.HealAuraRange}칸 안의 아군에게만";
            }
            if (text == null) return;
            if (card != null && card.Type != CardType.Skill) text += " · R: 회전";
            text += "   <color=#bbbbbb>(우클릭 취소)</color>";

            // 긴 문구는 줄바꿈 (잘리지 않게): 화면 폭 60% 안에서 감싼다
            float maxW = Mathf.Clamp(vw * 0.6f, 320f, 760f);
            var content = new GUIContent(text);
            float oneLine = labelC.CalcSize(content).x;
            float w = Mathf.Min(maxW, oneLine + 40f);
            var bannerStyle = BannerStyle();
            float h = Mathf.Max(30f, bannerStyle.CalcHeight(content, w - 24f) + 10f);
            var r = new Rect(vw / 2f - w / 2f, GM.BossBattle ? 96 : 92, w, h);
            Fill(r, new Color(0.35f, 0.22f, 0.08f, 0.92f));
            Shadow(new Rect(r.x + 12, r.y + 5, r.width - 24, r.height - 10), text, bannerStyle, Color.white);
        }

        // ── 주사위 (굴리는 유닛 옆에 작게) ────────────────
        /// <summary>
        /// 3D 주사위: 굴림마다 렌더 텍스처를 '던진 자리'(월드 좌표)에 그린다. 유닛이 움직여도 주사위는 그 자리에 남는다.
        /// </summary>
        void DrawDice()
        {
            var tray = GM.Dice3D;
            if (tray == null || tray.Active.Count == 0 || Event.current.type != EventType.Repaint && Event.current.type != EventType.Layout) return;
            float now = Time.time;
            foreach (var fx in tray.Active)
            {
                if (fx.Rt == null || now > fx.Until) continue;
                var sp = GM.Cam.WorldToScreenPoint(fx.Anchor);
                if (sp.z <= 0f) continue;
                var g = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
                float w = fx.Rt.width, h = fx.Rt.height;
                // 던진 자리 오른쪽 위 (원형 메뉴와 겹치지 않게)
                var rect = new Rect(g.x + 18f, g.y - h * 0.85f, w, h);
                rect.x = Mathf.Clamp(rect.x, 4f, vw - w - 4f);
                rect.y = Mathf.Clamp(rect.y, 42f, vh - h - 140f);
                float alpha = now < fx.LandAt ? 1f : Mathf.Clamp01((fx.Until - now) / 0.35f);
                if (Event.current.type == EventType.Repaint)
                {
                    var old = GUI.matrix;
                    GUI.matrix = Matrix4x4.identity;
                    var screen = new Rect(rect.x * scale, rect.y * scale, rect.width * scale, rect.height * scale);
                    var km = tray.KeyMaterial;
                    if (km != null)
                    {
                        km.SetFloat("_Alpha", alpha);
                        Graphics.DrawTexture(screen, fx.Rt, km);
                    }
                    else
                    {
                        var oc = GUI.color;
                        GUI.color = new Color(1, 1, 1, alpha * 0.92f);
                        GUI.DrawTexture(screen, fx.Rt, ScaleMode.StretchToFill, false);
                        GUI.color = oc;
                    }
                    GUI.matrix = old;
                }
                // 착지 후: AP 표시
                if (now >= fx.LandAt)
                {
                    var oc = GUI.color;
                    GUI.color = new Color(1, 1, 1, alpha);
                    int sum = 0;
                    foreach (var f in fx.Faces) sum += f;
                    int ap = fx.Unit != null && fx.Unit.Def.MaxAp > 0 ? Mathf.Min(sum, fx.Unit.Def.MaxAp) : sum;
                    string cap = sum > ap ? $" <size=11>(최대 {ap})</size>" : "";
                    string bonus = fx.Bonus > 0 ? $" (+{fx.Bonus})" : "";
                    var col = fx.Enemy ? new Color(1f, 0.6f, 0.55f) : Gold;
                    Shadow(new Rect(rect.center.x - 90, rect.yMax - 4, 180, 22), $"<b>AP {ap}</b>{cap}{bonus}", labelC, col);
                    GUI.color = oc;
                }
            }
        }

        void DrawTooltip()
        {
            string info = !string.IsNullOrEmpty(hoverCardTip) ? hoverCardTip : !string.IsNullOrEmpty(uiTip) ? uiTip : GM.HoverInfo;
            if (string.IsNullOrEmpty(info) || GM.Phase == GamePhase.Victory || GM.Phase == GamePhase.Defeat) return;
            var mp = Event.current.mousePosition;
            var content = new GUIContent(info);
            var size = small.CalcSize(content);
            const float maxW = 440f;
            float tw = Mathf.Min(size.x + 4, maxW);
            float th = size.x + 4 > maxW ? wrap.CalcHeight(content, tw) : size.y;
            var r = new Rect(mp.x + 18, mp.y + 14, tw + 18, th + 10);
            if (r.xMax > vw) r.x = mp.x - r.width - 8;
            if (r.yMax > vh) r.y = mp.y - r.height - 8;
            if (r.x < 0) r.x = 0;
            if (r.y < 0) r.y = 0;
            Fill(r, new Color(0, 0, 0, 0.88f));
            GUI.Label(new Rect(r.x + 9, r.y + 5, tw, th), info, size.x + 4 > maxW ? wrap : small);
        }

        void DrawGameOver()
        {
            if (GM.Phase != GamePhase.Victory && GM.Phase != GamePhase.Defeat) return;
            bool win = GM.Phase == GamePhase.Victory;
            Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.6f));
            Block(new Rect(0, 0, vw, vh));

            var r = new Rect(vw / 2f - 250, vh / 2f - 160, 500, 320);
            Fill(r, new Color(0.08f, 0.07f, 0.1f, 0.97f));
            Fill(new Rect(r.x, r.y, r.width, 4), win ? Gold : new Color(0.7f, 0.2f, 0.2f));
            Shadow(new Rect(r.x, r.y + 24, r.width, 60), win ? "던전 클리어!" : "패배", bigC, win ? Gold : new Color(0.9f, 0.4f, 0.35f));
            GUI.Label(new Rect(r.x, r.y + 88, r.width, 30),
                win ? $"{GM.Turn}턴 만에 오크 족장을 쓰러뜨리고 보물을 손에 넣었습니다." : (GM.RunCollapsed ? "탐험 시간이 다 되어 던전이 무너졌습니다 (타임 어택)." : "본진 제단이 파괴되었습니다."), labelC);
            GUI.Label(new Rect(r.x, r.y + 116, r.width, 22), $"<color=#aaaaaa>플레이 타임 {GameManager.FormatTime(GM.PlayTime)}</color>", smallC);
            var box = new Rect(r.x + 40, r.y + 146, r.width - 80, 64);
            Fill(box, new Color(0.13f, 0.12f, 0.16f));
            GUI.Label(new Rect(box.x, box.y + 6, box.width, 22),
                $"얻은 자원  <color=#d9a066>목재 {GM.RunWood}</color> · <color=#c8ccd8>석재 {GM.RunStone}</color> · <color=#8fd8ff>마정석 {GM.RunCrystal}</color>", smallC);
            GUI.Label(new Rect(box.x, box.y + 32, box.width, 22),
                $"캠프로 가져감{(win ? "" : " (50%)")}  <b><color=#d9a066>{GM.BankedWood}</color> · <color=#c8ccd8>{GM.BankedStone}</color> · <color=#8fd8ff>{GM.BankedCrystal}</color></b>", smallC);
            float bw2 = 200f;
            if (Button(new Rect(r.x + r.width / 2f - bw2 - 8, r.y + 236, bw2, 50), "캠프로 돌아가기", new Color(0.3f, 0.5f, 0.3f)))
                GM.ReturnToCamp();
            if (Button(new Rect(r.x + r.width / 2f + 8, r.y + 236, bw2, 50), "같은 덱으로 다시  [R]", new Color(0.25f, 0.45f, 0.8f)))
                GM.NewGame();
        }
    }
}
