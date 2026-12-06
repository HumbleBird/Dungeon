using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>
    /// 캠프 씬 (쿼터뷰). 던전 사이에 들르는 거점.
    /// - 건설: 부지(9x9 칸)의 빈 칸에 건물을 짓고, 건물을 클릭해 강화/이동한다. 비용은 던전에서 가져온 목재·석재·마정석.
    ///   모닥불 레벨까지만 다른 건물을 강화할 수 있다. 약초원·기도소·보급소·망루 작업장은 던전에 도움이 되는 오브젝트를 놓아 준다.
    /// - 지도자: 지도자마다 고유 효과와 덱(넣을 수 있는 카드 목록)이 다르다. 지휘 막사로 새 지도자를 해금.
    /// - 덱: 카드마다 가치가 있고, 덱 전체 가치는 최소~최대 범위, 장수는 최대 장수 이하여야 출정할 수 있다.
    /// - 출정: 고른 지도자/덱과 건물 효과로 새 던전을 시작한다.
    /// </summary>
    public class CampScreen : MonoBehaviour
    {
        const float Cell = 2f;
        const int N = CampDefs.GridSize;
        const float CamPitch = 30f, CamDistance = 40f;
        const float RefHeight = 900f;

        Camera cam;
        Transform world, buildingRoot;
        float yaw = 45f, yawTarget = 45f, ortho = 9.5f;
        Vector3 target;
        readonly Dictionary<string, Transform> visuals = new Dictionary<string, Transform>();
        GameObject hoverQuad, selectQuad, ghost;
        Material hoverMat, selectMat, ghostOkMat, ghostBadMat;
        string ghostFor;
        int ghostState = -1;     // 0 = 불가(빨강), 1 = 가능(파랑)
        Vector2Int? hoverCell;

        enum Tab { Build, Leader, Deck, Items }
        Tab tab = Tab.Build;
        string placing;          // 새로 지을/옮길 건물 Id
        bool moving;             // placing이 옮기기인지
        string selected;         // 선택한 건물 Id
        Vector2 deckScroll, buildScroll;
        string toast;
        float toastAt = -100f;
        string tip;

        float scale = 1f, vw, vh;
        readonly List<Rect> blockers = new List<Rect>();
        GUIStyle label, labelC, small, smallC, smallR, tiny, tinyC, wrap, title, big;
        Font font;

        static readonly Color PanelCol = new Color(0.06f, 0.055f, 0.08f, 0.92f);
        static readonly Color GoldCol = new Color(1f, 0.82f, 0.3f);
        static readonly Color WoodCol = new Color(0.85f, 0.62f, 0.38f);
        static readonly Color StoneCol = new Color(0.78f, 0.8f, 0.86f);
        static readonly Color CrystalCol = new Color(0.55f, 0.85f, 1f);

        static Vector3 W(Vector2Int c) => new Vector3((c.x - (N - 1) / 2f) * Cell, 0f, -(c.y - (N - 1) / 2f) * Cell);

        // ── 초기화 ────────────────────────────────────────
        void Awake()
        {
            Meta.Load();
            SetupCamera();
            BuildWorld();
            RefreshBuildings();
        }

        void Start()
        {
            AudioManager.PlayBgm(Sounds.TitleBgm);
            CardPortraits.Ensure(gameObject);
            CardPortraits.Prewarm();
            Toast("캠프에 돌아왔습니다. 던전에서 모은 자원으로 건물을 짓고, 지도자와 덱을 골라 출정하세요.");
        }

        void SetupCamera()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.07f, 0.1f);
            cam.orthographic = true;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 120f;
            var ppc = cam.GetComponent<ProPixelizer.ProPixelizerCamera>();
            if (ppc == null) ppc = cam.gameObject.AddComponent<ProPixelizer.ProPixelizerCamera>();
            ppc.Mode = ProPixelizer.ProPixelizerCamera.PixelSizeMode.FixedTargetResolution;
            ppc.FixedTargetResolution = GameManager.PixelResolution;
            ppc.PixelizationFilter = ProPixelizer.PixelizationFilter.FullScene;
            ppc.UsePixelArtUpscalingFilter = true;
            ppc.EnableProPixelizer = true;

            // 해 질 녘의 따뜻한 빛
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.3f, 0.28f, 0.36f);
            var sun = FindAnyObjectByType<Light>();
            if (sun == null || sun.type != LightType.Directional)
            {
                sun = new GameObject("Directional Light").AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.color = new Color(1f, 0.72f, 0.5f);
            sun.intensity = 0.85f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(38f, -40f, 0f);
            target = Vector3.zero;
            ApplyCamera();
        }

        void BuildWorld()
        {
            world = new GameObject("CampWorld").transform;
            buildingRoot = new GameObject("Buildings").transform;
            buildingRoot.SetParent(world, false);

            float size = N * Cell;
            // 바깥 풀밭
            Gfx.Prim(PrimitiveType.Cube, world, new Vector3(0, -0.15f, 0), new Vector3(size + 30f, 0.3f, size + 30f), new Color(0.16f, 0.26f, 0.13f), false, 0f, "Meadow");
            // 부지 칸 (풀 / 흙길)
            var rnd = new System.Random(7);
            for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++)
            {
                var c = new Vector2Int(x, y);
                bool path = x == N / 2 || y == N / 2;
                float v = (float)rnd.NextDouble() * 0.05f;
                var col = path ? new Color(0.42f + v, 0.33f + v, 0.22f) : ((x + y) % 2 == 0 ? new Color(0.25f + v, 0.4f + v, 0.18f) : new Color(0.22f + v, 0.37f + v, 0.17f));
                var tile = Gfx.Prim(PrimitiveType.Cube, world, W(c) + new Vector3(0, -0.02f, 0), new Vector3(Cell * 0.98f, 0.06f, Cell * 0.98f), col, false, 0f, "Plot");
                tile.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // 울타리
            float edge = size / 2f + 0.3f;
            var post = new Color(0.4f, 0.28f, 0.16f);
            for (float t = -edge; t <= edge + 0.01f; t += 1.5f)
            {
                foreach (var p in new[] { new Vector3(t, 0, edge), new Vector3(t, 0, -edge), new Vector3(edge, 0, t), new Vector3(-edge, 0, t) })
                {
                    if (Mathf.Abs(p.x) < 1.2f || Mathf.Abs(p.z) < 1.2f) continue;   // 입구
                    Gfx.Prim(PrimitiveType.Cube, world, p + new Vector3(0, 0.35f, 0), new Vector3(0.14f, 0.7f, 0.14f), post, false, 0f, "Fence");
                }
            }
            foreach (var (a, b) in new[] { (new Vector3(-edge, 0, edge), new Vector3(edge, 0, edge)), (new Vector3(-edge, 0, -edge), new Vector3(edge, 0, -edge)),
                                            (new Vector3(edge, 0, -edge), new Vector3(edge, 0, edge)), (new Vector3(-edge, 0, -edge), new Vector3(-edge, 0, edge)) })
            {
                var mid = (a + b) / 2f;
                var len = (b - a).magnitude;
                var rail = Gfx.Prim(PrimitiveType.Cube, world, mid + new Vector3(0, 0.5f, 0), new Vector3(0.08f, 0.08f, len), post, false, 0f, "Rail");
                rail.transform.rotation = Quaternion.LookRotation(b - a);
            }
            // 둘레의 숲과 바위
            for (int i = 0; i < 70; i++)
            {
                float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
                float r = size / 2f + 2.5f + (float)rnd.NextDouble() * 9f;
                var p = new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                if (rnd.NextDouble() < 0.78) Tree(p, 0.8f + (float)rnd.NextDouble() * 0.7f);
                else
                {
                    var rock = Gfx.Prim(PrimitiveType.Sphere, world, p + new Vector3(0, 0.15f, 0), new Vector3(0.9f, 0.45f, 0.7f) * (0.6f + (float)rnd.NextDouble()),
                        new Color(0.42f, 0.42f, 0.45f), false, 0f, "Rock");
                    rock.transform.rotation = Quaternion.Euler(0, (float)rnd.NextDouble() * 360f, 0);
                }
            }

            hoverMat = Gfx.TransparentMat(new Color(1f, 0.95f, 0.6f, 0.28f));
            selectMat = Gfx.TransparentMat(new Color(1f, 0.82f, 0.3f, 0.45f));
            ghostOkMat = Gfx.TransparentMat(new Color(0.35f, 0.7f, 1f, 0.5f));
            ghostBadMat = Gfx.TransparentMat(new Color(1f, 0.3f, 0.25f, 0.5f));
            hoverQuad = FlatQuad("Hover", hoverMat);
            selectQuad = FlatQuad("Selected", selectMat);
        }

        void Tree(Vector3 p, float s)
        {
            var t = new GameObject("Tree").transform;
            t.SetParent(world, false);
            t.position = p;
            Gfx.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.5f * s, 0), new Vector3(0.22f, 0.5f, 0.22f) * s, new Color(0.35f, 0.24f, 0.14f), false);
            Gfx.Prim(PrimitiveType.Sphere, t, new Vector3(0, 1.35f * s, 0), new Vector3(1.4f, 1.3f, 1.4f) * s, new Color(0.13f, 0.3f, 0.14f), false);
            Gfx.Prim(PrimitiveType.Sphere, t, new Vector3(0.1f, 2.0f * s, 0), new Vector3(0.9f, 0.9f, 0.9f) * s, new Color(0.16f, 0.36f, 0.16f), false);
        }

        GameObject FlatQuad(string name, Material mat)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Cube);
            q.name = name;
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(world, false);
            q.transform.localScale = new Vector3(Cell * 0.94f, 0.02f, Cell * 0.94f);
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            q.SetActive(false);
            return q;
        }

        // ── 건물 외형 ─────────────────────────────────────
        void RefreshBuildings()
        {
            foreach (var v in visuals.Values) if (v != null) Destroy(v.gameObject);
            visuals.Clear();
            foreach (var b in Meta.Data.buildings)
            {
                var def = CampDefs.Building(b.id);
                if (def == null) continue;
                var holder = BuildVisual(def, b.level, buildingRoot);
                holder.position = W(new Vector2Int(b.x, b.y));
                visuals[b.id] = holder;
            }
        }

        Transform BuildVisual(CampBuildingDef def, int level, Transform parent)
        {
            var holder = new GameObject("B_" + def.Id).transform;
            holder.SetParent(parent, false);
            var body = new GameObject("Body").transform;
            body.SetParent(holder, false);
            float s = 1f + 0.12f * Mathf.Max(0, level - 1);
            body.localScale = Vector3.one * s;

            GameObject model = def.Model != null ? Art.SpawnModel(def.Model, body, def.Height, 1.5f, Color.white) : null;
            if (model == null) Procedural(def, body);
            if (def.Id == "campfire")
            {
                Art.Vfx("vfx_fire_small", holder.position + Vector3.up * 0.35f, 0.55f, 0f, body);
                var l = Gfx.PointLight(holder, new Vector3(0, 1.4f, 0), new Color(1f, 0.6f, 0.3f), 9f + level * 2f, 2.6f);
                holder.gameObject.AddComponent<TorchFlicker>().Target = l;
            }
            // 레벨 표시 깃발 (레벨만큼 금색 띠)
            for (int i = 0; i < level && !def.Fixed; i++)
                Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(-0.75f + i * 0.22f, 0.06f, 0.75f), new Vector3(0.16f, 0.12f, 0.16f), GoldCol, false, 0.8f, "LevelPip");
            return holder;
        }

        /// <summary>모델이 없을 때 코드로 만드는 외형.</summary>
        void Procedural(CampBuildingDef def, Transform t)
        {
            var c = def.Color;
            var dark = c * 0.6f; dark.a = 1f;
            switch (def.Shape)
            {
                case "campfire":
                    for (int i = 0; i < 9; i++)
                    {
                        float a = i * 40f * Mathf.Deg2Rad;
                        Gfx.Prim(PrimitiveType.Sphere, t, new Vector3(Mathf.Cos(a) * 0.55f, 0.1f, Mathf.Sin(a) * 0.55f), new Vector3(0.26f, 0.2f, 0.26f), new Color(0.45f, 0.44f, 0.46f), false);
                    }
                    var log1 = Gfx.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.12f, 0), new Vector3(0.12f, 0.4f, 0.12f), new Color(0.35f, 0.22f, 0.12f), false);
                    log1.transform.localRotation = Quaternion.Euler(90f, 30f, 0);
                    var log2 = Gfx.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 0.12f, 0), new Vector3(0.12f, 0.4f, 0.12f), new Color(0.35f, 0.22f, 0.12f), false);
                    log2.transform.localRotation = Quaternion.Euler(90f, -40f, 0);
                    Gfx.Prim(PrimitiveType.Sphere, t, new Vector3(0, 0.3f, 0), new Vector3(0.3f, 0.4f, 0.3f), new Color(1f, 0.55f, 0.15f), false, 3f, "Flame");
                    // 둘러앉는 통나무
                    for (int i = 0; i < 3; i++)
                    {
                        float a = (i * 120f + 20f) * Mathf.Deg2Rad;
                        var seat = Gfx.Prim(PrimitiveType.Cylinder, t, new Vector3(Mathf.Cos(a) * 1.25f, 0.14f, Mathf.Sin(a) * 1.25f), new Vector3(0.28f, 0.45f, 0.28f), new Color(0.4f, 0.27f, 0.15f), false);
                        seat.transform.localRotation = Quaternion.Euler(90f, -i * 120f - 20f + 90f, 0);
                    }
                    break;
                case "chest":
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.3f, 0), new Vector3(1.1f, 0.6f, 0.8f), new Color(0.45f, 0.28f, 0.12f), false);
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.68f, 0), new Vector3(1.18f, 0.18f, 0.88f), c, false, 0.5f);
                    break;
                case "dummy":
                    for (int i = -1; i <= 1; i += 2)
                    {
                        var d = new GameObject("Dummy").transform;
                        d.SetParent(t, false);
                        d.localPosition = new Vector3(i * 0.45f, 0, 0);
                        Gfx.Prim(PrimitiveType.Cylinder, d, new Vector3(0, 0.6f, 0), new Vector3(0.08f, 0.6f, 0.08f), new Color(0.4f, 0.28f, 0.15f), false);
                        Gfx.Prim(PrimitiveType.Cube, d, new Vector3(0, 0.95f, 0), new Vector3(0.6f, 0.08f, 0.08f), new Color(0.4f, 0.28f, 0.15f), false);
                        Gfx.Prim(PrimitiveType.Sphere, d, new Vector3(0, 0.85f, 0), new Vector3(0.38f, 0.5f, 0.3f), new Color(0.85f, 0.72f, 0.4f), false);
                        Gfx.Prim(PrimitiveType.Sphere, d, new Vector3(0, 1.25f, 0), Vector3.one * 0.24f, new Color(0.85f, 0.72f, 0.4f), false);
                    }
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.02f, 0), new Vector3(1.7f, 0.04f, 1.3f), new Color(0.5f, 0.42f, 0.3f), false);
                    break;
                case "tent":
                {
                    var roof = Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.05f, 0), new Vector3(1.2f, 1.2f, 1.6f), c, false);
                    roof.transform.localRotation = Quaternion.Euler(0, 0, 45f);
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.45f, 0.81f), new Vector3(0.45f, 0.7f, 0.02f), new Color(0.12f, 0.1f, 0.1f), false);
                    Gfx.Prim(PrimitiveType.Cylinder, t, new Vector3(0.7f, 0.9f, -0.6f), new Vector3(0.05f, 0.9f, 0.05f), new Color(0.35f, 0.25f, 0.15f), false);
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0.88f, 1.6f, -0.6f), new Vector3(0.36f, 0.22f, 0.02f), GoldCol, false, 0.6f);
                    break;
                }
                case "garden":
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.06f, 0), new Vector3(1.6f, 0.12f, 1.6f), new Color(0.32f, 0.22f, 0.13f), false);
                    for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                    {
                        Gfx.Prim(PrimitiveType.Sphere, t, new Vector3(x * 0.48f, 0.25f, z * 0.48f), new Vector3(0.36f, 0.32f, 0.36f), c, false);
                        if ((x + z) % 2 == 0) Gfx.Prim(PrimitiveType.Sphere, t, new Vector3(x * 0.48f, 0.42f, z * 0.48f), Vector3.one * 0.1f, new Color(0.9f, 0.5f, 0.8f), false, 0.8f);
                    }
                    break;
                case "obelisk":
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.1f, 0), new Vector3(1f, 0.2f, 1f), new Color(0.5f, 0.5f, 0.55f), false);
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.95f, 0), new Vector3(0.4f, 1.5f, 0.4f), new Color(0.6f, 0.62f, 0.7f), false);
                    Gfx.Prim(PrimitiveType.Sphere, t, new Vector3(0, 1.85f, 0), Vector3.one * 0.32f, c, false, 2.5f, "Glow");
                    break;
                case "crates":
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(-0.35f, 0.3f, 0.2f), Vector3.one * 0.6f, new Color(0.55f, 0.38f, 0.2f), false);
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0.35f, 0.25f, -0.15f), Vector3.one * 0.5f, new Color(0.5f, 0.35f, 0.18f), false);
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(-0.2f, 0.8f, 0.1f), Vector3.one * 0.42f, new Color(0.6f, 0.42f, 0.22f), false);
                    Gfx.Prim(PrimitiveType.Cylinder, t, new Vector3(0.45f, 0.35f, 0.5f), new Vector3(0.4f, 0.35f, 0.4f), new Color(0.45f, 0.3f, 0.16f), false);
                    break;
                case "tower":
                    for (int i = 0; i < 4; i++)
                    {
                        float x = i % 2 == 0 ? -0.5f : 0.5f, z = i < 2 ? -0.5f : 0.5f;
                        Gfx.Prim(PrimitiveType.Cube, t, new Vector3(x, 1f, z), new Vector3(0.12f, 2f, 0.12f), new Color(0.4f, 0.28f, 0.16f), false);
                    }
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0, 2f, 0), new Vector3(1.3f, 0.12f, 1.3f), new Color(0.48f, 0.34f, 0.2f), false);
                    var top = Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0, 2.55f, 0), new Vector3(1.05f, 1.05f, 1.05f), new Color(0.55f, 0.25f, 0.2f), false);
                    top.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
                    top.transform.localScale = new Vector3(0.9f, 0.9f, 0.9f);
                    break;
                default:
                    Gfx.Prim(PrimitiveType.Cube, t, new Vector3(0, def.Height / 2f, 0), new Vector3(1.2f, def.Height, 1.2f), c, false);
                    break;
            }
        }

        static void SetGhostMat(GameObject g, Material mat)
        {
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) { r.enabled = false; continue; }
                var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            foreach (var l in g.GetComponentsInChildren<Light>(true)) l.enabled = false;
            foreach (var a in g.GetComponentsInChildren<Animator>(true)) a.enabled = false;
        }

        // ── 매 프레임 ─────────────────────────────────────
        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            TouchInput.Tick();
            if (TouchInput.PressedThisFrame) touchOnUi = PointerOverUi();
            UpdateCameraInput(kb, mouse);
            ApplyCamera();
            if (SceneLoader.IsLoading) return;

            // Esc: 짓기/옮기기 → 선택 순으로 취소하고, 아무것도 없으면 메뉴를 연다 (메뉴가 열려 있으면 한 단계 뒤로/닫기)
            if ((kb != null && kb.escapeKey.wasPressedThisFrame) || escRequested)
            {
                escRequested = false;
                if (menuOpen) { if (menuPage != CampMenuPage.Main) menuPage = CampMenuPage.Main; else menuOpen = false; AudioManager.Sfx(Sounds.Click, 0.5f); }
                else if (placing != null) { placing = null; moving = false; }
                else if (selected != null) selected = null;
                else { menuOpen = true; menuPage = CampMenuPage.Main; AudioManager.Sfx(Sounds.Click, 0.5f); }
            }
            if (menuOpen) { hoverCell = null; UpdateOverlays(); return; }   // 메뉴가 열려 있으면 캠프 조작 막기

            bool overUi = PointerOverUi();
            hoverCell = overUi ? null : MouseCell(mouse);
            UpdateOverlays();

            // 터치: 탭 = 클릭, 길게 누르기 = 취소 (끌기는 카메라)
            if (TouchInput.Active)
            {
                if (TouchInput.LongPressThisFrame && !touchOnUi) { placing = null; moving = false; selected = null; }
                if (TouchInput.TapThisFrame && !touchOnUi && !overUi && hoverCell.HasValue) ClickCell(hoverCell.Value);
                return;
            }
            if (mouse == null) return;
            if (mouse.rightButton.wasPressedThisFrame) { placing = null; moving = false; selected = null; }
            if (mouse.leftButton.wasPressedThisFrame && !overUi && hoverCell.HasValue) ClickCell(hoverCell.Value);
        }

        bool touchOnUi, escRequested;

        /// <summary>모바일: 화면 버튼 (메뉴 · 취소 · 회전).</summary>
        void DrawTouchButtons()
        {
            if (!TouchInput.ShowButtons || menuOpen) return;
            const float bw = 60f, bh = 42f;
            var labels = new[] { "메뉴", "취소", "⟲", "⟳" };
            for (int i = 0; i < labels.Length; i++)
            {
                var r = new Rect(vw - bw - 12f, vh - 50f - (labels.Length - i) * (bh + 6f), bw, bh);   // 오른쪽 아래 (선택 패널 아래)
                Block(r);
                UiTex.Fill(r, new Color(0.15f, 0.16f, 0.22f, 0.9f));
                GUI.Label(r, labels[i], touchBtnStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16, normal = { textColor = Color.white } });
                if (!GUI.Button(r, GUIContent.none, GUIStyle.none)) continue;
                AudioManager.Sfx(Sounds.Click, 0.5f);
                if (i == 0) { menuOpen = true; menuPage = CampMenuPage.Main; }
                else if (i == 1) escRequested = true;
                else if (i == 2) yawTarget -= 90f;
                else yawTarget += 90f;
            }
        }
        GUIStyle touchBtnStyle;

        void UpdateCameraInput(Keyboard kb, Mouse mouse)
        {
            if (kb != null)
            {
                var move = Vector3.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move += Vector3.forward;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move += Vector3.back;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move += Vector3.left;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += Vector3.right;
                target += Quaternion.Euler(0f, yaw, 0f) * move * (9f * Time.unscaledDeltaTime * ortho / 9.5f);
                float lim = N * Cell / 2f + 2f;
                target.x = Mathf.Clamp(target.x, -lim, lim);
                target.z = Mathf.Clamp(target.z, -lim, lim);
                if (kb.zKey.wasPressedThisFrame) yawTarget -= 90f;
                if (kb.cKey.wasPressedThisFrame) yawTarget += 90f;
            }
            yaw = Mathf.MoveTowardsAngle(yaw, yawTarget, 360f * Time.unscaledDeltaTime);
            // 터치: 끌기 = 이동, 두 손가락 = 확대/축소
            if (TouchInput.Active && !touchOnUi && !menuOpen)
            {
                if (TouchInput.PanDelta != Vector2.zero && cam != null)
                {
                    float k = 2f * ortho / Mathf.Max(1, Screen.height);
                    var d = TouchInput.PanDelta * k;
                    target -= Quaternion.Euler(0f, yaw, 0f) * new Vector3(d.x, 0f, d.y / Mathf.Max(0.3f, Mathf.Sin(CamPitch * Mathf.Deg2Rad)));
                    float lim2 = N * Cell / 2f + 2f;
                    target.x = Mathf.Clamp(target.x, -lim2, lim2);
                    target.z = Mathf.Clamp(target.z, -lim2, lim2);
                }
                if (Mathf.Abs(TouchInput.PinchDelta) > 0.01f) ortho = Mathf.Clamp(ortho - TouchInput.PinchDelta * 0.025f, 5f, 15f);
            }
            if (mouse != null && !PointerOverUi())
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) ortho = Mathf.Clamp(ortho - Mathf.Sign(scroll) * 0.9f, 5f, 15f);
            }
        }

        void ApplyCamera()
        {
            if (cam == null) return;
            var rot = Quaternion.Euler(CamPitch, yaw, 0f);
            cam.orthographicSize = ortho;
            cam.transform.rotation = rot;
            cam.transform.position = target - rot * Vector3.forward * CamDistance;
        }

        Vector2Int? MouseCell(Mouse mouse)
        {
            var pp = TouchInput.PointerPosition();
            if (!pp.HasValue || cam == null) return null;
            if (TouchInput.Active && !TouchInput.Down && !TouchInput.TapThisFrame) return null;
            var ray = cam.ScreenPointToRay(pp.Value);
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return null;
            float t = -ray.origin.y / ray.direction.y;
            if (t < 0f) return null;
            var h = ray.origin + ray.direction * t;
            var c = new Vector2Int(Mathf.RoundToInt(h.x / Cell + (N - 1) / 2f), Mathf.RoundToInt(-h.z / Cell + (N - 1) / 2f));
            return c.x >= 0 && c.y >= 0 && c.x < N && c.y < N ? c : (Vector2Int?)null;
        }

        CampBuildingSave BuildingAt(Vector2Int c)
        {
            foreach (var b in Meta.Data.buildings) if (b.x == c.x && b.y == c.y) return b;
            return null;
        }

        bool CanPlaceAt(Vector2Int c) => BuildingAt(c) == null;

        void UpdateOverlays()
        {
            // 호버 칸
            if (hoverCell.HasValue)
            {
                hoverQuad.SetActive(true);
                hoverQuad.transform.position = W(hoverCell.Value) + Vector3.up * 0.04f;
            }
            else hoverQuad.SetActive(false);

            // 선택한 건물
            var sel = selected != null ? Meta.Building(selected) : null;
            if (sel != null && placing == null)
            {
                selectQuad.SetActive(true);
                float pulse = 0.35f + 0.15f * Mathf.Sin(Time.time * 4f);
                selectMat.color = new Color(1f, 0.82f, 0.3f, pulse);
                selectQuad.transform.position = W(new Vector2Int(sel.x, sel.y)) + Vector3.up * 0.05f;
            }
            else selectQuad.SetActive(false);

            // 설치 미리보기 (반투명 실루엣)
            if (placing != null && hoverCell.HasValue)
            {
                var def = CampDefs.Building(placing);
                if (ghost == null || ghostFor != placing)
                {
                    if (ghost != null) Destroy(ghost);
                    ghost = BuildVisual(def, moving ? Meta.Level(placing) : 1, world).gameObject;
                    ghostFor = placing;
                    ghostState = -1;
                }
                bool ok = CanPlaceAt(hoverCell.Value) || (moving && BuildingAt(hoverCell.Value)?.id == placing);
                if (ghostState != (ok ? 1 : 0))
                {
                    ghostState = ok ? 1 : 0;
                    SetGhostMat(ghost, ok ? ghostOkMat : ghostBadMat);
                }
                ghost.SetActive(true);
                ghost.transform.position = W(hoverCell.Value) + Vector3.up * 0.02f;
                if (visuals.TryGetValue(placing, out var v) && moving) v.gameObject.SetActive(false);
            }
            else
            {
                if (ghost != null) ghost.SetActive(false);
                foreach (var v in visuals.Values) if (v != null && !v.gameObject.activeSelf) v.gameObject.SetActive(true);
            }
        }

        void ClickCell(Vector2Int c)
        {
            if (placing != null)
            {
                var def = CampDefs.Building(placing);
                var at = BuildingAt(c);
                if (moving)
                {
                    if (at != null && at.id != placing) { Toast("이미 건물이 있는 칸입니다."); return; }
                    var b = Meta.Building(placing);
                    b.x = c.x; b.y = c.y;
                    Meta.Save();
                    AudioManager.Sfx(Sounds.Click, 0.7f);
                    Toast($"{def.Name}을(를) 옮겼습니다.");
                    selected = placing;
                }
                else
                {
                    if (at != null) { Toast("이미 건물이 있는 칸입니다."); return; }
                    var cost = def.Costs[0];
                    if (!Meta.Pay(cost)) { Toast($"자원이 부족합니다 ({cost})"); return; }
                    Meta.Data.buildings.Add(new CampBuildingSave { id = def.Id, level = 1, x = c.x, y = c.y });
                    Meta.Save();
                    AudioManager.Sfx(Sounds.ChestOpen, 0.8f);
                    Art.Vfx("vfx_dust", W(c), 0.9f, 2f, world);
                    Toast($"{def.Name} 건설 완료! — {def.LevelDesc[1]}");
                    selected = def.Id;
                }
                placing = null;
                moving = false;
                RefreshBuildings();
                return;
            }
            var hit = BuildingAt(c);
            selected = hit?.id;
            if (hit != null) AudioManager.Sfx(Sounds.Click, 0.5f);
        }

        void Upgrade(CampBuildingDef def)
        {
            var b = Meta.Building(def.Id);
            if (b == null) return;
            var cost = CampDefs.NextCost(def, b.level);
            if (!cost.HasValue || b.level >= CampDefs.LevelCap(def)) return;
            if (!Meta.Pay(cost.Value)) { Toast($"자원이 부족합니다 ({cost.Value})"); return; }
            b.level++;
            Meta.Save();
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
            Art.Vfx("vfx_buff", W(new Vector2Int(b.x, b.y)) + Vector3.up * 0.4f, 0.7f, 2f, world);
            Toast($"{def.Name} Lv{b.level}! — {def.LevelDesc[b.level]}");
            RefreshBuildings();
        }

        void Sortie()
        {
            var deck = Meta.DeckOf(Meta.Data.leader);
            var problem = CampDefs.DeckProblem(deck);
            if (problem != null) { Toast("출정할 수 없습니다: " + problem); tab = Tab.Deck; return; }
            Meta.Save();
            RunConfig.Current = RunConfig.FromMeta();
            SaveSystem.PendingLoadSlot = -1;
            AudioManager.Sfx(Sounds.Click);
            SceneLoader.Load(SceneLoader.DungeonScene);
        }

        void Toast(string msg)
        {
            toast = msg;
            toastAt = Time.unscaledTime;
        }

        // ── UI ────────────────────────────────────────────
        bool PointerOverUi()
        {
            var pp = TouchInput.PointerPosition();
            if (!pp.HasValue) return false;
            Vector2 p = pp.Value;
            p.y = Screen.height - p.y;
            p /= scale;
            foreach (var r in blockers) if (r.Contains(p)) return true;
            return false;
        }

        void Block(Rect r)
        {
            if (Event.current.type == EventType.Repaint) blockers.Add(r);
        }

        void InitStyles()
        {
            font = UiTex.KoreanFont;
            if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 16);
            label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, richText = true, wordWrap = false };
            label.normal.textColor = Color.white;
            labelC = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            small = new GUIStyle(label) { fontSize = 13 };
            smallC = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
            smallR = new GUIStyle(small) { alignment = TextAnchor.MiddleRight };
            tiny = new GUIStyle(label) { fontSize = 11 };
            tinyC = new GUIStyle(tiny) { alignment = TextAnchor.MiddleCenter };
            wrap = new GUIStyle(small) { wordWrap = true };
            title = new GUIStyle(label) { fontSize = 19, fontStyle = FontStyle.Bold };
            big = new GUIStyle(labelC) { fontSize = 28, fontStyle = FontStyle.Bold };
        }

        static void Fill(Rect r, Color c) => UiTex.Fill(r, c);

        void Panel(Rect r)
        {
            Fill(r, PanelCol);
            UiTex.Frame(r, new Color(1f, 1f, 1f, 0.08f), 1f);
            Block(r);
        }

        bool Button(Rect r, string text, Color col, bool enabled = true, GUIStyle style = null)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            var c = enabled ? (hover ? col * 1.3f : col) : col * 0.45f;
            c.a = 1f;
            Fill(r, c);
            UiTex.Frame(r, new Color(0f, 0f, 0f, 0.5f), 1f);
            var st = style ?? smallC;
            var old = GUI.color;
            if (!enabled) GUI.color = new Color(old.r, old.g, old.b, old.a * 0.55f);
            GUI.Label(r, text, st);
            GUI.color = old;
            Block(r);
            return enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        void OnGUI()
        {
            if (label == null) InitStyles();
            GUI.depth = 0;
            scale = Mathf.Clamp(Screen.height / RefHeight, 0.6f, 3f);
            vw = Screen.width / scale;
            vh = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            if (Event.current.type == EventType.Repaint) blockers.Clear();
            tip = null;

            bool wasEnabled = GUI.enabled;
            GUI.enabled = !menuOpen;   // 메뉴가 열려 있으면 뒤의 버튼은 눌리지 않게
            DrawWorldLabels();
            DrawTopBar();
            DrawSidePanel();
            DrawSelectedPanel();
            DrawHint();
            DrawToast();
            DrawTouchButtons();
            if (!menuOpen) DrawTip();
            GUI.enabled = wasEnabled;
            if (menuOpen) DrawMenu();
        }

        // ── Esc 메뉴 ──────────────────────────────────────
        enum CampMenuPage { Main, Settings, Achievements, ConfirmTitle, ConfirmQuit }
        bool menuOpen;
        CampMenuPage menuPage;
        Vector2 achScroll;

        void DrawMenu()
        {
            Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.6f));
            Block(new Rect(0, 0, vw, vh));
            float w = menuPage == CampMenuPage.Achievements ? 520f : 400f;
            float h = menuPage switch
            {
                CampMenuPage.Main => 330f,
                CampMenuPage.Settings => 300f,
                CampMenuPage.Achievements => Mathf.Min(560f, vh - 80f),
                _ => 180f,
            };
            var r = new Rect(vw / 2f - w / 2f, vh / 2f - h / 2f, w, h);
            Fill(r, new Color(0.07f, 0.06f, 0.09f, 0.98f));
            Fill(new Rect(r.x, r.y, r.width, 4), GoldCol);
            float x = r.x + 30, y = r.y + 18, bw = w - 60;
            var mainCol = new Color(0.25f, 0.28f, 0.38f);
            var back = new Color(0.3f, 0.3f, 0.35f);
            switch (menuPage)
            {
                case CampMenuPage.Main:
                    UiTex.Shadow(new Rect(r.x, y, w, 34), "메뉴", big, GoldCol);
                    y += 52;
                    if (Button(new Rect(x, y, bw, 36), "계속하기  [Esc]", new Color(0.25f, 0.45f, 0.8f), true, labelC)) menuOpen = false;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "설정 / 오디오", mainCol, true, labelC)) menuPage = CampMenuPage.Settings;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), $"업적  <color=#ffd34d>{Achievements.UnlockedCount}/{Achievements.All.Length}</color>", mainCol, true, labelC)) menuPage = CampMenuPage.Achievements;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "타이틀 화면으로", new Color(0.35f, 0.28f, 0.22f), true, labelC)) menuPage = CampMenuPage.ConfirmTitle;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "바탕화면으로 (게임 종료)", new Color(0.5f, 0.22f, 0.2f), true, labelC)) menuPage = CampMenuPage.ConfirmQuit;
                    break;

                case CampMenuPage.Settings:
                    UiTex.Shadow(new Rect(r.x, y, w, 30), "설정 / 오디오", title, GoldCol);
                    y += 46;
                    AudioManager.MasterVolume = MenuSlider(new Rect(x, y, bw, 28), "전체 음량", AudioManager.MasterVolume); y += 40;
                    AudioManager.BgmVolume = MenuSlider(new Rect(x, y, bw, 28), "배경음", AudioManager.BgmVolume); y += 40;
                    AudioManager.SfxVolume = MenuSlider(new Rect(x, y, bw, 28), "효과음", AudioManager.SfxVolume); y += 40;
                    GUI.Label(new Rect(x, y, bw, 20), "<color=#888888>전투 관련 설정은 던전 안의 Esc 메뉴에 있습니다.</color>", small);
                    if (Button(new Rect(x, r.yMax - 46, bw, 32), "뒤로", back)) { PlayerPrefs.Save(); menuPage = CampMenuPage.Main; }
                    break;

                case CampMenuPage.Achievements:
                {
                    UiTex.Shadow(new Rect(r.x, y, w, 30), $"업적  {Achievements.UnlockedCount}/{Achievements.All.Length}", title, GoldCol);
                    y += 40;
                    var area = new Rect(x, y, bw, r.yMax - 60 - y);
                    var view = new Rect(0, 0, bw - 18, Achievements.All.Length * 46);
                    achScroll = GUI.BeginScrollView(area, achScroll, view);
                    for (int i = 0; i < Achievements.All.Length; i++)
                    {
                        var a = Achievements.All[i];
                        bool has = Achievements.Has(a.Id);
                        var row = new Rect(0, i * 46, view.width, 42);
                        Fill(row, has ? new Color(0.28f, 0.24f, 0.1f) : new Color(0.13f, 0.13f, 0.16f));
                        if (has) Fill(new Rect(row.x, row.y, 4, row.height), GoldCol);
                        GUI.Label(new Rect(row.x + 12, row.y + 3, row.width - 20, 20), has ? $"<color=#ffd34d><b>{a.Name}</b></color>" : $"<color=#888888><b>{a.Name}</b></color>", small);
                        GUI.Label(new Rect(row.x + 12, row.y + 21, row.width - 20, 18), $"<color={(has ? "#dddddd" : "#777777")}>{a.Desc}</color>", tiny);
                    }
                    GUI.EndScrollView();
                    if (Button(new Rect(x, r.yMax - 46, bw, 32), "뒤로", back)) menuPage = CampMenuPage.Main;
                    break;
                }

                default:
                {
                    bool quit = menuPage == CampMenuPage.ConfirmQuit;
                    UiTex.Shadow(new Rect(r.x, y + 10, w, 30), quit ? "게임을 종료할까요?" : "타이틀 화면으로 돌아갈까요?", labelC, Color.white);
                    GUI.Label(new Rect(r.x, y + 42, w, 20), "<color=#aaaaaa>캠프 진행은 자동으로 저장되어 있습니다.</color>", smallC);
                    float hb = (bw - 10) / 2f;
                    if (Button(new Rect(x, r.yMax - 56, hb, 36), "예", new Color(0.55f, 0.25f, 0.2f), true, labelC))
                    {
                        Meta.Save();
                        PlayerPrefs.Save();
                        menuOpen = false;
                        menuPage = CampMenuPage.Main;
                        if (quit)
                        {
#if UNITY_EDITOR
                            UnityEditor.EditorApplication.isPlaying = false;
#else
                            Application.Quit();
#endif
                        }
                        else SceneLoader.Load(SceneLoader.TitleScene);
                    }
                    if (Button(new Rect(x + hb + 10, r.yMax - 56, hb, 36), "아니요", back, true, labelC)) menuPage = CampMenuPage.Main;
                    break;
                }
            }
        }

        float MenuSlider(Rect r, string name, float v)
        {
            GUI.Label(new Rect(r.x, r.y + 4, 110, 20), name, small);
            var bar = new Rect(r.x + 110, r.y + 10, r.width - 170, 8);
            Fill(bar, new Color(0.2f, 0.2f, 0.25f));
            Fill(new Rect(bar.x, bar.y, bar.width * v, bar.height), GoldCol);
            Fill(new Rect(bar.x + bar.width * v - 4, bar.y - 5, 8, 18), Color.white);
            GUI.Label(new Rect(r.xMax - 50, r.y + 4, 50, 20), $"{Mathf.RoundToInt(v * 100)}%", smallR);
            var e = Event.current;
            var hit = new Rect(bar.x - 6, r.y, bar.width + 12, r.height);
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && hit.Contains(e.mousePosition))
            {
                v = Mathf.Clamp01((e.mousePosition.x - bar.x) / bar.width);
                e.Use();
            }
            return v;
        }

        void DrawWorldLabels()
        {
            if (cam == null) return;
            foreach (var b in Meta.Data.buildings)
            {
                var def = CampDefs.Building(b.id);
                if (def == null) continue;
                var sp = cam.WorldToScreenPoint(W(new Vector2Int(b.x, b.y)) + Vector3.up * (def.Height * (1f + 0.12f * (b.level - 1)) + 0.7f));
                if (sp.z < 0) continue;
                var g = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
                var r = new Rect(g.x - 70, g.y - 10, 140, 20);
                string lv = def.Fixed ? $"Lv{b.level}" : $"Lv{b.level}/{def.MaxLevel}";
                Fill(new Rect(r.x + 22, r.y + 1, r.width - 44, r.height - 2), new Color(0f, 0f, 0f, selected == b.id ? 0.75f : 0.5f));
                UiTex.Shadow(r, $"{def.Name} <color=#ffd34d>{lv}</color>", tinyC, Color.white);
            }
        }

        void DrawTopBar()
        {
            var r = new Rect(0, 0, vw, 46);
            Panel(r);
            var d = Meta.Data;
            GUI.Label(new Rect(16, 10, 400, 26), $"<b>캠프</b>   <color=#aaaaaa>출정 {d.runs}회 · 클리어 {d.wins}회</color>", title);
            GUI.Label(new Rect(330, 13, 420, 22),
                $"<color=#{ColorUtility.ToHtmlStringRGB(WoodCol)}>목재 {d.wood}</color>    <color=#{ColorUtility.ToHtmlStringRGB(StoneCol)}>석재 {d.stone}</color>    <color=#{ColorUtility.ToHtmlStringRGB(CrystalCol)}>마정석 {d.crystal}</color>", label);
            var l = CampDefs.Leader(d.leader);
            var deck = Meta.DeckOf(d.leader);
            var problem = CampDefs.DeckProblem(deck);
            var go = new Rect(vw - 200, 6, 188, 34);
            if (Button(go, problem == null ? "<b>출정  ▶</b>" : "<b>출정  ▶</b> <size=11>(덱 확인)</size>", problem == null ? new Color(0.65f, 0.35f, 0.15f) : new Color(0.4f, 0.3f, 0.25f), true, labelC))
                Sortie();
            if (go.Contains(Event.current.mousePosition))
                tip = problem == null ? $"{l?.Title} {l?.Name}의 덱({deck.Count}장)으로 새 던전에 들어갑니다." : $"<color=#ff9a7a>{problem}</color>";
            // 난이도 (보통 / 어려움: 다운잼 유지비). 다음 난이도는 지금 난이도를 클리어해야 열린다
            var diff = new Rect(vw - 432, 6, 110, 34);
            bool hard = d.difficulty == 1;
            bool hardOpen = Meta.DifficultyUnlocked(1);
            string diffLabel = hard ? "<b><color=#ff9a7a>어려움</color></b>" : hardOpen ? "<b>보통</b>" : "<b>보통</b> <size=10>(어려움 잠김)</size>";
            if (Button(diff, diffLabel, hard ? new Color(0.45f, 0.18f, 0.2f) : new Color(0.22f, 0.3f, 0.28f), true, labelC))
            {
                int next = hard ? 0 : 1;
                if (!Meta.DifficultyUnlocked(next)) Toast($"어려움은 잠겨 있습니다 — 먼저 {Meta.DifficultyNames[next - 1]} 난이도로 던전을 클리어하세요.");
                else
                {
                    d.difficulty = next;
                    Meta.Save();
                    Toast(d.difficulty == 1 ? "난이도 어려움: 유닛과 건물이 매 턴 다운잼(유지비)을 먹습니다." : "난이도 보통: 유지비 없이 진행합니다.");
                }
            }
            if (diff.Contains(Event.current.mousePosition))
                tip = "난이도 (클릭해서 바꾸기)\n<b>보통</b>: 유지비 없음\n<b>어려움</b>: 다운잼 유지비 — 유닛·건물이 매 턴 다운잼을 먹고, 못 먹으면 5턴 뒤부터 굶주려 약해집니다." +
                      (hardOpen ? "" : "\n<color=#ff9a7a>[잠김] 어려움: 보통 난이도를 한 번 클리어하면 열립니다.</color>");
            // 다음 던전 구성 (단층 / 다층)
            var nextR = new Rect(vw - 800, 13, 170, 22);
            string layout = d.nextFloors > 1 ? $"<color=#9fd8ff>▤ 다층 {d.nextFloors}층</color>" : "<color=#cfcfcf>▭ 단층</color>";
            GUI.Label(nextR, $"<color=#aaaaaa>다음 던전</color> <b>{layout}</b>", smallR);
            if (nextR.Contains(Event.current.mousePosition))
                tip = d.nextFloors > 1
                    ? $"다음 던전은 <b>{d.nextFloors}층</b>짜리 다층 던전입니다.\n층 하나가 작은 대신 계단으로 오르내립니다. 본진과 오크 족장은 무작위 층(같은 층일 수도).\n본진 층에서 멀수록 적이 강하고, 뚫린 층으로 뛰어내리거나 큰 범위 스킬이 위아래 층에 닿습니다."
                    : "다음 던전은 <b>단층</b> 던전입니다 (넓은 한 층).";
            if (Button(new Rect(vw - 316, 6, 106, 34), "타이틀", new Color(0.3f, 0.28f, 0.35f)))
            {
                Meta.Save();
                SceneLoader.Load(SceneLoader.TitleScene);
            }
            if (l != null) GUI.Label(new Rect(vw - 620, 13, 300, 22), $"<color=#aaaaaa>지도자</color> <b>{l.Title} {l.Name}</b>", smallR);
        }

        // ── 왼쪽 패널 (탭) ────────────────────────────────
        void DrawSidePanel()
        {
            var r = new Rect(10, 54, 400, vh - 54 - 46);
            Panel(r);
            string[] names = { "건설", "지도자", "덱", "아이템" };
            float tw = (r.width - 24) / 4f;
            for (int i = 0; i < 4; i++)
            {
                var tr = new Rect(r.x + 12 + i * tw, r.y + 10, tw - 4, 32);
                bool on = (int)tab == i;
                if (Button(tr, on ? $"<b>{names[i]}</b>" : names[i], on ? new Color(0.45f, 0.32f, 0.15f) : new Color(0.2f, 0.2f, 0.26f), true, labelC))
                {
                    tab = (Tab)i;
                    AudioManager.Sfx(Sounds.Click, 0.4f);
                }
            }
            var body = new Rect(r.x + 12, r.y + 52, r.width - 24, r.height - 62);
            switch (tab)
            {
                case Tab.Build: DrawBuildTab(body); break;
                case Tab.Leader: DrawLeaderTab(body); break;
                case Tab.Items: DrawItemTab(body); break;
                default: DrawDeckTab(body); break;
            }
        }

        string CostText(Cost c)
        {
            var parts = new List<string>();
            string Col(int have, int need, Color col, string name) =>
                $"<color=#{(have >= need ? ColorUtility.ToHtmlStringRGB(col) : "ff6a5a")}>{name} {need}</color>";
            if (c.Wood > 0) parts.Add(Col(Meta.Data.wood, c.Wood, WoodCol, "목재"));
            if (c.Stone > 0) parts.Add(Col(Meta.Data.stone, c.Stone, StoneCol, "석재"));
            if (c.Crystal > 0) parts.Add(Col(Meta.Data.crystal, c.Crystal, CrystalCol, "마정석"));
            return parts.Count > 0 ? string.Join(" · ", parts) : "무료";
        }

        void DrawBuildTab(Rect r)
        {
            GUI.Label(new Rect(r.x, r.y, r.width, 36), "<color=#bbbbbb>빈 칸에 건물을 짓고, 지은 건물을 클릭해 강화하세요. 모닥불 레벨까지만 강화할 수 있습니다.</color>", wrap);
            float rowH = 74f;
            var list = CampDefs.Buildings;
            var area = new Rect(r.x, r.y + 42, r.width, r.height - 42);
            var view = new Rect(0, 0, r.width - 16, list.Count * (rowH + 6));
            buildScroll = GUI.BeginScrollView(area, buildScroll, view);
            for (int i = 0; i < list.Count; i++)
            {
                var def = list[i];
                int lv = Meta.Level(def.Id);
                var row = new Rect(0, i * (rowH + 6), view.width, rowH);
                bool sel = selected == def.Id || placing == def.Id;
                Fill(row, sel ? new Color(0.3f, 0.24f, 0.12f) : new Color(0.13f, 0.13f, 0.17f));
                if (def.DungeonHelper) Fill(new Rect(row.x, row.y, 3, row.height), new Color(0.45f, 0.85f, 0.45f));
                string lvText = lv > 0 ? $"<color=#ffd34d>Lv{lv}/{def.MaxLevel}</color>" : "<color=#888888>미건설</color>";
                GUI.Label(new Rect(row.x + 10, row.y + 4, row.width - 120, 22), $"<b>{def.Name}</b>  {lvText}{(def.DungeonHelper ? "  <color=#8fe08f><size=11>던전 지원</size></color>" : "")}", small);
                string effect = lv > 0 ? def.LevelDesc[lv] : def.Desc;
                GUI.Label(new Rect(row.x + 10, row.y + 24, row.width - 124, 46), $"<color=#bbbbbb><size=11>{effect}</size></color>", wrap);
                var btn = new Rect(row.xMax - 108, row.y + 8, 100, 58);
                if (lv == 0)
                {
                    var cost = def.Costs[0];
                    bool can = Meta.CanAfford(cost);
                    if (Button(btn, $"건설\n<size=10>{CostText(cost)}</size>", new Color(0.25f, 0.42f, 0.28f), can, tinyC))
                    {
                        placing = def.Id; moving = false; selected = null;
                        Toast($"{def.Name}: 부지의 빈 칸을 클릭하세요. (우클릭/Esc 취소)");
                    }
                }
                else if (Button(btn, "선택", new Color(0.25f, 0.3f, 0.42f), true, smallC)) { selected = def.Id; placing = null; FocusBuilding(def.Id); }
                if (row.Contains(Event.current.mousePosition) && lv > 0 && lv < def.MaxLevel) tip = $"다음 Lv{lv + 1}: {def.LevelDesc[lv + 1]}";
            }
            GUI.EndScrollView();
        }

        void FocusBuilding(string id)
        {
            var b = Meta.Building(id);
            if (b != null) target = W(new Vector2Int(b.x, b.y));
        }

        void DrawLeaderTab(Rect r)
        {
            GUI.Label(new Rect(r.x, r.y, r.width, 36), "<color=#bbbbbb>지도자마다 고유 효과와 덱이 다릅니다. 지휘 막사를 지어 새 지도자를 맞이하세요.</color>", wrap);
            float y = r.y + 42, h = 118f;
            foreach (var l in CampDefs.Leaders)
            {
                bool unlocked = CampDefs.LeaderUnlocked(l);
                bool cur = Meta.Data.leader == l.Id;
                var row = new Rect(r.x, y, r.width, h);
                Fill(row, cur ? new Color(0.3f, 0.24f, 0.12f) : new Color(0.13f, 0.13f, 0.17f));
                Fill(new Rect(row.x, row.y, 4, row.height), cur ? GoldCol : l.Color * (unlocked ? 0.8f : 0.3f));
                var art = new Rect(row.x + 10, row.y + 10, 120, 80);
                Fill(art, l.Color * 0.2f);
                var tex = Database.Cards.TryGetValue(l.PortraitCard, out var pc) ? CardPortraits.Get(pc) : null;
                if (tex != null)
                {
                    var old = GUI.color;
                    if (!unlocked) GUI.color = new Color(0.25f, 0.25f, 0.25f, 1f);
                    GUI.DrawTexture(art, tex, ScaleMode.StretchToFill, false);
                    GUI.color = old;
                }
                UiTex.Frame(art, new Color(0, 0, 0, 0.8f), 1f);
                float tx = art.xMax + 10, tw = row.xMax - tx - 8;
                GUI.Label(new Rect(tx, row.y + 6, tw, 22), $"<b>{l.Name}</b>  <color=#{ColorUtility.ToHtmlStringRGB(l.Color)}>{l.Title}</color>", label);
                GUI.Label(new Rect(tx, row.y + 28, tw, 36), $"<color=#ffd890>{l.Passive}</color>", wrap);
                var deckIds = new List<string>();
                foreach (var id in l.Pool) if (Database.Cards.TryGetValue(id, out var c) && c.Type == CardType.Unit) deckIds.Add(c.Name);
                GUI.Label(new Rect(tx, row.y + 62, tw, 30), $"<color=#999999><size=11>유닛: {string.Join(", ", deckIds)}</size></color>", wrap);
                var btn = new Rect(tx, row.yMax - 26, tw, 22);
                if (!unlocked) GUI.Label(btn, $"<color=#ff9a7a>잠김 — 지휘 막사 Lv{l.UnlockLevel} 필요</color>", small);
                else if (cur) GUI.Label(btn, "<color=#ffd34d>● 출정할 지도자</color>", small);
                else if (Button(new Rect(btn.x, btn.y - 2, 120, 24), "이 지도자로", new Color(0.3f, 0.38f, 0.5f), true, smallC))
                {
                    Meta.Data.leader = l.Id;
                    Meta.DeckOf(l.Id);
                    Meta.Save();
                    AudioManager.Sfx(Sounds.Click, 0.6f);
                    Toast($"{l.Title} {l.Name}이(가) 출정을 준비합니다.");
                }
                y += h + 8;
            }
        }

        void DrawDeckTab(Rect r)
        {
            var l = CampDefs.Leader(Meta.Data.leader);
            if (l == null) return;
            var deck = Meta.DeckOf(l.Id);
            int value = CampDefs.DeckValue(deck);
            string problem = CampDefs.DeckProblem(deck);
            Color ok = new Color(0.6f, 0.95f, 0.6f), bad = new Color(1f, 0.5f, 0.4f);
            string cardsCol = ColorUtility.ToHtmlStringRGB(deck.Count >= CampDefs.MinCards && deck.Count <= CampDefs.MaxCards ? ok : bad);
            string valCol = ColorUtility.ToHtmlStringRGB(value >= CampDefs.MinValue && value <= CampDefs.MaxValue ? ok : bad);
            GUI.Label(new Rect(r.x, r.y, r.width, 22), $"<b>{l.Title} {l.Name}의 덱</b>", label);
            GUI.Label(new Rect(r.x, r.y + 22, r.width, 20),
                $"카드 <color=#{cardsCol}>{deck.Count}</color> / 최대 {CampDefs.MaxCards}장   ·   가치 <color=#{valCol}>{value}</color>  (최소 {CampDefs.MinValue} ~ 최대 {CampDefs.MaxValue})", small);
            // 가치 막대
            var bar = new Rect(r.x, r.y + 44, r.width, 8);
            Fill(bar, new Color(0.1f, 0.1f, 0.12f));
            float max = CampDefs.MaxValue * 1.15f;
            Fill(new Rect(bar.x + bar.width * CampDefs.MinValue / max, bar.y, bar.width * (CampDefs.MaxValue - CampDefs.MinValue) / max, bar.height), new Color(0.25f, 0.4f, 0.25f));
            Fill(new Rect(bar.x, bar.y + 2, bar.width * Mathf.Min(1f, value / max), 4), problem == null ? ok : bad);
            GUI.Label(new Rect(r.x, r.y + 54, r.width, 20), problem == null ? "<color=#9fe89f>출정 가능</color>" : $"<color=#ff9a7a>{problem}</color>", small);

            float rowH = 50f;
            var pool = l.Pool;
            var area = new Rect(r.x, r.y + 78, r.width, r.height - 78 - 64);
            var view = new Rect(0, 0, r.width - 16, pool.Length * (rowH + 4));
            deckScroll = GUI.BeginScrollView(area, deckScroll, view);
            for (int i = 0; i < pool.Length; i++)
            {
                if (!Database.Cards.TryGetValue(pool[i], out var c)) continue;
                int count = 0;
                foreach (var id in deck) if (id == c.Id) count++;
                var row = new Rect(0, i * (rowH + 4), view.width, rowH);
                Fill(row, count > 0 ? new Color(0.17f, 0.2f, 0.16f) : new Color(0.12f, 0.12f, 0.15f));
                Fill(new Rect(row.x, row.y, 3, row.height), TypeColor(c.Type));
                var art = new Rect(row.x + 8, row.y + 5, 60, 40);
                Fill(art, TypeColor(c.Type) * 0.25f);
                var tex = CardPortraits.Get(c);
                if (tex != null) GUI.DrawTexture(art, tex, ScaleMode.StretchToFill, false);
                string req = c.RequiresTag != null ? $" <color=#ffcc66><size=10>★{(c.RequiresTag == "hall" ? "전당 필요" : "마법탑 필요")}</size></color>" : "";
                string uniq = c.Type == CardType.Building && Database.Unit(c.Ref) != null && Database.Unit(c.Ref).UniqueBuilding ? " <color=#aaaaaa><size=10>맵에 1개</size></color>" : "";
                GUI.Label(new Rect(art.xMax + 8, row.y + 4, 200, 20), $"<b>{c.Name}</b>{req}{uniq}", small);
                GUI.Label(new Rect(art.xMax + 8, row.y + 25, 200, 20),
                    $"<color=#aaaaaa>{TypeName(c.Type)} · 비용 {c.Cost}</color>  <color=#ffd34d>가치 {c.Value}</color>", tiny);
                if (row.Contains(Event.current.mousePosition)) tip = $"<b>{c.Name}</b>\n{Database.CardDesc(c)}";

                var minus = new Rect(row.xMax - 108, row.y + 11, 28, 28);
                var plus = new Rect(row.xMax - 36, row.y + 11, 28, 28);
                GUI.Label(new Rect(minus.xMax, row.y + 11, plus.x - minus.xMax, 28), count > 0 ? $"<b>x{count}</b>" : "<color=#666666>x0</color>", labelC);
                if (Button(minus, "-", new Color(0.45f, 0.25f, 0.22f), count > 0, labelC))
                {
                    deck.Remove(c.Id);
                    Meta.Save();
                    AudioManager.Sfx(Sounds.Click, 0.4f);
                }
                bool canAdd = count < CampDefs.MaxCopies && deck.Count < CampDefs.MaxCards && value + c.Value <= CampDefs.MaxValue;
                if (Button(plus, "+", new Color(0.25f, 0.45f, 0.28f), canAdd, labelC))
                {
                    deck.Add(c.Id);
                    Meta.Save();
                    AudioManager.Sfx(Sounds.CardDraw, 0.5f);
                }
            }
            GUI.EndScrollView();

            float by = r.yMax - 58;
            if (Button(new Rect(r.x, by, 130, 26), "기본 덱으로", new Color(0.3f, 0.3f, 0.36f)))
            {
                Meta.ResetDeck(l.Id);
                Meta.Save();
                Toast("기본 덱으로 되돌렸습니다.");
            }
            int luck = Meta.Level("training");
            var gp = new List<string>();
            for (int g = 0; g < Grades.Count; g++) gp.Add($"{Grades.Tag(g)} {Grades.ChancePct(g, luck)}%");
            GUI.Label(new Rect(r.x, by + 30, r.width, 22), $"<size=11>유닛 등급 확률 (훈련장 Lv{luck}):  {string.Join(" · ", gp)}</size>", small);
        }

        Vector2 itemScroll;

        /// <summary>아이템 탭: 아이템 카드 확률과 아이템마다 나오는 정도(가중치)를 정한다. 유닛·스킬·건물 카드와 따로 적용.</summary>
        void DrawItemTab(Rect r)
        {
            GUI.Label(new Rect(r.x, r.y, r.width, 40), "<color=#bbbbbb>던전에서 카드를 얻을 때(처치 · 상자 · 둥지 · 퀘스트) 아래 확률로 아이템 카드가 대신 나옵니다. 아이템마다 나오는 정도를 고르세요 (0 = 안 나옴).</color>", wrap);
            float y = r.y + 46;
            int share = Meta.ItemShare;
            GUI.Label(new Rect(r.x, y + 4, 200, 22), $"<b>아이템 카드 확률</b>  <color=#ffd34d>{share}%</color>", small);
            if (Button(new Rect(r.xMax - 92, y, 40, 28), "-", new Color(0.45f, 0.25f, 0.22f), share > 0, labelC)) { Meta.ItemShare = share - 2; Meta.Save(); }
            if (Button(new Rect(r.xMax - 46, y, 40, 28), "+", new Color(0.25f, 0.45f, 0.28f), share < 50, labelC)) { Meta.ItemShare = share + 2; Meta.Save(); }
            y += 38;
            float total = 0f;
            foreach (var it in ItemDb.List) total += Meta.ItemWeight(it.Id) * it.Weight;
            float rowH = 46f;
            var area = new Rect(r.x, y, r.width, r.yMax - y - 10);
            var view = new Rect(0, 0, r.width - 16, ItemDb.List.Count * (rowH + 4));
            itemScroll = GUI.BeginScrollView(area, itemScroll, view);
            for (int i = 0; i < ItemDb.List.Count; i++)
            {
                var it = ItemDb.List[i];
                int step = Meta.ItemWeightStep(it.Id);
                float pct = total > 0f ? Meta.ItemWeight(it.Id) * it.Weight / total * share : 0f;
                var row = new Rect(0, i * (rowH + 4), view.width, rowH);
                Fill(row, step > 0 ? new Color(0.17f, 0.17f, 0.2f) : new Color(0.1f, 0.1f, 0.12f));
                Fill(new Rect(row.x, row.y, 4, row.height), it.Color);
                GUI.Label(new Rect(row.x + 10, row.y + 3, 220, 20), $"<b>{it.Name}</b>  <color=#aaaaaa><size=10>{ItemDb.KindName(it.Kind)}</size></color>", small);
                GUI.Label(new Rect(row.x + 10, row.y + 23, 230, 20), $"<color=#aaaaaa>{it.Desc}</color>", tiny);
                if (row.Contains(Event.current.mousePosition)) tip = ItemDb.FullDesc(it) + $"\n\n카드 1장당 이 아이템이 나올 확률 약 {pct:0.0}%";
                var minus = new Rect(row.xMax - 112, row.y + 9, 28, 28);
                var plus = new Rect(row.xMax - 32, row.y + 9, 28, 28);
                GUI.Label(new Rect(minus.xMax, row.y + 4, plus.x - minus.xMax, 20), step == 0 ? "<color=#666666>안 나옴</color>" : new string('●', step) + $"<color=#555555>{new string('●', 5 - step)}</color>", tinyC);
                GUI.Label(new Rect(minus.xMax, row.y + 22, plus.x - minus.xMax, 20), $"<color=#ffd34d>{pct:0.0}%</color>", tinyC);
                if (Button(minus, "-", new Color(0.45f, 0.25f, 0.22f), step > 0, labelC)) { Meta.SetItemWeight(it.Id, step - 1); Meta.Save(); }
                if (Button(plus, "+", new Color(0.25f, 0.45f, 0.28f), step < 5, labelC)) { Meta.SetItemWeight(it.Id, step + 1); Meta.Save(); }
            }
            GUI.EndScrollView();
        }

        static Color TypeColor(CardType t) => t == CardType.Unit ? new Color(0.22f, 0.42f, 0.85f) : t == CardType.Building ? new Color(0.78f, 0.5f, 0.18f) : new Color(0.58f, 0.3f, 0.82f);
        static string TypeName(CardType t) => t == CardType.Unit ? "유닛" : t == CardType.Building ? "건물" : "스킬";

        // ── 오른쪽: 선택한 건물 ───────────────────────────
        void DrawSelectedPanel()
        {
            if (selected == null || placing != null) return;
            var def = CampDefs.Building(selected);
            var b = Meta.Building(selected);
            if (def == null || b == null) { selected = null; return; }
            var r = new Rect(vw - 350, 54, 340, 300);
            Panel(r);
            float x = r.x + 14, y = r.y + 10, w = r.width - 28;
            GUI.Label(new Rect(x, y, w, 26), $"<b>{def.Name}</b>  <color=#ffd34d>Lv{b.level}/{def.MaxLevel}</color>", title);
            y += 30;
            float dh = wrap.CalcHeight(new GUIContent(def.Desc), w);
            GUI.Label(new Rect(x, y, w, dh), $"<color=#bbbbbb>{def.Desc}</color>", wrap);
            y += dh + 8;
            for (int lv = 1; lv <= def.MaxLevel; lv++)
            {
                string mark = lv <= b.level ? "<color=#9fe89f>●</color>" : "<color=#666666>○</color>";
                string col = lv == b.level ? "#ffffff" : lv < b.level ? "#9a9a9a" : "#777777";
                GUI.Label(new Rect(x, y, w, 20), $"{mark} <color={col}>Lv{lv}: {def.LevelDesc[lv]}</color>", small);
                y += 20;
            }
            y += 8;
            int cap = CampDefs.LevelCap(def);
            var cost = CampDefs.NextCost(def, b.level);
            if (cost.HasValue)
            {
                bool capped = b.level >= cap;
                bool can = !capped && Meta.CanAfford(cost.Value);
                if (Button(new Rect(x, y, w, 44), capped ? $"강화 불가\n<size=11>모닥불 Lv{b.level + 1} 필요</size>" : $"Lv{b.level + 1}로 강화\n<size=11>{CostText(cost.Value)}</size>",
                    new Color(0.55f, 0.38f, 0.15f), can, smallC))
                    Upgrade(def);
                y += 50;
            }
            else
            {
                GUI.Label(new Rect(x, y, w, 24), "<color=#ffd34d>최대 레벨</color>", smallC);
                y += 30;
            }
            if (!def.Fixed && Button(new Rect(x, y, w, 30), "옮기기", new Color(0.25f, 0.3f, 0.4f)))
            {
                placing = def.Id;
                moving = true;
                Toast($"{def.Name}: 옮길 칸을 클릭하세요. (우클릭/Esc 취소)");
            }
            y += 36;
            r.height = y - r.y;
        }

        void DrawHint()
        {
            var r = new Rect(420, vh - 40, vw - 430, 30);
            string text = placing != null
                ? (moving ? "옮길 칸을 클릭하세요" : "지을 빈 칸을 클릭하세요") + " · 우클릭/Esc 취소"
                : "건물 클릭: 선택/강화 · WASD 이동 · 휠 확대 · Z/C 회전";
            UiTex.Shadow(r, $"<color=#cccccc>{text}</color>", smallC, Color.white);
        }

        void DrawToast()
        {
            float t = Time.unscaledTime - toastAt;
            if (string.IsNullOrEmpty(toast) || t > 3.5f) return;
            float a = t > 2.8f ? (3.5f - t) / 0.7f : 1f;
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, a);
            var size = label.CalcSize(new GUIContent(toast));
            float w = Mathf.Min(vw - 40, size.x + 40);
            var r = new Rect((vw - w) / 2f + 200f, 60, w, 34);
            if (r.xMax > vw - 10) r.x = vw - 10 - w;
            Fill(r, new Color(0.05f, 0.05f, 0.07f, 0.9f));
            Fill(new Rect(r.x, r.yMax - 2, r.width, 2), GoldCol);
            GUI.Label(r, toast, labelC);
            GUI.color = old;
        }

        void DrawTip()
        {
            if (string.IsNullOrEmpty(tip)) return;
            var mp = Event.current.mousePosition;
            float maxW = 320f;
            var size = small.CalcSize(new GUIContent(tip));
            float tw = Mathf.Min(maxW, size.x + 4);
            float th = size.x + 4 > maxW ? wrap.CalcHeight(new GUIContent(tip), tw) : size.y;
            var r = new Rect(mp.x + 16, mp.y + 14, tw + 18, th + 10);
            if (r.xMax > vw) r.x = vw - r.width;
            if (r.yMax > vh) r.y = vh - r.height;
            Fill(r, new Color(0, 0, 0, 0.9f));
            GUI.Label(new Rect(r.x + 9, r.y + 5, tw, th), tip, size.x + 4 > maxW ? wrap : small);
        }
    }
}
