using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>한 판의 흐름 UI: 레벨 업 선택 · 본진 제단 버튼 · 목표 목록.</summary>
    public partial class GameUI
    {
        // ── 레벨 업: 셋 중 하나 고르기 (클릭/터치만) ──────
        bool LevelUpOpen => GM.CanControl && !GM.IsOver && GM.LevelUpSystem.Current != null && !GM.LevelUpSystem.Later && tutShow == null;

        void DrawLevelUp()
        {
            var lv = GM.LevelUpSystem;
            var c = GM.CanControl && !GM.IsOver ? lv.Current : null;
            if (c == null || GM.ItemSystem.PendingSwap != null || tutShow != null) return;
            if (lv.Later)
            {
                if (Button(new Rect(vw / 2f - 100, 138, 200, 36), $"<b>레벨 업 선택 {lv.Queue.Count}</b>", new Color(0.5f, 0.38f, 0.1f), true, smallC)) lv.Later = false;
                return;
            }
            // 셋 중 하나: 카드 세 장을 펼친다
            const float cw = 216f, ch = 250f, gap = 18f;
            int n = c.Options.Count;
            float w = n * cw + (n - 1) * gap, x0 = (vw - w) / 2f, y0 = vh * 0.27f;
            UiSkin.Glow(new Rect(x0 - 260, y0 - 200, w + 520, ch + 400), new Color(0f, 0f, 0f, 0.85f));
            Block(new Rect(x0 - 10, y0 - 70, w + 20, ch + 130));
            Shadow(new Rect(x0 - 100, y0 - 70, w + 200, 50), $"{c.Unit.Def.Name} 레벨 업!  <size=24>Lv.{c.Level}</size>", bigC, UiTex.Yellow);
            for (int i = 0; i < n; i++)
            {
                var (kind, name, desc) = LevelUpSystem.Info(c.Options[i]);
                bool perk = LevelUpSystem.IsPerk(c.Options[i]);
                var b = new Rect(x0 + i * (cw + gap), y0, cw, ch);
                bool over = b.Contains(Event.current.mousePosition);
                if (over) { b.y -= 6f; UiSkin.Glow(new Rect(b.x - 50, b.y - 50, b.width + 100, b.height + 100), new Color(0.9f, 0.42f, 0.14f, 0.35f)); }
                UiSkin.Draw(b, over ? UiSkin.Plate.CardOn : UiSkin.Plate.Card);
                UiSkin.Icon(new Vector2(b.center.x, b.y + 56), perk ? "g_star_l" : "g_sword_l");
                Shadow(new Rect(b.x, b.y + 88, b.width, 22), kind, smallC, perk ? UiTex.Yellow : UiTex.Muted);
                LocGUI.Fit(new Rect(b.x + 14, b.y + 110, b.width - 28, 32), name, cardName, 13);
                LocGUI.Label(new Rect(b.x + 20, b.y + 152, b.width - 40, b.height - 164), desc, cardText);
                if (LocGUI.Button(b, GUIContent.none, GUIStyle.none)) { AudioManager.Sfx(Sounds.Click); lv.Choose(i); return; }
            }
            if (Button(new Rect(vw / 2f - 75, y0 + ch + 16, 150, 38), "나중에", UiTex.Chip, true, smallC)) lv.Later = true;
        }

        // ── 본진 제단에 골드 바치기 ───────────────────────
        void DrawAltarButton(Rect r)
        {
            if (GM.PortalUnit == null || GM.PortalUnit.Dead || GM.IsOver) return;
            if (Button(r, $"야영지 정비 <color=#ffb855>{GM.Gold} 골드</color>", new Color(0.16f, 0.27f, 0.36f), GM.AltarSystem.CanOpen, smallC)) GM.AltarSystem.Open();
            if (r.Contains(Event.current.mousePosition)) uiTip = "골드로 야영지를 정비합니다: 카드 받기 · 손패 바꾸기 · 모닥불 곁에서 쉬기 · 야영지 보강. 쓸 때마다 값이 오릅니다.";
        }

        static Vector2Int? QuestSpot(Quest q) => q.Target != null && !q.Target.Dead ? q.Target.Pos : q.Kind == QuestKind.Scout ? q.Dest : (Vector2Int?)null;

        // ── 목표 목록: 보물 · 퀘스트 (누르면 그곳을 비춤) ──
        List<(string text, Vector2Int? at)> TrackerRows()
        {
            var l = new List<(string text, Vector2Int? at)>();
            if (GM.BossSystem.BossDead && !GM.TreasureTaken && !GM.IsOver)
                l.Add(($"<color=#ffb855>보물상자를 챙기세요{(GM.Map.MultiFloor ? " — " + GM.Map.FloorName(GM.Map.FloorOf(GM.Map.Treasure)) : "")} (누르면 비춤)</color>", GM.Map.Treasure));
            var goal = GM.IsOver ? null : GM.FloorGoalSystem.Status();
            if (goal != null) l.Add((goal, null));
            foreach (var q in GM.WorldSystem.ActiveQuests()) l.Add((GM.WorldSystem.QuestStatus(q), QuestSpot(q)));
            return l;
        }
    }
}
