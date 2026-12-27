using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>IMGUI 기반 HUD. 세로 900 가상 해상도 기준으로 스케일된다.</summary>
    public partial class GameUI : MonoBehaviour
    {
        public GameManager GM;

        const float RefHeight = 900f;
        const float CardW = 150f, CardH = 227.5f, CardGap = 8f;   // 그림 픽셀 60 x 91

        float scale = 1f, vw, vh;
        bool stylesReady; int styleLang;
        Font font;
        GUIStyle label, labelC, small, smallC, smallR, tinyWrap, tiny, tinyC, tinyR, title, wrap, popup, popupBig, bigC, diceNum, cardName, cardText;

        readonly List<Rect> blockers = new List<Rect>();

        static readonly Color PanelColor = new Color(0.06f, 0.055f, 0.08f, 0.9f);
        static readonly Color Gold = UiSkin.Yellow;
        static readonly Color UnitCardCol = new Color(0.45f, 0.62f, 0.74f);
        static readonly Color BuildingCardCol = new Color(0.85f, 0.58f, 0.24f);
        static readonly Color SkillCardCol = new Color(0.86f, 0.3f, 0.26f);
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
            font = UiTex.KoreanFont;
            GUI.skin.font = font;

            label = new GUIStyle(GUI.skin.label) { fontSize = 16, richText = true, wordWrap = false };
            label.normal.textColor = UiTex.TextCol;
            labelC = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            // 기본 스킨의 위아래 여백(3+3)이 15~16 높이 칸을 글자보다 크게 먹어 획 끝이 잘렸다: 한 줄 작은 글씨는 여백을 줄인다
            var tight = new RectOffset(label.padding.left, label.padding.right, 1, 0);
            var none = new RectOffset(label.padding.left, label.padding.right, 0, 0);
            small = new GUIStyle(label) { fontSize = 14, padding = tight };
            smallC = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, padding = none };
            smallR = new GUIStyle(small) { alignment = TextAnchor.UpperRight };
            tinyWrap = new GUIStyle(label) { fontSize = 13, wordWrap = true };
            tiny = new GUIStyle(label) { fontSize = 12, padding = tight };
            tinyC = new GUIStyle(tiny) { alignment = TextAnchor.MiddleCenter, padding = none };
            tinyR = new GUIStyle(tiny) { alignment = TextAnchor.UpperRight };
            wrap = new GUIStyle(small) { wordWrap = true, padding = label.padding };
            title = UiTex.Carved(new GUIStyle(label) { fontSize = 24 });
            popup = UiTex.Heavy(new GUIStyle(labelC) { fontSize = 20 });
            popupBig = UiTex.Heavy(new GUIStyle(labelC) { fontSize = 28 });
            cardName = UiTex.Carved(new GUIStyle(label) { fontSize = 21, alignment = TextAnchor.MiddleCenter });
            cardText = new GUIStyle(label) { fontSize = 13, wordWrap = true, alignment = TextAnchor.UpperCenter };
            bigC = UiTex.Carved(new GUIStyle(labelC) { fontSize = 40 });
            diceNum = new GUIStyle(labelC) { fontSize = 40, richText = false };
            if (UiTex.PixelFont != null) diceNum.font = UiTex.PixelFont;
            InitHudStyles();
            bannerStyle = null; cardNameL = null; dlgText = null; dlgRowL = null; dlgDescStyle = null; menuL = null; devField = null;
            stylesReady = true; styleLang = Loc.Lang;
        }

        void Start()
        {
            CardPortraits.Ensure(gameObject);
            CardPortraits.Prewarm();
        }

        void OnGUI()
        {
            if (GM == null || GM.Map == null) return;
            if (!stylesReady || styleLang != Loc.Lang) InitStyles();
            GUI.skin.font = font;

            scale = Mathf.Clamp(Screen.height / RefHeight, 0.6f, 3f);
            vw = Screen.width / scale;
            vh = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            UiSkin.Begin();

            if (Event.current.type == EventType.Repaint) { blockers.Clear(); portraitDrops.Clear(); }
            uiTip = null;

            DrawWorldLabels();
            if (MenuOpen)
            {
                // 메뉴가 열려 있으면 다른 HUD는 그리지 않는다 (뒤쪽 버튼이 클릭되지 않게)
                DrawMenu();
                DrawAchievementToast();
                return;
            }
            if (DiscardOpen)
            {
                // 아이템 카드가 넘쳤다: 버릴 것을 고를 때까지 이 창만 (장비 화면에서 빼도 같다)
                DrawDiscardChoice();
                DrawTooltip();
                DrawAchievementToast();
                return;
            }
            if (GearOpen) { DrawGear(); DrawTooltip(); DrawAchievementToast(); return; }
            DrawFloorOverlay();
            DrawPathMarkers();
            // NPC 대화: 연애 시뮬레이션식 대화창만 (다른 HUD는 숨김)
            bool modal = GM.WorldSystem.ActiveNpc != null;
            if (modal)
            {
                DrawNpcDialog();
                DrawTooltip();
                DrawAchievementToast();
                return;
            }
            DrawShades();
            DrawTopBar();
            DrawBossBar();
            DrawMinimap();
            DrawQuestTracker();
            DrawSynergies();
            DrawSwapChoice();
            DrawLevelUp();
            DrawParty();
            DrawUnitPanel();
            DrawItemSlots();
            if (GM.TacticsSystem.GemsOn) DrawUpkeepStrip();
            DrawLog();
            DrawDevPanel();
            if (GM.TacticsSystem.GemsOn) DrawUpkeepPanel();
            DrawHand();
            DrawEndTurn();
            DrawTouchButtons();
            if (!LevelUpOpen && GM.ItemSystem.PendingSwap == null) DrawRadial();   // 고르는 창 위로 올라오지 않게
            DrawEndTurnConfirm();
            DrawModeBanner();
            DrawDragBox();
            DrawDice();
            DrawAlerts();
            DrawTutorial();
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

        /// <summary>전투 HUD 시안의 pixel-panel: 반투명 잉크 바탕 + 2px 테두리 + 위쪽 1px 밝은 줄.</summary>
        void Panel(Rect r)
        {
            UiTex.PanelFace(r);
            Block(r);
        }

        /// <summary>패널 머리줄: 왼쪽 제목, 오른쪽 작은 글씨, 아래 2px 구분선. 본문이 시작할 y를 돌려준다.</summary>
        float PanelHeader(Rect r, string title, string right = null)
        {
            LocGUI.Label(new Rect(r.x + 12, r.y + 6, r.width - 24, 18), title, small);
            if (right != null) LocGUI.Label(new Rect(r.x, r.y + 7, r.width - 14, 16), right, smallR);
            Fill(new Rect(r.x + 8, r.y + 25, r.width - 16, 2), UiTex.Line);
            return r.y + 28;
        }

        static void Shadow(Rect r, string text, GUIStyle style, Color color) => UiTex.Shadow(r, text, style, color);

        bool Button(Rect r, string text, Color bg, bool enabled = true, GUIStyle style = null)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            var c = enabled ? (hover ? bg * 1.3f : bg) : new Color(0.22f, 0.22f, 0.24f);
            c.a = 1f;
            bool down = hover && Mouse.current != null && Mouse.current.leftButton.isPressed;
            UiTex.Bevel(r, c, hover ? UiTex.Amber : UiTex.Line, down);
            Shadow(r, text, style ?? labelC, enabled ? Color.white : new Color(0.55f, 0.55f, 0.55f));
            Block(r);
            return LocGUI.Button(r, GUIContent.none, GUIStyle.none) && enabled;
        }

        /// <summary>명세서 버튼: primary = 호박색 바탕 + 노란 테두리, 아니면 어두운 칩.</summary>
        bool SpecButton(Rect r, string text, bool primary, bool enabled = true)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            UiTex.ButtonFace(r, primary, hover, enabled);
            var bc = smallC.normal.textColor;
            smallC.normal.textColor = UiTex.ButtonText(primary, hover, enabled);
            LocGUI.Fit(new Rect(r.x + 8, r.y, r.width - 16, r.height), text, smallC, 9);
            smallC.normal.textColor = bc;
            Block(r);
            return LocGUI.Button(r, GUIContent.none, GUIStyle.none) && enabled;
        }

        /// <summary>명세서 토글 스위치 (켜짐 = 호박색, 손잡이 오른쪽). 눌리면 true.</summary>
        bool PixelSwitch(Rect r, bool on)
        {
            UiTex.SlotFace(r, on);
            if (on) Fill(new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 8), new Color(0.7f, 0.34f, 0.12f, 0.45f));
            UiSkin.Icon(new Vector2(on ? r.xMax - r.height / 2f : r.x + r.height / 2f, r.center.y), on ? "pip" : "pip_off");
            Block(r);
            return LocGUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        /// <summary>레벨 · 경험치 · 아직 못 배운 기술.</summary>
        static string LevelTip(Unit u)
        {
            if (!u.UsesLevels) return "";
            var locked = new List<string>();
            foreach (var id in u.Def.Abilities) if (u.SkillLocked(id) && Database.Ability(id) is AbilityDef ab) locked.Add(ab.Name);
            return $"\n\n<b>Lv.{u.Level}</b>" + (u.Level >= Leveling.MaxLevel ? " (최대)" : $"  경험치 {u.Xp}/{Leveling.XpToNext(u.Level)}") +
                   "\n경험치: 처치 (적이 강할수록 많이) · 보물 상자 +2 · 시련 +3 · 부순 방해물 +1\n레벨마다 최대 체력 +2, Lv2 · Lv4 공격력 +1" +
                   "\n레벨이 오르면 새 기술이나 능력치 중 하나를 고릅니다." + (locked.Count > 0 ? $"\n아직 못 배운 기술: {string.Join(", ", locked)}" : "");
        }

        /// <summary>작은 픽셀 횃불 아이콘 (8x16, 왼쪽 위 기준). 불꽃은 8fps로 깜빡인다.</summary>
        void TorchIcon(float x, float y)
        {
            Fill(new Rect(x - 1, y - 1, 10, 18), new Color(0f, 0f, 0f, 0.55f));
            Fill(new Rect(x + 3, y + 7, 2, 9), new Color(0.45f, 0.28f, 0.12f));         // 손잡이
            Fill(new Rect(x + 2, y + 6, 4, 2), new Color(0.3f, 0.3f, 0.32f));            // 쇠 고리
            int f = (int)(Time.time * 8f) % 3;                                            // 불꽃 흔들림
            Fill(new Rect(x + 1, y + 2, 6, 4), new Color(1f, 0.45f, 0.1f));
            Fill(new Rect(x + 2 + (f == 1 ? 1 : 0), y + (f == 2 ? 1 : 0), 3, 3), new Color(1f, 0.7f, 0.2f));
            Fill(new Rect(x + 3, y + 3, 2, 2), new Color(1f, 0.95f, 0.6f));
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
                int loss = PreviewSystem.HpLoss(u, p.Dmg), lossC = PreviewSystem.HpLoss(u, p.CritDmg);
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
            if (label != null) Shadow(new Rect(r.x - 60, r.y - 22, r.width + 120, 20), label, smallC, UiSkin.Aged(labelCol));
        }

        static Color CardColor(CardType t) =>
            t == CardType.Unit ? UnitCardCol : t == CardType.Building ? BuildingCardCol : SkillCardCol;

        static string CardTypeName(CardType t) =>
            t == CardType.Unit ? "유닛" : t == CardType.Building ? "건물" : "스킬";

        // ── 월드 라벨 ─────────────────────────────────────
        readonly List<Rect> labelRects = new List<Rect>();

        void DrawWorldLabels()
        {
            var cam = GM.Cam;
            if (cam == null) return;

            // 거대 웜 예고: 길 가운데에 남은 턴
            var wt = GM.WormSystem.WormLabelTile;
            if (wt.HasValue && GM.Map.FloorOf(wt.Value) == GM.FloorSystem.ViewFloor)
            {
                var wp = cam.WorldToScreenPoint(GameManager.GridToWorld(wt.Value) + Vector3.up * 0.6f);
                if (wp.z > 0)
                {
                    var wg = new Vector2(wp.x / scale, (Screen.height - wp.y) / scale);
                    int left = GM.WormSystem.WormTurnsLeft;
                    bool blink = left <= 1 && ((int)(Time.time * 3f)) % 2 == 0;
                    Shadow(new Rect(wg.x - 80, wg.y - 10, 160, 20), left <= 1 ? "거대 웜 — 이번 턴 끝!" : $"거대 웜 — {left}턴 뒤", smallC, blink ? Color.white : new Color(1f, 0.5f, 0.3f));
                }
            }

            labelRects.Clear();
            foreach (var u in GM.Units)
            {
                if (!GM.FogSystem.Seen(u)) continue;   // 어둠 속의 적은 표시하지 않음
                // 멀쩡한 방해물은 다쳤거나 마우스를 올렸을 때만 표시 (화면이 복잡해지지 않도록)
                if (u.Def.IsObstacle && u.Hp >= u.MaxHp && GM.InputController.HoverUnit != u) continue;
                var sp = cam.WorldToScreenPoint(u.transform.position + Vector3.up * (u.VisualHeight + 0.2f));
                if (sp.z < 0 || sp.x < -50 || sp.y < -50 || sp.x > Screen.width + 50 || sp.y > Screen.height + 50) continue;
                var g = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
                if (u.Flying && GM.UnitAtLayer(u.Pos, false) != null) g.y -= 34;   // 지상 유닛과 겹친 공중 유닛은 라벨을 위로
                // 붙어 선 유닛끼리 이름표가 겹치면 위로, 위가 막혔으면 아래로 비킨다
                float lTop = u.IsBuilding ? 4f : 19f;
                var lr = new Rect(g.x - (u.UsesLevels ? 56f : 34f), g.y - lTop, u.UsesLevels ? 90f : 68f, lTop + (u.UsesLevels ? 25f : 21f) + (u.StatusText().Length > 0 ? 14f : 0f));
                float Free(bool up)
                {
                    var q = lr;
                    for (int k = 0; k < 8; k++)
                    {
                        int hit = labelRects.FindIndex(o => o.Overlaps(q));
                        if (hit < 0) return q.y;
                        q.y = up ? labelRects[hit].y - q.height : labelRects[hit].yMax;
                    }
                    return float.MaxValue;
                }
                float yUp = Free(true), yDown = Free(false);
                if (Mathf.Abs(yUp - lr.y) <= 80f) lr.y = yUp;
                else if (Mathf.Abs(yDown - lr.y) <= 110f) lr.y = yDown;   // 둘 다 너무 멀면 제자리에
                g.y = lr.y + lTop;
                labelRects.Add(lr);

                var barCol = u.IsNeutral ? new Color(0.75f, 0.6f, 0.4f) :
                    u.IsPlayer ? (u.IsBuilding ? new Color(0.45f, 0.66f, 0.76f) : UiSkin.Ally) : UiSkin.Foe;
                UiTex.Thin(new Rect(g.x - 28, g.y, 56, 6), (float)u.Hp / Mathf.Max(1, u.MaxHp), barCol);
                if (u.Shield > 0) Fill(new Rect(g.x - 27, g.y + 1, 54 * Mathf.Clamp01((float)u.Shield / u.MaxHp), 2), UiTex.Cyan);
                float lvH = 0f;
                if (u.UsesLevels)   // 레벨: 체력바 아래 경험치 바 + 왼쪽에 Lv.N
                {
                    bool max = u.Level >= Leveling.MaxLevel;
                    Fill(new Rect(g.x - 28, g.y + 7.5f, 56, 2), new Color(0.03f, 0.02f, 0.02f, 0.9f));
                    Fill(new Rect(g.x - 28, g.y + 7.5f, 56f * (max ? 1f : Mathf.Clamp01((float)u.Xp / Mathf.Max(1, Leveling.XpToNext(u.Level)))), 2), UiTex.Yellow);
                    Shadow(new Rect(g.x - 68, g.y - 5, 38, 16), $"Lv.{u.Level}", tinyR, UiTex.Yellow);
                    lvH = 4f;
                }
                Shadow(new Rect(g.x - 30, g.y + 5 + lvH, 60, 17), u.Shield > 0 ? $"{u.Hp}+{u.Shield}" : $"{u.Hp}/{u.MaxHp}", tinyC, UiTex.TextHi);
                if (GM.PreviewSystem.HpPreviews.TryGetValue(u, out var pv)) DrawHpPreview(new Rect(g.x - 28, g.y, 56, 6), u, pv);
                if (u.HasTorch) TorchIcon(g.x + 27, g.y - 5);   // 횃불을 들고 있음 (손에 든 모델 대신)
                if (u.Grade > 0 && !u.IsBuilding)   // 등급: 체력바 오른쪽에 작게 (테두리 색 대신)
                    Shadow(new Rect(g.x + (u.HasTorch ? 40 : 28), g.y - 5, 40, 14), Grades.Name(u.Grade), tiny, Grades.Color(u.Grade));

                var st = u.StatusText();
                if (st.Length > 0) Shadow(new Rect(g.x - 80, g.y + 20 + lvH, 160, 17), st, tinyC, new Color32(0xa9, 0xb5, 0x66, 0xff));

                string tag = null;
                Color tagColor = Color.white;
                if (u.IsPlayer && !u.IsBuilding)
                {
                    if (u.StunnedThisTurn) { tag = "기절"; tagColor = new Color(0.6f, 0.75f, 1f); }
                    else if (u.Vigil) { tag = u.Order != null && u.Order.Target != null ? $"경계 → {u.Order.Target.Def.Name}" : "경계"; tagColor = new Color(1f, 0.75f, 0.45f); }
                    else if (!u.Rolled) { tag = u.BonusAp > 0 ? $"굴림 대기 (+{u.BonusAp})" : "굴림 대기"; tagColor = new Color(0.7f, 0.8f, 1f); }
                    else if (u.Ap > 0) { tag = $"AP {u.Ap}"; tagColor = Gold; }
                    else { tag = "행동 완료"; tagColor = new Color(0.6f, 0.6f, 0.6f); }
                }
                else if (u.Team == Team.Enemy && u.Aggro && !u.IsBuilding) { tag = "! " + u.Def.Name; tagColor = new Color(1f, 0.4f, 0.3f); }
                else if (u.Broken) { tag = $"{u.Def.Name} (망가짐)"; tagColor = new Color(1f, 0.6f, 0.4f); }
                else if (u.Def.IsObstacle && GM.InputController.HoverUnit == u) { tag = u.Def.Name; tagColor = new Color(0.8f, 0.7f, 0.55f); }
                else if (u.IsBuilding && GM.InputController.HoverUnit == u) { tag = u.Def.Name; tagColor = new Color(0.85f, 0.85f, 0.9f); }
                if (tag != null) Shadow(new Rect(g.x - 80, g.y - 20, 160, 18), tag, tinyC, UiSkin.Aged(tagColor));
                var hk = CommandSystem.HotkeyLabel(u);   // 숫자 단축키
                if (hk != null) { Fill(new Rect(g.x - 40, g.y - 3, 13, 13), new Color(0.1f, 0.15f, 0.3f, 0.85f)); Shadow(new Rect(g.x - 40, g.y - 4, 13, 14), hk, tinyC, new Color(0.75f, 0.88f, 1f)); }
            }

            foreach (var p in GM.Popups)
            {
                if (!GM.FogSystem.IsVisibleWorld(p.World)) continue;
                var sp = cam.WorldToScreenPoint(p.World);
                if (sp.z < 0) continue;
                var g = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale - p.Stack * (p.Big ? 38 : 26));
                var c = p.Color;
                c.a = Mathf.Clamp01(1.4f - p.Age);
                if (p.Big)
                {
                    // 치명타: 크게 튀어나왔다가 줄어듦
                    float pop = 1f + 0.5f * Mathf.Exp(-p.Age * 9f);
                    var oldM = GUI.matrix;
                    GUIUtility.ScaleAroundPivot(new Vector2(pop, pop), g * scale);
                    Shadow(new Rect(g.x - 360, g.y - 20, 720, 40), p.Text, popupBig, c);
                    GUI.matrix = oldM;
                }
                else Shadow(new Rect(g.x - 260, g.y - 14, 520, 28), p.Text, popup, c);
            }
        }

        /// <summary>층을 옮길 때 화면이 잠깐 어두워짐 + 다른 층 교전 알림.</summary>
        void DrawFloorOverlay()
        {
            float t = Time.unscaledTime - GM.FloorSystem.FloorFadeTime;
            if (t >= 0f && t < 0.35f)
            {
                float a = t < 0.08f ? 0.85f : Mathf.Lerp(0.85f, 0f, (t - 0.08f) / 0.27f);
                Fill(new Rect(0, 0, vw, vh), new Color(0f, 0f, 0f, a));
            }
            if (GM.FloorSystem.FloorCount <= 1) return;
            if (t >= 0f && t < 1.8f) DrawFloorCard(t);
            int bf = GM.FloorSystem.OffscreenBattleFloor;
            if (bf >= 0 && bf != GM.FloorSystem.ViewFloor && Time.unscaledTime - GM.FloorSystem.OffscreenBattleTime < 8f)
            {
                bool upper = bf > GM.FloorSystem.ViewFloor;
                var br = new Rect((upper ? vw / 2f : HandMid) - 120, upper ? (GM.BossSystem.BossBattle ? 132 : 104) : vh - 312, 240, 30);
                if (Button(br, $"{(upper ? "▲" : "▼")} {GM.FloorSystem.FloorName(bf)} 교전 중  (클릭: 이동)", new Color(0.55f, 0.15f, 0.1f, 0.9f), true, smallC))
                    GM.FloorSystem.GoToOffscreenBattle();
            }
        }

        /// <summary>층을 옮기면 화면 위쪽에 잠깐 뜨는 층 타이틀 카드.</summary>
        void DrawFloorCard(float t)
        {
            int f = GM.FloorSystem.ViewFloor;
            float a = t < 0.15f ? t / 0.15f : t > 1.4f ? Mathf.Clamp01((1.8f - t) / 0.4f) : 1f;
            var old = GUI.color;
            GUI.color = new Color(old.r, old.g, old.b, old.a * a);
            var r = new Rect(vw / 2f - 170, vh * 0.2f, 340, 108);
            UiTex.SpecPanel(r, UiTex.Line, new Color(0.07f, 0.06f, 0.08f, 0.95f));
            UiTex.Brackets(r, UiTex.Yellow);
            Shadow(new Rect(r.x, r.y + 14, r.width, 16), "D U N G E O N   F L O O R", tinyC, UiTex.Cyan);
            Shadow(new Rect(r.x, r.y + 30, r.width, 36), $"<b>—  {GM.FloorSystem.FloorName(f)}  —</b>", popupBig, UiTex.Yellow);
            Fill(new Rect(r.center.x - 48, r.y + 70, 96, 2), UiTex.Line);
            LocGUI.Label(new Rect(r.x, r.y + 76, r.width, 22), $"<color=#d2c6b2>던전 {GM.FloorSystem.FloorCount}개 층 중 {f + 1}번째</color>", smallC);
            GUI.color = old;
        }

        // ── 턴 종료 확인 ──────────────────────────────────
        void DrawEndTurnConfirm()
        {
            if (!GM.ActionSystem.EndTurnConfirmOpen) return;
            var idle = GM.ActionSystem.IdleUnits();
            if (idle.Count == 0) { GM.ActionSystem.ConfirmEndTurn(); return; }
            const int PerPage = 6;
            int pages = (idle.Count + PerPage - 1) / PerPage;
            confirmPage = Mathf.Clamp(confirmPage, 0, pages - 1);
            int rows = Mathf.Min(idle.Count, PerPage);
            var r = new Rect(vw / 2f - 210, vh / 2f - 60 - rows * 14, 420, 104 + rows * 28 + (pages > 1 ? 30 : 0));
            Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.35f));
            Block(new Rect(0, 0, vw, vh));
            UiTex.SpecPanel(r, UiTex.Line, new Color32(0x16, 0x13, 0x11, 0xf8));
            Block(r);
            int never = idle.FindAll(x => !ActionSystem.ActedThisTurn(x)).Count;
            UiTex.Gem(new Rect(r.x + 16, r.y + 20, 12, 12), UiTex.Amber);
            LocGUI.Label(new Rect(r.x + 34, r.y + 14, r.width - 50, 24), never > 0
                ? $"아직 행동하지 않은 유닛이 <b><color=#ffb855>{never}명</color></b> 있습니다. 턴을 끝낼까요?{(idle.Count > never ? $" <color=#94887c><size=11>(AP 남음 {idle.Count - never}명)</size></color>" : "")}"
                : $"AP가 남은 유닛이 <b><color=#ffb855>{idle.Count}명</color></b> 있습니다. 턴을 끝낼까요?", small);
            float y = r.y + 46;
            for (int i = confirmPage * PerPage; i < Mathf.Min(idle.Count, (confirmPage + 1) * PerPage); i++)
            {
                var u = idle[i];
                string state = !ActionSystem.ActedThisTurn(u) ? (!u.Rolled ? "행동 안 함 (주사위 안 굴림)" : $"행동 안 함 (AP {u.Ap})") : $"AP {u.Ap} 남음";
                if (SpecButton(new Rect(r.x + 18, y, r.width - 36, 24), $"{u.Def.Name}  <color=#ffb855>{state}</color>  <color=#94887c>— 클릭해서 이동</color>", false))
                    GM.ActionSystem.FocusUnit(u);
                y += 28;
            }
            if (pages > 1)
            {
                y = r.y + 46 + rows * 28;
                if (SpecButton(new Rect(r.x + 18, y, 44, 24), "◀", false, confirmPage > 0)) confirmPage--;
                LocGUI.Label(new Rect(r.x, y, r.width, 24), $"{confirmPage + 1} / {pages}", labelC);
                if (SpecButton(new Rect(r.xMax - 62, y, 44, 24), "▶", false, confirmPage < pages - 1)) confirmPage++;
                var ev = Event.current;
                if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.LeftArrow && confirmPage > 0) { confirmPage--; ev.Use(); }
                if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.RightArrow && confirmPage < pages - 1) { confirmPage++; ev.Use(); }
            }
            if (SpecButton(new Rect(r.xMax - 18 - 90, r.yMax - 46, 90, 32), "<b>턴 종료</b> <size=10>[Enter]</size>", true)) GM.ActionSystem.ConfirmEndTurn();
            if (SpecButton(new Rect(r.xMax - 18 - 90 - 10 - 72, r.yMax - 46, 72, 32), "취소 <size=10>[Esc]</size>", false)) GM.ActionSystem.CancelEndTurn();
        }

        // ── 손패 (왼쪽부터 획득 순서대로) ─────────────────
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

        // 손패: 가운데 정렬, 카드끼리 살짝 겹쳐 부채꼴로 (손에 쥔 듯)
        float CardStep => CardStepFor(GM != null ? GM.Hand.Count : 0);
        float CardStepFor(int n) => n <= 1 ? CardW + 6f : Mathf.Clamp((HandRightEdge - HandLeftEdge - CardW) / (n - 1), CardW * 0.4f, CardW + 6f);
        const float FanDeg = 0f;   // 기울이면 글자가 기울고 뭉개져 읽기 어렵다 (높이만 부채꼴)
        float HandLeft(int n, float cw, float step) => HandMid - (cw + step * Mathf.Max(0, n - 1)) / 2f;
        float SlotX(int i) => HandLeft(GM != null ? GM.Hand.Count : 0, CardW, CardStep) + i * CardStep;
        /// <summary>부채꼴: 가운데에서 멀수록 기울고 조금 내려간다.</summary>
        static float FanOffset(int i, int n) => n <= 1 ? 0f : Mathf.Clamp(i - (n - 1) / 2f, -4f, 4f);
        float HandY => vh - CardH - 12 + HandSink(false);

        // ── 손패 잠김: 마우스가 손패 위에 없으면 카드가 화면 아래로 반쯤 내려간다 ──
        float handSinkK;   // 0 = 올라옴, 1 = 반쯤 잠김

        float HandSink(bool items) => handSinkK * (items ? ItemCardH : CardH) * 0.36f;

        /// <summary>손패 위에 마우스가 있거나, 카드를 골랐거나/끌거나/새로 받았을 때는 올라온다.</summary>
        void UpdateHandSink()
        {
            if (Event.current.type != EventType.Repaint) return;
            var mp = Event.current.mousePosition;
            int n = ShowItems ? GM.ItemSystem.ItemHand.Count : GM.Hand.Count;
            float cw = ShowItems ? ItemCardW : CardW;
            float step = ShowItems ? ItemStep(n) : CardStep;
            float left = HandLeft(n, cw, step);
            var region = Rect.MinMaxRect(Mathf.Min(left, HandMid - 100f) - 8f, HandY - 78f, Mathf.Max(left + cw + step * Mathf.Max(0, n - 1), HandMid + 100f) + 8f, vh + 1f);
            bool fresh = false;
            foreach (var v in handVis) if (Time.time - v.Born < DrawAnimTime + 0.9f) { fresh = true; break; }
            bool up = region.Contains(mp) || tutShow == "cards" || GM.InputController.SelectedCard >= 0 || armedItem >= 0 || dragItem >= 0 || pressItem >= 0 || fresh ||
                      cardFx.Count > 0 || Time.unscaledTime - handSwapAt < HandSwapTime || Time.unscaledTime - itemFlashAt < 1.2f;
            handSinkK = Mathf.MoveTowards(handSinkK, up ? 0f : 1f, Time.unscaledDeltaTime / 0.16f);
        }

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
            // 아이템 손패를 보고 있을 때 일반 카드를 얻으면 카드 탭으로 돌아가 보여 준다 (아이템을 끌고 있는 중이면 그대로)
            if (ShowItems && dragItem < 0 && armedItem < 0 && pressItem < 0) ToggleItemHand();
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
            UpdateHandSink();
            DrawHandToggle();
            // 교체 연출 (유닛 카드 ↔ 아이템 카드 같은 방식): 앞의 손패가 아래 모서리를 축으로 뒤로 넘어가며(세로로 납작해지며 어두워짐)
            // 사라지고, 뒤에 있던 손패가 같은 축에서 앞으로 넘어와 펴진다. 8fps로 끊어 픽셀 느낌.
            float k = (Time.unscaledTime - handSwapAt) / HandSwapTime;
            if (k < 1f)
            {
                k = Mathf.Floor(k * HandSwapTime * 16f) / (HandSwapTime * 16f);
                var m = GUI.matrix; var oc = GUI.color; bool oe = GUI.enabled;
                GUI.enabled = false;
                bool front = k < 0.5f;
                float f = front ? k / 0.5f : (k - 0.5f) / 0.5f;           // 0 → 1
                float sy = front ? Mathf.Cos(f * Mathf.PI * 0.5f) : Mathf.Sin(f * Mathf.PI * 0.5f);
                float shade = front ? 1f - 0.65f * f : 0.35f + 0.65f * f;  // 넘어갈수록 어두워짐 / 펴지며 밝아짐
                var pivot = new Vector2(HandMid, vh - 12f);
                GUIUtility.ScaleAroundPivot(new Vector2(1f, Mathf.Max(0.02f, sy)), pivot);
                GUI.color = new Color(oc.r * shade, oc.g * shade, oc.b * shade, oc.a);
                DrawHandMode(front ? !ShowItems : ShowItems);
                GUI.matrix = m; GUI.color = oc; GUI.enabled = oe;
                return;
            }
            DrawHandMode(ShowItems);
        }

        void DrawHandMode(bool items)
        {
            if (items) DrawItemHand(); else DrawCardHand();
        }

        // 카드 끌어다 쓰기: 손패에서 눌러 끌면 선택되고, 손패 위쪽(보드)에서 놓으면 그 칸에 사용
        int dragCard = -1;
        Vector2 dragFrom;
        bool dragging;

        void DrawCardDrag(int n, float handY)
        {
            if (dragCard < 0) return;
            var e = Event.current;
            if (dragCard >= n || !GM.CanControl) { dragCard = -1; dragging = false; return; }
            if (!dragging && (e.mousePosition - dragFrom).sqrMagnitude > 144f)
            {
                dragging = true;
                if (GM.InputController.SelectedCard != dragCard) GM.CardSystem.SelectCard(dragCard);
            }
            if (dragging && e.type == EventType.Repaint)
            {
                var m = GUI.matrix;
                var pivot = e.mousePosition - new Vector2(0, 14);
                GUIUtility.ScaleAroundPivot(new Vector2(0.55f, 0.55f), pivot * scale);
                var old = GUI.color;
                GUI.color = new Color(1, 1, 1, 0.85f);
                var c = GM.Hand[dragCard];
                DrawCardFace(new Rect(pivot.x - CardW / 2f, pivot.y - CardH, CardW, CardH), c, dragCard, true, false, true);
                GUI.color = old;
                GUI.matrix = m;
            }
            if (e.rawType == EventType.MouseUp)
            {
                if (dragging && e.mousePosition.y < handY - 20) GM.CardSystem.DropCard(dragCard);
                dragCard = -1;
                dragging = false;
            }
        }

        void DrawCardHand()
        {
            int n = GM.Hand.Count;
            float y = HandY;
            float now = Time.time;
            SyncHandVis();

            if (n == 0 && cardFx.Count == 0)
            {
                Shadow(new Rect(HandMid - 160, vh - 70, 320, 30), "손패가 비었습니다", subC, UiTex.Muted);
                return;
            }

            bool full = n >= Database.MaxHand;
            if (full) UiSkin.Glow(new Rect(HandMid - 380, vh - CardH - 118, 760, 78), new Color(0, 0, 0, 0.9f));
            if (full) Shadow(new Rect(HandMid - 350, vh - CardH - 90, 700, 22), "가득 참 — 다음 카드를 얻으면 가장 왼쪽 카드가 파괴됩니다", subC, UiTex.Crimson);

            // 겹친 카드 중 마우스 아래 맨 위(오른쪽) 카드만 hover
            int hoverIdx = -1;
            for (int i = 0; i < n; i++)
                if (now - handVis[i].Born >= DrawAnimTime && new Rect(handVis[i].X, GM.InputController.SelectedCard == i ? y - 16 : y, CardW, CardH).Contains(Event.current.mousePosition)) hoverIdx = i;

            var oldColor = GUI.color;
            for (int i = 0; i < n; i++)
            {
                var c = GM.Hand[i];
                var v = handVis[i];
                bool sel = GM.InputController.SelectedCard == i;
                bool usable = GM.CanControl;

                float age = now - v.Born;
                float t = Mathf.Clamp01(age / DrawAnimTime);
                float ease = 1f - (1f - t) * (1f - t) * (1f - t);
                float fan = FanOffset(i, n);
                bool hover = i == hoverIdx;
                var r = new Rect(v.X, (sel ? y - 16 : y) + (1f - ease) * (CardH + 30f) + (hover || sel ? 0f : fan * fan * 1.6f), CardW, CardH);
                if (hover && !sel) r.y -= 22;
                var fanMatrix = GUI.matrix;
                if (!hover && !sel) GUIUtility.RotateAroundPivot(fan * FanDeg, new Vector2(r.center.x, r.yMax) * scale);

                GUI.color = new Color(1, 1, 1, Mathf.Lerp(0.15f, 1f, ease));
                DrawCardFace(r, c, i, sel, hover, usable);

                // 획득 반짝임: 하얀 빛 + 퍼지는 금색 테두리
                float glow = Mathf.Clamp01(1f - (age - DrawAnimTime * 0.6f) / 0.7f);
                if (glow > 0f && age >= 0f)
                {
                    Fill(r, new Color(1f, 0.97f, 0.85f, 0.4f * glow * glow));
                    float grow = (1f - glow) * 10f + 2f;
                    Frame(new Rect(r.x - grow, r.y - grow, r.width + grow * 2, r.height + grow * 2), new Color(Gold.r, Gold.g, Gold.b, glow), 3f);
                    Shadow(new Rect(r.x, r.y - 26 - (1f - glow) * 10f, r.width, 22), "NEW", subC, new Color(Gold.r, Gold.g, Gold.b, glow));
                }

                // 가득 찼을 때 가장 왼쪽 카드 경고 (붉게 깜빡임)
                if (full && i == 0)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(now * 6f);
                    Frame(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), new Color(1f, 0.3f, 0.2f, 0.5f + 0.5f * pulse), 3f);
                    Fill(r, new Color(1f, 0.15f, 0.1f, 0.12f * pulse));
                }
                GUI.color = oldColor;
                GUI.matrix = fanMatrix;

                Block(r);
                if (hover) hoverCardTip = CardTip(c);
                if (hover && Event.current.type == EventType.MouseDown && Event.current.button == 0) { dragCard = i; dragFrom = Event.current.mousePosition; dragging = false; }
                if (hover && LocGUI.Button(r, GUIContent.none, GUIStyle.none)) GM.CardSystem.SelectCard(i);
            }
            DrawCardDrag(n, y);

            foreach (var fx in cardFx)
            {
                if (fx.Shatter) DrawShatterFx(fx, now);
                else DrawUseFx(fx, now);
            }
            GUI.color = oldColor;
        }

        /// <summary>카드에 마우스를 올리면: 시너지 태그 설명.</summary>
        string CardTip(CardDef c)
        {
            if (c != null && c.Type == CardType.Skill)
            {
                var note = GM.DayNightSystem.CardTimeNote(c);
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
                GM.CombatSystem.SynergyCounts.TryGetValue(id, out int n);
                bool mine = false;
                foreach (var x in GM.Units) if (x.IsPlayer && x.Def == u) { mine = true; break; }
                string hex = ColorUtility.ToHtmlStringRGB(s.Color);
                sb.Append($"\n<color=#{hex}><b>{s.Name}</b></color> <color=#999999>(현재 {n}종{(mine ? "" : $", 소환하면 {n + 1}종")})</color>");
                for (int i = 0; i < s.Tiers.Length; i++)
                    sb.Append($"\n   {(n >= s.Need[i] ? "<color=#ffffff>" : "<color=#888888>")}{s.Need[i]}종: {s.Tiers[i].Desc}</color>");
            }
            return sb.ToString();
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
            DrawCardFace(r, fx.Def, -1, true, false, true);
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
                DrawCardFace(r, fx.Def, -1, false, false, false);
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
                DrawCardFace(new Rect(-pc.Src.x, -pc.Src.y, CardW, CardH), fx.Def, -1, false, false, false);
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
                ("⟲", "카메라 왼쪽으로 돌리기 (Z)", () => GM.BoardBuilder.RotateCamera(1), true),
                ("⟳", "카메라 오른쪽으로 돌리기 (C)", () => GM.BoardBuilder.RotateCamera(-1), true),
                ("다음", "다음 유닛 (Tab)", GM.InputController.NextUnit, GM.CanControl),
                ("취소", "취소 · 뒤로 (Esc / 길게 누르기)", GM.InputController.EscapePressed, true),
                ("굴림", "주사위 굴리기 (Space)", GM.InputController.RollSelected, GM.CanControl && GM.Selected != null && GM.Selected.Controllable && !GM.Selected.Rolled),
            };
            float x = vw - bw - 12f, y = vh - 252f - items.Length * (bh + gap);
            foreach (var it in items)
            {
                var r = new Rect(x, y, bw, bh);
                if (Button(r, it.label, new Color(0.2f, 0.22f, 0.3f, 0.92f), it.on, smallC)) it.act();
                if (r.Contains(Event.current.mousePosition)) uiTip = it.tip;
                y += bh + gap;
            }
        }

        void DrawModeBanner()
        {
            string text = null;
            var card = GM.CardSystem.SelectedCardDef;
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
            else if (GM.InputController.SelectedAbilityDef != null) text = $"{GM.InputController.SelectedAbilityDef.Name} (AP {GM.CombatSystem.ApCostOf(GM.InputController.SelectedAbilityDef, GM.Selected)}): 대상을 클릭";
            else if (GM.OrderSystem.DisarmMode) text = "함정 해제: 옆 칸의 노란 함정을 클릭";
            else if (GM.InteractSystem.PushMode) text = "상자 밀기: 옆 칸의 노란 상자를 클릭";
            else if (GM.InteractSystem.DevSpawnDef != null) text = $"[개발자] {GM.InteractSystem.DevSpawnDef.Name} 소환: 빈 칸 클릭 (계속 소환 가능) · R 회전";
            else if (GM.DevTools.DevKillMode) text = "[개발자] 처치할 유닛을 클릭";
            else if (GM.DevTools.DevPlace != DevPlaceKind.None) text = $"[개발자] {DevTools.DevPlaceNames[(int)GM.DevTools.DevPlace]}: 칸 클릭 (계속 가능 · 우클릭 취소)";
            if (card != null && card.Type == CardType.Building)
            {
                var bd = Database.Unit(card.Ref);
                if (bd.NeedsEmptyRoom) text += " — 몬스터가 없는 빈 방 (아군이 들어가 있는 방)에만";
                else if (bd.AtkAura > 0) text += $" — 효과는 {bd.AuraRange}칸 안의 아군에게만";
                else if (bd.HealAura > 0) text += $" — 효과는 {bd.HealAuraRange}칸 안의 아군에게만";
            }
            if (text == null) return;
            if (card != null && card.Type != CardType.Skill) text += " · R: 회전";
            // 명세서 05: 위쪽 가운데 팔각 배너 — 파란 점 · 안내 문구 · [우클릭: 취소] 칩
            const string cancelChip = "[우클릭: 취소]";
            float chipW = tiny.CalcSize(new GUIContent(cancelChip)).x + 12f;
            // 긴 문구는 줄바꿈 (잘리지 않게): 화면 폭 60% 안에서 감싼다
            float maxW = Mathf.Clamp(vw * 0.6f, 320f, 760f);
            var content = new GUIContent(text);
            float oneLine = labelC.CalcSize(content).x;
            float textW = Mathf.Min(maxW - chipW - 52f, oneLine + 4f);
            var bannerStyle = BannerStyle();
            float h = Mathf.Max(34f, bannerStyle.CalcHeight(content, textW) + 12f);
            float w = textW + chipW + 52f;
            var r = new Rect(vw / 2f - w / 2f, GM.BossSystem.BossBattle ? 128 : 104, w, h);
            UiTex.PanelFace(r);
            float pulse = 0.5f + 0.5f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f));
            Fill(new Rect(r.x + 14, r.center.y - 4, 8, 8), new Color(UiTex.Sky.r, UiTex.Sky.g, UiTex.Sky.b, pulse));
            Shadow(new Rect(r.x + 30, r.y + 6, textW, h - 12), text, bannerStyle, UiTex.TextCol);
            var cr = new Rect(r.xMax - chipW - 14, r.center.y - 9, chipW, 18);
            UiTex.SlotFace(cr);
            LocGUI.Label(cr, $"<color=#ffb855>{cancelChip}</color>", tinyC);
        }

        // ── 주사위 (굴리는 유닛 옆에 작게) ────────────────
        /// <summary>
        /// 3D 주사위: 굴림마다 렌더 텍스처를 '던진 자리'(월드 좌표)에 그린다. 유닛이 움직여도 주사위는 그 자리에 남는다.
        /// </summary>
        void DrawDice()
        {
            var tray = GM.TacticsSystem.Dice3D;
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
            string info = !string.IsNullOrEmpty(hoverCardTip) ? hoverCardTip : !string.IsNullOrEmpty(uiTip) ? uiTip : GM.InputController.HoverInfo;
            if (string.IsNullOrEmpty(info) || GM.Phase == GamePhase.Victory || GM.Phase == GamePhase.Defeat) return;
            var mp = Event.current.mousePosition;
            var r = TipRect(info, mp, 440f);
            // 카드 설명은 가리킨 카드를 덮지 않게 손패 위로
            if (!string.IsNullOrEmpty(hoverCardTip) && !GearOpen) r.y = Mathf.Max(4f, Mathf.Min(r.y, vh - CardH - 74f - r.height));
            DrawTipBox(r, info);
        }

        Rect TipRect(string info, Vector2 mp, float maxW)
        {
            var content = new GUIContent(Loc.T(info));
            float tw = small.CalcSize(content).x + 4f, th;
            if (tw > maxW) { tw = maxW; th = wrap.CalcHeight(content, tw); }
            else th = small.CalcSize(content).y;
            var r = new Rect(mp.x + 18, mp.y + 14, tw + 32, th + 26);
            if (r.xMax > vw) r.x = mp.x - r.width - 8;
            if (r.yMax > vh) r.y = mp.y - r.height - 8;
            r.x = Mathf.Max(0f, r.x);
            r.y = Mathf.Max(0f, r.y);
            return r;
        }

        void DrawTipBox(Rect r, string info)
        {
            Fill(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.045f, 0.038f, 0.034f, 1f));
            UiSkin.Draw(r, UiSkin.Plate.Tip);
            var inner = new Rect(r.x + 16, r.y + 12, r.width - 32, r.height - 24);
            LocGUI.Label(inner, info, small.CalcSize(new GUIContent(Loc.T(info))).x + 4f > inner.width + 1f ? wrap : small);
        }

        void DrawGameOver()
        {
            if (GM.Phase != GamePhase.Victory && GM.Phase != GamePhase.Defeat) return;
            bool win = GM.Phase == GamePhase.Victory;
            Fill(new Rect(0, 0, vw, vh), new Color(0.02f, 0.015f, 0.012f, 0.72f));
            Block(new Rect(0, 0, vw, vh));

            bool res = Meta.ResourcesEnabled;
            var run = GM.RunEventSystem;
            Color accent = win ? (Color)UiTex.Yellow : new Color32(0xe0, 0x28, 0x28, 0xff);
            const float rowH = 24f;
            int relicRows = Mathf.Min(4, run.EndRelics.Count);
            float ph = 72 + 4 * rowH + 14 + (run.EndRelics.Count > 0 ? 26 + relicRows * 20 : 0) + (run.OpenedDifficulty != null ? 34 : 0) + (res ? 94 : 0) + 64;
            var r = new Rect(vw / 2f - 290, Mathf.Max(130f, (vh - ph) / 2f + 50f), 580, ph);
            UiSkin.Glow(new Rect(vw / 2f - 520, r.y - 230, 1040, 300), new Color(accent.r, accent.g * 0.8f, accent.b * 0.6f, win ? 0.3f : 0.22f));
            int bs = bigC.fontSize;
            bigC.fontSize = 72;
            Shadow(new Rect(0, r.y - 118, vw, 100), win ? (GM.Escaped ? "탈출 성공!" : "던전 클리어!") : "패배", bigC, win ? (Color)UiTex.Yellow : UiTex.Crimson);
            bigC.fontSize = bs;
            UiTex.PanelFace(r);
            float x = r.x + 32, w = r.width - 64;
            LocGUI.Label(new Rect(x, r.y + 22, w, 24),
                win ? (GM.Escaped ? $"{GM.Turn}턴 만에 던전에서 탈출했습니다. 자원은 절반만 가져갑니다." : $"{GM.Turn}턴 만에 {GM.BossSystem.BossName}을(를) 쓰러뜨리고 보물을 손에 넣었습니다.") : (run.DefeatReason ?? "본진 제단이 파괴되었습니다."), smallC);
            float by = r.y + 62;

            // 이번 판 기록: 두 줄 칸
            float cw = (w - 20) / 2f;
            void Row(int i, string name, string value)
            {
                var cell = new Rect(x + (i % 2) * (cw + 20), by + (i / 2) * rowH, cw, rowH);
                LocGUI.Label(new Rect(cell.x, cell.y, cell.width, rowH), $"<color=#94887c>{name}</color>", small);
                LocGUI.Label(new Rect(cell.x, cell.y, cell.width, rowH), $"<b>{value}</b>", smallR);
                Fill(new Rect(cell.x, cell.yMax - 4, cell.width, 1), UiTex.Line);
            }
            var best = run.Stats.Best();
            string bosses = "";
            foreach (var g in System.Linq.Enumerable.GroupBy(run.Stats.bosses, id => id))
            {
                int n = System.Linq.Enumerable.Count(g);
                bosses += (bosses.Length > 0 ? ", " : "") + (Database.Unit(g.Key)?.Name ?? g.Key) + (n > 1 ? $" x{n}" : "");
            }
            Row(0, "턴", $"{GM.Turn}");
            Row(1, "플레이 타임", RunEventSystem.FormatTime(run.PlayTime));
            Row(2, "처치", $"{run.Stats.kills}");
            Row(3, "아군 손실", $"{run.playerLosses}");
            LocGUI.Label(new Rect(x, by + 2 * rowH, w, rowH), "<color=#94887c>최고의 유닛</color>", small);
            LocGUI.Label(new Rect(x, by + 2 * rowH, w, rowH), best != null ? $"<b><color=#ffb855>{Database.Unit(best.id)?.Name ?? best.id}</color> Lv.{best.level} · 처치 {best.kills}</b>" : "-", smallR);
            LocGUI.Label(new Rect(x, by + 3 * rowH, w, rowH), "<color=#94887c>쓰러뜨린 보스</color>", small);
            LocGUI.Label(new Rect(x + 110, by + 3 * rowH, w - 110, rowH), bosses.Length > 0 ? $"<b>{bosses}</b>" : "-", smallR);
            by += 4 * rowH + 8;

            if (run.EndRelics.Count > 0)
            {
                LocGUI.Label(new Rect(x, by, w, 22), $"<color=#94887c>찾은 유물</color> <b>{run.EndRelics.Count}</b>", small);
                by += 24;
                for (int i = 0; i < relicRows; i++)
                {
                    var (id, kept) = run.EndRelics[i];
                    var rd = Relics.Get(id);
                    if (rd != null)
                    {
                        Fill(new Rect(x + 4, by + 6, 6, 6), rd.Color);
                        LocGUI.Label(new Rect(x + 16, by, w, 20), $"<b>{rd.Name}</b>", small);
                        LocGUI.Label(new Rect(x, by, w, 20), kept ? "<color=#a3e635>캠프로 가져감</color>" : "<color=#e0503c>잃어버림</color>", smallR);
                    }
                    by += 20;
                }
                by += 2;
            }
            if (run.OpenedDifficulty != null)
            {
                UiTex.RowFace(new Rect(x, by, w, 28), true);
                LocGUI.Label(new Rect(x, by, w, 26), $"<b><color=#ffb855>새 난이도 해금: {run.OpenedDifficulty}</color></b>", smallC);
                by += 34;
            }
            if (res)
            {
                var box = new Rect(x, by, w, 80);
                UiTex.SpecPanel(box, UiTex.Line, new Color32(0x10, 0x0e, 0x0c, 0xff));
                LocGUI.Label(new Rect(box.x + 14, box.y + 10, 120, 22), "<color=#94887c>얻은 자원</color>", small);
                LocGUI.Label(new Rect(box.x + 14, box.y + 10, box.width - 28, 22), $"<color=#d9a066>목재 {run.RunWood}</color> · 석재 {run.RunStone} · <color=#8fd8ff>마정석 {run.RunCrystal}</color>", smallR);
                Fill(new Rect(box.x + 14, box.y + 39, box.width - 28, 1), UiTex.Line);
                LocGUI.Label(new Rect(box.x + 14, box.y + 46, 160, 22), win && !GM.Escaped ? "<b><color=#ffb855>캠프로 가져감</color></b>" : "<b><color=#e0503c>캠프로 가져감 (50%)</color></b>", small);
                LocGUI.Label(new Rect(box.x + 14, box.y + 46, box.width - 28, 22), $"<b><color=#d9a066>{run.BankedWood}</color> · {run.BankedStone} · <color=#8fd8ff>{run.BankedCrystal}</color></b>", smallR);
                by += 94;
            }
            float bw2 = (w - 14) / 2f;
            if (ResultButton(new Rect(x, by, bw2, 44), SceneLoader.CampEnabled ? "캠프로 돌아가기" : "타이틀로", true))
                GM.RunEventSystem.ReturnToCamp();
            if (ResultButton(new Rect(x + bw2 + 14, by, bw2, 44), "같은 덱으로 다시", false))
                GM.NewGame();
        }

        /// <summary>결과 창 버튼. main = 불붙은 버튼.</summary>
        bool ResultButton(Rect r, string text, bool main)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            UiTex.ButtonFace(r, main, hover);
            Shadow(r, text, labelC, main ? UiSkin.OnAmber : hover ? UiTex.TextHi : UiTex.TextCol);
            Block(r);
            return LocGUI.Button(r, GUIContent.none, GUIStyle.none);
        }
    }
}
