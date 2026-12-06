using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    public class AnimClips
    {
        public AnimationClip Idle, Move, Attack, Special, Cast, Hit, Death;
        public AnimationClip Dodge, CritHit;     // 회피, 치명타 피격/기절 (없으면 null)

        public AnimationClip For(AnimKind k) =>
            k == AnimKind.Special ? (Special ? Special : Attack) :
            k == AnimKind.Cast ? (Cast ? Cast : Attack) : Attack;
    }

    public class KitPiece
    {
        public Mesh Mesh;
        public Material[] Materials;
    }

    /// <summary>
    /// 에셋 접근 API. ArtRegistry가 없거나 에셋이 빠졌으면 null을 돌려주고, 호출부는 기본 도형으로 대체한다.
    /// </summary>
    public static class Art
    {
        static ArtRegistry registry;
        static bool loaded;
        static readonly Dictionary<Material, Material> converted = new Dictionary<Material, Material>();
        static readonly Dictionary<string, AnimClips> clipSets = new Dictionary<string, AnimClips>();
        static Dictionary<string, List<KitPiece>> kit;
        static Shader litShader;

        public static ArtRegistry Registry
        {
            get
            {
                if (!loaded)
                {
                    loaded = true;
                    registry = Resources.Load<ArtRegistry>("DungeonDice/ArtRegistry");
                    if (registry == null)
                        Debug.LogWarning("[DungeonDice] ArtRegistry가 없습니다. 기본 도형으로 표시합니다. (메뉴: DungeonDice > Rebuild Art Registry)");
                }
                return registry;
            }
        }

        public static T Get<T>(string key) where T : Object => Registry != null ? Registry.Get(key) as T : null;

        // ── 모델 ──────────────────────────────────────────
        /// <summary>모델을 생성해 parent 아래 높이/폭에 맞춰 배치한다. 실패하면 null.</summary>
        public static GameObject SpawnModel(string key, Transform parent, float height, float footprint, Color tint)
        {
            GameObject go = null;
            if (key != null && key.StartsWith("kit:"))
            {
                var piece = KitRandom(key.Substring(4), Random.Range(0, 1000));
                if (piece != null) go = BuildKitPiece(piece, parent);
            }
            else
            {
                var prefab = Get<GameObject>(key);
                if (prefab == null) return null;
                go = Object.Instantiate(prefab, parent, false);
            }
            if (go == null) return null;

            go.name = "Model";
            Prepare(go);
            Fit(go, height, footprint);
            if (tint != Color.white) Tint(go, tint);
            return go;
        }

        /// <summary>외부 스크립트/물리/콜라이더 제거, 머티리얼 URP 변환.</summary>
        public static void Prepare(GameObject go)
        {
            StripScripts(go);
            foreach (var j in go.GetComponentsInChildren<Joint>(true)) Object.DestroyImmediate(j);
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            FixMaterials(go);
        }

        /// <summary>
        /// 에셋에 붙어 온 데모/외부 MonoBehaviour를 제거한다 (게임 로직과 충돌하거나 예외를 던지는 경우가 있음).
        /// Start() 전에 지우므로 실행되지 않는다. RequireComponent 의존 때문에 여러 번 시도.
        /// </summary>
        public static void StripScripts(GameObject go)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                var list = go.GetComponentsInChildren<MonoBehaviour>(true);
                if (list.Length == 0) return;
                foreach (var mb in list)
                    if (mb != null) Object.DestroyImmediate(mb);
            }
        }

        public static bool TryBounds(GameObject go, out Bounds b)
        {
            b = default;
            bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            return any;
        }

        /// <summary>균일 스케일로 height/footprint 안에 맞추고, 바닥을 parent 위치에 맞춘다.</summary>
        public static void Fit(GameObject go, float height, float footprint)
        {
            var t = go.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
            if (!TryBounds(go, out var b)) return;

            float sy = height > 0 ? height / Mathf.Max(0.0001f, b.size.y) : float.MaxValue;
            float sxz = footprint > 0 ? footprint / Mathf.Max(0.0001f, Mathf.Max(b.size.x, b.size.z)) : float.MaxValue;
            float s = Mathf.Min(sy, sxz);
            if (s == float.MaxValue || float.IsNaN(s) || s <= 0) s = 1f;
            t.localScale = Vector3.one * s;

            TryBounds(go, out b);
            var anchor = t.parent != null ? t.parent.position : Vector3.zero;
            t.position += new Vector3(anchor.x - b.center.x, anchor.y - b.min.y, anchor.z - b.center.z);
        }

        public static void Tint(GameObject go, Color tint)
        {
            var mpb = new MaterialPropertyBlock();
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    var baseCol = mats[i].HasProperty("_BaseColor") ? mats[i].GetColor("_BaseColor") : Color.white;
                    r.GetPropertyBlock(mpb, i);
                    mpb.SetColor("_BaseColor", baseCol * tint);
                    r.SetPropertyBlock(mpb, i);
                }
            }
        }

        // ── 머티리얼 변환 ─────────────────────────────────
        static Shader Lit
        {
            get
            {
                if (litShader == null) litShader = Shader.Find("Universal Render Pipeline/Lit");
                return litShader;
            }
        }

        static bool NeedsFix(Material m)
        {
            if (m == null || m.shader == null) return false;
            var n = m.shader.name;
            // ProPixelizer 셰이더는 이제 프로젝트에서 동작하므로 그대로 쓴다 (지원 안 되면 아래 isSupported로 변환)
            return n == "Standard" || n == "Standard (Specular setup)" ||
                   n.StartsWith("Legacy Shaders/") || n == "Hidden/InternalErrorShader" || !m.shader.isSupported;
        }

        public static void FixMaterials(GameObject go)
        {
            if (Lit == null) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!NeedsFix(mats[i])) continue;
                    mats[i] = Convert(mats[i]);
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        static Material Convert(Material src)
        {
            if (converted.TryGetValue(src, out var done)) return done;
            var m = new Material(Lit) { name = src.name + " (URP)" };

            Texture tex = FirstTexture(src, "_Albedo", "_BaseMap", "_MainTex");
            if (tex != null) m.SetTexture("_BaseMap", tex);
            Color col = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") :
                        src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white;
            col.a = 1f;
            m.SetColor("_BaseColor", col);

            Texture nrm = FirstTexture(src, "_NormalMap", "_BumpMap");
            if (nrm != null)
            {
                m.SetTexture("_BumpMap", nrm);
                m.EnableKeyword("_NORMALMAP");
            }

            Texture emi = FirstTexture(src, "_Emission", "_EmissionMap");
            if (src.HasProperty("_EmissionColor"))
            {
                var ec = src.GetColor("_EmissionColor");
                if (ec.maxColorComponent > 0.01f && emi != null)
                {
                    m.SetTexture("_EmissionMap", emi);
                    m.SetColor("_EmissionColor", ec);
                    m.EnableKeyword("_EMISSION");
                }
            }

            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
            converted[src] = m;
            return m;
        }

        static Texture FirstTexture(Material m, params string[] names)
        {
            foreach (var n in names)
                if (m.HasProperty(n))
                {
                    var t = m.GetTexture(n);
                    if (t != null) return t;
                }
            return null;
        }

        // ── 던전 키트 (모듈형 메시) ───────────────────────
        static void LoadKit()
        {
            if (kit != null) return;
            kit = new Dictionary<string, List<KitPiece>>();
            var prefab = Get<GameObject>("kit");
            if (prefab == null) return;
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null || mr == null) continue;
                string prefix = mf.gameObject.name.Split('_')[0];
                if (!kit.TryGetValue(prefix, out var list)) kit[prefix] = list = new List<KitPiece>();
                list.Add(new KitPiece { Mesh = mf.sharedMesh, Materials = mr.sharedMaterials });
            }
        }

        public static KitPiece KitRandom(string prefix, int seed)
        {
            LoadKit();
            if (!kit.TryGetValue(prefix, out var list) || list.Count == 0) return null;
            return list[Mathf.Abs(seed) % list.Count];
        }

        public static bool HasKit(string prefix)
        {
            LoadKit();
            return kit.ContainsKey(prefix);
        }

        public static GameObject BuildKitPiece(KitPiece piece, Transform parent)
        {
            var go = new GameObject("Kit");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = piece.Mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = piece.Materials;
            FixMaterials(go);
            return go;
        }

        /// <summary>키트 메시를 비균일 스케일로 지정 크기(월드)에 맞춘다. 바닥 = bottomY.</summary>
        public static void FitBox(GameObject go, Vector3 size, Vector3 center, float bottomY, float yaw)
        {
            var mf = go.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;
            var mb = mf.sharedMesh.bounds;
            var t = go.transform;
            t.rotation = Quaternion.Euler(0, yaw, 0);
            // yaw가 90/270이면 메시의 x/z 축이 월드 z/x에 대응
            bool swap = Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(yaw, 270f)) < 1f;
            float wx = swap ? size.z : size.x, wz = swap ? size.x : size.z;
            t.localScale = new Vector3(wx / Mathf.Max(0.0001f, mb.size.x), size.y / Mathf.Max(0.0001f, mb.size.y), wz / Mathf.Max(0.0001f, mb.size.z));
            t.position = Vector3.zero;
            var r = go.GetComponent<Renderer>();
            var b = r.bounds;
            t.position += new Vector3(center.x - b.center.x, bottomY - b.min.y, center.z - b.center.z);
        }

        // ── 애니메이션 ────────────────────────────────────
        public static AnimClips Clips(string setKey)
        {
            if (setKey == null) return null;
            if (clipSets.TryGetValue(setKey, out var c)) return c;
            AnimClips result = null;
            if (ArtCatalog.AnimSets.TryGetValue(setKey, out var paths) && Registry != null)
            {
                result = new AnimClips
                {
                    Idle = Get<AnimationClip>(paths[0]),
                    Move = Get<AnimationClip>(paths[1]),
                    Attack = Get<AnimationClip>(paths[2]),
                    Special = Get<AnimationClip>(paths[3]),
                    Cast = Get<AnimationClip>(paths[4]),
                    Hit = Get<AnimationClip>(paths[5]),
                    Death = Get<AnimationClip>(paths[6]),
                };
                if (ArtCatalog.AnimExtras.TryGetValue(setKey, out var extra))
                {
                    result.Dodge = Get<AnimationClip>(extra[0]);
                    result.CritHit = Get<AnimationClip>(extra[1]);
                }
                if (result.Idle == null) result = null;
            }
            clipSets[setKey] = result;
            return result;
        }

        // ── 이펙트 ────────────────────────────────────────
        public static GameObject Vfx(string key, Vector3 pos, float scale = 1f, float life = 2.5f, Transform parent = null)
        {
            var prefab = Get<GameObject>(key);
            if (prefab == null) return null;
            // 파티클 프리팹은 자체 회전(예: 위로 향하게 -90도)을 가지므로 유지
            var go = Object.Instantiate(prefab, pos, prefab.transform.rotation, parent);
            StripScripts(go);
            go.transform.localScale *= scale;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var a in go.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!ps.isPlaying) ps.Play(true);
            }
            if (life > 0) Object.Destroy(go, life);
            return go;
        }
    }
}
