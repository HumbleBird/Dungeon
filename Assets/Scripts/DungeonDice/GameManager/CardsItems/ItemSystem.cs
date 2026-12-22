using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 아이템: 아이템 카드 손패(유닛·스킬·건물 카드와 따로) · 장착 · 소모품 사용 · 짐꾼 건네기 · 죽을 때 떨어뜨림.
    /// 광원: 횃불(유닛이 든 것 · 벽에 건 것 · 본진 제단)이 칸을 밝히고, 어두울수록 몬스터가 강해진다.
    /// </summary>
    public class ItemSystem
    {
        readonly GameManager gm;
        public ItemSystem(GameManager gm) { this.gm = gm; }

        public const int MaxItemHand = 6;
        public readonly List<ItemDef> ItemHand = new List<ItemDef>();
        public Vector2Int? HoverTile => gm.InputController.hoverTile;

        // ── 아이템 카드 얻기 ──────────────────────────────
        internal ItemDef RandomItem(System.Predicate<ItemDef> filter = null)
        {
            var w = RunConfig.Current.ItemWeights;
            float total = 0f;
            foreach (var it in ItemDb.List)
                if (filter == null || filter(it)) total += w != null && w.TryGetValue(it.Id, out var x) ? x : it.Weight;
            if (total <= 0f) return null;
            float r = Random.value * total;
            foreach (var it in ItemDb.List)
            {
                if (filter != null && !filter(it)) continue;
                r -= w != null && w.TryGetValue(it.Id, out var x) ? x : it.Weight;
                if (r <= 0f) return it;
            }
            return null;
        }

        /// <summary>카드를 얻을 때: 캠프에서 정한 확률로 아이템 카드가 대신 나온다.</summary>
        internal bool TryItemInstead(string reason)
        {
            if (Random.value * 100f >= RunConfig.Current.ItemShare) return false;
            var it = RandomItem();
            if (it == null) return false;
            GiveItemCard(it, reason);
            return true;
        }

        public void GiveItemCard(ItemDef it, string reason)
        {
            if (it == null) return;
            ItemHand.Add(it);
            gm.ui.OnItemCardAdded();
            AudioManager.Sfx(Sounds.CardDraw, 0.8f);
            gm.AddLog($"<color=#ffc070>아이템 카드 ({reason}): {it.Name}</color>  <color=#aaaaaa>(I: 아이템 카드 보기)</color>");
            while (ItemHand.Count > MaxItemHand)
            {
                var old = ItemHand[0];
                ItemHand.RemoveAt(0);
                gm.AddLog($"아이템 카드가 가득 차 가장 오래된 {old.Name}이(가) 버려졌습니다.");
            }
        }

        // ── 장착 ──────────────────────────────────────────
        internal bool CanHoldItems(Unit u) => u != null && !u.Dead && u.Controllable && !u.IsNpc;

        /// <summary>아이템 카드를 유닛에게 (끌어다 놓기 · 유닛 선택 후 클릭).</summary>
        public bool EquipFromHand(Unit u, int idx)
        {
            if (!gm.CanControl || idx < 0 || idx >= ItemHand.Count) return false;
            if (!CanHoldItems(u)) { gm.AddLog("아이템은 조종할 수 있는 아군 유닛에게만 줄 수 있습니다."); return false; }
            var it = ItemHand[idx];
            // 물약 같은 소모품: 그냥 놓으면 바로 사용, Ctrl을 누른 채 놓으면 가방에 (던지는 아이템 · 특수 화살은 늘 가방에)
            bool ctrl = UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.ctrlKey.isPressed;
            if (it.Kind == ItemKind.Consumable && it.Grants == null && !it.Revive && !ctrl)
            {
                if (!Usable(u, it)) return false;
                ItemHand.RemoveAt(idx);
                ApplyConsumable(u, it);
                return true;
            }
            if (!PutOn(u, it, true)) return false;
            ItemHand.RemoveAt(idx);
            AudioManager.Sfx(Sounds.Click, 0.7f);
            return true;
        }

        /// <summary>가방 칸 → 아이템 카드로 꺼내기.</summary>
        public void TakeOutBag(Unit u, int i)
        {
            if (!gm.CanControl || !CanHoldItems(u) || i < 0 || i >= u.Bag.Count) return;
            if (ActionSystem.ActedThisTurn(u)) { gm.AddLog($"<color=#ff9a7a>{u.Def.Name}은(는) 이번 턴에 이미 행동해서 가방에서 뺄 수 없습니다. (행동 전에만 가능)</color>"); return; }
            var it = ItemDb.Get(u.Bag[i]);
            u.Bag.RemoveAt(i);
            if (it == null) return;
            ItemHand.Add(it);
            gm.ui.OnItemCardAdded();
            gm.AddLog($"{u.Def.Name}: {it.Name}을(를) 가방에서 꺼냄 → 아이템 카드");
        }

        /// <summary>유닛에게 아이템을 넣는다. 장비 칸이 차 있으면 기존 장비는 아이템 카드로 돌아온다 (toHand) / 거절.</summary>
        internal bool PutOn(Unit u, ItemDef it, bool fromCard)
        {
            if (ActionSystem.ActedThisTurn(u))   // 장착은 행동 전에만 (주사위 굴리기까지는 가능)
            {
                gm.AddLog($"<color=#ff9a7a>{u.Def.Name}은(는) 이번 턴에 이미 행동해서 {it.Name}을(를) 장착할 수 없습니다. (행동 전에만 가능)</color>");
                if (!fromCard) ItemHand.Add(it);
                return false;
            }
            if (it.IsEquip && Database.WeaponProf(u.Def.Id, it.Category) <= 0f)
            {
                gm.AddLog($"<color=#ff9a7a>{u.Def.Name}은(는) {it.Name}을(를) 다룰 수 없습니다.</color>");
                if (!fromCard) ItemHand.Add(it);
                return false;
            }
            if (it.Kind != ItemKind.Consumable && (u.FreeHands == 0 || (u.FreeHands == 1 && it.Kind == ItemKind.TwoHand)))
            {
                gm.AddLog(u.FreeHands == 0
                    ? $"<color=#ff9a7a>{u.Def.Name}은(는) {u.WeaponName}을(를) 두 손에 들고 있어 {it.Name}을(를) 들 수 없습니다.{(u.Def.CanSwitchWeapon ? " (전투 ▶ 무기 ▶ 한 손 무기로 바꾸면 손이 빕니다)" : "")}</color>"
                    : $"<color=#ff9a7a>{u.Def.Name}은(는) 한 손에 {u.WeaponName}을(를) 들고 있어 양손 장비 {it.Name}을(를) 들 수 없습니다.</color>");
                if (!fromCard) ItemHand.Add(it);   // 건네받다 실패하면 카드로 돌아옴
                return false;
            }
            if (it.NeedsBow && !Unit.ArrowUser(u.Def.Id))
            {
                gm.AddLog($"<color=#ff9a7a>{it.Name}은(는) 궁수 · 도적 계열만 가방에 넣을 수 있습니다.</color>");
                if (!fromCard) ItemHand.Add(it);
                return false;
            }
            if (it.Kind == ItemKind.Consumable)
            {
                if (u.Bag.Count >= u.BagCap) { gm.AddLog($"{u.Def.Name}의 가방이 가득 찼습니다 ({u.BagCap}칸)."); return false; }
                u.Bag.Add(it.Id);
                gm.AddPopup(u, $"+{it.Name}", it.Color);
                gm.AddLog($"{u.Def.Name}: {it.Name}을(를) 가방에 넣음 ({u.Bag.Count}/{u.BagCap})");
                return true;
            }
            var h1 = ItemDb.Get(u.Hand1);
            var back = new List<string>();
            if (u.FreeHands == 1)
            {
                // 고유 무기를 한 손으로 든 상태: 빈 손은 하나뿐 (이미 들었으면 바꿈)
                if (u.Hand1 != null) back.Add(u.Hand1);
                if (u.Hand2 != null) back.Add(u.Hand2);
                u.Hand1 = it.Id; u.Hand2 = null;
            }
            else if (it.Kind == ItemKind.TwoHand)
            {
                if (u.Hand1 != null) back.Add(u.Hand1);
                if (u.Hand2 != null) back.Add(u.Hand2);
                u.Hand1 = it.Id; u.Hand2 = null;
            }
            else if (h1 != null && h1.Kind == ItemKind.TwoHand) { back.Add(u.Hand1); u.Hand1 = it.Id; }
            else if (u.Hand1 == null) u.Hand1 = it.Id;
            else if (u.Hand2 == null) u.Hand2 = it.Id;   // 빈 손에
            else
            {
                // 두 손이 다 찼다: 어느 손을 바꿀지 고른다 (GameUI가 창을 띄움)
                if (PendingSwap != null) ResolveSwap(-1);   // 앞서 고르던 것은 카드로
                PendingSwap = (u, it);
                gm.AddLog($"{u.Def.Name}: {it.Name}을(를) 어느 손에 들지 고르세요.");
                return true;
            }
            foreach (var b in back) { var bd = ItemDb.Get(b); if (bd != null) ItemHand.Add(bd); }
            gm.AddPopup(u, $"장착: {it.Name}", it.Color);
            gm.AddLog($"{u.Def.Name}: {it.Name} 장착" + (back.Count > 0 ? $" (내려놓은 {string.Join(", ", back.ConvertAll(b => ItemDb.Get(b)?.Name))} → 아이템 카드)" : ""));
            OnItemsChanged(u);
            return true;
        }

        /// <summary>두 손이 다 찬 유닛에 한 손 장비를 줄 때: 어느 손을 바꿀지 기다리는 중.</summary>
        internal (Unit unit, ItemDef item)? PendingSwap;

        /// <summary>바꿀 손을 골랐다 (0 왼손 · 1 오른손 · -1 취소 → 아이템 카드로 돌아감).</summary>
        public void ResolveSwap(int slot)
        {
            if (PendingSwap == null) return;
            var (u, it) = PendingSwap.Value;
            PendingSwap = null;
            if (slot < 0 || u == null || u.Dead) { ItemHand.Add(it); return; }
            string old = slot == 0 ? u.Hand1 : u.Hand2;
            if (slot == 0) u.Hand1 = it.Id; else u.Hand2 = it.Id;
            if (ItemDb.Get(old) is ItemDef od) ItemHand.Add(od);
            gm.AddPopup(u, $"장착: {it.Name}", it.Color);
            gm.AddLog($"{u.Def.Name}: {(slot == 0 ? "왼손" : "오른손")}에 {it.Name} 장착" + (old != null ? $" (내려놓은 {ItemDb.Get(old)?.Name} → 아이템 카드)" : ""));
            AudioManager.Sfx(Sounds.Click, 0.6f);
            OnItemsChanged(u);
        }

        public void Unequip(Unit u, int slot)
        {
            if (!gm.CanControl || !CanHoldItems(u)) return;
            if (ActionSystem.ActedThisTurn(u)) { gm.AddLog($"<color=#ff9a7a>{u.Def.Name}은(는) 이번 턴에 이미 행동해서 장비를 뺄 수 없습니다. (행동 전에만 가능)</color>"); return; }
            string id = slot == 0 ? u.Hand1 : u.Hand2;
            var it = ItemDb.Get(id);
            if (it == null) return;
            if (slot == 0) u.Hand1 = null; else u.Hand2 = null;   // 왼손 · 오른손 자리는 그대로
            ItemHand.Add(it);
            gm.AddLog($"{u.Def.Name}: {it.Name} 해제 → 아이템 카드");
            OnItemsChanged(u);
        }

        /// <summary>특수 화살 장착 켜기 / 끄기 (켜져 있어야 사격 기술로 나온다).</summary>
        public void ToggleArrow(Unit u, ItemDef it)
        {
            if (!gm.CanControl || !CanHoldItems(u) || it == null) return;
            bool off = !u.UnloadedArrows.Remove(it.Id);
            if (off) u.UnloadedArrows.Add(it.Id);
            gm.AddLog($"{u.Def.Name}: {it.Name} {(off ? "장착 해제" : "장착")}");
            AudioManager.Sfx(Sounds.Click, 0.6f);
        }

        /// <summary>가방의 소모품 사용 (1회).</summary>
        public void UseBagItem(Unit u, int i)
        {
            if (!gm.CanControl || !CanHoldItems(u) || i < 0 || i >= u.Bag.Count) return;
            var it = ItemDb.Get(u.Bag[i]);
            if (it != null && it.NeedsBow && u.UnloadedArrows.Contains(it.Id)) { gm.AddLog($"{it.Name}: 장착을 끈 화살입니다 (유닛 창에서 가방 칸 우클릭)."); return; }
            if (it != null && it.Grants != null)   // 던지는 아이템 · 특수 화살: 그 기술을 고른다 (대상을 찍으면 사용)
            {
                int ai = System.Array.IndexOf(u.Abilities, it.Grants);
                if (ai < 0) { gm.AddLog(it.NeedsBow ? $"{it.Name}: 활을 든 유닛만 쏠 수 있습니다." : $"{it.Name}: 지금은 쓸 수 없습니다."); return; }
                if (gm.Selected != u) gm.InputController.Select(u);
                gm.InputController.SelectAbility(ai);
                return;
            }
            if (it != null && !Usable(u, it)) return;
            u.Bag.RemoveAt(i);
            if (it == null) return;
            ApplyConsumable(u, it);
        }

        /// <summary>지금 써도 헛되지 않은가 (아니면 이유를 알려 주고 아이템을 지킨다).</summary>
        bool Usable(Unit u, ItemDef it)
        {
            string why = it.Revive ? "가방에 두면 쓰러질 때 저절로 쓰입니다."
                : it.Reroll && (!u.Rolled || u.SummonSick || u.StunnedThisTurn || ActionSystem.ActedThisTurn(u)) ? "주사위를 굴린 뒤, 행동하기 전에만 쓸 수 있습니다."
                : it.Recall && RecallSpot(u) == null ? "본진 제단 옆에 빈자리가 없습니다."
                : it.CleanseAll && !Near(u, 2, x => x.IsPlayer).Exists(x => x.Statuses.Exists(Cleansable)) ? "주변에 해제할 상태가 없습니다."
                : it.SleepBell && Near(u, 2, Sleepy).Count == 0 ? "주변 2칸에 재울 적이 없습니다." : null;
            if (why != null) gm.AddLog($"<color=#ff9a7a>{it.Name}: {why}</color>");
            return why == null;
        }

        Vector2Int? RecallSpot(Unit u) => gm.PortalUnit == null || gm.PortalUnit.Dead ? null : gm.WorldSystem.FreeSpotNear(gm.PortalUnit.Pos, 3, u.Flying);
        List<Unit> Near(Unit u, int r, System.Predicate<Unit> ok) => gm.Units.FindAll(x => !x.Dead && !x.IsBuilding && GameManager.Chebyshev(x.Pos, u.Pos) <= r && gm.Map.FloorOf(x.Pos) == gm.Map.FloorOf(u.Pos) && ok(x));
        static bool Cleansable(Status s) => s.Kind == StatusKind.Dot && s.Label != "소화" && s.Label != "저주";
        static bool Sleepy(Unit x) => x.Team == Team.Enemy && !x.Def.Boss && !x.Def.RoomBoss && !x.Def.AreaBoss;

        /// <summary>불사조 깃털: 쓰러질 순간 체력 절반으로 버틴다. 발 디딜 곳이 없으면(구멍) 듣지 않는다.</summary>
        internal bool TryRevive(Unit u)
        {
            if (!u.Controllable || !gm.Map.IsGround(u.Pos)) return false;
            int i = u.Bag.FindIndex(id => ItemDb.Get(id)?.Revive ?? false);
            if (i < 0) return false;
            var it = ItemDb.Get(u.Bag[i]);
            u.Bag.RemoveAt(i);
            u.Hp = Mathf.Max(1, u.MaxHp / 2);
            u.Statuses.RemoveAll(s => s.Kind == StatusKind.Dot && s.Label != "소화");
            Art.Vfx("vfx_holy", u.transform.position + Vector3.up * 0.3f, 0.5f, 2f, gm.root);
            gm.AddPopup(u, "부활!", it.Color, true);
            gm.AddLog($"<color=#ffb060>{u.Def.Name}: {it.Name}이(가) 타오르며 되살아났습니다! (체력 {u.Hp})</color>");
            return true;
        }

        internal int ItemReflect(Unit u) => HandSum(u, d => d.Reflect);
        internal int KillGold(Unit u) => HandSum(u, d => d.KillGold);

        /// <summary>소모품 효과 (마시기 · 붕대 · 연막).</summary>
        internal void ApplyConsumable(Unit u, ItemDef it)
        {
            AudioManager.Sfx(Sounds.Click, 0.7f);
            var parts = new List<string>();
            if (it.Heal > 0) { gm.AbilitySystem.HealUnit(u, it.Heal); parts.Add($"체력 +{it.Heal}"); }
            if (it.Mp > 0 && u.MaxMp > 0) { u.Mp = Mathf.Min(u.MaxMp, u.Mp + it.Mp); parts.Add($"MP +{it.Mp}"); }
            if (it.Ap > 0) { if (u.Rolled) u.Ap += it.Ap; else u.BonusAp += it.Ap; parts.Add($"AP +{it.Ap}"); }
            if (it.CurePoison && u.Statuses.RemoveAll(s => s.Kind == StatusKind.Dot && s.Label == "독") > 0) parts.Add("해독");
            if (it.AtkBuff > 0) { gm.AbilitySystem.ApplyEffect(new EffectDef { Kind = EffectKind.AtkBuff, Amount = it.AtkBuff, Duration = 2 }, u, u, u.Team); parts.Add($"공격 +{it.AtkBuff}"); }
            if (it.Shield > 0) { gm.AbilitySystem.ApplyEffect(new EffectDef { Kind = EffectKind.Shield, Amount = it.Shield }, u, u, u.Team); parts.Add($"보호막 +{it.Shield}"); }
            if (it.Stealth) { gm.AbilitySystem.ApplyEffect(new EffectDef { Kind = EffectKind.Stealth, Duration = 2 }, u, u, u.Team); parts.Add("은신"); }
            if (it.Reroll)
            {
                gm.SetupDice(u); gm.RollFaces();
                int before = u.Ap;
                u.Ap = Mathf.Max(u.Ap, gm.DiceValue + u.BonusApPerTurn);
                AudioManager.Sfx(Sounds.DiceLand, 0.5f);
                parts.Add($"AP {before} → {u.Ap}");
            }
            if (it.Rally)
            {
                foreach (var a in Near(u, 2, x => x.IsPlayer && !x.Def.IsWagon)) { a.Statuses.Add(new Status { Kind = StatusKind.AtkBuff, Amount = 1, Turns = 2, Label = "전투 깃발" }); a.Shield += 1; gm.AddPopup(a, "공격 +1", it.Color); }
                parts.Add("주변 아군 공격 +1");
            }
            if (it.CleanseAll) { foreach (var a in Near(u, 2, x => x.IsPlayer)) if (a.Statuses.RemoveAll(Cleansable) > 0) gm.AddPopup(a, "정화!", it.Color); parts.Add("정화"); }
            if (it.SleepBell) { foreach (var a in Near(u, 2, Sleepy)) { a.Aggro = true; gm.CombatSystem.TryStun(a, 1, "잠의 종"); } parts.Add("적 기절"); }
            if (it.Recall && RecallSpot(u) is Vector2Int to)
            {
                Art.Vfx("vfx_buff", u.transform.position, 0.35f, 1.5f, gm.root);
                gm.OrderSystem.CancelOrder(u, OrderKind.Move);
                u.Pos = to;
                u.transform.position = GameManager.GridToWorld(to);
                gm.FloorSystem.JumpCamera(to);
                gm.InteractSystem.MarkActed(u);
                gm.FogSystem.fogDirty = true; gm.FogSystem.UpdateFog(); gm.CombatSystem.synDirty = true;
                gm.InputController.ClearModes();
                parts.Add("귀환");
            }
            Art.Vfx(it.Potion ? "vfx_heal" : "vfx_buff", u.transform.position, 0.3f, 1.5f, gm.root);
            gm.StartCoroutine(ShowUsedItem(u, it));
            gm.AddPopup(u, $"{it.Name}! {string.Join(" ", parts)}", it.Color);
            gm.AddLog($"{u.Def.Name}: {it.Name} 사용 — {string.Join(", ", parts)}");
        }

        /// <summary>쓴 소모품 모델이 머리 위에 잠깐 떠올라 돈다 (8fps 스톱 모션).</summary>
        System.Collections.IEnumerator ShowUsedItem(Unit u, ItemDef it)
        {
            var t = new GameObject("UsedItem").transform;
            t.SetParent(gm.root, false);
            t.position = u.transform.position + Vector3.up * (u.VisualHeight + 0.1f);
            if (Art.SpawnModel(it.Model, t, 0.3f, 0.3f, Color.white) == null) { UnityEngine.Object.Destroy(t.gameObject); yield break; }
            var start = t.position;
            for (int f = 0; f < 9 && t != null; f++)
            {
                t.position = start + Vector3.up * (f * 0.04f);
                t.rotation = Quaternion.Euler(0f, f * 40f, 0f);
                yield return new WaitForSeconds(1f / ModelAnimator.Fps);
            }
            if (t != null) UnityEngine.Object.Destroy(t.gameObject);
        }

        // ── 던전 짐꾼: 옆 아군에게 건네기 ─────────────────
        public bool CanHandOff(Unit u) => u != null && u.Def.Id == "porter" && CanHoldItems(u);

        /// <summary>짐꾼이 아이템 하나를 옆(대각 포함) 아군에게 건넨다. 받을 자리가 있는 아군 중 짐이 가장 적은 쪽.</summary>
        public void HandOff(Unit u, bool fromBag, int i)
        {
            if (!gm.CanControl || !CanHandOff(u)) return;
            string id = fromBag ? (i < u.Bag.Count ? u.Bag[i] : null) : (i == 0 ? u.Hand1 : u.Hand2);
            var it = ItemDb.Get(id);
            if (it == null) return;
            Unit best = null; int bestLoad = int.MaxValue;
            foreach (var o in gm.Units)
            {
                if (o == u || !CanHoldItems(o) || GameManager.Chebyshev(o.Pos, u.Pos) > 1 || gm.Map.FloorOf(o.Pos) != gm.Map.FloorOf(u.Pos)) continue;
                if (it.Kind != ItemKind.Consumable && (o.FreeHands == 0 || (o.FreeHands == 1 && it.Kind == ItemKind.TwoHand))) continue;
                bool room = it.Kind == ItemKind.Consumable ? o.Bag.Count < o.BagCap
                    : o.FreeHands == 1 ? o.Hand1 == null   // 한 손 무기 상태: 빈 손 하나
                    : it.Kind == ItemKind.TwoHand ? o.Hand1 == null && o.Hand2 == null
                    : o.Hand1 == null || (o.Hand2 == null && ItemDb.Get(o.Hand1)?.Kind == ItemKind.OneHand);
                if (!room) continue;
                int load = o.Bag.Count + (o.Hand1 != null ? 1 : 0) + (o.Hand2 != null ? 1 : 0);
                if (load < bestLoad) { best = o; bestLoad = load; }
            }
            if (best == null) { gm.AddLog("옆에 받을 자리가 있는 아군이 없습니다 (대각선 포함 1칸)."); return; }
            if (fromBag) u.Bag.RemoveAt(i);
            else if (i == 0) u.Hand1 = null;
            else u.Hand2 = null;
            OnItemsChanged(u);
            PutOn(best, it, false);
            gm.AddLog($"{u.Def.Name} → {best.Def.Name}: {it.Name} 건넴");
        }

        // ── 횃불길: 횃불(벽 횃불 · 본진 제단)이 밝힌 곳으로 순간이동 ──
        public const int TorchTravelAp = 2;
        public bool TorchTravelMode { get; internal set; }

        /// <summary>갈 수 있는 칸: 횃불 바로 옆(밝기 75 이상)의 탐험한 빈 바닥. 지금 자리 근처(2칸)는 뺀다.</summary>
        internal List<Vector2Int> TorchTravelTargets(Unit u)
        {
            var res = new List<Vector2Int>();
            if (u == null || gm.Map == null) return res;
            var srcs = new List<Vector2Int>(gm.Map.WallTorches.Keys);
            if (gm.PortalUnit != null && !gm.PortalUnit.Dead) srcs.Add(gm.PortalUnit.Pos);
            var seen = new HashSet<Vector2Int>();
            int uf = gm.Map.FloorOf(u.Pos);
            foreach (var s in srcs)
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    var p = new Vector2Int(s.x + dx, s.y + dy);
                    if (!seen.Add(p) || !gm.Map.InBounds(p) || gm.Map.FloorOf(p) != gm.Map.FloorOf(s)) continue;
                    if (gm.Map.FloorOf(p) == uf && GameManager.Chebyshev(p, u.Pos) <= 2) continue;
                    if (!gm.Map.IsGround(p) || !gm.FogSystem.IsExplored(p) || !gm.AbilitySystem.IsFreeTile(p) || gm.UnitAtLayer(p, false) != null) continue;
                    res.Add(p);
                }
            return res;
        }

        public bool CanTorchTravel(Unit u, out string why)
        {
            why = null;
            if (u == null || !u.Controllable || u.IsBuilding) { why = "유닛을 고르세요"; return false; }
            if (!gm.ActionSystem.CanCommand(u)) { why = "지금은 명령할 수 없음"; return false; }
            if (u.Ap < TorchTravelAp) { why = $"AP {TorchTravelAp} 필요"; return false; }
            if (TorchTravelTargets(u).Count == 0) { why = "갈 수 있는 횃불이 없음 (벽 횃불을 걸거나 탐험한 곳의 횃불 옆이 비어 있어야 함)"; return false; }
            return true;
        }

        public void BeginTorchTravel()
        {
            var u = gm.Selected;
            if (!CanTorchTravel(u, out var why)) { gm.AddLog($"횃불길 불가: {why}"); return; }
            gm.InputController.ClearModes();
            TorchTravelMode = true;
            gm.AddLog("횃불길: 밝게 표시된 횃불 옆 칸을 클릭하세요. (우클릭 취소)");
        }

        internal void TryTorchTravelAt(Vector2Int p)
        {
            var u = gm.Selected;
            if (u != null && TorchTravelTargets(u).Contains(p))
            {
                TorchTravelMode = false;
                gm.StartCoroutine(gm.InputController.PlayerAction(TorchTravel(u, p)));
                return;
            }
            gm.AddLog("횃불 옆의 표시된 칸을 클릭하세요. (우클릭 취소)");
        }

        internal IEnumerator TorchTravel(Unit u, Vector2Int to)
        {
            TorchTravelMode = false;
            u.Ap -= TorchTravelAp;
            u.ActionsThisTurn.Add("횃불길");
            gm.InteractSystem.MarkActed(u);
            gm.OrderSystem.CancelOrder(u, OrderKind.Move);
            Art.Vfx("vfx_buff", u.transform.position, 0.35f, 1.5f, gm.root);
            AudioManager.Sfx(Sounds.Click, 0.6f);
            var start = u.transform.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.25f) { u.transform.position = start + Vector3.up * (t * 0.6f); yield return null; }
            int fromFloor = gm.Map.FloorOf(u.Pos);
            u.Pos = to;
            u.transform.position = GameManager.GridToWorld(to);
            gm.FloorSystem.JumpCamera(to);
            Art.Vfx("vfx_buff", u.transform.position, 0.35f, 1.5f, gm.root);
            gm.AddPopup(u, "횃불길!", new Color(1f, 0.75f, 0.35f));
            gm.AddLog($"{u.Def.Name}: 횃불길로 이동" + (gm.Map.FloorOf(to) != fromFloor ? $" ({gm.Map.FloorName(gm.Map.FloorOf(to))})" : "") + $" (AP {TorchTravelAp})");
            gm.FogSystem.fogDirty = true; gm.FogSystem.UpdateFog(); gm.CombatSystem.synDirty = true;
            gm.OnEnterTile(u, to);
            yield return new WaitForSeconds(0.15f);
        }

        internal bool HoldsBlunt(Unit u) => (ItemDb.Get(u.Hand1)?.Blunt ?? false) || (ItemDb.Get(u.Hand2)?.Blunt ?? false);

        /// <summary>든 무기의 직업 숙련 배율 (가장 낮은 것). 0.5면 공격력 절반, 1.25(전문)면 공격력 +1.</summary>
        internal float WeaponMult(Unit u)
        {
            float m = 1f; bool expert = false;
            foreach (var id in new[] { u.Hand1, u.Hand2 })
            {
                if (!(ItemDb.Get(id) is ItemDef d) || d.Category == WeaponCat.None || d.Category == WeaponCat.Shield) continue;
                if (u.Def.StartHands != null && System.Array.IndexOf(u.Def.StartHands, id) >= 0) continue;   // 자기 고유 무기
                float p = Database.WeaponProf(u.Def.Id, d.Category);
                if (p > 1f) expert = true; else m = Mathf.Min(m, p);
            }
            return m < 1f ? m : expert ? 1.25f : 1f;
        }

        public int ItemAtk(Unit u) => HandAtk(u, u.Hand1) + HandAtk(u, u.Hand2);
        // 자기 고유 무기(전사의 두손 검 …)의 공격력은 유닛 기본 공격력에 이미 들어 있다
        int HandAtk(Unit u, string id) => ItemDb.Get(id) is ItemDef d && (u.Def.StartHands == null || System.Array.IndexOf(u.Def.StartHands, id) < 0) ? d.Atk : 0;
        int HandSum(Unit u, System.Func<ItemDef, int> f) => (ItemDb.Get(u?.Hand1) is ItemDef a ? f(a) : 0) + (ItemDb.Get(u?.Hand2) is ItemDef b ? f(b) : 0);
        public int ItemCrit(Unit u) => HandSum(u, d => d.Crit);
        public int ItemStun(Unit u) => HandSum(u, d => d.Stun);

        /// <summary>장비 특수 효과: 공격이 맞았을 때 (흡혈 · 독).</summary>
        internal void OnHit(Unit caster, Unit target, int dmg)
        {
            if (caster == null || caster.Dead || dmg <= 0 || target == null || target.IsBuilding) return;
            int steal = HandSum(caster, d => d.Lifesteal), poison = HandSum(caster, d => d.PoisonHit);
            if (steal > 0 && caster.Hp < caster.MaxHp) gm.AbilitySystem.HealUnit(caster, steal);
            if (poison > 0 && !target.Dead) target.Statuses.Add(new Status { Kind = StatusKind.Dot, Amount = poison, Turns = 2, Label = "독" });
        }
        public int ItemDef(Unit u) => (ItemDb.Get(u.Hand1)?.Def ?? 0) + (ItemDb.Get(u.Hand2)?.Def ?? 0) + (u.Def.Id == "knight" && u.HoldsShield && u.HandGear ? 1 : 0);   // 기사는 방패를 들면 방어 +1 더

        internal void OnItemsChanged(Unit u) { SyncHeldTorch(u); if (u.Def.StartHands != null) u.ApplyWeaponVisual(); }

        // ── 죽으면 떨어뜨림 ───────────────────────────────
        internal void DropItemsOnDeath(Unit u)
        {
            var ids = new List<string>(u.Bag);
            if (u.Hand1 != null) ids.Add(u.Hand1);
            if (u.Hand2 != null) ids.Add(u.Hand2);
            if (u.StashedHands != null) foreach (var s in u.StashedHands) if (s != null) ids.Add(s);
            u.Bag.Clear(); u.Hand1 = u.Hand2 = null; u.StashedHands = null;
            SyncHeldTorch(u);
            if (u.IsPlayer && !u.IsBuilding)   // 아군이 죽으면 장비와 가방은 아이템 카드로 돌아온다
            {
                var back = new List<string>();
                foreach (var id in ids) if (ItemDb.Get(id) is ItemDef bd && (u.Def.StartHands == null || System.Array.IndexOf(u.Def.StartHands, id) < 0)) { ItemHand.Add(bd); back.Add(bd.Name); }
                if (back.Count > 0) { gm.ui.OnItemCardAdded(); gm.AddLog($"{u.Def.Name}이(가) 들고 있던 {string.Join(", ", back)}을(를) 아이템 카드로 회수했습니다."); }
                return;
            }
            if (ids.Count == 0) return;
            var names = new List<string>();
            var from = u.transform.position + Vector3.up * (u.VisualHeight * 0.6f);
            for (int i = 0; i < ids.Count; i++)
            {
                var it = ItemDb.Get(ids[i]);
                if (it == null) continue;
                names.Add(it.Name);
                gm.StartCoroutine(DropFx(it, from, i, ids.Count));
            }
            gm.AddLog($"<color=#aaaaaa>{u.Def.Name}이(가) 들고 있던 {string.Join(", ", names)}이(가) 떨어져 사라졌습니다.</color>");
        }

        internal IEnumerator DropFx(ItemDef it, Vector3 from, int i, int n)
        {
            float ang = (i + 0.5f) / n * Mathf.PI * 2f + Random.Range(-0.3f, 0.3f);
            var land = new Vector3(from.x + Mathf.Cos(ang) * 0.45f, GameManager.FloorY + 0.05f, from.z + Mathf.Sin(ang) * 0.45f);
            var go = it.Potion
                ? Gfx.Prim(PrimitiveType.Sphere, gm.root, from, new Vector3(0.14f, 0.18f, 0.14f), it.Color, false, 0.6f, "DropPotion")
                : Gfx.Prim(PrimitiveType.Cube, gm.root, from, it.Kind == ItemKind.Consumable ? Vector3.one * 0.12f : new Vector3(0.06f, 0.06f, 0.4f), it.Color, false, it.Torch ? 2f : 0f, "DropItem");
            float t = 0f, dur = 0.45f;
            while (t < dur && go != null)
            {
                t += Time.deltaTime;
                float k = t / dur;
                go.transform.position = Vector3.Lerp(from, land, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.5f;
                go.transform.Rotate(380f * Time.deltaTime, 200f * Time.deltaTime, 0f);
                yield return null;
            }
            if (go == null) yield break;
            if (it.Potion)
            {
                // 유리병이 깨진다: 파편이 튀고 물약이 바닥에 번졌다가 스며든다
                UnityEngine.Object.Destroy(go);
                AudioManager.Sfx(Sounds.CardShatter, 0.5f);
                var shards = new List<(GameObject g, Vector3 v)>();
                for (int s = 0; s < 7; s++)
                {
                    var sh = Gfx.Prim(PrimitiveType.Cube, gm.root, land + Vector3.up * 0.05f, Vector3.one * Random.Range(0.03f, 0.06f),
                        Color.Lerp(it.Color, Color.white, 0.5f), false, 0.4f, "Shard");
                    float a = Random.value * Mathf.PI * 2f;
                    shards.Add((sh, new Vector3(Mathf.Cos(a), Random.Range(1.2f, 2.2f), Mathf.Sin(a)) * Random.Range(0.8f, 1.5f)));
                }
                var splash = Gfx.Prim(PrimitiveType.Cylinder, gm.root, land, new Vector3(0.1f, 0.005f, 0.1f), it.Color, false, 0.5f, "Splash");
                float st = 0f;
                while (st < 1.6f)
                {
                    st += Time.deltaTime;
                    for (int s = 0; s < shards.Count; s++)
                    {
                        var (g, v) = shards[s];
                        if (g == null) continue;
                        v += Vector3.down * 6f * Time.deltaTime;
                        var p = g.transform.position + v * Time.deltaTime;
                        if (p.y < GameManager.FloorY + 0.02f) { p.y = GameManager.FloorY + 0.02f; v = new Vector3(v.x * 0.4f, -v.y * 0.25f, v.z * 0.4f); }
                        g.transform.position = p;
                        g.transform.Rotate(500f * Time.deltaTime, 300f * Time.deltaTime, 0f);
                        shards[s] = (g, v);
                    }
                    float grow = Mathf.Clamp01(st / 0.35f);
                    if (splash != null) splash.transform.localScale = new Vector3(Mathf.Lerp(0.1f, 0.55f, grow), 0.005f, Mathf.Lerp(0.1f, 0.45f, grow)) * (st > 1f ? Mathf.Max(0.01f, 1f - (st - 1f) / 0.6f) : 1f);
                    yield return null;
                }
                foreach (var (g, _) in shards) if (g != null) UnityEngine.Object.Destroy(g);
                if (splash != null) UnityEngine.Object.Destroy(splash);
                yield break;
            }
            // 그 밖: 바닥에 잠깐 놓였다가 가라앉으며 사라짐
            go.transform.position = land;
            go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            yield return new WaitForSeconds(0.9f);
            float ft = 0f;
            var s0 = go.transform.localScale;
            while (ft < 0.6f && go != null)
            {
                ft += Time.deltaTime;
                go.transform.localScale = s0 * (1f - ft / 0.6f);
                go.transform.position = land + Vector3.down * ft * 0.1f;
                yield return null;
            }
            if (go != null) UnityEngine.Object.Destroy(go);
        }

        // ── 광원 ──────────────────────────────────────────
        internal readonly List<Vector2Int> lightSrc = new List<Vector2Int>();
        internal int lightFrame = -1;

        internal void CollectLights()
        {
            if (lightFrame == Time.frameCount) return;
            lightFrame = Time.frameCount;
            lightSrc.Clear();
            if (gm.Map == null) return;
            if (gm.PortalUnit != null && !gm.PortalUnit.Dead) lightSrc.Add(gm.PortalUnit.Pos);   // 본진 제단의 횃불
            foreach (var kv in gm.Map.WallTorches) lightSrc.Add(kv.Key);
            foreach (var u in gm.Units) if (!u.Dead && u.HasTorch) lightSrc.Add(u.Pos);
        }

        /// <summary>
        /// 칸의 광원 (0~100). 횃불 칸 100, 1칸 멀어질 때마다 -25. 둘 이상이 겹치면 합의 80% (최대 100).
        /// 횃불이 닿지 않는 곳은 GenTuning.LightAmbient (기본 50).
        /// </summary>
        public int LightAt(Vector2Int p)
        {
            if (gm.Map == null) return GenTuning.LightAmbient;
            CollectLights();
            int f = gm.Map.FloorOf(p);
            int n = 0, sum = 0, best = 0;
            foreach (var s in lightSrc)
            {
                if (gm.Map.FloorOf(s) != f) continue;
                int v = 100 - 25 * GameManager.Chebyshev(s, p);
                if (v <= 0) continue;
                n++; sum += v; best = Mathf.Max(best, v);
            }
            int lit = n == 0 ? 0 : n == 1 ? best : Mathf.Min(100, Mathf.RoundToInt(sum * 0.8f));
            return Mathf.Max(GenTuning.LightAmbient, lit);
        }

        /// <summary>-1(밝음, 광원 100) ~ +1(어둠, 광원 0). 50이면 0.</summary>
        internal float DarkFactor(Vector2Int p) => Mathf.Clamp((50f - LightAt(p)) / 50f, -1f, 1f);

        internal bool LightAffects(Unit u) => u != null && u.Team == Team.Enemy && !u.IsBuilding && !u.IsObstacle;

        internal int LightAtkMod(Unit u, int atk) => LightAffects(u) ? Mathf.RoundToInt(atk * DarkFactor(u.Pos) * GenTuning.LightPower / 100f) : 0;
        internal int LightDefMod(Unit u) => LightAffects(u) ? Mathf.RoundToInt(DarkFactor(u.Pos) * GenTuning.LightDef) : 0;

        public string LightText(Vector2Int p, bool forEnemy)
        {
            int l = LightAt(p);
            float f = Mathf.Clamp((50f - l) / 50f, -1f, 1f);
            int pct = Mathf.RoundToInt(f * GenTuning.LightPower);
            string col = l >= 75 ? "ffe08a" : l >= 50 ? "cccccc" : l >= 25 ? "9a9ab8" : "8070a0";
            string eff = pct == 0 ? "몬스터 보통" : pct > 0 ? $"몬스터 공격 +{pct}%" : $"몬스터 공격 {pct}%";
            return $"<color=#{col}>광원 {l}</color> <color=#aaaaaa>({eff})</color>";
        }

        /// <summary>횃불 빛(반경 3칸)이 닿는 칸인가.</summary>
        public bool IsTorchLit(Vector2Int p)
        {
            if (gm.Map == null) return false;
            CollectLights();
            int f = gm.Map.FloorOf(p);
            foreach (var s in lightSrc) if (gm.Map.FloorOf(s) == f && GameManager.Chebyshev(s, p) <= FogSystem.TorchSight) return true;
            return false;
        }

        /// <summary>
        /// 어둠 속 이동(도착 칸이 횃불 빛 밖)은 한 턴에 한 번뿐.
        /// 이번 이동의 최종 목적지가 횃불이 있는 곳(횃불 빛 안 · 버려진 횃불 칸)이면 다시 이동할 수 있다.
        /// </summary>
        internal void DarkMoveCheck(Unit u, Vector2Int dest)
        {
            if (u.HasTorch || IsTorchLit(dest) || (gm.Map.Items.TryGetValue(dest, out var it) && it == ItemType.Torch)) return;
            u.MoveSpent = true;
            gm.AddLog($"<color=#9a9ab8>{u.Def.Name}: 어둠 속 이동 — 이번 턴엔 더 이동할 수 없습니다.</color>");
        }

        // ── 횃불 외형 ─────────────────────────────────────
        internal void SyncHeldTorches()
        {
            foreach (var u in gm.Units) if (u.HasTorch != (u.HeldTorchFx != null)) SyncHeldTorch(u);
        }

        internal void SyncHeldTorch(Unit u)
        {
            bool want = !u.Dead && u.HasTorch;
            if (!want)
            {
                if (u.HeldTorchFx != null) UnityEngine.Object.Destroy(u.HeldTorchFx);
                u.HeldTorchFx = null;
                if (u.Anim != null) u.Anim.SetHold(null, 0f);
                return;
            }
            if (u.HeldTorchFx != null) return;
            var t = new GameObject("HeldTorch").transform;
            t.SetParent(u.Anim != null ? u.Anim.transform : u.transform, false);
            t.localPosition = new Vector3(0f, u.VisualHeight * 0.6f, 0f);
            // 손에 든 횃불 (VARCO): 키의 절반 길이, 아래에서 30% 지점을 쥔다. 휴머노이드가 아니면 빛만
            float len = Mathf.Clamp(u.VisualHeight * 0.5f, 0.35f, 0.7f);
            float tip = 0f;
            if (u.Anim != null && Art.SpawnModel("m_torch", t, len, 0f, Color.white) is GameObject tm)
            {
                if (u.Anim.SetHold(t, len * 0.3f)) tip = len;
                else UnityEngine.Object.Destroy(tm);
            }
            var l = Gfx.PointLight(t, Vector3.up * tip, new Color(1f, 0.6f, 0.3f), 4.6f, 3.2f);
            t.gameObject.AddComponent<TorchFlicker>().Target = l;
            if (tip > 0f) Art.Vfx("vfx_fire_small", t.position + t.up * tip, 0.12f, 0f, t);
            u.HeldTorchFx = t.gameObject;
        }

        // ── 벽 횃불: 걸기 · 회수 ──────────────────────────
        /// <summary>가리키고 있는, 횃불을 걸 수 있는 벽 (횃불 카드를 들고 있을 때만).</summary>
        public Vector2Int? HoverTorchWall { get; internal set; }
        internal Vector2Int? hoverWallTorch;   // 가리키고 있는 벽 횃불 (바닥 칸)
        internal float swallowClickUntil;      // 횃불을 건 그 클릭이 손을 뗄 때 다른 명령(회수 · 이동)이 되지 않게

        /// <summary>유닛이 주변 8칸의 벽 w에 횃불을 걸면 횃불이 달릴 바닥 칸 (벽의 방 쪽 면). 못 걸면 null.</summary>
        internal Vector2Int? TorchFloorFor(Unit u, Vector2Int w)
        {
            if (!CanHoldItems(u) || !gm.Map.InBounds(w) || GameManager.Chebyshev(w, u.Pos) != 1 || gm.Map.Get(w) != TileType.Wall || gm.Map.FloorOf(w) != gm.Map.FloorOf(u.Pos)) return null;
            Vector2Int? best = null;
            foreach (var d in BoardBuilder.Dirs)
            {
                var f = w - d;
                if (!gm.Map.IsWalkable(f) || GameManager.Chebyshev(f, u.Pos) > 1 || gm.Map.WallTorches.ContainsKey(f)) continue;
                if (!best.HasValue || GameManager.Manhattan(f, u.Pos) < GameManager.Manhattan(best.Value, u.Pos)) best = f;
            }
            return best;
        }

        /// <summary>이 유닛이 횃불을 걸 수 있는 벽과 바닥 칸 (바로 옆 벽 먼저, 그다음 대각선).</summary>
        internal IEnumerable<(Vector2Int wall, Vector2Int floor)> TorchSpots(Unit u)
        {
            for (int reach = 1; reach <= 2; reach++)
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (Mathf.Abs(dx) + Mathf.Abs(dy) != reach) continue;
                var w = u.Pos + new Vector2Int(dx, dy);
                var f = TorchFloorFor(u, w);
                if (f.HasValue) yield return (w, f.Value);
            }
        }

        /// <summary>들고 있는 횃불을 걸 자리 (원형 메뉴).</summary>
        internal bool HeldTorchSpot(Unit u, out (Vector2Int wall, Vector2Int floor) spot)
        {
            spot = default;
            if (u == null || !u.HasTorch) return false;
            foreach (var s in TorchSpots(u)) { spot = s; return true; }
            return false;
        }

        internal void PlaceWallTorch(Unit u)
        {
            if (!gm.CanControl || !HeldTorchSpot(u, out var s)) return;
            // 들고 있던 횃불을 쓴다
            if (ItemDb.Get(u.Hand2)?.Torch == true) u.Hand2 = null;
            else if (ItemDb.Get(u.Hand1)?.Torch == true) { u.Hand1 = u.Hand2; u.Hand2 = null; }
            else return;
            OnItemsChanged(u);
            HangTorch(u, s.wall, s.floor);
            gm.OrderSystem.RadialPage = "root";
        }

        /// <summary>횃불 카드를 벽에 바로 건다 (끌어다 놓기 · 카드를 누르고 벽 클릭). 주변 8칸에 아군이 있어야 한다.</summary>
        public bool PlaceTorchCard(int idx, Vector2Int wall, bool clicked)
        {
            if (!gm.CanControl || idx < 0 || idx >= ItemHand.Count || !ItemHand[idx].Torch) return false;
            Unit by = null;
            if (gm.Selected != null && TorchFloorFor(gm.Selected, wall).HasValue) by = gm.Selected;
            else by = gm.Units.Find(u => TorchFloorFor(u, wall).HasValue);
            if (by == null) return false;
            ItemHand.RemoveAt(idx);
            HangTorch(by, wall, TorchFloorFor(by, wall).Value);
            if (clicked) swallowClickUntil = Time.unscaledTime + 1.5f;
            return true;
        }

        internal void HangTorch(Unit u, Vector2Int wall, Vector2Int floor)
        {
            gm.Map.WallTorches[floor] = wall - floor;
            BuildWallTorch(floor, wall - floor);
            AudioManager.Sfx(Sounds.Click, 0.7f);
            gm.AddPopup(u, "횃불 설치!", new Color(1f, 0.7f, 0.3f));
            gm.AddLog($"{u.Def.Name}: 벽에 횃불을 걸었습니다 (그 칸 광원 100, 1칸마다 -25).");
        }

        /// <summary>이 유닛 주변 8칸(자기 칸 포함)의 벽 횃불 (바닥 칸). 없으면 null.</summary>
        internal Vector2Int? TorchInReach(Unit u)
        {
            if (!CanHoldItems(u)) return null;
            foreach (var f in gm.Map.WallTorches.Keys)
                if (GameManager.Chebyshev(f, u.Pos) <= 1 && gm.Map.FloorOf(f) == gm.Map.FloorOf(u.Pos)) return f;
            return null;
        }

        internal Unit TorchTaker(Vector2Int floor) =>
            gm.Units.Find(u => CanHoldItems(u) && GameManager.Chebyshev(floor, u.Pos) <= 1 && gm.Map.FloorOf(floor) == gm.Map.FloorOf(u.Pos));

        /// <summary>벽 횃불을 떼어 아이템 카드로.</summary>
        internal void TakeWallTorch(Vector2Int floor)
        {
            var u = TorchTaker(floor);
            if (!gm.CanControl || u == null || !gm.Map.WallTorches.ContainsKey(floor)) return;
            if (ItemHand.Count >= MaxItemHand) { gm.AddLog($"<color=#ff9a7a>아이템 카드가 가득 차서({MaxItemHand}장) 횃불을 회수할 수 없습니다.</color>"); return; }
            gm.Map.WallTorches.Remove(floor);
            var old = gm.FloorSystem.CellOf(floor)?.Find("WallTorch");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            gm.AddPopup(u, "횃불 회수!", new Color(1f, 0.7f, 0.3f));
            GiveItemCard(ItemDb.Get("i_torch"), "횃불 회수");
        }

        /// <summary>마우스가 가리키는 것: 횃불 카드를 들었으면 걸 수 있는 벽, 아니면 이미 걸린 횃불. (벽은 높이가 있어 바닥 칸으로는 고를 수 없다)</summary>
        internal void PickTorch(Ray ray)
        {
            float best = float.MaxValue;
            if (gm.ui.HoldingTorch)
            {
                var back = Quaternion.Euler(0f, gm.BoardBuilder.camYaw, 0f) * Vector3.forward;
                foreach (var u in gm.Units)
                {
                    if (!CanHoldItems(u)) continue;
                    foreach (var s in TorchSpots(u))
                    {
                        // 카메라 앞쪽 벽은 낮게 그려진다 (ApplyWallVisibility와 같은 기준)
                        float h = Vector3.Dot(BoardBuilder.WorldDir(s.floor - s.wall), back) > 0.1f ? BoardBuilder.LowWallHeight : BoardBuilder.WallHeight;
                        if (new Bounds(BoardBuilder.CellCenter(s.wall) + Vector3.up * (h / 2f), new Vector3(1f, h, 1f)).IntersectRay(ray, out float k) && k < best) { best = k; HoverTorchWall = s.wall; }
                    }
                }
            }
            else if (gm.CanControl && gm.InputController.SelectedCard < 0 && gm.InputController.SelectedAbility < 0 && !gm.OrderSystem.DisarmMode && !gm.InteractSystem.PushMode && !gm.DevTools.DevKillMode && !gm.DevTools.DevTeleportMode && gm.InteractSystem.DevSpawnDef == null && gm.DevTools.DevPlace == DevPlaceKind.None)
                foreach (var kv in gm.Map.WallTorches)
                {
                    if (!gm.FogSystem.IsExplored(kv.Key)) continue;
                    var at = BoardBuilder.CellCenter(kv.Key) + BoardBuilder.WorldDir(kv.Value) * 0.36f + Vector3.up * (GameManager.FloorY + 0.85f);
                    if (new Bounds(at, new Vector3(0.3f, 0.65f, 0.3f)).IntersectRay(ray, out float k) && k < best) { best = k; hoverWallTorch = kv.Key; }
                }
        }

        internal void BuildWallTorch(Vector2Int p, Vector2Int d)
        {
            var cell = gm.FloorSystem.CellOf(p);
            if (cell == null) return;
            var old = cell.Find("WallTorch");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            var wd = BoardBuilder.WorldDir(d);
            var torch = new GameObject("WallTorch").transform;
            torch.SetParent(cell, false);
            torch.localPosition = wd * (0.5f - BoardBuilder.WallThickness / 2f - 0.04f) + Vector3.up * (GameManager.FloorY + 0.7f);
            torch.localRotation = Quaternion.LookRotation(-wd);
            Vector3 flamePos;
            var model = Art.SpawnModel("m_torch", torch, 0.5f, 0.3f, Color.white);
            if (model != null) flamePos = BoardBuilder.TorchTip(model);
            else
            {
                Gfx.Prim(PrimitiveType.Cube, torch, new Vector3(0, 0.15f, 0.05f), new Vector3(0.06f, 0.3f, 0.06f), new Color(0.3f, 0.2f, 0.1f), false);
                flamePos = torch.position + Vector3.up * 0.32f - wd * 0.05f;
            }
            if (Art.Vfx("vfx_fire_small", flamePos, 0.18f, 0f, torch) == null)
                Gfx.Prim(PrimitiveType.Sphere, torch, torch.InverseTransformPoint(flamePos), Vector3.one * 0.08f, new Color(1f, 0.55f, 0.15f), false, 4f, "Flame");
            var l = Gfx.PointLight(torch, torch.InverseTransformPoint(flamePos) + Vector3.forward * 0.25f, new Color(1f, 0.58f, 0.28f), 5.5f, 3f);
            torch.gameObject.AddComponent<TorchFlicker>().Target = l;
        }

        /// <summary>본진 제단 옆에 기본으로 서 있는 횃불 기둥.</summary>
        internal void BuildAltarTorch()
        {
            var cell = gm.FloorSystem.CellOf(gm.Map.Portal);
            if (cell == null) return;
            var old = cell.Find("AltarTorch");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            var t = new GameObject("AltarTorch").transform;
            t.SetParent(cell, false);
            t.localPosition = new Vector3(0.38f, GameManager.FloorY, 0.38f);
            Gfx.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.45f, 0), new Vector3(0.07f, 0.45f, 0.07f), new Color(0.3f, 0.2f, 0.1f), false, 0f, "Post");
            Gfx.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.92f, 0), new Vector3(0.16f, 0.05f, 0.16f), new Color(0.25f, 0.22f, 0.2f), false, 0f, "Bowl");
            var flame = t.TransformPoint(new Vector3(0, 1.02f, 0));
            if (Art.Vfx("vfx_fire_small", flame, 0.22f, 0f, t) == null)
                Gfx.Prim(PrimitiveType.Sphere, t, new Vector3(0, 1.02f, 0), Vector3.one * 0.12f, new Color(1f, 0.55f, 0.15f), false, 4f, "Flame");
            var l = Gfx.PointLight(t, new Vector3(0, 1.2f, 0), new Color(1f, 0.6f, 0.3f), 6f, 3.4f);
            t.gameObject.AddComponent<TorchFlicker>().Target = l;
        }

        /// <summary>판을 지을 때 / 불러올 때: 제단 횃불 · 벽 횃불.</summary>
        internal void BuildLightExtras()
        {
            BuildAltarTorch();
            foreach (var kv in gm.Map.WallTorches) BuildWallTorch(kv.Key, kv.Value);
        }

        /// <summary>새 판: 맵 곳곳에 버려진 횃불.</summary>
        internal void ScatterTorches()
        {
            for (int i = 0; i < GenTuning.TorchPickups; i++)
            {
                var p = gm.RunEventSystem.RandomRoomTile(0.08f, 0.97f);
                if (!p.HasValue) break;
                gm.Map.Items[p.Value] = ItemType.Torch;
                gm.BoardBuilder.BuildItem(p.Value, ItemType.Torch);
            }
            // 벽에 원래 걸려 있는 횃불: 층마다 1개쯤 (적게). 방 벽가의 빈 바닥 옆 벽에
            int hang = Mathf.Max(2, gm.Map.FloorCount + 1), tries = 0;
            var dirs = new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
            while (hang > 0 && tries++ < 200)
            {
                var p = gm.RunEventSystem.RandomRoomTile(0.15f, 0.97f);
                if (!p.HasValue) break;
                var f = p.Value;
                if (gm.Map.WallTorches.ContainsKey(f) || gm.Map.Items.ContainsKey(f) || gm.Map.Traps.ContainsKey(f)) continue;
                bool near = false;
                foreach (var k in gm.Map.WallTorches.Keys) if (gm.Map.FloorOf(k) == gm.Map.FloorOf(f) && GameManager.Chebyshev(k, f) < 8) { near = true; break; }
                if (near) continue;
                foreach (var d in dirs)
                    if (gm.Map.InBounds(f + d) && gm.Map.Get(f + d) == TileType.Wall)
                    {
                        gm.Map.WallTorches[f] = d;
                        BuildWallTorch(f, d);
                        hang--;
                        break;
                    }
            }
        }
    }
}
