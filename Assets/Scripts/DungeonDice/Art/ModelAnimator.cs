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
        /// <summary>재생 속도 배율 (UnitDef.AnimSpeed). 0.5 = 절반 속도.</summary>
        public float Speed = 1f;

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable cur, prev;
        float fadeT = 1f, rate;   // rate: 지금 동작만의 속도 (0 = Speed)
        bool curLoop, hold, grounded, back;   // back: 거꾸로 재생
        float acc;

        public bool Init(Animator animator, AnimClips clips)
        {
            if (animator == null || clips == null || clips.Idle == null) return false;
            Clips = clips;
            InitGrounding(animator);
            InitStepFeet(animator);
            InitBones(animator);
            spine = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Spine) : null;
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

        /// <summary>동작 세트를 바꾼다 (무기 전환). 대기 동작으로 돌아간다.</summary>
        public void SetClips(AnimClips clips)
        {
            if (clips == null || clips.Idle == null) return;
            var a = GetComponentInChildren<Animator>();
            if (clips.Idle.humanMotion != (a != null && a.isHuman)) return;   // 사람 동작은 휴머노이드 모델에만
            Clips = clips;
            PlayIdle();
        }

        /// <summary>앞 동작과 섞지 않고 지금 동작의 자세로 바로 넘어간다.</summary>
        public void Cut()
        {
            if (!graph.IsValid() || fadeT >= 1f) return;
            fadeT = 1f;
            ApplyWeights();
            graph.Evaluate(0f);
            Ground();
            ApplyRest(0f);
            ApplyLean();
            ApplyHold();
        }

        public void PlayIdle() => Play(idleClip != null ? idleClip : Clips?.Idle, true);

        AnimationClip idleClip;
        float holdAt = -1f;

        /// <summary>태세에 맞는 대기 동작: clip = 경계 · 방어 동작 (null = 기본 대기), pose = 앉아 쉬는 자세 (null = 서 있음), at = 막았다가 푸는 동작이면 멈춰 있을 지점 (0~1, 음수 = 반복 재생). 공격 · 이동 중이면 그 동작이 끝난 뒤 적용된다.</summary>
        public void SetStance(AnimationClip clip, RestPose pose, float at = -1f)
        {
            bool idling = curLoop && cur.IsValid() && cur.GetAnimationClip() == (idleClip != null ? idleClip : Clips?.Idle);
            idleClip = clip;
            holdAt = clip != null ? at : -1f;
            restPose = pose;
            if (idling) PlayIdle();
        }
        public void PlayMove() => Play(Clips?.Move != null ? Clips.Move : Clips?.Idle, true);

        /// <summary>한 번 재생하고 길이를 돌려준다. 끝나면 대기 동작으로 복귀 (holdLast면 마지막 프레임 고정).</summary>
        /// <param name="grounded">피격처럼 발이 땅에 있어야 하는 동작: 재생하는 동안에도 발을 바닥에 붙인다.</param>
        /// <param name="back">끝에서 처음으로 거꾸로 재생한다 (holdLast와 함께 쓰지 않는다).</param>
        public float PlayOnce(AnimationClip clip, bool holdLast = false, bool grounded = false, float rate = 0f, bool back = false)
        {
            if (clip == null || !graph.IsValid()) return 0f;
            Play(clip, false);
            hold = holdLast;
            this.grounded = grounded;
            this.rate = rate;
            this.back = back;
            if (back) { cur.SetTime(clip.length); cur.SetSpeed(-1); }
            return clip.length / Mathf.Max(0.05f, rate > 0f ? rate : Speed);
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
            hold = grounded = back = false;
            rate = 0f;
            if (Held) { cur.SetSpeed(0); cur.SetTime(clip.length * holdAt); }
            if (footUp != null) System.Array.Clear(footUp, 0, footUp.Length);
            fadeT = prev.IsValid() ? 0f : 1f;
            ApplyWeights();
            // 동작이 바뀌면 다음 스텝을 기다리지 않고 즉시 새 포즈를 보여준다
            acc = 0f;
            graph.Evaluate(0f);
            Ground();
            ApplyRest(0f);
            ApplyLean();
            ApplyHold();
        }

        bool Held => holdAt >= 0f && curLoop && cur.GetAnimationClip() == idleClip;

        // ── 앉아 쉬기 ─────────────────────────────────
        // 앉는 클립이 없어서 대기 동작 위에 뼈 방향을 덮어쓴다. 뼈 회전은 처음 세운 자세를 기준으로 계산하므로 대기 동작이 틀어져 있어도 똑같이 앉는다.
        const float RestBlend = 0.35f;
        static readonly HumanBodyBones[] RestBones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
            HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
        };
        Transform[] bones;         // RestBones 순서 (부모가 먼저), 없는 뼈는 null
        Quaternion[] bindRot;      // 처음 세운 자세의 회전 (유닛 기준)
        float bodyHeight;          // 바닥에서 머리뼈까지
        RestPose restPose, shownPose;
        float restW;

        void InitBones(Animator animator)
        {
            if (!animator.isHuman || feet == null) return;
            var inv = Quaternion.Inverse(BodyRot);
            bones = new Transform[RestBones.Length];
            bindRot = new Quaternion[RestBones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i] = animator.GetBoneTransform(RestBones[i]);
                if (bones[i] != null) bindRot[i] = inv * bones[i].rotation;
            }
            bodyHeight = bones[5].position.y - GroundY;   // 머리 · 엉덩이 · 팔다리는 휴머노이드 필수 뼈
        }

        Quaternion BodyRot => transform.parent != null ? transform.parent.rotation : Quaternion.identity;
        float GroundY => transform.parent != null ? transform.parent.position.y : 0f;

        void ApplyRest(float dt)
        {
            if (bones == null) return;
            bool want = restPose != null && curLoop && cur.GetAnimationClip() == (idleClip != null ? idleClip : Clips.Idle);
            if (want) shownPose = restPose;
            // 앉는 건 부드럽게, 맞거나 움직이면 바로 일어난다
            if (!want && restW > 0f) model.localPosition = baseLocal;
            restW = want ? Mathf.MoveTowards(restW, 1f, dt / RestBlend) : 0f;
            if (restW <= 0f || shownPose == null) return;
            var p = shownPose;
            float w = Mathf.SmoothStep(0f, 1f, restW), t = (float)cur.GetTime();
            float len = Mathf.Max(0.1f, cur.GetAnimationClip().length), breath = Mathf.Sin(t / len * Mathf.PI * 2f);
            var root = BodyRot;
            Bone(0, root * Quaternion.Euler(p.HipPitch, 0, 0), w);
            for (int i = 1; i <= 3; i++) Bone(i, root * Quaternion.Euler(Mathf.Lerp(p.HipPitch, p.ChestPitch, i / 3f) + 1.5f * breath, 0, 0), w);
            Bone(4, root * Quaternion.Euler(Mathf.Lerp(p.ChestPitch, p.HeadPitch, 0.5f), 0, 0), w);
            Bone(5, root * Quaternion.Euler(p.HeadPitch + 2f * breath, 0, 0), w);
            Limb(6, 7, 8, p.ThighL, p.ShinL, w);
            Limb(9, 10, 11, p.ThighR, p.ShinR, w);
            Foot(8, 7, p.FlatL, w);
            Foot(11, 10, p.FlatR, w);
            Bone(12, root * Quaternion.Euler(p.ChestPitch, 0, 0), w);
            Bone(16, root * Quaternion.Euler(p.ChestPitch, 0, 0), w);
            Limb(13, 14, 15, p.ArmL, p.ForeL, w);
            Limb(17, 18, 19, p.ArmR, p.ForeR, w);
            Hand(15, 14, p.WeaponL, w);
            Hand(19, 18, p.WeaponR, w);

            // 엉덩이 · 무릎 · 발 중 가장 낮은 곳이 바닥에 닿게
            float low = Mathf.Min(LowestFoot(feet) - footHeight,
                Mathf.Min(bones[0].position.y - bodyHeight * 0.1f, Mathf.Min(bones[7].position.y, bones[10].position.y) - bodyHeight * 0.045f));
            var pos = model.position;
            pos.y += (GroundY - low) * w;
            model.position = pos;
        }

        void Bone(int i, Quaternion turn, float w)
        {
            if (bones[i] != null) bones[i].rotation = Quaternion.Slerp(bones[i].rotation, turn * bindRot[i], w);
        }

        /// <summary>위 · 아래 두 뼈를 dir 방향으로 뻗는다 (유닛 기준).</summary>
        void Limb(int up, int lowBone, int end, Vector3 dirUp, Vector3 dirLow, float w)
        {
            AimBone(up, lowBone, dirUp, w);
            AimBone(lowBone, end, dirLow, w);
        }

        void AimBone(int i, int child, Vector3 dir, float w)
        {
            var from = bones[i].rotation;
            bones[i].rotation = BodyRot * bindRot[i];
            Aim(bones[i], bones[child], BodyRot * dir);
            bones[i].rotation = Quaternion.Slerp(from, bones[i].rotation, w);
        }

        void Foot(int foot, int shin, bool flat, float w) =>
            Bone(foot, flat ? BodyRot : bones[shin].rotation * Quaternion.Inverse(bindRot[shin]), w);

        /// <summary>손은 아래팔을 따라가고, 든 무기의 긴 축을 dir로 돌린다.</summary>
        void Hand(int hand, int fore, Vector3 dir, float w)
        {
            Bone(hand, bones[fore].rotation * Quaternion.Inverse(bindRot[fore]), w);
            if (dir == Vector3.zero || !WeaponAxis(bones[hand], out var axis)) return;
            bones[hand].rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(axis, BodyRot * dir), w) * bones[hand].rotation;
        }

        /// <summary>손에 든 물건 메시의 가장 긴 축 (손에서 무기 가운데 쪽, 월드 방향). 방패나 맨손이면 false.</summary>
        static bool WeaponAxis(Transform hand, out Vector3 axis)
        {
            axis = Vector3.zero;
            float best = 0f;
            foreach (var r in hand.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name.Contains("Shield") || r.name == "OutlineShell") continue;
                var s = r.localBounds.size;
                var t = r.transform;
                for (int k = 0; k < 3; k++)
                {
                    var a = Vector3.zero;
                    a[k] = s[k];
                    a = t.TransformVector(a);
                    if (a.sqrMagnitude <= best) continue;
                    best = a.sqrMagnitude;
                    axis = Vector3.Dot(a, r.bounds.center - hand.position) < 0f ? -a : a;
                }
            }
            return best > 0f;
        }

        // ── 휘청임 ────────────────────────────────────
        // 몸 전체를 기울이면 한쪽 발이 바닥에서 뜨므로 허리뼈부터 위만 기울인다.
        Transform spine;
        public bool CanLean => spine != null;
        public Quaternion Lean = Quaternion.identity;

        void ApplyLean()
        {
            if (spine == null || Lean == Quaternion.identity) return;
            var body = transform.parent != null ? transform.parent.rotation : Quaternion.identity;
            spine.rotation = body * Lean * Quaternion.Inverse(body) * spine.rotation;
        }

        // ── 횃불 들기 ─────────────────────────────────
        // 동작 포즈가 나올 때마다(8fps 스텝) 그 위에 왼팔만 덮어써서 횃불을 앞으로 든 자세를 만든다.
        // 왼손에 원래 들린 무기(방패 · 단검)는 그동안 숨긴다.
        Transform holdItem, upperArm, foreArm, hand;
        float holdGrip;
        readonly System.Collections.Generic.List<GameObject> hiddenLeft = new System.Collections.Generic.List<GameObject>();

        /// <summary>왼손에 물건을 든다 (null이면 내려놓음). grip = 물건 바닥에서 손잡이까지 거리. 휴머노이드가 아니면 false.</summary>
        public bool SetHold(Transform item, float grip)
        {
            var a = GetComponent<Animator>();
            if (item != null && (a == null || !a.isHuman)) return false;
            foreach (var g in hiddenLeft) if (g != null) g.SetActive(true);
            hiddenLeft.Clear();
            holdItem = item; holdGrip = grip;
            if (item == null) return true;
            upperArm = a.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            foreArm = a.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            hand = a.GetBoneTransform(HumanBodyBones.LeftHand);
            if (upperArm == null || foreArm == null || hand == null) { holdItem = null; return false; }
            foreach (var t in hand.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Weapon_") && t.gameObject.activeSelf) { t.gameObject.SetActive(false); hiddenLeft.Add(t.gameObject); }
            ApplyHold();
            return true;
        }

        void ApplyHold()
        {
            if (holdItem == null || upperArm == null) return;
            var a = GetComponent<Animator>();
            var r = a.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var right = r != null ? r.position - upperArm.position : transform.right;
            right.y = 0f;
            var fwd = Vector3.Cross(right.normalized, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
            fwd.Normalize();
            // 위팔은 아래로 · 살짝 앞으로, 아래팔은 앞으로 들어 손이 가슴 앞에 오게
            Aim(upperArm, foreArm, fwd * 0.45f + Vector3.down * 0.85f - right.normalized * 0.1f);
            Aim(foreArm, hand, fwd * 0.8f + Vector3.up * 0.55f);
            holdItem.rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(12f, 0f, 0f);   // 살짝 앞으로 기울여 든다
            holdItem.position = hand.position - holdItem.up * holdGrip;
        }

        static void Aim(Transform bone, Transform child, Vector3 dir)
        {
            var cur = child.position - bone.position;
            if (cur.sqrMagnitude < 1e-6f) return;
            bone.rotation = Quaternion.FromToRotation(cur, dir) * bone.rotation;
        }

        // ── 발 붙이기 ─────────────────────────────────
        // 휴머노이드 리타겟은 발을 바닥에 고정하지 않아 대기/걷기에서 발이 뜨거나 바닥을 뚫는다.
        // 반복 동작(대기 · 걷기) 동안 가장 낮은 발 뼈를 처음 세운 자세의 높이에 맞춰 모델 전체를 위아래로 옮긴다.
        // 한 번 재생하는 동작(공격 · 점프 · 사망)은 발이 뜨는 게 의도일 수 있어서 그동안은 보정값을 그대로 둔다.
        Transform[] feet;
        Transform model;
        Vector3 baseLocal;
        float footHeight;   // 바닥에서 가장 낮은 발 뼈까지 (월드 단위)

        void InitGrounding(Animator animator)
        {
            if (!animator.isHuman) return;   // 제네릭(glTF 몬스터)은 자기 클립이라 리타겟 오차가 없다
            var list = new System.Collections.Generic.List<Transform>();
            foreach (var b in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes })
            {
                var t = animator.GetBoneTransform(b);
                if (t != null) list.Add(t);
            }
            if (list.Count == 0) return;
            // 동작을 틀기 전 자세 = Art.Fit이 발바닥을 바닥에 맞춰 둔 자세
            float ground = transform.parent != null ? transform.parent.position.y : 0f;
            footHeight = LowestFoot(list) - ground;
            if (footHeight < 0f || footHeight > 0.5f) return;   // 자세가 이상하면 (누운 모델 등) 손대지 않음
            feet = list.ToArray();
            model = transform;
            baseLocal = model.localPosition;
        }

        static float LowestFoot(System.Collections.Generic.IEnumerable<Transform> ts)
        {
            float y = float.MaxValue;
            foreach (var t in ts) y = Mathf.Min(y, t.position.y);
            return y;
        }

        void Ground()
        {
            if (feet == null || !(curLoop || grounded) || fadeT < 1f) return;
            float ground = model.parent != null ? model.parent.position.y : 0f;
            float err = ground + footHeight - LowestFoot(feet);
            if (Mathf.Abs(err) < 0.002f) return;
            var p = model.position;
            p.y += err;
            model.position = p;
            // 너무 멀리 밀려나지 않게 (다른 코드가 모델을 옮겼을 때 대비)
            var d = model.localPosition - baseLocal;
            if (Mathf.Abs(d.y) > 0.5f) model.localPosition = baseLocal;
        }

        // ── 발소리 ────────────────────────────────────
        // 걷기 동작에서 발 뼈가 들렸다가 가장 낮은 발 높이로 내려온 스텝(8fps)에 Footstep을 낸다 → 화면의 발 디딤과 맞는다.
        // 발 뼈가 둘 이상 없는 모델(슬라임 등)은 걷기 한 바퀴가 돌 때마다 한 번.
        public event System.Action Footstep;
        Transform[] stepFeet;
        bool[] footUp;

        void InitStepFeet(Animator animator)
        {
            var list = new System.Collections.Generic.List<Transform>();
            if (animator.isHuman)
            {
                foreach (var b in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
                    if (animator.GetBoneTransform(b) is Transform t) list.Add(t);
            }
            else
                foreach (var t in animator.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name.ToLowerInvariant();
                    if (n.Contains("foot") && !n.Contains("toe") && !n.Contains("end") && !n.Contains("ik") && !n.Contains("target")) list.Add(t);
                }
            if (list.Count < 2) return;
            stepFeet = list.ToArray();
            footUp = new bool[stepFeet.Length];
        }

        void CheckFootsteps(bool wrapped)
        {
            if (Footstep == null || !curLoop || Clips == null || cur.GetAnimationClip() != Clips.Move || fadeT < 1f) return;
            if (stepFeet == null) { if (wrapped) Footstep(); return; }
            float low = LowestFoot(stepFeet);
            for (int i = 0; i < stepFeet.Length; i++)
            {
                float h = stepFeet[i].position.y - low;
                // 월드 단위 (유닛 키 ≈ 1.1). shortcut: 발을 거의 안 드는 걸음은 소리가 안 남, 그런 모델이 나오면 모델 키에 비례하게
                if (h > 0.035f) footUp[i] = true;
                else if (footUp[i] && h < 0.012f) { footUp[i] = false; Footstep(); }
            }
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
            if (Held) cur.SetTime(idleClip.length * Mathf.Clamp01(holdAt + 0.012f * Mathf.Sin(Time.time * 2.5f)));   // 멈춘 자세도 숨 쉬듯 조금 움직인다
            graph.Evaluate(dt * (rate > 0f ? rate : Speed));
            Ground();
            ApplyRest(dt);
            ApplyLean();
            ApplyHold();

            var clip = cur.GetAnimationClip();
            double len = clip != null ? clip.length : 0;
            double t = cur.GetTime();
            if (len <= 0) return;

            if (curLoop)
            {
                if (t >= len) cur.SetTime(t % len);
                CheckFootsteps(t >= len);
            }
            else if (back ? t <= 0 : t >= len)
            {
                if (hold)
                {
                    cur.SetTime(len - 0.001);
                    cur.SetSpeed(0);
                    graph.Evaluate(0f);
                    ApplyLean();
                    ApplyHold();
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
