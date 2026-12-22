using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DungeonDice
{
    // ── 저장 데이터 (JsonUtility) ──────────────────────────
    [Serializable] public class PosVal { public Vector2Int p; public int v; public int s; }
    [Serializable] public class LinkSave { public Vector2Int a, b; public int kind; }

    [Serializable]
    public class MapSave
    {
        public int w, h;
        public int[] tiles;
        public Vector2Int portal, treasure, bossSpawn;
        public Vector2Int escape = new Vector2Int(-1, -1);   // 탈출구 (예전 저장에는 없음)
        public Vector4 bossRoom;
        public int spawnRoom;
        public List<Vector4> rooms = new List<Vector4>();
        public List<PosVal> items = new List<PosVal>();
        public List<PosVal> traps = new List<PosVal>();
        // 다층 / 링크 / 기믹 (예전 저장에는 없음 → 단층)
        public int floors;
        public List<Vector4> floorRects = new List<Vector4>();
        public List<LinkSave> links = new List<LinkSave>();
        public List<LinkSave> stairPairs = new List<LinkSave>();
        public List<Vector2Int> voids = new List<Vector2Int>();
        public List<Vector2Int> wormDug = new List<Vector2Int>();
        public List<Vector2Int> ropes = new List<Vector2Int>();
        public List<LinkSave> wallTorches = new List<LinkSave>();
        public List<PosVal> gimmicks = new List<PosVal>();
        public List<PosVal> roomThemes = new List<PosVal>();   // p.x = 방 번호, v = RoomTheme
        public List<PosVal> decor = new List<PosVal>();        // 테마 장식물 칸
    }

    [Serializable] public class StatusSave { public int kind, amount, turns; public string label; }

    [Serializable]
    public class UnitSave
    {
        public int uid;
        public string id;
        public int team;
        public Vector2Int pos;
        public int hp, mp, shield, stance, ap, bonusAp, bonusAtk, bonusMaxHp, bonusApPerTurn, bonusDef, bonusEvasion;
        public bool distScaled;
        public bool rolled, aggro, stunned, broken;
        public List<StatusSave> statuses = new List<StatusSave>();
        public bool locked, lockedFresh, hasMoved, summonSick;
        public int vigilAp;
        public int lockedStance;
        public int orderKind, orderTarget;
        public Vector2Int orderDest;
        public float tier;
        public int spawnCooldown, spawnedBy, npcCooldown, incomePaid;
        public bool spawnerActive, talked;
        public string questId;
        public List<string> stock = new List<string>();
        public int grade, waveId;
        public bool beacon, hunt;
        public int starve, starveRecover, homeRoom, lifeTurns, hunger, escapes;
        public bool spooked;
        public bool noFeed, feedFirst;
        public bool vigil, patrol;
        public int hotkey, lastAbility = -1, patrolIdx;
        public int splitFamily;
        public string splitRoot;
        public List<Vector2Int> patrolPts = new List<Vector2Int>();
        public List<string> bag = new List<string>();
        public string hand1, hand2;
        public bool altWeapon;           // 무기 전환: 보조 무기를 든 상태
        public string stash1, stash2;    // 두손 검으로 바꾼 동안 넣어 둔 손 장비 (기사 · 성기사)
        public bool handItems;           // 직업 고유 무기도 손 칸 아이템으로 저장한 판 (없으면 예전 저장 → 고유 무기를 쥐여 준다)
        public int level, xp;            // 레벨 (0 = 레벨이 생기기 전 저장 → 모든 기술을 배운 Lv1)
        public List<string> learned = new List<string>();
    }

    [Serializable]
    public class WaveSave
    {
        public int index, arrive;
        public float tier;
        public bool spawned, engaged;
        public Vector2Int spawn;
        public List<string> units = new List<string>();
        public List<int> foes = new List<int>();
        public Vector2Int lastSeen;
        public int searchLeft;
        public List<Vector2Int> path = new List<Vector2Int>();
    }

    [Serializable] public class QuestSave { public string id, title; public int kind, giver, target, need, count, until; public Vector2Int dest; }
    [Serializable] public class ReservationSave { public int index; public Vector2Int target; public string card; }

    [Serializable]
    public class GameSave
    {
        public const int CurrentVersion = 1;   // 저장 형식을 예전 버전이 못 읽게 바꾸면 올린다
        public int version = CurrentVersion;
        public string savedAt;
        public MapSave map;
        public List<UnitSave> units = new List<UnitSave>();
        public List<string> hand = new List<string>();
        public List<string> itemHand = new List<string>();
        public List<ReservationSave> reservations = new List<ReservationSave>();
        public int gold, turn, kills, bossState, bonusCards, lastEngageTurn, stalkerUid, buildingsBuilt, questSeq;
        public bool treasureTaken;
        public RunStats stats = new RunStats();
        public AltarSave altar = new AltarSave();
        public List<LevelUpSave> levelUps = new List<LevelUpSave>();
        public int relicDodge = -1; public bool relicCandle;
        public List<FloorGoal> goals = new List<FloorGoal>();
        public CentipedeSave centipede = new CentipedeSave();
        public int bossWarn;               // 이미 띄운 보스 각성 경고 (비트)
        public string bossId;              // 이번 판 보스 (쓰러진 뒤에도 이름을 쓰려고. 예전 저장에는 없음)
        public string fog;                 // 칸마다 '0' 미탐험 / '1' 탐험
        public List<int> enteredRooms = new List<int>();
        public List<Vector2Int> playerTraps = new List<Vector2Int>();
        public List<QuestSave> quests = new List<QuestSave>();
        public List<string> log = new List<string>();
        public Vector3 camTarget;
        public float camYaw, ortho;

        // 캠프 연동 / 이벤트
        public float playTime;
        public int runWood, runStone, runCrystal;
        public List<string> runRelics = new List<string>();   // 이번 판에 찾은 유물 (아직 캠프에 안 옮김)
        public string runId;
        public string leader;
        public List<string> deck = new List<string>();
        public bool hard;
        public int merchantTurn, merchantState, merchantUid;
        public bool merchantDiscount, hasMerchantRoom;
        public Vector4 merchantRoom;
        public int nextWaveTurn, waveCount;
        public int wormNext, wormCount, wormFloor, wormDepth, wormRange, wormHole;
        public bool wormPlanned, wormUp;
        public List<Vector2Int> wormPath = new List<Vector2Int>();
        public List<WaveSave> waves = new List<WaveSave>();
        public int gems;
        public bool hasGems;
        public bool timeAttack;
        public int difficulty;
        public int diffVersion;          // 2 = 난이도 3단계 번호 (쉬움 0 · 보통 1 · 어려움 2)
    }

    /// <summary>
    /// 슬롯 파일 읽기/쓰기. 슬롯은 1~3번 셋뿐이고, 슬롯 하나 = 캠프 + (하던) 던전 한 벌이다.
    /// 새 게임은 빈 슬롯에서 캠프부터 시작하고, 던전은 그 슬롯에 내 턴마다 자동 저장한다. 캠프로 돌아가면 던전 저장은 지운다.
    /// </summary>
    public static class SaveSystem
    {
        public const int FirstSlot = 1, LastSlot = 3;
        public const int SlotCount = LastSlot - FirstSlot + 1;
        /// <summary>마지막 Read가 저장을 돌려주지 못한 이유 (저장이 없을 뿐이면 null).</summary>
        public static string LastError { get; private set; }
        /// <summary>저장이 깨져서가 아니라 더 새로운 게임 버전에서 만든 것이라 못 읽었는가.</summary>
        public static bool NewerVersion { get; private set; }
        /// <summary>던전을 불러오지 못해 타이틀로 돌아온 이유 (타이틀이 한 번 보여 준다).</summary>
        public static string ReturnReason;
        /// <summary>타이틀의 CONTINUE → 던전 씬이 시작될 때 이 슬롯을 불러온다.</summary>
        public static int PendingLoadSlot = -1;
        /// <summary>지금 하는 슬롯 (-1 = 없음). 캠프(Meta)와 던전 자동 저장이 모두 이 슬롯을 쓴다.</summary>
        public static int CurrentSlot = -1;

        /// <summary>새 게임: 첫 빈 슬롯 (없으면 -1).</summary>
        public static int FirstEmpty()
        {
            for (int i = FirstSlot; i <= LastSlot; i++) if (!Exists(i)) return i;
            return -1;
        }

        static SaveSystem()
        {
            // 예전 자동 저장 칸(0번)은 빈 슬롯으로 옮긴다 (빈 칸이 없으면 그대로 둠)
            try
            {
                if (File.Exists(PathOf(0)))
                {
                    int e = FirstEmpty();
                    if (e > 0) File.Move(PathOf(0), PathOf(e));
                }
            }
            catch (Exception ex) { Debug.LogWarning("[DungeonDice] 예전 자동 저장 옮기기 실패: " + ex.Message); }
            MigrateSharedCamp();
        }

        /// <summary>예전에는 캠프가 하나뿐이었다: 던전 저장이 있는 슬롯마다(없으면 슬롯 1) 복사해 주고, 다 옮겼으면 지운다.</summary>
        public static void MigrateSharedCamp()
        {
            string old = Path.Combine(Application.persistentDataPath, "dungeondice_camp.json");
            try
            {
                if (!File.Exists(old)) return;
                bool any = false;
                for (int i = FirstSlot; i <= LastSlot; i++)
                {
                    if (!Exists(i)) continue;
                    any = true;
                    if (!SafeFile.Exists(CampPathOf(i))) File.Copy(old, CampPathOf(i));
                }
                if (!any) File.Copy(old, CampPathOf(FirstSlot));
                File.Delete(old);
            }
            catch (Exception ex) { Debug.LogWarning("[DungeonDice] 예전 캠프 저장 옮기기 실패: " + ex.Message); }
        }

        public static string PathOf(int slot) => Path.Combine(Application.persistentDataPath, $"dungeondice_save_{slot}.json");
        public static string CampPathOf(int slot) => Path.Combine(Application.persistentDataPath, $"dungeondice_camp_{slot}.json");
        /// <summary>쓰고 있는 슬롯인가 (캠프나 던전 중 하나라도 있음).</summary>
        public static bool Exists(int slot) => HasRun(slot) || SafeFile.Exists(CampPathOf(slot));
        /// <summary>하던 던전이 있는가.</summary>
        public static bool HasRun(int slot) => SafeFile.Exists(PathOf(slot));

        public static void Write(int slot, GameSave s)
        {
            s.savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            SafeFile.Write(PathOf(slot), JsonUtility.ToJson(s));
        }

        public static GameSave Read(int slot)
        {
            LastError = null;
            NewerVersion = false;
            var s = SafeFile.Read<GameSave>(PathOf(slot), x => x.map != null && x.map.tiles != null && x.map.tiles.Length > 0, out bool broken);
            if (broken) LastError = "던전 저장을 읽을 수 없습니다.";
            if (s != null && s.version > GameSave.CurrentVersion)
            {
                NewerVersion = true;
                LastError = "더 새로운 버전에서 저장한 던전입니다. 게임을 업데이트하세요.";
                return null;
            }
            return s;
        }

        /// <summary>슬롯을 비운다 (캠프 + 던전).</summary>
        public static void Delete(int slot)
        {
            SafeFile.Delete(PathOf(slot));
            SafeFile.Delete(CampPathOf(slot));
        }

        /// <summary>던전이 끝났거나 포기함: 던전 저장만 지우고 캠프는 남긴다.</summary>
        public static void DeleteRun(int slot) => SafeFile.Delete(PathOf(slot));

        /// <summary>슬롯 요약 (메뉴 표시용): "턴 12 · 골드 30 · 2026-12-05 14:00", 던전이 없으면 "캠프 · …". 빈 슬롯이면 null.</summary>
        public static string Summary(int slot)
        {
            if (!Exists(slot)) return null;
            if (!HasRun(slot)) return $"캠프 · {File.GetLastWriteTime(CampPathOf(slot)):yyyy-MM-dd HH:mm}";
            var s = Read(slot);
            if (s == null) return "<color=#ffb4ab>던전 저장을 읽을 수 없음</color>";
            var l = CampDefs.Leader(s.leader);
            return $"{(l != null ? l.Title + " · " : "")}턴 {s.turn} · 골드 {s.gold} · {s.savedAt}";
        }

        /// <summary>가장 최근에 한 슬롯 (없으면 -1).</summary>
        public static int MostRecent()
        {
            int best = -1;
            DateTime bestT = DateTime.MinValue;
            for (int i = FirstSlot; i <= LastSlot; i++)
            {
                if (!Exists(i)) continue;
                DateTime a = File.GetLastWriteTime(PathOf(i)), b = File.GetLastWriteTime(CampPathOf(i));   // 없는 파일은 1601년
                var t = a > b ? a : b;
                if (t > bestT) { bestT = t; best = i; }
            }
            return best;
        }
    }
}
