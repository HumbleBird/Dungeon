using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 아이템: 아이템 카드 손패(유닛·스킬·건물 카드와 따로) · 장착 · 소모품 사용 · 짐꾼 건네기 · 죽을 때 떨어뜨림.
    /// 광원: 횃불(유닛이 든 것 · 벽에 건 것 · 본진 제단)이 칸을 밝히고, 어두울수록 몬스터가 강해진다.
    /// </summary>
    public partial class GameManager
    {
        public const int MaxItemHand = 6;
        public readonly List<ItemDef> ItemHand = new List<ItemDef>();
        public Vector2Int? HoverTile => hoverTile;

        // ── 아이템 카드 얻기 ──────────────────────────────
        ItemDef RandomItem(System.Predicate<ItemDef> filter = null)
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
        bool TryItemInstead(string reason)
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
            ui.OnItemCardAdded();
            AudioManager.Sfx(Sounds.CardDraw, 0.8f);
            AddLog($"<color=#ffc070>아이템 카드 ({reason}): {it.Name}</color>  <color=#aaaaaa>(I: 아이템 카드 보기)</color>");
            while (ItemHand.Count > MaxItemHand)
            {
                var old = ItemHand[0];
                ItemHand.RemoveAt(0);
                AddLog($"아이템 카드가 가득 차 가장 오래된 {old.Name}이(가) 버려졌습니다.");
            }
        }

        // ── 장착 ──────────────────────────────────────────
        bool CanHoldItems(Unit u) => u != null && !u.Dead && u.Controllable && !u.IsNpc;

        /// <summary>아이템 카드를 유닛에게 (끌어다 놓기 · 유닛 선택 후 클릭).</summary>
        public bool EquipFromHand(Unit u, int idx)
        {
            if (!CanControl || idx < 0 || idx >= ItemHand.Count) return false;
            if (!CanHoldItems(u)) { AddLog("아이템은 조종할 수 있는 아군 유닛에게만 줄 수 있습니다."); return false; }
            var it = ItemHand[idx];
            if (!PutOn(u, it, true)) return false;
            ItemHand.RemoveAt(idx);
            AudioManager.Sfx(Sounds.Click, 0.7f);
            return true;
        }

        /// <summary>유닛에게 아이템을 넣는다. 장비 칸이 차 있으면 기존 장비는 아이템 카드로 돌아온다 (toHand) / 거절.</summary>
        bool PutOn(Unit u, ItemDef it, bool fromCard)
        {
            if (it.Kind != ItemKind.Consumable && (u.FreeHands == 0 || (u.FreeHands == 1 && it.Kind == ItemKind.TwoHand)))
            {
                AddLog(u.FreeHands == 0
                    ? $"<color=#ff9a7a>{u.Def.Name}은(는) {u.WeaponName}을(를) 두 손에 들고 있어 {it.Name}을(를) 들 수 없습니다.{(u.Def.CanSwitchWeapon ? " (전투 ▶ 무기 ▶ 한 손 무기로 바꾸면 손이 빕니다)" : "")}</color>"
                    : $"<color=#ff9a7a>{u.Def.Name}은(는) 한 손에 {u.WeaponName}을(를) 들고 있어 양손 장비 {it.Name}을(를) 들 수 없습니다.</color>");
                if (!fromCard) ItemHand.Add(it);   // 건네받다 실패하면 카드로 돌아옴
                return false;
            }
            if (it.Kind == ItemKind.Consumable)
            {
                if (u.Bag.Count >= u.BagCap) { AddLog($"{u.Def.Name}의 가방이 가득 찼습니다 ({u.BagCap}칸)."); return false; }
                u.Bag.Add(it.Id);
                AddPopup(u, $"+{it.Name}", it.Color);
                AddLog($"{u.Def.Name}: {it.Name}을(를) 가방에 넣음 ({u.Bag.Count}/{u.BagCap})");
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
            else if (u.Hand1 == null) u.Hand1 = it.Id;
            else if (h1 != null && h1.Kind == ItemKind.OneHand && u.Hand2 == null) u.Hand2 = it.Id;   // 한손 무기만 들었으면 다른 손에
            else if (h1 != null && h1.Kind == ItemKind.TwoHand) { back.Add(u.Hand1); u.Hand1 = it.Id; }
            else { back.Add(u.Hand1); u.Hand1 = u.Hand2; u.Hand2 = it.Id; }   // 두 손이 다 찼으면 먼저 든 것과 바꿈
            foreach (var b in back) { var bd = ItemDb.Get(b); if (bd != null) ItemHand.Add(bd); }
            AddPopup(u, $"장착: {it.Name}", it.Color);
            AddLog($"{u.Def.Name}: {it.Name} 장착" + (back.Count > 0 ? $" (내려놓은 {string.Join(", ", back.ConvertAll(b => ItemDb.Get(b)?.Name))} → 아이템 카드)" : ""));
            OnItemsChanged(u);
            return true;
        }

        public void Unequip(Unit u, int slot)
        {
            if (!CanControl || !CanHoldItems(u)) return;
            string id = slot == 0 ? u.Hand1 : u.Hand2;
            var it = ItemDb.Get(id);
            if (it == null) return;
            if (slot == 0) { u.Hand1 = u.Hand2; u.Hand2 = null; } else u.Hand2 = null;
            ItemHand.Add(it);
            AddLog($"{u.Def.Name}: {it.Name} 해제 → 아이템 카드");
            OnItemsChanged(u);
        }

        /// <summary>가방의 소모품 사용 (1회).</summary>
        public void UseBagItem(Unit u, int i)
        {
            if (!CanControl || !CanHoldItems(u) || i < 0 || i >= u.Bag.Count) return;
            var it = ItemDb.Get(u.Bag[i]);
            u.Bag.RemoveAt(i);
            if (it == null) return;
            AudioManager.Sfx(Sounds.Click, 0.7f);
            var parts = new List<string>();
            if (it.Heal > 0) { HealUnit(u, it.Heal); parts.Add($"체력 +{it.Heal}"); }
            if (it.Mp > 0 && u.MaxMp > 0) { u.Mp = Mathf.Min(u.MaxMp, u.Mp + it.Mp); parts.Add($"MP +{it.Mp}"); }
            if (it.Ap > 0) { if (u.Rolled) u.Ap += it.Ap; else u.BonusAp += it.Ap; parts.Add($"AP +{it.Ap}"); }
            if (it.CurePoison && u.Statuses.RemoveAll(s => s.Kind == StatusKind.Dot && s.Label == "독") > 0) parts.Add("해독");
            Art.Vfx(it.Potion ? "vfx_heal" : "vfx_buff", u.transform.position, 0.3f, 1.5f, root);
            AddPopup(u, $"{it.Name}! {string.Join(" ", parts)}", it.Color);
            AddLog($"{u.Def.Name}: {it.Name} 사용 — {string.Join(", ", parts)}");
        }

        // ── 던전 짐꾼: 옆 아군에게 건네기 ─────────────────
        public bool CanHandOff(Unit u) => u != null && u.Def.Id == "porter" && CanHoldItems(u);

        /// <summary>짐꾼이 아이템 하나를 옆(대각 포함) 아군에게 건넨다. 받을 자리가 있는 아군 중 짐이 가장 적은 쪽.</summary>
        public void HandOff(Unit u, bool fromBag, int i)
        {
            if (!CanControl || !CanHandOff(u)) return;
            string id = fromBag ? (i < u.Bag.Count ? u.Bag[i] : null) : (i == 0 ? u.Hand1 : u.Hand2);
            var it = ItemDb.Get(id);
            if (it == null) return;
            Unit best = null; int bestLoad = int.MaxValue;
            foreach (var o in Units)
            {
                if (o == u || !CanHoldItems(o) || Chebyshev(o.Pos, u.Pos) > 1 || Map.FloorOf(o.Pos) != Map.FloorOf(u.Pos)) continue;
                if (it.Kind != ItemKind.Consumable && (o.FreeHands == 0 || (o.FreeHands == 1 && it.Kind == ItemKind.TwoHand))) continue;
                bool room = it.Kind == ItemKind.Consumable ? o.Bag.Count < o.BagCap
                    : o.FreeHands == 1 ? o.Hand1 == null   // 한 손 무기 상태: 빈 손 하나
                    : it.Kind == ItemKind.TwoHand ? o.Hand1 == null && o.Hand2 == null
                    : o.Hand1 == null || (o.Hand2 == null && ItemDb.Get(o.Hand1)?.Kind == ItemKind.OneHand);
                if (!room) continue;
                int load = o.Bag.Count + (o.Hand1 != null ? 1 : 0) + (o.Hand2 != null ? 1 : 0);
                if (load < bestLoad) { best = o; bestLoad = load; }
            }
            if (best == null) { AddLog("옆에 받을 자리가 있는 아군이 없습니다 (대각선 포함 1칸)."); return; }
            if (fromBag) u.Bag.RemoveAt(i);
            else if (i == 0) { u.Hand1 = u.Hand2; u.Hand2 = null; }
            else u.Hand2 = null;
            OnItemsChanged(u);
            PutOn(best, it, false);
            AddLog($"{u.Def.Name} → {best.Def.Name}: {it.Name} 건넴");
        }

        public int ItemAtk(Unit u) => (ItemDb.Get(u.Hand1)?.Atk ?? 0) + (ItemDb.Get(u.Hand2)?.Atk ?? 0);
        public int ItemDef(Unit u) => (ItemDb.Get(u.Hand1)?.Def ?? 0) + (ItemDb.Get(u.Hand2)?.Def ?? 0);

        void OnItemsChanged(Unit u) => SyncHeldTorch(u);

        // ── 죽으면 떨어뜨림 ───────────────────────────────
        void DropItemsOnDeath(Unit u)
        {
            var ids = new List<string>(u.Bag);
            if (u.Hand1 != null) ids.Add(u.Hand1);
            if (u.Hand2 != null) ids.Add(u.Hand2);
            u.Bag.Clear(); u.Hand1 = u.Hand2 = null;
            SyncHeldTorch(u);
            if (ids.Count == 0) return;
            var names = new List<string>();
            var from = u.transform.position + Vector3.up * (u.VisualHeight * 0.6f);
            for (int i = 0; i < ids.Count; i++)
            {
                var it = ItemDb.Get(ids[i]);
                if (it == null) continue;
                names.Add(it.Name);
                StartCoroutine(DropFx(it, from, i, ids.Count));
            }
            AddLog($"<color=#aaaaaa>{u.Def.Name}이(가) 들고 있던 {string.Join(", ", names)}이(가) 떨어져 사라졌습니다.</color>");
        }

        IEnumerator DropFx(ItemDef it, Vector3 from, int i, int n)
        {
            float ang = (i + 0.5f) / n * Mathf.PI * 2f + Random.Range(-0.3f, 0.3f);
            var land = new Vector3(from.x + Mathf.Cos(ang) * 0.45f, FloorY + 0.05f, from.z + Mathf.Sin(ang) * 0.45f);
            var go = it.Potion
                ? Gfx.Prim(PrimitiveType.Sphere, root, from, new Vector3(0.14f, 0.18f, 0.14f), it.Color, false, 0.6f, "DropPotion")
                : Gfx.Prim(PrimitiveType.Cube, root, from, it.Kind == ItemKind.Consumable ? Vector3.one * 0.12f : new Vector3(0.06f, 0.06f, 0.4f), it.Color, false, it.Torch ? 2f : 0f, "DropItem");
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
                Destroy(go);
                AudioManager.Sfx(Sounds.CardShatter, 0.5f);
                var shards = new List<(GameObject g, Vector3 v)>();
                for (int s = 0; s < 7; s++)
                {
                    var sh = Gfx.Prim(PrimitiveType.Cube, root, land + Vector3.up * 0.05f, Vector3.one * Random.Range(0.03f, 0.06f),
                        Color.Lerp(it.Color, Color.white, 0.5f), false, 0.4f, "Shard");
                    float a = Random.value * Mathf.PI * 2f;
                    shards.Add((sh, new Vector3(Mathf.Cos(a), Random.Range(1.2f, 2.2f), Mathf.Sin(a)) * Random.Range(0.8f, 1.5f)));
                }
                var splash = Gfx.Prim(PrimitiveType.Cylinder, root, land, new Vector3(0.1f, 0.005f, 0.1f), it.Color, false, 0.5f, "Splash");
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
                        if (p.y < FloorY + 0.02f) { p.y = FloorY + 0.02f; v = new Vector3(v.x * 0.4f, -v.y * 0.25f, v.z * 0.4f); }
                        g.transform.position = p;
                        g.transform.Rotate(500f * Time.deltaTime, 300f * Time.deltaTime, 0f);
                        shards[s] = (g, v);
                    }
                    float grow = Mathf.Clamp01(st / 0.35f);
                    if (splash != null) splash.transform.localScale = new Vector3(Mathf.Lerp(0.1f, 0.55f, grow), 0.005f, Mathf.Lerp(0.1f, 0.45f, grow)) * (st > 1f ? Mathf.Max(0.01f, 1f - (st - 1f) / 0.6f) : 1f);
                    yield return null;
                }
                foreach (var (g, _) in shards) if (g != null) Destroy(g);
                if (splash != null) Destroy(splash);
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
            if (go != null) Destroy(go);
        }

        // ── 광원 ──────────────────────────────────────────
        readonly List<Vector2Int> lightSrc = new List<Vector2Int>();
        int lightFrame = -1;

        void CollectLights()
        {
            if (lightFrame == Time.frameCount) return;
            lightFrame = Time.frameCount;
            lightSrc.Clear();
            if (Map == null) return;
            if (PortalUnit != null && !PortalUnit.Dead) lightSrc.Add(PortalUnit.Pos);   // 본진 제단의 횃불
            foreach (var kv in Map.WallTorches) lightSrc.Add(kv.Key);
            foreach (var u in Units) if (!u.Dead && u.HasTorch) lightSrc.Add(u.Pos);
        }

        /// <summary>
        /// 칸의 광원 (0~100). 횃불 칸 100, 1칸 멀어질 때마다 -25. 둘 이상이 겹치면 합의 80% (최대 100).
        /// 횃불이 닿지 않는 곳은 GenTuning.LightAmbient (기본 50).
        /// </summary>
        public int LightAt(Vector2Int p)
        {
            if (Map == null) return GenTuning.LightAmbient;
            CollectLights();
            int f = Map.FloorOf(p);
            int n = 0, sum = 0, best = 0;
            foreach (var s in lightSrc)
            {
                if (Map.FloorOf(s) != f) continue;
                int v = 100 - 25 * Chebyshev(s, p);
                if (v <= 0) continue;
                n++; sum += v; best = Mathf.Max(best, v);
            }
            int lit = n == 0 ? 0 : n == 1 ? best : Mathf.Min(100, Mathf.RoundToInt(sum * 0.8f));
            return Mathf.Max(GenTuning.LightAmbient, lit);
        }

        /// <summary>-1(밝음, 광원 100) ~ +1(어둠, 광원 0). 50이면 0.</summary>
        float DarkFactor(Vector2Int p) => Mathf.Clamp((50f - LightAt(p)) / 50f, -1f, 1f);

        bool LightAffects(Unit u) => u != null && u.Team == Team.Enemy && !u.IsBuilding && !u.IsObstacle;

        int LightAtkMod(Unit u, int atk) => LightAffects(u) ? Mathf.RoundToInt(atk * DarkFactor(u.Pos) * GenTuning.LightPower / 100f) : 0;
        int LightDefMod(Unit u) => LightAffects(u) ? Mathf.RoundToInt(DarkFactor(u.Pos) * GenTuning.LightDef) : 0;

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
            if (Map == null) return false;
            CollectLights();
            int f = Map.FloorOf(p);
            foreach (var s in lightSrc) if (Map.FloorOf(s) == f && Chebyshev(s, p) <= TorchSight) return true;
            return false;
        }

        /// <summary>
        /// 어둠 속 이동(도착 칸이 횃불 빛 밖)은 한 턴에 한 번뿐.
        /// 이번 이동의 최종 목적지가 횃불이 있는 곳(횃불 빛 안 · 버려진 횃불 칸)이면 다시 이동할 수 있다.
        /// </summary>
        void DarkMoveCheck(Unit u, Vector2Int dest)
        {
            if (u.HasTorch || IsTorchLit(dest) || (Map.Items.TryGetValue(dest, out var it) && it == ItemType.Torch)) return;
            u.MoveSpent = true;
            AddLog($"<color=#9a9ab8>{u.Def.Name}: 어둠 속 이동 — 이번 턴엔 더 이동할 수 없습니다.</color>");
        }

        // ── 횃불 외형 ─────────────────────────────────────
        void SyncHeldTorches()
        {
            foreach (var u in Units) if (u.HasTorch != (u.HeldTorchFx != null)) SyncHeldTorch(u);
        }

        void SyncHeldTorch(Unit u)
        {
            bool want = !u.Dead && u.HasTorch;
            if (!want)
            {
                if (u.HeldTorchFx != null) Destroy(u.HeldTorchFx);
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
                else Destroy(tm);
            }
            var l = Gfx.PointLight(t, Vector3.up * tip, new Color(1f, 0.6f, 0.3f), 4.6f, 3.2f);
            t.gameObject.AddComponent<TorchFlicker>().Target = l;
            if (tip > 0f) Art.Vfx("vfx_fire_small", t.position + t.up * tip, 0.12f, 0f, t);
            u.HeldTorchFx = t.gameObject;
        }

        /// <summary>벽에 횃불을 걸 수 있는 방향 (들고 있는 횃불 + 옆이 벽 + 이 칸에 아직 횃불 없음).</summary>
        Vector2Int? TorchWallDir(Unit u)
        {
            if (u == null || !u.HasTorch || !u.Controllable || Map.WallTorches.ContainsKey(u.Pos)) return null;
            foreach (var d in Dirs)
            {
                var n = u.Pos + d;
                if (Map.InBounds(n) && Map.Get(n) == TileType.Wall && Map.FloorOf(n) == Map.FloorOf(u.Pos)) return d;
            }
            return null;
        }

        void PlaceWallTorch(Unit u)
        {
            var d = TorchWallDir(u);
            if (!d.HasValue || !CanControl) return;
            // 들고 있던 횃불을 쓴다
            if (ItemDb.Get(u.Hand2)?.Torch == true) u.Hand2 = null;
            else if (ItemDb.Get(u.Hand1)?.Torch == true) { u.Hand1 = u.Hand2; u.Hand2 = null; }
            else return;
            OnItemsChanged(u);
            Map.WallTorches[u.Pos] = d.Value;
            BuildWallTorch(u.Pos, d.Value);
            AudioManager.Sfx(Sounds.Click, 0.7f);
            AddPopup(u, "횃불 설치!", new Color(1f, 0.7f, 0.3f));
            AddLog($"{u.Def.Name}: 벽에 횃불을 걸었습니다 (이 칸 광원 100, 1칸마다 -25).");
            RadialPage = "root";
        }

        void BuildWallTorch(Vector2Int p, Vector2Int d)
        {
            var cell = CellOf(p);
            if (cell == null) return;
            var old = cell.Find("WallTorch");
            if (old != null) Destroy(old.gameObject);
            var wd = WorldDir(d);
            var torch = new GameObject("WallTorch").transform;
            torch.SetParent(cell, false);
            torch.localPosition = wd * (0.5f - WallThickness / 2f - 0.04f) + Vector3.up * (FloorY + 0.7f);
            torch.localRotation = Quaternion.LookRotation(-wd);
            Vector3 flamePos;
            var model = Art.SpawnModel("m_torch", torch, 0.5f, 0.3f, Color.white);
            if (model != null) flamePos = TorchTip(model);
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
        void BuildAltarTorch()
        {
            var cell = CellOf(Map.Portal);
            if (cell == null) return;
            var old = cell.Find("AltarTorch");
            if (old != null) Destroy(old.gameObject);
            var t = new GameObject("AltarTorch").transform;
            t.SetParent(cell, false);
            t.localPosition = new Vector3(0.38f, FloorY, 0.38f);
            Gfx.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.45f, 0), new Vector3(0.07f, 0.45f, 0.07f), new Color(0.3f, 0.2f, 0.1f), false, 0f, "Post");
            Gfx.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.92f, 0), new Vector3(0.16f, 0.05f, 0.16f), new Color(0.25f, 0.22f, 0.2f), false, 0f, "Bowl");
            var flame = t.TransformPoint(new Vector3(0, 1.02f, 0));
            if (Art.Vfx("vfx_fire_small", flame, 0.22f, 0f, t) == null)
                Gfx.Prim(PrimitiveType.Sphere, t, new Vector3(0, 1.02f, 0), Vector3.one * 0.12f, new Color(1f, 0.55f, 0.15f), false, 4f, "Flame");
            var l = Gfx.PointLight(t, new Vector3(0, 1.2f, 0), new Color(1f, 0.6f, 0.3f), 6f, 3.4f);
            t.gameObject.AddComponent<TorchFlicker>().Target = l;
        }

        /// <summary>판을 지을 때 / 불러올 때: 제단 횃불 · 벽 횃불.</summary>
        void BuildLightExtras()
        {
            BuildAltarTorch();
            foreach (var kv in Map.WallTorches) BuildWallTorch(kv.Key, kv.Value);
        }

        /// <summary>새 판: 맵 곳곳에 버려진 횃불.</summary>
        void ScatterTorches()
        {
            for (int i = 0; i < GenTuning.TorchPickups; i++)
            {
                var p = RandomRoomTile(0.08f, 0.97f);
                if (!p.HasValue) break;
                Map.Items[p.Value] = ItemType.Torch;
                BuildItem(p.Value, ItemType.Torch);
            }
        }
    }
}
