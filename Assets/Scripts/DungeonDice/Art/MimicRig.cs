using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 미믹: 기존 보물상자 모델의 뚜껑 뼈(Bone_00)를 코드로 열어 턱처럼 움직이고, 상자 가장자리에 이빨 · 혀를 붙인다.
    /// 뚜껑 이빨은 뼈와 같은 각도로 도는 피벗에 달린다. 열림 방향 부호는 시작할 때 Bone_end_01 끝이 올라가는 쪽으로 잰다.
    /// 상자 앞면이 +Z라고 가정한다 (모델이 반대면 Front를 바꿀 것).
    /// </summary>
    public class MimicRig : MonoBehaviour
    {
        Transform bone, pivot, tongue;
        Quaternion boneRest;
        float sign = 1f, chompAt = -10f, phase;

        public static MimicRig Attach(GameObject model, Transform body)
        {
            Transform bone = null, tip = null;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Bone_00") bone = t;
                else if (t.name == "Bone_end_01") tip = t;
            }
            if (bone == null || tip == null) return null;
            var r = body.gameObject.AddComponent<MimicRig>();
            r.Build(bone, tip, body);
            return r;
        }

        void Build(Transform b, Transform tip, Transform body)
        {
            bone = b; boneRest = b.localRotation; phase = Random.value * 6f;
            // 어느 쪽으로 돌려야 뚜껑 끝이 올라가나
            float y0 = tip.position.y;
            bone.localRotation = boneRest * Quaternion.Euler(30f, 0, 0);
            sign = tip.position.y > y0 ? 1f : -1f;
            bone.localRotation = boneRest;

            var white = new Color(0.93f, 0.9f, 0.78f);
            var pivotPos = body.InverseTransformPoint(bone.position);
            var tipPos = body.InverseTransformPoint(tip.position);
            pivot = new GameObject("MimicLid").transform;
            pivot.SetParent(body, false);
            pivot.localPosition = pivotPos;
            Vector3 rim = tipPos - pivotPos;   // 닫혔을 때 뚜껑 끝(앞 가장자리)
            float lidLen = Mathf.Max(0.3f, new Vector2(rim.y, rim.z).magnitude);
            float front = 0.38f, rimY = 0.31f, w = 0.34f;
            for (int i = 0; i < 6; i++)
            {
                float x = Mathf.Lerp(-w, w, i / 5f);
                // 아래턱(상자) 이빨: 위로 / 윗턱(뚜껑) 이빨: 아래로
                Tooth(body, new Vector3(x, rimY + 0.04f, front), 1, white);
                Tooth(pivot, new Vector3(x, 0.01f, lidLen * (rim.z >= 0 ? 1f : -1f)), -1, white);
            }
            for (int i = 0; i < 2; i++)
            {
                float z = Mathf.Lerp(-0.1f, 0.2f, i);
                Tooth(body, new Vector3(-0.38f, rimY + 0.04f, z), 1, white);
                Tooth(body, new Vector3(0.38f, rimY + 0.04f, z), 1, white);
            }
            tongue = Gfx.Prim(PrimitiveType.Cube, body, new Vector3(0, rimY, front + 0.12f), new Vector3(0.2f, 0.04f, 0.4f),
                new Color(0.85f, 0.25f, 0.35f), false, 0f, "Tongue").transform;
            // 안쪽 살
            Gfx.Prim(PrimitiveType.Cube, body, new Vector3(0, rimY - 0.02f, 0f), new Vector3(0.7f, 0.03f, 0.72f),
                new Color(0.55f, 0.1f, 0.15f), false, 0f, "Maw");
        }

        static void Tooth(Transform parent, Vector3 pos, int up, Color c)
        {
            var t = Gfx.Prim(PrimitiveType.Cube, parent, pos + Vector3.up * 0.04f * up, new Vector3(0.07f, 0.11f, 0.07f), c, false, 0f, "Tooth").transform;
            t.localRotation = Quaternion.Euler(0, 45f, 0);
        }

        public void Chomp() => chompAt = Time.time;

        void LateUpdate()
        {
            float t = Time.time;
            float open = 34f + 6f * Mathf.Sin(t * 2.2f + phase);   // 입을 벌리고 벼르는 중
            float c = t - chompAt;
            if (c < 0.3f) open = Mathf.Lerp(open, c < 0.12f ? 4f : 52f, c < 0.12f ? c / 0.12f : (c - 0.12f) / 0.18f);   // 콱 물기
            if (bone != null) bone.localRotation = boneRest * Quaternion.Euler(sign * open, 0, 0);
            if (pivot != null) pivot.localRotation = Quaternion.Euler(-open, 0, 0);
            if (tongue != null)
            {
                float lick = Mathf.Sin(t * 5f + phase);
                tongue.localRotation = Quaternion.Euler(18f + 14f * lick, 6f * Mathf.Sin(t * 3f), 0);
                tongue.localScale = new Vector3(0.2f, 0.04f, 0.4f + 0.06f * lick);
            }
        }
    }
}
