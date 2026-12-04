using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>IMGUI 기반 HUD. 세로 900 가상 해상도 기준으로 스케일된다.</summary>
    public class GameUI : MonoBehaviour
    {
        public GameManager GM;
        public bool ShowHelp = true;

        const float RefHeight = 900f;
        const float CardW = 128f, CardH = 172f, CardGap = 8f;

        float scale = 1f, vw, vh;
        bool stylesReady;
        Font font;
        GUIStyle label, labelC, small, smallC, smallR, tinyWrap, tiny, tinyC, title, wrap, popup, bigC, diceNum;

        readonly List<Rect> blockers = new List<Rect>();

        static readonly Color PanelColor = new Color(0.06f, 0.055f, 0.08f, 0.9f);
        static readonly Color Gold = new Color(1f, 0.82f, 0.3f);
        static readonly Color UnitCardCol = new Color(0.22f, 0.42f, 0.85f);
        static readonly Color BuildingCardCol = new Color(0.78f, 0.5f, 0.18f);
        static readonly Color SkillCardCol = new Color(0.58f, 0.3f, 0.82f);
        static readonly string[] AbilityKeyNames = { "Q", "E", "F" };

        public bool IsPointerOverUI()
        {
            var m = Mouse.current;
            if (m == null) return false;
            Vector2 p = m.position.ReadValue();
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
            bigC = new GUIStyle(labelC) { fontSize = 34, fontStyle = FontStyle.Bold };
            diceNum = new GUIStyle(labelC) { fontSize = 40, richText = false };
            if (UiTex.PixelFont != null) diceNum.font = UiTex.PixelFont;
            stylesReady = true;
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

            DrawWorldLabels();
            DrawTopBar();
            DrawBossBar();
            DrawMinimap();
            DrawBossAlert();
            float y = DrawUnitPanel();
            if (ShowHelp) DrawHelp(y + 8);
            DrawLog();
            DrawHand();
            DrawEndTurn();
            DrawEndTurnConfirm();
            DrawModeBanner();
            DrawTooltip();
            DrawDice();
            DrawGameOver();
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

        static Color CardColor(CardType t) =>
            t == CardType.Unit ? UnitCardCol : t == CardType.Building ? BuildingCardCol : SkillCardCol;

        static string CardTypeName(CardType t) =>
            t == CardType.Unit ? "유닛" : t == CardType.Building ? "건물" : "스킬";

        // ── 월드 라벨 ─────────────────────────────────────
        void DrawWorldLabels()
        {
            var cam = GM.Cam;
            if (cam == null) return;

            foreach (var u in GM.Units)
            {
                if (!GM.Seen(u)) continue;   // 어둠 속의 적은 표시하지 않음
                var sp = cam.WorldToScreenPoint(u.transform.position + Vector3.up * (u.VisualHeight + 0.2f));
                if (sp.z < 0 || sp.x < -50 || sp.y < -50 || sp.x > Screen.width + 50 || sp.y > Screen.height + 50) continue;
                var g = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
                if (u.Flying && GM.UnitAtLayer(u.Pos, false) != null) g.y -= 34;   // 지상 유닛과 겹친 공중 유닛은 라벨을 위로

                var barCol = u.IsPlayer ? (u.IsBuilding ? new Color(0.4f, 0.7f, 1f) : new Color(0.3f, 0.85f, 0.4f)) : new Color(0.95f, 0.3f, 0.25f);
                HpBar(new Rect(g.x - 25, g.y, 50, 6), u.Hp, u.MaxHp, barCol, u.Shield);
                Shadow(new Rect(g.x - 30, g.y + 6, 60, 15), u.Shield > 0 ? $"{u.Hp}+{u.Shield}" : $"{u.Hp}/{u.MaxHp}", tinyC, Color.white);

                var st = u.StatusText();
                if (st.Length > 0) Shadow(new Rect(g.x - 80, g.y + 19, 160, 15), st, tinyC, new Color(0.8f, 1f, 0.6f));

                string tag = null;
                Color tagColor = Color.white;
                if (u.IsPlayer && !u.IsBuilding)
                {
                    if (u.StunnedThisTurn) { tag = "기절"; tagColor = new Color(0.6f, 0.75f, 1f); }
                    else if (!u.Rolled) { tag = u.BonusAp > 0 ? $"주사위 ● (+{u.BonusAp})" : "주사위 ●"; tagColor = new Color(0.7f, 0.8f, 1f); }
                    else if (u.Ap > 0) { tag = $"AP {u.Ap}"; tagColor = Gold; }
                    else { tag = "행동 완료"; tagColor = new Color(0.6f, 0.6f, 0.6f); }
                }
                else if (u.Team == Team.Enemy && u.Aggro && !u.IsBuilding) { tag = "!"; tagColor = new Color(1f, 0.4f, 0.3f); }
                else if (u.IsBuilding) { tag = u.Def.Name; tagColor = new Color(0.85f, 0.85f, 0.9f); }
                if (tag != null) Shadow(new Rect(g.x - 60, g.y - 17, 120, 15), tag, tinyC, tagColor);
            }

            foreach (var p in GM.Popups)
            {
                if (!GM.IsVisibleWorld(p.World)) continue;
                var sp = cam.WorldToScreenPoint(p.World);
                if (sp.z < 0) continue;
                var g = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
                var c = p.Color;
                c.a = Mathf.Clamp01(1.4f - p.Age);
                Shadow(new Rect(g.x - 110, g.y - 14, 220, 28), p.Text, popup, c);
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
            GUI.Label(new Rect(14, 8, vw - 250, 24),
                $"<b>던전 다이스</b>   턴 {GM.Turn} · {phase} · <color=#ffd34d>골드 {GM.Gold}</color> (+{GM.Income}/턴) · " +
                $"보너스 카드 {GM.BonusCardsThisTurn}/{Database.MaxBonusCardsPerTurn} · 남은 적 {GM.EnemyCount} · 보물 {treasure} · 본진 {portal}",
                label);

            if (Button(new Rect(vw - 118, 5, 108, 28), "새 던전", new Color(0.3f, 0.25f, 0.35f)))
                GM.NewGame();
            if (Button(new Rect(vw - 226, 5, 50, 28), "◀ Z", new Color(0.22f, 0.25f, 0.32f), true, smallC))
                GM.RotateCamera(-1);
            if (Button(new Rect(vw - 172, 5, 50, 28), "C ▶", new Color(0.22f, 0.25f, 0.32f), true, smallC))
                GM.RotateCamera(1);
        }

        /// <summary>살아 있는 보스의 체력바 (화면 상단 중앙).</summary>
        void DrawBossBar()
        {
            Unit boss = null;
            foreach (var u in GM.Units) if (u.Def.Boss && !u.Dead) { boss = u; break; }
            if (boss == null) return;
            float w = Mathf.Clamp(vw - 760f, 200f, 420f);
            var r = new Rect((vw - w) / 2f, 44, w, 30);
            Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(0, 0, 0, 0.75f));
            Shadow(new Rect(r.x, r.y - 1, r.width, 16), $"<b>{boss.Def.Name}</b>  {boss.Hp}/{boss.MaxHp}", tinyC, new Color(1f, 0.75f, 0.55f));
            HpBar(new Rect(r.x + 6, r.y + 17, r.width - 12, 8), boss.Hp, boss.MaxHp, new Color(0.85f, 0.35f, 0.15f), boss.Shield);
            string sub;
            if (GM.BossState == BossPhase.Dormant)
                sub = $"<color=#a0a0b0>잠들어 있음</color> — 보스룸 진입 · 처치 {GM.Kills}/{Database.BossWakeKills} · 턴 {GM.Turn}/{Database.BossWakeTurn}";
            else if (GM.PortalUnit != null && !GM.PortalUnit.Dead)
                sub = $"<color=#ff7050>진군 중</color> — 본진까지 {GameManager.Manhattan(boss.Pos, GM.PortalUnit.Pos)}칸";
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

        /// <summary>오른쪽 위 로그 아래의 미니맵. 클릭/드래그로 카메라 이동.</summary>
        void DrawMinimap()
        {
            var tex = GM.Minimap;
            if (tex == null) return;
            float max = 200f;
            float s = max / Mathf.Max(GM.Map.Width, GM.Map.Height);
            float w = GM.Map.Width * s, h = GM.Map.Height * s;
            var panel = new Rect(vw - 10 - max - 12, 46 + 10 * 18 + 16 + 8, max + 12, max + 30);
            Panel(panel);
            GUI.Label(new Rect(panel.x + 8, panel.y + 3, panel.width, 18), "<b>미니맵</b>", tiny);
            var r = new Rect(panel.x + 6 + (max - w) / 2f, panel.y + 22 + (max - h) / 2f, w, h);
            minimapRect = r;
            Fill(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), new Color(0, 0, 0, 1));
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, false);

            Vector2 ToMini(Vector2Int p) => new Vector2(r.x + (p.x + 0.5f) * s, r.y + (p.y + 0.5f) * s);
            float dot = Mathf.Max(2f, s * 1.4f);
            foreach (var u in GM.Units)
            {
                bool boss = u.Def.Boss && GM.BossState == BossPhase.Awake;
                if (!GM.Seen(u) && !boss) continue;
                var c = u.IsPlayer ? (u.IsBuilding ? new Color(0.4f, 0.7f, 1f) : new Color(0.35f, 1f, 0.45f)) : new Color(1f, 0.25f, 0.2f);
                float d = dot;
                if (boss)
                {
                    c = ((int)(Time.time * 4f)) % 2 == 0 ? new Color(1f, 0.55f, 0.1f) : Color.white;   // 보스 경보: 깜빡임
                    d = dot * 2f;
                }
                if (u.Def.IsPortal) d = dot * 1.8f;
                var m = ToMini(u.Pos);
                Fill(new Rect(m.x - d / 2f, m.y - d / 2f, d, d), c);
            }

            // 카메라 위치
            var cm = ToMini(GM.CameraTile);
            float cw = GM.CameraOrtho * 2.4f * s, ch = GM.CameraOrtho * 2f * s;
            Frame(new Rect(cm.x - cw / 2f, cm.y - ch / 2f, cw, ch), new Color(1f, 1f, 1f, 0.8f), 1f);

            var e = Event.current;
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && r.Contains(e.mousePosition))
            {
                GM.LookAtTile(new Vector2Int(Mathf.FloorToInt((e.mousePosition.x - r.x) / s), Mathf.FloorToInt((e.mousePosition.y - r.y) / s)));
                e.Use();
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
                GUI.Label(new Rect(r0.x + 12, r0.y + 8, r0.width - 24, 40), "유닛을 클릭해서 선택하세요. (Tab: 다음 유닛)", wrap);
                return r0.yMax;
            }

            var abilities = u.Def.Abilities;
            float h = 120 + (u.IsBuilding ? 30 : 50 + abilities.Length * 46 + 18 + 18 + 34 + 52 + (u.MaxMp > 0 ? 16 : 0));
            var r = new Rect(10, 46, 280, h);
            Panel(r);

            float x = r.x + 12, y = r.y + 8, w = r.width - 24;
            GUI.Label(new Rect(x, y, w, 26), u.Def.Name, title);
            y += 28;
            HpBar(new Rect(x, y + 4, 180, 10), u.Hp, u.MaxHp, new Color(0.3f, 0.85f, 0.4f), u.Shield);
            GUI.Label(new Rect(x + 190, y - 2, 80, 20), u.Shield > 0 ? $"{u.Hp}/{u.MaxHp} +{u.Shield}" : $"{u.Hp}/{u.MaxHp}", small);
            y += 20;

            if (u.IsBuilding)
            {
                GUI.Label(new Rect(x, y, w, 40), $"<color=#bbbbbb>{u.Def.Desc}</color>", wrap);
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
            GUI.Label(new Rect(x, y, w, 20), $"공격력 {atkText}   <color=#aaaaaa>주사위</color> <color=#ffd34d>{u.Def.DiceText}</color>", small);
            y += 18;
            var st = u.StatusText();
            GUI.Label(new Rect(x, y, w, 20), st.Length > 0 ? $"<color=#cfff99>{st}</color>" : "<color=#888888>상태 이상 없음</color>", small);
            y += 18;
            // 이번 턴 행동 요약
            if (u.IsPlayer)
                GUI.Label(new Rect(x, y, w, 20), $"<color=#9a9a9a>이번 턴:</color> <color=#dddddd>{u.TurnSummary()}</color>", tiny);
            y += 24;

            // 주사위
            var rollRect = new Rect(x, y, w, 38);
            if (u.StunnedThisTurn)
            {
                Fill(rollRect, new Color(0.15f, 0.18f, 0.28f));
                Shadow(rollRect, "기절 — 이번 턴 행동 불가", labelC, new Color(0.7f, 0.8f, 1f));
            }
            else if (!u.Rolled)
            {
                if (Button(rollRect, u.BonusAp > 0 ? $"주사위 굴리기 [Space]  (+{u.BonusAp})" : "주사위 굴리기  [Space]",
                        new Color(0.2f, 0.4f, 0.75f), GM.CanControl && u.IsPlayer))
                    GM.RollSelected();
            }
            else
            {
                Fill(rollRect, new Color(0.15f, 0.13f, 0.1f));
                Shadow(rollRect, u.Ap > 0 ? $"남은 AP  <b>{u.Ap}</b>" : "행동 완료", labelC, u.Ap > 0 ? Gold : Color.gray);
            }
            y += 46;

            // 스킬
            for (int i = 0; i < abilities.Length; i++)
            {
                var ab = Database.Ability(abilities[i]);
                var br = new Rect(x, y, w, 42);
                bool can = GM.CanControl && u.IsPlayer && u.Rolled && !u.StunnedThisTurn && u.Ap >= ab.ApCost && u.Mp >= ab.MpCost;
                bool active = GM.SelectedAbility == i;
                var bg = active ? new Color(0.75f, 0.45f, 0.15f) : i == 0 ? new Color(0.28f, 0.3f, 0.36f) : new Color(0.42f, 0.25f, 0.5f);
                if (Button(br, "", bg, can)) GM.SelectAbility(i);
                string key = i < AbilityKeyNames.Length ? $"[{AbilityKeyNames[i]}] " : "";
                string kind = i == 0 ? "일반" : "특수";
                GUI.Label(new Rect(br.x + 8, br.y + 3, br.width - 16, 20),
                    $"{key}<b>{ab.Name}</b>  <color=#bbbbbb>{kind}</color>", small);
                string cost = ab.MpCost > 0 ? $"<color=#ffd34d>AP {ab.ApCost}</color> <color=#8fb0ff>MP {ab.MpCost}</color>" : $"<color=#ffd34d>AP {ab.ApCost}</color>";
                GUI.Label(new Rect(br.x + br.width - 110, br.y + 3, 104, 20), cost, smallR);
                GUI.Label(new Rect(br.x + 8, br.y + 21, br.width - 16, 20), $"<color=#cccccc>{ab.Desc}</color>", tiny);
                y += 46;
            }

            // 행동 넘기기 / 태세
            if (u.IsPlayer)
            {
                float bw = (w - 9) / 4f;
                var stances = new[] { Stance.None, Stance.Guard, Stance.Rest, Stance.Ambush };
                var labels = new[] { "일반 [N]", "방어 [G]", "휴식 [V]", "매복 [B]" };
                var cols = new[] { new Color(0.32f, 0.32f, 0.36f), new Color(0.22f, 0.35f, 0.55f), new Color(0.22f, 0.45f, 0.32f), new Color(0.3f, 0.3f, 0.3f) };
                for (int k = 0; k < 4; k++)
                {
                    var br = new Rect(x + (bw + 3) * k, y, bw, 30);
                    bool cur = u.Stance == stances[k];
                    bool ok = cur || GM.CanSetStance(u, stances[k], out _);
                    if (Button(br, labels[k], cur ? new Color(0.75f, 0.55f, 0.15f) : cols[k], ok && !cur, tinyC)) GM.SetStance(stances[k]);
                    if (cur) Frame(br, Gold, 2f);
                }
                y += 34;
                string info = u.Stance == Stance.None ? "<color=#999999>태세는 언제든 바꿀 수 있음 (능력치 변화 시 고정)</color>"
                    : $"<color=#cfe3ff>{GameManager.StanceDesc(u.Def, u.Stance)}</color>" + (u.StanceLocked ? " <color=#ff9a7a>[고정]</color>" : "");
                GUI.Label(new Rect(x, y, w - 84, 40), info, tinyWrap);
                bool canSkip = GM.CanControl && !u.StunnedThisTurn && u.Stance == Stance.None && (!u.Rolled || u.Ap > 0);
                if (Button(new Rect(x + w - 80, y + 2, 80, 26), "넘기기 [X]", new Color(0.4f, 0.32f, 0.22f), canSkip, tinyC)) GM.SkipSelected();
            }
            return r.yMax;
        }

        // ── 턴 종료 확인 ──────────────────────────────────
        void DrawEndTurnConfirm()
        {
            if (!GM.EndTurnConfirmOpen) return;
            var idle = GM.IdleUnits();
            if (idle.Count == 0) { GM.ConfirmEndTurn(); return; }
            int rows = Mathf.Min(idle.Count, 8);
            var r = new Rect(vw / 2f - 190, vh / 2f - 60 - rows * 15, 380, 110 + rows * 30);
            Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.35f));
            Block(new Rect(0, 0, vw, vh));
            Panel(r);
            GUI.Label(new Rect(r.x, r.y + 10, r.width, 24), "<b>아직 행동하지 않은 유닛이 있습니다</b>", labelC);
            float y = r.y + 40;
            for (int i = 0; i < rows; i++)
            {
                var u = idle[i];
                string state = !u.Rolled ? "주사위 안 굴림" : $"AP {u.Ap} 남음";
                if (Button(new Rect(r.x + 16, y, r.width - 32, 26), $"{u.Def.Name}  <color=#ffd34d>{state}</color>  <color=#999999>— 클릭해서 이동</color>",
                        new Color(0.2f, 0.2f, 0.26f), true, smallC))
                    GM.FocusUnit(u);
                y += 30;
            }
            if (idle.Count > rows) { GUI.Label(new Rect(r.x, y - 4, r.width, 18), $"외 {idle.Count - rows}명", tinyC); y += 14; }
            float bw = (r.width - 44) / 2f;
            if (Button(new Rect(r.x + 16, r.yMax - 44, bw, 32), "그래도 턴 종료  [Enter]", new Color(0.6f, 0.25f, 0.2f))) GM.ConfirmEndTurn();
            if (Button(new Rect(r.x + 28 + bw, r.yMax - 44, bw, 32), "돌아가기  [Esc]", new Color(0.3f, 0.3f, 0.35f))) GM.CancelEndTurn();
        }

        void DrawHelp(float top)
        {
            var r = new Rect(10, top, 280, 448);
            if (r.yMax > vh - CardH - 64) return;   // 공간이 없으면 생략 (손패 + 손패 개수 줄 위)
            Panel(r);
            GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 24, r.height - 16),
                "<b>조작법</b>  <color=#888888>(H: 숨기기)</color>\n" +
                "• 카드 클릭/숫자키 → 대상 칸 클릭 (골드 소모)\n" +
                "• 유닛 선택 → Space: 삼각 주사위 2개 → 합만큼 AP\n" +
                "• <color=#cccccc>회색 칸</color> 이동(칸당 AP 1) · <color=#ff6a5a>빨간 적</color> 일반 공격\n" +
                "• Q/E/F: 스킬 선택 → 주황 칸 클릭\n" +
                "• Enter: 턴 종료 · Tab: 다음 유닛 · X: 행동 넘기기\n" +
                "• 태세 N 일반 · G 방어 · V 휴식 · B 매복 (언제든 전환,\n  태세 중 피격/버프 등 변화가 생기면 고정)\n" +
                "• 유닛마다 주사위(예: 1d12 도박, 4d2 안정)와 태세 수치가 다름\n" +
                "• Shift+클릭/골드 부족: 카드 예약\n" +
                "• 우클릭/Esc: 취소 · WASD/휠: 카메라\n" +
                "• Z/C: 화면 중앙 기준 90° 회전 · 미니맵 클릭: 이동\n\n" +
                "<b>카드</b>: 매 턴 2장 + 적 처치 보너스(턴당 최대 2장)\n" +
                $"손패 최대 {Database.MaxHand}장, 넘치면 가장 왼쪽 카드 파괴\n" +
                "<b>상자</b>: 일반 = 골드+카드 · <color=#c080ff>저주</color> = 시련을 버티면 영구 강화\n" +
                "<b>함정</b>: 가시/독 — 지상 유닛만 발동\n" +
                "<b>공중 유닛</b>: 낭떠러지 위를 날고, 지상 유닛과 한 칸에 겹칠 수 있음\n" +
                "<b>시야</b>: 아군 주변만 보임. 어둠 속 적은 보이지 않음\n" +
                "<b>보스</b>: 보스룸 진입/적 처치/턴 경과 시 깨어나 벽을 부수며 본진으로!\n" +
                "<b>목표</b>: 오크 족장 처치 + 보물 획득 · <b>패배</b>: 본진 파괴",
                wrap);
        }

        void DrawLog()
        {
            const int lines = 10;
            var r = new Rect(vw - 340, 46, 330, lines * 18 + 16);
            Panel(r);
            int start = Mathf.Max(0, GM.Log.Count - lines);
            for (int i = start; i < GM.Log.Count; i++)
            {
                float a = 0.45f + 0.55f * (i - start + 1) / Mathf.Max(1, GM.Log.Count - start);
                var old = small.normal.textColor;
                small.normal.textColor = new Color(1, 1, 1, a);
                GUI.Label(new Rect(r.x + 10, r.y + 8 + (i - start) * 18, r.width - 20, 18), GM.Log[i], small);
                small.normal.textColor = old;
            }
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

        void DrawHand()
        {
            SyncHandVis();
            int n = GM.Hand.Count;
            float y = HandY;
            float now = Time.time;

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
        void DrawCardFace(Rect r, CardDef c, int index, bool sel, bool hover, bool usable, bool afford)
        {
            var tc = CardColor(c.Type);
            Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4),
                sel ? Gold : c.Unique ? new Color(0.95f, 0.75f, 0.25f) : hover ? new Color(0.6f, 0.6f, 0.7f) : new Color(0.12f, 0.12f, 0.15f));
            Fill(r, usable ? new Color(0.12f, 0.11f, 0.15f) : new Color(0.09f, 0.09f, 0.1f));
            var head = tc * (usable ? 0.9f : 0.45f);
            head.a = 1f;
            Fill(new Rect(r.x, r.y, r.width, 40), head);

            // 비용 (금화)
            var coin = new Rect(r.x + 5, r.y + 5, 26, 26);
            Fill(coin, afford ? Gold : new Color(0.5f, 0.4f, 0.2f));
            Shadow(coin, c.Cost.ToString(), labelC, new Color(0.2f, 0.12f, 0f));

            Shadow(new Rect(r.x + 36, r.y + 2, r.width - 40, 22), (c.Unique ? "★" : "") + c.Name, title, Color.white);
            GUI.Label(new Rect(r.x + 37, r.y + 21, r.width - 40, 16), $"<color=#dddddd>{CardTypeName(c.Type)}</color>", tiny);

            GUI.Label(new Rect(r.x + 8, r.y + 46, r.width - 16, r.height - 70), $"<color=#cccccc>{Database.CardDesc(c)}</color>", wrap);
            if (index >= 0) GUI.Label(new Rect(r.x + r.width - 22, r.y + r.height - 20, 18, 16), $"<color=#888888>{index + 1}</color>", tiny);
            if (!afford) Shadow(new Rect(r.x, r.y + r.height - 22, r.width - 20, 18), "골드 부족", tinyC, new Color(1f, 0.6f, 0.4f));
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

        void DrawEndTurn()
        {
            var r = new Rect(vw - 170, vh - 74, 158, 58);
            if (Button(r, GM.Phase == GamePhase.Enemy ? "적 행동 중..." : "턴 종료  [Enter]", new Color(0.6f, 0.25f, 0.2f), GM.CanControl))
                GM.RequestEndTurn();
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
            else if (GM.SelectedAbilityDef != null) text = $"{GM.SelectedAbilityDef.Name} (AP {GM.SelectedAbilityDef.ApCost}): 대상을 클릭";
            if (text == null) return;

            var size = labelC.CalcSize(new GUIContent(text));
            var r = new Rect(vw / 2f - size.x / 2f - 20, 46, size.x + 40, 30);
            Fill(r, new Color(0.35f, 0.22f, 0.08f, 0.92f));
            Shadow(r, text + "   <color=#bbbbbb>(우클릭 취소)</color>", labelC, Color.white);
        }

        // ── 주사위 (화면 중앙) ─────────────────────────────
        void DrawDice()
        {
            float now = Time.time;
            if (!GM.DiceRolling && now > GM.DiceShowUntil) return;

            bool enemy = GM.DiceIsEnemy;
            float size = enemy ? 100f : 140f;
            var center = new Vector2(vw / 2f, vh * 0.42f);
            float rollT = Mathf.Clamp01((now - GM.DiceStartTime) / Mathf.Max(0.01f, GM.DiceRollDuration));
            float alpha = GM.DiceRolling ? 1f : Mathf.Clamp01((GM.DiceShowUntil - now) / 0.3f);

            var oldMatrix = GUI.matrix;
            var oldColor = GUI.color;
            GUI.color = new Color(1, 1, 1, alpha);
            if (!enemy) Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.28f));

            int count = GM.DiceCount;
            if (count > 2) size *= Mathf.Max(0.55f, 2.4f / count);
            var tex = UiTex.Die(enemy ? new Color(0.85f, 0.22f, 0.2f) : new Color(0.3f, 0.55f, 1f), GM.DiceSides);
            var anchor = UiTex.DieAnchor(GM.DiceSides);
            diceNum.fontSize = Mathf.RoundToInt(size * 0.3f);

            // 주사위들: 양옆에서 굴러 들어와 가운데 나란히 멈춘다
            for (int d = 0; d < count; d++)
            {
                float off = d - (count - 1) / 2f;
                float side = off < 0 ? -1f : 1f;
                var home = center + new Vector2(count == 1 ? 0f : off * size * 1.15f, 0f);
                Vector2 pos = home;
                float angle = 0f, s = 1f;

                if (GM.DiceRolling)
                {
                    float tt = Mathf.Clamp01(rollT * (1f + d * 0.08f));
                    float ease = 1f - (1f - tt) * (1f - tt);
                    pos.x = Mathf.Lerp(home.x + side * 360f, home.x, ease);
                    pos.y = home.y - Mathf.Abs(Mathf.Sin(tt * Mathf.PI * (3f + d))) * 140f * (1f - tt);
                    angle = -side * (1f - tt) * (1f - tt) * 1080f;
                    angle = Mathf.Round(angle / 30f) * 30f;   // 픽셀 느낌: 30도 단위로 끊어서 회전
                    s = Mathf.Lerp(0.55f, 1f, ease);
                }
                else
                {
                    float land = Mathf.Max(0f, now - GM.DiceLandTime - d * 0.06f);
                    s = 1f + 0.3f * Mathf.Exp(-land * 7f) * Mathf.Cos(land * 24f);
                }

                float sh = size * s;
                Fill(new Rect(pos.x - sh * 0.4f, center.y + size * 0.42f, sh * 0.8f, 9f), new Color(0, 0, 0, 0.35f));

                GUI.matrix = oldMatrix;
                GUIUtility.RotateAroundPivot(angle, pos * scale);
                var die = new Rect(pos.x - sh / 2f, pos.y - sh / 2f, sh, sh);
                UiTex.Tex(die, tex, Color.white);

                int face = GM.DiceFaces[d];
                bool max = face == GM.DiceSides && !GM.DiceRolling;
                var numCol = max ? new Color(0.85f, 0.45f, 0.05f) : face == 1 ? new Color(0.75f, 0.12f, 0.1f) : new Color(0.12f, 0.1f, 0.1f);
                var nr = new Rect(die.x + anchor.x * sh - sh * 0.3f, die.y + anchor.y * sh - sh * 0.22f, sh * 0.6f, sh * 0.44f);
                var old = diceNum.normal.textColor;
                diceNum.normal.textColor = numCol;
                GUI.Label(nr, face.ToString(), diceNum);
                diceNum.normal.textColor = old;
            }
            GUI.matrix = oldMatrix;

            var textRect = new Rect(center.x - 260, center.y + size * 0.55f + 10, 520, 44);
            if (GM.DiceRolling)
                Shadow(textRect, $"{GM.DiceOwner} 주사위 {GM.DiceCount}d{GM.DiceSides}...", labelC, new Color(1, 1, 1, 0.9f));
            else
            {
                string bonus = GM.DiceBonus > 0 ? $" <size=20>(+{GM.DiceBonus})</size>" : "";
                var col = enemy ? new Color(1f, 0.6f, 0.55f) : Gold;
                string cap = GM.DiceRaw > GM.DiceValue ? $" <size=18>(최대 {GM.DiceCap})</size>" : "";
                Shadow(textRect, $"{GM.DiceOwner}  <size=24>{string.Join(" + ", GM.DiceFaces)} =</size> AP {GM.DiceValue}{cap}{bonus}", bigC, col);
            }
            GUI.color = oldColor;
        }

        void DrawTooltip()
        {
            if (string.IsNullOrEmpty(GM.HoverInfo) || GM.Phase == GamePhase.Victory || GM.Phase == GamePhase.Defeat) return;
            var mp = Event.current.mousePosition;
            var size = small.CalcSize(new GUIContent(GM.HoverInfo));
            var r = new Rect(mp.x + 18, mp.y + 14, size.x + 18, size.y + 10);
            if (r.xMax > vw) r.x = mp.x - r.width - 8;
            if (r.yMax > vh) r.y = mp.y - r.height - 8;
            Fill(r, new Color(0, 0, 0, 0.85f));
            GUI.Label(new Rect(r.x + 9, r.y + 5, size.x + 4, size.y), GM.HoverInfo, small);
        }

        void DrawGameOver()
        {
            if (GM.Phase != GamePhase.Victory && GM.Phase != GamePhase.Defeat) return;
            bool win = GM.Phase == GamePhase.Victory;
            Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.6f));
            Block(new Rect(0, 0, vw, vh));

            var r = new Rect(vw / 2f - 230, vh / 2f - 130, 460, 260);
            Fill(r, new Color(0.08f, 0.07f, 0.1f, 0.97f));
            Fill(new Rect(r.x, r.y, r.width, 4), win ? Gold : new Color(0.7f, 0.2f, 0.2f));
            Shadow(new Rect(r.x, r.y + 30, r.width, 60), win ? "던전 클리어!" : "패배", bigC, win ? Gold : new Color(0.9f, 0.4f, 0.35f));
            GUI.Label(new Rect(r.x, r.y + 100, r.width, 50),
                win ? $"{GM.Turn}턴 만에 오크 족장을 쓰러뜨리고 보물을 손에 넣었습니다." : "본진 제단이 파괴되었습니다.", labelC);
            if (Button(new Rect(r.x + 130, r.y + 170, 200, 50), "새 던전  [R]", new Color(0.25f, 0.45f, 0.8f)))
                GM.NewGame();
        }
    }
}
