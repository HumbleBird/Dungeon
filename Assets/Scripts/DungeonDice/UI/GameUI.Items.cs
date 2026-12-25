using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 아이템 UI.
    /// - 손패 자리: I 키(또는 위 버튼)로 [유닛 · 스킬 · 건물 카드] ↔ [아이템 카드]를 번갈아 본다.
    /// - 아이템 카드를 유닛에게 끌어다 놓으면 장착 (유닛을 선택해 두고 카드를 클릭해도 됨).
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
        const float ItemCardW = 112f, ItemCardH = 160f;   // 높이는 아이템 카드 틀 비율(약 0.7)에 맞춤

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

        /// <summary>손패 위의 전환 버튼.</summary>
        void DrawHandToggle()
        {
            // 전투 HUD 시안: [카드 | 아이템] 탭. 고른 쪽 = 호박색. 새 아이템이 들어오면 아이템 탭이 반짝인다
            var r = new Rect(vw / 2f - 95, vh - CardH - 12 - 72, 190, 24);   // 손패가 내려가도 탭 위치는 고정
            int n = GM.ItemSystem.ItemHand.Count;
            float flash = Mathf.Clamp01(1f - (Time.unscaledTime - itemFlashAt) / 1.2f);
            UiTex.SlotFace(r);
            var cardTab = new Rect(r.x + 3, r.y + 3, 70, r.height - 6);
            var itemTab = new Rect(cardTab.xMax, r.y + 3, r.width - 6 - 70, r.height - 6);
            UiTex.RowFace(ShowItems ? itemTab : cardTab, true);
            if (!ShowItems && flash > 0f) Fill(itemTab, new Color(UiTex.Amber.r, UiTex.Amber.g, UiTex.Amber.b, flash * 0.5f));
            LocGUI.Label(cardTab, ShowItems ? "<color=#d2c6b2>카드</color>" : "<b><color=#ffc48a>카드</color></b>", tinyC);
            LocGUI.Label(itemTab, ShowItems ? $"<b><color=#ffc48a>아이템 {n}/{ItemSystem.MaxItemHand}</color></b>" : $"<color=#d2c6b2>아이템 {n}/{ItemSystem.MaxItemHand}</color>" + (unseenItems > 0 ? $" <b><color=#ffb855>+{unseenItems}</color></b>" : ""), tinyC);
            if (r.Contains(Event.current.mousePosition)) uiTip = "카드 / 아이템 손패 전환 [I]";
            Block(r);
            if (LocGUI.Button(cardTab, GUIContent.none, GUIStyle.none) && ShowItems) ToggleItemHand();
            if (LocGUI.Button(itemTab, GUIContent.none, GUIStyle.none) && !ShowItems) ToggleItemHand();
        }

        void DrawItemHand()
        {
            var e = Event.current;
            int n = GM.ItemSystem.ItemHand.Count;
            float y = vh - ItemCardH - 12 + HandSink(true);
            Shadow(new Rect(vw / 2f - 380, vh - ItemCardH - 12 - 46, 760, 18),
                $"아이템 카드 {n}/{ItemSystem.MaxItemHand}  <color=#aaaaaa>— 유닛에게 끌어다 놓아 장착 (소모품은 바로 사용) · 카드를 누르고 유닛을 눌러도 됨 · 횃불은 아군 주변 8칸의 벽에도</color>", small, new Color(0.95f, 0.85f, 0.7f));
            if (n == 0) return;
            if (dragItem >= n) dragItem = -1;
            if (armedItem >= n) armedItem = -1;
            if (pressItem >= n) pressItem = -1;

            for (int i = 0; i < n; i++)
            {
                var it = GM.ItemSystem.ItemHand[i];
                var r = new Rect(HandLeft(n, ItemCardW, ItemCardW + CardGap) + i * (ItemCardW + CardGap), y, ItemCardW, ItemCardH);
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
                string hint = GM.ItemSystem.HoverTorchWall.HasValue ? TorchHint : target != null ? $"<color=#9fffb0>{target.Def.Name}에게 {(it.Kind != ItemKind.Consumable ? "장착" : it.Grants != null || it.Revive ? "넣기" : "사용")}</color>" : $"<color=#ff9a7a>아군 유닛{(it.Torch ? "이나 그 옆 벽" : "")} 위에 놓으세요</color>";
                Shadow(new Rect(dr.x, dr.yMax + 2, 240, 18), hint, tiny, Color.white);
            }

            if (e.rawType == EventType.MouseUp && e.button == 0 && pressItem >= 0)
            {
                if (dragItem >= 0)
                {
                    var target = DropTarget();
                    if (GM.ItemSystem.HoverTorchWall.HasValue) GM.ItemSystem.PlaceTorchCard(dragItem, GM.ItemSystem.HoverTorchWall.Value, false);
                    else if (target != null) GM.ItemSystem.EquipFromHand(target, dragItem);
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

        Unit DropTarget()
        {
            if (GM.ItemSystem.HoverTorchWall.HasValue) return null;
            var t = GM.ItemSystem.HoverTile;
            if (!t.HasValue) return null;
            var u = GM.UnitAt(t.Value);
            return u != null && u.Controllable && !u.Dead ? u : null;
        }

        /// <summary>아이템 카드: 가죽 카드 틀(CardFrames.Item) 위에 이름 · 그림 · 종류 · 설명. 금화 자리엔 아이템 색 보석.</summary>
        void DrawItemCard(Rect r, ItemDef it, bool hover)
        {
            var lay = CardFrames.Item;
            if (hover) Frame(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(1f, 0.75f, 0.4f), 2f);
            if (lay.Tex != null) GUI.DrawTexture(r, lay.Tex, ScaleMode.StretchToFill, true);
            else Fill(r, new Color(0.14f, 0.12f, 0.1f));

            var coin = CardFrames.Layout.In(r, lay.Coin);
            float g = coin.width * 0.6f;
            UiTex.Gem(new Rect(coin.center.x - g / 2, coin.center.y - g / 2, g, g), it.Color);

            var nameR = CardFrames.Layout.In(r, lay.Name);
            Shadow(new Rect(nameR.x, nameR.center.y - 9, nameR.width, 18), $"<b>{it.Name}</b>", tinyC, Color.white);
            var art = CardFrames.Layout.In(r, lay.Art);
            var pic = CardPortraits.Drawn(it.Id);
            if (pic != null) GUI.DrawTexture(art, pic, ScaleMode.ScaleAndCrop, false);
            else DrawItemIcon(art, it);
            var rib = CardFrames.Layout.In(r, lay.Ribbon);
            Shadow(new Rect(rib.x - 8, rib.center.y - 8, rib.width + 16, 16), ItemDb.KindName(it.Kind), tinyC, new Color(1f, 0.95f, 0.85f));
            var desc = CardFrames.Layout.In(r, lay.Desc);
            // 긴 설명(횃불 등)은 글자를 줄이고 아래 테두리까지 쓴다
            int fs = cardText.fontSize;
            if (it.Desc.Length > 24) cardText.fontSize = fs - 1;
            LocGUI.Label(new Rect(desc.x + 3, desc.y + 1, desc.width - 6, r.yMax - desc.y - 4), it.Desc, cardText);
            cardText.fontSize = fs;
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
        float DrawItemSlots(float y)
        {
            var u = GM.Selected;
            if (Event.current.type == EventType.Repaint) itemSlotsRect = default;
            if (u == null || u.Dead) return y;
            const float W = 280f;
            bool holds = GM.ItemSystem.CanHoldItems(u);
            float h = holds ? 84f : 26f;
            var r = new Rect(10, y + 4, W, h);
            Panel(r);
            Block(r);
            LocGUI.Label(new Rect(r.x + 10, r.y + 4, W - 20, 18), GM.ItemSystem.LightText(u.Pos, u.Team == Team.Enemy), tiny);
            if (!holds) return r.yMax;
            if (Event.current.type == EventType.Repaint) itemSlotsRect = r;

            float sx = r.x + 10, sy = r.y + 24, sw = 64f, sh = 24f;
            LocGUI.Label(new Rect(sx, sy + 3, 30, 18), "손", tiny);
            bool native = u.HandsLocked && u.Hand1 == null && u.Hand2 == null;   // 예전 저장에서 든 장비가 있으면 그것부터 보여 줌
            bool oneHand = u.FreeHands == 1;            // 무기 전환: 첫 칸은 한 손 무기, 둘째 칸이 빈 손
            for (int i = 0; i < 2 && native; i++)
            {
                // 고유 무기: 두 칸을 채우고 뺄 수 없다
                var sr = new Rect(sx + 30 + i * (sw + 4), sy, sw, sh);
                UiTex.RowFace(sr, false);
                Fill(new Rect(sr.x + 2, sr.yMax - 4, sr.width - 4, 2), new Color(0.75f, 0.62f, 0.4f, 0.8f));
                Shadow(new Rect(sr.x + 2, sr.y, sr.width - 4, sr.height), i == 0 ? u.WeaponName : "<color=#aaaaaa>(양손)</color>", tinyC, Color.white);
                if (sr.Contains(Event.current.mousePosition)) uiTip = $"<b>{u.WeaponName}</b> — {u.Def.Name}의 두 손 무기\n<color=#aaaaaa>두 손을 쓰므로 횃불 · 손 장비를 들 수 없고, 뺄 수 없습니다.{(u.CanHoldTwoHandGear ? "\n양손 장비(도끼 · 망치 …)는 이 무기 대신 들 수 있습니다." : "")}{(u.Def.CanSwitchWeapon ? $"\n전투 ▶ 무기에서 한 손 무기({u.Def.OneHandName})로 바꾸면 손이 빕니다." : "")}</color>";
            }
            for (int i = 0; i < 2 && !native; i++)
            {
                var sr = new Rect(sx + 30 + i * (sw + 4), sy, sw, sh);
                if (oneHand && i == 0)
                {
                    UiTex.RowFace(sr, false);
                    Fill(new Rect(sr.x + 2, sr.yMax - 4, sr.width - 4, 2), new Color(0.75f, 0.62f, 0.4f, 0.8f));
                    Shadow(new Rect(sr.x + 2, sr.y, sr.width - 4, sr.height), u.WeaponName, tinyC, Color.white);
                    if (sr.Contains(Event.current.mousePosition)) uiTip = $"<b>{u.WeaponName}</b> — {u.Def.Name}의 한 손 무기\n<color=#aaaaaa>클릭 · 전투 ▶ 무기: 양 손 무기({u.Def.TwoHandName})로 바꾸기</color>";
                    var ev1 = Event.current;
                    if (u.Def.CanSwitchWeapon && ev1.type == EventType.MouseDown && ev1.button == 0 && sr.Contains(ev1.mousePosition) && GM.CanControl) { ev1.Use(); GM.ActionSystem.SwitchWeaponOf(u, false); }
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
            sy += sh + 4;
            LocGUI.Label(new Rect(sx, sy + 3, 30, 18), "가방", tiny);
            for (int i = 0; i < u.BagCap; i++)
            {
                var it = i < u.Bag.Count ? ItemDb.Get(u.Bag[i]) : null;
                var sr = new Rect(sx + 30 + i * (sw + 4), sy, sw, sh);
                int idx = i;
                if (it != null && it.NeedsBow)
                {
                    bool loaded = !u.UnloadedArrows.Contains(it.Id);
                    Slot(sr, it, "빈 칸", () => GM.ItemSystem.ToggleArrow(u, it), () => GM.ItemSystem.TakeOutBag(u, idx),
                         $"오른쪽 클릭: 빼기 → 아이템 카드\n왼쪽 클릭: {(loaded ? "장착 해제" : "장착")} (지금: {(loaded ? "장착 — 사격 기술로 쏠 수 있음" : "해제 — 들고만 다님")})");
                    if (!loaded) Fill(sr, new Color(0f, 0f, 0f, 0.5f));
                }
                else
                Slot(sr, it, "빈 칸", () => GM.ItemSystem.UseBagItem(u, idx), () => GM.ItemSystem.TakeOutBag(u, idx),
                     it != null && it.Grants != null ? "오른쪽 클릭: 빼기 → 아이템 카드\n왼쪽 클릭: 던지기 / 쏘기 (대상을 고른다)" : "오른쪽 클릭: 빼기 → 아이템 카드\n왼쪽 클릭: 사용 (1회)");
            }
            return r.yMax;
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
            if (it != null)
            {
                Fill(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), new Color(it.Color.r, it.Color.g, it.Color.b, hover ? 0.38f : 0.26f));
                Fill(new Rect(r.x + 2, r.yMax - 4, r.width - 4, 2), new Color(it.Color.r, it.Color.g, it.Color.b, 0.85f));
            }
            Shadow(new Rect(r.x + 2, r.y, r.width - 4, r.height), it != null ? it.Name : $"<color=#666666>{empty}</color>", tinyC, Color.white);
            if (it == null) return;
            if (hover) uiTip = ItemDb.FullDesc(it) + $"\n<color=#ffb855>{action}</color>";
            if (LocGUI.Button(r, GUIContent.none, GUIStyle.none) && GM.CanControl && Event.current.button == 0 && !slotLongPressed) onClick?.Invoke();
        }
    }
}
