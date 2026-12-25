using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>한 판의 흐름 UI: 레벨 업 선택 · 본진 제단 버튼 · 목표 목록.</summary>
    public partial class GameUI
    {
        // ── 레벨 업: 셋 중 하나 고르기 (클릭/터치만) ──────
        void DrawLevelUp()
        {
            var lv = GM.LevelUpSystem;
            var c = GM.CanControl && !GM.IsOver ? lv.Current : null;
            if (c == null || GM.ItemSystem.PendingSwap != null || tutShow != null) return;
            if (lv.Later)
            {
                if (Button(new Rect(vw / 2f - 90, 112, 180, 28), $"<b>레벨 업 선택 {lv.Queue.Count}</b>", new Color(0.5f, 0.38f, 0.1f), true, smallC)) lv.Later = false;
                return;
            }
            const float cw = 190f, gap = 10f;
            int n = c.Options.Count;
            float w = n * cw + (n - 1) * gap + 28;
            var r = new Rect((vw - w) / 2f, vh * 0.27f, w, 206);
            Panel(r);
            Fill(new Rect(r.x + 8, r.y + 36, r.width - 16, 2), UiTex.Amber);
            Shadow(new Rect(r.x, r.y + 10, r.width, 24), $"<b><color=#ffb855>{c.Unit.Def.Name} 레벨 업!</color></b> Lv.{c.Level}", labelC, Color.white);
            for (int i = 0; i < n; i++)
            {
                var (kind, name, desc) = LevelUpSystem.Info(c.Options[i]);
                var b = new Rect(r.x + 14 + i * (cw + gap), r.y + 40, cw, 118);
                bool perk = LevelUpSystem.IsPerk(c.Options[i]);
                bool hit = Button(b, "", perk ? new Color(0.17f, 0.24f, 0.2f) : new Color(0.24f, 0.18f, 0.32f));
                LocGUI.Label(new Rect(b.x, b.y + 8, b.width, 18), $"<color={(perk ? "#a3e635" : "#c9a0ff")}>{kind}</color>", tinyC);
                LocGUI.Label(new Rect(b.x, b.y + 26, b.width, 24), $"<b>{name}</b>", labelC);
                LocGUI.Label(new Rect(b.x + 10, b.y + 52, b.width - 20, 62), desc, tinyWrap);
                if (hit) { lv.Choose(i); return; }
            }
            if (Button(new Rect(r.center.x - 60, r.yMax - 40, 120, 30), "나중에", UiTex.Chip, true, smallC)) lv.Later = true;
        }

        // ── 본진 제단에 골드 바치기 ───────────────────────
        void DrawAltarButton(Rect r)
        {
            if (GM.PortalUnit == null || GM.PortalUnit.Dead || GM.IsOver) return;
            if (Button(r, $"본진 제단 <color=#ffb855>{GM.Gold} 골드</color>", new Color(0.16f, 0.27f, 0.36f), GM.AltarSystem.CanOpen, smallC)) GM.AltarSystem.Open();
            if (r.Contains(Event.current.mousePosition)) uiTip = "본진 제단에 골드를 바칩니다: 카드 받기 · 손패 바꾸기 · 주변 아군 회복 · 제단 강화. 쓸 때마다 값이 오릅니다.";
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
