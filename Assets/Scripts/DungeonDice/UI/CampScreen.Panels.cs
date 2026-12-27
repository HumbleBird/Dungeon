using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 캠프 화면 그리기: 왼쪽 메뉴, 지도자 카드, 난이도와 출정, 오른쪽 판(건설 · 지도자 · 덱 · 아이템 · 유물).
    /// </summary>
    public partial class CampScreen
    {
        string pickedBuild = "campfire";   // 건설 판에서 고른 건물

        static readonly Dictionary<string, string> BuildIcons = new Dictionary<string, string>
        {
            ["campfire"] = "fire", ["treasury"] = "g_coin_l", ["training"] = "g_sword_l", ["warroom"] = "g_cards_l", ["barracks"] = "g_crown_l",
            ["herbalist"] = "i_elixir", ["shrine"] = "i_shrine", ["depot"] = "i_crate", ["relic_vault"] = "i_charm", ["watchpost"] = "g_eye_l",
        };

        static string TypeName(CardType t) => t == CardType.Unit ? "유닛" : t == CardType.Building ? "건물" : "스킬";

        static bool Over(Rect r) => GUI.enabled && r.Contains(Event.current.mousePosition);

        // ── 왼쪽: 제목과 메뉴 ─────────────────────────────
        void DrawNav()
        {
            var d = Meta.Data;
            var old = big.alignment;
            big.alignment = TextAnchor.MiddleLeft;
            int bs = big.fontSize;
            big.fontSize = 62;
            UiTex.Shadow(new Rect(70, 52, 360, 84), "캠프", big, UiTex.TextHi, 2.5f);
            big.fontSize = bs;
            big.alignment = old;
            UiTex.Shadow(new Rect(75, 138, 400, 26), $"{d.runs + 1}번째 출정을 준비합니다", small, UiTex.Muted);

            int built = 0;
            foreach (var b in CampDefs.Buildings) if (Meta.Level(b.Id) > 0) built++;
            var l = CampDefs.Leader(d.leader);
            int items = 0;
            foreach (var it in ItemDb.List) if (Meta.ItemWeightStep(it.Id) > 0) items++;
            (Tab, string, string, string)[] rows =
            {
                (Tab.Build, "건설", "g_hammer_l", $"{built} / {CampDefs.Buildings.Count}"),
                (Tab.Leader, "지도자", "g_crown_l", l != null ? l.Name : ""),
                (Tab.Deck, "덱", "g_cards_l", $"{Meta.DeckOf(d.leader).Count}장"),
                (Tab.Items, "아이템", "g_bag_l", $"{items}가지"),
                (Tab.Relics, "유물", "g_gem_l", $"{d.relics.Count}개"),
            };
            for (int i = 0; i < rows.Length; i++)
            {
                var (t, name, icon, note) = rows[i];
                var r = new Rect(NavX, 205 + i * 68, NavW, 56);
                bool on = tab == t, hover = Over(r);
                if (on) UiTex.ButtonFace(r, true, hover);
                else
                {
                    if (hover) UiSkin.FadeH(r, new Color(0.72f, 0.36f, 0.12f, 0.3f));
                    Fill(new Rect(r.x + 15, r.yMax + 5, r.width - 33, 1.25f), new Color(0.42f, 0.35f, 0.26f, 0.35f));
                }
                UiSkin.Icon(new Vector2(r.x + 36, r.center.y), icon, on || hover ? 1f : 0.8f);
                UiTex.Shadow(new Rect(r.x + 68, r.y, 170, r.height), name, nav, on ? UiSkin.OnAmber : hover ? UiTex.TextHi : UiTex.TextCol);
                UiTex.Shadow(new Rect(r.x, r.y, r.width - 20, r.height), note, smallR, on ? UiTex.TextHi : UiTex.Muted);
                Block(r);
                if (LocGUI.Button(r, GUIContent.none, GUIStyle.none)) { tab = on ? Tab.None : t; AudioManager.Sfx(Sounds.Click, 0.5f); }
            }

            // 작은 글씨 메뉴
            float x = 78, y = 558;
            void Link(string s, CampMenuPage p)
            {
                float w = small.CalcSize(new GUIContent(Loc.T(s))).x + 26;
                var r = new Rect(x, y, w, 30);
                UiTex.Shadow(r, s, small, Over(r) ? UiTex.Yellow : UiTex.Muted);
                Block(r);
                if (LocGUI.Button(r, GUIContent.none, GUIStyle.none))
                {
                    menuOpen = true; menuPage = p;
                    if (p == CampMenuPage.Keys) keyScreen.Open();
                    AudioManager.Sfx(Sounds.Click, 0.5f);
                }
                x += w;
            }
            Link("업적", CampMenuPage.Achievements); Link("조작키", CampMenuPage.Keys); Link("설정", CampMenuPage.Settings); Link("타이틀", CampMenuPage.ConfirmTitle);

            if (tab == Tab.None) return;
            // 판이 열려 있을 때의 출정 단추
            var go = new Rect(NavX, vh - 118, NavW, 68);
            SortieButton(go);
            UiTex.Shadow(new Rect(go.x + 4, go.y - 34, go.width - 8, 26), $"난이도  <color=#ffb855>{Meta.DifficultyNames[d.difficulty]}</color> · {NextDungeon()}", small, UiTex.Muted);
        }

        static string NextDungeon() => $"다음 던전 {Mathf.Max(1, Meta.Data.nextFloors)}개 층";

        void SortieButton(Rect r)
        {
            var problem = CampDefs.DeckProblem(Meta.DeckOf(Meta.Data.leader));
            bool hover = Over(r);
            float g = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2f);
            if (problem == null) UiSkin.Glow(new Rect(r.x - 50, r.y - 40, r.width + 100, r.height + 80), new Color(0.75f, 0.28f, 0.08f, 0.14f + 0.1f * g));
            UiTex.ButtonFace(r, problem == null, hover);
            UiTex.Shadow(r, "출정", big, problem == null ? UiSkin.OnAmber : UiTex.Muted, 2f);
            Block(r);
            if (hover)
            {
                var l = CampDefs.Leader(Meta.Data.leader);
                tip = problem == null ? $"{l?.Title} {l?.Name}의 덱({Meta.DeckOf(Meta.Data.leader).Count}장)으로 새 던전에 들어갑니다. [Space]" : $"<color=#ff9a7a>{problem}</color>";
            }
            if (LocGUI.Button(r, GUIContent.none, GUIStyle.none)) Sortie();
        }

        // ── 오른쪽 위: 자원 ───────────────────────────────
        void DrawResources()
        {
            if (!Meta.ResourcesEnabled) return;
            float x = vw - 44;
            void One(string icon, int n)
            {
                float w = label.CalcSize(new GUIContent($"{n}")).x;
                UiTex.Shadow(new Rect(x - w - 4, 34, w + 6, 30), $"{n}", label, UiTex.TextHi);
                x -= w + 12;
                float iw = UiSkin.Tex(icon) != null ? UiSkin.Tex(icon).width * UiSkin.Px : 20f;
                UiSkin.IconAt(x - iw, 47, icon);
                x -= iw + 24;
            }
            One("g_gem_l", Meta.Data.crystal); One("g_stone_l", Meta.Data.stone); One("g_wood_l", Meta.Data.wood);
            if (Over(new Rect(x, 30, vw - x, 36))) tip = "목재 · 석재 · 마정석 — 던전에서 모아 건물을 짓고 강화합니다.";
        }

        // ── 닫힌 화면: 지도자 카드 · 난이도 · 출정 ────────
        void DrawLeaderCard()
        {
            var l = CampDefs.Leader(Meta.Data.leader);
            if (l == null) return;
            var r = new Rect(54, vh - 200, 394, 144);
            UiTex.PanelFace(r);
            Block(r);
            LeaderFace(new Rect(r.x + 20, r.y + 19, 98, 106), l, 1f);
            UiTex.Shadow(new Rect(r.x + 138, r.y + 14, 240, 22), l.Title, small, UiTex.Yellow);
            UiTex.Shadow(new Rect(r.x + 138, r.y + 36, 240, 34), l.Name, title, UiTex.TextHi);
            LocGUI.Fit(new Rect(r.x + 138, r.y + 74, 242, 58), $"{l.Passive}\n<color=#94887c>덱 {Meta.DeckOf(l.Id).Count}장으로 시작</color>", wrap, 11);
            if (LocGUI.Button(r, GUIContent.none, GUIStyle.none)) { tab = Tab.Leader; AudioManager.Sfx(Sounds.Click, 0.5f); }
        }

        void LeaderFace(Rect r, LeaderDef l, float light)
        {
            Fill(r, new Color(0.045f, 0.04f, 0.036f, 1f));
            var tex = Database.Cards.TryGetValue(l.PortraitCard, out var pc) ? CardPortraits.Get(pc) : null;
            UiSkin.DrawArt(r, tex, tex != null && tex.width <= 64 ? 1f : 1.22f, 0.06f, 1.1f, new Color(light, light, light, 1f));
            UiSkin.Draw(r, UiSkin.Plate.Port);
        }

        void DrawSortieBox()
        {
            var d = Meta.Data;
            var r = new Rect(vw - 440, vh - 322, 386, 156);
            UiTex.PanelFace(r);
            Block(r);
            UiTex.Shadow(new Rect(r.x + 22, r.y + 14, 160, 30), "난이도", nameL, UiTex.TextHi);
            LocGUI.Label(new Rect(r.x, r.y + 18, r.width - 22, 24), $"<color=#94887c>출정 {d.runs}회 · 클리어 {d.wins}회</color>", smallR);
            string[] notes = { "적 체력 -30%", "기본", "유지비" };
            float bw = (r.width - 44 - 16) / 3f;
            for (int i = 0; i < 3; i++)
            {
                var b = new Rect(r.x + 22 + i * (bw + 8), r.y + 56, bw, 76);
                bool open = Meta.DifficultyUnlocked(i), on = d.difficulty == i, hover = Over(b);
                UiTex.ButtonFace(b, on, hover, open || on);
                UiTex.Shadow(new Rect(b.x, b.y + 10, b.width, 32), Meta.DifficultyNames[i], btn, on ? UiSkin.OnAmber : open ? UiTex.TextCol : UiTex.Muted);
                var tc = tinyC.normal.textColor;
                tinyC.normal.textColor = on ? UiTex.TextHi : UiTex.Muted;
                LocGUI.Fit(new Rect(b.x + 6, b.y + 42, b.width - 12, 22), open ? notes[i] : "잠김", tinyC, 9);
                tinyC.normal.textColor = tc;
                if (hover) tip = i == 0 ? "<b>쉬움</b>: 적 체력 -30% · 공격력 -1" : i == 1 ? "<b>보통</b>: 유지비 없음"
                    : "<b>어려움</b>: 다운잼 유지비 — 유닛·건물이 매 턴 다운잼을 먹고, 못 먹으면 5턴 뒤부터 굶주려 약해집니다." + (open ? "" : "\n<color=#ff9a7a>[잠김] 어려움: 보통 난이도를 한 번 클리어하면 열립니다.</color>");
                if (!LocGUI.Button(b, GUIContent.none, GUIStyle.none) || on) continue;
                if (!open) { Toast("어려움은 잠겨 있습니다 — 먼저 보통 난이도로 던전을 클리어하세요."); continue; }
                d.difficulty = i;
                Meta.Save();
                AudioManager.Sfx(Sounds.Click, 0.5f);
                Toast(i == 0 ? "난이도 쉬움: 적의 체력 -30%, 공격력 -1." : i == 1 ? "난이도 보통: 유지비 없이 진행합니다." : "난이도 어려움: 유닛과 건물이 매 턴 다운잼(유지비)을 먹습니다.");
            }
            var nr = new Rect(r.x, r.y - 34, r.width, 28);
            UiTex.Shadow(nr, NextDungeon(), smallR, UiTex.TextCol);
            if (Over(nr)) tip = d.nextFloors > 1
                    ? $"다음 던전은 <b>{d.nextFloors}층</b>짜리 던전입니다 (매 판 1~5층 무작위).\n층 하나가 작은 대신 계단으로 오르내립니다. 야영지와 보스는 무작위 층(같은 층일 수도).\n야영지 층에서 멀수록 적이 강하고, 뚫린 층으로 뛰어내리거나 큰 범위 스킬이 위아래 층에 닿습니다."
                    : "다음 던전은 <b>1층</b>짜리 던전입니다 (넓은 한 층).";
            SortieButton(new Rect(r.x, vh - 142, r.width, 88));
        }

        // ── 오른쪽 판 ─────────────────────────────────────
        void DrawPanel()
        {
            float w = Mathf.Min(775f, vw - NavX - NavW - 60f);
            var r = new Rect(vw - 50 - w, 77, w, vh - 77 - 46);
            UiTex.PanelFace(r);
            Block(r);
            string head = tab switch { Tab.Build => "건설", Tab.Leader => "지도자", Tab.Deck => "덱", Tab.Items => "아이템", _ => "유물" };
            UiTex.Shadow(new Rect(r.x + 36, r.y + 18, 200, 44), head, title, UiTex.TextHi);
            var x = new Rect(r.xMax - 62, r.y + 22, 36, 36);
            UiTex.Shadow(x, "×", big, Over(x) ? UiTex.TextHi : UiTex.Muted);
            if (LocGUI.Button(x, GUIContent.none, GUIStyle.none)) { tab = Tab.None; AudioManager.Sfx(Sounds.Click, 0.5f); return; }
            var note = new Rect(r.x + 180, r.y + 14, r.width - 254, 52);
            var body = new Rect(r.x + 30, r.y + 76, r.width - 60, r.height - 100);
            switch (tab)
            {
                case Tab.Build: DrawBuildTab(note, body); break;
                case Tab.Leader: DrawLeaderTab(note, body); break;
                case Tab.Deck: DrawDeckTab(note, body); break;
                case Tab.Items: DrawItemTab(note, body); break;
                default: DrawRelicTab(note, body); break;
            }
        }

        GUIStyle noteR;
        void Note(Rect r, string s)
        {
            noteR ??= new GUIStyle(tiny) { alignment = TextAnchor.MiddleRight, wordWrap = true };
            noteR.font = tiny.font;
            noteR.normal.textColor = UiTex.Muted;
            LocGUI.Fit(r, s, noteR, 10);
        }

        static void Pips(float right, float y, int on, int max)
        {
            var g = UiSkin.Tex("gem");
            for (int k = 0; k < max; k++)
            {
                var c = new Vector2(right - (max - 1 - k) * 19f - 8f, y);
                UiSkin.Icon(c, g, new Color(0.42f, 0.35f, 0.26f, 0.7f));
                if (k < on) UiSkin.Icon(c, g, new Color(0.9f, 0.48f, 0.18f, 1f));
                else Fill(new Rect(c.x - 3f, c.y - 3f, 6f, 6f), new Color(0.05f, 0.04f, 0.035f, 1f));
            }
        }

        /// <summary>비용: 자원 그림 + 숫자. 모자라면 붉은 숫자.</summary>
        void CostRow(float x, float y, Cost c)
        {
            if (!Meta.ResourcesEnabled || c.Wood <= 0 && c.Stone <= 0 && c.Crystal <= 0) { UiTex.Shadow(new Rect(x, y - 13, 100, 26), "무료", small, UiTex.TextCol); return; }
            void One(string icon, int need, int have)
            {
                if (need <= 0) return;
                x += UiSkin.IconAt(x, y, icon) + 8;
                UiTex.Shadow(new Rect(x, y - 13, 60, 26), $"{need}", small, have >= need ? UiTex.TextHi : UiTex.Crimson);
                x += 46;
            }
            One("g_wood_l", c.Wood, Meta.Data.wood); One("g_stone_l", c.Stone, Meta.Data.stone); One("g_gem_l", c.Crystal, Meta.Data.crystal);
        }

        void DrawBuildTab(Rect note, Rect r)
        {
            Note(note, "다른 건물은 모닥불 레벨까지만 강화할 수 있습니다");
            var list = CampDefs.Buildings;
            const float gapX = 14f, gapY = 10f, footH = 158f;
            int rows = (list.Count + 1) / 2;
            float cw = (r.width - gapX) / 2f, ch = Mathf.Min(88f, (r.height - footH - (rows - 1) * gapY) / rows);
            for (int i = 0; i < list.Count; i++)
            {
                var def = list[i];
                int lv = Meta.Level(def.Id);
                var c = new Rect(r.x + i % 2 * (cw + gapX), r.y + i / 2 * (ch + gapY), cw, ch);
                bool on = pickedBuild == def.Id, hover = Over(c);
                Row(c, on || hover);
                if (on) UiSkin.FadeH(new Rect(c.x + 4, c.y + 4, c.width - 8, c.height - 8), new Color(0.7f, 0.42f, 0.14f, 0.28f));
                float dim = lv > 0 ? 1f : 0.45f;
                var ic = new Vector2(c.x + 46, c.center.y);
                if (def.Id == "campfire") UiTex.Tex(new Rect(ic.x - 24, ic.y - 34, 48, 66), UiSkin.Tex("fire"), Color.white);
                else UiSkin.Icon(ic, UiSkin.Tex(BuildIcons.TryGetValue(def.Id, out var bi) ? bi : "g_hammer_l"), new Color(dim, dim, dim, 1f));
                UiTex.Shadow(new Rect(c.x + 92, c.y + ch * 0.5f - 34, c.width - 160, 32), def.Name, nameL, lv > 0 ? UiTex.TextHi : UiTex.Muted);
                LocGUI.Fit(new Rect(c.x + 92, c.y + ch * 0.5f, c.width - 104, 30), $"<color=#94887c>{(lv > 0 ? def.LevelDesc[lv] : def.LevelDesc[1])}</color>", tiny, 10);
                Pips(c.xMax - 14, c.y + 24, lv, def.MaxLevel);
                float flash = 1f - (Time.unscaledTime - builtAt) / 1.2f;
                if (builtId == def.Id && flash > 0f) UiSkin.Glow(new Rect(c.x - 40, c.y - 40, c.width + 80, c.height + 80), new Color(1f, 0.7f, 0.3f, 0.6f * flash));
                if (hover) tip = def.Desc + (def.DungeonHelper ? "\n<color=#8fe08f>던전 지원 건물</color>" : "");
                if (LocGUI.Button(c, GUIContent.none, GUIStyle.none)) { pickedBuild = def.Id; AudioManager.Sfx(Sounds.Click, 0.4f); }
            }

            // 아래: 고른 건물
            var pick = list.Find(b => b.Id == pickedBuild) ?? list[0];
            int plv = Meta.Level(pick.Id);
            float y = r.yMax - footH + 14;
            Fill(new Rect(r.x + 4, y, r.width - 8, 1.25f), new Color(0.48f, 0.4f, 0.27f, 0.6f));
            float bx = r.xMax - 230;
            UiTex.Shadow(new Rect(r.x + 8, y + 12, bx - r.x, 36), pick.Name, nav, UiTex.TextHi);
            LocGUI.Fit(new Rect(r.x + 8, y + 48, bx - r.x - 24, 42), $"<color=#94887c>{pick.Desc}</color>", wrap, 11);
            var cost = CampDefs.NextCost(pick, plv);
            bool max = plv >= pick.MaxLevel || plv > 0 && !cost.HasValue;
            if (plv == 0) cost = pick.Costs[0];
            if (max) { UiTex.Shadow(new Rect(r.x + 8, y + 94, 300, 26), "최대 레벨입니다", small, UiTex.Yellow); return; }
            LocGUI.Fit(new Rect(r.x + 8, y + 90, bx - r.x - 24, 24), $"<color=#ffb855>Lv {plv + 1}</color>  {pick.LevelDesc[plv + 1]}", small, 11);
            CostRow(r.x + 8, y + 130, cost.Value);
            bool capped = plv > 0 && plv >= CampDefs.LevelCap(pick);
            if (Primary(new Rect(bx, y + 40, 222, 60), plv == 0 ? "건설" : "강화", !capped && Meta.CanAfford(cost.Value), nav2())) { if (plv == 0) Build(pick); else Upgrade(pick); }
            string why = capped ? $"모닥불 Lv{plv + 1} 필요" : !Meta.CanAfford(cost.Value) ? "자원이 부족합니다" : null;
            if (why != null) LocGUI.Label(new Rect(bx, y + 106, 222, 24), $"<color=#ff9a7a>{why}</color>", tinyC);
        }

        GUIStyle navC;
        GUIStyle nav2() { navC ??= new GUIStyle(nav) { alignment = TextAnchor.MiddleCenter }; navC.font = nav.font; return navC; }

        Vector2 leaderScroll;
        void DrawLeaderTab(Rect note, Rect r)
        {
            Note(note, "지도자마다 고유 효과와 덱이 다릅니다. 지휘 막사를 지어 새 지도자를 맞이하세요.");
            const float gap = 12f;
            int n = CampDefs.Leaders.Count;
            float h = Mathf.Max(142f, Mathf.Min(156f, (r.height - (n - 1) * gap) / n));
            leaderScroll = GUI.BeginScrollView(r, leaderScroll, new Rect(0, 0, r.width - 18, n * (h + gap) - gap));
            float w = n * (h + gap) - gap > r.height ? r.width - 20 : r.width;
            for (int i = 0; i < n; i++)
            {
                var l = CampDefs.Leaders[i];
                bool unlocked = CampDefs.LeaderUnlocked(l), cur = Meta.Data.leader == l.Id;
                var row = new Rect(0, i * (h + gap), w, h);
                Row(row, cur, !unlocked);
                LeaderFace(new Rect(row.x + 16, row.y + 16, h - 40, h - 32), l, unlocked ? 1f : 0.25f);
                float tx = row.x + h - 6, tw = row.xMax - tx - 20;
                UiTex.Shadow(new Rect(tx, row.y + 12, tw, 32), l.Name, nav, unlocked ? UiTex.TextHi : UiTex.Muted);
                float nw = nav.CalcSize(new GUIContent(Loc.T(l.Name))).x;
                UiTex.Shadow(new Rect(tx + nw + 14, row.y + 16, 240, 26), l.Title, small, UiSkin.Aged(l.Color));
                LocGUI.Fit(new Rect(tx, row.y + 46, tw - 170, 40), l.Passive, wrap, 11);
                var units = new List<string>();
                foreach (var id in l.Pool) if (Database.Cards.TryGetValue(id, out var c) && c.Type == CardType.Unit) units.Add(c.Name);
                LocGUI.Fit(new Rect(tx, row.y + 90, tw - 170, h - 100), $"<color=#94887c>유닛: {string.Join(", ", units)}</color>", wrap, 10);
                var b = new Rect(row.xMax - 176, row.center.y - 22, 156, 44);
                if (!unlocked) LocGUI.Label(b, $"<color=#ff9a7a>지휘 막사 Lv{l.UnlockLevel} 필요</color>", tinyC);
                else if (cur) UiTex.Shadow(b, "출정할 지도자", smallC, UiTex.Yellow);
                else if (Button(b, "선택", default))
                {
                    Meta.Data.leader = l.Id;
                    Meta.DeckOf(l.Id);
                    Meta.Save();
                    AudioManager.Sfx(Sounds.Click, 0.6f);
                    Toast($"{l.Title} {l.Name}이(가) 출정을 준비합니다.");
                }
            }
            GUI.EndScrollView();
        }

        void DrawDeckTab(Rect note, Rect r)
        {
            var l = CampDefs.Leader(Meta.Data.leader);
            if (l == null) return;
            var deck = Meta.DeckOf(l.Id);
            int value = CampDefs.DeckValue(deck);
            string problem = CampDefs.DeckProblem(deck);
            Note(note, $"<color={(problem == null ? "#a9b566" : "#e0503c")}>{problem ?? "출정 가능"}</color>\n카드 {deck.Count}/{CampDefs.MaxCards}장 · 가치 {value} ({CampDefs.MinValue}~{CampDefs.MaxValue})");
            if (Over(note))
            {
                int luck = Meta.Level("training");
                var gp = new List<string>();
                for (int g = 0; g < Grades.Count; g++) gp.Add($"{Grades.Tag(g)} {Grades.ChancePct(g, luck)}%");
                tip = $"{l.Title} {l.Name}의 덱\n카드 {CampDefs.MinCards}~{CampDefs.MaxCards}장 · 가치 {CampDefs.MinValue}~{CampDefs.MaxValue} (지금 {value})\n유닛 등급 확률: {string.Join(" · ", gp)}";
            }

            // 지도자가 쓸 수 있는 카드 전부: 그림 · 이름 · 장수
            var pool = l.Pool;
            int cols = r.width >= 600f ? 2 : 1;
            const float gap = 10f, ch = 82f, footH = 56f;
            float cw = (r.width - 18 - (cols - 1) * gap) / cols;
            var area = new Rect(r.x, r.y, r.width, r.height - footH);
            int rows = (pool.Length + cols - 1) / cols;
            deckScroll = GUI.BeginScrollView(area, deckScroll, new Rect(0, 0, r.width - 18, rows * (ch + gap)));
            for (int i = 0; i < pool.Length; i++)
            {
                if (!Database.Cards.TryGetValue(pool[i], out var c)) continue;
                int count = 0;
                foreach (var id in deck) if (id == c.Id) count++;
                var row = new Rect(i % cols * (cw + gap), i / cols * (ch + gap), cw, ch);
                bool hover = Over(row);
                Row(row, hover, count == 0);
                var art = new Rect(row.x + 12, row.y + 11, 80, 60);
                Fill(art, new Color(0.045f, 0.04f, 0.036f, 1f));
                float lit = count > 0 || hover ? 1f : 0.5f;
                var tex = CardPortraits.Get(c);
                UiSkin.DrawArt(art, tex, 1f, c.Type == CardType.Unit ? 0.15f : 0.5f, c.Type == CardType.Unit ? 1.15f : 2.2f, new Color(lit, lit, lit, 1f));
                UiSkin.Draw(art, UiSkin.Plate.Bar);
                float tx = art.xMax + 14;
                var old = nameL.normal.textColor;
                nameL.normal.textColor = count > 0 ? UiTex.TextHi : UiTex.Muted;
                LocGUI.Fit(new Rect(tx, row.y + 12, row.xMax - 118 - tx, 30), c.Name, nameL, 12);
                nameL.normal.textColor = old;
                string req = c.RequiresTag != null ? $" · <color=#ffcc66>{(c.RequiresTag == "hall" ? "전당" : "마법탑")} 필요</color>" : "";
                LocGUI.Fit(new Rect(tx, row.y + 42, row.xMax - 118 - tx, 24), $"<color=#94887c>{TypeName(c.Type)} · 가치 {c.Value}{req}</color>", tiny, 9);
                if (hover) tip = $"<b>{c.Name}</b>\n{Database.CardDesc(c)}";

                var minus = new Rect(row.xMax - 112, row.center.y - 16, 32, 32);
                var plus = new Rect(row.xMax - 44, row.center.y - 16, 32, 32);
                UiTex.Shadow(new Rect(minus.xMax, minus.y, plus.x - minus.xMax, 32), $"{count}", btn, count > 0 ? UiTex.Yellow : UiTex.Line);
                if (Button(minus, "−", default, count > 0, labelC))
                {
                    deck.Remove(c.Id);
                    Meta.Save();
                    AudioManager.Sfx(Sounds.Click, 0.4f);
                }
                bool canAdd = count < CampDefs.MaxCopies && deck.Count < CampDefs.MaxCards && value + c.Value <= CampDefs.MaxValue;
                if (Button(plus, "+", default, canAdd, labelC))
                {
                    deck.Add(c.Id);
                    Meta.Save();
                    AudioManager.Sfx(Sounds.CardDraw, 0.5f);
                }
            }
            GUI.EndScrollView();
            if (Button(new Rect(r.xMax - 200, r.yMax - 42, 200, 42), "기본 덱으로", default))
            {
                Meta.ResetDeck(l.Id);
                Meta.Save();
                Toast("기본 덱으로 되돌렸습니다.");
            }
            LocGUI.Fit(new Rect(r.x + 6, r.yMax - 42, r.width - 220, 42), "<color=#94887c>− / + 로 장수를 바꿉니다. 카드에 마우스를 올리면 설명이 나옵니다.</color>", tiny, 10);
        }

        Vector2 itemScroll;

        static string ItemIcon(ItemDef it) => it.Category switch
        {
            WeaponCat.Bow => "i_bow", WeaponCat.Staff => "i_staff", WeaponCat.Shield => "i_shield", WeaponCat.Axe => "i_axe", WeaponCat.Blunt => "i_mace",
            WeaponCat.Dagger => "i_dagger", WeaponCat.Blade => "i_sword", WeaponCat.Greatsword => "i_sword", _ => it.Torch ? "i_torch" : it.NeedsBow ? "i_arrow" : it.Potion ? "i_potion" : "i_crate",
        };

        /// <summary>아이템 판: 아이템 카드 확률과 아이템마다 나오는 정도(가중치)를 정한다. 유닛·스킬·건물 카드와 따로 적용.</summary>
        void DrawItemTab(Rect note, Rect r)
        {
            Note(note, "카드를 얻을 때 이 확률로 아이템 카드가 대신 나옵니다. 아이템마다 나오는 정도를 고르세요 (0 = 안 나옴).");
            int share = Meta.ItemShare;
            var head = new Rect(r.x, r.y, r.width, 50);
            Row(head, false);
            UiTex.Shadow(new Rect(head.x + 20, head.y, 300, head.height), $"아이템 카드 확률  <color=#ffb855>{share}%</color>", nameL, UiTex.TextHi);
            if (Button(new Rect(head.xMax - 96, head.y + 8, 36, 34), "−", default, share > 0, labelC)) { Meta.ItemShare = share - 2; Meta.Save(); }
            if (Button(new Rect(head.xMax - 50, head.y + 8, 36, 34), "+", default, share < 50, labelC)) { Meta.ItemShare = share + 2; Meta.Save(); }
            float total = 0f;
            foreach (var it in ItemDb.List) total += Meta.ItemWeight(it.Id) * it.Weight;
            const float rowH = 66f, gap = 8f;
            var area = new Rect(r.x, r.y + 62, r.width, r.height - 62);
            itemScroll = GUI.BeginScrollView(area, itemScroll, new Rect(0, 0, r.width - 18, ItemDb.List.Count * (rowH + gap)));
            for (int i = 0; i < ItemDb.List.Count; i++)
            {
                var row = new Rect(0, i * (rowH + gap), r.width - 20, rowH);
                if (row.yMax < itemScroll.y - 10 || row.y > itemScroll.y + area.height + 10) continue;
                var it = ItemDb.List[i];
                int step = Meta.ItemWeightStep(it.Id);
                float pct = total > 0f ? Meta.ItemWeight(it.Id) * it.Weight / total * share : 0f;
                bool hover = Over(row);
                Row(row, hover, step == 0);
                float lit = step > 0 ? 1f : 0.4f;
                var pic = new Rect(row.x + 10, row.y + 5, 56, 56);
                var own = GameUI.ItemPic(it, false);
                var art = own == null ? CardPortraits.Drawn(it.Id) ?? (it.Look != null ? CardPortraits.Drawn(it.Look) : null) : null;
                if (own != null || art == null) UiSkin.Icon(pic.center, own != null ? own : UiSkin.Tex(ItemIcon(it)), new Color(lit, lit, lit, 1f));
                else UiSkin.DrawArt(pic, art, 1.12f, 0.5f, 1.5f, new Color(lit, lit, lit, 1f));
                LocGUI.Fit(new Rect(row.x + 78, row.y + 7, row.width - 300, 28), $"{it.Name}  <size=13><color=#94887c>{ItemDb.KindName(it.Kind)}</color></size>", nameL, 12);
                LocGUI.Fit(new Rect(row.x + 78, row.y + 36, row.width - 300, 24), $"<color=#94887c>{it.Desc}</color>", tiny, 9);
                if (hover) tip = ItemDb.FullDesc(it) + $"\n\n카드 1장당 이 아이템이 나올 확률 약 {pct:0.0}%";
                var minus = new Rect(row.xMax - 214, row.center.y - 16, 32, 32);
                var plus = new Rect(row.xMax - 46, row.center.y - 16, 32, 32);
                float cx = (minus.xMax + plus.x) / 2f;
                if (step == 0) LocGUI.Label(new Rect(minus.xMax, row.y, plus.x - minus.xMax, row.height), "<color=#666666>안 나옴</color>", smallC);
                else
                {
                    Pips(cx + 46, row.y + 24, step, 5);
                    LocGUI.Label(new Rect(minus.xMax, row.y + 36, plus.x - minus.xMax, 22), $"<color=#ffb855>{pct:0.0}%</color>", tinyC);
                }
                if (Button(minus, "−", default, step > 0, labelC)) { Meta.SetItemWeight(it.Id, step - 1); Meta.Save(); }
                if (Button(plus, "+", default, step < 5, labelC)) { Meta.SetItemWeight(it.Id, step + 1); Meta.Save(); }
            }
            GUI.EndScrollView();
        }

        Vector2 relicScroll;

        void DrawRelicTab(Rect note, Rect r)
        {
            var d = Meta.Data;
            int slots = Relics.Slots, on = 0;
            foreach (var id in d.relicsOn) if (d.relics.Contains(id)) on++;
            Note(note, slots == 0 ? "<color=#ff9a7a>유물 보관소를 지어야 장착할 수 있습니다 (건설 탭).</color>"
                : $"<b>장착</b> <color=#ffb855>{Mathf.Min(on, slots)}/{slots}</color>  <color=#bbbbbb>— 보관소 레벨을 올리면 칸이 늘어납니다.</color>");
            const float rowH = 74f, gap = 8f, footH = 48f;
            var area = new Rect(r.x, r.y, r.width, r.height - footH);
            relicScroll = GUI.BeginScrollView(area, relicScroll, new Rect(0, 0, r.width - 18, Relics.List.Count * (rowH + gap)));
            for (int i = 0; i < Relics.List.Count; i++)
            {
                var rl = Relics.List[i];
                bool have = d.relics.Contains(rl.Id), equipped = have && d.relicsOn.Contains(rl.Id);
                var row = new Rect(0, i * (rowH + gap), r.width - 20, rowH);
                Row(row, equipped, !have);
                var g = UiSkin.Aged(rl.Color);
                if (have) UiSkin.Glow(new Rect(row.x - 4, row.y - 10, 92, 92), new Color(g.r, g.g, g.b, 0.35f));
                UiSkin.Icon(new Vector2(row.x + 42, row.center.y), "i_charm", have ? 1f : 0.2f);
                UiTex.Shadow(new Rect(row.x + 88, row.y + 9, 300, 30), have ? rl.Name : "???", nameL, have ? Color.Lerp(g, UiTex.TextHi, 0.45f) : UiTex.Line);
                LocGUI.Fit(new Rect(row.x + 88, row.y + 39, row.width - 230, 26), have ? rl.Desc : "<color=#666666>아직 찾지 못한 유물</color>", small, 11);
                if (!have) continue;
                bool can = equipped || (slots > 0 && on < slots);
                if (Button(new Rect(row.xMax - 126, row.center.y - 21, 108, 42), equipped ? "해제" : "장착", default, can))
                {
                    if (equipped) d.relicsOn.Remove(rl.Id); else d.relicsOn.Add(rl.Id);
                    Meta.Save();
                    AudioManager.Sfx(Sounds.Click, 0.4f);
                }
            }
            GUI.EndScrollView();
            LocGUI.Fit(new Rect(r.x + 6, r.yMax - footH + 6, r.width - 12, footH - 6), "<color=#94887c>유물: 보스 · 클리어 확정, 룸 보스 15%, 상자 · 오브젝트 1%. 클리어하면 모두, 포기 · 패배하면 50% 확률로 가져옵니다.</color>", wrap, 10);
        }
    }
}
