using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>아이템 종류: 소모품(가방, 1회용) / 한손 장비 / 양손 장비.</summary>
    public enum ItemKind { Consumable, OneHand, TwoHand }

    /// <summary>
    /// 유닛이 드는 아이템. 아이템 카드로 손에 들어오고(유닛·스킬·건물 카드와 따로), 유닛에게 끌어다 놓아 장착한다.
    /// - 소모품: 가방 칸 (기본 2, 던전 짐꾼 4). 한 번 쓰면 사라진다.
    /// - 장비: 손 2개. 양손 장비는 두 손을 다 쓰고, 한손 장비만 들었다면 다른 손에 한손 장비를 하나 더 든다.
    /// </summary>
    public class ItemDef
    {
        public string Id, Name, Desc;
        public ItemKind Kind;
        public int Atk, Def, Heal, Mp, Ap;
        public bool CurePoison;
        public bool Torch;            // 광원 (든 유닛 칸 100, 1칸 멀어질 때마다 -25)
        public bool Potion;           // 유리병: 유닛이 죽으면 깨지는 연출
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
            I(new ItemDef { Id = "i_dagger", Name = "단검", Kind = ItemKind.OneHand, Atk = 1, Price = 5,
                Desc = "한손. 공격력 +1", Color = new Color(0.75f, 0.78f, 0.82f) });
            I(new ItemDef { Id = "i_sword", Name = "장검", Kind = ItemKind.OneHand, Atk = 2, Price = 8, Weight = 0.7f,
                Desc = "한손. 공격력 +2", Color = new Color(0.82f, 0.85f, 0.95f) });
            I(new ItemDef { Id = "i_shield", Name = "방패", Kind = ItemKind.OneHand, Def = 1, Price = 7, Weight = 0.7f,
                Desc = "한손. 방어력 +1", Color = new Color(0.6f, 0.5f, 0.35f) });
            I(new ItemDef { Id = "i_axe", Name = "양손 도끼", Kind = ItemKind.TwoHand, Atk = 4, Price = 10, Weight = 0.5f,
                Desc = "양손. 공격력 +4", Color = new Color(0.7f, 0.45f, 0.35f) });
        }

        public static ItemDef Get(string id) => id != null && All.TryGetValue(id, out var d) ? d : null;

        public static string KindName(ItemKind k) => k == ItemKind.Consumable ? "소모품" : k == ItemKind.OneHand ? "한손" : "양손";

        public static string FullDesc(ItemDef d)
        {
            var s = $"<b>{d.Name}</b>  <color=#aaaaaa>{KindName(d.Kind)}</color>\n{d.Desc}";
            if (d.Kind == ItemKind.Consumable) s += "\n<color=#aaaaaa>유닛 가방에 넣고, 유닛 정보의 아이템 칸을 눌러 사용 (1회)</color>";
            else s += "\n<color=#aaaaaa>유닛에게 끌어다 놓아 장착</color>";
            return s;
        }
    }
}
