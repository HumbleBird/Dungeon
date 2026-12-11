using System.Collections.Generic;
using RootMotion.FinalIK;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 거대 웜 모델(Sketchfab "Worm Monster", glTF) 리그.
    /// - 모델은 꼬리(Bone_01)에서 머리(Bone.019)까지 20개 뼈가 한 줄로 이어진 척추다.
    ///   원래 자세는 꼬리가 바닥에 누워 있고 앞쪽 절반이 위로 선 모양이라, 꼬리가 진행 반대쪽을 향하도록 눕혀서 세운다.
    /// - 모델 자체 클립(RUN = 꿈틀거림, ATTACK = 입 벌림)을 ModelAnimator로 8fps 재생하고,
    ///   그 위에 Final IK의 CCD 솔버로 척추 전체를 굽혀 머리를 Goal로 보낸다 (땅을 뚫고 솟구치며 몸을 비트는 동작).
    /// - IK 컴포넌트 대신 솔버를 직접 들고 LateUpdate에서 돌린다: 애니메이션이 8fps로 끊겨 갱신되므로
    ///   컴포넌트의 fixTransforms(매 프레임 기본 자세로 되돌림)를 쓰면 사이 프레임에 몸이 펴져 버린다.
    /// </summary>
    public class WormRig : MonoBehaviour
    {
        /// <summary>머리가 향할 월드 위치.</summary>
        public Vector3 Goal;
        /// <summary>IK 세기 (0 = 원래 애니메이션 그대로).</summary>
        public float Weight = 1f;

        public Transform Head { get; private set; }
        /// <summary>꼬리 → 머리 뼈 길이의 합 (월드).</summary>
        public float Length { get; private set; }
        public ModelAnimator Anim { get; private set; }

        IKSolverCCD solver;
        Transform model;

        /// <summary>parent 아래에 웜을 만든다. diameter = 몸 굵기(월드). 모델이 없으면 null.</summary>
        public static WormRig Spawn(Transform parent, float diameter)
        {
            var prefab = Art.Get<GameObject>("m_worm");
            if (prefab == null) return null;
            var pivot = new GameObject("WormRig").transform;
            pivot.SetParent(parent, false);
            var go = Instantiate(prefab, pivot, false);
            go.name = "Model";
            Art.Prepare(go);
            // 몸 굵기: 원래 자세의 좌우 폭(x)이 몸통 지름
            go.transform.localScale = Vector3.one;
            float width = Art.TryBounds(go, out var b) ? Mathf.Max(0.01f, b.size.x) : 1f;
            go.transform.localScale = Vector3.one * (diameter / width);
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            var rig = pivot.gameObject.AddComponent<WormRig>();
            if (!rig.Setup(go.transform)) { Destroy(pivot.gameObject); return null; }
            return rig;
        }

        bool Setup(Transform m)
        {
            model = m;
            var chain = FindSpine(m);
            if (chain.Count < 3) { Debug.LogWarning("[DungeonDice] 웜 모델에서 척추 뼈를 찾지 못했습니다."); return false; }
            Head = chain[chain.Count - 1];
            Length = 0f;
            for (int i = 1; i < chain.Count; i++) Length += Vector3.Distance(chain[i - 1].position, chain[i].position);

            // 애니메이션 (glTF 전용 제네릭 클립)
            var clips = Art.Clips("a_worm");
            var animator = m.GetComponentInChildren<Animator>();
            if (animator == null && clips != null) animator = m.gameObject.AddComponent<Animator>();
            if (animator != null && clips != null)
            {
                Anim = m.gameObject.AddComponent<ModelAnimator>();
                if (!Anim.Init(animator, clips)) { Destroy(Anim); Anim = null; }
            }

            solver = new IKSolverCCD { maxIterations = 6, tolerance = 0.01f, useRotationLimits = false };
            solver.SetChain(chain.ToArray(), m);
            // 꼬리 쪽은 덜 굽고 머리 쪽이 더 많이 굽게 (뱀처럼 자연스러운 곡선)
            for (int i = 0; i < solver.bones.Length; i++)
                solver.bones[i].weight = Mathf.Lerp(0.35f, 1f, i / (float)(solver.bones.Length - 1));
            Goal = Head.position;
            return true;
        }

        /// <summary>꼬리 뼈(부모가 뼈가 아닌 "Bone…")부터 "_end"가 아닌 "Bone…" 자식을 따라 머리까지.</summary>
        static List<Transform> FindSpine(Transform m)
        {
            var list = new List<Transform>();
            Transform start = null;
            foreach (var t in m.GetComponentsInChildren<Transform>(true))
                if (IsSpine(t) && (t.parent == null || !IsSpine(t.parent))) { start = t; break; }
            for (var cur = start; cur != null;)
            {
                list.Add(cur);
                Transform next = null;
                foreach (Transform c in cur)
                    if (IsSpine(c)) { next = c; break; }
                cur = next;
            }
            return list;
        }

        static bool IsSpine(Transform t) => t.name.StartsWith("Bone") && !t.name.Contains("_end");

        /// <summary>진행 방향(dir = 위/아래)으로 세운다: 꼬리가 반대쪽, 머리 쪽이 dir.</summary>
        public void Orient(Vector3 dir) => transform.rotation = Quaternion.FromToRotation(Vector3.back, -dir);

        void LateUpdate()
        {
            if (solver == null || model == null) return;
            solver.IKPosition = Goal;
            solver.IKPositionWeight = Weight;
            solver.Update();
        }
    }
}
