using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 아이템 UI.
    /// - 손패 자리: I 키(또는 위 버튼)로 [유닛 · 스킬 · 건물 카드] ↔ [아이템 카드]를 번갈아 본다.
    /// - 아이템 카드를 유닛에게 끌어다 놓으면 장착 (유닛을 선택해 두고 카드를 클릭해도 됨).
    /// - 유닛 정보 아래 아이템 칸: 손(장비) 2칸 · 가방(소모품). 가방 칸을 누르면 사용, 손 칸을 누르면 해제. 짐꾼은 → 로 옆 아군에게 건넨다.
    /// </summary>
    public partial class GameUI
    {
        public bool ShowItems;
        int dragItem = -1;
        int pressItem = -1;
        public int armedItem = -1;   // 클릭해서 집어 든 아이템 카드 (다음에 클릭한 아군에게 장착)
        Vector2 pressPos;
        float itemFlashAt = -10f;
        const float ItemCardW = 112f, ItemCardH = 150f;

        float handSwapAt = -10f;
        const float HandSwapTime = 0.45f;

        public void ToggleItemHand()
        {
            ShowItems = !ShowItems;
            handSwapAt = Time.unscaledTime;
            armedItem = -1;
            dragItem = pressItem = -1;
            AudioManager.Sfx(Sounds.Click, 0.4f);
        }

        public void OnItemCardAdded() => itemFlashAt = Time.unscaledTime;

        /// <summary>손패 위의 전환 버튼.</summary>
        void DrawHandToggle()
        {
            var r = new Rect(HandX + 2, HandY - 72, 190, 22);
            int n = GM.ItemHand.Count;
            float flash = Mathf.Clamp01(1f - (Time.unscaledTime - itemFlashAt) / 1.2f);
            string text = ShowItems ? "<b>[I]</b> 카드 보기" : $"<b>[I]</b> 아이템 카드 {n}/{GameManager.MaxItemHand}";
            var col = Color.Lerp(ShowItems ? new Color(0.25f, 0.3f, 0.45f) : new Color(0.45f, 0.3f, 0.15f), new Color(1f, 0.7f, 0.3f), flash * 0.6f);
            if (Button(r, text, col, true, tinyC)) ToggleItemHand();
            Block(r);
        }

        void DrawItemHand()
        {
            var e = Event.current;
            int n = GM.ItemHand.Count;
            float y = vh - ItemCardH - 12;
            Shadow(new Rect(HandX + 2, y - 46, 760, 18),
                $"아이템 카드 {n}/{GameManager.MaxItemHand}  <color=#aaaaaa>— 유닛에게 끌어다 놓아 장착 (소모품은 가방으로) · 유닛을 선택하고 카드를 눌러도 됨</color>", small, new Color(0.95f, 0.85f, 0.7f));
            if (n == 0)
            {
                var r0 = new Rect(HandX, vh - 50, 320, 36);
                Panel(r0);
                GUI.Label(r0, "아이템 카드가 없습니다 (처치 · 상자 · 상인 · 버려진 횃불)", labelC);
                return;
            }
            if (dragItem >= n) dragItem = -1;
            if (armedItem >= n) armedItem = -1;
            if (pressItem >= n) pressItem = -1;

            for (int i = 0; i < n; i++)
            {
                var it = GM.ItemHand[i];
                var r = new Rect(HandX + i * (ItemCardW + CardGap), y, ItemCardW, ItemCardH);
                bool hover = dragItem < 0 && r.Contains(e.mousePosition);
                if (hover) r.y -= 6;
                if (i == armedItem) { Frame(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), Gold, 3f); r.y -= 14; }
                if (i == dragItem) { Fill(r, new Color(0, 0, 0, 0.4f)); Frame(r, new Color(1f, 1f, 1f, 0.25f), 2f); continue; }
                DrawItemCard(r, it, hover);
                Block(r);
                if (hover) hoverCardTip = ItemDb.FullDesc(it);
                if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition) && GM.CanControl)
                {
                    pressItem = i; pressPos = e.mousePosition;
                    e.Use();
                }
            }

            // 끌기 시작 (조금 움직이면)
            if (pressItem >= 0 && dragItem < 0 && e.type == EventType.MouseDrag && (e.mousePosition - pressPos).sqrMagnitude > 36f)
                dragItem = pressItem;

            // 집어 든 카드: 월드의 아군 유닛을 클릭하면 장착
            if (armedItem >= 0)
            {
                var tgt = DropTarget();
                Shadow(new Rect(e.mousePosition.x + 16, e.mousePosition.y + 10, 260, 18),
                    tgt != null ? $"<color=#9fffb0>{tgt.Def.Name}에게 {GM.ItemHand[armedItem].Name}</color>" : $"<color=#ffc070>{GM.ItemHand[armedItem].Name}</color> → 아군 유닛 클릭", tiny, Color.white);
                if (e.type == EventType.MouseDown && e.button == 1) { armedItem = -1; e.Use(); }
                else if (e.type == EventType.MouseDown && e.button == 0 && tgt != null && !InBlocker(e.mousePosition))
                {
                    GM.EquipFromHand(tgt, armedItem);
                    armedItem = -1;
                    e.Use();
                }
            }
            if (dragItem >= 0)
            {
                var it = GM.ItemHand[dragItem];
                var target = DropTarget();
                var dr = new Rect(e.mousePosition.x - ItemCardW * 0.4f, e.mousePosition.y - ItemCardH * 0.4f, ItemCardW * 0.8f, ItemCardH * 0.8f);
                var old = GUI.color;
                GUI.color = new Color(1, 1, 1, 0.85f);
                DrawItemCard(dr, it, true);
                GUI.color = old;
                string hint = target != null ? $"<color=#9fffb0>{target.Def.Name}에게 {(it.Kind == ItemKind.Consumable ? "넣기" : "장착")}</color>" : "<color=#ff9a7a>아군 유닛 위에 놓으세요</color>";
                Shadow(new Rect(dr.x, dr.yMax + 2, 240, 18), hint, tiny, Color.white);
            }

            if (e.rawType == EventType.MouseUp && e.button == 0 && pressItem >= 0)
            {
                if (dragItem >= 0)
                {
                    var target = DropTarget();
                    if (target != null) GM.EquipFromHand(target, dragItem);
                }
                else
                {
                    // 클릭: 카드를 집어 든다 → 다음에 누르는 아군 유닛에게 장착 (같은 카드를 다시 누르면 내려놓음)
                    armedItem = armedItem == pressItem ? -1 : pressItem;
                    if (armedItem >= 0) GM.AddLog($"{GM.ItemHand[armedItem].Name}: 장착할 아군 유닛을 클릭하세요 (우클릭/Esc 취소).");
                }
                dragItem = pressItem = -1;
                if (e.type == EventType.MouseUp) e.Use();
            }
        }

        bool InBlocker(Vector2 mp)
        {
            foreach (var b in blockers) if (b.Contains(mp)) return true;
            return false;
        }

        Unit DropTarget()
        {
            var t = GM.HoverTile;
            if (!t.HasValue) return null;
            var u = GM.UnitAt(t.Value);
            return u != null && u.Controllable && !u.Dead ? u : null;
        }

        void DrawItemCard(Rect r, ItemDef it, bool hover)
        {
            Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), hover ? new Color(1f, 0.75f, 0.4f) : new Color(0.12f, 0.1f, 0.08f));
            Fill(r, new Color(0.14f, 0.12f, 0.1f));
            Fill(new Rect(r.x, r.y, r.width, 20), it.Color * 0.55f);
            Shadow(new Rect(r.x, r.y + 1, r.width, 18), $"<b>{it.Name}</b>", tinyC, Color.white);
            var art = new Rect(r.x + 8, r.y + 26, r.width - 16, r.height * 0.42f);
            Fill(art, new Color(0.07f, 0.06f, 0.06f));
            DrawItemIcon(art, it);
            Shadow(new Rect(r.x + 4, art.yMax + 2, r.width - 8, 16), $"<color=#ffc070>{ItemDb.KindName(it.Kind)}</color>", tinyC, Color.white);
            GUI.Label(new Rect(r.x + 6, art.yMax + 18, r.width - 12, r.yMax - art.yMax - 20), it.Desc, tinyWrap);
        }

        /// <summary>아이템 그림 (간단한 도형).</summary>
        void DrawItemIcon(Rect a, ItemDef it)
        {
            var c = a.center;
            float s = Mathf.Min(a.width, a.height);
            if (it.Potion)
            {
                Fill(new Rect(c.x - s * 0.08f, c.y - s * 0.38f, s * 0.16f, s * 0.16f), new Color(0.75f, 0.7f, 0.6f));   // 마개
                UiTex.Tex(new Rect(c.x - s * 0.28f, c.y - s * 0.22f, s * 0.56f, s * 0.56f), UiTex.Circle, new Color(0.8f, 0.9f, 1f, 0.5f));
                UiTex.Tex(new Rect(c.x - s * 0.23f, c.y - s * 0.14f, s * 0.46f, s * 0.46f), UiTex.Circle, it.Color);
                UiTex.Tex(new Rect(c.x - s * 0.15f, c.y - s * 0.1f, s * 0.1f, s * 0.1f), UiTex.Circle, new Color(1, 1, 1, 0.7f));
            }
            else if (it.Torch)
            {
                Fill(new Rect(c.x - s * 0.05f, c.y - s * 0.1f, s * 0.1f, s * 0.48f), new Color(0.45f, 0.28f, 0.12f));
                float fl = 0.9f + 0.1f * Mathf.Sin(Time.unscaledTime * 9f);
                UiTex.Tex(new Rect(c.x - s * 0.17f * fl, c.y - s * 0.42f, s * 0.34f * fl, s * 0.36f), UiTex.Circle, new Color(1f, 0.45f, 0.1f));
                UiTex.Tex(new Rect(c.x - s * 0.09f, c.y - s * 0.34f, s * 0.18f, s * 0.22f), UiTex.Circle, new Color(1f, 0.9f, 0.4f));
            }
            else if (it.Id == "i_bandage")
            {
                Fill(new Rect(c.x - s * 0.3f, c.y - s * 0.1f, s * 0.6f, s * 0.2f), it.Color);
                Fill(new Rect(c.x - s * 0.1f, c.y - s * 0.3f, s * 0.2f, s * 0.6f), it.Color);
            }
            else if (it.Def > 0)
            {
                Fill(new Rect(c.x - s * 0.25f, c.y - s * 0.32f, s * 0.5f, s * 0.5f), it.Color);
                UiTex.Tex(new Rect(c.x - s * 0.25f, c.y - s * 0.02f, s * 0.5f, s * 0.36f), UiTex.Circle, it.Color);
                Fill(new Rect(c.x - s * 0.04f, c.y - s * 0.28f, s * 0.08f, s * 0.55f), new Color(0.8f, 0.7f, 0.4f));
            }
            else
            {
                // 칼날 + 손잡이 (양손 도끼는 넓은 날)
                float len = it.Kind == ItemKind.TwoHand ? 0.7f : it.Atk >= 2 ? 0.62f : 0.42f;
                Fill(new Rect(c.x - s * 0.04f, c.y - s * len / 2f, s * 0.08f, s * len), it.Color);
                if (it.Kind == ItemKind.TwoHand) UiTex.Tex(new Rect(c.x - s * 0.02f, c.y - s * 0.36f, s * 0.3f, s * 0.3f), UiTex.Circle, it.Color);
                else Fill(new Rect(c.x - s * 0.16f, c.y + s * len / 2f - s * 0.12f, s * 0.32f, s * 0.06f), new Color(0.7f, 0.6f, 0.35f));
                Fill(new Rect(c.x - s * 0.035f, c.y + s * len / 2f - s * 0.06f, s * 0.07f, s * 0.16f), new Color(0.4f, 0.25f, 0.12f));
            }
        }

        // ── 유닛 아이템 칸 ────────────────────────────────
        float DrawItemSlots(float y)
        {
            var u = GM.Selected;
            if (u == null || u.Dead) return y;
            const float W = 280f;
            bool holds = u.Controllable && !u.IsNpc;
            float h = holds ? 84f : 26f;
            var r = new Rect(10, y + 4, W, h);
            Panel(r);
            Block(r);
            GUI.Label(new Rect(r.x + 10, r.y + 4, W - 20, 18), GM.LightText(u.Pos, u.Team == Team.Enemy), tiny);
            if (!holds) return r.yMax;

            bool porter = GM.CanHandOff(u);
            float sx = r.x + 10, sy = r.y + 24, sw = porter ? 56f : 64f, sh = 24f;
            GUI.Label(new Rect(sx, sy + 3, 30, 18), "손", tiny);
            for (int i = 0; i < 2; i++)
            {
                string id = i == 0 ? u.Hand1 : u.Hand2;
                var it = ItemDb.Get(id);
                bool blocked = i == 1 && ItemDb.Get(u.Hand1)?.Kind == ItemKind.TwoHand;
                var sr = new Rect(sx + 30 + i * (sw + 4), sy, porter ? sw - 15 : sw, sh);
                int slot = i;
                Slot(sr, it, blocked ? "(양손)" : "빈 손", () => GM.Unequip(u, slot), "눌러서 해제 → 아이템 카드");
                if (porter && it != null && SmallGive(new Rect(sr.xMax + 1, sr.y, 14, sh))) GM.HandOff(u, false, slot);
            }
            sy += sh + 4;
            GUI.Label(new Rect(sx, sy + 3, 30, 18), "가방", tiny);
            for (int i = 0; i < u.BagCap; i++)
            {
                var it = i < u.Bag.Count ? ItemDb.Get(u.Bag[i]) : null;
                var sr = new Rect(sx + 30 + i * (sw + 4), sy, porter ? sw - 15 : sw, sh);
                int idx = i;
                Slot(sr, it, "빈 칸", () => GM.UseBagItem(u, idx), "눌러서 사용 (1회)");
                if (porter && it != null && SmallGive(new Rect(sr.xMax + 1, sr.y, 14, sh))) GM.HandOff(u, true, idx);
            }
            return r.yMax;
        }

        void Slot(Rect r, ItemDef it, string empty, System.Action onClick, string action)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            Fill(r, it != null ? it.Color * (hover ? 0.6f : 0.42f) : new Color(0.1f, 0.1f, 0.12f));
            Frame(r, it != null ? new Color(it.Color.r, it.Color.g, it.Color.b, 0.8f) : new Color(0.3f, 0.3f, 0.35f), 1f);
            Shadow(new Rect(r.x + 2, r.y, r.width - 4, r.height), it != null ? it.Name : $"<color=#666666>{empty}</color>", tinyC, Color.white);
            if (it == null) return;
            if (hover) uiTip = ItemDb.FullDesc(it) + $"\n<color=#ffd34d>{action}</color>";
            if (GUI.Button(r, GUIContent.none, GUIStyle.none) && GM.CanControl) onClick();
        }

        bool SmallGive(Rect r)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            Fill(r, hover ? new Color(0.35f, 0.6f, 0.35f) : new Color(0.2f, 0.38f, 0.22f));
            Shadow(r, "→", tinyC, Color.white);
            if (hover) uiTip = "던전 짐꾼: 옆(대각 포함) 아군에게 건네기";
            return GUI.Button(r, GUIContent.none, GUIStyle.none) && GM.CanControl;
        }
    }
}
