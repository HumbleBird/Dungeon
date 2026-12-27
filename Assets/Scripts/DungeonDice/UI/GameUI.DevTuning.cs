using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 개발자 창 (F1)의 "생성" · "몬스터" · "아군" 탭.
    /// - 생성: 하위 탭 (던전 · 몬스터 · 카드 · 빛/낮밤 · 보스/웜 · 함정/상자 · 기타). 기본값 / 새 던전 버튼은 아래 고정.
    /// - 몬스터 · 아군: 종류별 체력 · 공격 · 방어 · 확률 · 주사위 · 태세 · 스킬(교체 / AP · 사거리 · 범위 · 피해). 바로 적용.
    /// </summary>
    public partial class GameUI
    {
        Vector2 devGenScroll, devMonScroll;
        float devGenViewH = 600f;
        string devMonster;
        MonsterTable.Entry devMonNew;   // 아직 표에 없는 유닛: 값을 처음 바꿀 때 표에 들어간다

        int devGenSec;
        static readonly string[] DevGenSecs = { "던전", "몬스터", "카드", "빛 · 낮밤", "보스 · 웜", "함정 · 상자", "기타", "이벤트", "공격", "아이템" };

        /// <summary>생성 탭: 주제별 하위 탭 + 아래에 고정된 기본값 / 새 던전 버튼.</summary>
        void DrawDevGen(Rect area)
        {
            float w = area.width;
            // 하위 탭 (한 줄에 5개)
            float y0 = area.y;
            for (int i = 0; i < DevGenSecs.Length; i++)
            {
                int row = i / 5, n = Mathf.Min(5, DevGenSecs.Length - row * 5), k = i % 5;
                float bw = (w - 3 * (n - 1)) / n;
                var c = devGenSec == i ? new Color(0.45f, 0.35f, 0.2f) : new Color(0.22f, 0.22f, 0.28f);
                if (Button(new Rect(area.x + (bw + 3) * k, y0 + row * 24, bw, 21), DevGenSecs[i], c, true, tinyC) && devGenSec != i)
                {
                    devGenSec = i;
                    devGenScroll = Vector2.zero;
                    GUIUtility.keyboardControl = 0;
                }
            }
            const float tabsH = 52f, footH = 32f;
            var body = new Rect(area.x, y0 + tabsH, w, area.height - tabsH - footH);

            float vw = w - 18;
            devGenScroll = GUI.BeginScrollView(body, devGenScroll, new Rect(0, 0, vw, devGenViewH));
            float x = 0, y = 0;
            bool ch = false;
            switch (devGenSec)
            {
                case 0: ch = DevGenDungeon(x, ref y, vw); break;
                case 1: ch = DevGenMonsters(x, ref y, vw); break;
                case 2: ch = DevGenCards(x, ref y, vw); break;
                case 3: ch = DevGenLight(x, ref y, vw); break;
                case 4: ch = DevGenBossWorm(x, ref y, vw); break;
                case 5: ch = DevGenTraps(x, ref y, vw); break;
                case 7: DevGenEvents(x, ref y, vw); break;
                case 8: DevGenAttack(x, ref y, vw); break;
                case 9: DevGenItems(x, ref y, vw); break;
                default: ch = DevGenMisc(x, ref y, vw); break;
            }
            devGenViewH = y;
            GUI.EndScrollView();
            if (ch) GenTuning.Save();

            // 항상 보이는 버튼
            float fy = body.yMax + 6, hw = (w - 4) / 2f;
            if (Button(new Rect(area.x, fy, hw, 26), "기본값으로", new Color(0.22f, 0.32f, 0.3f), true, tinyC)) GenTuning.ResetDefaults();
            if (Button(new Rect(area.x + hw + 4, fy, hw, 26), "이 설정으로 새 던전", new Color(0.5f, 0.3f, 0.15f), GM.CanControl, tinyC)) { GenTuning.Save(); GM.NewGame(); }
        }

        void DevHeader(float x, ref float y, float w, string title, string note)
        {
            GUI.Label(new Rect(x, y, w, 18), $"<b>{title}</b>" + (note != null ? $"  <color=#aaaaaa>{note}</color>" : ""), tiny);
            y += 20;
        }

        bool DevGenDungeon(float x, ref float y, float w)
        {
            bool ch = false;
            DevHeader(x, ref y, w, "층 수", "가중치 → 확률 (다음 던전부터)");
            for (int i = 0; i < GenTuning.FloorW.Length; i++)
            {
                var sd = GenTuning.FloorSide(i + 1);
                ch |= IntStep(x, y, w, $"{i + 1}층  <color=#aaaaaa>{GenTuning.FloorPct(i)}% · 층마다 {sd.x}~{sd.y}칸</color>", ref GenTuning.FloorW[i], 5); y += 26;
            }
            y += 6;
            DevHeader(x, ref y, w, "크기 · 배치", "(다음 던전부터)");
            ch |= IntStep(x, y, w, $"한 판 목표 시간(분)  <color=#aaaaaa>전체 약 {GenTuning.AreaBudget}칸</color>", ref GenTuning.TargetMinutes, 5); y += 26;
            ch |= IntStep(x, y, w, "빈 방 확률 %", ref GenTuning.EmptyRoomPct, 5); y += 26;
            ch |= IntStep(x, y, w, "보스가 야영지와 같은 층 %", ref GenTuning.BossSameFloorPct, 5); y += 26;
            ch |= IntStep(x, y, w, $"테스트 씬 층 수  <color=#aaaaaa>{(TestSceneSetup.TestMode ? "(지금 테스트 중)" : "")}</color>", ref GenTuning.TestFloors, 1); y += 26;
            return ch;
        }

        bool DevGenMonsters(float x, ref float y, float w)
        {
            bool ch = false;
            DevHeader(x, ref y, w, "몬스터 수", "(다음 던전부터)");
            ch |= IntStep(x, y, w, "몬스터 수 배율 %", ref GenTuning.MonsterPct, 10); y += 26;
            ch |= IntStep(x, y, w, "방 하나 최대 몬스터", ref GenTuning.MaxPerRoom, 1); y += 32;
            DevHeader(x, ref y, w, "테마 방", "납골당 · 역병 무덤 · 점액 동굴 · 흡혈 성소");
            ch |= IntStep(x, y, w, "층마다 테마 방 최소", ref GenTuning.ThemeMin, 1); y += 26;
            ch |= IntStep(x, y, w, "층마다 테마 방 최대", ref GenTuning.ThemeMax, 1); y += 26;
            ch |= IntStep(x, y, w, "테마 방 몬스터 수 %", ref GenTuning.ThemeMonsterPct, 10); y += 26;
            ch |= IntStep(x, y, w, "테마 보스 등장 %  <color=#aaaaaa>(먼 방)</color>", ref GenTuning.ThemeBossPct, 5); y += 26;
            ch |= IntStep(x, y, w, "테마 방 추가 함정 수", ref GenTuning.ThemeTraps, 1); y += 26;
            ch |= IntStep(x, y, w, "테마 방 장식물 수  <color=#aaaaaa>(구석)</color>", ref GenTuning.ThemeDecor, 1); y += 32;
            DevHeader(x, ref y, w, "몬스터 구성 (등급 표)", "가중치 → 비율");
            for (int i = 0; i < GenTuning.MonsterKindW.Length; i++)
            {
                ch |= IntStep(x, y, w, $"{GenTuning.MonsterKindNames[i]}  <color=#aaaaaa>{GenTuning.MonsterKindPct(i)}%</color>", ref GenTuning.MonsterKindW[i], i == 4 ? 1 : 5);
                y += 26;
            }
            y += 6;
            DevHeader(x, ref y, w, "매복 기습", "(바로 적용)");
            ch |= IntStep(x, y, w, "기절 확률 +%", ref GenTuning.AmbushStunBonus, 5); y += 26;
            ch |= IntStep(x, y, w, "상태 이상 +턴", ref GenTuning.AmbushDebuffTurns, 1); y += 26;
            return ch;
        }

        bool DevGenCards(float x, ref float y, float w)
        {
            bool ch = false;
            DevHeader(x, ref y, w, "시작 유닛 카드", $"(다음 던전부터 · 모두 합쳐 {Database.MaxHand}장까지)");
            ch |= IntStep(x, y, w, "전위  <color=#aaaaaa>전사 · 기사 · 도적 …</color>", ref GenTuning.StartFront, 1); y += 26;
            ch |= IntStep(x, y, w, "후위  <color=#aaaaaa>궁수 · 마법사 …</color>", ref GenTuning.StartBack, 1); y += 26;
            ch |= IntStep(x, y, w, "아무 유닛", ref GenTuning.StartAny, 1); y += 32;
            DevHeader(x, ref y, w, "카드 등급 확률", "가중치(×10) → 지금 확률 (훈련장 보너스 포함)");
            int luck = RunConfig.Current != null ? RunConfig.Current.GradeLuck : 0;
            for (int g = 0; g < Grades.Count; g++)
            {
                ch |= IntStep(x, y, w, $"{Grades.Tag(g)}  <color=#aaaaaa>{Grades.ChancePct(g, luck)}%</color>", ref GenTuning.CardGradeW10[g], g == 0 ? 50 : g <= 2 ? 10 : 2);
                y += 26;
            }
            return ch;
        }

        bool DevGenLight(float x, ref float y, float w)
        {
            bool ch = false;
            DevHeader(x, ref y, w, "광원", null);
            ch |= IntStep(x, y, w, "횃불 없는 곳 밝기", ref GenTuning.LightAmbient, 5); y += 26;
            ch |= IntStep(x, y, w, "몬스터 공격 ±% (0/100일 때)", ref GenTuning.LightPower, 5); y += 26;
            ch |= IntStep(x, y, w, "몬스터 방어 ± (0/100일 때)", ref GenTuning.LightDef, 1); y += 26;
            ch |= IntStep(x, y, w, "버려진 횃불 수", ref GenTuning.TorchPickups, 1); y += 32;
            DevHeader(x, ref y, w, "낮 / 밤", "(바로 적용 · 밤 0턴 = 항상 낮)");
            bool dn = false;
            dn |= IntStep(x, y, w, "낮 길이 (턴)", ref GenTuning.DayLength, 1); y += 26;
            dn |= IntStep(x, y, w, "밤 길이 (턴)", ref GenTuning.NightLength, 1); y += 26;
            dn |= IntStep(x, y, w, "밤: 아군 시야 감소 (칸)", ref GenTuning.NightSight, 1); y += 26;
            dn |= IntStep(x, y, w, "밤: 적 공격력 +", ref GenTuning.NightAtk, 1); y += 26;
            dn |= IntStep(x, y, w, "밤: 달빛 밝기 %", ref GenTuning.NightLightPct, 10); y += 26;
            if (dn) GM.DayNightSystem.DevDayNightChanged();
            return ch | dn;
        }

        bool DevGenBossWorm(float x, ref float y, float w)
        {
            bool ch = false;
            DevHeader(x, ref y, w, "보스 각성 게이지", "처치 몫 + 턴 몫 = 100%면 깨어남 (0 = 끔)");
            ch |= IntStep(x, y, w, "처치 수", ref GenTuning.BossWakeKills, 1); y += 26;
            ch |= IntStep(x, y, w, "지난 턴 수", ref GenTuning.BossWakeTurn, 1); y += 26;
            ch |= IntStep(x, y, w, "타임 어택: 시간(분)", ref GenTuning.BossWakeMinutes, 1); y += 26;
            float th = (w - 4) / 2f;
            ch |= OnOff(new Rect(x, y, th, 22), "보스룸 진입", ref GenTuning.BossWakeRoom);
            ch |= OnOff(new Rect(x + th + 4, y, th, 22), "공격받으면", ref GenTuning.BossWakeHit);
            y += 32;
            DevHeader(x, ref y, w, "거대 웜", "(다층 던전 · 바로 적용)");
            ch |= OnOff(new Rect(x, y, w, 22), "거대 웜 등장", ref GenTuning.WormOn); y += 26;
            ch |= IntStep(x, y, w, "등장 간격 최소 (턴)", ref GenTuning.WormMinGap, 5); y += 26;
            ch |= IntStep(x, y, w, "등장 간격 최대 (턴)", ref GenTuning.WormMaxGap, 5); y += 26;
            ch |= IntStep(x, y, w, "한 판 최대 등장", ref GenTuning.WormMax, 1); y += 26;
            ch |= IntStep(x, y, w, "예고 (몇 턴 전)", ref GenTuning.WormWarn, 1); y += 26;
            ch |= IntStep(x, y, w, $"몸 굵기  <color=#aaaaaa>{GenTuning.WormSize}×{GenTuning.WormSize} = {GenTuning.WormSize * GenTuning.WormSize}칸</color>", ref GenTuning.WormSize, 1); y += 26;
            ch |= IntStep(x, y, w, "세로로 뚫는 층 경계 수  <color=#aaaaaa>(층 수-1까지)</color>", ref GenTuning.WormDepth, 1); y += 26;
            ch |= IntStep(x, y, w, "추락 피해 (층마다 최대 체력 %)", ref GenTuning.FallPctPerFloor, 5); y += 26;
            ch |= IntStep(x, y, w, "밧줄 AP (층마다)", ref GenTuning.RopeAp, 1); y += 26;
            return ch;
        }

        bool DevGenTraps(float x, ref float y, float w)
        {
            bool ch = false;
            DevHeader(x, ref y, w, "함정", "(피해는 바로, 개수 · 비율은 다음 던전부터)");
            ch |= IntStep(x, y, w, "함정 수 배율 %", ref GenTuning.TrapPct, 10); y += 26;
            ch |= IntStep(x, y, w, "생성 함정 중 가시 함정 %  <color=#aaaaaa>(나머지 독)</color>", ref GenTuning.SpikeSharePct, 10); y += 26;
            ch |= IntStep(x, y, w, "가시 함정 피해", ref GenTuning.SpikeDmg, 1); y += 26;
            ch |= IntStep(x, y, w, "독 함정: 턴당 독 피해", ref GenTuning.PoisonDmg, 1); y += 26;
            ch |= IntStep(x, y, w, "독 함정: 독 턴 수", ref GenTuning.PoisonTurns, 1); y += 26;
            ch |= IntStep(x, y, w, "덫 설치(아군 덫) 피해", ref GenTuning.PlayerTrapDmg, 1); y += 32;
            DevHeader(x, ref y, w, "보물 상자", "(보상은 바로, 개수는 다음 던전부터)");
            ch |= IntStep(x, y, w, "상자 수 배율 %", ref GenTuning.ChestCountPct, 10); y += 26;
            ch |= IntStep(x, y, w, "골드", ref GenTuning.ChestGold, 1); y += 26;
            ch |= IntStep(x, y, w, "카드 장 수", ref GenTuning.ChestCards, 1); y += 26;
            ch |= IntStep(x, y, w, "횃불 카드 확률 %", ref GenTuning.ChestTorchPct, 5); y += 26;
            ch |= IntStep(x, y, w, "목재", ref GenTuning.ChestWood, 1); y += 26;
            ch |= IntStep(x, y, w, "석재", ref GenTuning.ChestStone, 1); y += 32;
            DevHeader(x, ref y, w, "저주 상자", null);
            ch |= IntStep(x, y, w, "저주 상자 수 배율 %", ref GenTuning.CursedCountPct, 10); y += 26;
            ch |= IntStep(x, y, w, "버틸 턴", ref GenTuning.TrialTurns, 1); y += 26;
            ch |= IntStep(x, y, w, "극복 보상: 마정석", ref GenTuning.TrialCrystal, 1); y += 26;
            return ch;
        }

        /// <summary>이벤트 수치 (예전 바로 실행 → 진행 탭 아래쪽에서 옮겨 옴).</summary>
        void DevGenEvents(float x, ref float y, float w)
        {
            float tw = (w - 8) / 3f;
            var col = new Color(0.22f, 0.32f, 0.3f);
            DevHeader(x, ref y, w, "이벤트 수치", "(저장됨 · 다음 판부터, 간격/확률은 바로)");
            bool ch = false;
            ch |= OnOff(new Rect(x, y, tw, 22), "웨이브", ref EventTuning.WavesOn);
            ch |= OnOff(new Rect(x + tw + 4, y, tw, 22), "상인", ref EventTuning.MerchantOn);
            ch |= OnOff(new Rect(x + (tw + 4) * 2, y, tw, 22), "벽 기습", ref EventTuning.WallBurstOn);
            y += 28;
            ch |= IntStep(x, y, w, "첫 웨이브 턴", ref EventTuning.FirstWaveTurn, 1); y += 26;
            ch |= IntStep(x, y, w, "웨이브 간격(턴)", ref EventTuning.WaveInterval, 1); y += 26;
            ch |= IntStep(x, y, w, "웨이브 예고(턴 전)", ref EventTuning.WaveWarnTurns, 1); y += 26;
            ch |= IntStep(x, y, w, "웨이브 기본 수", ref EventTuning.WaveBaseSize, 1); y += 26;
            ch |= IntStep(x, y, w, "웨이브 최대 수", ref EventTuning.WaveMaxSize, 1); y += 26;
            ch |= IntStep(x, y, w, "상인 최소 턴", ref EventTuning.MerchantMin, 1); y += 26;
            ch |= IntStep(x, y, w, "상인 최대 턴", ref EventTuning.MerchantMax, 1); y += 26;
            ch |= IntStep(x, y, w, "웨이브 ↔ 도적 습격 최소 간격(턴)", ref EventTuning.EventGap, 1); y += 26;
            ch |= IntStep(x, y, w, "벽 기습 확률 %", ref EventTuning.WallBurstPct, 2); y += 26;
            ch |= IntStep(x, y, w, "빈 방 기습 확률 %", ref EventTuning.RoomAmbushPct, 2); y += 28;
            if (ch) EventTuning.Save();
            if (Button(new Rect(x, y, w, 24), "이벤트 수치 기본값으로", col, true, tinyC)) EventTuning.ResetDefaults();
            y += 30;
        }

        string devAbility = "slash";
        static readonly string[] TargetNames = System.Enum.GetNames(typeof(TargetKind));
        static readonly string[] AreaNames = System.Enum.GetNames(typeof(AreaKind));
        static readonly string[] ElemNames = { "없음", "불", "얼음", "번개", "독" };

        /// <summary>공격 · 스킬 수치: 고른 스킬의 AP · 사거리 · 대상 · 범위 · 최대 대상 수 · 추가 피해 · 속성 (바로 적용 · 저장).</summary>
        void DevGenAttack(float x, ref float y, float w)
        {
            var ab = Database.Ability(devAbility);
            DevHeader(x, ref y, w, "공격 · 스킬", "(바로 적용 · 저장. 몬스터 표의 스킬 사본은 다음 판부터)");
            if (ab != null)
            {
                var v = AbilityTuning.Read(ab);
                GUI.Label(new Rect(x, y, w, 20), $"<b>{ab.Name}</b> <color=#888888>{ab.Id}</color>" + (AbilityTuning.Changed(ab) ? " <color=#ffb070>(조정됨)</color>" : ""), tiny); y += 22;
                bool ch = false;
                ch |= IntStep(x, y, w, "AP", ref v.Ap, 1); y += 26;
                ch |= IntStep(x, y, w, "MP", ref v.Mp, 1); y += 26;
                ch |= IntStep(x, y, w, "사거리", ref v.Range, 1); y += 26;
                ch |= IntStep(x, y, w, "최소 사거리 (바로 옆 못 쏨 = 2)", ref v.MinRange, 1); y += 26;
                ch |= Cycle(x, ref y, w, "대상", ref v.Target, TargetNames);
                ch |= Cycle(x, ref y, w, "범위 모양", ref v.Area, AreaNames);
                ch |= IntStep(x, y, w, "범위 크기", ref v.AreaSize, 1); y += 26;
                ch |= IntStep(x, y, w, "최대 대상 수 (0 = 범위 안 전부)", ref v.MaxTargets, 1); y += 26;
                ch |= IntStep(x, y, w, "추가 피해 (공격력에 더함)", ref v.Dmg, 1); y += 26;
                ch |= Cycle(x, ref y, w, "속성", ref v.Element, ElemNames);
                if (ch) AbilityTuning.Set(ab, v);
                if (Button(new Rect(x, y, w, 22), "이 스킬 기본값으로", new Color(0.3f, 0.26f, 0.22f), true, tinyC)) AbilityTuning.Reset(ab);
                y += 30;
            }
            DevHeader(x, ref y, w, "스킬 고르기", null);
            float bw = (w - 6) / 3f; int k = 0;
            foreach (var a in Database.Abilities.Values)
            {
                if (a.Id.Contains("#")) continue;
                var c = a.Id == devAbility ? new Color(0.45f, 0.35f, 0.2f) : AbilityTuning.Changed(a) ? new Color(0.4f, 0.3f, 0.2f) : new Color(0.22f, 0.22f, 0.28f);
                if (Button(new Rect(x + (bw + 3) * (k % 3), y, bw, 22), a.Name, c, true, tinyC)) { devAbility = a.Id; GUIUtility.keyboardControl = 0; }
                if (++k % 3 == 0) y += 24;
            }
            y += 30;
        }

        bool Cycle(float x, ref float y, float w, string label, ref int v, string[] names)
        {
            GUI.Label(new Rect(x, y + 2, w - 160, 20), label, tiny);
            int n = names.Length, old = v;
            if (Button(new Rect(x + w - 156, y, 150, 22), $"◀ {names[Mathf.Clamp(v, 0, n - 1)]} ▶", new Color(0.25f, 0.25f, 0.32f), true, tinyC)) v = (v + 1) % n;
            y += 26;
            return v != old;
        }

        /// <summary>무기 한손 / 양손 (바로 적용 · 저장). 직업 계열 규칙은 Database.GearRule.</summary>
        void DevGenItems(float x, ref float y, float w)
        {
            ItemDb.LoadKinds();
            DevHeader(x, ref y, w, "무기 한손 / 양손", "(클릭해서 바꿈 · 바로 적용 · 저장)");
            foreach (var d in ItemDb.Weapons())
            {
                GUI.Label(new Rect(x, y + 2, w - 110, 20), $"{d.Name} <color=#888888>{d.Category}</color>", tiny);
                bool two = d.Kind == ItemKind.TwoHand;
                if (Button(new Rect(x + w - 104, y, 100, 22), two ? "양손" : "한손", two ? new Color(0.5f, 0.3f, 0.22f) : new Color(0.25f, 0.4f, 0.5f), true, tinyC))
                    ItemDb.SetKind(d, two ? ItemKind.OneHand : ItemKind.TwoHand);
                y += 25;
            }
            y += 8;
        }

        bool DevGenMisc(float x, ref float y, float w)
        {
            bool ch = false;
            DevHeader(x, ref y, w, "그 밖", "(바로 적용)");
            ch |= IntStep(x, y, w, "금광 수입 횟수 (그 뒤 고갈)", ref GenTuning.MinePayouts, 1); y += 26;
            ch |= IntStep(x, y, w, "벽 기습: 야영지에서 최소 거리", ref GenTuning.WallBurstMinDist, 1); y += 26;
            ch |= IntStep(x, y, w, "벽 뚫은 흔적: 최근 몇 칸", ref GenTuning.TrailLen, 1); y += 32;
            DevHeader(x, ref y, w, "카메라 픽셀화", "(바로 적용 · 작을수록 굵은 픽셀 · 기본 360)");
            bool px = IntStep(x, y, w, "세로 픽셀 수", ref GenTuning.PixelRes, 20); y += 26;
            if (px) { GenTuning.PixelRes = Mathf.Clamp(GenTuning.PixelRes, 120, 1080); GM.SetupPixelizer(); }
            ch |= px;
            return ch;
        }

        void DrawDevMonsters(Rect area, bool ally)
        {
            var table = MonsterTable.Current;
            float w = area.width - 18;
            var entry = devMonster != null ? table.For(devMonster) ?? devMonNew : null;
            if (entry == null)
            {
                devMonster = null;
                var defs = ally ? MonsterTable.AllyDefs() : MonsterTable.MonsterDefs();
                var view = new Rect(0, 0, w, 22 + defs.Count * 28);
                devMonScroll = GUI.BeginScrollView(area, devMonScroll, view);
                GUI.Label(new Rect(0, 0, w, 20), MonsterTable.IsAsset ? $"<color=#aaaaaa>{(ally ? "아군 유닛을" : "몬스터를")} 고르세요 (MonsterTable 에셋에 저장됨)</color>" : "<color=#ff9a7a>MonsterTable 에셋 없음 — 이번 실행에만 적용</color>", tiny);
                for (int i = 0; i < defs.Count; i++)
                {
                    var d = defs[i];
                    var e = table.For(d.Id);
                    string tag = e != null && e.use ? "<color=#9fe89f>사용</color>" : "<color=#aaaaaa>기본값</color>";
                    if (Button(new Rect(0, 22 + i * 28, w, 25), $"{d.Name}  <color=#aaaaaa>{d.Id} · HP {d.MaxHp} · 공격 {d.Atk}</color>  {tag}", ally ? new Color(0.2f, 0.25f, 0.35f) : new Color(0.3f, 0.2f, 0.2f), true, smallC))
                    {
                        devMonNew = e == null ? MonsterTable.OriginalOf(d.Id) ?? MonsterTable.FromDef(d) : null;
                        devMonster = d.Id;
                        devMonScroll = Vector2.zero;
                    }
                }
                GUI.EndScrollView();
                return;
            }

            var def = Database.Unit(entry.monster);
            var v = new Rect(0, 0, w, devMonViewH);
            devMonScroll = GUI.BeginScrollView(area, devMonScroll, v);
            float x = 0, y = 0, hw = (w - 4) / 2f, tw = (w - 8) / 3f;
            var col = new Color(0.22f, 0.32f, 0.3f);
            if (Button(new Rect(x, y, 60, 22), "◀ 목록", new Color(0.25f, 0.25f, 0.32f), true, tinyC)) { devMonster = null; devMonScroll = Vector2.zero; GUI.EndScrollView(); return; }
            GUI.Label(new Rect(x + 66, y + 2, w - 66, 20), $"<b>{def?.Name ?? entry.monster}</b> <color=#aaaaaa>({entry.monster})</color>", small);
            y += 26;
            bool ch = false;
            ch |= OnOff(new Rect(x, y, tw, 22), "표 사용", ref entry.use);
            if (Button(new Rect(x + tw + 4, y, tw, 22), "기본값", col, true, tinyC))
            {
                var o = MonsterTable.OriginalOf(entry.monster);
                if (o != null) { bool use = entry.use; JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(o), entry); entry.use = use; ch = true; }
            }
            if (Button(new Rect(x + (tw + 4) * 2, y, tw, 22), "에셋 저장", col, MonsterTable.IsAsset, tinyC)) table.SaveAsset();
            y += 28;
            if (!entry.use) { GUI.Label(new Rect(x, y, w, 18), "<color=#ffcf8a>표 사용이 꺼져 있어 코드 기본값으로 싸웁니다</color>", tiny); y += 20; }

            GUI.Label(new Rect(x, y, w, 18), "<b>기본</b>", tiny); y += 20;
            ch |= IntStep(x, y, w, "체력", ref entry.maxHp, 1); y += 26;
            ch |= IntStep(x, y, w, "MP", ref entry.maxMp, 1); y += 26;
            ch |= IntStep(x, y, w, "공격력", ref entry.atk, 1); y += 26;
            ch |= IntStep(x, y, w, "방어력", ref entry.defense, 1); y += 30;
            GUI.Label(new Rect(x, y, w, 18), "<b>전투 확률 (%)</b>", tiny); y += 20;
            ch |= IntStep(x, y, w, "명중", ref entry.accuracy, 5); y += 26;
            ch |= IntStep(x, y, w, "회피", ref entry.evasion, 5); y += 26;
            ch |= IntStep(x, y, w, "치명타", ref entry.critChance, 5); y += 26;
            ch |= IntStep(x, y, w, "치명 피해 %", ref entry.critDamage, 10); y += 26;
            ch |= IntStep(x, y, w, "기절시킬 확률", ref entry.stunChance, 5); y += 26;
            ch |= IntStep(x, y, w, "기절 저항", ref entry.stunResist, 5); y += 30;
            GUI.Label(new Rect(x, y, w, 18), $"<b>주사위 (AP)</b>  <color=#aaaaaa>{entry.diceCount}d{entry.diceSides}{(entry.maxAp > 0 ? $" (최대 {entry.maxAp})" : "")}</color>", tiny); y += 20;
            ch |= IntStep(x, y, w, "주사위 개수", ref entry.diceCount, 1); y += 26;
            ch |= IntStep(x, y, w, "주사위 면", ref entry.diceSides, 1); y += 26;
            ch |= IntStep(x, y, w, "AP 상한 (0 = 없음)", ref entry.maxAp, 1); y += 30;
            GUI.Label(new Rect(x, y, w, 18), "<b>태세 · 특수</b>", tiny); y += 20;
            ch |= IntStep(x, y, w, "방어 피해 감소 %", ref entry.guardReduce, 5); y += 26;
            ch |= IntStep(x, y, w, "방어 반격", ref entry.guardCounter, 1); y += 26;
            ch |= IntStep(x, y, w, "휴식 체력", ref entry.restHp, 1); y += 26;
            ch |= IntStep(x, y, w, "매복 피해 (0 = 불가)", ref entry.ambushDmg, 1); y += 26;
            ch |= OnOff(new Rect(x, y, hw, 22), "공중", ref entry.flying);
            ch |= OnOff(new Rect(x + hw + 4, y, hw, 22), "밀쳐내기 면역", ref entry.unstoppable);
            y += 30;

            GUI.Label(new Rect(x, y, w, 18), "<b>스킬</b>  <color=#aaaaaa>(첫 번째 = 일반 공격 · ◀▶ 교체 · 값을 바꾸면 이 유닛 전용 사본)</color>", tiny); y += 20;
            ch |= DevSkillList(x, ref y, w, col, entry.abilities);
            if (entry.altAbilities.Count > 0)
            {
                GUI.Label(new Rect(x, y, w, 18), $"<b>무기 전환 스킬</b>  <color=#aaaaaa>({def?.AltWeapon})</color>", tiny); y += 20;
                ch |= DevSkillList(x, ref y, w, col, entry.altAbilities);
            }
            devMonViewH = y;
            GUI.EndScrollView();

            if (ch)
            {
                ClampEntry(entry);
                GM.DevTools.DevApplyMonster(entry);
            }
        }

        /// <summary>스킬 목록 편집: 교체 · 빼기 · 추가 · 수치.</summary>
        bool DevSkillList(float x, ref float y, float w, Color col, List<MonsterTable.AbilityEntry> list)
        {
            bool ch = false;
            for (int i = 0; i < list.Count; i++)
            {
                var ae = list[i];
                Fill(new Rect(x, y - 2, w, 1), new Color(1f, 1f, 1f, 0.12f));
                var baseAb = Database.Ability(ae.ability);
                if (Button(new Rect(x, y, 24, 22), "◀", col, true, tinyC)) { ae.ability = CycleAbility(ae.ability, -1); ae.custom = false; MonsterTable.RefreshAbility(ae); ch = true; }
                GUI.Label(new Rect(x + 28, y + 2, w - 110, 20), $"{(i == 0 ? "일반: " : "")}<b>{(ae.custom && !string.IsNullOrEmpty(ae.name) ? ae.name : baseAb?.Name ?? ae.ability)}</b>{(ae.custom ? " <color=#ffb855>[조정]</color>" : "")}", tiny);
                if (Button(new Rect(x + w - 80, y, 24, 22), "▶", col, true, tinyC)) { ae.ability = CycleAbility(ae.ability, 1); ae.custom = false; MonsterTable.RefreshAbility(ae); ch = true; }
                if (Button(new Rect(x + w - 52, y, 52, 22), "빼기", new Color(0.45f, 0.2f, 0.2f), list.Count > 1, tinyC)) { list.RemoveAt(i); ch = true; break; }
                y += 26;
                bool ach = false;
                ach |= IntStep(x + 8, y, w - 8, "AP", ref ae.apCost, 1); y += 24;
                ach |= IntStep(x + 8, y, w - 8, "MP", ref ae.mpCost, 1); y += 24;
                ach |= IntStep(x + 8, y, w - 8, "사거리", ref ae.range, 1); y += 24;
                if (ae.area != AreaKind.Single) { ach |= IntStep(x + 8, y, w - 8, $"범위 크기 ({ae.area})", ref ae.areaSize, 1); y += 24; }
                foreach (var f in ae.effects)
                {
                    if (f.kind == EffectKind.Damage) { ach |= IntStep(x + 8, y, w - 8, f.addAtk ? "피해 (공격력 +)" : "고정 피해", ref f.amount, 1); y += 24; }
                    else if (f.kind == EffectKind.Dot) { ach |= IntStep(x + 8, y, w - 8, $"{f.label ?? "도트"} 턴당 피해", ref f.amount, 1); y += 24; ach |= IntStep(x + 8, y, w - 8, $"{f.label ?? "도트"} 턴", ref f.duration, 1); y += 24; }
                    else if (f.kind == EffectKind.Stun) { ach |= IntStep(x + 8, y, w - 8, "기절 턴", ref f.duration, 1); y += 24; }
                    else if (f.kind == EffectKind.Heal || f.kind == EffectKind.Shield || f.kind == EffectKind.AtkBuff) { ach |= IntStep(x + 8, y, w - 8, f.kind == EffectKind.Heal ? "회복" : f.kind == EffectKind.Shield ? "보호막" : "공격 버프", ref f.amount, 1); y += 24; }
                }
                if (ach) { ae.custom = true; ch = true; }
                y += 4;
            }
            if (Button(new Rect(x, y, w, 24), "+ 스킬 추가", col, list.Count < 4, tinyC))
            {
                var first = list.Count > 0 ? list[0].ability : "slash";
                var ab = Database.Ability(first);
                if (ab != null) { list.Add(MonsterTable.FromAbility(ab)); ch = true; }
            }
            y += 30;
            return ch;
        }

        float devMonViewH = 1200f;

        static void ClampEntry(MonsterTable.Entry e)
        {
            e.maxHp = Mathf.Max(1, e.maxHp); e.maxMp = Mathf.Max(0, e.maxMp); e.atk = Mathf.Max(0, e.atk); e.defense = Mathf.Max(0, e.defense);
            e.critDamage = Mathf.Max(100, e.critDamage);
            e.diceCount = Mathf.Clamp(e.diceCount, 1, 12); e.diceSides = Mathf.Clamp(e.diceSides, 1, 20); e.maxAp = Mathf.Max(0, e.maxAp);
            foreach (var list in new[] { e.abilities, e.altAbilities })
            foreach (var a in list)
            {
                a.apCost = Mathf.Max(0, a.apCost); a.mpCost = Mathf.Max(0, a.mpCost); a.range = Mathf.Max(0, a.range); a.areaSize = Mathf.Max(0, a.areaSize);
                foreach (var f in a.effects) { f.amount = Mathf.Max(0, f.amount); f.duration = Mathf.Max(0, f.duration); }
            }
        }

        /// <summary>스킬 교체: 몬스터 사본을 뺀 모든 스킬을 이름순으로 돈다.</summary>
        static string CycleAbility(string id, int dir)
        {
            var ids = new List<string>();
            foreach (var a in Database.Abilities.Values) if (a.Id != null && !a.Id.Contains("#m.")) ids.Add(a.Id);
            ids.Sort((p, q) => string.CompareOrdinal(Database.Ability(p).Name, Database.Ability(q).Name));
            if (ids.Count == 0) return id;
            int i = ids.IndexOf(id);
            i = i < 0 ? 0 : (i + dir + ids.Count) % ids.Count;
            return ids[i];
        }
    }
}
