using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>카드 앞면과 아이템 그림: 쇠틀 안에 픽셀 그림, 이름, 설명.</summary>
    public partial class GameUI
    {
        static readonly Color CardInk = new Color(0.047f, 0.04f, 0.035f, 1f);

        static string CardGlyph(CardDef c)
        {
            if (c.Type == CardType.Unit) return "g_sword";
            if (c.Type == CardType.Building) return "g_tower";
            var a = Database.Ability(c.Ref);
            if (a == null) return "g_star";
            foreach (var e in a.Effects)
            {
                if (e.Kind == EffectKind.Heal || e.Kind == EffectKind.Regen) return "g_heart";
                if (e.Kind == EffectKind.Shield) return "g_shield";
                if (e.Kind == EffectKind.Gems) return "g_gem";
                if (e.Kind == EffectKind.Summon) return "g_skull";
            }
            return a.Element == Element.Fire ? "g_fire" : "g_star";
        }

        /// <summary>카드 바탕: 틀 + 그림 + 이름 + 가는 줄. 설명이 들어갈 자리를 돌려준다.</summary>
        Rect CardBase(Rect r, float artH, bool on, float light, System.Action<Rect> art, string title, Color titleCol, string glyph, Color rule)
        {
            if (!UiSkin.Draw(r, on ? UiSkin.Plate.CardOn : UiSkin.Plate.Card)) { Fill(r, CardInk); Frame(r, UiTex.Line); }
            var a = new Rect(r.x + 7.5f, r.y + 7.5f, r.width - 15f, artH);
            art(a);
            if (light < 1f) Fill(a, new Color(0, 0, 0, 1f - light));
            UiSkin.FadeV(new Rect(a.x, a.yMax - 52f, a.width, 52.5f), CardInk);
            UiSkin.FadeV(new Rect(a.x, a.yMax - 26f, a.width, 26.5f), CardInk);

            var nr = new Rect(r.x + 8, a.yMax - 4f, r.width - 16, 30);
            var old = cardName.normal.textColor;
            cardName.normal.textColor = new Color(0, 0, 0, 0.9f);
            LocGUI.Fit(new Rect(nr.x + 1.5f, nr.y + 1.5f, nr.width, nr.height), title, cardName, 11);
            cardName.normal.textColor = titleCol;
            LocGUI.Fit(nr, title, cardName, 11);
            cardName.normal.textColor = old;
            UiSkin.Rule(r.x + 28, nr.yMax, r.width - 56, rule, true);

            // 모서리 배지
            var c = new Vector2(r.x + 10f, r.y + 10f);
            UiSkin.Icon(c, "badge");
            UiSkin.Icon(c, glyph);
            return new Rect(r.x + 12, nr.yMax + 6f, r.width - 24, r.yMax - nr.yMax - 15f);
        }

        /// <summary>설명이 길면 그림을 낮춰 글자가 다 들어가게 한다.</summary>
        float ArtHeight(Rect r, string desc, float max, float foot)
        {
            var g = new GUIContent(Loc.T(desc));
            int fs = cardText.fontSize;
            cardText.fontSize = 11;
            float need = cardText.CalcHeight(g, r.width - 24f);
            cardText.fontSize = fs;
            float room = r.height - 7.5f - 26f - 6f - 15f - foot - need;
            float step = UiSkin.Px * 4f;
            return Mathf.Clamp(Mathf.Floor(room / step) * step, 60f, max);
        }

        /// <summary>카드 앞면. index &lt; 0이면 번호를 그리지 않는다 (연출용 복사본).</summary>
        void DrawCardFace(Rect r, CardDef c, int index, bool sel, bool hover, bool usable)
        {
            var tex = CardPortraits.Get(c);
            bool face = c.Type == CardType.Unit;
            if (sel) UiSkin.Glow(new Rect(r.x - 46, r.y - 46, r.width + 92, r.height + 92), new Color(0.72f, 0.42f, 0.13f, 0.5f));
            var gc = c.Grade > 0 ? UiSkin.Aged(Grades.Color(c.Grade)) : c.Unique ? (Color)UiTex.Yellow : new Color(0.55f, 0.42f, 0.23f, 1f);
            var title = c.Grade > 0 ? Color.Lerp(UiTex.TextHi, gc, 0.45f) : (Color)UiTex.TextHi;
            var tags = face ? Database.Unit(c.Ref) : null;
            bool foot = tags != null && tags.Tags.Length > 0;
            string desc = Database.CardDesc(c);
            var d = CardBase(r, ArtHeight(r, desc, 132.5f, foot ? 15f : 0f), sel || hover, !usable ? 0.5f : sel || hover ? 1f : 0.8f, a =>
            {
                bool ok = face ? UiSkin.DrawArt(a, tex, tex != null && tex.width <= 64 ? 1f : 1.15f, 0.1f, 1.08f, Color.white) : UiSkin.DrawArt(a, tex, 1f, 0.5f, 1.6f, Color.white);
                if (!ok) { Fill(a, new Color(0.07f, 0.06f, 0.05f, 1f)); Shadow(a, "···", labelC, UiTex.Line); }
            }, (c.Unique ? "★" : "") + c.Name, usable ? title : UiTex.Muted, CardGlyph(c), gc);

            var old = cardText.normal.textColor;
            cardText.normal.textColor = usable ? UiTex.TextCol : UiTex.Muted;
            LocGUI.Fit(new Rect(d.x, d.y, d.width, d.height - (foot ? 15f : 0f)), desc, cardText, 9);
            cardText.normal.textColor = old;
            if (foot) DrawTagChips(new Rect(r.x + 10, r.yMax - 25, r.width - 20, 16), tags);
            if (face && c.Grade > 0) Shadow(new Rect(r.x + 8, r.y + 8, r.width - 18, 18), Grades.Tag(c.Grade), tinyR, gc);
        }

        /// <summary>시너지 이름: 지금 발동 중인 것은 밝게.</summary>
        void DrawTagChips(Rect r, UnitDef u)
        {
            if (u == null || u.Tags.Length == 0) return;
            var sb = new System.Text.StringBuilder();
            foreach (var id in u.Tags)
            {
                var s = Database.Synergy(id);
                if (s == null) continue;
                bool on = GM.CombatSystem.SynergyTiers.TryGetValue(id, out int t) && t >= 0;
                if (sb.Length > 0) sb.Append(" <color=#6b5f4e>·</color> ");
                sb.Append($"<color=#{(on ? ColorUtility.ToHtmlStringRGB(s.Color) : "8f836e")}>{s.Name}</color>");
            }
            LocGUI.Fit(r, sb.ToString(), tinyC, 8);
        }

        // ── 아이템 ────────────────────────────────────────
        static readonly Dictionary<string, string> itemPics = new Dictionary<string, string>
        {
            ["i_potion"] = "i_potion", ["i_mana"] = "i_mana", ["i_elixir"] = "i_elixir", ["i_bandage"] = "i_bandage", ["i_firebomb"] = "i_firebomb", ["i_smoke"] = "i_smoke",
            ["i_ironskin"] = "i_ironskin", ["i_lucky_charm"] = "i_charm", ["i_dagger"] = "i_dagger", ["i_axe"] = "i_axe", ["i_mace"] = "i_mace", ["i_warhammer"] = "i_warhammer",
            ["i_sword"] = "i_sword", ["i_kn_sword"] = "i_sword", ["i_shield"] = "i_shield", ["i_kn_shield"] = "i_shield", ["i_torch"] = "i_torch", ["i_vamp_blade"] = "i_vamp",
            ["i_swift"] = "i_swift", ["i_fury"] = "i_fury", ["i_frostbomb"] = "i_frostbomb", ["i_fire_arrow"] = "i_fire_arrow", ["i_poison_arrow"] = "i_poison_arrow",
            ["i_venom_dagger"] = "i_venom", ["i_plunder"] = "i_dagger", ["i_bastard"] = "i_sword", ["i_phoenix"] = "i_feather", ["i_phoenix_old"] = "i_feather_old", ["i_bow"] = "i_bow", ["i_b_bow"] = "i_bow", ["i_b_staff"] = "i_staff", ["i_b_dagger"] = "i_dagger",
            ["i_tower_shield"] = "i_shield", ["i_thorn_shield"] = "i_shield",
        };

        /// <summary>아이템 아이콘 이름 (없으면 계열로 고른다). big = 큰 그림.</summary>
        internal static Texture2D ItemPic(ItemDef it, bool big)
        {
            if (!itemPics.TryGetValue(ItemDb.BaseId(it.Id), out var n) && (it.Look == null || !itemPics.TryGetValue(it.Look, out n)))
                n = CardPortraits.Drawn(it.Id) != null ? null : it.Category switch
                {
                    WeaponCat.Bow => "i_bow", WeaponCat.Staff => "i_staff", WeaponCat.Shield => "i_shield", WeaponCat.Axe => "i_axe",
                    WeaponCat.Blunt => "i_mace", WeaponCat.Dagger => "i_dagger", WeaponCat.Blade => "i_sword", WeaponCat.Greatsword => "i_sword", _ => null,
                };
            return n == null ? null : UiSkin.Tex(big ? n + "_l" : n);
        }

        /// <summary>칸 가운데에 아이템 그림 (아이콘 → 카드 그림 → 도형).</summary>
        void DrawItemPic(Rect r, ItemDef it, float light = 1f)
        {
            float px = UiSkin.Px;
            var t = ItemPic(it, r.height >= 56f * px);
            var tint = new Color(light, light, light, 1f);
            if (t != null && t.width * px <= r.width + 6f) { UiSkin.Icon(r.center, t, tint); return; }
            var art = CardPortraits.Drawn(it.Id) ?? (it.Look != null ? CardPortraits.Drawn(it.Look) : null);
            float s = Mathf.Min(r.width, r.height) - 4f;
            if (art != null && UiSkin.DrawArt(new Rect(r.center.x - s / 2f, r.center.y - s / 2f, s, s), art, 1.12f, 0.5f, 1.5f, tint)) return;
            if (t != null)   // 화면 배율 때문에 칸보다 큰 그림: 칸에 맞춰 줄인다
            {
                var old = GUI.color; GUI.color = old * tint;
                GUI.DrawTexture(new Rect(r.center.x - s / 2f, r.center.y - s / 2f, s, s), t, ScaleMode.ScaleToFit, true);
                GUI.color = old;
                return;
            }
            DrawItemIcon(new Rect(r.center.x - s / 2f, r.center.y - s / 2f, s, s), it);
        }

        /// <summary>아이템 카드: 쇠틀 안에 그림, 이름, 종류와 설명.</summary>
        void DrawItemCard(Rect r, ItemDef it, bool hover)
        {
            var col = UiSkin.Aged(it.Color);
            var art = CardPortraits.Drawn(it.Id) ?? (it.Look != null ? CardPortraits.Drawn(it.Look) : null);
            var d = CardBase(r, ArtHeight(r, it.Desc, r.height * 0.53f, 0f), hover, hover ? 1f : 0.85f, a =>
            {
                Fill(a, new Color(0.035f, 0.03f, 0.027f, 1f));
                UiSkin.Glow(new Rect(a.center.x - 60, a.center.y - 50, 120, 100), new Color(col.r, col.g, col.b, 0.22f));
                if (art == null || !UiSkin.DrawArt(a, art, 1f, 0.5f, 1.5f, Color.white)) DrawItemPic(a, it);
            }, it.Name, UiTex.TextHi, it.IsEquip ? it.Def > 0 ? "g_shield" : "g_sword" : it.Potion ? "g_heart" : "g_bag", col);
            var old = cardText.normal.textColor;
            cardText.normal.textColor = UiTex.TextCol;
            LocGUI.Fit(d, it.Desc, cardText, 9);
            cardText.normal.textColor = old;
        }
    }
}
