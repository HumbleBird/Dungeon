using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace DungeonDice
{
    /// <summary>
    /// Animator Controller 없이 Playables로 클립을 재생한다 (크로스페이드, 루프, 마지막 프레임 고정).
    /// 휴머노이드 클립은 아바타가 있는 어떤 모델에도 리타겟팅된다.
    /// 픽셀아트 느낌을 위해 Fps(기본 8)로 끊어서 갱신한다.
    /// </summary>
    public class ModelAnimator : MonoBehaviour
    {
        /// <summary>모든 캐릭터 애니메이션의 갱신 프레임레이트.</summary>
        public static float Fps = 8f;
        const float Fade = 0.12f;

        public AnimClips Clips { get; private set; }

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable cur, prev;
        float fadeT = 1f;
        bool curLoop, hold;
        float acc;

        public bool Init(Animator animator, AnimClips clips)
        {
            if (animator == null || clips == null || clips.Idle == null) return false;
            Clips = clips;
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = true;           // RootMotionSink가 루트 모션을 버려 제자리 재생
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (animator.GetComponent<RootMotionSink>() == null) animator.gameObject.AddComponent<RootMotionSink>();

            graph = PlayableGraph.Create("DungeonDice." + name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Anim", animator);
            mixer = AnimationMixerPlayable.Create(graph, 2);
            output.SetSourcePlayable(mixer);
            graph.Play();
            PlayIdle();
            return true;
        }

        public void PlayIdle() => Play(Clips?.Idle, true);
        public void PlayMove() => Play(Clips?.Move != null ? Clips.Move : Clips?.Idle, true);

        /// <summary>한 번 재생하고 길이를 돌려준다. 끝나면 대기 동작으로 복귀 (holdLast면 마지막 프레임 고정).</summary>
        public float PlayOnce(AnimationClip clip, bool holdLast = false)
        {
            if (clip == null || !graph.IsValid()) return 0f;
            Play(clip, false);
            hold = holdLast;
            return clip.length;
        }

        void Play(AnimationClip clip, bool loop)
        {
            if (clip == null || !graph.IsValid()) return;
            if (loop && curLoop && cur.IsValid() && cur.GetAnimationClip() == clip) return;

            if (prev.IsValid())
            {
                mixer.DisconnectInput(0);
                prev.Destroy();
            }
            if (cur.IsValid())
            {
                mixer.DisconnectInput(1);
                mixer.ConnectInput(0, cur, 0);
            }
            prev = cur;
            cur = AnimationClipPlayable.Create(graph, clip);
            mixer.ConnectInput(1, cur, 0);
            curLoop = loop;
            hold = false;
            fadeT = prev.IsValid() ? 0f : 1f;
            ApplyWeights();
            // 동작이 바뀌면 다음 스텝을 기다리지 않고 즉시 새 포즈를 보여준다
            acc = 0f;
            graph.Evaluate(0f);
        }

        void ApplyWeights()
        {
            mixer.SetInputWeight(0, prev.IsValid() ? 1f - fadeT : 0f);
            mixer.SetInputWeight(1, fadeT);
        }

        void Update()
        {
            if (!graph.IsValid() || !cur.IsValid()) return;
            float step = 1f / Mathf.Max(1f, Fps);
            acc += Time.deltaTime;
            if (acc < step) return;
            float dt = Mathf.Floor(acc / step) * step;
            acc -= dt;

            if (fadeT < 1f)
            {
                fadeT = Mathf.Min(1f, fadeT + dt / Fade);
                ApplyWeights();
            }
            graph.Evaluate(dt);

            var clip = cur.GetAnimationClip();
            double len = clip != null ? clip.length : 0;
            double t = cur.GetTime();
            if (len <= 0) return;

            if (curLoop)
            {
                if (t >= len) cur.SetTime(t % len);
            }
            else if (t >= len)
            {
                if (hold)
                {
                    cur.SetTime(len - 0.001);
                    cur.SetSpeed(0);
                    graph.Evaluate(0f);
                }
                else PlayIdle();
            }
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
