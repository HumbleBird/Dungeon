using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 테스트 씬 (Assets/Scenes/Test.unity). 에디터에서 이 씬을 열고 Play 하면 바로 시험용 판이 시작된다.
    /// - 다층 던전(기본 3층, 개발자 창 → 수치 조정 → 생성 → 테스트 씬 층 수) · 맵 전체 보기 · 골드 999 · 개발자 창(F1)이 열린 채로 시작
    /// - 본진 옆에 덱의 유닛 4종(굴린 상태가 아님)과, 몇 칸 앞에 연습 상대 몬스터 3마리를 놓는다
    /// - 웨이브 · 상인 · 벽 기습 같은 돌발 이벤트는 꺼짐 (개발자 창 → 이벤트 탭에서 "지금"으로 직접 발생 가능)
    /// - 저장 슬롯 · 캠프 자원 · 업적 · 난이도 해금에 영향을 주지 않는다 (진행이 섞이지 않게)
    /// 타이틀/캠프를 거치지 않으므로 지도자/덱은 캠프에서 마지막으로 고른 것.
    /// </summary>
    public class TestSceneSetup
    {
        readonly GameManager gm;
        public TestSceneSetup(GameManager gm) { this.gm = gm; }

        public const string TestSceneName = "Test";

        /// <summary>테스트 씬에서 실행 중 (GameBootstrap이 켠다).</summary>
        public static bool TestMode;

        /// <summary>테스트 씬에서 꺼 두는 돌발 이벤트.</summary>
        internal bool EventsBlockedByTest => TestMode;

        /// <summary>새 판 직후: 시험하기 좋은 상태로 만든다.</summary>
        internal void SetupTestRun()
        {
            if (!TestMode) return;
            gm.Gold = 999;
            if (!gm.DevTools.DevReveal) gm.DevTools.DevToggleReveal();
            gm.ui.DevOpen = DevAccess.Allowed;

            // 본진 옆에 아군 4종 (덱의 유닛 카드에서, 없으면 기본 유닛)
            var unitIds = new List<string>();
            var deck = RunConfig.Current.Deck;
            if (deck != null)
                foreach (var id in deck)
                    if (Database.Cards.TryGetValue(id, out var c) && c.Type == CardType.Unit && !unitIds.Contains(c.Ref)) unitIds.Add(c.Ref);
            foreach (var c in Database.Cards.Values)
            {
                if (unitIds.Count >= 4) break;
                if (c.Type == CardType.Unit && c.Grade == 0 && !c.Unique && !unitIds.Contains(c.Ref)) unitIds.Add(c.Ref);
            }
            int placed = 0;
            foreach (var p in TilesNear(gm.Map.Portal, 1, 3))
            {
                if (placed >= 4 || placed >= unitIds.Count) break;
                var def = Database.Unit(unitIds[placed]);
                if (def == null || !gm.AbilitySystem.IsFreeTile(p, def.Flying)) continue;
                var u = gm.SpawnUnit(def, Team.Player, p);
                u.SummonSick = false;
                placed++;
            }

            // 연습 상대: 본진에서 5~8칸 떨어진 곳에 가까운 거리의 몬스터 3마리 (깨어 있지 않음)
            int foes = 0;
            foreach (var p in TilesNear(gm.Map.Portal, 5, 8))
            {
                if (foes >= 3) break;
                if (!gm.AbilitySystem.IsFreeTile(p) || gm.Map.Get(p) == TileType.Spawn || gm.Map.Traps.ContainsKey(p)) continue;
                var (id, grade) = TacticsSystem.ParseMonster(DungeonMap.PickEnemy(0.2f + foes * 0.2f));
                var def = Database.Unit(id);
                if (def == null) continue;
                gm.TacticsSystem.SetupMonster(gm.SpawnUnit(def, Team.Enemy, p), foes == 2 ? 1 : grade);
                foes++;
            }
            // 시작 아이템은 일반 출정과 같다: 출정 지급 횃불 1개 (ApplyCampBonuses). 다른 아이템은 개발자 창에서 지급
            gm.CombatSystem.RefreshSynergies();
            gm.FogSystem.fogDirty = true;
            gm.WorldSystem.ShowAlert("테스트 씬", $"{(gm.Map.MultiFloor ? $"{gm.Map.FloorCount}층 던전 (야영지 {gm.Map.FloorName(gm.Map.FloorOf(gm.Map.Portal))})" : "단층 던전")} · 골드 999 · 맵 전체 보기 · 돌발 이벤트 꺼짐. 저장/캠프 자원/업적에는 남지 않습니다. F1: 개발자 창");
            gm.AddLog("<color=#9fffb0>[테스트 씬] 야영지 옆에 아군 4명, 앞쪽에 연습 상대 3마리. 개발자 창(F1)의 소환·생성·몬스터·이벤트 탭으로 상황을 만드세요.</color>");
        }

        /// <summary>중심에서 거리(맨해튼) min~max인 칸, 가까운 순.</summary>
        internal List<Vector2Int> TilesNear(Vector2Int c, int min, int max)
        {
            var list = new List<Vector2Int>();
            for (int dx = -max; dx <= max; dx++)
            for (int dy = -max; dy <= max; dy++)
            {
                int d = Mathf.Abs(dx) + Mathf.Abs(dy);
                if (d < min || d > max) continue;
                var p = c + new Vector2Int(dx, dy);
                if (gm.Map.InBounds(p) && gm.Map.IsPassable(p, false) && gm.Map.FloorOf(p) == gm.Map.FloorOf(c)) list.Add(p);
            }
            list.Sort((a, b) => GameManager.Manhattan(a, c).CompareTo(GameManager.Manhattan(b, c)));
            return list;
        }
    }
}
