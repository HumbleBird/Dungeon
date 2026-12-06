using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 개발자 창 (F1)의 "생성" · "몬스터" 탭.
    /// - 생성: 몬스터 수 · 빈 방 · 함정 수 · 몬스터 구성(등급 표) · 카드 등급 확률 · 층 수 · 보스 게이지 · 거대 웜 · 그 밖.
    /// - 몬스터: 종류별 체력 · 공격 · 방어 · 확률 · 주사위 · 태세 · 스킬(교체 / AP · 사거리 · 범위 · 피해). 바로 적용.
    /// </summary>
    public partial class GameUI
    {
        Vector2 devGenScroll, devMonScroll;
        float devGenViewH = 600f;
        string devMonster;

        void DrawDevGen(Rect area)
        {
            float w = area.width - 18;
            var view = new Rect(0, 0, w, devGenViewH);
            devGenScroll = GUI.BeginScrollView(area, devGenScroll, view);
            float x = 0, y = 0;
            bool ch = false;
            GUI.Label(new Rect(x, y, w, 18), "<b>몬스터 · 함정 수</b>  <color=#aaaaaa>(다음 던전부터)</color>", tiny); y += 20;
            ch |= IntStep(x, y, w, $"몬스터 수 배율 %", ref GenTuning.MonsterPct, 10); y += 26;
            ch |= IntStep(x, y, w, "방 하나 최대 몬스터", ref GenTuning.MaxPerRoom, 1); y += 26;
            ch |= IntStep(x, y, w, "빈 방 확률 %", ref GenTuning.EmptyRoomPct, 5); y += 26;
            ch |= IntStep(x, y, w, "함정 수 배율 %", ref GenTuning.TrapPct, 10); y += 32;

            GUI.Label(new Rect(x, y, w, 18), "<b>몬스터 구성 (등급 표)</b>  <color=#aaaaaa>가중치 → 비율</color>", tiny); y += 20;
            for (int i = 0; i < GenTuning.MonsterKindW.Length; i++)
            {
                ch |= IntStep(x, y, w, $"{GenTuning.MonsterKindNames[i]}  <color=#aaaaaa>{GenTuning.MonsterKindPct(i)}%</color>", ref GenTuning.MonsterKindW[i], i == 4 ? 1 : 5);
                y += 26;
            }
            y += 6;
            GUI.Label(new Rect(x, y, w, 18), "<b>카드 등급 확률</b>  <color=#aaaaaa>가중치(×10) → 지금 확률 (훈련장 보너스 포함)</color>", tiny); y += 20;
            int luck = RunConfig.Current != null ? RunConfig.Current.GradeLuck : 0;
            for (int g = 0; g < Grades.Count; g++)
            {
                ch |= IntStep(x, y, w, $"{Grades.Tag(g)}  <color=#aaaaaa>{Grades.ChancePct(g, luck)}%</color>", ref GenTuning.CardGradeW10[g], g == 0 ? 50 : g <= 2 ? 10 : 2);
                y += 26;
            }
            y += 6;

            // 층 (1~5층) · 목표 시간
            GUI.Label(new Rect(x, y, w, 18), "<b>층 수</b>  <color=#aaaaaa>가중치 → 확률 (다음 던전부터)</color>", tiny); y += 20;
            for (int i = 0; i < GenTuning.FloorW.Length; i++)
            {
                var sd = GenTuning.FloorSide(i + 1);
                ch |= IntStep(x, y, w, $"{i + 1}층  <color=#aaaaaa>{GenTuning.FloorPct(i)}% · 층마다 {sd.x}~{sd.y}칸</color>", ref GenTuning.FloorW[i], 5);
                y += 26;
            }
            ch |= IntStep(x, y, w, $"한 판 목표 시간(분)  <color=#aaaaaa>전체 약 {GenTuning.AreaBudget}칸</color>", ref GenTuning.TargetMinutes, 5); y += 26;
            ch |= IntStep(x, y, w, "보스가 본진과 같은 층 %", ref GenTuning.BossSameFloorPct, 5); y += 26;
            ch |= IntStep(x, y, w, "광원: 횃불 없는 곳", ref GenTuning.LightAmbient, 5); y += 26;
            ch |= IntStep(x, y, w, "광원: 몬스터 공격 ±% (0/100일 때)", ref GenTuning.LightPower, 5); y += 26;
            ch |= IntStep(x, y, w, "광원: 몬스터 방어 ± (0/100일 때)", ref GenTuning.LightDef, 1); y += 26;
            ch |= IntStep(x, y, w, "버려진 횃불 수", ref GenTuning.TorchPickups, 1); y += 26;
            ch |= IntStep(x, y, w, $"테스트 씬 층 수  <color=#aaaaaa>{(GameManager.TestMode ? "(지금 테스트 중)" : "")}</color>", ref GenTuning.TestFloors, 1); y += 32;

            // 보스 각성 게이지
            GUI.Label(new Rect(x, y, w, 18), "<b>보스 각성 게이지</b>  <color=#aaaaaa>처치 몫 + 턴 몫 = 100%면 깨어남 (0 = 끔)</color>", tiny); y += 20;
            ch |= IntStep(x, y, w, "처치 수", ref GenTuning.BossWakeKills, 1); y += 26;
            ch |= IntStep(x, y, w, "지난 턴 수", ref GenTuning.BossWakeTurn, 1); y += 26;
            ch |= IntStep(x, y, w, "타임 어택: 시간(분)", ref GenTuning.BossWakeMinutes, 1); y += 26;
            float th = (w - 4) / 2f;
            ch |= OnOff(new Rect(x, y, th, 22), "보스룸 진입", ref GenTuning.BossWakeRoom);
            ch |= OnOff(new Rect(x + th + 4, y, th, 22), "공격받으면", ref GenTuning.BossWakeHit);
            y += 30;

            // 거대 웜
            GUI.Label(new Rect(x, y, w, 18), "<b>거대 웜</b>  <color=#aaaaaa>(다층 던전 · 바로 적용)</color>", tiny); y += 20;
            ch |= OnOff(new Rect(x, y, w, 22), "거대 웜 등장", ref GenTuning.WormOn); y += 26;
            ch |= IntStep(x, y, w, "등장 간격 최소 (턴)", ref GenTuning.WormMinGap, 5); y += 26;
            ch |= IntStep(x, y, w, "등장 간격 최대 (턴)", ref GenTuning.WormMaxGap, 5); y += 26;
            ch |= IntStep(x, y, w, "한 판 최대 등장", ref GenTuning.WormMax, 1); y += 26;
            ch |= IntStep(x, y, w, "예고 (몇 턴 전)", ref GenTuning.WormWarn, 1); y += 26;
            ch |= IntStep(x, y, w, $"몸 굵기  <color=#aaaaaa>{GenTuning.WormSize}×{GenTuning.WormSize} = {GenTuning.WormSize * GenTuning.WormSize}칸</color>", ref GenTuning.WormSize, 1); y += 26;
            ch |= IntStep(x, y, w, "세로로 뚫는 층 경계 수  <color=#aaaaaa>(층 수-1까지)</color>", ref GenTuning.WormDepth, 1); y += 26;
            ch |= IntStep(x, y, w, "추락 피해 (층마다 최대 체력 %)", ref GenTuning.FallPctPerFloor, 5); y += 26;
            ch |= IntStep(x, y, w, "밧줄 AP (층마다)", ref GenTuning.RopeAp, 1); y += 32;

            // 그 밖
            GUI.Label(new Rect(x, y, w, 18), "<b>그 밖</b>  <color=#aaaaaa>(바로 적용)</color>", tiny); y += 20;
            ch |= IntStep(x, y, w, "금광 수입 횟수 (그 뒤 고갈)", ref GenTuning.MinePayouts, 1); y += 26;
            ch |= IntStep(x, y, w, "매복 기습: 기절 확률 +%", ref GenTuning.AmbushStunBonus, 5); y += 26;
            ch |= IntStep(x, y, w, "매복 기습: 상태 이상 +턴", ref GenTuning.AmbushDebuffTurns, 1); y += 26;
            ch |= IntStep(x, y, w, "벽 기습: 본진에서 최소 거리", ref GenTuning.WallBurstMinDist, 1); y += 26;
            ch |= IntStep(x, y, w, "벽 뚫은 흔적: 최근 몇 칸", ref GenTuning.TrailLen, 1); y += 32;

            if (ch) GenTuning.Save();
            float hw = (w - 4) / 2f;
            if (Button(new Rect(x, y, hw, 26), "기본값으로", new Color(0.22f, 0.32f, 0.3f), true, tinyC)) GenTuning.ResetDefaults();
            if (Button(new Rect(x + hw + 4, y, hw, 26), "이 설정으로 새 던전", new Color(0.5f, 0.3f, 0.15f), GM.CanControl, tinyC)) { GenTuning.Save(); GM.NewGame(); }
            y += 32;
            devGenViewH = y;
            GUI.EndScrollView();
        }

        void DrawDevMonsters(Rect area)
        {
            var table = MonsterTable.Current;
            float w = area.width - 18;
            var entry = devMonster != null ? table.For(devMonster) : null;
            if (entry == null)
            {
                devMonster = null;
                var defs = MonsterTable.MonsterDefs();
                var view = new Rect(0, 0, w, 22 + defs.Count * 28);
                devMonScroll = GUI.BeginScrollView(area, devMonScroll, view);
                GUI.Label(new Rect(0, 0, w, 20), MonsterTable.IsAsset ? "<color=#aaaaaa>몬스터를 고르세요 (MonsterTable 에셋에 저장됨)</color>" : "<color=#ff9a7a>MonsterTable 에셋 없음 — 이번 실행에만 적용</color>", tiny);
                for (int i = 0; i < defs.Count; i++)
                {
                    var d = defs[i];
                    var e = table.For(d.Id);
                    string tag = e == null ? "<color=#888888>표에 없음</color>" : e.use ? "<color=#9fe89f>사용</color>" : "<color=#aaaaaa>기본값</color>";
                    if (Button(new Rect(0, 22 + i * 28, w, 25), $"{d.Name}  <color=#aaaaaa>{d.Id} · HP {d.MaxHp} · 공격 {d.Atk}</color>  {tag}", new Color(0.3f, 0.2f, 0.2f), true, smallC))
                    {
                        if (e == null) { e = MonsterTable.OriginalOf(d.Id) ?? MonsterTable.FromDef(d); table.entries.Add(e); table.MarkDirty(); }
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

            GUI.Label(new Rect(x, y, w, 18), "<b>스킬</b>  <color=#aaaaaa>(첫 번째 = 일반 공격 · ◀▶ 교체 · 값을 바꾸면 이 몬스터 전용 사본)</color>", tiny); y += 20;
            for (int i = 0; i < entry.abilities.Count; i++)
            {
                var ae = entry.abilities[i];
                Fill(new Rect(x, y - 2, w, 1), new Color(1f, 1f, 1f, 0.12f));
                var baseAb = Database.Ability(ae.ability);
                if (Button(new Rect(x, y, 24, 22), "◀", col, true, tinyC)) { ae.ability = CycleAbility(ae.ability, -1); ae.custom = false; MonsterTable.RefreshAbility(ae); ch = true; }
                GUI.Label(new Rect(x + 28, y + 2, w - 110, 20), $"{(i == 0 ? "일반: " : "")}<b>{(ae.custom && !string.IsNullOrEmpty(ae.name) ? ae.name : baseAb?.Name ?? ae.ability)}</b>{(ae.custom ? " <color=#ffd34d>[조정]</color>" : "")}", tiny);
                if (Button(new Rect(x + w - 80, y, 24, 22), "▶", col, true, tinyC)) { ae.ability = CycleAbility(ae.ability, 1); ae.custom = false; MonsterTable.RefreshAbility(ae); ch = true; }
                if (Button(new Rect(x + w - 52, y, 52, 22), "빼기", new Color(0.45f, 0.2f, 0.2f), entry.abilities.Count > 1, tinyC)) { entry.abilities.RemoveAt(i); ch = true; break; }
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
            if (Button(new Rect(x, y, w, 24), "+ 스킬 추가", col, entry.abilities.Count < 4, tinyC))
            {
                var first = entry.abilities.Count > 0 ? entry.abilities[0].ability : "slash";
                var ab = Database.Ability(first);
                if (ab != null) { entry.abilities.Add(MonsterTable.FromAbility(ab)); ch = true; }
            }
            y += 30;
            devMonViewH = y;
            GUI.EndScrollView();

            if (ch)
            {
                ClampEntry(entry);
                GM.DevApplyMonster(entry);
            }
        }

        float devMonViewH = 1200f;

        static void ClampEntry(MonsterTable.Entry e)
        {
            e.maxHp = Mathf.Max(1, e.maxHp); e.maxMp = Mathf.Max(0, e.maxMp); e.atk = Mathf.Max(0, e.atk); e.defense = Mathf.Max(0, e.defense);
            e.critDamage = Mathf.Max(100, e.critDamage);
            e.diceCount = Mathf.Clamp(e.diceCount, 1, 12); e.diceSides = Mathf.Clamp(e.diceSides, 1, 20); e.maxAp = Mathf.Max(0, e.maxAp);
            foreach (var a in e.abilities)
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
