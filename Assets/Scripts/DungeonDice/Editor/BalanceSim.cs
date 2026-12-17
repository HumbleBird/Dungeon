using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// 밸런스 시뮬레이터 (메뉴: Dungeon/Balance Sim). 씬 없이 Database 수치만으로 몬테카를로 전투를 돌린다.
    /// 1) 1대1 총당 승률표 (모든 전투 유닛 × 모든 전투 유닛, 선공 번갈아)  2) 파티 대 무리 시나리오 (아래 Scenarios를 고쳐 쓴다)
    /// 결과: Console 요약 + Logs/balance_sim.csv.
    /// shortcut: 이동 · 사거리 · 범위 · 태세 · 아이템 · 치유/버프 · 보스 패턴은 무시하고 "붙어서 AP를 효율 좋은 공격에 쓰는" 단순 모델이다.
    /// 절대 수치보다 "직업/몬스터끼리의 상대 강약"을 보는 용도 (예: 한 손 광전사가 두 손보다 센가). 정밀하게 하려면 GameManager 헤드리스 모드가 필요.
    /// </summary>
    public static class BalanceSim
    {
        const int Trials = 400, MaxRounds = 40;

        // 파티 시나리오: "이름", 아군 (id, 레벨), 적 (id, 수)
        static readonly (string name, (string id, int lv)[] heroes, (string id, int n)[] foes)[] Scenarios =
        {
            ("전열 3 vs 해골 4", new[] { ("warrior", 1), ("knight", 1), ("berserker", 1) }, new[] { ("skeleton", 4) }),
            ("균형 4 vs 구울 2 + 좀비 2", new[] { ("knight", 1), ("archer", 1), ("mage", 1), ("cleric", 1) }, new[] { ("ghoul", 2), ("zombie", 2) }),
            ("균형 4 vs 오크 2", new[] { ("knight", 1), ("archer", 1), ("mage", 1), ("cleric", 1) }, new[] { ("orc", 2) }),
            // 보스 (패턴 · 소환 · 지형 기믹은 모델에 없음 — 순수 수치 비교, 호위병 포함. 아군 Lv2)
            ("균형 4(Lv2) vs 오크 족장 + 해골 2 + 궁수", new[] { ("knight", 2), ("archer", 2), ("mage", 2), ("cleric", 2) }, new[] { ("orc", 1), ("skeleton", 2), ("skel_archer", 1) }),
            ("균형 4(Lv2) vs 독거미 여왕 + 새끼 3", new[] { ("knight", 2), ("archer", 2), ("mage", 2), ("cleric", 2) }, new[] { ("boss_spider", 1), ("spiderling", 3) }),
            ("균형 4(Lv2) vs 도살 거인 + 해골 2 + 궁수", new[] { ("knight", 2), ("archer", 2), ("mage", 2), ("cleric", 2) }, new[] { ("boss_zombie", 1), ("skeleton", 2), ("skel_archer", 1) }),
            ("균형 4(Lv2) vs 해골 지네 + 해골 2 + 궁수", new[] { ("knight", 2), ("archer", 2), ("mage", 2), ("cleric", 2) }, new[] { ("boss_centipede", 1), ("skeleton", 2), ("skel_archer", 1) }),
            ("균형 4(Lv2) vs 보스 슬라임 + 슬라임 3", new[] { ("knight", 2), ("archer", 2), ("mage", 2), ("cleric", 2) }, new[] { ("boss_slime", 1), ("slime", 3) }),
            ("도적 포함 4(Lv1) vs 미믹 1 (기습 없음)", new[] { ("warrior", 1), ("rogue", 1), ("archer", 1), ("cleric", 1) }, new[] { ("mimic", 1) }),
            ("균형 4 vs 슬라임 5", new[] { ("knight", 1), ("archer", 1), ("mage", 1), ("rogue", 1) }, new[] { ("slime", 5) }),
        };

        class F
        {
            public string Id; public int Hp, Atk, Def, Acc, Eva, Crit, CritDmg, DiceN, DiceS, MaxAp, StunCh;
            public AbilityDef[] Abs; public int Dot, DotTurns; public int StunLeft;
            public bool Alive => Hp > 0;
        }

        static F Make(string id, int lv)
        {
            var d = Database.Units[id];
            var f = new F
            {
                Id = id, Hp = d.MaxHp + Leveling.LevelHp(lv, d.MaxHp), Atk = d.Atk + Leveling.LevelAtk(lv, d.Atk), Def = d.Defense,
                Acc = d.Accuracy, Eva = d.Evasion, Crit = d.CritChance, CritDmg = d.CritDamage, DiceN = d.DiceCount, DiceS = d.DiceSides, MaxAp = d.MaxAp, StunCh = d.StunChance,
            };
            f.Abs = d.Abilities.Select(a => Database.Abilities.TryGetValue(a, out var ab) ? ab : null)
                .Where(a => a != null && a.Effects.Any(e => e.Kind == EffectKind.Damage || e.Kind == EffectKind.Dot) && a.MpCost == 0).ToArray();
            return f;
        }

        static int Ap(F f, System.Random r)
        {
            int ap = 0; for (int i = 0; i < f.DiceN; i++) ap += r.Next(1, f.DiceS + 1);
            return f.MaxAp > 0 ? System.Math.Min(ap, f.MaxAp) : ap;
        }

        static float Expected(F a, F t, AbilityDef ab)
        {
            float dmg = 0;
            foreach (var e in ab.Effects)
            {
                if (e.Kind == EffectKind.Damage) dmg += System.Math.Max(1, e.Amount + (e.AddAtk ? a.Atk : 0) - t.Def);
                else if (e.Kind == EffectKind.Dot) dmg += e.Amount * e.Duration;
            }
            return dmg;
        }

        static void Act(F a, F t, System.Random r)
        {
            if (a.StunLeft > 0) { a.StunLeft--; return; }
            int ap = Ap(a, r);
            while (ap > 0 && t.Alive)
            {
                AbilityDef best = null; float bs = 0;
                foreach (var ab in a.Abs) if (ab.ApCost <= ap) { float s = Expected(a, t, ab) / System.Math.Max(1, ab.ApCost); if (s > bs) { bs = s; best = ab; } }
                if (best == null) return;
                ap -= best.ApCost;
                if (r.Next(100) >= System.Math.Max(Database.MinHitChance, System.Math.Min(100, a.Acc - t.Eva))) continue;
                bool crit = r.Next(100) < a.Crit;
                foreach (var e in best.Effects)
                {
                    if (e.Kind == EffectKind.Damage)
                    {
                        int dmg = e.Amount + (e.AddAtk ? a.Atk : 0);
                        if (crit) dmg = System.Math.Max(dmg + 1, dmg * a.CritDmg / 100);
                        t.Hp -= System.Math.Max(1, dmg - t.Def);
                    }
                    else if (e.Kind == EffectKind.Dot) { t.Dot = System.Math.Max(t.Dot, e.Amount); t.DotTurns = System.Math.Max(t.DotTurns, e.Duration); }
                }
                if (a.StunCh > 0 && r.Next(100) < a.StunCh) t.StunLeft = 1;
            }
        }

        static void Tick(F f) { if (f.DotTurns > 0) { f.Hp -= f.Dot; f.DotTurns--; } }

        /// <summary>팀 A가 선공. 각자 살아있는 첫 상대를 때린다 (체력이 낮은 쪽 우선). 반환: A 승리 여부, 라운드 수.</summary>
        static bool Fight(List<F> A, List<F> B, System.Random r, out int rounds)
        {
            for (rounds = 1; rounds <= MaxRounds; rounds++)
            {
                foreach (var (me, foe) in new[] { (A, B), (B, A) })
                {
                    foreach (var f in me.ToList())
                    {
                        if (!f.Alive) continue;
                        var t = foe.Where(x => x.Alive).OrderBy(x => x.Hp).FirstOrDefault();
                        if (t == null) break;
                        Act(f, t, r);
                    }
                }
                A.ForEach(Tick); B.ForEach(Tick);
                bool a = A.Any(x => x.Alive), b = B.Any(x => x.Alive);
                if (!a || !b) return a;
            }
            return A.Count(x => x.Alive) > B.Count(x => x.Alive);
        }

        /// <summary>터미널 실행: Unity -batchmode -quit -executeMethod DungeonDice.EditorTools.BalanceSim.RunBatch</summary>
        public static void RunBatch() => Run();

        [MenuItem("Dungeon/Balance Sim")]
        public static void Run()
        {
            var _ = Database.Units.Count;   // 정적 생성자 실행
            var r = new System.Random(12345);
            var ids = Database.Units.Values.Where(u => !u.IsBuilding && !u.IsObstacle && u.Npc == NpcKind.None && !u.IsWagon && !u.IsSpawner && u.Atk > 0 && !u.Boss && !u.Id.StartsWith("king_slime_"))
                .Select(u => u.Id).ToList();
            var csv = new StringBuilder("A\\B," + string.Join(",", ids) + "\n");
            var avg = new Dictionary<string, float>();
            foreach (var a in ids)
            {
                var row = new StringBuilder(a); float sum = 0;
                foreach (var b in ids)
                {
                    int win = 0;
                    for (int i = 0; i < Trials; i++)
                    {
                        bool first = i % 2 == 0;
                        var A = new List<F> { Make(a, 1) }; var B = new List<F> { Make(b, 1) };
                        bool aw = first ? Fight(A, B, r, out _) : !Fight(B, A, r, out _);
                        if (aw) win++;
                    }
                    float p = win / (float)Trials; sum += p; row.Append(',').Append((p * 100).ToString("F0"));
                }
                csv.AppendLine(row.ToString()); avg[a] = sum / ids.Count;
            }
            var sb = new StringBuilder("== 1대1 평균 승률 (50% 가 균형) ==\n");
            foreach (var kv in avg.OrderByDescending(k => k.Value)) sb.AppendLine($"{kv.Key,-14} {kv.Value * 100:F0}%   (HP {Database.Units[kv.Key].MaxHp} ATK {Database.Units[kv.Key].Atk} DEF {Database.Units[kv.Key].Defense})");
            sb.AppendLine("\n== 파티 시나리오 (아군 승률 / 평균 라운드) ==");
            csv.AppendLine("\nscenario,heroWin%,avgRounds");
            foreach (var s in Scenarios)
            {
                int win = 0, rs = 0;
                for (int i = 0; i < Trials; i++)
                {
                    var A = s.heroes.Select(h => Make(h.id, h.lv)).ToList();
                    var B = s.foes.SelectMany(f => Enumerable.Range(0, f.n).Select(_ => Make(f.id, 1))).ToList();
                    if (Fight(A, B, r, out int rd)) win++;
                    rs += rd;
                }
                sb.AppendLine($"{s.name,-28} {win * 100f / Trials:F0}%  {rs / (float)Trials:F1}R");
                csv.AppendLine($"{s.name},{win * 100f / Trials:F0},{rs / (float)Trials:F1}");
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/balance_sim.csv", csv.ToString(), new UTF8Encoding(true));
            Debug.Log(sb.ToString() + "\n상세 표: Logs/balance_sim.csv");
        }
    }
}
