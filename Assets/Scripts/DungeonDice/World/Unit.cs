using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>든 무기 종류: 태세 동작을 고른다 (ArtCatalog.Stances).</summary>
    public enum GearKind { Great, Shield, Bow, Staff, Holy, Dagger }

    public enum OrderKind { None, Move, Attack }

    /// <summary>예약된 행동 (주사위를 굴리지 않은 채 턴을 넘기면 자동으로 굴려 실행).</summary>
    public class UnitOrder
    {
        public OrderKind Kind;
        public Vector2Int Dest;          // 이동 목적지
        public Unit Target;              // 공격 대상
        public List<Vector2Int> Path;    // 화살표 표시용 캐시
        public int PathFrame = -999;
    }

    /// <summary>맵 위의 유닛/건물. 로직 상태와 외형(모델, 애니메이션, 색)을 함께 가진다.</summary>
    public class Unit : MonoBehaviour
    {
        public UnitDef Def { get; private set; }

        /// <summary>보상 계산용으로 잠깐 다른 정의를 쓴다 (분열 가족의 마지막 조각 → 원래 보스 보상). 이전 정의를 돌려준다.</summary>
        public UnitDef SwapDef(UnitDef d) { var old = Def; if (d != null) Def = d; return old; }
        public Team Team { get; private set; }
        public int Hp;
        public int Mp;
        public int Shield;
        public Stance Stance;
        public Vector2Int Pos;
        public int Ap;
        public int BonusAp;
        public bool Rolled;
        public bool Aggro;
        public bool Dead;
        public bool StunnedThisTurn;
        /// <summary>망가진 건물: 효과가 모두 꺼진 중립 방해물. 골드로 재건/철거하거나 공격해서 완전히 부술 수 있다.</summary>
        public bool Broken { get; private set; }

        // 저주 상자 시련 보상 (영구)
        public int BonusAtk;
        public int BonusMaxHp;
        public int BonusApPerTurn;
        /// <summary>암흑 상인 거래로 얻은 영구 방어 / 회피.</summary>
        public int BonusDef, BonusEvasion;
        public readonly List<Status> Statuses = new List<Status>();

        // 명령 / 잠금
        public bool Locked;               // 잠금: 풀어주기 전까지 매 턴 행동 완료 (잠글 때의 태세 유지)
        public Stance LockedStance;
        public int VigilAp;               // 경계를 걸기 전 상태: 0 = 아직 안 굴림, n = 굴려서 AP n-1 남아 있었음 (풀면 그대로 돌려줌)
        public bool LockedFresh;          // 이번 턴에 굴리기 전에 잠갔음 (풀면 다시 행동 가능)
        public bool MoveSpent;            // 이번 턴엔 더 이동할 수 없음: 공격했거나 (도트·함정이 아닌) 공격을 받음. 이동만 했다면 AP가 남는 한 계속 이동 가능
        public bool SummonSick;           // 이번 턴에 소환됨 → 행동 완료
        public UnitOrder Order;
        public bool Vigil;                // 경계: 풀기 전까지 매 턴 행동 완료. 공격받으면 공격한 적을 공격 예약 → 다음 내 턴 시작에 자동으로 반격
        public int Hotkey;                // 숫자 단축키 (1~9, 10 = 0키). 0 = 없음
        public int SplitFamily;           // 분열 몬스터(대왕 슬라임) 가족 번호 (0 = 없음): 가족이 모두 쓰러져야 보상
        public string SplitRoot;          // 분열 가족의 원래 몬스터 Id (보상 기준)
        public bool AttackReveal;         // 시야 밖의 적이 공격하는 동안만 보임
        public int LastAbility = -1;      // 마지막으로 적에게 쓴 스킬 (적 클릭 시 그대로 다시 사용)
        public int StickyAbility = -1;    // 더블클릭으로 고정한 스킬 (StickyTurn 턴에만)
        public int StickyTurn;
        public List<Vector2Int> PatrolPoints; // 순찰 지점 (적). null이면 순찰하지 않음
        public int PatrolIdx;

        // 특수 유닛 상태
        public float Tier;                // 본진에서의 거리 비율 0~1 (둥지/생성된 몬스터 보상)
        public bool DistScaled;           // 거리 강화가 이미 적용됨
        public int SpawnCooldown;
        public bool SpawnerActive;
        public Unit SpawnedBy;
        public string QuestId;            // 퀘스트 대상 (현상수배/마차)
        public int NpcCooldown;           // 순례자 치유 대기 턴
        public bool Talked;
        public List<string> Stock;        // 상인 물건 (카드 Id)
        public List<string> Bag = new List<string>();   // 소모품 가방 (아이템 Id)
        // shortcut: 저장하지 않음 — 이어하기 하면 다시 장착 상태, 남겨야 하면 RunSaveSystem에 추가
        public readonly HashSet<string> UnloadedArrows = new HashSet<string>();   // 가방에 있지만 장착을 끈 특수 화살 (아이템 Id)
        /// <summary>특수 화살을 가방에 넣을 수 있는 유닛: 활을 쓰는 계열 (잠입 · 원거리).</summary>
        public static bool ArrowUser(string unitId) => Database.LineOf(unitId) == ClassLine.Stealth;
        public string Hand1, Hand2;       // 장비 (한손 두 개, 또는 양손 하나 = Hand1)
        public bool UsingAlt;             // 무기 전환: 보조 무기를 들었다 (UnitDef.AltWeapon)

        // 레벨 (Leveling): 아군 유닛만
        public int Level = 1, Xp;
        public readonly List<string> Learned = new List<string>();   // 레벨이 올라 배운 기술 (Lv1 기본 기술 말고)
        public bool UsesLevels => IsPlayer && !IsBuilding && !Def.IsWagon && !Def.IsObstacle;
        /// <summary>아직 배우지 못한 기술인가 (기본 기술 · 보조 무기 전용 기술은 언제나 쓸 수 있음).</summary>
        public bool SkillLocked(string id)
        {
            if (!UsesLevels) return false;
            int i = System.Array.IndexOf(Def.Abilities, id);
            return i >= Leveling.BaseSkillCount(Def) && !Learned.Contains(id);
        }
        string[] abCache;
        bool abCacheAlt;
        int abCacheLearned = -1;
        string abCacheHands;

        // 손 칸 장비 (StartHands 유닛): 근접 무기를 들어야 무기 기술, 활이면 사격, 지팡이면 지팡이 공격, 방패면 방패 기술 · 방어 태세
        public bool HandGear => Def.StartHands != null && !UsingAlt;
        public string[] StashedHands;     // 두손 검으로 바꾼 동안 넣어 둔 손 장비
        bool HoldsAny(System.Predicate<ItemDef> f) => (ItemDb.Get(Hand1) is ItemDef a && f(a)) || (ItemDb.Get(Hand2) is ItemDef b && f(b));
        /// <summary>방패로 막는 유닛 (기사 · 성기사): 방패를 들어야 방어 태세를 쓴다. 두손 검을 들었으면 막을 수 없다.</summary>
        bool GuardsWithShield => Def.StartHands != null && System.Array.Exists(Def.StartHands, id => ItemDb.Get(id)?.ShieldItem ?? false);
        public bool HoldsShield => !GuardsWithShield || (!UsingAlt && HoldsAny(d => d.ShieldItem));
        public bool HoldsBow => HandGear ? HoldsAny(d => d.Category == WeaponCat.Bow) : System.Array.IndexOf(Def.Abilities, "shoot") >= 0 && !UsingAlt;
        /// <summary>무기가 있어야 쓰는 기술인데 그 무기를 들지 않았다. 여기 없는 기술(은신 · 갈고리 · 마법 …)은 직업 고유 기술이라 무기와 상관없다.</summary>
        bool HandBlocked(string id) => HandGear && AbilityDef.BaseId(id) switch
        {
            "slash" => !HoldsAny(d => WeaponAttack(d.Category) == "slash"),
            "stab" => !HoldsAny(d => d.Category == WeaponCat.Dagger),
            "poison_blade" => !HoldsAny(d => d.IsWeapon),
            "whirlwind" => !HoldsAny(d => d.IsWeapon && d.Kind == ItemKind.TwoHand),
            "staff" => !HoldsAny(d => d.Category == WeaponCat.Staff),
            "shoot" or "spread_shot" or "shoot_fire" or "shoot_poison" => !HoldsBow,
            "shield_bash" => !HoldsAny(d => d.ShieldItem),
            _ => false,
        };

        /// <summary>든 장비가 주는 기술: 단검 → 찌르기, 지팡이 → 휘두르기, 활 → 사격, 방패 → 방패 강타, 그 밖 근접 무기 → 베기 (양손이면 회전베기도).</summary>
        static IEnumerable<string> GearSkills(ItemDef d)
        {
            if (WeaponAttack(d.Category) is string a) yield return a;
            if (d.IsWeapon && d.Kind == ItemKind.TwoHand) yield return "whirlwind";
            if (d.Category == WeaponCat.Bow) yield return "shoot";
            if (d.ShieldItem) yield return "shield_bash";
        }
        /// <summary>지금 쓸 수 있는 기술 (무기 · 레벨 반영).</summary>
        public string[] Abilities
        {
            get
            {
                var raw = UsingAlt && Def.AltAbilities != null ? Def.AltAbilities : Def.Abilities;
                if (!UsesLevels && !HandGear && Bag.Count == 0 && Hand1 == null && Hand2 == null) return raw;
                string hands = Hand1 + "|" + Hand2 + "|" + string.Join(",", Bag) + "|" + string.Join(",", UnloadedArrows);
                if (abCache == null || abCacheAlt != UsingAlt || abCacheLearned != Learned.Count || abCacheHands != hands)
                {
                    var l = new List<string>();
                    foreach (var id in raw) if (!SkillLocked(id) && !HandBlocked(id)) l.Add(id);
                    foreach (var h in new[] { Hand1, Hand2 })
                        if (ItemDb.Get(h) is ItemDef hi)
                            foreach (var g in GearSkills(hi))
                                if (!SkillLocked(g) && !l.Exists(x => AbilityDef.BaseId(x) == g)) l.Add(g);
                    // 가방의 폭탄 · 수리검 · 특수 화살: 기술 목록 뒤에 (행동 ▶ 아이템에서 고른다)
                    foreach (var b in Bag)
                        if (ItemDb.Get(b) is ItemDef bi && bi.Grants != null && !l.Contains(bi.Grants) && (!bi.NeedsBow || (HoldsBow && !UnloadedArrows.Contains(ItemDb.BaseId(b))))) l.Add(bi.Grants);
                    abCache = l.ToArray(); abCacheAlt = UsingAlt; abCacheLearned = Learned.Count; abCacheHands = hands;
                }
                return abCache;
            }
        }
        /// <summary>이 기술이 든 무기로 하는 일반 공격인가 (베기 · 찌르기 · 지팡이 휘두르기).</summary>
        public static bool IsWeaponAttack(string abilityId) => AbilityDef.BaseId(abilityId) is "slash" or "stab" or "staff";

        /// <summary>이 공격을 하는 주워 든 무기 (처음부터 든 직업 무기는 제외). 없으면 null.</summary>
        ItemDef PickedWeaponFor(string abilityId)
        {
            if (!IsWeaponAttack(abilityId)) return null;
            foreach (var h in new[] { Hand1, Hand2 })
                if (ItemDb.Get(h) is ItemDef d && !IsStartItem(h) &&
                    WeaponAttack(d.Category) == AbilityDef.BaseId(abilityId)) return d;
            return null;
        }

        static string WeaponAttack(WeaponCat c) => c switch
        {
            WeaponCat.Dagger => "stab",
            WeaponCat.Staff => "staff",
            WeaponCat.Blade or WeaponCat.Greatsword or WeaponCat.Axe or WeaponCat.Blunt => "slash",
            _ => null,
        };
        public string AnimSet => UsingAlt && Def.AltAnimSet != null ? Def.AltAnimSet : Def.AnimSet;
        /// <summary>고유 두 손 무기 대신 양손 장비를 들 수 있는 상태 (전사 · 광전사 · 검객이 두손 검을 쓰는 중).</summary>
        public bool CanHoldTwoHandGear => Def.TwoHandGear && !UsingAlt;
        /// <summary>지금 든 양손 장비 아이템 (직업 기본 무기는 아님). 없으면 null.</summary>
        public ItemDef TwoHandItem => ItemDb.Get(Hand1) is ItemDef d && d.Kind == ItemKind.TwoHand && d.IsWeapon && !IsStartItem(d.Id) ? d : null;
        /// <summary>직업이 처음부터 든 장비인가 (능력치가 유닛 기본값에 이미 들어 있다).</summary>
        public bool IsStartItem(string id) => id != null && Def.StartHands != null && System.Array.IndexOf(Def.StartHands, id) >= 0;
        /// <summary>양손 장비를 들어 고유 무기를 내려놓았다.</summary>
        bool NativeSwapped => CanHoldTwoHandGear && TwoHandItem != null;
        public string WeaponName => UsingAlt ? Def.AltWeapon : NativeSwapped ? TwoHandItem.Name
            : HandGear ? (ItemDb.Get(Hand1) ?? ItemDb.Get(Hand2))?.Name ?? "맨손" : Def.BaseWeapon;
        /// <summary>지금 무기가 한 손 무기인가 (무기 전환 메뉴의 한 손 / 양 손).</summary>
        public bool OneHanded => UsingAlt ? !Def.AltTwoHand : Def.NativeWeapon == null;
        /// <summary>두 손 무기를 들고 있어 손이 다 찼다 (횃불 · 손 장비 불가).</summary>
        public bool HandsLocked => !HandGear && (UsingAlt ? Def.AltTwoHand : Def.NativeWeapon != null);
        /// <summary>장비를 들 수 있는 손 칸 수: 손 칸 장비(StartHands) 2 · 두 손 보조 무기 0 · 한 손 보조 무기 1 · 그 밖 2.</summary>
        public int FreeHands => HandGear ? 2 : HandsLocked ? 0 : UsingAlt ? 1 : 2;
        public GameObject HeldTorchFx;    // 든 횃불 외형/빛
        public int BagCap => 2;
        public bool HasTorch => (Hand1 != null && ItemDb.Get(Hand1)?.Torch == true) || (Hand2 != null && ItemDb.Get(Hand2)?.Torch == true);
        public int Uid;                   // 저장용 고유 번호
        public int IncomePaid;            // 수입 건물(금광)이 골드를 낸 횟수 → 한도에 닿으면 고갈되어 무너짐
        public bool Depleted;             // 고갈: 망가짐 단계 없이 바로 사라짐

        // 등급 / 이벤트
        public int Grade;                 // 유닛 등급 (Grades): 체력·공격·명중·회피·치명·MP 보너스, 스킬 AP 감소
        public int WaveId;                // 몬스터 웨이브 소속 (0 = 아님): 본진으로 행군
        public Unit HuntTarget;           // 이 대상을 노린다 (상인을 습격하는 도적단)
        public bool Beacon;               // 주변 1칸이 항상 보인다 (떠돌이 상인, 도적단)

        // 다운잼 유지비 / 굶주림
        public int Starve;                // 굶주림 단계 (0~10): 단계마다 체력·공격·방어 -10%, 10이면 소멸
        public int StarveRecover;         // 연속으로 먹은 턴 (StarveRecoverTurns가 되면 굶주림 1단계 회복)
        /// <summary>다운잼을 못 먹은 연속 턴 (Database.StarveGrace까지는 배고픔만, 그 뒤로 굶주림).</summary>
        public int Hunger;
        public bool AutoFeed = true;      // 매 턴 다운잼을 자동으로 준다 (끄면 굶는다)
        public bool FeedFirst;            // 다운잼이 모자랄 때 먼저 받는다
        public int HomeRoom = -1;         // 룸 보스가 지키는 방
        public bool Spooked;              // 황금 고블린: 아군에게 맞아 도망 중
        public int Escapes;               // 황금 고블린: 아군 시야에서 벗어난 횟수 (Database.GoblinEscapes번이면 벽 속으로 사라짐)
        public int LifeTurns;             // 황금 고블린: 남은 턴

        /// <summary>굶주림 배율: 1단계마다 -10%.</summary>
        public float StarveMult => 1f - 0.1f * Mathf.Clamp(Starve, 0, 9);
        /// <summary>은신 중 (적에게 보이지 않음, 스킬/이동 AP +1).</summary>
        public bool Stealthed => HasStatus(StatusKind.Stealth);

        /// <summary>플레이어가 명령할 수 있는 유닛 (건물/호위 마차 제외).</summary>
        public bool Controllable => IsPlayer && !IsBuilding && !Def.IsWagon;
        public bool IsNpc => Def.Npc != NpcKind.None;

        public bool IsPlayer => Team == Team.Player;
        public bool IsBuilding => Def.IsBuilding;
        public bool IsNeutral => Team == Team.Neutral;
        /// <summary>길을 막는 중립 오브젝트 (방해물 또는 망가진 건물).</summary>
        public bool IsObstacle => Def.IsObstacle || Broken;
        public int MaxHp => Starve > 0 ? Mathf.Max(1, Mathf.RoundToInt((Def.MaxHp + BonusMaxHp + GradeHp + LeaderHp + LevelHp) * StarveMult))
                                       : Def.MaxHp + BonusMaxHp + GradeHp + LeaderHp + LevelHp;
        int LevelHp => UsesLevels ? Leveling.LevelHp(Level, Def.MaxHp) : 0;
        public int MaxMp => Def.MaxMp > 0 ? Def.MaxMp + Grades.Mp[Mathf.Clamp(Grade, 0, Grades.Count - 1)] : 0;
        int GradeHp => Grade > 0 ? Mathf.RoundToInt(Def.MaxHp * Grades.HpPct[Mathf.Clamp(Grade, 0, Grades.Count - 1)] / 100f) : 0;
        /// <summary>지도자 효과 (기사단장: 아군 유닛 체력 +2, 사령군주: 해골 병사 체력 +3).</summary>
        int LeaderHp
        {
            get
            {
                if (Team != Team.Player || Def.IsBuilding || Def.IsWagon) return 0;
                var rc = RunConfig.Current;
                return rc.UnitHpBonus + (Def.Id == "skeleton" ? rc.SkeletonHp : 0);
            }
        }

        /// <summary>등급을 정하고 체력/MP를 가득 채운다.</summary>
        public void SetGrade(int g)
        {
            Grade = Mathf.Clamp(g, 0, Grades.Count - 1);
            Hp = MaxHp;
            Mp = MaxMp;
        }

        // 이번 턴 행동 기록 (행동 요약용)
        public int MovedThisTurn;
        public readonly List<string> ActionsThisTurn = new List<string>();
        public bool AttackedThisTurn;
        public string StanceThisTurn;     // 방어 / 휴식 / 매복
        public int StanceAp;              // 방어 · 휴식에 쏟은 AP (높을수록 피해 감소 · 회복이 크다)

        /// <summary>이번 턴에 능력치 변화(피격·버프·회복 등)나 행동이 있었음 → 무기 전환 불가.</summary>
        public bool ChangedThisTurn;

        public void ResetTurnLog()
        {
            ChangedThisTurn = false;
            MovedThisTurn = 0;
            ActionsThisTurn.Clear();
            AttackedThisTurn = false;
            StanceThisTurn = null;
        }

        /// <summary>"이동 3칸 · 베기 2회" 형태의 이번 턴 요약.</summary>
        public string TurnSummary()
        {
            var parts = new List<string>();
            if (MovedThisTurn > 0) parts.Add($"이동 {MovedThisTurn}칸");
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (var a in ActionsThisTurn)
            {
                if (!counts.ContainsKey(a)) { counts[a] = 0; order.Add(a); }
                counts[a]++;
            }
            foreach (var a in order) parts.Add(counts[a] > 1 ? $"{a} {counts[a]}회" : a);
            if (StanceThisTurn != null) parts.Add(StanceThisTurn);
            return parts.Count > 0 ? string.Join(" · ", parts) : "행동 없음";
        }
        public bool Flying => Def.Flying;

        /// <summary>공중 유닛이 떠 있는 높이.</summary>
        public const float FlyHeight = 0.85f;
        public float VisualHeight { get; private set; }
        public Transform Visual { get; private set; }
        /// <summary>모델이 붙는 피벗. 코드 애니메이션(뼈대 없는 모델)과 피격 반동은 여기에 적용된다.</summary>
        public Transform Body { get; private set; }
        public bool Hidden { get; private set; }

        /// <summary>주사위를 굴렸고 AP를 모두 쓴 플레이어 유닛.</summary>
        public bool Exhausted => Controllable && ((Rolled && Ap <= 0) || Locked);

        public static readonly Color PlayerTeam = new Color(0.25f, 0.55f, 1f);
        public static readonly Color EnemyTeam = new Color(0.95f, 0.25f, 0.2f);
        public static readonly Color NeutralTeam = new Color(0.42f, 0.4f, 0.38f);
        static readonly Color BrokenTint = new Color(0.42f, 0.38f, 0.36f);

        Renderer disc;
        GameObject brokenFx;
        Transform stunStars;

        ModelAnimator animator;
        public ModelAnimator Anim => animator;
        readonly List<(Renderer r, int index, Color baseColor)> tintTargets = new List<(Renderer, int, Color)>();
        MaterialPropertyBlock mpb;
        float flash;
        Color flashColor = Color.white;
        Color lastApplied = new Color(-1, -1, -1);
        Transform wingL, wingR, orbit;
        float flyPhase;

        public void Init(UnitDef def, Team team, Vector2Int pos, Transform parent)
        {
            Def = def;
            Team = team;
            Hp = def.MaxHp;
            Mp = def.MaxMp;
            Pos = pos;
            Aggro = team == Team.Player;
            procSeed = Random.value * 6f;
            name = (team == Team.Player ? "P_" : team == Team.Enemy ? "E_" : "N_") + def.Id;
            if (def.StartHands != null) { Hand1 = def.StartHands[0]; Hand2 = def.StartHands[1]; }
            transform.SetParent(parent, false);
            transform.position = GameManager.GridToWorld(pos);

            // 팀 표시 원판
            var discGo = Gfx.Prim(def.IsBuilding ? PrimitiveType.Cube : PrimitiveType.Cylinder, transform,
                new Vector3(0, 0.015f, 0), def.IsBuilding ? new Vector3(0.92f, 0.02f, 0.92f) : new Vector3(0.8f, 0.012f, 0.8f),
                TeamColor(team), false, team == Team.Neutral ? 0f : 0.8f, "TeamDisc");
            disc = discGo.GetComponent<Renderer>();
            disc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Visual = new GameObject("Visual").transform;
            Visual.SetParent(transform, false);
            Body = new GameObject("Body").transform;
            Body.SetParent(Visual, false);

            // 모델이 있으면 모델 우선, 모델 에셋이 없으면 코드 외형(Procedural)으로 대체
            var model = def.Procedural != null && def.Model == null ? null : Art.SpawnModel(def.Model, Body, def.Height, def.Footprint, Color.white);
            if (model == null && def.Procedural != null) BuildProcedural(def);
            else if (model != null)
            {
                Art.TryBounds(model, out var b);
                VisualHeight = Mathf.Max(0.5f, b.max.y - transform.position.y);
                var anim = model.GetComponentInChildren<Animator>();
                var clips = Art.Clips(def.AnimSet);
                // glTF 몬스터(슬라임 · 좀비 · 박쥐)는 그 모델 전용 제네릭 클립: 아바타 없이 뼈 경로로 재생된다
                bool generic = clips != null && clips.Idle != null && !clips.Idle.humanMotion;
                if (anim == null && generic) anim = model.AddComponent<Animator>();
                // 뼈대 없는 모델은 아바타가 비어 있어 휴머노이드 클립을 재생할 수 없다 -> 코드 애니메이션 사용
                bool rigged = anim != null && (generic || (anim.avatar != null && anim.avatar.isValid));
                if (anim != null && !rigged) { anim.enabled = false; anim = null; }
                if (anim != null && clips != null)
                {
                    CaptureNativeWeapon(model, anim);   // 동작을 틀기 전(기본 자세)에 두 손 무기의 방향을 잰다
                    animator = model.AddComponent<ModelAnimator>();
                    animator.Speed = def.AnimSpeed;
                    if (!animator.Init(anim, clips)) { Destroy(animator); animator = null; }
                    else animator.Footstep += OnFootstep;
                }
                else if (anim != null) anim.enabled = false;   // 클립이 없으면 T포즈 대신 기본 포즈 유지
                // 몬스터 둥지 모델: 입구에서 새어 나오는 보랏빛
                if (def.Procedural == "mimic") mimic = MimicRig.Attach(model, Body);
                if (def.Procedural == "nest") Gfx.PointLight(Body, new Vector3(0, 0.45f, 0), new Color(0.75f, 0.3f, 1f), 2.6f, 1.6f);
            }
            else BuildFallback(def);

            if (def.Flying)
            {
                Visual.localPosition = Vector3.up * FlyHeight;
                VisualHeight += FlyHeight;
                flyPhase = Random.value * 10f;
            }

            if (!string.IsNullOrEmpty(def.Vfx))
                Art.Vfx(def.Vfx, transform.position + Vector3.up * (VisualHeight * 0.85f), 0.35f, 0f, transform);

            if (basePropSpare.Contains(true)) ApplyWeaponVisual();   // 처음부터 여벌 단검을 감춘다
            CollectTintTargets();

            // 클릭 판정용 콜라이더 (모델의 콜라이더는 제거됨)
            var col = gameObject.AddComponent<BoxCollider>();
            if (def.Flying)
            {
                // 공중 유닛은 몸체 높이만 판정 (아래 칸의 지상 유닛과 구분)
                col.center = new Vector3(0, (FlyHeight + VisualHeight) * 0.5f, 0);
                col.size = new Vector3(0.7f, Mathf.Max(0.4f, VisualHeight - FlyHeight), 0.7f);
            }
            else
            {
                col.center = new Vector3(0, VisualHeight * 0.5f, 0);
                col.size = new Vector3(0.8f, Mathf.Max(0.4f, VisualHeight), 0.8f);
            }

            // 모두 한 방향을 보면 어색하므로 8방향 중 하나를 무작위로 (카드로 놓은 유닛은 이후 ApplyPlaceYaw가 덮는다)
            if (!IsBuilding) FaceYaw(Random.Range(0, 8) * 45f);
        }

        static Color TeamColor(Team t) => t == Team.Player ? PlayerTeam : t == Team.Enemy ? EnemyTeam : NeutralTeam;

        /// <summary>건물이 망가지거나 재건될 때 소속을 바꾼다 (원판 색 포함).</summary>
        public void SetTeam(Team t)
        {
            Team = t;
            name = (t == Team.Player ? "P_" : t == Team.Enemy ? "E_" : "N_") + Def.Id;
            if (disc != null)
            {
                disc.sharedMaterial = Gfx.SharedMat(TeamColor(t), t == Team.Neutral ? 0f : 0.8f);
                disc.enabled = !Hidden;
            }
        }

        /// <summary>망가짐 상태 외형: 기울고 가라앉아 어두워지며 잔불이 탄다.</summary>
        public void SetBroken(bool broken)
        {
            Broken = broken;
            lastApplied = new Color(-1, -1, -1);
            if (brokenFx != null) Destroy(brokenFx);
            brokenFx = null;
            if (broken)
            {
                brokenFx = Art.Vfx("vfx_fire_small", transform.position + Vector3.up * (VisualHeight * 0.45f), 0.22f, 0f, transform);
                if (brokenFx == null)
                    brokenFx = Gfx.Prim(PrimitiveType.Sphere, transform, new Vector3(0, VisualHeight * 0.45f, 0), Vector3.one * 0.12f,
                        new Color(1f, 0.45f, 0.1f), false, 3f, "Ember");
            }
        }

        void BuildFallback(UnitDef def)
        {
            float s = def.Height / 1.1f;
            Vector3 scale;
            float h;
            switch (def.FallbackShape)
            {
                case PrimitiveType.Sphere: scale = new Vector3(0.65f, 0.5f, 0.65f) * s; h = 0.5f * s; break;
                case PrimitiveType.Cylinder: scale = new Vector3(0.55f, 0.42f, 0.55f) * s; h = 0.84f * s; break;
                case PrimitiveType.Cube: scale = new Vector3(0.6f, 0.8f, 0.6f) * s; h = 0.8f * s; break;
                default: scale = new Vector3(0.45f, 0.4f, 0.45f) * s; h = 0.8f * s; break;
            }
            Gfx.Prim(def.FallbackShape, Body, new Vector3(0, h / 2f + 0.03f, 0), scale, def.FallbackColor, false, 0f, "Body");
            VisualHeight = h + 0.03f;
            if (!def.IsBuilding && def.FallbackShape != PrimitiveType.Sphere)
            {
                float hs = 0.3f * s;
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0, h + 0.03f + hs * 0.4f, 0), Vector3.one * hs,
                    new Color(0.95f, 0.8f, 0.65f), false, 0f, "Head");
                VisualHeight += hs * 0.9f;
            }
        }

        /// <summary>모델 에셋이 없는 공중 유닛의 외형 (프리미티브 조합).</summary>
        void BuildProcedural(UnitDef def)
        {
            float s = def.Height / 0.5f;
            if (def.Procedural == "bat")
            {
                var body = new Color(0.22f, 0.12f, 0.24f);
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0, 0.2f * s, 0), new Vector3(0.3f, 0.26f, 0.3f) * s, body, false, 0f, "Body");
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0, 0.36f * s, 0.06f * s), Vector3.one * 0.2f * s, body, false, 0f, "Head");
                // 귀 + 붉은 눈
                Gfx.Prim(PrimitiveType.Cube, Body, new Vector3(-0.06f * s, 0.47f * s, 0.05f * s), new Vector3(0.04f, 0.1f, 0.04f) * s, body, false);
                Gfx.Prim(PrimitiveType.Cube, Body, new Vector3(0.06f * s, 0.47f * s, 0.05f * s), new Vector3(0.04f, 0.1f, 0.04f) * s, body, false);
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(-0.045f * s, 0.38f * s, 0.15f * s), Vector3.one * 0.045f * s, new Color(1f, 0.15f, 0.1f), false, 4f);
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0.045f * s, 0.38f * s, 0.15f * s), Vector3.one * 0.045f * s, new Color(1f, 0.15f, 0.1f), false, 4f);
                wingL = Wing(-1, s, new Color(0.3f, 0.16f, 0.3f));
                wingR = Wing(1, s, new Color(0.3f, 0.16f, 0.3f));
                VisualHeight = 0.5f * s;
            }
            else if (def.Procedural == "barricade")
            {
                // 나무 바리케이드: 기둥 3개 + 가로대 2개 + 대각 버팀목
                float h = def.Height;
                var wood = new Color(0.42f, 0.28f, 0.15f);
                var dark = new Color(0.3f, 0.19f, 0.1f);
                for (int i = -1; i <= 1; i++)
                    Gfx.Prim(PrimitiveType.Cube, Body, new Vector3(i * 0.3f, h * 0.5f, 0), new Vector3(0.11f, h, 0.11f), i == 0 ? dark : wood, false, 0f, "Post");
                Gfx.Prim(PrimitiveType.Cube, Body, new Vector3(0, h * 0.72f, 0.06f), new Vector3(0.82f, 0.1f, 0.06f), wood, false, 0f, "Plank");
                Gfx.Prim(PrimitiveType.Cube, Body, new Vector3(0, h * 0.32f, 0.06f), new Vector3(0.82f, 0.1f, 0.06f), wood, false, 0f, "Plank");
                var brace = Gfx.Prim(PrimitiveType.Cube, Body, new Vector3(0, h * 0.52f, 0.1f), new Vector3(0.07f, h * 0.95f, 0.05f), dark, false, 0f, "Brace");
                brace.transform.localRotation = Quaternion.Euler(0, 0, 55f);
                // 뾰족한 기둥 끝
                for (int i = -1; i <= 1; i++)
                {
                    var tip = Gfx.Prim(PrimitiveType.Cube, Body, new Vector3(i * 0.3f, h + 0.03f, 0), new Vector3(0.08f, 0.08f, 0.08f), wood, false, 0f, "Tip");
                    tip.transform.localRotation = Quaternion.Euler(45f, 0, 45f);
                }
                Body.localRotation = Quaternion.Euler(0, Random.Range(-15f, 15f), 0);
                VisualHeight = h + 0.06f;
            }
            else if (def.Procedural == "nest")
            {
                // 몬스터 둥지: 검붉은 살덩이 언덕 + 보랏빛 수정 + 맥동하는 빛
                var flesh = new Color(0.28f, 0.1f, 0.14f);
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0, 0.12f, 0), new Vector3(0.9f, 0.32f, 0.85f), flesh, false, 0f, "Mound");
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0.18f, 0.22f, -0.1f), new Vector3(0.4f, 0.3f, 0.4f), flesh * 1.2f, false, 0f, "Mound");
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI * 0.5f + 0.4f;
                    var c = Gfx.Prim(PrimitiveType.Cube, Body, new Vector3(Mathf.Cos(a) * 0.22f, 0.38f, Mathf.Sin(a) * 0.2f),
                        new Vector3(0.09f, 0.42f, 0.09f), new Color(0.65f, 0.25f, 0.9f), false, 2.5f, "Crystal");
                    c.transform.localRotation = Quaternion.Euler(Mathf.Sin(a) * 25f, a * Mathf.Rad2Deg, Mathf.Cos(a) * 25f);
                }
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0, 0.33f, 0), Vector3.one * 0.18f, new Color(1f, 0.35f, 0.5f), false, 3f, "Core");
                Gfx.PointLight(Body, new Vector3(0, 0.6f, 0), new Color(0.75f, 0.3f, 1f), 2.6f, 1.6f);
                VisualHeight = 0.8f;
            }
            else // wisp
            {
                var c = def.FallbackColor;
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0, 0.3f * s, 0), Vector3.one * 0.3f * s, c, false, 2.5f, "Core");
                orbit = new GameObject("Orbit").transform;
                orbit.SetParent(Body, false);
                orbit.localPosition = new Vector3(0, 0.3f * s, 0);
                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.PI * 2f / 3f;
                    Gfx.Prim(PrimitiveType.Sphere, orbit, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.32f * s, Vector3.one * 0.08f * s, Color.white, false, 3f);
                }
                Art.Vfx("vfx_arcane_idle", Body.position + Vector3.up * 0.25f * s, 0.18f, 0f, Body);
                Gfx.PointLight(Body, new Vector3(0, 0.3f * s, 0), c, 2.2f, 1.2f);
                VisualHeight = 0.6f * s;
            }
        }

        Transform Wing(int side, float s, Color c)
        {
            var pivot = new GameObject(side < 0 ? "WingL" : "WingR").transform;
            pivot.SetParent(Body, false);
            pivot.localPosition = new Vector3(side * 0.12f * s, 0.25f * s, 0);
            Gfx.Prim(PrimitiveType.Cube, pivot, new Vector3(side * 0.22f * s, 0, 0), new Vector3(0.44f, 0.03f, 0.26f) * s, c, false, 0f, "Wing");
            return pivot;
        }

        /// <summary>공중 유닛: 위아래로 떠다니고 날개짓 (픽셀 느낌을 위해 8fps로 끊음).</summary>
        void UpdateFlight()
        {
            float t = Mathf.Floor((Time.time + flyPhase) * 8f) / 8f;
            Visual.localPosition = Vector3.up * (FlyHeight + Mathf.Sin(t * 2.6f) * 0.07f);
            float flap = Mathf.Sin(t * 14f) * 40f;
            if (wingL != null) wingL.localRotation = Quaternion.Euler(0, 0, flap);
            if (wingR != null) wingR.localRotation = Quaternion.Euler(0, 0, -flap);
            if (orbit != null) orbit.localRotation = Quaternion.Euler(0, t * 120f, 0);
        }

        void CollectTintTargets()
        {
            mpb = new MaterialPropertyBlock();
            foreach (var r in Visual.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].HasProperty("_BaseColor")) continue;
                    tintTargets.Add((r, i, mats[i].GetColor("_BaseColor")));
                }
            }
        }

        // ── 연출 ──────────────────────────────────────────
        public void Flash(Color c)
        {
            flash = 1f;
            flashColor = c;
        }

        public void FaceTowards(Vector3 world)
        {
            if (IsBuilding) return;
            var d = world - transform.position;
            d.y = 0;
            if (d.sqrMagnitude < 0.0001f) return;
            FaceYaw(Quaternion.LookRotation(d).eulerAngles.y);
        }

        /// <summary>휴머노이드 아바타로 움직이는 모델 (DoubleL 동작을 리타겟할 수 있음).</summary>
        bool HumanRig => animator != null && animator.Clips != null && animator.Clips.Idle != null && animator.Clips.Idle.humanMotion;

        /// <summary>정면(+Z)을 보게 한다 (초상화 촬영용).</summary>
        public void FaceFront() => FaceYaw(0f);
        void FaceYaw(float yaw) => Visual.rotation = Quaternion.Euler(0, yaw, 0);

        float lastStep;

        /// <summary>발이 땅에 닿을 때 (ModelAnimator). 종류마다 다른 발소리를 작게 낸다. 보이지 않는 유닛 · 날짐승은 소리 없음.</summary>
        void OnFootstep()
        {
            if (!moving || Hidden || Dead || Def.Flying || Def.Id.Contains("wraith") || Time.time - lastStep < 0.12f) return;
            lastStep = Time.time;
            string id = Def.Id;
            if (id.Contains("slime")) { AudioManager.SfxAny(Sounds.StepSlime, Def.Boss || Def.Height >= 1.3f ? 0.8f : 0.6f); return; }
            if (id.StartsWith("skel") || id == "bone_knight") AudioManager.SfxAny(Sounds.StepBone, 0.5f);
            else if (Def.Boss || Def.Height >= 1.3f) AudioManager.SfxAny(Sounds.StepHeavy, 0.8f);
            else AudioManager.SfxAny(Sounds.StepLight, 0.45f);
            if (id == "knight" || id == "paladin" || id == "warrior" || id == "bone_knight" || id.StartsWith("orc")) AudioManager.SfxAny(Sounds.StepArmor, 0.35f);
        }

        public void SetMoving(bool moving)
        {
            if (moving) FinishSwap();
            this.moving = moving;
            if (animator == null) return;
            if (moving) animator.PlayMove();
            else animator.PlayIdle();
        }

        /// <summary>마지막 공격 · 스킬 동작이 끝나는 시각 (그 전에는 걷지 않는다).</summary>
        public float ActionEndsAt { get; private set; }

        /// <summary>스킬 동작 재생. 타격 시점까지의 대기 시간을 돌려준다.</summary>
        MimicRig mimic;

        public float PlayAction(AnimKind kind, string abilityId = null)
        {
            EndEntrance();
            FinishSwap();
            if (animator == null || animator.Clips == null)
            {
                // 뼈대 없는 모델/도형: 코드로 할퀴기/덤벼들기
                if (IsBuilding) return 0.1f;
                if (mimic != null) mimic.Chomp();
                procAct = ProcAct.Attack;
                procKind = kind;
                procStart = Time.time;
                ActionEndsAt = Time.time + ProcAttackTime;
                return kind == AnimKind.Special ? 0.3f : 0.26f;   // 타격 순간까지
            }
            // 스킬 전용 동작 (DoubleL): 휴머노이드 모델만 (제네릭 모델은 세트 기본 동작)
            // 주워 든 무기의 일반 공격은 무기 종류별 동작, 직업 기본 무기는 자기 동작
            var special = HumanRig ? (PickedWeaponFor(abilityId) is ItemDef held ? Art.WeaponClip(held) : null) ?? Art.AbilityClip(AnimSet, abilityId) : null;
            var clip = special != null ? special : animator.Clips.For(kind);
            if (clip == null) return 0.15f;
            // 타격 자세(클립의 45%)가 0.7초 안에 나오도록 긴 동작은 원래 속도까지 빠르게. 활은 시위를 다 당긴 순간에 화살이 나가게 맞춘다
            bool bow = ArtCatalog.BowRelease.TryGetValue(AnimSet ?? "", out float hitAt) && Database.Ability(abilityId)?.Projectile == true;
            if (!bow) hitAt = 0.45f;
            float want = clip.length * hitAt / (bow ? 0.9f : 0.7f);
            float rate = bow ? want : Mathf.Clamp(want, animator.Speed, Mathf.Max(animator.Speed, 1f));
            float len = animator.PlayOnce(clip, rate: rate);
            ActionEndsAt = Time.time + Mathf.Min(len, 2f);   // 여러 번 휘두르는 긴 동작은 첫 동작까지만
            return Mathf.Clamp(len * hitAt, 0.15f, bow ? 0.9f : 0.7f);
        }

        /// <summary>피격: 맞은 방향 반대로 움찔 + (있으면) 피격 애니메이션. 치명타는 더 크게 휘청인다.</summary>
        public void PlayHit(Vector3 fromWorld, bool crit = false)
        {
            if (Dead) return;
            EndEntrance();
            FinishSwap();
            var d = transform.position - fromWorld;
            d.y = 0f;
            hitDir = d.sqrMagnitude > 0.0001f ? d.normalized : -Visual.forward;
            hitStart = Time.time;
            hitPower = crit ? 2.2f : 1f;
            if (animator != null && animator.Clips != null)
            {
                // 방어 태세에서 맞으면 방패 막기 동작 (있으면)
                var block = Stance == Stance.Guard && !crit && HumanRig ? Art.AbilityClip(AnimSet, "guard_hit") : null;
                animator.PlayOnce(block != null ? block : crit && animator.Clips.CritHit != null ? animator.Clips.CritHit : animator.Clips.Hit, grounded: true, rate: Mathf.Max(animator.Speed, 1f));   // 피격은 맞는 순간 바로 움찔하게 원래 속도
            }
        }

        /// <summary>회피 동작에서 몸이 다 빠지는 데 걸리는 시간. 공격이 닿기 이만큼 전에 PlayDodge를 부른다.</summary>
        public const float DodgeLead = 0.12f;
        const float DodgeHold = 0.14f, DodgeBack = 0.24f;

        /// <summary>
        /// 회피: 공격해 온 쪽을 보며 그 자리에서 몸을 살짝 들어 옆으로 슬쩍 비킨다. 칸 밖으로 물러나지 않는다.
        /// (회피 클립은 뒤로 걷는 이동이 구워져 있어 쓰지 않는다)
        /// </summary>
        public void PlayDodge(Vector3 fromWorld)
        {
            if (Dead || IsBuilding) return;
            var d = transform.position - fromWorld;
            d.y = 0f;
            if (d.sqrMagnitude > 0.0001f) FaceTowards(fromWorld);
            var back = d.sqrMagnitude > 0.0001f ? d.normalized : -Visual.forward;
            var side = Vector3.Cross(Vector3.up, back) * (Random.value < 0.5f ? -1f : 1f);
            dodgeDir = (side + back * 0.35f).normalized;
            dodgeStart = Time.time;
        }

        /// <summary>치명타를 넣은 순간: 앞으로 한 번 더 파고든다.</summary>
        public void PlayCritLunge()
        {
            if (Dead || IsBuilding) return;
            lungeStart = Time.time;
        }

        /// <summary>기절에 걸린 순간: 크게 휘청 (치명타 피격 동작 재사용).</summary>
        public void PlayStunned()
        {
            if (Dead || IsBuilding) return;
            stunHitStart = Time.time;
            if (animator != null && animator.Clips != null && animator.Clips.CritHit != null) animator.PlayOnce(animator.Clips.CritHit, grounded: true, rate: Mathf.Max(animator.Speed, 1f));
        }

        /// <summary>보스 각성 격분: 전용 'enrage' 클립(없으면 스페셜 동작) + 몸을 젖혀 부풀며 떠는 코드 연출 + 붉은 번쩍임.</summary>
        public void PlayEnrage()
        {
            if (Dead || IsBuilding) return;
            enrageStart = Time.time;
            Flash(new Color(1f, 0.15f, 0.1f));
            if (animator == null || animator.Clips == null) return;
            var clip = HumanRig ? Art.AbilityClip(AnimSet, "enrage") : null;
            clip ??= animator.Clips.Special ?? animator.Clips.Attack;
            if (clip != null) animator.PlayOnce(clip);
        }

        /// <summary>사망 동작 재생. 길이를 돌려준다 (애니메이션이 없으면 0).</summary>
        public float PlayDeath()
        {
            if (animator == null || animator.Clips == null || animator.Clips.Death == null)
            {
                if (IsBuilding) return 0f;
                procAct = ProcAct.Death;
                procStart = Time.time;
                return 0.45f;
            }
            return Mathf.Min(2f, animator.PlayOnce(animator.Clips.Death, true));
        }

        public bool HasAnimation => animator != null;

        // ── 무기 전환 외형 ────────────────────────────────
        Transform nativeWeapon;    // 모델에 붙은 기본 무기의 칼날 (방향을 재는 기준)
        readonly List<Transform> baseProps = new List<Transform>();   // 모델에 붙은 기본 무기 · 방패 (보조 무기를 들면 숨김)
        readonly List<bool> basePropShield = new List<bool>();
        readonly List<bool> basePropSpare = new List<bool>();   // 왼손의 여벌 단검 (도적): 단검은 한 칸만 쓰므로 그리지 않는다
        Transform rightHand;
        Vector3 bladeLocalDir;     // 오른손 기준 칼날 방향 (기본 자세에서 잰 값)
        GameObject oneHandProp;    // 보조 무기 외형 (한 손 검 / 두 손 검 / 양손 도끼)

        /// <summary>이름(자신 또는 모델 안의 부모)에 무기 · 방패 단어가 있는가.</summary>
        static string PropKind(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent)
            {
                var n = t.name.ToLowerInvariant();
                if (n.Contains("shield")) return "shield";
                if (n.Contains("sword") || n.Contains("dagger") || n.Contains("blade") || n.Contains("axe") || n.Contains("staff") || n.Contains("wand") || n.Contains("bow")) return "blade";
            }
            return null;
        }

        void CaptureNativeWeapon(GameObject model, Animator anim)
        {
            if ((!Def.CanSwitchWeapon && Def.StartHands == null) || !anim.isHuman) return;
            rightHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            leftHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            if (rightHand == null) return;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var k = PropKind(r.transform, model.transform);
                if (k == null) continue;
                baseProps.Add(r.transform);
                basePropShield.Add(k == "shield");
            }
            // 처음 무기 = 오른손에 가장 가까운 것. 나머지 칼날은 여벌
            float near = float.MaxValue;
            for (int i = 0; i < baseProps.Count; i++)
            {
                if (basePropShield[i]) continue;
                float d = (baseProps[i].GetComponent<Renderer>().bounds.center - rightHand.position).sqrMagnitude;
                if (d < near) { near = d; nativeWeapon = baseProps[i]; }
            }
            for (int i = 0; i < baseProps.Count; i++)
                basePropSpare.Add(!basePropShield[i] && baseProps[i] != nativeWeapon && Def.Id == "rogue");
            if (nativeWeapon == null || StartsWithBowOrStaff) return;   // 활 · 지팡이로는 칼날 방향을 잴 수 없다
            var dir = nativeWeapon.GetComponent<Renderer>().bounds.center - rightHand.position;   // 손잡이(손) → 칼날 가운데
            if (dir.sqrMagnitude < 1e-6f) { nativeWeapon = null; return; }
            bladeLocalDir = rightHand.InverseTransformDirection(dir.normalized);
        }

        bool StartsWithBowOrStaff => Def.StartHands != null && ItemDb.Get(Def.StartHands[0]) is ItemDef d && !d.IsWeapon;

        // ── 무기 교체 동작 ────────────────────────────────
        // 지금 무기를 넣고 손이 무기 자리(허리 · 등 · 화살통)에 있을 때 외형을 바꾼 다음 새 무기를 뽑는다. 능력치는 이미 바뀌어 있다.
        // 동작은 무기 종류마다 다르다 (ArtCatalog.SwapMoves): 넣기는 내려놓는 무기, 뽑기는 새 무기를 따른다.
        Coroutine swapping;
        string shownWeapon;

        string WeaponKey()
        {
            string Id(string h) => ItemDb.Get(h) is ItemDef d && d.Category != WeaponCat.None && d.Category != WeaponCat.Shield ? h : null;
            return UsingAlt + "|" + Id(Hand1) + "|" + Id(Hand2);
        }

        /// <summary>넣거나 뽑는 무기의 종류. mine · other = 바뀐 앞뒤의 WeaponKey 조각. 바뀐 손의 무기를 먼저 보고, 빈손이면 None.</summary>
        WeaponCat SwapKind(string[] mine, string[] other)
        {
            if (mine[0] == bool.TrueString)
                return Def.AltTwoHand ? WeaponCat.Greatsword : Def.AltWeapon.StartsWith("활") ? WeaponCat.Bow : WeaponCat.Blade;
            for (int i = 1; i <= 2; i++)
                if (ItemDb.Get(mine[i]) is ItemDef d && (mine[0] != other[0] || mine[i] != other[i]))
                    return d.Category is WeaponCat.Bow or WeaponCat.Staff or WeaponCat.Dagger ? d.Category : d.Kind == ItemKind.TwoHand ? WeaponCat.Greatsword : WeaponCat.Blade;
            if (Def.StartHands != null) return WeaponCat.None;
            return Def.BaseWeapon switch { null => WeaponCat.None, "활" => WeaponCat.Bow, "지팡이" => WeaponCat.Staff, "단검" => WeaponCat.Dagger, _ => Def.NativeWeapon != null ? WeaponCat.Greatsword : WeaponCat.Blade };
        }

        /// <summary>든 장비가 바뀌었다: 무기가 달라졌으면 교체 동작과 함께, 아니면(방패 · 횃불) 바로 외형을 맞춘다.</summary>
        public void SwapWeaponVisual()
        {
            FinishSwap();
            string key = WeaponKey();
            if (key == shownWeapon || !HumanRig || Hidden || Dead || moving || Time.time < ActionEndsAt) { ApplyWeaponVisual(); return; }
            string[] was = (shownWeapon ?? bool.FalseString + "||").Split('|'), now = key.Split('|');
            WeaponCat to = SwapKind(now, was);
            if (ArtCatalog.SwapMoves.TryGetValue(SwapKind(was, now), out var a) && PlaySwap(a.Sheathe)) swapping = StartCoroutine(SwapRoutine(a.Sheathe.Time, to));
            else DrawWeapon(to);   // 빈손이었다: 바로 뽑는다
        }

        System.Collections.IEnumerator SwapRoutine(float sheatheTime, WeaponCat to)
        {
            yield return new WaitForSeconds(sheatheTime - 1f / ModelAnimator.Fps);   // 대기 동작으로 돌아가기 전에
            swapping = null;
            DrawWeapon(to);
        }

        void DrawWeapon(WeaponCat to)
        {
            ApplyWeaponVisual(true);
            if (ArtCatalog.SwapMoves.TryGetValue(to, out var b) && PlaySwap(b.Draw)) animator.Cut();   // 같은 화면 안에서 넘어가므로 대기 자세는 보이지 않는다
        }

        bool PlaySwap((string Clip, bool Back, float Time) move)
        {
            var clip = Art.StanceClip(move.Clip);
            if (clip == null) return false;
            animator.PlayOnce(clip, rate: clip.length / move.Time, back: move.Back);
            return true;
        }

        /// <summary>벽 문으로 걸어 들어오는 중 (EntranceSystem).</summary>
        public bool Entering { get; internal set; }

        /// <summary>입장을 끝낸다: 소환한 칸에 선다. 걸어오는 중에 명령을 받거나 맞아도 부른다.</summary>
        internal void EndEntrance()
        {
            if (!Entering) return;
            Entering = false;
            SetHidden(false);
            transform.position = GameManager.GridToWorld(Pos);
            SetMoving(false);
        }

        /// <summary>교체 동작 중에 움직이거나 맞거나 공격하면 외형부터 바로 바꾼다.</summary>
        void FinishSwap()
        {
            if (swapping == null) return;
            StopCoroutine(swapping);
            swapping = null;
            ApplyWeaponVisual(true);
        }

        /// <summary>
        /// 무기 전환 결과를 동작에 반영한다. 무기가 따로 떨어진 모델(전사)만 외형도 바꾼다 (두 손 검 숨기고 오른손에 한 손 검).
        /// 무기가 몸과 한 덩어리인 모델은 손에 든 무기 모양이 그대로다.
        /// </summary>
        /// <param name="cut">교체 동작 중: 손에 쥐는 각도를 대기 자세에서 재도록 대기 자세로 바로 넘긴다.</param>
        public void ApplyWeaponVisual(bool cut = false)
        {
            if (!Def.CanSwitchWeapon && Def.StartHands == null) return;
            shownWeapon = WeaponKey();
            if (animator != null)
            {
                // 보조 무기 동작은 사람 동작 팩 (원래 속도), 기본 무기 동작은 모델 전용 (UnitDef.AnimSpeed)
                animator.Speed = UsingAlt && Def.AltAnimSet != null ? 1f : Def.AnimSpeed;
                animator.SetClips(Art.Clips(AnimSet));
                if (cut) animator.Cut();
            }
            if (UsingAlt && oneHandProp == null && nativeWeapon != null && !Def.AltWeapon.StartsWith("활"))   // 궁수는 활을 그대로 쥠
            {
                bool two = Def.AltTwoHand;   // 기본이 한 손(기사 · 성기사 · 도적)이면 보조는 두 손 무기
                float len = two ? Mathf.Clamp(VisualHeight * 0.7f, 0.5f, 1.0f) : Mathf.Clamp(VisualHeight * 0.45f, 0.3f, 0.6f);
                oneHandProp = Art.SpawnPointing(!two ? "m_sword_1h" : Def.AltWeapon.Contains("도끼") ? "m_axe_2h" : "m_sword_2h", rightHand, len);
                if (oneHandProp != null)
                {
                    var t = oneHandProp.transform;
                    var dir = rightHand.TransformDirection(bladeLocalDir).normalized;
                    t.localScale = Vector3.one / Mathf.Max(0.0001f, rightHand.lossyScale.x);   // 뼈의 크기(FBX 단위)를 상쇄
                    t.rotation = Quaternion.LookRotation(dir);
                    t.position = rightHand.position + dir * (len * 0.4f);   // 손잡이를 쥐게 (칼 가운데가 손보다 앞)
                }
            }
            if (!UsingAlt && oneHandProp != null) { Destroy(oneHandProp); oneHandProp = null; }
            for (int i = 0; i < baseProps.Count; i++)
            {
                if (baseProps[i] == null) continue;
                bool show = !(UsingAlt && oneHandProp != null) && !NativeSwapped && !basePropSpare[i];   // 양손 장비를 들면 고유 무기는 숨김
                // 기사 · 성기사: 처음 든 검 · 방패를 내려놓으면 모델에서도 숨김
                if (show && Def.StartHands != null && !UsingAlt)
                {
                    string nat = basePropShield[i] ? (Def.StartHands.Length > 1 ? Def.StartHands[1] : null) : Def.StartHands[0];
                    show = nat != null && (Hand1 == nat || Hand2 == nat);
                }
                baseProps[i].gameObject.SetActive(show);
            }
            SyncHandProps();
        }

        // ── 손 칸 장비 외형 (VARCO 아이템 모델 "m_" + 아이템 id) ──
        Transform leftHand;
        readonly List<GameObject> handProps = new List<GameObject>();

        /// <summary>손 칸에 든 장비를 손에 그린다. 무기는 오른손(이미 차 있으면 왼손), 방패는 왼손. 모델에 붙은 처음 장비 · 횃불은 그리지 않는다.</summary>
        void SyncHandProps()
        {
            foreach (var g in handProps) if (g != null) Destroy(g);
            handProps.Clear();
            if (!(HandGear || NativeSwapped) || rightHand == null) return;
            // 모델에 붙은 처음 무기를 보이고 있으면 오른손은 찬 것
            bool rightUsed = nativeWeapon != null && nativeWeapon.gameObject.activeSelf;
            foreach (var id in new[] { Hand1, Hand2 })
            {
                var it = ItemDb.Get(id);
                if (it == null || it.Torch || (IsStartItem(id) && (baseProps.Count > 0 || it.Category == WeaponCat.Staff))) continue;   // 지팡이가 몸과 한 덩어리인 모델(강령술사)은 그대로
                bool bow = it.Category == WeaponCat.Bow;
                bool left = it.ShieldItem || bow || rightUsed;
                if (!left) rightUsed = true;
                var hand = left ? leftHand : rightHand;
                if (hand == null) continue;
                var holder = new GameObject("HandProp").transform;
                holder.SetParent(hand, false);
                holder.localScale = Vector3.one / Mathf.Max(0.0001f, hand.lossyScale.x);   // 뼈의 크기(FBX 단위)를 상쇄
                GameObject m;
                if (it.ShieldItem)
                {
                    m = Art.SpawnModel(it.Model, holder, Mathf.Clamp(VisualHeight * (it.Id == "i_tower_shield" ? 0.55f : 0.4f), 0.22f, 0.6f), 0f, Color.white);
                    holder.rotation = transform.rotation;   // 방패 앞면이 유닛 앞을 향하게
                    holder.position = hand.position + transform.forward * 0.04f - Vector3.up * VisualHeight * 0.15f;
                }
                else if (bow)   // 활: 왼손에 세워 쥔다
                {
                    m = Art.SpawnPointing(it.Model, holder, Mathf.Clamp(VisualHeight * 0.5f, 0.35f, 0.7f));
                    holder.rotation = Quaternion.LookRotation(transform.up, transform.forward);
                    holder.position = hand.position;
                }
                else if (!it.IsWeapon)   // 그 밖: 손에 작게
                {
                    m = Art.SpawnModel(it.Model, holder, Mathf.Clamp(VisualHeight * 0.15f, 0.08f, 0.2f), 0f, Color.white);
                    holder.rotation = transform.rotation;
                    holder.position = hand.position - Vector3.up * VisualHeight * 0.15f;
                }
                else
                {
                    float len = it.Kind == ItemKind.TwoHand ? Mathf.Clamp(VisualHeight * 0.7f, 0.5f, 1.0f)
                        : it.Category == WeaponCat.Dagger ? Mathf.Clamp(VisualHeight * 0.3f, 0.2f, 0.4f) : Mathf.Clamp(VisualHeight * 0.45f, 0.3f, 0.6f);
                    m = Art.SpawnPointing(it.Model, holder, len);
                    // 칼날 방향: 오른손은 처음 무기에서 잰 방향, 왼손은 좌우를 뒤집어 쓴다. shortcut: 리그마다 왼손 뼈 축이 다르면 어긋날 수 있음
                    Vector3 dir = bladeLocalDir == Vector3.zero ? (transform.forward + Vector3.up).normalized
                        : left ? hand.TransformDirection(Vector3.Scale(bladeLocalDir, new Vector3(-1f, 1f, 1f))).normalized
                        : hand.TransformDirection(bladeLocalDir).normalized;
                    holder.rotation = Quaternion.LookRotation(dir);
                    holder.position = hand.position + dir * (len * 0.4f);   // 손잡이를 쥐게
                }
                if (m == null) { Destroy(holder.gameObject); continue; }
                handProps.Add(holder.gameObject);
            }
        }

        // ── 태세 동작 ─────────────────────────────────────
        (int, bool, string, string, bool) shownStance;

        /// <summary>태세(방어 · 휴식)와 경계에 맞는 대기 동작. 태세는 여러 곳에서 바뀌므로 바뀐 것을 여기서 알아챈다.</summary>
        void SyncStance()
        {
            if (animator == null) return;
            int mode = Dead ? 0 : Stance == Stance.Rest ? 1 : Stance == Stance.Guard ? 2 : Vigil && Stance == Stance.None ? 3 : 0;
            var now = mode == 0 ? default : (mode, UsingAlt, Hand1, Hand2, HasTorch);
            if (now.Equals(shownStance)) return;
            shownStance = now;
            if (mode == 0 || !HumanRig) { animator.SetStance(null, null); return; }
            var s = ArtCatalog.Stances[Gear];
            animator.SetStance(mode == 1 ? null : Art.StanceClip(mode == 2 ? s.guard : s.alert), mode == 1 ? s.rest : null, mode == 2 ? s.hold : -1f);
        }

        GearKind Gear
        {
            get
            {
                bool Has(string id) => System.Array.IndexOf(Def.Abilities, id) >= 0;
                if (Def.Id == "cleric" || Def.Npc != NpcKind.None && Has("heal")) return GearKind.Holy;
                if (Def.NativeWeapon == "지팡이" || Has("magic_bolt") || Has("curse_bolt")) return GearKind.Staff;
                if (!UsingAlt && Has("stab")) return GearKind.Dagger;
                if (HoldsBow || Has("shoot")) return GearKind.Bow;
                if (UsingAlt ? !Def.AltTwoHand : Def.StartHands != null || Has("shield_bash")) return GearKind.Shield;
                return GearKind.Great;
            }
        }

        void Update()
        {
            if (Def == null) return;
            SyncStance();
            if (Flying && !Dead) UpdateFlight();
            UpdateBody();
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 3.5f);

            UpdateStunStars();
            ApplyTint();
        }

        /// <summary>카드 그림 촬영용: 첫 Update를 기다리지 않고 색/자세를 바로 반영.</summary>
        public void RefreshVisualNow()
        {
            UpdateBody();
            lastApplied = new Color(-1, -1, -1);
            ApplyTint();
        }

        void ApplyTint()
        {
            Color mul = Def.Tint;
            if (Broken) mul *= BrokenTint;
            if (Exhausted) mul *= 0.55f;
            if (StunnedThisTurn || HasStatus(StatusKind.Stun)) mul = Color.Lerp(mul, new Color(0.6f, 0.7f, 1f), 0.4f);
            if (Stealthed) mul = Color.Lerp(mul, new Color(0.25f, 0.22f, 0.4f), 0.6f);
            if (Starve > 0) mul = Color.Lerp(mul, new Color(0.55f, 0.5f, 0.45f), Mathf.Min(0.6f, Starve * 0.07f));
            mul = Color.Lerp(mul, flashColor, flash * 0.75f);
            mul.a = 1f;
            if (mul == lastApplied) return;
            lastApplied = mul;

            foreach (var (r, i, baseColor) in tintTargets)
            {
                if (r == null) continue;
                r.GetPropertyBlock(mpb, i);
                var c = baseColor * mul;
                c.a = baseColor.a;
                mpb.SetColor("_BaseColor", c);
                r.SetPropertyBlock(mpb, i);
            }
        }

        // ── 코드 애니메이션 (8fps 단계) ───────────────────
        enum ProcAct { None, Attack, Death }
        ProcAct procAct;
        float procStart;
        float hitStart = -10f, dodgeStart = -10f, lungeStart = -10f, stunHitStart = -10f, enrageStart = -10f;
        const float EnrageTime = 1.6f;
        float hitPower = 1f;
        Vector3 hitDir, dodgeDir;
        bool moving;

        static float Step(float t) => Mathf.Floor(t * ModelAnimator.Fps) / ModelAnimator.Fps;

        /// <summary>
        /// 뼈대 애니메이션이 없는 유닛(구울 등)은 숨쉬기/뒤뚱 걷기/덤벼들기/쓰러지기를 Body 변환으로 표현한다.
        /// 모든 유닛은 피격 시 맞은 반대 방향으로 움찔한다.
        /// </summary>
        void UpdateBody()
        {
            if (Body == null) return;
            float now = Step(Time.time);
            var pos = Vector3.zero;
            var rot = Quaternion.identity;
            var scl = Vector3.one;
            var lean = Quaternion.identity;   // 휘청임: 사람 뼈대는 허리 위만 기울여 발이 바닥에 붙어 있게 한다

            if (animator == null && !IsBuilding)
            {
                float k = Step(Time.time - procStart);
                if (procAct == ProcAct.Death)
                {
                    float f = Mathf.Clamp01(k / 0.4f);
                    rot = Quaternion.Euler(-85f * f, 0, 0);
                    pos = new Vector3(0, 0, -0.15f * f);
                }
                else if (procAct == ProcAct.Attack && k < ProcAttackTime)
                    AttackPose(k, out pos, out rot, out scl);
                else if (moving)
                {
                    float w = Mathf.Sin(now * 12f);
                    rot = Quaternion.Euler(6f, 0, 9f * w);
                    pos = new Vector3(0, Mathf.Abs(w) * 0.06f, 0);
                }
                else
                {
                    // 숨쉬기 + 살짝 흔들림
                    float b = Mathf.Sin(now * 3f + procSeed);
                    scl = new Vector3(1f - 0.02f * b, 1f + 0.035f * b, 1f - 0.02f * b);
                    rot = Quaternion.Euler(3f * Mathf.Sin(now * 1.3f + procSeed), 0, 0);
                }
                if (procAct == ProcAct.Attack && k >= ProcAttackTime) procAct = ProcAct.None;
            }

            if (Broken)
            {
                // 망가진 건물: 한쪽으로 기울어 주저앉음
                rot = Quaternion.Euler(9f, 0, -7f);
                pos = new Vector3(0, -0.08f, 0);
                scl = new Vector3(1f, 0.82f, 1f);
            }

            float h = Step(Time.time - hitStart);
            float hitDur = 0.3f * (hitPower > 1f ? 1.5f : 1f);
            if (h < hitDur && !Dead)
            {
                float f = 1f - h / hitDur;
                var local = Visual.InverseTransformDirection(hitDir);
                pos += local * (0.16f * hitPower * f) + new Vector3(((int)(h * 16f) % 2 == 0 ? 1f : -1f) * 0.03f * hitPower * f, 0, 0);
                scl = Vector3.Scale(scl, new Vector3(1f + 0.1f * f, 1f - 0.12f * hitPower * f, 1f + 0.1f * f));
                if (hitPower > 1f) lean *= Quaternion.Euler(-14f * f, 0, ((int)(h * 12f) % 2 == 0 ? 8f : -8f) * f);
            }

            // 회피: 뒤꿈치를 들듯 살짝 떠서 상체만 옆으로 흘린다 (짧은 동작이라 8fps로 끊지 않는다)
            float dg = Time.time - dodgeStart;
            if (dg < DodgeLead + DodgeHold + DodgeBack && !Dead)
            {
                float f = dg < DodgeLead ? Mathf.Sin(dg / DodgeLead * Mathf.PI * 0.5f)
                    : 1f - Mathf.SmoothStep(0f, 1f, (dg - DodgeLead - DodgeHold) / DodgeBack);
                var local = Visual.InverseTransformDirection(dodgeDir);
                pos += local * (0.1f * f) + Vector3.up * (0.05f * f);
                lean *= Quaternion.Euler(-8f * f, 0, -Mathf.Sign(local.x) * 20f * f);
            }

            // 치명타 돌진: 앞으로 짧게 파고듦 (0.25초)
            float lg = Step(Time.time - lungeStart);
            if (lg < 0.25f && !Dead)
            {
                float f = Mathf.Sin(lg / 0.25f * Mathf.PI);
                pos += Vector3.forward * (0.22f * f);
                scl = Vector3.Scale(scl, new Vector3(1f + 0.08f * f, 1f - 0.05f * f, 1f + 0.1f * f));
            }

            // 기절: 맞는 순간 크게 휘청, 이후 기절 중에는 비틀비틀
            if (!Dead && !IsBuilding)
            {
                float sh = Step(Time.time - stunHitStart);
                if (sh < 0.4f)
                {
                    float f = 1f - sh / 0.4f;
                    lean *= Quaternion.Euler(-20f * f, 0, ((int)(sh * 16f) % 2 == 0 ? 12f : -12f) * f);
                }
                else if (IsStunned)
                {
                    lean *= Quaternion.Euler(4f * Mathf.Sin(now * 3.1f), 0, 9f * Mathf.Sin(now * 4.3f));
                }
            }

            // 격분: 뒤로 젖히며 부풀어 오르고(0~45%) 부들부들 떨다가(~80%) 앞으로 내지른 뒤 원래대로
            float en = Step(Time.time - enrageStart);
            if (en < EnrageTime && !Dead)
            {
                float u = en / EnrageTime;
                float up = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.45f));
                float down = u < 0.8f ? 0f : (u - 0.8f) / 0.2f;
                float f = up * (1f - down);
                float shake = u > 0.3f && u < 0.85f ? ((int)(en * 16f) % 2 == 0 ? 1f : -1f) : 0f;
                rot *= Quaternion.Euler(-16f * f + 22f * Mathf.Sin(down * Mathf.PI), 0, 4f * shake * f);
                pos += new Vector3(0.035f * shake * f, 0.08f * f, -0.06f * f);
                scl = Vector3.Scale(scl, Vector3.one * (1f + 0.14f * f));
            }

            if (animator != null && animator.CanLean) animator.Lean = lean;
            else rot *= lean;
            Body.localPosition = pos;
            Body.localRotation = rot;
            Body.localScale = scl;
        }

        public bool IsStunned => StunnedThisTurn || HasStatus(StatusKind.Stun);

        /// <summary>기절 중: 머리 위에서 별 3개가 빙글빙글 (8fps 단계 회전).</summary>
        void UpdateStunStars()
        {
            bool on = !Dead && !Hidden && !IsBuilding && IsStunned;
            if (!on)
            {
                if (stunStars != null && stunStars.gameObject.activeSelf) stunStars.gameObject.SetActive(false);
                return;
            }
            if (stunStars == null)
            {
                stunStars = new GameObject("StunStars").transform;
                stunStars.SetParent(Visual, false);
                var mat = Gfx.SharedMat(new Color(1f, 0.9f, 0.3f), 3f);
                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.PI * 2f / 3f;
                    var star = Gfx.PrimShared(PrimitiveType.Cube, stunStars, mat, "Star");
                    star.transform.localPosition = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.24f;
                    star.transform.localScale = Vector3.one * 0.075f;
                    star.transform.localRotation = Quaternion.Euler(45f, 0, 45f);
                }
            }
            if (!stunStars.gameObject.activeSelf) stunStars.gameObject.SetActive(true);
            float t = Step(Time.time);
            float top = VisualHeight - (Flying ? FlyHeight : 0f) + 0.12f;
            stunStars.localPosition = new Vector3(0, top + Mathf.Sin(t * 5f) * 0.03f, 0);
            stunStars.localRotation = Quaternion.Euler(0, t * 240f, 0);
        }

        float procSeed;
        AnimKind procKind;
        const float ProcAttackTime = 0.7f;

        /// <summary>
        /// 코드 공격 동작. 일반: 몸을 뒤로 젖혔다가 덤벼들며 할퀴기.
        /// 특수: 좌우로 두 번 할퀴기. 시전: 몸을 일으켜 떨기.
        /// </summary>
        void AttackPose(float k, out Vector3 pos, out Quaternion rot, out Vector3 scl)
        {
            pos = Vector3.zero; rot = Quaternion.identity; scl = Vector3.one;
            if (procKind == AnimKind.Cast)
            {
                float f = Mathf.Sin(Mathf.Clamp01(k / ProcAttackTime) * Mathf.PI);
                pos = new Vector3(((int)(k * 16f) % 2 == 0 ? 0.03f : -0.03f) * f, 0.12f * f, -0.05f * f);
                rot = Quaternion.Euler(-24f * f, 0, 0);
                scl = new Vector3(1f, 1f + 0.12f * f, 1f);
                return;
            }
            if (k < 0.18f)
            {
                // 준비: 뒤로 젖히며 몸을 부풀림
                float f = k / 0.18f;
                pos = new Vector3(0, 0.06f * f, -0.12f * f);
                rot = Quaternion.Euler(-18f * f, 0, 0);
                scl = new Vector3(1f, 1f + 0.1f * f, 1f);
                return;
            }
            if (k < 0.42f)
            {
                // 덤벼들기 + 할퀴기 (특수 공격은 반대쪽으로 한 번 더)
                float f = (k - 0.18f) / 0.24f;
                bool second = procKind == AnimKind.Special && f > 0.5f;
                float sw = second ? -1f : 1f;
                float lunge = Mathf.Min(1f, f * 2f);
                pos = new Vector3(0.06f * sw, 0.02f, 0.48f * lunge);
                rot = Quaternion.Euler(30f * lunge, 26f * sw * (1f - Mathf.Abs(f * 2f % 1f - 0.5f)), -12f * sw);
                scl = new Vector3(1.1f, 0.9f, 1.12f);
                return;
            }
            {
                // 복귀
                float f = 1f - (k - 0.42f) / (ProcAttackTime - 0.42f);
                pos = new Vector3(0, 0, 0.4f * f);
                rot = Quaternion.Euler(18f * f, 0, 0);
            }
        }

        /// <summary>시야 밖의 적: 렌더러/빛/클릭 판정을 끈다 (로직은 그대로).</summary>
        public void SetHidden(bool hidden)
        {
            if (Hidden == hidden) return;
            Hidden = hidden;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = !hidden;
            if (hidden && stunStars != null) stunStars.gameObject.SetActive(false);
            foreach (var l in GetComponentsInChildren<Light>(true)) l.enabled = !hidden;
            var col = GetComponent<Collider>();
            if (col != null) col.enabled = !hidden;
        }

        // ── 아웃라인 (마우스 호버 흰색 / 등급 색 / 함정 해제 비교) ─────
        static Shader outlineShader;
        Material outlineMat;
        bool outlineOn;
        Color outlineColor;
        readonly List<Renderer> outlined = new List<Renderer>();

        /// <summary>모델 테두리 색 (null = 끔). 모델 렌더러에 뒤집힌 외곽 머티리얼을 하나 더 붙인다.</summary>
        // 여러 재질(서브메시)로 된 메시는 머티리얼을 덧붙이면 마지막 서브메시에만 테두리가 생긴다 (Unity 규칙).
        // 그런 렌더러는 같은 메시를 그리는 "껍질" 렌더러를 붙여 모든 서브메시에 테두리를 그린다.
        readonly Dictionary<Renderer, GameObject> outlineShells = new Dictionary<Renderer, GameObject>();

        public void SetOutline(Color? c)
        {
            if (!c.HasValue)
            {
                if (!outlineOn) return;
                outlineOn = false;
                foreach (var r in outlined)
                {
                    if (r == null) continue;
                    var list = new List<Material>(r.sharedMaterials);
                    list.Remove(outlineMat);
                    r.sharedMaterials = list.ToArray();
                }
                outlined.Clear();
                foreach (var kv in outlineShells) if (kv.Value != null) kv.Value.SetActive(false);
                return;
            }
            if (outlineShader == null) outlineShader = Resources.Load<Shader>("DungeonDice/Shaders/DDOutline");
            if (outlineShader == null || Visual == null) return;
            if (outlineMat == null) outlineMat = new Material(outlineShader) { name = "Outline" };
            if (!outlineOn || outlineColor != c.Value)
            {
                outlineColor = c.Value;
                outlineMat.SetColor("_OutlineColor", c.Value);
            }
            if (outlineOn) return;
            outlineOn = true;
            foreach (var r in Visual.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (r == disc || r.gameObject.name == "Disc" || r.gameObject.name == "OutlineShell") continue;
                var smr = r as SkinnedMeshRenderer;
                var mesh = smr != null ? smr.sharedMesh : r.GetComponent<MeshFilter>() is MeshFilter mf ? mf.sharedMesh : null;
                if (mesh == null) continue;
                if (mesh.subMeshCount > 1)
                {
                    if (!outlineShells.TryGetValue(r, out var shell) || shell == null) outlineShells[r] = shell = MakeOutlineShell(r, smr, mesh);
                    if (shell != null) { shell.SetActive(true); var sr = shell.GetComponent<Renderer>(); if (sr != null) sr.enabled = r.enabled; }
                    continue;
                }
                var mats = r.sharedMaterials;
                if (System.Array.IndexOf(mats, outlineMat) >= 0) continue;
                var mlist = new List<Material>(mats) { outlineMat };
                r.sharedMaterials = mlist.ToArray();
                outlined.Add(r);
            }
        }

        GameObject MakeOutlineShell(Renderer r, SkinnedMeshRenderer smr, Mesh mesh)
        {
            var go = new GameObject("OutlineShell");
            go.transform.SetParent(r.transform, false);
            go.layer = r.gameObject.layer;
            var mats = new Material[mesh.subMeshCount];
            for (int i = 0; i < mats.Length; i++) mats[i] = outlineMat;
            Renderer nr;
            if (smr != null)
            {
                var s = go.AddComponent<SkinnedMeshRenderer>();
                s.sharedMesh = mesh;
                s.bones = smr.bones;
                s.rootBone = smr.rootBone;
                s.localBounds = smr.localBounds;
                s.updateWhenOffscreen = smr.updateWhenOffscreen;
                nr = s;
            }
            else
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                nr = go.AddComponent<MeshRenderer>();
            }
            nr.sharedMaterials = mats;
            nr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            nr.receiveShadows = false;
            return go;
        }

        // ── 상태 ──────────────────────────────────────────
        public bool HasStatus(StatusKind k)
        {
            foreach (var s in Statuses) if (s.Kind == k) return true;
            return false;
        }

        public int StatusSum(StatusKind k)
        {
            int n = 0;
            foreach (var s in Statuses) if (s.Kind == k) n += s.Amount;
            return n;
        }

        public string StatusText()
        {
            var parts0 = Stance switch
            {
                Stance.Guard => "<color=#9fd0ff>방어 태세</color>",
                Stance.Rest => "<color=#9fffb0>휴식</color>",
                Stance.Ambush => "<color=#b8b8b8>매복</color>",
                _ => null
            };
            string head = parts0 == null ? "" : parts0;
            string rest = StatusTextCore();
            return head.Length > 0 && rest.Length > 0 ? head + " " + rest : head + rest;
        }

        string StatusTextCore()
        {
            var parts = new List<string>();
            if (Broken) parts.Add("<color=#ff9a6a>망가짐</color>");
            if (Shield > 0) parts.Add($"보호막{Shield}");
            foreach (var s in Statuses)
            {
                switch (s.Kind)
                {
                    case StatusKind.Dot: parts.Add($"{s.Label}{s.Amount}({s.Turns})"); break;
                    case StatusKind.Stun: parts.Add("기절"); break;
                    case StatusKind.AtkBuff: parts.Add(s.Amount >= 0 ? $"공격+{s.Amount}({s.Turns})" : $"{s.Label}{s.Amount}({s.Turns})"); break;
                    case StatusKind.Trial: parts.Add($"<color=#c080ff>{s.Label}({s.Turns})</color>"); break;

                    case StatusKind.Regen: parts.Add($"재생{s.Amount}({s.Turns})"); break;
                    case StatusKind.Stealth: parts.Add($"<color=#b9a8ff>은신({s.Turns})</color>"); break;
                }
            }
            if (Starve > 0) parts.Add($"<color=#c58cff>굶주림{Starve} (-{Starve * 10}%)</color>");
            else if (Hunger > 0) parts.Add($"<color=#b9a0d8>배고픔 {Hunger}/{Database.StarveGrace}</color>");
            if (BonusAtk > 0) parts.Add($"<color=#ffb855>★공격+{BonusAtk}</color>");
            if (BonusMaxHp > 0) parts.Add($"<color=#ffb855>★체력+{BonusMaxHp}</color>");
            if (BonusApPerTurn > 0) parts.Add($"<color=#ffb855>★AP+{BonusApPerTurn}</color>");
            return string.Join(" ", parts);
        }
    }
}
