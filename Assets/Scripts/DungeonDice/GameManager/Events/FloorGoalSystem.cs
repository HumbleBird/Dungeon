using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    [Serializable] public class FloorGoal { public int floor, kind, need, count; public bool done; }   // kind: 0 처치 · 1 상자 · 2 탐험

    /// <summary>층마다 하나씩 있는 가벼운 목표. 안 해도 불이익은 없고, 해내면 작은 보상 (처치 → 골드 · 상자 → 아이템 카드 · 탐험 → 카드).</summary>
    public class FloorGoalSystem
    {
        readonly GameManager gm;
        public FloorGoalSystem(GameManager gm) { this.gm = gm; }

        internal List<FloorGoal> Goals = new List<FloorGoal>();

        internal void Reset() => Goals.Clear();

        /// <summary>그 층에 실제로 있는 것으로만 정한다 (상자가 모자란 층에 상자 목표를 주지 않는다).</summary>
        internal void Setup()
        {
            Goals.Clear();
            for (int f = 0; f < gm.Map.FloorCount; f++)
            {
                int foes = 0, chests = 0, rooms = 0;
                foreach (var u in gm.Units) if (u.Team == Team.Enemy && !u.IsBuilding && !u.Dead && gm.Map.FloorOf(u.Pos) == f) foes++;
                foreach (var kv in gm.Map.Items) if (kv.Value is ItemType.Chest or ItemType.CursedChest && gm.Map.FloorOf(kv.Key) == f) chests++;
                for (int r = 0; r < gm.Map.Rooms.Count; r++) if (r != gm.Map.SpawnRoom && FloorOfRoom(r) == f) rooms++;
                var opts = new List<FloorGoal>();
                if (foes >= ContentTuning.GoalSlay + 2) opts.Add(new FloorGoal { floor = f, kind = 0, need = ContentTuning.GoalSlay });
                if (chests > ContentTuning.GoalChests) opts.Add(new FloorGoal { floor = f, kind = 1, need = ContentTuning.GoalChests });
                if (rooms >= 3) opts.Add(new FloorGoal { floor = f, kind = 2, need = Mathf.CeilToInt(rooms * ContentTuning.GoalExplore) });
                if (opts.Count > 0) Goals.Add(opts[UnityEngine.Random.Range(0, opts.Count)]);
            }
        }

        int FloorOfRoom(int r) { var c = gm.Map.Rooms[r].center; return gm.Map.FloorOf(new Vector2Int((int)c.x, (int)c.y)); }

        internal void Progress(int kind, Vector2Int at)
        {
            var g = Goals.Find(x => !x.done && x.kind == kind && x.floor == gm.Map.FloorOf(at));
            if (g == null || gm.IsOver || ++g.count < g.need) return;
            g.done = true;
            string reward;
            if (kind == 0) { gm.Gold += ContentTuning.GoalGold; reward = $"+{ContentTuning.GoalGold} 골드"; }
            else if (kind == 1) { gm.ItemSystem.GiveItemCard(gm.ItemSystem.RandomItem(), "층 목표"); reward = "아이템 카드"; }
            else { gm.CardSystem.DrawCard("층 목표"); reward = "보상 카드"; }
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
            gm.WorldSystem.ShowAlert("층 목표 달성!", $"{Name(g)} — {reward}");
            gm.AddLog($"<color=#ffb855>층 목표 달성! {Name(g)} — {reward}</color>");
        }

        static string Name(FloorGoal g) => g.kind == 0 ? $"적 {g.need}마리 처치" : g.kind == 1 ? $"상자 {g.need}개 열기" : $"방 {g.need}곳 탐험";
        static string RewardName(FloorGoal g) => g.kind == 0 ? $"{ContentTuning.GoalGold} 골드" : g.kind == 1 ? "아이템 카드" : "카드";

        /// <summary>지금 보는 층의 목표 한 줄 (없거나 끝났으면 null).</summary>
        public string Status()
        {
            var g = Goals.Find(x => x.floor == gm.FloorSystem.ViewFloor && !x.done);
            return g == null ? null : $"층 목표: {Name(g)} — {g.count}/{g.need} (보상: {RewardName(g)})";
        }
    }
}
