using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>아이템 종류: 소모품(가방, 1회용) / 한손 장비 / 양손 장비.</summary>
    public enum ItemKind { Consumable, OneHand, TwoHand }

    /// <summary>장비 계열: 직업 계열마다 들 수 있는지가 다르다 (Database.GearRule). 무기 계열은 그 계열 기술을 쓰게 해 준다.</summary>
    public enum WeaponCat { None, Blade, Greatsword, Dagger, Axe, Blunt, Bow, Staff, Shield }

    /// <summary>직업 계열 (TRPG식): 전사 · 마법 · 신앙 · 잠입/원거리. None = 제한 없음 (Database.LineOf).</summary>
    public enum ClassLine { None, Fighter, Magic, Faith, Stealth }

    /// <summary>공격 속성 (상성 없음, 상태이상만). 불: 화상 / 얼음: 25% 빙결(기절 1턴) / 독: 독.</summary>
    public enum Element { None, Fire, Ice, Lightning, Poison }

    /// <summary>
    /// 유닛이 드는 아이템. 아이템 카드로 손에 들어오고(유닛·스킬·건물 카드와 따로), 유닛에게 끌어다 놓아 장착한다.
    /// - 소모품: 가방 칸 2개. 한 번 쓰면 사라진다 (특수 화살은 5번). 부적은 가방에 두면 효과가 난다.
    /// - 장비: 손 2개. 양손 장비는 두 손을 다 쓰고, 한손 장비만 들었다면 다른 손에 한손 장비를 하나 더 든다.
    /// </summary>
    public class ItemDef
    {
        public string Id, Name, Desc;
        public ItemKind Kind;
        public int Atk, Def, Heal, Mp, Ap;
        public bool CurePoison;
        public bool ShieldItem;       // 방패: 방어 태세 · 방패 기술은 방패를 들어야 쓸 수 있다 (StartHands 유닛)
        public WeaponCat Cat;         // 계열 (None이면 Atk가 있는 한손/양손 장비는 Blade로 친다)
        public WeaponCat Category => ShieldItem ? WeaponCat.Shield : Cat != WeaponCat.None ? Cat : Kind != ItemKind.Consumable && !Torch && Atk > 0 ? WeaponCat.Blade : WeaponCat.None;
        /// <summary>근접 무기 (검 · 단검 · 도끼 · 둔기): 베기 같은 무기 기술은 근접 무기를 들어야 쓸 수 있다.</summary>
        public bool IsWeapon => Category is WeaponCat.Blade or WeaponCat.Greatsword or WeaponCat.Dagger or WeaponCat.Axe or WeaponCat.Blunt;
        public bool Blunt => Category == WeaponCat.Blunt;   // 둔기: 슬라임에게는 피해 1
        /// <summary>가방에 있으면 쓸 수 있는 기술 (폭탄 · 수리검 · 특수 화살). 쓰면 아이템 하나가 사라진다.</summary>
        public string Grants;
        public bool NeedsBow;         // 특수 화살: 활을 든 유닛만
        // 장비 특수 효과
        public int Crit;              // 치명타 확률 +%
        public int Stun;              // 공격 시 기절 확률 +%
        public int Lifesteal;         // 공격이 맞으면 체력 회복
        public int PoisonHit;         // 공격이 맞으면 독 (턴당 피해, 2턴)
        // 소모품 효과
        public int AtkBuff;           // 공격력 +n (2턴)
        public int Shield;            // 보호막 +n
        public bool Stealth;          // 은신 (2턴)
        public bool Torch;            // 광원 (든 유닛 칸 100, 1칸 멀어질 때마다 -25)
        public bool Potion;           // 유리병: 유닛이 죽으면 깨지는 연출
        public bool Recall;           // 본진 제단 옆으로 순간이동
        public bool Reroll;           // AP 주사위를 한 번 더 굴려 큰 쪽을 쓴다
        public bool Rally;            // 주변 2칸 아군 공격력 +1 (2턴) · 보호막 1
        public bool CleanseAll;       // 주변 2칸 아군의 지속 피해 · 기절 해제
        public bool SleepBell;        // 주변 2칸 적 기절 (보스 제외)
        public int Reflect;           // 붙어서 맞으면 공격자에게 피해
        public int KillGold;          // 처치하면 골드
        public int RevivePct;         // 되살아날 때의 체력 (%)
        public bool Revive => RevivePct > 0;   // 가방에 있으면 쓰러질 때 한 번 되살아난다
        /// <summary>가방에 두고 효과를 보는 물건 (부적 · 불사조 깃털): 유닛에게 놓아도 바로 쓰지 않고 가방에 들어간다.</summary>
        public bool Keep => Kind == ItemKind.Consumable && (Revive || Crit > 0);
        public int Uses = 1;          // 쓸 수 있는 횟수 (특수 화살 5). 남은 횟수는 Id 뒤에 "#3"처럼 붙여 저장한다
        public ItemDef Clone() => (ItemDef)MemberwiseClone();
        public string Look;           // 모델을 빌려 쓰는 아이템 Id (없으면 자기 것)
        public string Model => "m_" + (Look ?? Id);
        public int Price = 6;         // 상인 가격
        public float Weight = 1f;     // 기본 등장 가중치 (캠프에서 아이템마다 따로 조정)
        public Color Color = Color.white;
        public bool IsEquip => Kind != ItemKind.Consumable;
    }

    public static class ItemDb
    {
        public static readonly Dictionary<string, ItemDef> All = new Dictionary<string, ItemDef>();
        public static readonly List<ItemDef> List = new List<ItemDef>();

        /// <summary>아이템 카드가 나올 확률 기본값 (%) — 카드를 얻을 때 이 확률로 아이템 카드가 대신 나온다. 캠프에서 조정.</summary>
        public const int DefaultShare = 12;

        static void I(ItemDef d) { All[d.Id] = d; List.Add(d); }

        static ItemDb()
        {
            I(new ItemDef { Id = "i_potion", Name = "체력 물약", Kind = ItemKind.Consumable, Heal = 6, Potion = true, Price = 5, Weight = 1.4f,
                Desc = "마시면 체력 6 회복", Color = new Color(0.9f, 0.25f, 0.3f) });
            I(new ItemDef { Id = "i_mana", Name = "마나 물약", Kind = ItemKind.Consumable, Mp = 4, Potion = true, Price = 5,
                Desc = "마시면 MP 4 회복", Color = new Color(0.3f, 0.45f, 0.95f) });
            I(new ItemDef { Id = "i_swift", Name = "신속 물약", Kind = ItemKind.Consumable, Ap = 2, Potion = true, Price = 6, Weight = 0.8f,
                Desc = "마시면 이번 턴 AP +2", Color = new Color(0.4f, 0.9f, 0.5f) });
            I(new ItemDef { Id = "i_bandage", Name = "붕대", Kind = ItemKind.Consumable, Heal = 3, CurePoison = true, Price = 3,
                Desc = "체력 3 회복 + 독 해제", Color = new Color(0.9f, 0.88f, 0.78f) });
            I(new ItemDef { Id = "i_torch", Name = "횃불", Kind = ItemKind.OneHand, Torch = true, Price = 4, Weight = 1.6f,
                Desc = "한손. 주변을 밝힌다 (광원: 든 칸 100, 1칸마다 -25). 벽에 설치할 수 있다", Color = new Color(1f, 0.6f, 0.2f) });
            I(new ItemDef { Id = "i_dagger", Name = "단검", Kind = ItemKind.OneHand, Cat = WeaponCat.Dagger, Atk = 1, Price = 5,
                Desc = "한손. 공격력 +1", Color = new Color(0.75f, 0.78f, 0.82f) });
            I(new ItemDef { Id = "i_sword", Name = "장검", Kind = ItemKind.OneHand, Atk = 2, Price = 8, Weight = 0.7f,
                Desc = "한손. 공격력 +2", Color = new Color(0.82f, 0.85f, 0.95f) });
            I(new ItemDef { Id = "i_shield", Name = "방패", Kind = ItemKind.OneHand, ShieldItem = true, Def = 1, Price = 7, Weight = 0.7f,
                Desc = "한손. 방어력 +1", Color = new Color(0.6f, 0.5f, 0.35f) });
            I(new ItemDef { Id = "i_axe", Name = "양손 도끼", Kind = ItemKind.TwoHand, Cat = WeaponCat.Axe, Atk = 3, Price = 10, Weight = 0.5f,
                Desc = "양손. 공격력 +3", Color = new Color(0.7f, 0.45f, 0.35f) });

            // 던지는 무기 · 특수 화살 (가방에 넣으면 그 유닛의 기술이 된다. 쓰면 사라짐)
            I(new ItemDef { Id = "i_firebomb", Name = "화염 폭탄", Kind = ItemKind.Consumable, Grants = "throw_firebomb", Price = 7, Weight = 0.7f,
                Desc = "던지기 (4칸, 주변 1칸): 불 피해 2 + 화상", Color = new Color(1f, 0.45f, 0.15f) });
            I(new ItemDef { Id = "i_frostbomb", Name = "냉기 폭탄", Kind = ItemKind.Consumable, Grants = "throw_frostbomb", Price = 7, Weight = 0.5f,
                Desc = "던지기 (4칸, 주변 1칸): 얼음 피해 1, 25% 빙결", Color = new Color(0.55f, 0.85f, 1f) });
            I(new ItemDef { Id = "i_shuriken", Name = "수리검", Kind = ItemKind.Consumable, Grants = "throw_shuriken", Price = 4, Weight = 0.9f,
                Desc = "던지기 (4칸): 공격력 + 1 피해. 한 번 쓰면 사라짐", Color = new Color(0.7f, 0.72f, 0.78f) });
            I(new ItemDef { Id = "i_fire_arrow", Name = "불타는 화살", Kind = ItemKind.Consumable, Grants = "shoot_fire", NeedsBow = true, Uses = 5, Price = 5, Weight = 0.7f,
                Desc = "활을 든 유닛: 불 사격 (공격력 + 1, 화상). AP가 들지 않음, 5번까지", Color = new Color(1f, 0.55f, 0.2f) });
            I(new ItemDef { Id = "i_poison_arrow", Name = "독 화살", Kind = ItemKind.Consumable, Grants = "shoot_poison", NeedsBow = true, Uses = 5, Price = 5, Weight = 0.7f,
                Desc = "활을 든 유닛: 독 사격 (독 2 × 3턴). AP가 들지 않음, 5번까지. 좀비 · 슬라임 같은 독 계열에는 독이 듣지 않음", Color = new Color(0.45f, 0.85f, 0.3f) });
            I(new ItemDef { Id = "i_bastard", Name = "바스타드 소드", Kind = ItemKind.TwoHand, Cat = WeaponCat.Greatsword, Atk = 3, Crit = 5, Price = 11, Weight = 0.5f,
                Desc = "양손. 공격력 +3, 치명타 +5%", Color = new Color(0.78f, 0.8f, 0.9f) });
            I(new ItemDef { Id = "i_mace", Name = "철퇴", Kind = ItemKind.OneHand, Cat = WeaponCat.Blunt, Atk = 2, Stun = 10, Price = 8, Weight = 0.6f,
                Desc = "한손 둔기. 공격력 +2, 기절 +10%. 슬라임에게는 피해 1", Color = new Color(0.62f, 0.6f, 0.58f) });

            // 기사 · 성기사가 처음 든 검과 방패 (능력치는 유닛 기본값에 이미 들어 있어 0). 아이템 카드로는 나오지 않는다
            All["i_kn_sword"] = new ItemDef { Id = "i_kn_sword", Name = "기사의 검", Kind = ItemKind.OneHand, Cat = WeaponCat.Blade, Price = 4,
                Desc = "한손. 처음 든 검 — 무기 기술(베기 등)을 쓸 수 있다", Color = new Color(0.8f, 0.82f, 0.9f) };
            All["i_kn_shield"] = new ItemDef { Id = "i_kn_shield", Name = "기사의 방패", Kind = ItemKind.OneHand, ShieldItem = true, Def = 1, Price = 4,
                Desc = "한손. 처음 든 방패 — 방어 태세 · 방패 치기를 쓸 수 있다", Color = new Color(0.55f, 0.6f, 0.75f) };

            // 그 밖의 직업이 처음 든 무기 (능력치는 유닛 기본값에 들어 있어 0). 빼서 다른 무기로 바꿔 들 수 있다. 아이템 카드로는 나오지 않는다
            All["i_b_dagger"] = new ItemDef { Id = "i_b_dagger", Name = "도적의 단검", Kind = ItemKind.OneHand, Cat = WeaponCat.Dagger, Look = "i_dagger", Price = 3,
                Desc = "한손. 처음 든 단검 — 찌르기를 쓸 수 있다", Color = new Color(0.75f, 0.78f, 0.82f) };
            All["i_b_bow"] = new ItemDef { Id = "i_b_bow", Name = "궁수의 활", Kind = ItemKind.TwoHand, Cat = WeaponCat.Bow, Look = "i_bow", Price = 4,
                Desc = "양손. 처음 든 활 — 사격을 쓸 수 있다", Color = new Color(0.55f, 0.4f, 0.22f) };
            All["i_b_staff"] = new ItemDef { Id = "i_b_staff", Name = "지팡이", Kind = ItemKind.TwoHand, Cat = WeaponCat.Staff, Price = 4,
                Desc = "양손. 처음 든 지팡이 — 휘두르기를 쓸 수 있다", Color = new Color(0.5f, 0.36f, 0.22f) };
            I(new ItemDef { Id = "i_bow", Name = "사냥용 활", Kind = ItemKind.TwoHand, Cat = WeaponCat.Bow, Atk = 1, Price = 9, Weight = 0.5f,
                Desc = "양손. 공격력 +1, 사격을 쓸 수 있다", Color = new Color(0.62f, 0.45f, 0.25f) });

            // 특수 장비
            I(new ItemDef { Id = "i_vamp_blade", Name = "흡혈검", Kind = ItemKind.OneHand, Atk = 1, Lifesteal = 1, Price = 11, Weight = 0.5f,
                Desc = "한손. 공격력 +1, 공격이 맞으면 체력 1 회복", Color = new Color(0.8f, 0.15f, 0.2f) });
            I(new ItemDef { Id = "i_venom_dagger", Name = "독니 단검", Kind = ItemKind.OneHand, Cat = WeaponCat.Dagger, Atk = 1, PoisonHit = 1, Price = 9, Weight = 0.6f,
                Desc = "한손. 공격력 +1, 공격이 맞으면 독 (턴당 1, 2턴)", Color = new Color(0.45f, 0.85f, 0.3f) });
            I(new ItemDef { Id = "i_warhammer", Name = "전쟁 망치", Kind = ItemKind.TwoHand, Cat = WeaponCat.Blunt, Atk = 3, Stun = 20, Price = 12, Weight = 0.4f,
                Desc = "양손. 공격력 +3, 기절 확률 +20%", Color = new Color(0.6f, 0.6f, 0.65f) });
            I(new ItemDef { Id = "i_tower_shield", Name = "대형 방패", Kind = ItemKind.OneHand, ShieldItem = true, Def = 2, Price = 11, Weight = 0.4f,
                Desc = "한손. 방어력 +2", Color = new Color(0.5f, 0.52f, 0.58f) });
            I(new ItemDef { Id = "i_lucky_charm", Name = "행운의 부적", Kind = ItemKind.Consumable, Crit = 15, Price = 8, Weight = 0.6f,
                Desc = "가방에 두면 치명타 확률 +15%", Color = new Color(0.95f, 0.8f, 0.3f) });
            // 특수 소모품
            I(new ItemDef { Id = "i_elixir", Name = "엘릭서", Kind = ItemKind.Consumable, Heal = 8, Mp = 4, CurePoison = true, Potion = true, Price = 12, Weight = 0.3f,
                Desc = "체력 8 · MP 4 회복 + 독 해제", Color = new Color(1f, 0.85f, 0.35f) });
            I(new ItemDef { Id = "i_fury", Name = "분노의 물약", Kind = ItemKind.Consumable, AtkBuff = 2, Potion = true, Price = 7, Weight = 0.7f,
                Desc = "공격력 +2 (2턴)", Color = new Color(1f, 0.4f, 0.15f) });
            I(new ItemDef { Id = "i_smoke", Name = "연막탄", Kind = ItemKind.Consumable, Stealth = true, Price = 6, Weight = 0.6f,
                Desc = "연기 속에 숨는다: 은신 (2턴, 공격하거나 맞으면 풀림)", Color = new Color(0.55f, 0.55f, 0.6f) });
            I(new ItemDef { Id = "i_ironskin", Name = "강철 피부 물약", Kind = ItemKind.Consumable, Shield = 4, Potion = true, Price = 7, Weight = 0.7f,
                Desc = "보호막 +4", Color = new Color(0.7f, 0.75f, 0.8f) });

            // 상황을 바꾸는 아이템
            I(new ItemDef { Id = "i_recall", Name = "귀환 두루마리", Kind = ItemKind.Consumable, Recall = true, Price = 7, Weight = 0.6f,
                Desc = "야영지 모닥불 옆으로 순간이동", Color = new Color(0.45f, 0.7f, 1f) });
            I(new ItemDef { Id = "i_rebone", Name = "다시 굴리는 뼈", Kind = ItemKind.Consumable, Reroll = true, Price = 5, Weight = 0.7f,
                Desc = "굴린 뒤 행동 전: AP를 다시 굴려 큰 쪽을 쓴다", Color = new Color(0.92f, 0.9f, 0.78f) });
            I(new ItemDef { Id = "i_banner", Name = "전투 깃발", Kind = ItemKind.Consumable, Rally = true, Price = 8, Weight = 0.5f,
                Desc = "주변 2칸 아군: 공격력 +1 (2턴) · 보호막 1", Color = new Color(0.9f, 0.3f, 0.2f) });
            I(new ItemDef { Id = "i_incense", Name = "정화의 향", Kind = ItemKind.Consumable, CleanseAll = true, Price = 5, Weight = 0.6f,
                Desc = "주변 2칸 아군: 독 · 화상 · 출혈 해제", Color = new Color(0.8f, 0.95f, 0.9f) });
            I(new ItemDef { Id = "i_bell", Name = "잠의 종", Kind = ItemKind.Consumable, SleepBell = true, Price = 9, Weight = 0.4f,
                Desc = "주변 2칸 적 1턴 기절 (보스 제외)", Color = new Color(0.6f, 0.55f, 0.95f) });
            I(new ItemDef { Id = "i_phoenix_old", Name = "낡은 불사조 깃털", Kind = ItemKind.Consumable, RevivePct = 50, Look = "i_phoenix", Price = 9, Weight = 0.3f,
                Desc = "가방에 두면 쓰러질 때 체력 50%로 되살아남 (1회)", Color = new Color(0.72f, 0.42f, 0.25f) });
            I(new ItemDef { Id = "i_phoenix", Name = "불사조 깃털", Kind = ItemKind.Consumable, RevivePct = 100, Price = 16, Weight = 0.12f,
                Desc = "가방에 두면 쓰러질 때 체력 100%로 되살아남 (1회)", Color = new Color(1f, 0.5f, 0.15f) });
            I(new ItemDef { Id = "i_thorn_shield", Name = "가시 방패", Kind = ItemKind.OneHand, ShieldItem = true, Def = 1, Reflect = 1, Look = "i_shield", Price = 9, Weight = 0.5f,
                Desc = "한손. 방어력 +1, 붙어서 때린 적에게 1 피해", Color = new Color(0.4f, 0.55f, 0.3f) });
            I(new ItemDef { Id = "i_plunder", Name = "약탈자의 단검", Kind = ItemKind.OneHand, Cat = WeaponCat.Dagger, Atk = 1, KillGold = 1, Look = "i_dagger", Price = 9, Weight = 0.5f,
                Desc = "한손. 공격력 +1, 처치하면 골드 +1", Color = new Color(1f, 0.8f, 0.3f) });
        }

        static readonly Dictionary<string, ItemDef> used = new Dictionary<string, ItemDef>();
        /// <summary>남은 횟수가 붙은 Id("i_fire_arrow#3")의 원래 Id.</summary>
        public static string BaseId(string id) { int i = id == null ? -1 : id.IndexOf('#'); return i < 0 ? id : id.Substring(0, i); }
        /// <summary>남은 사용 횟수.</summary>
        public static int UsesLeft(ItemDef d) { int i = d.Id.IndexOf('#'); return i > 0 && int.TryParse(d.Id.Substring(i + 1), out int n) ? n : d.Uses; }
        /// <summary>한 번 쓰고 난 뒤의 Id. 다 썼으면 null.</summary>
        public static string AfterUse(string id) => Get(id) is ItemDef d && UsesLeft(d) > 1 ? BaseId(id) + "#" + (UsesLeft(d) - 1) : null;

        public static ItemDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (All.TryGetValue(id, out var d)) return d;
            if (used.TryGetValue(id, out d)) return d;
            if (id.IndexOf('#') < 0 || !All.TryGetValue(BaseId(id), out var b)) return null;
            d = b.Clone(); d.Id = id; d.Look = b.Look ?? b.Id;
            return used[id] = d;
        }

        // ── 한손 / 양손 조정 (개발자 창 → 수치 조정 → 아이템). 기본값과 다르면 PlayerPrefs에 남는다 ──
        static readonly Dictionary<string, ItemKind> defaultKind = new Dictionary<string, ItemKind>();
        static bool kindsLoaded;
        public static IEnumerable<ItemDef> Weapons() { foreach (var d in All.Values) if (d.Kind != ItemKind.Consumable && !d.Torch && !d.ShieldItem && d.Category != WeaponCat.Bow && d.Category != WeaponCat.Staff) yield return d; }
        public static void LoadKinds()
        {
            if (kindsLoaded) return;
            kindsLoaded = true;
            foreach (var d in Weapons())
            {
                defaultKind[d.Id] = d.Kind;
                int v = PlayerPrefs.GetInt("dd.item.hands." + d.Id, 0);
                if (v == 1) d.Kind = ItemKind.OneHand; else if (v == 2) d.Kind = ItemKind.TwoHand;
            }
        }
        public static void SetKind(ItemDef d, ItemKind k)
        {
            LoadKinds();
            d.Kind = k;
            if (defaultKind.TryGetValue(d.Id, out var def) && def == k) PlayerPrefs.DeleteKey("dd.item.hands." + d.Id);
            else PlayerPrefs.SetInt("dd.item.hands." + d.Id, k == ItemKind.OneHand ? 1 : 2);
        }

        public static string KindName(ItemKind k) => k == ItemKind.Consumable ? "소모품" : k == ItemKind.OneHand ? "한손" : "양손";

        public static string FullDesc(ItemDef d)
        {
            var s = $"<b>{d.Name}</b>  <color=#aaaaaa>{KindName(d.Kind)}</color>\n{d.Desc}";
            if (d.Kind == ItemKind.TwoHand && d.IsWeapon) s += $"\n<color=#aaaaaa>일반 공격 AP +{Database.TwoHandGearAp}</color>";
            if (d.Uses > 1) s += $"\n<color=#ffb855>남은 화살 {UsesLeft(d)}/{d.Uses}</color>";
            if (d.Keep) s += "\n<color=#aaaaaa>가방에 넣어 두면 효과가 난다</color>";
            else if (d.Grants != null) s += "\n<color=#aaaaaa>가방에 넣으면 그 유닛의 기술이 된다 (행동 ▶ 아이템, 또는 가방 칸 클릭)</color>";
            else if (d.Kind == ItemKind.Consumable) s += "\n<color=#aaaaaa>유닛에게 놓으면 바로 사용</color>";
            else
            {
                string who = Database.GearUsers(d);
                if (who != null) s += $"\n<color=#aaaaaa>들 수 있는 계열: {who}</color>";
            }
            return s;
        }
    }
}
