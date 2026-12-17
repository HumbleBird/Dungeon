using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DungeonDice
{
    /// <summary>
    /// 타격감: 히트스톱(시간 정지), 카메라 흔들림/줌 펀치, URP 포스트 프로세싱 펄스
    /// (색수차, 렌즈 왜곡, 비네트, 노출 플래시, 블러).
    /// 펄스 값은 실제 시간(unscaled)으로 줄어들어 히트스톱 중에도 화면 효과가 유지된다.
    /// </summary>
    public class FeelSystem
    {
        readonly GameManager gm;
        public FeelSystem(GameManager gm) { this.gm = gm; }

        /// <summary>포스트 프로세싱 타격 효과 사용 여부 (문제가 있으면 false로).</summary>
        public static bool UsePostFx = true;
        /// <summary>치명타 순간의 전체 화면 블러 사용 여부.</summary>
        public static bool UseHitBlur = true;

        /// <summary>화면 흔들림 사용 여부 (설정).</summary>
        public static bool ScreenShake = true;
        /// <summary>턴 시작마다 자동 저장 (설정).</summary>
        public static bool AutoSave = true;

        internal const float HitStopScale = 0.04f;

        /// <summary>메뉴가 열려 있으면 게임 시간을 멈춘다.</summary>
        public bool Paused => gm.ui != null && gm.ui.MenuOpen;

        // ── 설정 (PlayerPrefs) ────────────────────────────
        /// <summary>설정 읽기 (타이틀 화면에서도 사용).</summary>
        public static void LoadSettingsPrefs()
        {
            UsePostFx = PlayerPrefs.GetInt("dd.postfx", 1) == 1;
            UseHitBlur = PlayerPrefs.GetInt("dd.hitblur", 1) == 1;
            ScreenShake = PlayerPrefs.GetInt("dd.shake", 1) == 1;
            AutoSave = PlayerPrefs.GetInt("dd.autosave", 1) == 1;
            CommandSystem.RepeatLastAttack = PlayerPrefs.GetInt("dd.repeatAtk", 1) == 1;
            CommandSystem.RepeatFallbackBasic = PlayerPrefs.GetInt("dd.repeatFallback", 0) == 1;
            ActionSystem.ConfirmLeftoverAp = PlayerPrefs.GetInt("dd.confirmAp", 1) == 1;
            EventTuning.Load();
        }

        /// <summary>설정 저장 (타이틀 화면에서도 사용).</summary>
        public static void SaveSettingsPrefs()
        {
            PlayerPrefs.SetInt("dd.postfx", UsePostFx ? 1 : 0);
            PlayerPrefs.SetInt("dd.hitblur", UseHitBlur ? 1 : 0);
            PlayerPrefs.SetInt("dd.shake", ScreenShake ? 1 : 0);
            PlayerPrefs.SetInt("dd.autosave", AutoSave ? 1 : 0);
            PlayerPrefs.SetInt("dd.repeatAtk", CommandSystem.RepeatLastAttack ? 1 : 0);
            PlayerPrefs.SetInt("dd.repeatFallback", CommandSystem.RepeatFallbackBasic ? 1 : 0);
            PlayerPrefs.SetInt("dd.confirmAp", ActionSystem.ConfirmLeftoverAp ? 1 : 0);
            PlayerPrefs.Save();
        }

        internal void LoadSettings()
        {
            LoadSettingsPrefs();
            ApplyPostFxSetting();
        }

        public void SaveSettings()
        {
            SaveSettingsPrefs();
            ApplyPostFxSetting();
        }

        /// <summary>포스트 프로세싱 설정을 즉시 반영 (켜면 볼륨을 만들고, 끄면 비활성화).</summary>
        internal void ApplyPostFxSetting()
        {
            if (UsePostFx && feelVolume == null && gm.Cam != null) SetupFeel();
            if (feelVolume != null) feelVolume.enabled = UsePostFx;
            if (fxBlur != null) fxBlur.active = UseHitBlur;
        }

        internal Volume feelVolume;
        internal ChromaticAberration fxChroma;
        internal LensDistortion fxLens;
        internal Vignette fxVignette;
        internal ColorAdjustments fxColor;
        internal DepthOfField fxBlur;
        internal MotionBlur fxMotion;

        internal float pChroma, pLens, pVignette, pFlash, pBlur, pZoom;
        internal Color vignetteColor = Color.black;
        internal float hitStopUntil;

        internal void SetupFeel()
        {
            if (!UsePostFx) return;
            var data = gm.Cam.GetUniversalAdditionalCameraData();
            if (data != null) data.renderPostProcessing = true;

            var go = new GameObject("HitFeelVolume");
            go.transform.SetParent(gm.transform, false);
            feelVolume = go.AddComponent<Volume>();
            feelVolume.isGlobal = true;
            feelVolume.priority = 100;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            feelVolume.sharedProfile = profile;

            fxChroma = profile.Add<ChromaticAberration>(true);
            fxChroma.intensity.Override(0f);
            fxLens = profile.Add<LensDistortion>(true);
            fxLens.intensity.Override(0f);
            fxLens.scale.Override(1f);
            fxVignette = profile.Add<Vignette>(true);
            fxVignette.intensity.Override(0.22f);       // 기본: 은은한 비네트 (어두운 던전 분위기)
            fxVignette.smoothness.Override(0.45f);
            fxVignette.color.Override(Color.black);
            fxColor = profile.Add<ColorAdjustments>(true);
            fxColor.postExposure.Override(0f);
            fxColor.saturation.Override(0f);
            fxMotion = profile.Add<MotionBlur>(true);
            fxMotion.intensity.Override(0f);
            fxMotion.quality.Override(MotionBlurQuality.Low);
            {
                fxBlur = profile.Add<DepthOfField>(true);
                fxBlur.active = UseHitBlur;
                fxBlur.mode.Override(DepthOfFieldMode.Off);
                fxBlur.gaussianStart.Override(0f);
                fxBlur.gaussianEnd.Override(1f);
                fxBlur.gaussianMaxRadius.Override(0f);
                fxBlur.highQualitySampling.Override(false);
            }
        }

        internal void ResetFeel()
        {
            pChroma = pLens = pVignette = pFlash = pBlur = pZoom = 0f;
            hitStopUntil = 0f;
            Time.timeScale = 1f;
        }

        /// <summary>매 프레임: 히트스톱 해제 판정, 펄스 감쇠, 볼륨 값 반영.</summary>
        internal void UpdateFeel()
        {
            float now = Time.unscaledTime;
            Time.timeScale = Paused ? 0f : (now < hitStopUntil ? HitStopScale : 1f) * gm.TacticsSystem.EffectiveSpeed;   // 배속 (F2) / 자동 넘기기 중 적의 턴

            float dt = Time.unscaledDeltaTime;
            pChroma = Mathf.MoveTowards(pChroma, 0f, dt * 3.5f);
            pLens = Mathf.MoveTowards(pLens, 0f, dt * 2.5f);
            pVignette = Mathf.MoveTowards(pVignette, 0f, dt * 1.6f);
            pFlash = Mathf.MoveTowards(pFlash, 0f, dt * 5f);
            pBlur = Mathf.MoveTowards(pBlur, 0f, dt * 6f);
            pZoom = Mathf.MoveTowards(pZoom, 0f, dt * 0.6f);

            if (feelVolume == null) return;
            fxChroma.intensity.value = Mathf.Clamp01(pChroma);
            fxLens.intensity.value = -Mathf.Clamp01(pLens) * 0.35f;
            fxVignette.intensity.value = 0.22f + Mathf.Clamp01(pVignette) * 0.28f;
            fxVignette.color.value = Color.Lerp(Color.black, vignetteColor, Mathf.Clamp01(pVignette * 1.5f));
            fxColor.postExposure.value = pFlash * 1.1f;
            fxColor.saturation.value = -pFlash * 30f;
            fxMotion.intensity.value = Mathf.Clamp01(gm.BoardBuilder.shake * 2f) * 0.6f;
            if (fxBlur != null)
            {
                bool on = pBlur > 0.02f;
                fxBlur.mode.value = on ? DepthOfFieldMode.Gaussian : DepthOfFieldMode.Off;
                fxBlur.gaussianMaxRadius.value = Mathf.Clamp01(pBlur) * 1.2f;
            }
        }

        internal void HitStop(float seconds) => hitStopUntil = Mathf.Max(hitStopUntil, Time.unscaledTime + seconds);

        /// <summary>피격 타격감. 치명타/마무리 일격은 더 강하게, 아군이 맞으면 붉은 비네트.</summary>
        internal void FeelHit(Unit target, int dmg, bool crit, bool killed)
        {
            if (target == null || target.Hidden) return;
            float weight = Mathf.Clamp01(dmg / 6f);
            if (crit)
            {
                HitStop(0.13f);
                gm.BoardBuilder.Shake(0.38f);
                pChroma = Mathf.Max(pChroma, 1f);
                pLens = Mathf.Max(pLens, 0.8f);
                pFlash = Mathf.Max(pFlash, 0.6f);
                pBlur = Mathf.Max(pBlur, 1f);
                pZoom = Mathf.Max(pZoom, 0.07f);
            }
            else
            {
                HitStop(0.035f + 0.035f * weight);
                gm.BoardBuilder.Shake(0.1f + 0.12f * weight);
                pChroma = Mathf.Max(pChroma, 0.25f + 0.3f * weight);
            }
            if (killed)
            {
                HitStop(0.1f);
                pChroma = Mathf.Max(pChroma, 0.7f);
                pZoom = Mathf.Max(pZoom, 0.04f);
            }
            if (target.IsPlayer)
            {
                vignetteColor = new Color(0.55f, 0f, 0f);
                pVignette = Mathf.Max(pVignette, target.Def.IsPortal ? 1f : 0.45f + 0.4f * weight);
            }
        }

        internal void FeelDodge()
        {
            HitStop(0.03f);
            pChroma = Mathf.Max(pChroma, 0.2f);
        }

        internal void FeelStun()
        {
            HitStop(0.06f);
            pChroma = Mathf.Max(pChroma, 0.5f);
            pBlur = Mathf.Max(pBlur, 0.5f);
            vignetteColor = new Color(0.2f, 0.3f, 0.7f);
            pVignette = Mathf.Max(pVignette, 0.4f);
        }

        internal void FeelBreak()
        {
            HitStop(0.08f);
            gm.BoardBuilder.Shake(0.3f);
            pChroma = Mathf.Max(pChroma, 0.5f);
            pLens = Mathf.Max(pLens, 0.4f);
        }
    }
}
