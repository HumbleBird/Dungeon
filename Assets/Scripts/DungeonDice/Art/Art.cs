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

        /// <summary>
        /// 여러 물건이 한 파일에 든 모델(예: 판타지 실내 소품)에서 이름이 node인 부분만 꺼내 parent 아래에 맞춰 놓는다.
        /// 부모 노드들의 회전 · 크기(FBX 축 변환 등)는 그대로 살린다. 실패하면 null.
        /// </summary>
        public static GameObject SpawnPart(string packKey, string node, Transform parent, float height, float footprint)
        {
            var prefab = Get<GameObject>(packKey);
            if (prefab == null) return null;
            var src = FindDeep(prefab.transform, node);
            if (src == null) return null;
            var go = new GameObject("Model");
            go.transform.SetParent(parent, false);
            var inner = Object.Instantiate(src.gameObject, go.transform, false);
            inner.name = node;
            inner.transform.localPosition = Vector3.zero;
            inner.transform.localRotation = Quaternion.Inverse(prefab.transform.rotation) * src.rotation;
            inner.transform.localScale = src.lossyScale;
            Prepare(go);
            Fit(go, height, footprint);
            return go;
        }

        /// <summary>
        /// 길쭉한 모델(화살 · 창 …)을 pivot 아래에 놓고, 끝(원점에서 먼 쪽)이 pivot의 +Z를 향하게 돌린다. 길이 = length.
        /// pivot을 진행 방향으로 LookRotation하면 날아가는 쪽을 향한다. 실패하면 null.
        /// </summary>
        public static GameObject SpawnPointing(string key, Transform parent, float length)
        {
            var prefab = Get<GameObject>(key);
            if (prefab == null) return null;
            var pivot = new GameObject("Pointing");
            pivot.transform.SetParent(parent, false);
            var go = Object.Instantiate(prefab, pivot.transform, false);
            Prepare(go);
            var mf = go.GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) { Object.Destroy(pivot); return null; }
            // 모델 기준 메시 범위 (자식 변환 포함)
            var b = mf.sharedMesh.bounds;
            var m = go.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var c = m.MultiplyPoint3x4(b.center);
            var e = m.MultiplyVector(b.size);
            e = new Vector3(Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z));
            int ax = e.x >= e.y && e.x >= e.z ? 0 : e.y >= e.z ? 1 : 2;
            var axis = Vector3.zero;
            axis[ax] = c[ax] >= 0f ? 1f : -1f;   // 원점(오늬)에서 먼 쪽이 촉
            float len = e[ax];
            go.transform.localRotation = Quaternion.FromToRotation(axis, Vector3.forward);
            go.transform.localScale = Vector3.one * (len > 0.0001f ? length / len : 1f);
            // 가운데가 pivot에 오게
            go.transform.localPosition = -(go.transform.localRotation * (c * go.transform.localScale.x));
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return pivot;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var r = FindDeep(t.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }

        /// <summary>던전 키트의 한 조각(접두어 prefix, 예: BarrelClosed)을 균일 크기로 맞춰 놓는다. 없으면 null.</summary>
        public static GameObject SpawnKitProp(string prefix, int seed, Transform parent, float height, float footprint)
        {
            var piece = KitRandom(prefix, seed);
            if (piece == null) return null;
            var holder = new GameObject("Model");
            holder.transform.SetParent(parent, false);
            BuildKitPiece(piece, holder.transform);
            Fit(holder, height, footprint);
            return holder;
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
                if (HiddenUnder(r.transform, go.transform)) continue;   // 프리팹에서 꺼 둔 부분 (예: 대왕 슬라임 장식)은 크기에서 뺀다
                if (UnderWeapon(r.transform, go.transform)) continue;   // 손에 든 무기 (VARCO 해골 프리팹의 "Weapon_")는 키/폭 계산에서 뺀다
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            return any;
        }

        /// <summary>t부터 root까지 사이에 꺼진(activeSelf=false) 오브젝트가 있는가.</summary>
        static bool HiddenUnder(Transform t, Transform root)
        {
            for (; t != null; t = t.parent)
            {
                if (!t.gameObject.activeSelf) return true;
                if (t == root) break;
            }
            return false;
        }

        static bool UnderWeapon(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent)
                if (t.name.StartsWith("Weapon_")) return true;
            return false;
        }

        /// <summary>균일 스케일로 height/footprint 안에 맞추고, 바닥을 parent 위치에 맞춘다.</summary>
        public static void Fit(GameObject go, float height, float footprint) => Fit(go, height, footprint, Quaternion.identity);

        /// <summary>프리팹 루트 회전(FBX 축 보정 -90° 등)을 살려서 맞춘다. 함정 판처럼 그 회전을 지우면 세워져 박히는 모델용.</summary>
        public static void FitKeepRoot(GameObject go, string key, float height, float footprint)
        {
            var prefab = Get<GameObject>(key);
            Fit(go, height, footprint, prefab != null ? prefab.transform.localRotation : Quaternion.identity);
        }

        static void Fit(GameObject go, float height, float footprint, Quaternion rotation)
        {
            var t = go.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = rotation;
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
            // ProPixelizer 재질은 셰이더가 깨지면 텍스처까지 잃어 흰색으로 변환된다 → 모델 재질은 URP Lit으로 저장해 둘 것
            return n == "Standard" || n == "Standard (Specular setup)" || IsGltf(m) ||
                   n.StartsWith("Legacy Shaders/") || n == "Hidden/InternalErrorShader" || !m.shader.isSupported;
        }

        /// <summary>glTFast 셰이더 (baseColorFactor 등 glTF 이름의 속성) → URP Lit로 바꿔 틴트/픽셀 셰이딩을 다른 모델과 맞춘다.</summary>
        static bool IsGltf(Material m) => m.shader.name.Contains("glTF") || m.HasProperty("baseColorFactor");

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

            Texture tex = FirstTexture(src, "_Albedo", "_BaseMap", "_MainTex", "baseColorTexture", "diffuseTexture");
            if (tex != null) m.SetTexture("_BaseMap", tex);
            Color col = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") :
                        src.HasProperty("baseColorFactor") ? src.GetColor("baseColorFactor") :
                        src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white;
            // 반투명 glTF (슬라임 등): URP 투명 표면으로
            bool transparent = src.renderQueue >= 2900 && col.a < 0.999f || src.renderQueue >= 3000;
            if (transparent)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            else col.a = 1f;
            m.SetColor("_BaseColor", col);

            Texture nrm = FirstTexture(src, "_NormalMap", "_BumpMap", "normalTexture");
            if (nrm != null)
            {
                m.SetTexture("_BumpMap", nrm);
                m.EnableKeyword("_NORMALMAP");
            }

            Texture emi = FirstTexture(src, "_Emission", "_EmissionMap", "emissiveTexture");
            string emiProp = src.HasProperty("_EmissionColor") ? "_EmissionColor" : src.HasProperty("emissiveFactor") ? "emissiveFactor" : null;
            if (emiProp != null)
            {
                var ec = src.GetColor(emiProp);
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
            if (prefab != null)
                foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mf.sharedMesh == null || mr == null) continue;
                    AddKit(mf.gameObject.name.Split('_')[0], mf.sharedMesh, mr.sharedMaterials);
                }

            // VARCO 납골당 키트: 파츠별 접두어로 묶는다. 같은 키를 여러 번 넣으면 그만큼 자주 뽑힌다 (평범한 벽이 대부분)
            foreach (var (key, prefix) in VarcoKit)
            {
                var go = Get<GameObject>(key);
                var mf = go != null ? go.GetComponentInChildren<MeshFilter>(true) : null;
                var mr = mf != null ? mf.GetComponent<MeshRenderer>() : null;
                if (mf == null || mf.sharedMesh == null || mr == null) continue;
                AddKit(prefix, mf.sharedMesh, mr.sharedMaterials);
            }
        }

        static readonly (string key, string prefix)[] VarcoKit =
        {
            // ck_floor_a는 마름모 모양(칸의 절반만 덮음)이라 단독으로 깔면 모서리가 뚫려 보인다 → B 위에 얹는 무늬로만 쓴다
            ("ck_floor_b", "CryptFloor"), ("ck_floor_a", "CryptFloorInlay"),
            ("ck_wall_a", "CryptWall"), ("ck_wall_a", "CryptWall"), ("ck_wall_a", "CryptWall"),
            ("ck_wall_b", "CryptWall"), ("ck_wall_c", "CryptWall"),
            ("ck_pillar", "CryptPillar"),
            ("ck_door", "CryptDoor"),
        };

        static void AddKit(string prefix, Mesh mesh, Material[] mats)
        {
            if (!kit.TryGetValue(prefix, out var list)) kit[prefix] = list = new List<KitPiece>();
            list.Add(new KitPiece { Mesh = mesh, Materials = mats });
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
                if (result.Attack == null) result.Attack = result.Idle;   // 공격 동작이 없는 모델 (박쥐): 코드 동작 + 대기 동작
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

        /// <summary>
        /// 스킬 전용 동작 (ArtCatalog.AbilityAnims). 휴머노이드로 임포트된 클립만 (제네릭이면 리타겟이 안 되므로 null).
        /// </summary>
        public static AnimationClip AbilityClip(string animSet, string abilityId)
        {
            if (string.IsNullOrEmpty(abilityId)) return null;
            abilityId = AbilityDef.BaseId(abilityId);   // 수치를 조정한 사본도 원래 동작
            string rel = null;
            if (animSet != null && ArtCatalog.AbilityAnims.TryGetValue(animSet + ":" + abilityId, out var a)) rel = a;
            else if (ArtCatalog.AbilityAnims.TryGetValue(abilityId, out var b)) rel = b;
            if (rel == null) return null;
            return HumanClip(rel.StartsWith("Assets/") ? rel : ArtCatalog.DlKey(rel));   // VARCO 동작은 키 그대로
        }

        /// <summary>주워 든 무기의 공격 동작 (무기 종류별, ArtCatalog.WeaponAnims). 없으면 null.</summary>
        public static AnimationClip WeaponClip(ItemDef it) =>
            ArtCatalog.WeaponAnims.TryGetValue((it.Category, it.Kind == ItemKind.TwoHand), out var key) ? HumanClip(key) : null;

        /// <summary>태세 대기 동작 (ArtCatalog.Stances의 값).</summary>
        public static AnimationClip StanceClip(string key) => HumanClip(key);

        static AnimationClip HumanClip(string key)
        {
            var clip = Get<AnimationClip>(key);
            return clip != null && clip.humanMotion ? clip : null;
        }

        // ── 이펙트 ────────────────────────────────────────
        static readonly Dictionary<Material, Material> convertedFx = new Dictionary<Material, Material>();
        static Shader fxShader;

        /// <summary>
        /// Particle Pack 일부 머티리얼은 내장(Built-in) 파티클 셰이더라 URP에서 분홍색/투명으로 나온다.
        /// 그런 머티리얼은 URP Particles/Unlit로 바꾸고, 화면을 왜곡하는 머티리얼(GrabPass)은 끈다.
        /// </summary>
        public static void FixParticles(GameObject go)
        {
            if (fxShader == null) fxShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            foreach (var r in go.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null || src.shader == null) continue;
                    string n = src.shader.name, mn = src.name;
                    if (mn.Contains("Distortion") || mn.Contains("Wobble") || n.Contains("Distort") || r.name.Contains("Decal"))
                    {
                        r.enabled = false;   // 열 왜곡은 URP 기본 렌더러에서 지원 안 됨
                        break;
                    }
                    bool builtin = !src.shader.isSupported || n.StartsWith("Particles/") || n.StartsWith("Legacy Shaders/Particles");
                    if (!builtin || fxShader == null) continue;
                    if (!convertedFx.TryGetValue(src, out var m))
                    {
                        m = new Material(fxShader) { name = src.name + " (URP)" };
                        var tex = FirstTexture(src, "_MainTex", "_BaseMap");
                        if (tex != null) m.SetTexture("_BaseMap", tex);
                        Color c = src.HasProperty("_TintColor") ? src.GetColor("_TintColor") * 2f :
                                  src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white;
                        m.SetColor("_BaseColor", c);
                        bool additive = n.Contains("Add") || mn.Contains("Ember") || mn.Contains("Flame") || mn.Contains("Spark") ||
                                        (src.HasProperty("_DstBlend") && Mathf.Approximately(src.GetFloat("_DstBlend"), 1f));
                        m.SetFloat("_Surface", 1f);
                        m.SetFloat("_Blend", additive ? 2f : 0f);
                        m.SetOverrideTag("RenderType", "Transparent");
                        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        m.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
                        m.SetInt("_ZWrite", 0);
                        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                        convertedFx[src] = m;
                    }
                    mats[i] = m;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        /// <summary>
        /// 방향이 있는 이펙트 (Particle Pack의 Impacts처럼 표면 법선(+Z)을 향해 튀는 것): dir 쪽으로 뿜는다.
        /// 예) 벽에서 튀어나옴 = 위, 거대 웜 = 진행 방향(세로).
        /// </summary>
        public static GameObject VfxDir(string key, Vector3 pos, Vector3 dir, float scale = 1f, float life = 2.5f, Transform parent = null)
        {
            var go = Vfx(key, pos, scale, life, parent);
            if (go != null && dir.sqrMagnitude > 0.0001f)
                go.transform.rotation = Quaternion.LookRotation(dir.normalized, Mathf.Abs(dir.normalized.y) > 0.9f ? Vector3.forward : Vector3.up);
            return go;
        }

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
            // 타격 이펙트 프리팹에는 데모용 구체(맞는 대상)가 들어 있다
            foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true)) mr.enabled = false;
            FixParticles(go);
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!ps.isPlaying) ps.Play(true);
            }
            if (life > 0) Object.Destroy(go, life);
            return go;
        }
    }
}
