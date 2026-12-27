using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 아이템 UI.
    /// - 손패 자리: I 키(또는 위 버튼)로 [유닛 · 스킬 · 건물 카드] ↔ [아이템 카드]를 번갈아 본다.
    /// - 장착: 유닛을 고르고 카드 클릭 · 카드를 3D 유닛에게 끌어다 놓기 · 카드를 초상화에 끌어다 놓기 (카드를 누르고 유닛이나 초상화를 눌러도 됨).
    /// - 유닛 정보 아래 아이템 칸: 손(장비) 2칸 · 가방(소모품). 오른쪽 클릭 = 빼서 아이템 카드로, 왼쪽 클릭 = 사용 · 던지기 · 무기 전환.
    /// </summary>
    public partial class GameUI
    {
        public bool ShowItems;
        int dragItem = -1;
        int pressItem = -1;
        public int armedItem = -1;   // 클릭해서 집어 든 아이템 카드 (다음에 클릭한 아군에게 장착)
        /// <summary>횃불 카드를 끌고 있거나 집어 들었다 (벽에 걸 수 있는 자리를 보여 준다).</summary>
        public bool HoldingTorch { get { int i = dragItem >= 0 ? dragItem : armedItem; return i >= 0 && i < GM.ItemSystem.ItemHand.Count && GM.ItemSystem.ItemHand[i].Torch; } }
        Vector2 pressPos;
        float itemFlashAt = -10f;
        const float ItemCardW = 130f, ItemCardH = 197.5f;   // 그림 픽셀 52 x 79
        /// <summary>아이템 카드 사이 간격 (많으면 겹친다).</summary>
        float ItemStep(int n) => n <= 1 ? ItemCardW + CardGap : Mathf.Clamp((HandRightEdge - HandLeftEdge - ItemCardW) / (n - 1), ItemCardW * 0.4f, ItemCardW + CardGap);

        float handSwapAt = -10f;
        const float HandSwapTime = 0.45f;

        public void ToggleItemHand()
        {
            ShowItems = !ShowItems;
            if (ShowItems) unseenItems = 0;
            handSwapAt = Time.unscaledTime;
            armedItem = -1;
            dragItem = pressItem = -1;
            AudioManager.Sfx(Sounds.Click, 0.4f);
        }

        int unseenItems;   // 카드 탭을 보는 동안 새로 들어온 아이템 카드 수 (아이템 탭에 +N 표시)
        public void OnItemCardAdded() { itemFlashAt = Time.unscaledTime; if (!ShowItems) unseenItems++; }

        /// <summary>손패 위의 전환 글자: 카드 n/8 · 아이템 n/6. 고른 쪽에 밑줄. 새 아이템이 들어오면 아이템 쪽이 빛난다.</summary>
        void DrawHandToggle()
        {
            int n = GM.ItemSystem.ItemHand.Count;
            float flash = Mathf.Clamp01(1f - (Time.unscaledTime - itemFlashAt) / 1.2f);
            var cardTab = new Rect(HandMid - 122, vh - CardH - 66, 116, 28);   // 손패가 내려가도 자리는 고정
            var itemTab = new Rect(HandMid + 6, cardTab.y, 116, 28);
            var e = Event.current;
            UiSkin.Glow(new Rect(HandMid - 230, cardTab.y - 34, 460, 96), new Color(0, 0, 0, 0.95f));
            if (!ShowItems && flash > 0f) UiSkin.Glow(new Rect(itemTab.x - 20, itemTab.y - 24, itemTab.width + 40, 76), new Color(0.9f, 0.5f, 0.15f, flash * 0.7f));
            void Tab(Rect t, string text, bool on)
            {
                bool hover = t.Contains(e.mousePosition);
                Shadow(t, text, subC, on ? UiTex.Yellow : hover ? UiTex.TextHi : UiTex.Muted);
                if (on) UiSkin.Rule(t.x + 14, t.yMax - 1, t.width - 28, UiTex.Yellow, true, 1.7f);
                if (hover) uiTip = "카드 / 아이템 손패 전환 [I]";
                Block(t);
            }
            Tab(cardTab, $"카드 {GM.Hand.Count}/{Database.MaxHand}", !ShowItems);
            Tab(itemTab, $"아이템 {n}/{ItemSystem.MaxItemHand}" + (unseenItems > 0 && !ShowItems ? $" <color=#ffb855>+{unseenItems}</color>" : ""), ShowItems);
            if (LocGUI.Button(cardTab, GUIContent.none, GUIStyle.none) && ShowItems) ToggleItemHand();
            if (LocGUI.Button(itemTab, GUIContent.none, GUIStyle.none) && !ShowItems) ToggleItemHand();
        }

        void DrawItemHand()
        {
            var e = Event.current;
            int n = GM.ItemSystem.ItemHand.Count;
            float y = vh - ItemCardH - 12 + HandSink(true);
            if (n == 0) Shadow(new Rect(HandMid - 260, vh - 74, 520, 30), "아이템 카드가 없습니다", subC, UiTex.Muted);
            if (n == 0) return;
            if (dragItem >= n) dragItem = -1;
            if (armedItem >= n) armedItem = -1;
            if (pressItem >= n) pressItem = -1;

            int hoverIdx = -1;   // 겹쳤으면 맨 위(오른쪽) 카드만
            for (int i = 0; i < n; i++)
                if (new Rect(HandLeft(n, ItemCardW, ItemStep(n)) + i * ItemStep(n), y, ItemCardW, ItemCardH).Contains(e.mousePosition)) hoverIdx = i;

            for (int i = 0; i < n; i++)
            {
                var it = GM.ItemSystem.ItemHand[i];
                var r = new Rect(HandLeft(n, ItemCardW, ItemStep(n)) + i * ItemStep(n), y, ItemCardW, ItemCardH);
                bool hover = dragItem < 0 && i == hoverIdx;
                if (hover) r.y -= 10;
                if (i == armedItem) { r.y -= 14; UiSkin.Glow(new Rect(r.x - 46, r.y - 46, r.width + 92, r.height + 92), new Color(0.72f, 0.42f, 0.13f, 0.5f)); }
                if (i == dragItem) { UiSkin.Draw(r, UiSkin.Plate.Card, new Color(1f, 1f, 1f, 0.3f)); continue; }
                DrawItemCard(r, it, hover || i == armedItem);
                Block(r);
                if (hover) hoverCardTip = ItemDb.FullDesc(it) + "\n<color=#aaaaaa>유닛을 고르고 카드를 누르면 바로 장착 · 유닛이나 초상화에 끌어다 놓아도 됨 · 물약은 놓으면 바로 사용 · 횃불은 아군 주변 8칸의 벽에도</color>";
                if (e.type == EventType.MouseDown && e.button == 0 && hover && GM.CanControl)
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
                    GM.ItemSystem.HoverTorchWall.HasValue ? TorchHint : tgt != null ? $"<color=#9fffb0>{tgt.Def.Name}에게 {GM.ItemSystem.ItemHand[armedItem].Name}</color>" : $"<color=#ffc070>{GM.ItemSystem.ItemHand[armedItem].Name}</color> → 아군 유닛{(HoldingTorch ? " · 옆 벽" : "")} 클릭", tiny, Color.white);
                if (e.type == EventType.MouseDown && e.button == 1) { armedItem = -1; e.Use(); }
                else if (e.type == EventType.MouseDown && e.button == 0 && GM.ItemSystem.HoverTorchWall.HasValue && !InBlocker(e.mousePosition))
                {
                    GM.ItemSystem.PlaceTorchCard(armedItem, GM.ItemSystem.HoverTorchWall.Value, true);
                    armedItem = -1;
                    e.Use();
                }
                else if (e.type == EventType.MouseDown && e.button == 0 && tgt != null && !InBlocker(e.mousePosition))
                {
                    GM.ItemSystem.EquipFromHand(tgt, armedItem);
                    armedItem = -1;
                    e.Use();
                }
            }
            if (dragItem >= 0)
            {
                var it = GM.ItemSystem.ItemHand[dragItem];
                var target = DropTarget();
                var dr = new Rect(e.mousePosition.x - ItemCardW * 0.4f, e.mousePosition.y - ItemCardH * 0.4f, ItemCardW * 0.8f, ItemCardH * 0.8f);
                var old = GUI.color;
                GUI.color = new Color(1, 1, 1, 0.85f);
                DrawItemCard(dr, it, true);
                GUI.color = old;
                string hint = GM.ItemSystem.HoverTorchWall.HasValue ? TorchHint : target != null ? $"<color=#9fffb0>{target.Def.Name}에게 {(it.Kind != ItemKind.Consumable ? "장착" : it.Grants != null || it.Keep ? "넣기" : "사용")}</color>" : $"<color=#ff9a7a>아군 유닛{(it.Torch ? "이나 그 옆 벽" : "")} 위에 놓으세요</color>";
                Shadow(new Rect(dr.x, dr.yMax + 2, 240, 18), hint, tiny, Color.white);
            }

            if (e.rawType == EventType.MouseUp && e.button == 0 && pressItem >= 0)
            {
                if (dragItem >= 0)
                {
                    var target = DropTarget();
                    if (target == null && GM.ItemSystem.HoverTorchWall.HasValue) GM.ItemSystem.PlaceTorchCard(dragItem, GM.ItemSystem.HoverTorchWall.Value, false);
                    else if (target != null) GM.ItemSystem.EquipFromHand(target, dragItem);
                }
                else if (EquipsOnClick(GM.ItemSystem.ItemHand[pressItem]))
                {
                    // 유닛을 고른 채로 카드를 누름: 그 유닛에게 바로 장착
                    armedItem = -1;
                    GM.ItemSystem.EquipFromHand(GM.Selected, pressItem);
                }
                else
                {
                    // 클릭: 카드를 집어 든다 → 다음에 누르는 아군 유닛에게 장착 (같은 카드를 다시 누르면 내려놓음)
                    armedItem = armedItem == pressItem ? -1 : pressItem;
                    if (armedItem >= 0) GM.AddLog($"{GM.ItemSystem.ItemHand[armedItem].Name}: 장착할 아군 유닛{(HoldingTorch ? "이나 그 주변 8칸의 벽" : "")}을 클릭하세요 (우클릭/Esc 취소).");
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

        const string TorchHint = "<color=#9fffb0>벽에 횃불 설치</color>";

        /// <summary>고른 유닛에게 바로 가는 카드: 장비와 가방에 두는 것. 바로 써 버리는 물약과 벽에도 거는 횃불은 놓을 곳을 한 번 더 누른다.</summary>
        bool EquipsOnClick(ItemDef it) => GM.ItemSystem.CanHoldItems(GM.Selected) && !it.Torch && (it.IsEquip || it.Grants != null || it.Keep);

        /// <summary>이번 화면에 그린 초상화 (아이템 카드를 놓을 수 있는 곳).</summary>
        readonly List<(Rect r, Unit u)> portraitDrops = new List<(Rect r, Unit u)>();

        void DropSpot(Rect r, Unit u) { if (Event.current.type == EventType.Repaint) portraitDrops.Add((r, u)); }

        /// <summary>집어 든 아이템 카드가 있으면 이 초상화의 유닛에게 준다.</summary>
        bool EquipArmed(Unit u)
        {
            if (!ShowItems || armedItem < 0 || armedItem >= GM.ItemSystem.ItemHand.Count) return false;
            GM.ItemSystem.EquipFromHand(u, armedItem);
            armedItem = -1;
            return true;
        }

        Unit DropTarget()
        {
            foreach (var (pr, pu) in portraitDrops) if (pr.Contains(Event.current.mousePosition) && GM.ItemSystem.CanHoldItems(pu)) return pu;
            if (GM.ItemSystem.HoverTorchWall.HasValue) return null;
            var t = GM.ItemSystem.HoverTile;
            if (!t.HasValue) return null;
            var u = GM.UnitAt(t.Value);
            return u != null && u.Controllable && !u.Dead ? u : null;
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
            else if (it.Kind == ItemKind.Consumable)   // 두루마리 · 깃발 같은 도구: 양피지 + 색 도장
            {
                Fill(new Rect(c.x - s * 0.24f, c.y - s * 0.34f, s * 0.48f, s * 0.68f), new Color(0.78f, 0.7f, 0.52f));
                Fill(new Rect(c.x - s * 0.29f, c.y - s * 0.38f, s * 0.58f, s * 0.09f), new Color(0.5f, 0.34f, 0.18f));
                Fill(new Rect(c.x - s * 0.29f, c.y + s * 0.29f, s * 0.58f, s * 0.09f), new Color(0.5f, 0.34f, 0.18f));
                UiTex.Tex(new Rect(c.x - s * 0.17f, c.y - s * 0.17f, s * 0.34f, s * 0.34f), UiTex.Circle, it.Color);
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
        /// <summary>오른쪽 아래: 고른 유닛의 손 두 칸 + 가방. 오른쪽 클릭 = 빼기, 왼쪽 = 그 아이템의 동작.</summary>
        void DrawItemSlots()
        {
            var u = GM.Selected;
            if (Event.current.type == EventType.Repaint) itemSlotsRect = default;
            if (u == null || u.Dead || !GM.ItemSystem.CanHoldItems(u)) return;
            var r = new Rect(vw - Edge - RightW, vh - 195, RightW, 65);
            DrawSlotRow(u, r.x, r.y, 65f, (RightW - 65f) / 3f);
            Block(r);
            if (Event.current.type == EventType.Repaint) itemSlotsRect = r;
        }

        /// <summary>손 두 칸과 가방 칸을 한 줄로.</summary>
        void DrawSlotRow(Unit u, float sx, float sy, float s, float step)
        {
            bool native = u.HandsLocked && u.Hand1 == null && u.Hand2 == null;   // 예전 저장에서 든 장비가 있으면 그것부터 보여 줌
            bool oneHand = u.FreeHands == 1;            // 무기 전환: 첫 칸은 한 손 무기, 둘째 칸이 빈 손
            for (int i = 0; i < 2; i++)
            {
                var sr = new Rect(sx + i * step, sy, s, s);
                if (native || oneHand && i == 0)
                {
                    // 고유 무기: 칸을 채우고 뺄 수 없다
                    WeaponSlot(sr, u, native && i == 1);
                    if (!sr.Contains(Event.current.mousePosition)) continue;
                    if (native) uiTip = $"<b>{u.WeaponName}</b> — {u.Def.Name}의 두 손 무기\n<color=#aaaaaa>두 손을 쓰므로 횃불 · 손 장비를 들 수 없고, 뺄 수 없습니다.{(u.CanHoldTwoHandGear ? "\n양손 장비(도끼 · 망치 …)는 이 무기 대신 들 수 있습니다." : "")}{(u.Def.CanSwitchWeapon ? $"\n전투 ▶ 무기에서 한 손 무기({u.Def.OneHandName})로 바꾸면 손이 빕니다." : "")}</color>";
                    else uiTip = $"<b>{u.WeaponName}</b> — {u.Def.Name}의 한 손 무기\n<color=#aaaaaa>클릭 · 전투 ▶ 무기: 양 손 무기({u.Def.TwoHandName})로 바꾸기</color>";
                    var ev1 = Event.current;
                    if (!native && u.Def.CanSwitchWeapon && ev1.type == EventType.MouseDown && ev1.button == 0 && GM.CanControl) { ev1.Use(); GM.ActionSystem.SwitchWeaponOf(u, false); }
                    continue;
                }
                int slot = oneHand ? 0 : i;
                string id = slot == 0 ? u.Hand1 : u.Hand2;
                var it = ItemDb.Get(id);
                bool blocked = !oneHand && i == 1 && ItemDb.Get(u.Hand1)?.Kind == ItemKind.TwoHand;
                bool canSwitch = u.Def.CanSwitchWeapon && it != null && it.IsEquip && !it.ShieldItem && !it.Torch;
                Slot(sr, it, blocked ? "(양손)" : i == 0 ? "왼손" : "오른손",
                     canSwitch ? () => GM.ActionSystem.SwitchWeaponOf(u, !u.OneHanded) : (System.Action)null, () => GM.ItemSystem.Unequip(u, slot),
                     "오른쪽 클릭: 빼기 → 아이템 카드" + (canSwitch ? $"\n왼쪽 클릭: {(u.OneHanded ? $"양손 무기({u.Def.TwoHandName})" : $"한 손 무기({u.Def.OneHandName})")}로 바꾸기" : "") +
                     (u.HandGear ? "\n<color=#aaaaaa>근접 무기 → 무기 기술 · 활 → 사격 · 지팡이 → 지팡이 공격 · 방패 → 방어 · 방패 기술</color>" : ""));
            }
            for (int i = 0; i < u.BagCap; i++)
            {
                var it = i < u.Bag.Count ? ItemDb.Get(u.Bag[i]) : null;
                var sr = new Rect(sx + (2 + i) * step, sy, s, s);
                int idx = i;
                if (it != null && it.NeedsBow)
                {
                    bool loaded = !u.UnloadedArrows.Contains(ItemDb.BaseId(it.Id));
                    Slot(sr, it, "가방", () => GM.ItemSystem.ToggleArrow(u, it), () => GM.ItemSystem.TakeOutBag(u, idx),
                         $"오른쪽 클릭: 빼기 → 아이템 카드\n왼쪽 클릭: {(loaded ? "장착 해제" : "장착")} (지금: {(loaded ? "장착 — 사격 기술로 쏠 수 있음" : "해제 — 들고만 다님")})");
                    Shadow(new Rect(sr.x, sr.yMax - 24, sr.width - 8, 20), $"{ItemDb.UsesLeft(it)}", smallR, UiTex.Yellow);
                    if (!loaded) Fill(new Rect(sr.x + 4, sr.y + 4, sr.width - 8, sr.height - 8), new Color(0f, 0f, 0f, 0.5f));
                }
                else
                Slot(sr, it, "가방", () => GM.ItemSystem.UseBagItem(u, idx), () => GM.ItemSystem.TakeOutBag(u, idx),
                     it != null && it.Grants != null ? "오른쪽 클릭: 빼기 → 아이템 카드\n왼쪽 클릭: 던지기 / 쏘기 (대상을 고른다)" : it != null && it.Keep ? "오른쪽 클릭: 빼기 → 아이템 카드" : "오른쪽 클릭: 빼기 → 아이템 카드\n왼쪽 클릭: 사용 (1회)");
            }
        }

        /// <summary>뺄 수 없는 고유 무기 칸.</summary>
        void WeaponSlot(Rect r, Unit u, bool second)
        {
            UiTex.SlotFace(r);
            string w = u.WeaponName ?? "";
            string pic = w.Contains("활") ? "i_bow" : w.Contains("지팡이") || w.Contains("성서") ? "i_staff" : w.Contains("단검") ? "i_dagger" : w.Contains("도끼") ? "i_axe" : w.Contains("망치") ? "i_warhammer" : "i_sword";
            UiSkin.Icon(r.center, pic, second ? 0.35f : 0.9f);
        }

        GUIStyle slotEmpty;
        GUIStyle SlotEmpty()
        {
            if (slotEmpty == null) { slotEmpty = new GUIStyle(tinyC); slotEmpty.normal.textColor = UiTex.Line; }
            return slotEmpty;
        }

        Rect itemSlotsRect;      // 이번 화면의 손 · 가방 칸 (가상 좌표)
        bool slotLongPressed;    // 길게 눌러 꺼낸 뒤 손을 뗄 때의 클릭은 무시

        /// <summary>마우스가 유닛 아이템 칸 위에 있는가 (오른쪽 클릭 = 꺼내기라서 선택 취소를 막는다).</summary>
        public bool PointerOverItemSlots()
        {
            var pp = TouchInput.PointerPosition();
            return pp.HasValue && itemSlotsRect.Contains(new Vector2(pp.Value.x, Screen.height - pp.Value.y) / scale);
        }

        void Slot(Rect r, ItemDef it, string empty, System.Action onClick, System.Action onTake, string action)
        {
            // 공통: 오른쪽 클릭(터치는 길게 누르기) = 빼서 아이템 카드로, 왼쪽 = 그 아이템의 동작
            var ev = Event.current;
            if (TouchInput.PressedThisFrame) slotLongPressed = false;
            bool right = ev.type == EventType.MouseDown && ev.button == 1;
            bool held = ev.type == EventType.Repaint && TouchInput.Active && TouchInput.LongPressThisFrame && !slotLongPressed;
            if (it != null && (right || held) && r.Contains(ev.mousePosition) && GM.CanControl)
            {
                if (right) ev.Use(); else slotLongPressed = true;
                onTake();
                return;
            }
            bool hover = r.Contains(Event.current.mousePosition);
            UiTex.SlotFace(r, it != null && hover);
            if (it != null) DrawItemPic(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), it, hover ? 1.15f : 1f);
            else LocGUI.Fit(new Rect(r.x + 5, r.y, r.width - 10, r.height), empty, SlotEmpty(), 9);
            if (it == null) return;
            if (hover) uiTip = ItemDb.FullDesc(it) + $"\n<color=#ffb855>{action}</color>";
            if (LocGUI.Button(r, GUIContent.none, GUIStyle.none) && GM.CanControl && Event.current.button == 0 && !slotLongPressed) onClick?.Invoke();
        }
    }
}
