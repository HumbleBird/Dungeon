using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 낮과 밤 (턴 단위로 바뀜, 낮 DayLength턴 → 밤 NightLength턴).
    /// 밤: 시야 감소, 적 공격력 증가, 밤 몬스터(망령/박쥐/구울)가 주로 출현, 벽 기습 증가,
    ///     회복 카드 반감 / 독·화염 카드 강화, 호위 마차는 밤에 멈추고, 현상수배 보상 증가.
    /// 낮: 회복 카드 강화 / 독 카드 반감, 마차 이동.
    /// 연출: 보스 각성 · 추적자 출현 시 카메라가 그곳을 보여 주고 돌아온다 (그 동안 조작 불가).
    /// </summary>
    public class DayNightSystem
    {
        readonly GameManager gm;
        public DayNightSystem(GameManager gm) { this.gm = gm; }

        internal Light sunLight;
        internal bool lastNight;
        internal Coroutine lightRoutine;

        internal static readonly Color DayAmbient = new Color(0.1f, 0.095f, 0.11f);
        internal static readonly Color DaySun = new Color(0.9f, 0.8f, 0.66f);
        internal const float DaySunIntensity = 0.42f;
        internal static readonly Color NightAmbient = new Color(0.04f, 0.04f, 0.07f);
        internal static readonly Color NightMoon = new Color(0.42f, 0.52f, 0.95f);
        internal const float NightMoonIntensity = 0.16f;

        public bool IsNight => gm.Turn > 0 && Database.NightLength > 0 && ((gm.Turn - 1) % Database.DayNightCycle) >= Database.DayLength;

        /// <summary>현재 시간대가 끝나기까지 남은 턴 (이번 턴 포함).</summary>
        public int TurnsLeftInPhase
        {
            get
            {
                int c = (Mathf.Max(1, gm.Turn) - 1) % Database.DayNightCycle;
                return IsNight ? Database.DayNightCycle - c : Database.DayLength - c;
            }
        }

        /// <summary>턴 시작마다: 시간대가 바뀌었으면 조명·시야를 바꾸고 알린다.</summary>
        internal void UpdateDayNight(bool announce)
        {
            bool night = IsNight;
            bool changed = night != lastNight;
            lastNight = night;
            ApplyLighting(!announce);
            gm.FogSystem.fogDirty = true;
            if (!changed || !announce) return;
            if (night)
            {
                gm.WorldSystem.ShowAlert("☾  밤이 찾아왔습니다", $"시야 -{Database.NightSightPenalty} · 적 공격력 +{Database.NightEnemyAtk} · 밤 몬스터 출현 · 회복 카드 반감, 독/화염 카드 강화 · 마차 정지");
                gm.AddLog($"<color=#8fa8ff>☾ 밤 ({Database.NightLength}턴)</color>: 시야가 줄고 적이 사나워집니다. 망령·박쥐·구울이 주로 나타나고 벽 기습이 늘어납니다.");
                AudioManager.Sfx(Sounds.Curse, 0.5f);
            }
            else
            {
                gm.WorldSystem.ShowAlert("☀  날이 밝았습니다", "시야 회복 · 회복 카드 강화, 독 카드 반감 · 호위 마차 이동 재개");
                gm.AddLog($"<color=#ffd890>☀ 낮 ({Database.DayLength}턴)</color>: 시야가 돌아오고 회복 카드가 강해집니다.");
            }
        }

        /// <summary>개발자 창에서 낮/밤 수치를 바꿨을 때: 지금 턴의 시간대 · 조명 · 시야를 다시 계산.</summary>
        public void DevDayNightChanged()
        {
            GenTuning.Clamp();
            UpdateDayNight(false);
        }

        internal void ApplyLighting(bool instant)
        {
            if (sunLight == null)
            {
                foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { sunLight = l; break; }
            }
            bool night = IsNight;
            var amb = night ? NightAmbient : DayAmbient;
            var col = night ? NightMoon : DaySun;
            float inten = night ? NightMoonIntensity * GenTuning.NightLightPct / 100f : DaySunIntensity;
            if (night) amb *= Mathf.Clamp(GenTuning.NightLightPct / 100f, 0f, 3f);
            if (lightRoutine != null) gm.StopCoroutine(lightRoutine);
            if (instant)
            {
                RenderSettings.ambientLight = amb;
                if (sunLight != null) { sunLight.color = col; sunLight.intensity = inten; }
                return;
            }
            lightRoutine = gm.StartCoroutine(LerpLighting(amb, col, inten));
        }

        internal IEnumerator LerpLighting(Color amb, Color col, float inten)
        {
            var a0 = RenderSettings.ambientLight;
            var c0 = sunLight != null ? sunLight.color : col;
            float i0 = sunLight != null ? sunLight.intensity : inten;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 1.5f)
            {
                float k = Mathf.SmoothStep(0f, 1f, t);
                RenderSettings.ambientLight = Color.Lerp(a0, amb, k);
                if (sunLight != null) { sunLight.color = Color.Lerp(c0, col, k); sunLight.intensity = Mathf.Lerp(i0, inten, k); }
                yield return null;
            }
            RenderSettings.ambientLight = amb;
            if (sunLight != null) { sunLight.color = col; sunLight.intensity = inten; }
            lightRoutine = null;
        }

        /// <summary>새로 나타나는 몬스터 종류: 밤에는 밤 몬스터 위주.</summary>
        internal string PickSpawnEnemy(float tier)
        {
            if (!IsNight) return DungeonMap.PickEnemy(tier);   // 밤에는 박쥐 · 구울 · 망령만 나온다
            float r = Random.value;
            if (tier < 0.4f) return r < 0.5f ? "bat" : "ghoul";
            return r < 0.45f ? "wraith" : r < 0.75f ? "bat" : "ghoul";
        }

        /// <summary>시간대에 따른 공격력 보정 (밤의 적).</summary>
        internal int TimeAtkBonus(Unit u) => IsNight && u.Team == Team.Enemy && !u.IsBuilding ? Database.NightEnemyAtk : 0;

        /// <summary>시간대에 따른 스킬 카드 효과 배율.</summary>
        public float CardTimeMult(string abilityId)
        {
            if (gm.Turn <= 0 || string.IsNullOrEmpty(abilityId)) return 1f;
            bool night = IsNight;
            switch (abilityId)
            {
                case "card_heal":
                case "card_regen": return night ? 0.5f : 1.5f;
                case "card_poison": return night ? 1.5f : 0.5f;
                case "card_fireball": return night ? 1.5f : 1f;
            }
            return 1f;
        }

        /// <summary>카드 설명에 붙이는 시간대 효과 문구.</summary>
        public string CardTimeNote(CardDef c)
        {
            if (c == null || c.Type != CardType.Skill) return null;
            float m = CardTimeMult(c.Ref);
            if (Mathf.Approximately(m, 1f)) return null;
            string when = IsNight ? "밤" : "낮";
            return m > 1f ? $"<color=#9fe89f>{when}: 효과 +{Mathf.RoundToInt((m - 1f) * 100)}%</color>"
                          : $"<color=#ff9a7a>{when}: 효과 -{Mathf.RoundToInt((1f - m) * 100)}%</color>";
        }

        /// <summary>상단 바 툴팁: 지금 시간대의 효과.</summary>
        public string TimeEffectsText()
        {
            if (IsNight)
                return $"☾ 밤 — {TurnsLeftInPhase}턴 뒤 낮\n• 아군 시야 -{Database.NightSightPenalty}\n• 적 공격력 +{Database.NightEnemyAtk}\n• 망령·박쥐·구울이 주로 출현, 벽 기습 2배\n" +
                       "• 회복/재생 카드 효과 -50%, 독·화염구 카드 +50%\n• 호위 마차는 밤에 멈춤 · 현상수배 보상 +50%";
            return $"☀ 낮 — {TurnsLeftInPhase}턴 뒤 밤\n• 회복/재생 카드 효과 +50%\n• 독 카드 효과 -50%\n• 호위 마차 이동";
        }

        // ── 카메라 연출 ───────────────────────────────────
        internal bool cinematic;
        internal readonly List<(Vector2Int p, int r)> revealSpots = new List<(Vector2Int, int)>();

        /// <summary>
        /// 그곳으로 카메라를 옮겨 잠깐 보여 주고(주변 revealR칸을 잠시 밝힘) 원래 자리로 돌아온다.
        /// zoom &gt; 0이면 가까이 당기고, shakeIt이면 흔든다. 연출 중에는 조작 불가.
        /// </summary>
        internal IEnumerator CinematicLook(Vector2Int p, int revealR, float hold, float zoom = 0f, bool shakeIt = false, System.Action onArrive = null)
        {
            while (cinematic) yield return null;
            cinematic = true;
            var prevTarget = gm.BoardBuilder.camPan ?? gm.BoardBuilder.camTarget;   // 이동 중이었으면 그 목적지로 돌아온다
            float prevOrtho = gm.BoardBuilder.orthoSize;

            // 잠시 밝힐 칸 중 아직 못 본 칸은 끝나고 다시 어둠으로 되돌린다
            var wasUnknown = new List<Vector2Int>();
            for (int dx = -revealR; dx <= revealR; dx++)
            for (int dy = -revealR; dy <= revealR; dy++)
            {
                var q = p + new Vector2Int(dx, dy);
                if (gm.Map.InBounds(q) && gm.FogSystem.fog != null && gm.FogSystem.fog[q.x, q.y] == FogSystem.FogUnknown) wasUnknown.Add(q);
            }
            revealSpots.Add((p, revealR));
            gm.FogSystem.fogDirty = true;

            gm.BoardBuilder.camPan = BoardBuilder.CellCenter(p);
            float t = 0f;
            while (gm.BoardBuilder.camPan.HasValue && t < 1.2f) { t += Time.unscaledDeltaTime; yield return null; }
            if (zoom > 0f)
                for (float k = 0f; k < 1f; k += Time.unscaledDeltaTime / 0.45f) { gm.BoardBuilder.orthoSize = Mathf.Lerp(prevOrtho, zoom, Mathf.SmoothStep(0, 1, k)); yield return null; }
            onArrive?.Invoke();
            if (shakeIt) { gm.BoardBuilder.Shake(0.7f); AudioManager.Sfx(Sounds.WallBreak, 0.8f); }
            for (t = 0f; t < hold; t += Time.unscaledDeltaTime)
            {
                if (shakeIt && t > hold * 0.45f && t - Time.unscaledDeltaTime <= hold * 0.45f) gm.BoardBuilder.Shake(0.45f);
                yield return null;
            }

            revealSpots.RemoveAll(s => s.p == p && s.r == revealR);
            if (gm.FogSystem.fog != null)
                foreach (var q in wasUnknown)
                    if (gm.FogSystem.fog[q.x, q.y] != FogSystem.FogUnknown) { gm.FogSystem.fog[q.x, q.y] = FogSystem.FogUnknown; gm.FogSystem.MarkFogCellDirty(q); }
            gm.FogSystem.visibleTiles.RemoveAll(q => gm.FogSystem.fog[q.x, q.y] == FogSystem.FogUnknown);
            gm.FogSystem.fogDirty = true;

            gm.BoardBuilder.camPan = prevTarget;
            float o0 = gm.BoardBuilder.orthoSize;
            for (float k = 0f; k < 1f; k += Time.unscaledDeltaTime / 0.5f) { gm.BoardBuilder.orthoSize = Mathf.Lerp(o0, prevOrtho, Mathf.SmoothStep(0, 1, k)); yield return null; }
            gm.BoardBuilder.orthoSize = prevOrtho;
            t = 0f;
            while (gm.BoardBuilder.camPan.HasValue && t < 1f) { t += Time.unscaledDeltaTime; yield return null; }
            cinematic = false;
        }

        internal IEnumerator BossCinematic()
        {
            if (gm.BossSystem.Boss == null) yield break;
            var boss = gm.BossSystem.Boss;
            yield return CinematicLook(boss.Pos, 3, 1.8f, Mathf.Max(BoardBuilder.MinOrtho, 3.4f), true, () => { if (boss != null) boss.PlayEnrage(); });
        }

        // ── 개발자 맵 전체 보기: 켜기 전 상태 기억 ────────
        internal bool[,] fogSnapshot;

        internal void SnapshotFog()
        {
            if (gm.FogSystem.fog == null) return;
            fogSnapshot = new bool[gm.Map.Width, gm.Map.Height];
            for (int x = 0; x < gm.Map.Width; x++)
            for (int y = 0; y < gm.Map.Height; y++) fogSnapshot[x, y] = gm.FogSystem.fog[x, y] != FogSystem.FogUnknown;
        }

        /// <summary>맵 전체 보기를 끌 때: 켜기 전에 탐험한 칸만 남기고 나머지는 다시 어둠으로.</summary>
        internal void RestoreFogSnapshot()
        {
            if (gm.FogSystem.fog == null || fogSnapshot == null) return;
            for (int x = 0; x < gm.Map.Width; x++)
            for (int y = 0; y < gm.Map.Height; y++)
            {
                gm.FogSystem.fog[x, y] = fogSnapshot[x, y] ? FogSystem.FogExplored : FogSystem.FogUnknown;
                gm.FogSystem.fogApplied[x, y] = 255;
            }
            gm.FogSystem.visibleTiles.Clear();
            fogSnapshot = null;
            gm.FogSystem.minimapDirty = true;
            gm.FogSystem.fogDirty = true;
        }
    }
}
