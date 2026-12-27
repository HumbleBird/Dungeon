using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 본진 = 탐험대 야영지. 가운데 모닥불(본진 유닛)을 천막 · 보급품 · 지도 탁자 · 깃발이 둘러싼다.
    /// - 큰 물건(CampKind)은 길을 막는 장식물이다: 자리는 맵이 정하고(DungeonMap.PlaceCamp) 저장된다.
    /// - 작은 물건(깃발 · 등불 · 침낭 …)은 보기만 한다. 야영지를 보강할 때마다 늘어난다.
    /// - 모델은 Resources/DungeonDice/Camp (Tools/CampModels/camp_models.py가 만든다).
    /// </summary>
    public class CampSystem
    {
        readonly GameManager gm;
        public CampSystem(GameManager gm) { this.gm = gm; }

        // ── 모델 ──────────────────────────────────────────
        static Material mat;
        static Material Mat
        {
            get
            {
                if (mat != null) return mat;
                mat = Gfx.Mat(Color.white);
                mat.name = "Camp";
                mat.SetTexture("_BaseMap", Pixel("camp_atlas"));
                mat.SetTexture("_EmissionMap", Pixel("camp_glow"));
                mat.SetColor("_EmissionColor", Color.white * 2.2f);
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
                if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);   // 천막 천은 양쪽에서 보인다
                return mat;
            }
        }

        static Texture2D Pixel(string name)
        {
            var t = Resources.Load<Texture2D>("DungeonDice/Camp/" + name);
            if (t != null) t.filterMode = FilterMode.Point;
            return t;
        }

        /// <summary>야영지 모델 하나 (1 = 한 칸 크기, 앞면 +Z). 파일이 없으면 null.</summary>
        internal static GameObject Spawn(string model, Transform parent, float scale = 1f)
        {
            var prefab = Resources.Load<GameObject>("DungeonDice/Camp/" + model);
            if (prefab == null) return null;
            var go = UnityEngine.Object.Instantiate(prefab, parent, false);
            go.name = "Model";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * scale;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = Mat;
            return go;
        }

        // ── 길을 막는 큰 물건 ─────────────────────────────
        static readonly string[] KindModel = { "camp_tent", "camp_supplies", "camp_leanto", "camp_table" };

        internal void BuildBig(Vector2Int p, Transform cell, CampKind kind)
        {
            var holder = Holder(p, cell);
            var to = gm.Map.Portal - p;
            bool diagonal = Mathf.Abs(to.x) == Mathf.Abs(to.y);
            holder.rotation = Quaternion.Euler(0f, FaceYaw(to, diagonal ? 45f : 90f), 0f);
            if (Spawn(KindModel[(int)kind], holder, diagonal ? 0.84f : 0.96f) == null) UnityEngine.Object.Destroy(holder.gameObject);
        }

        static Transform Holder(Vector2Int p, Transform cell)
        {
            var holder = new GameObject("Camp").transform;
            holder.SetParent(cell, false);
            holder.position = BoardBuilder.CellCenter(p) + Vector3.up * GameManager.FloorY;
            return holder;
        }

        static float FaceYaw(Vector2Int to, float step) => Mathf.Round(Mathf.Atan2(to.x, -to.y) * Mathf.Rad2Deg / step) * step;

        // ── 보기만 하는 작은 물건 ─────────────────────────
        /// <summary>놓는 순서. Level = 야영지 보강을 이만큼 했을 때부터 보인다.</summary>
        static readonly (string model, int level, float edge)[] Small =
        {
            ("camp_banner", 0, 0.34f), ("camp_lantern", 0, 0.34f), ("camp_bedroll", 0, 0.1f),
            ("camp_rack", 1, 0.3f), ("camp_lantern", 1, 0.34f),
            ("camp_stakes", 2, 0.27f), ("camp_stakes", 2, 0.27f),
            ("camp_banner", 3, 0.34f), ("camp_stakes", 3, 0.27f), ("camp_stakes", 3, 0.27f),
        };
        readonly List<GameObject> built = new List<GameObject>();

        /// <summary>작은 물건을 (다시) 놓는다. 자리는 맵마다 늘 같아서 보강해도 있던 것은 움직이지 않는다.</summary>
        internal void Refresh()
        {
            foreach (var g in built) if (g != null) UnityEngine.Object.Destroy(g);
            built.Clear();
            var map = gm.Map;
            if (map == null || gm.BoardBuilder.cells == null) return;
            var rng = new System.Random(map.Width * 7919 + map.Height * 104729 + map.Portal.x * 31 + map.Portal.y * 17);
            var spots = map.CampSpots();
            int level = gm.AltarSystem.Upgrades;
            foreach (var (model, need, edge) in Small)
            {
                int best = -1;
                float bestScore = float.MinValue;
                for (int i = 0; i < spots.Count; i++)
                {
                    float s = (float)rng.NextDouble() * 2f;
                    var o = spots[i] - map.Portal;
                    if (model == "camp_stakes") s += Mathf.Max(Mathf.Abs(o.x), Mathf.Abs(o.y)) * 2f;   // 말뚝은 바깥쪽
                    else if (map.BackSide(o)) s += 1.5f;
                    if (s > bestScore) { bestScore = s; best = i; }
                }
                if (best < 0) break;
                var p = spots[best];
                spots.RemoveAt(best);
                if (need > level) continue;
                var cell = gm.BoardBuilder.cells[p.x, p.y];
                if (cell == null) continue;

                // 칸 가운데는 유닛 자리: 모닥불 반대쪽 가장자리로 민다
                var to = map.Portal - p;
                float yaw = FaceYaw(to, 90f);
                var holder = Holder(p, cell);
                holder.rotation = Quaternion.Euler(0f, yaw + (model == "camp_stakes" ? 180f : 0f), 0f);
                holder.position -= Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * edge;
                if (Spawn(model, holder) == null) { UnityEngine.Object.Destroy(holder.gameObject); continue; }
                if (model == "camp_lantern")
                {
                    var l = Gfx.PointLight(holder, new Vector3(0f, 0.7f, 0.2f), new Color(1f, 0.68f, 0.36f), 2.8f, 1.6f);
                    holder.gameObject.AddComponent<TorchFlicker>().Target = l;
                }
                holder.gameObject.AddComponent<CampProp>().Init(gm, p);
                gm.FogSystem.MarkFogCellDirty(p);
                built.Add(holder.gameObject);
            }
        }
    }

    /// <summary>그 칸에 건물을 지으면 겹치지 않게 물건을 치운다 (건물이 사라지면 다시 보인다).</summary>
    public class CampProp : MonoBehaviour
    {
        GameManager gm;
        Vector2Int pos;
        float next;
        bool shown = true;

        internal void Init(GameManager g, Vector2Int p) { gm = g; pos = p; }

        void Update()
        {
            if (gm == null || Time.time < next) return;
            next = Time.time + 0.3f;
            var u = gm.UnitAtLayer(pos, false);
            bool show = u == null || !(u.IsBuilding || u.IsObstacle);
            if (show == shown) return;
            shown = show;
            foreach (Transform c in transform) c.gameObject.SetActive(show);
        }
    }

    /// <summary>야영지 모닥불: 본진 체력이 줄수록 불이 작아지고, 부서지면 꺼진다.</summary>
    public class Campfire : MonoBehaviour
    {
        Unit unit;
        Transform flame;
        Light glow;
        Vector3 flameScale;
        float seed, shown = 1f;

        internal void Init(Unit u)
        {
            unit = u;
            seed = Random.value * 100f;
            var at = transform.TransformPoint(new Vector3(0f, 0.12f, 0f));
            var fx = Art.Vfx("vfx_fire_small", at, 0.42f, 0f, transform);
            if (fx == null) fx = Gfx.Prim(PrimitiveType.Sphere, transform, new Vector3(0f, 0.25f, 0f), new Vector3(0.2f, 0.32f, 0.2f), new Color(1f, 0.5f, 0.14f), false, 4f, "Flame");
            flame = fx.transform;
            flameScale = flame.localScale;
            glow = Gfx.PointLight(transform, new Vector3(0f, 0.75f, 0f), new Color(1f, 0.6f, 0.3f), 7.5f, 4f);
        }

        void Update()
        {
            if (unit == null || glow == null) return;
            float want = unit.Dead ? 0f : Mathf.Lerp(0.45f, 1f, unit.Hp / (float)Mathf.Max(1, unit.MaxHp));
            shown = Mathf.MoveTowards(shown, want, Time.deltaTime * 1.5f);
            if (flame != null) flame.localScale = flameScale * shown;
            glow.intensity = 4f * shown * (0.8f + 0.4f * Mathf.PerlinNoise(seed, Time.time * 3f));
        }
    }
}
