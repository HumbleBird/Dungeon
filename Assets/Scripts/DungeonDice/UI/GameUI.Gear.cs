using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 장비 화면 (고른 유닛의 초상을 누르면). 장비 · 덱 · 유물 · 지도 네 쪽.
    /// 장비 쪽: 왼쪽 능력치 · 기술 · 태세, 가운데 유닛 전신, 오른쪽 아이템 카드와 설명.
    /// </summary>
    public partial class GameUI
    {
        bool gearOpen;
        int gearTab, gearItem = -1;
        Vector2 deckScroll;

        /// <summary>장비 화면이 열려 있는가. 고른 유닛이 사라지거나 게임이 끝나면 저절로 닫힌다.</summary>
        public bool GearOpen
        {
            get => gearOpen && GM.Selected != null && !GM.Selected.Dead && GM.Selected.Controllable && !GM.IsOver && GM.WorldSystem.ActiveNpc == null;
            set => gearOpen = value;
        }

        void OpenGear(Unit u)
        {
            gearOpen = true; gearTab = 0; gearItem = GM.ItemSystem.ItemHand.Count > 0 ? 0 : -1;
            armedItem = -1;
            GM.InputController.ClearModes();
            AudioManager.Sfx(Sounds.Click, 0.6f);
        }

        void DrawGear()
        {
            var u = GM.Selected;
            if (Event.current.type == EventType.Repaint) itemSlotsRect = default;
            hoverCardTip = null;
            Fill(new Rect(0, 0, vw, vh), new Color(0.02f, 0.016f, 0.014f, 1f));
            UiSkin.Cover(new Rect(0, 0, vw, vh), UiSkin.Tex("bg_gear"), 0.3f, 1f);
            Block(new Rect(0, 0, vw, vh));
            UiSkin.FadeV(new Rect(0, 0, vw, 130), new Color(0, 0, 0, 0.85f), true);
            if (gearTab != 0) Fill(new Rect(0, 0, vw, vh), new Color(0.02f, 0.015f, 0.012f, 0.6f));

            // 위: 자원 · 쪽 · 닫기
            var c = UiTex.TextCol;
            float x = Res(38, 46, "g_coin_l", $"{GM.Gold}", c);
            if (Meta.ResourcesEnabled)
            {
                x = Res(x, 46, "g_wood_l", $"{GM.RunEventSystem.RunWood}", c);
                x = Res(x, 46, "g_stone_l", $"{GM.RunEventSystem.RunStone}", c);
                Res(x, 46, "g_gem_l", $"{GM.RunEventSystem.RunCrystal}", c);
            }
            string[] tabs = { "장비", "덱", "유물", "지도" };
            for (int i = 0; i < tabs.Length; i++)
            {
                var tr = new Rect(vw / 2f - 236 + i * 118, 24, 118, 40);
                bool on = i == gearTab, hover = tr.Contains(Event.current.mousePosition);
                Shadow(tr, tabs[i], nameC, on ? UiTex.TextHi : hover ? UiTex.TextCol : UiTex.Muted);
                if (on) UiSkin.Rule(tr.x + 24, tr.yMax + 2, tr.width - 48, UiTex.Yellow, true, 1.7f);
                if (LocGUI.Button(tr, GUIContent.none, GUIStyle.none)) { gearTab = i; AudioManager.Sfx(Sounds.Click, 0.4f); }
            }
            var cr = new Rect(vw - 170, 26, 132, 36);
            Shadow(cr, "닫기  Esc", subR, cr.Contains(Event.current.mousePosition) ? UiTex.TextHi : UiTex.Muted);
            if (LocGUI.Button(cr, GUIContent.none, GUIStyle.none)) { gearOpen = false; return; }

            switch (gearTab)
            {
                case 0: DrawGearUnit(u); break;
                case 1: DrawGearDeck(); break;
                case 2: DrawGearRelics(); break;
                default: DrawMapIn(new Rect((vw - 820) / 2f, 110, 820, 726), 34f); break;
            }
            if (GM.ItemSystem.PendingSwap != null) { Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.6f)); DrawSwapChoice(); }
        }

        void DrawGearUnit(Unit u)
        {
            const float top = 100f, bottom = 838f;
            float rw = 432f, lw = 302f;
            var left = new Rect(42, top, lw, bottom - top);
            var right = new Rect(vw - 40 - rw, top, rw, bottom - top);
            float gap = right.x - left.xMax;

            // 전신
            float cx = left.xMax + Mathf.Clamp(gap * 0.27f, 120f, 230f);
            UiSkin.Glow(new Rect(cx - 240, 770, 480, 110), new Color(0, 0, 0, 0.9f));
            var fig = CardPortraits.Figure(u);
            var fr = new Rect(cx - 250, 146, 500, 700);
            if (fig != null) UiSkin.DrawArt(fr, fig, 1f, 0.5f, 1.05f, Color.white);
            else if (PaintedPortrait(u) != null) Portrait(new Rect(cx - 130, 330, 260, 300), u, UiSkin.Plate.PortBig);

            // 다음 · 이전 유닛
            var team = GM.Units.FindAll(o => o.Controllable && !o.Dead);
            if (team.Count > 1)
            {
                int at = team.IndexOf(u);
                if (GlyphButton(new Rect(left.xMax + 14, 440, 40, 40), "g_turnl", "이전 유닛")) SwitchGear(team[(at + team.Count - 1) % team.Count]);
                if (GlyphButton(new Rect(Mathf.Min(cx + 190, right.x - 54), 440, 40, 40), "g_turnr", "다음 유닛 (Tab)")) SwitchGear(team[(at + 1) % team.Count]);
            }

            DrawGearStats(u, left);

            // 들고 있는 것
            int n = 2 + u.BagCap;
            const float s = 75f;
            float step = Mathf.Min(93f, (gap - 30f) / n), sx = Mathf.Min(left.xMax + gap * 0.69f - n * step / 2f, right.x - 14f - n * step);
            var row = new Rect(sx, 747, n * step, s);
            UiSkin.Glow(new Rect(row.x - 80, row.y - 60, row.width + 160, 220), new Color(0, 0, 0, 0.8f));
            if (GM.ItemSystem.CanHoldItems(u))
            {
                DrawSlotRow(u, sx, 747, s, step);
                if (Event.current.type == EventType.Repaint) itemSlotsRect = row;
                for (int i = 0; i < n; i++) Shadow(new Rect(sx + i * step, 826, s, 24), i == 0 ? "왼손" : i == 1 ? "오른손" : "가방", subC, UiTex.TextCol);
            }
            DrawGearBag(u, right);
            DrawGearDrag(u, new Rect(left.xMax, top, right.x - left.xMax, bottom - top));
        }

        int gearDrag = -1;       // 장비 화면에서 끌고 있는 아이템 카드
        bool gearDragging, gearWasDown;
        static bool PointerDown => TouchInput.Down || UnityEngine.InputSystem.Mouse.current?.leftButton.isPressed == true;
        Vector2 gearDragFrom;

        /// <summary>오른쪽 칸의 아이템을 가운데 캐릭터에게 끌어다 놓으면 장착.</summary>
        void DrawGearDrag(Unit u, Rect body)
        {
            if (Event.current.type != EventType.Repaint) return;
            gearWasDown = PointerDown;
            if (gearDrag < 0) return;
            var hand = GM.ItemSystem.ItemHand;
            var mp = Event.current.mousePosition;
            if (gearDrag >= hand.Count) { gearDrag = -1; return; }
            if ((mp - gearDragFrom).sqrMagnitude > 64f) gearDragging = true;
            bool on = body.Contains(mp);
            if (PointerDown)
            {
                if (!gearDragging) return;
                uiTip = null;
                if (on) UiSkin.Glow(new Rect(mp.x - 90, mp.y - 90, 180, 180), new Color(0.72f, 0.42f, 0.13f, 0.5f));
                DrawItemPic(new Rect(mp.x - 36, mp.y - 36, 72, 72), hand[gearDrag], on ? 1.15f : 0.8f);
                return;
            }
            int idx = gearDrag;
            gearDrag = -1;
            if (gearDragging && on) GearEquip(u, idx);
        }

        /// <summary>장착하고, 안 되면 까닭을 화면에 보여 준다 (기록 창이 가려져 있어서).</summary>
        void GearEquip(Unit u, int idx)
        {
            int before = GM.Log.Count;
            if (!GM.ItemSystem.EquipFromHand(u, idx) && GM.Log.Count > before) { gearNote = GM.Log[GM.Log.Count - 1]; gearNoteAt = Time.unscaledTime; }
        }

        void SwitchGear(Unit u)
        {
            GM.InputController.Select(u);
            GM.FogSystem.PanCameraTo(u.Pos);
        }

        void DrawGearStats(Unit u, Rect r)
        {
            UiTex.PanelFace(r);
            float x = r.x + 26, w = r.width - 52, y = r.y + 22;
            var old = name.normal.textColor;
            nameC.normal.textColor = UiTex.TextHi;
            LocGUI.Fit(new Rect(x, y, w, 44), $"<size=36>{Loc.T(u.Def.Name)}</size>", nameC, 18);
            nameC.normal.textColor = old;
            y += 50;
            string s = (u.UsesLevels ? $"<color=#dba653>Lv.{u.Level}</color> · " : "") + (u.Grade > 0 ? Grades.Tag(u.Grade) : ActionSystem.StanceName(u.Stance));
            Shadow(new Rect(x, y, w, 22), s, subC, UiTex.Muted);
            y += 34;
            var hr = new Rect(x - 1, y, w + 2, 30);
            UiTex.Gauge(hr, (float)u.Hp / Mathf.Max(1, u.MaxHp), "fl_hp", true, UiSkin.Foe, u.Shield > 0 ? (float)u.Shield / u.MaxHp : 0f);
            Shadow(hr, $"{u.Hp} / {u.MaxHp}", num, UiTex.TextHi);
            y += 40;
            if (u.MaxMp > 0)
            {
                UiTex.Gauge(new Rect(x + 1, y - 4, w - 76, 12), (float)u.Mp / u.MaxMp, "fl_mp", false, new Color(0.2f, 0.34f, 0.45f));
                Shadow(new Rect(x, y - 10, w, 24), $"MP {u.Mp}/{u.MaxMp}", subR, new Color32(0x9d, 0xb8, 0xc0, 0xff));
                y += 18;
            }
            void Stat(string icon, string label, string value, int bonus)
            {
                UiSkin.Icon(new Vector2(x + 14, y + 17), icon);
                Shadow(new Rect(x + 41, y, 160, 34), label, body, UiTex.TextCol);
                Shadow(new Rect(x, y, w, 34), value + (bonus != 0 ? $" <size=13><color={(bonus > 0 ? "#a9b566" : "#e0563a")}>{(bonus > 0 ? "+" : "")}{bonus}</color></size>" : ""), bodyR, UiTex.TextHi);
                Fill(new Rect(x, y + 35, w, 1.25f), new Color(0.42f, 0.35f, 0.26f, 0.4f));
                y += 37;
            }
            var cs = GM.CombatSystem;
            int atk = GM.EffectiveAtk(u);
            Stat("g_sword", "공격력", $"{atk}", atk - u.Def.Atk);
            Stat("g_shield", "방어력", $"{GM.TacticsSystem.Defense(u)}", GM.ItemSystem.ItemDef(u));
            Stat("g_boot", "회피", $"{cs.Evasion(u)}", 0);
            Stat("g_target", "명중", $"{cs.Accuracy(u)}", 0);
            Stat("g_crit", "치명타", $"{cs.CritChance(u)}%", GM.ItemSystem.ItemCrit(u));
            Stat("g_star", "주사위", u.Def.DiceText, u.BonusAp);

            // 태세는 판 아래에, 기술은 그 사이에 맞춰
            float stanceY = r.yMax - 138;
            y += 8;
            Shadow(new Rect(x, y, w, 26), "기술", evHead(), UiTex.TextHi);
            y += 32;
            int nA = Mathf.Min(u.Abilities.Length, 4);
            float step = Mathf.Min(64f, (stanceY - 6 - y) / Mathf.Max(1, nA));
            for (int i = 0; i < nA; i++)
            {
                var a = Database.Ability(u.Abilities[i]);
                if (a == null) continue;
                var ar = new Rect(x, y, w, step - 4);
                bool big = step >= 58f;
                if (big) UiSkin.Icon(new Vector2(x + 27, ar.center.y), "a_" + AbilityGlyph(a, i));
                else UiSkin.Icon(new Vector2(x + 14, ar.center.y), "g_" + AbilityGlyph(a, i));
                float tx = x + (big ? 66 : 36);
                bool two = step >= 42f;
                LocGUI.Fit(new Rect(tx, ar.y, w - (tx - x) - 26, two ? ar.height * 0.52f : ar.height), a.Name, body, 11);
                if (two) { var tc = tiny.normal.textColor; tiny.normal.textColor = UiTex.Muted; tiny.wordWrap = big; LocGUI.Fit(new Rect(tx, ar.y + ar.height * 0.5f, w - (tx - x), ar.height * 0.5f), a.Desc.Split('\n')[0], tiny, 9); tiny.wordWrap = false; tiny.normal.textColor = tc; }
                Shadow(new Rect(x, ar.y, w, two ? ar.height * 0.52f : ar.height), KeyBinds.Rename(AbilityKeyNames[i]), subR, UiTex.Yellow);
                if (ar.Contains(Event.current.mousePosition)) uiTip = $"<b>{a.Name}</b>  <color=#ffb855>AP {cs.ApCostOf(a, u)}</color>{(a.MpCost > 0 ? $" <color=#8fb0ff>MP {a.MpCost}</color>" : "")}\n{a.Desc}";
                y += step;
            }

            Shadow(new Rect(x, stanceY, w, 26), "태세", evHead(), UiTex.TextHi);
            int k = 0;
            void St(Stance t, string id, string glyph, string key)
            {
                bool on = u.Stance == t, can = GM.ActionSystem.CanSetStance(u, t, out var why);
                string tip = $"{ActionSystem.StanceName(t)} — {ActionSystem.StanceDesc(u.Def, t)}" + (on || can ? "" : $"\n<color=#ff8a6a>{ActionSystem.StanceName(t)} 불가: {why}</color>");
                if (Act(new Vector2(x + 27 + k++ * 65f, stanceY + 62), glyph, key, tip, on, GM.CanControl && (on || can)) && !on) GM.OrderSystem.DoRadial(id);
            }
            St(Stance.None, "normal", "sword", ActionSystem.StanceName(Stance.None));
            St(Stance.Guard, "guard", "shield", ActionSystem.StanceName(Stance.Guard));
            if (u.Def.CanAmbush) St(Stance.Ambush, "ambush", "eye", ActionSystem.StanceName(Stance.Ambush));
            St(Stance.Rest, "rest", "moon", ActionSystem.StanceName(Stance.Rest));
        }

        GUIStyle headL;
        GUIStyle evHead() => headL ??= UiTex.Carved(new GUIStyle(label) { fontSize = 20, alignment = TextAnchor.MiddleLeft });

        /// <summary>오른쪽: 아이템 카드 칸과 고른 아이템 설명.</summary>
        void DrawGearBag(Unit u, Rect r)
        {
            UiTex.PanelFace(r);
            var hand = GM.ItemSystem.ItemHand;
            float x = r.x + 28, w = r.width - 56;
            Shadow(new Rect(x, r.y + 20, 200, 42), "아이템", place, UiTex.TextHi);
            Shadow(new Rect(x, r.y + 28, w, 28), $"{hand.Count} / {ItemSystem.MaxItemHand}", bodyR, UiTex.Muted);
            int slots = Mathf.Max(ItemSystem.MaxItemHand, hand.Count), cols = 4;
            float step = w / cols, s = step - 9f, y0 = r.y + 78;
            for (int i = 0; i < slots; i++)
            {
                var sr = new Rect(x + i % cols * step + 4.5f, y0 + i / cols * step, s, s);
                bool has = i < hand.Count, hover = has && sr.Contains(Event.current.mousePosition);
                UiTex.SlotFace(sr, has && (i == gearItem || hover));
                if (!has) continue;
                DrawItemPic(new Rect(sr.x + 4, sr.y + 4, sr.width - 8, sr.height - 8), hand[i], hover ? 1.15f : 1f);
                if (hover) uiTip = ItemDb.FullDesc(hand[i]) + "\n<color=#aaaaaa>캐릭터에게 끌어다 놓으면 장착</color>";
                if (hover && Event.current.type == EventType.Repaint && gearDrag < 0 && PointerDown && !gearWasDown) { gearDrag = i; gearDragFrom = Event.current.mousePosition; gearDragging = false; }
                if (LocGUI.Button(sr, GUIContent.none, GUIStyle.none)) { gearItem = i; AudioManager.Sfx(Sounds.Click, 0.4f); }
            }
            float y = y0 + (slots + cols - 1) / cols * step + 14;
            Fill(new Rect(x, y, w, 1.25f), new Color(0.42f, 0.35f, 0.26f, 0.5f));
            if (gearItem >= hand.Count) gearItem = hand.Count - 1;
            if (gearItem < 0)
            {
                Shadow(new Rect(x, y + 60, w, 60), "아이템 카드가 없습니다", subC, UiTex.Muted);
                return;
            }
            var it = hand[gearItem];
            y += 22;
            var col = UiSkin.Aged(it.Color);
            UiSkin.Glow(new Rect(x - 20, y - 10, 180, 180), new Color(col.r, col.g, col.b, 0.2f));
            var art = ItemPic(it, true);
            if (art != null) UiSkin.Icon(new Vector2(x + 68, y + 76), art, Color.white);
            else DrawItemPic(new Rect(x + 4, y + 12, 128, 128), it);
            float tx = x + 150, tw = r.xMax - 24 - tx;
            var on = name.normal.textColor;
            name.normal.textColor = Color.Lerp(col, UiTex.TextHi, 0.25f);
            LocGUI.Fit(new Rect(tx, y, tw, 38), it.Name, name, 14);
            name.normal.textColor = on;
            Shadow(new Rect(tx, y + 38, tw, 24), ItemDb.KindName(it.Kind), sub, UiTex.Muted);
            float sy = y + 68;
            void Num(string label, int v, string unit = "")
            {
                if (v == 0 || sy > y + 140) return;
                Shadow(new Rect(tx, sy, 90, 24), label, body, UiTex.TextCol);
                Shadow(new Rect(tx + 96, sy, 100, 24), $"{(v > 0 ? "+" : "")}{v}{unit}", body, v > 0 ? UiSkin.Ally : UiTex.Crimson);
                sy += 25;
            }
            Num("공격력", it.Atk); Num("방어력", it.Def); Num("치명타", it.Crit, "%"); Num("기절", it.Stun, "%"); Num("체력", it.Heal); Num("MP", it.Mp); Num("AP", it.Ap);
            float dy = y + 160;
            var bo = bodyWrap.normal.textColor;
            bodyWrap.normal.textColor = UiTex.TextCol;
            LocGUI.Fit(new Rect(x, dy, w, r.yMax - 96 - dy), it.Desc, bodyWrap, 11);
            bodyWrap.normal.textColor = bo;
            bool use = it.Kind == ItemKind.Consumable && it.Grants == null && !it.Keep;
            var br = new Rect(x, r.yMax - 82, w, 52);
            bool can = GM.CanControl && GM.ItemSystem.CanHoldItems(u), hov = can && br.Contains(Event.current.mousePosition);
            UiTex.ButtonFace(br, true, hov, can);
            Shadow(br, use ? "사용하기" : it.IsEquip ? "장착하기" : "가방에 넣기", nameC, can ? UiSkin.OnAmber : UiTex.Muted);
            if (LocGUI.Button(br, GUIContent.none, GUIStyle.none) && can) GearEquip(u, gearItem);
            // 못 드는 까닭은 기록 창이 가려져 있으니 여기에 보여 준다
            float age = Time.unscaledTime - gearNoteAt;
            if (gearNote != null && age < 4f)
            {
                var nr = new Rect(vw / 2f - 330, 74, 660, 56);
                var gc = GUI.color; GUI.color = new Color(1, 1, 1, Mathf.Clamp01((4f - age) / 0.6f));
                UiSkin.Glow(new Rect(nr.x - 60, nr.y - 30, nr.width + 120, nr.height + 60), new Color(0, 0, 0, 0.9f));
                Shadow(nr, gearNote, BannerStyle(), UiTex.TextHi);
                GUI.color = gc;
            }
        }

        string gearNote;
        float gearNoteAt = -10f;

        /// <summary>이번 판의 카드 묶음: 같은 카드는 한 장에 ×n.</summary>
        void DrawGearDeck()
        {
            var ids = new List<string>();
            var count = new Dictionary<string, int>();
            foreach (var id in RunConfig.Current.Deck)
            {
                if (count.ContainsKey(id)) { count[id]++; continue; }
                if (!Database.Cards.ContainsKey(id)) continue;
                count[id] = 1; ids.Add(id);
            }
            float area = Mathf.Min(vw - 120, 1130), gx = 164f, gy = CardH + 34;
            int cols = Mathf.Max(1, Mathf.FloorToInt((area - 20) / gx)), rows = (ids.Count + cols - 1) / cols;
            Shadow(new Rect(0, 82, vw, 28), $"이번 판의 덱 · {RunConfig.Current.Deck.Count}장", subC, UiTex.Muted);
            var view = new Rect((vw - area) / 2f, 122, area, vh - 160);
            float pad = (area - 20 - cols * gx + (gx - CardW)) / 2f;
            deckScroll = GUI.BeginScrollView(view, deckScroll, new Rect(0, 0, area - 20, Mathf.Max(view.height - 1, rows * gy + 20)));
            for (int i = 0; i < ids.Count; i++)
            {
                var cd = Database.Cards[ids[i]];
                var r = new Rect(pad + i % cols * gx, 12 + i / cols * gy, CardW, CardH);
                bool hover = r.Contains(Event.current.mousePosition);
                DrawCardFace(r, cd, -1, false, hover, true);
                if (count[ids[i]] > 1) Shadow(new Rect(r.x, r.yMax + 2, r.width, 24), $"×{count[ids[i]]}", subC, UiTex.Yellow);
            }
            GUI.EndScrollView();
        }

        void DrawGearRelics()
        {
            var list = new List<(RelicDef d, bool run)>();
            foreach (var id in Meta.Data.relicsOn) if (Relics.Get(id) is RelicDef d) list.Add((d, false));
            foreach (var id in GM.RunEventSystem.RunRelics) if (Relics.Get(id) is RelicDef d) list.Add((d, true));
            if (list.Count == 0) { Shadow(new Rect(0, vh / 2f - 30, vw, 40), "아직 유물이 없습니다", nameC, UiTex.Muted); return; }
            int cols = vw >= 1300 ? 2 : 1;
            const float cw = 520f, ch = 104f;
            float x0 = (vw - cols * (cw + 20) + 20) / 2f;
            for (int i = 0; i < list.Count; i++)
            {
                var (d, run) = list[i];
                var r = new Rect(x0 + i % cols * (cw + 20), 130 + i / cols * (ch + 14), cw, ch);
                UiTex.RowFace(r, false);
                var g = UiSkin.Aged(d.Color);
                UiSkin.Glow(new Rect(r.x - 4, r.y - 6, 116, 116), new Color(g.r, g.g, g.b, 0.35f));
                UiSkin.Icon(new Vector2(r.x + 54, r.center.y), "i_charm");
                Shadow(new Rect(r.x + 106, r.y + 14, r.width - 120, 32), d.Name, evHead(), Color.Lerp(g, UiTex.TextHi, 0.4f));
                LocGUI.Fit(new Rect(r.x + 106, r.y + 48, r.width - 120, 44), d.Desc, bodyWrap, 11);
                if (run) Shadow(new Rect(r.x, r.y + 14, r.width - 16, 24), "이번 판에서 찾음", subR, UiTex.Yellow);
            }
        }
    }
}
