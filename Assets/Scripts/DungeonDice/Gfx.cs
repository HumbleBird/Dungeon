using UnityEngine;

namespace DungeonDice
{
    /// <summary>프리미티브/머티리얼 생성 도우미.</summary>
    public static class Gfx
    {
        static Shader litShader;

        public static Material Mat(Color color, float emission = 0f)
        {
            if (litShader == null)
            {
                litShader = Shader.Find("Universal Render Pipeline/Lit");
                if (litShader == null) litShader = Shader.Find("Standard");
            }

            var m = new Material(litShader) { color = color };
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * emission);
            }
            return m;
        }

        public static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale,
            Color color, bool collider = true, float emission = 0f, string name = null)
        {
            var go = GameObject.CreatePrimitive(type);
            if (name != null) go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            if (!collider) Object.Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = Mat(color, emission);
            return go;
        }

        static readonly System.Collections.Generic.Dictionary<(Color, float), Material> shared =
            new System.Collections.Generic.Dictionary<(Color, float), Material>();

        /// <summary>같은 색/발광끼리 공유하는 머티리얼 (자주 생성되는 연출 조각용).</summary>
        public static Material SharedMat(Color color, float emission = 0f)
        {
            if (!shared.TryGetValue((color, emission), out var m) || m == null)
                shared[(color, emission)] = m = Mat(color, emission);
            return m;
        }

        /// <summary>공유 머티리얼을 쓰는 콜라이더/그림자 없는 프리미티브.</summary>
        public static GameObject PrimShared(PrimitiveType type, Transform parent, Material mat, string name = null)
        {
            var go = GameObject.CreatePrimitive(type);
            if (name != null) go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        static Shader transparentShader;

        /// <summary>반투명 무광 머티리얼 (타일 하이라이트용).</summary>
        public static Material TransparentMat(Color color)
        {
            if (transparentShader == null)
            {
                transparentShader = Shader.Find("Sprites/Default");
                if (transparentShader == null) transparentShader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            var m = new Material(transparentShader) { color = color, renderQueue = 3000 };
            return m;
        }

        public static Light PointLight(Transform parent, Vector3 localPos, Color color, float range, float intensity)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            return l;
        }
    }
}
