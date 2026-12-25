using System.Collections;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 대왕 슬라임 분열.
    /// - 대왕 슬라임(룸 보스)이 쓰러지면 그 자리와 옆 칸에 한 단계 작은 슬라임 두 마리로 쪼개진다.
    /// - 대왕 → 큰 슬라임 → 슬라임 덩어리 → 꼬마 슬라임: 최대 3번. 단계마다 체력 · 공격 · 방어 · 크기가 줄어든다 (Database.SlimeSplits).
    /// - 쪼개진 조각은 처음부터 깨어 있고, 부모의 등급과 거리 강화를 이어받는다. 자리가 없으면 그만큼 덜 나온다.
    /// - 보상: 한 대왕 슬라임에서 나온 조각들은 한 가족(SplitFamily)이다. 가족의 마지막 조각이 쓰러질 때
    ///   원래 보스(대왕 슬라임)의 처치 보상을 한 번에 준다. 그 전의 조각들은 보상 없음.
    /// </summary>
    public class SlimeSystem
    {
        readonly GameManager gm;
        public SlimeSystem(GameManager gm) { this.gm = gm; }

        internal bool IsSplitFamily(Unit u) => u != null && (u.SplitFamily != 0 || Database.SlimeSplits.ContainsKey(u.Def.Id));

        /// <summary>분열 가족의 한 마리가 쓰러짐: 쪼개지고, 가족이 아무도 남지 않으면 원래 보스의 보상.</summary>
        internal void SplitFamilyKilled(Unit u)
        {
            if (u.SplitFamily == 0) { u.SplitFamily = u.Uid; u.SplitRoot = u.Def.Id; }
            int made = TrySplitSlime(u);
            int left = 0;
            foreach (var x in gm.Units) if (!x.Dead && x != u && x.SplitFamily == u.SplitFamily) left++;
            if (made > 0 || left > 0)
            {
                if (gm.FogSystem.Seen(u)) gm.AddPopup(u, $"남은 조각 {left}", new Color(0.55f, 1f, 0.65f));
                return;
            }
            // 마지막 조각: 원래 보스(대왕 슬라임)의 보상을 이 자리에서
            var root = Database.Unit(u.SplitRoot) ?? u.Def;
            var old = u.SwapDef(root);
            try { gm.ActionSystem.GiveKillReward(u); }
            finally { u.SwapDef(old); }
            gm.AddLog($"<color=#7dff9a>{root.Name}의 마지막 조각까지 쓰러뜨렸습니다! 보상 획득</color>");
            gm.RunEventSystem.Stats.bosses.Add(root.Id);
            if (root.Boss)
            {
                gm.AddLog($"<color=#ffb855>{BossSystem.Titled(root.Name)} 처치!</color>");
                gm.BossSystem.OnBossSlain(u);
            }
        }

        /// <summary>두 마리로 쪼갠다. 만든 수를 돌려준다.</summary>
        internal int TrySplitSlime(Unit parent)
        {
            if (parent == null || parent.Team != Team.Enemy || gm.Map == null || gm.IsOver) return 0;
            if (!Database.SlimeSplits.TryGetValue(parent.Def.Id, out var nextId)) return 0;
            var def = Database.Unit(nextId);
            if (def == null) return 0;

            var from = parent.transform.position;
            bool seen = gm.FogSystem.Seen(parent) || gm.FogSystem.IsVisible(parent.Pos);
            int made = 0;
            for (int i = 0; i < 2; i++)
            {
                Vector2Int? spot = i == 0 && gm.AbilitySystem.IsFreeTile(parent.Pos, false) ? parent.Pos : gm.WorldSystem.FreeSpotNear(parent.Pos, 2, false);
                if (!spot.HasValue || gm.Map.FloorOf(spot.Value) != gm.Map.FloorOf(parent.Pos)) break;
                var m = gm.SpawnUnit(def, Team.Enemy, spot.Value);
                gm.TacticsSystem.SetupMonster(m, parent.Grade);
                m.Aggro = true;
                m.Tier = parent.Tier;
                m.SplitFamily = parent.SplitFamily;
                m.SplitRoot = parent.SplitRoot;
                gm.WorldSystem.ApplyDistanceScaling(m);
                gm.StartCoroutine(SlimeHop(m, from, i * 0.08f));
                made++;
            }
            if (made == 0) return 0;

            if (seen)
            {
                Art.Vfx("vfx_goop", from + Vector3.up * 0.4f, 0.5f, 2f, gm.root);
                gm.BoardBuilder.Shake(0.15f);
                AudioManager.Sfx(Sounds.WallBreak, 0.35f);
            }
            gm.AddLog($"<color=#7dff9a>{parent.Def.Name}이(가) 쪼개져 {def.Name} {made}마리가 되었습니다! (조각이 모두 쓰러지면 보상)</color>" + (seen ? "" : " (어둠 속)"));
            return made;
        }

        /// <summary>쪼개진 조각: 부모 자리에서 작게 튀어나와 제 칸으로 뛰어간다 (8fps 단계).</summary>
        internal IEnumerator SlimeHop(Unit u, Vector3 from, float delay)
        {
            if (u == null) yield break;
            var to = GameManager.GridToWorld(u.Pos);
            u.transform.position = from;
            u.transform.localScale = Vector3.one * 0.3f;
            if (delay > 0f) yield return new WaitForSeconds(delay);
            const float dur = 0.4f;
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / dur);
                if (u == null || u.Dead) yield break;
                float k = Mathf.Floor(t * dur * ModelAnimator.Fps) / (dur * ModelAnimator.Fps);   // 픽셀 느낌: 8fps로 끊어서
                if (t >= 1f) k = 1f;
                u.transform.position = Vector3.Lerp(from, to, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 0.6f);
                float s = k < 0.8f ? Mathf.Lerp(0.3f, 1.1f, k / 0.8f) : Mathf.Lerp(1.1f, 1f, (k - 0.8f) / 0.2f);
                u.transform.localScale = Vector3.one * s;
                yield return null;
            }
            if (u == null || u.Dead) yield break;
            u.transform.position = GameManager.GridToWorld(u.Pos);
            u.transform.localScale = Vector3.one;
        }
    }
}
