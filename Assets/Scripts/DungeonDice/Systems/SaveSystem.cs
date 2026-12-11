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
        public bool stanceLocked, rolled, aggro, stunned, broken;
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
    }

    [Serializable]
    public class WaveSave
    {
        public int index, arrive;
        public float tier;
        public bool spawned, engaged;
        public Vector2Int spawn;
        public List<string> units = new List<string>();
        public List<Vector2Int> path = new List<Vector2Int>();
    }

    [Serializable] public class QuestSave { public string id, title; public int kind, giver, target; public Vector2Int dest; }
    [Serializable] public class ReservationSave { public int index; public Vector2Int target; public string card; }

    [Serializable]
    public class GameSave
    {
        public int version = 1;
        public string savedAt;
        public MapSave map;
        public List<UnitSave> units = new List<UnitSave>();
        public List<string> hand = new List<string>();
        public List<string> itemHand = new List<string>();
        public List<ReservationSave> reservations = new List<ReservationSave>();
        public int gold, turn, kills, bossState, bonusCards, lastEngageTurn, stalkerUid, buildingsBuilt, questSeq;
        public bool treasureTaken;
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
    }

    /// <summary>
    /// 슬롯 파일 읽기/쓰기. 슬롯은 1~3번 셋뿐 (저장 · 불러오기 모두 같은 3칸).
    /// 자동 저장은 따로 칸이 없고, 지금 하는 판의 슬롯(CurrentSlot)에 덮어쓴다:
    /// 새 판 = 첫 빈 슬롯을 차지 (빈 칸이 없으면 직접 저장할 때까지 자동 저장 안 함), 불러오거나 직접 저장하면 그 슬롯.
    /// </summary>
    public static class SaveSystem
    {
        public const int FirstSlot = 1, LastSlot = 3;
        public const int SlotCount = LastSlot - FirstSlot + 1;
        /// <summary>타이틀의 CONTINUE → 던전 씬이 시작될 때 이 슬롯을 불러온다.</summary>
        public static int PendingLoadSlot = -1;
        /// <summary>지금 하는 판의 슬롯 (-1 = 없음). 내 턴이 돌아올 때마다 여기에 자동 저장한다.</summary>
        public static int CurrentSlot = -1;
        /// <summary>새 판이 빈 슬롯을 스스로 차지했는가 (판을 포기하면 그 슬롯을 지운다. 직접 저장/불러온 슬롯은 남김).</summary>
        public static bool CurrentSlotClaimed;

        /// <summary>새 판: 첫 빈 슬롯 (없으면 -1).</summary>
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
        }

        public static string PathOf(int slot) => Path.Combine(Application.persistentDataPath, $"dungeondice_save_{slot}.json");
        public static bool Exists(int slot) => File.Exists(PathOf(slot));

        public static void Write(int slot, GameSave s)
        {
            s.savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            File.WriteAllText(PathOf(slot), JsonUtility.ToJson(s));
        }

        public static GameSave Read(int slot)
        {
            try
            {
                if (!Exists(slot)) return null;
                return JsonUtility.FromJson<GameSave>(File.ReadAllText(PathOf(slot)));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[DungeonDice] 저장 파일을 읽지 못했습니다 (슬롯 {slot}): {e.Message}");
                return null;
            }
        }

        public static void Delete(int slot)
        {
            if (Exists(slot)) File.Delete(PathOf(slot));
        }

        /// <summary>슬롯 요약 (메뉴 표시용): "턴 12 · 골드 30 · 2026-12-05 14:00". 없으면 null.</summary>
        public static string Summary(int slot)
        {
            var s = Read(slot);
            if (s == null) return null;
            var l = CampDefs.Leader(s.leader);
            return $"{(l != null ? l.Title + " · " : "")}턴 {s.turn} · 골드 {s.gold} · {s.savedAt}";
        }

        /// <summary>가장 최근에 저장된 슬롯 (없으면 -1).</summary>
        public static int MostRecent()
        {
            int best = -1;
            DateTime bestT = DateTime.MinValue;
            for (int i = FirstSlot; i <= LastSlot; i++)
            {
                if (!Exists(i)) continue;
                var t = File.GetLastWriteTime(PathOf(i));
                if (t > bestT) { bestT = t; best = i; }
            }
            return best;
        }
    }
}
