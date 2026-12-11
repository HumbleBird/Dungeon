using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 한 유닛의 주사위 굴림 연출. 던진 자리(월드 좌표)에 남고, 유닛이 움직여도 따라가지 않는다.
    /// </summary>
    public class DiceRollFx
    {
        public Unit Unit;
        public Vector3 Anchor;            // 던진 자리 (월드)
        public bool Enemy;
        public int Count, Sides, Cap, Bonus;
        public int[] Faces;
        public int Raw, Value;
        public float Start, LandAt, Until;
        public bool Rolling => Time.time < LandAt;

        internal Transform Rig;
        internal RenderTexture Rt;
        internal readonly List<Die3D> Dice = new List<Die3D>();
        internal float Ortho;
        internal Vector3 Center;
    }

    internal class Die3D
    {
        public Transform T;
        public Quaternion Final;
        public Vector3 Axis;
        public float Spin, Delay;
        public Vector3 From, To;
    }

    /// <summary>
    /// 3D 주사위. 면마다 숫자가 그려진 다면체(d2 동전 ~ d20)를 코드로 만들어, 화면 밖의 작은 무대에서 굴리고
    /// 렌더 텍스처로 찍어 HUD의 '던진 자리'에 그린다 (ProPixelizer 저해상도에 뭉개지지 않게).
    /// 마지막 면은 카메라 쪽을 대략 향하되 각도가 조금씩 틀어진다 (뒤집혀 안 보이는 일은 없음).
    /// </summary>
    public class DiceTray : MonoBehaviour
    {
        public const int Layer = 30;
        const float PixelsPerUnit = 40f;
        static readonly Color KeyColor = new Color(1f, 0f, 1f, 1f);

        public readonly List<DiceRollFx> Active = new List<DiceRollFx>();
        public Material KeyMaterial { get; private set; }

        Camera cam;
        Transform stage;
        Material playerMat, enemyMat;
        Texture2D atlas;
        int slot;
        readonly Dictionary<int, Shape> shapes = new Dictionary<int, Shape>();
        readonly Stack<RenderTexture> rtPool = new Stack<RenderTexture>();

        /// <summary>메인 카메라 방향 (주사위 무대 카메라가 같은 각도로 찍는다).</summary>
        public Quaternion ViewRotation = Quaternion.Euler(45f, 45f, 0f);

        void Awake()
        {
            stage = new GameObject("DiceStage").transform;
            stage.SetParent(transform, false);
            stage.position = new Vector3(4000f, 4000f, 4000f);

            var camGo = new GameObject("DiceCamera");
            camGo.transform.SetParent(stage, false);
            cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 60f;
            cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
            if (data != null) { data.renderPostProcessing = false; data.renderShadows = false; }

            var keyShader = Resources.Load<Shader>("DungeonDice/Shaders/DDChromaKey");
            if (keyShader != null && keyShader.isSupported) KeyMaterial = new Material(keyShader);
            cam.backgroundColor = KeyMaterial != null ? KeyColor : new Color(0.06f, 0.05f, 0.08f, 1f);

            atlas = BuildAtlas();
            var dieShader = Resources.Load<Shader>("DungeonDice/Shaders/DDDie");
            if (dieShader == null || !dieShader.isSupported) dieShader = Shader.Find("Universal Render Pipeline/Unlit");
            playerMat = MakeMat(dieShader, new Color(0.96f, 0.94f, 0.86f), new Color(0.12f, 0.1f, 0.1f), new Color(0.62f, 0.58f, 0.52f));
            enemyMat = MakeMat(dieShader, new Color(0.62f, 0.12f, 0.12f), new Color(1f, 0.95f, 0.85f), new Color(0.35f, 0.05f, 0.06f));
        }

        Material MakeMat(Shader sh, Color body, Color pip, Color edge)
        {
            var m = new Material(sh);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", atlas);
            if (m.HasProperty("_Cells")) m.SetFloat("_Cells", AtlasCells);
            if (m.HasProperty("_BodyColor")) m.SetColor("_BodyColor", body);
            if (m.HasProperty("_PipColor")) m.SetColor("_PipColor", pip);
            if (m.HasProperty("_EdgeColor")) m.SetColor("_EdgeColor", edge);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", body);
            return m;
        }

        void OnDestroy()
        {
            foreach (var r in Active) ReleaseRoll(r);
            while (rtPool.Count > 0) { var rt = rtPool.Pop(); if (rt != null) rt.Release(); }
        }

        // ── 굴리기 ────────────────────────────────────────
        /// <summary>눈(faces)이 이미 정해진 굴림을 시작한다. duration 뒤에 멈추고 hold초 동안 보인다.</summary>
        public DiceRollFx Begin(Unit u, int sides, int[] faces, bool enemy, float duration, float hold, Vector3 anchor)
        {
            var fx = new DiceRollFx
            {
                Unit = u, Anchor = anchor, Enemy = enemy, Sides = sides, Count = faces.Length, Faces = (int[])faces.Clone(),
                Start = Time.time, LandAt = Time.time + duration, Until = Time.time + duration + hold,
            };
            Build(fx, duration);
            Active.Add(fx);
            return fx;
        }

        public void Clear()
        {
            foreach (var r in Active) ReleaseRoll(r);
            Active.Clear();
        }

        void Build(DiceRollFx fx, float duration)
        {
            slot = (slot + 1) % 64;
            fx.Rig = new GameObject("Roll").transform;
            fx.Rig.SetParent(stage, false);
            fx.Rig.localPosition = new Vector3((slot % 8) * 30f, 0f, (slot / 8) * 30f);
            SetLayer(fx.Rig.gameObject);

            var shape = ShapeFor(fx.Sides);
            var right = ViewRotation * Vector3.right;
            right.y = 0f;
            right = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right;
            var toCam = -(ViewRotation * Vector3.forward);
            float spacing = 1.15f;
            float width = (fx.Count - 1) * spacing;
            fx.Center = new Vector3(0f, 0.55f, 0f);
            fx.Ortho = 0.95f + Mathf.Max(0f, (fx.Count - 2) * 0.05f);

            for (int i = 0; i < fx.Count; i++)
            {
                var go = new GameObject("Die");
                go.layer = Layer;
                go.transform.SetParent(fx.Rig, false);
                go.AddComponent<MeshFilter>().sharedMesh = shape.Mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = fx.Enemy ? enemyMat : playerMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                float off = -width / 2f + i * spacing;
                var to = right * off + Vector3.up * 0.5f + Random.insideUnitSphere * 0.06f;
                to.y = 0.5f;
                float side = i % 2 == 0 ? -1f : 1f;
                var from = to + right * side * Random.Range(1.4f, 2.2f) + Vector3.up * Random.Range(0.8f, 1.2f);

                // 결과 면의 방향: 카메라 쪽 + 조금 위 + 무작위로 기울임 (최대 약 30도)
                var n = Vector3.Slerp(toCam, Vector3.up, 0.3f).normalized;
                var perp = Vector3.Cross(n, Random.onUnitSphere);
                if (perp.sqrMagnitude < 1e-4f) perp = Vector3.Cross(n, Vector3.right);
                n = Quaternion.AngleAxis(Random.Range(6f, 30f), perp.normalized) * n;

                int faceIdx = shape.FaceFor(fx.Faces[i], fx.Sides);
                var fn = shape.Normals[faceIdx];
                var align = Quaternion.FromToRotation(fn, n);
                // 숫자의 '위'가 화면 위쪽을 향하게 돌리고, 조금 틀어지게
                var upW = align * shape.Ups[faceIdx];
                var screenUp = Vector3.ProjectOnPlane(ViewRotation * Vector3.up, n).normalized;
                float ang = Vector3.SignedAngle(Vector3.ProjectOnPlane(upW, n), screenUp, n) + Random.Range(-28f, 28f);
                var final = Quaternion.AngleAxis(ang, n) * align;

                var d = new Die3D
                {
                    T = go.transform, Final = final, Axis = Random.onUnitSphere,
                    Spin = Random.Range(540f, 900f) * (Random.value < 0.5f ? -1f : 1f),
                    Delay = i * 0.06f, From = from, To = to,
                };
                fx.Dice.Add(d);
                Animate(fx, d, 0f, duration);
            }
        }

        static void SetLayer(GameObject g)
        {
            g.layer = Layer;
            foreach (Transform t in g.transform) SetLayer(t.gameObject);
        }

        void Animate(DiceRollFx fx, Die3D d, float elapsed, float duration)
        {
            float dur = Mathf.Max(0.05f, duration - d.Delay);
            float t = Mathf.Clamp01((elapsed - d.Delay) / dur);
            float k = 1f - (1f - t) * (1f - t) * (1f - t);
            var pos = Vector3.Lerp(d.From, d.To, k);
            float bounce = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2.5f)) * Mathf.Pow(1f - t, 1.6f) * 0.9f;
            pos.y = Mathf.Lerp(d.From.y, d.To.y, Mathf.Clamp01(t * 3f)) + bounce;
            d.T.localPosition = pos;
            d.T.localRotation = Quaternion.AngleAxis(d.Spin * (1f - k), d.Axis) * d.Final;
            // 착지 직후 살짝 눌렸다 펴짐
            float land = Mathf.Max(0f, elapsed - duration);
            float squash = 1f + 0.12f * Mathf.Exp(-land * 9f) * Mathf.Sin(land * 30f) * (land > 0f ? 1f : 0f);
            d.T.localScale = new Vector3(1f, 1f / Mathf.Max(0.5f, squash), 1f) * 0.92f;
        }

        void LateUpdate()
        {
            float now = Time.time;
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var fx = Active[i];
                if (now > fx.Until + 0.4f) { ReleaseRoll(fx); Active.RemoveAt(i); continue; }
                float duration = fx.LandAt - fx.Start;
                foreach (var d in fx.Dice) Animate(fx, d, now - fx.Start, duration);
                RenderRoll(fx);
            }
        }

        void RenderRoll(DiceRollFx fx)
        {
            int count = Mathf.Max(1, fx.Count);
            float wUnits = 2f * fx.Ortho * Mathf.Max(1.6f, 0.75f + count * 0.62f);
            float hUnits = 2f * fx.Ortho;
            int w = Mathf.Clamp(Mathf.RoundToInt(wUnits * PixelsPerUnit), 32, 1024);
            int h = Mathf.Clamp(Mathf.RoundToInt(hUnits * PixelsPerUnit), 32, 512);
            if (fx.Rt == null || fx.Rt.width != w || fx.Rt.height != h)
            {
                if (fx.Rt != null) ReturnRt(fx.Rt);
                fx.Rt = RentRt(w, h);
            }
            var center = fx.Rig.position + fx.Center;
            cam.transform.SetPositionAndRotation(center - ViewRotation * Vector3.forward * 25f, ViewRotation);
            cam.orthographicSize = fx.Ortho;
            cam.aspect = w / (float)h;
            cam.targetTexture = fx.Rt;
            // 다른 굴림은 숨기고 이것만 찍는다
            foreach (var o in Active) if (o.Rig != null) o.Rig.gameObject.SetActive(o == fx);
            cam.Render();
            foreach (var o in Active) if (o.Rig != null) o.Rig.gameObject.SetActive(true);
            cam.targetTexture = null;
        }

        RenderTexture RentRt(int w, int h)
        {
            var keep = new List<RenderTexture>();
            RenderTexture found = null;
            while (rtPool.Count > 0)
            {
                var r = rtPool.Pop();
                if (found == null && r != null && r.width == w && r.height == h) found = r;
                else if (r != null) keep.Add(r);
            }
            foreach (var r in keep) rtPool.Push(r);
            if (found != null) return found;
            var rt = new RenderTexture(w, h, 16, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, antiAliasing = 1, name = "DiceRT" };
            rt.Create();
            return rt;
        }

        void ReturnRt(RenderTexture rt)
        {
            if (rt == null) return;
            if (rtPool.Count < 12) rtPool.Push(rt);
            else rt.Release();
        }

        void ReleaseRoll(DiceRollFx fx)
        {
            if (fx.Rig != null) Destroy(fx.Rig.gameObject);
            fx.Rig = null;
            if (fx.Rt != null) ReturnRt(fx.Rt);
            fx.Rt = null;
        }

        // ── 숫자 아틀라스 (3x5 픽셀 숫자) ───────────────────
        const int AtlasCells = 8, CellPx = 16;
        static readonly string[] Glyphs =
        {
            "111101101101111", // 0
            "010110010010111", // 1
            "111001111100111", // 2
            "111001111001111", // 3
            "101101111001001", // 4
            "111100111001111", // 5
            "111100111101111", // 6
            "111001010010010", // 7
            "111101111101111", // 8
            "111101111001111", // 9
        };

        static Texture2D BuildAtlas()
        {
            int size = AtlasCells * CellPx;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "DiceDigits" };
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 0);
            for (int n = 1; n <= 20; n++)
            {
                int cx = n % AtlasCells, cy = n / AtlasCells;
                string text = n.ToString();
                const int scale = 2;
                int glyphW = 3 * scale, gap = scale;
                int totalW = text.Length * glyphW + (text.Length - 1) * gap;
                int x0 = cx * CellPx + (CellPx - totalW) / 2;
                int y0 = cy * CellPx + (CellPx - 5 * scale) / 2 + 1;
                for (int c = 0; c < text.Length; c++)
                {
                    var g = Glyphs[text[c] - '0'];
                    for (int gy = 0; gy < 5; gy++)
                    for (int gx = 0; gx < 3; gx++)
                    {
                        if (g[gy * 3 + gx] != '1') continue;
                        for (int sy = 0; sy < scale; sy++)
                        for (int sx = 0; sx < scale; sx++)
                        {
                            int x = x0 + c * (glyphW + gap) + gx * scale + sx;
                            int y = y0 + (4 - gy) * scale + sy;   // 텍스처는 아래가 0
                            px[y * size + x] = new Color32(255, 255, 255, 255);
                        }
                    }
                }
                // 6과 9 구분: 밑줄
                if (n == 6 || n == 9)
                    for (int x = x0; x < x0 + totalW; x++) px[(y0 - 2) * size + x] = new Color32(255, 255, 255, 255);
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        static Vector2 CellOf(int n) => new Vector2(n % AtlasCells, n / AtlasCells);

        // ── 다면체 ────────────────────────────────────────
        class Shape
        {
            public Mesh Mesh;
            public List<Vector3> Normals = new List<Vector3>();   // 번호가 있는 면의 법선
            public List<Vector3> Ups = new List<Vector3>();       // 그 면 숫자의 '위' 방향
            public List<int> Labels = new List<int>();
            /// <summary>value가 적힌 면 (여러 개면 하나를 무작위로).</summary>
            public int FaceFor(int value, int sides)
            {
                var opts = new List<int>();
                for (int i = 0; i < Labels.Count; i++) if (Labels[i] == value) opts.Add(i);
                if (opts.Count == 0) return 0;
                return opts[Random.Range(0, opts.Count)];
            }
        }

        Shape ShapeFor(int sides)
        {
            if (shapes.TryGetValue(sides, out var s)) return s;
            s = BuildShape(sides);
            shapes[sides] = s;
            return s;
        }

        static readonly float Phi = (1f + Mathf.Sqrt(5f)) / 2f;

        /// <summary>면 법선(+거리)들로 반공간 교집합을 만들어 다면체를 얻는다. labels[i] = 그 면의 숫자 (0 = 없음).</summary>
        static Shape BuildShape(int sides)
        {
            var planes = new List<(Vector3 n, float d)>();
            var labels = new List<int>();
            void P(Vector3 n, float d, int label) { planes.Add((n.normalized, d)); labels.Add(label); }

            int basis = sides <= 2 ? 2 : sides <= 3 ? 3 : sides <= 4 ? 4 : sides <= 6 ? 6 : sides <= 8 ? 8 : sides <= 10 ? 10 : sides <= 12 ? 12 : 20;
            int L(int i) => i % sides + 1;   // 면 번호 (기본 면이 더 많으면 반복)
            switch (basis)
            {
                case 2:
                    P(Vector3.up, 0.16f, 1); P(Vector3.down, 0.16f, 2);
                    for (int i = 0; i < 14; i++) { float a = i * Mathf.PI * 2f / 14f; P(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), 0.5f, 0); }
                    break;
                case 3:
                case 6:
                {
                    var ns = new[] { Vector3.up, Vector3.right, Vector3.forward, Vector3.back, Vector3.left, Vector3.down };
                    int[] six = { 1, 2, 3, 4, 5, 6 };
                    int[] three = { 1, 2, 3, 3, 2, 1 };
                    for (int i = 0; i < 6; i++) P(ns[i], 0.36f, basis == 3 ? three[i] : (sides < 6 ? L(i) : six[i]));
                    break;
                }
                case 4:
                {
                    var vs = new[] { new Vector3(1, 1, 1), new Vector3(1, -1, -1), new Vector3(-1, 1, -1), new Vector3(-1, -1, 1) };
                    for (int i = 0; i < 4; i++) P(-vs[i], 0.22f, L(i));
                    break;
                }
                case 8:
                {
                    int k = 0;
                    for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                        P(new Vector3(x, y, z), 0.32f, L(k++));
                    break;
                }
                case 10:
                {
                    float el = 38f * Mathf.Deg2Rad;
                    for (int i = 0; i < 5; i++)
                    {
                        float a = i * 72f * Mathf.Deg2Rad, b = (i * 72f + 36f) * Mathf.Deg2Rad;
                        P(new Vector3(Mathf.Cos(a) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(a) * Mathf.Cos(el)), 0.36f, L(i * 2));
                        P(new Vector3(Mathf.Cos(b) * Mathf.Cos(el), -Mathf.Sin(el), Mathf.Sin(b) * Mathf.Cos(el)), 0.36f, L(i * 2 + 1));
                    }
                    break;
                }
                case 12:
                {
                    int k = 0;
                    foreach (var v in IcosaVerts()) P(v, 0.4f, L(k++));
                    break;
                }
                default:
                {
                    int k = 0;
                    foreach (var v in DodecaVerts()) P(v, 0.42f, L(k++));
                    break;
                }
            }
            return MeshFromPlanes(planes, labels);
        }

        static IEnumerable<Vector3> IcosaVerts()
        {
            for (int a = -1; a <= 1; a += 2)
            for (int b = -1; b <= 1; b += 2)
            {
                yield return new Vector3(0, a, b * Phi);
                yield return new Vector3(a, b * Phi, 0);
                yield return new Vector3(b * Phi, 0, a);
            }
        }

        static IEnumerable<Vector3> DodecaVerts()
        {
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
                yield return new Vector3(x, y, z);
            for (int a = -1; a <= 1; a += 2)
            for (int b = -1; b <= 1; b += 2)
            {
                yield return new Vector3(0, a / Phi, b * Phi);
                yield return new Vector3(a / Phi, b * Phi, 0);
                yield return new Vector3(b * Phi, 0, a / Phi);
            }
        }

        static Shape MeshFromPlanes(List<(Vector3 n, float d)> planes, List<int> labels)
        {
            const float eps = 1e-4f;
            // 1) 꼭짓점: 세 평면의 교점 중 모든 반공간 안에 있는 것
            var verts = new List<Vector3>();
            int pc = planes.Count;
            for (int i = 0; i < pc; i++)
            for (int j = i + 1; j < pc; j++)
            for (int k = j + 1; k < pc; k++)
            {
                if (!Intersect(planes[i], planes[j], planes[k], out var x)) continue;
                bool inside = true;
                for (int m = 0; m < pc && inside; m++) if (Vector3.Dot(planes[m].n, x) > planes[m].d + 1e-3f) inside = false;
                if (!inside) continue;
                bool dup = false;
                foreach (var v in verts) if ((v - x).sqrMagnitude < eps) { dup = true; break; }
                if (!dup) verts.Add(x);
            }

            // 크기 맞추기: 외접 반지름 0.5
            float maxR = 0.01f;
            foreach (var v in verts) maxR = Mathf.Max(maxR, v.magnitude);
            float sc = 0.5f / maxR;

            var shape = new Shape();
            var mv = new List<Vector3>();
            var mn = new List<Vector3>();
            var uv = new List<Vector2>();
            var uv2 = new List<Vector2>();
            var col = new List<Color>();
            var tris = new List<int>();

            for (int p = 0; p < pc; p++)
            {
                var (n, d) = planes[p];
                var poly = new List<Vector3>();
                foreach (var v in verts) if (Mathf.Abs(Vector3.Dot(n, v) - d) < 2e-3f) poly.Add(v * sc);
                if (poly.Count < 3) continue;
                var c = Vector3.zero;
                foreach (var v in poly) c += v;
                c /= poly.Count;
                var u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                var w = Vector3.Cross(n, u).normalized;   // 숫자의 '위'
                poly.Sort((a, b) => Mathf.Atan2(Vector3.Dot(a - c, w), Vector3.Dot(a - c, u))
                    .CompareTo(Mathf.Atan2(Vector3.Dot(b - c, w), Vector3.Dot(b - c, u))));

                // 면 안의 숫자 상자: 내접원 반지름 기준
                float inr = float.MaxValue;
                for (int i = 0; i < poly.Count; i++)
                {
                    var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                    var ab = b - a;
                    float t = Mathf.Clamp01(Vector3.Dot(c - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                    inr = Mathf.Min(inr, (a + ab * t - c).magnitude);
                }
                float half = inr * 0.78f;
                int label = labels[p];
                var cell = label > 0 ? CellOf(label) : new Vector2(-1, -1);
                Vector2 Uv(Vector3 q) => new Vector2(Vector3.Dot(q - c, u) / (2f * half) + 0.5f, Vector3.Dot(q - c, w) / (2f * half) + 0.5f);

                int baseIdx = mv.Count;
                mv.Add(c); mn.Add(n); uv.Add(Uv(c)); uv2.Add(cell); col.Add(new Color(0, 0, 0, 1));
                foreach (var v in poly) { mv.Add(v); mn.Add(n); uv.Add(Uv(v)); uv2.Add(cell); col.Add(new Color(1, 0, 0, 1)); }
                for (int i = 0; i < poly.Count; i++)
                {
                    // 바깥에서 볼 때 시계 방향 (Unity 앞면)
                    tris.Add(baseIdx);
                    tris.Add(baseIdx + 1 + (i + 1) % poly.Count);
                    tris.Add(baseIdx + 1 + i);
                }
                if (label > 0)
                {
                    shape.Normals.Add(n);
                    shape.Ups.Add(w);
                    shape.Labels.Add(label);
                }
            }

            var mesh = new Mesh { name = "Die" };
            mesh.SetVertices(mv);
            mesh.SetNormals(mn);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, uv2);
            mesh.SetColors(col);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            // 삼각형 방향 검사: 법선과 반대면 뒤집는다
            var t0 = mesh.triangles;
            if (t0.Length >= 3)
            {
                var a = mv[t0[0]]; var b = mv[t0[1]]; var c2 = mv[t0[2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c2 - a), mn[t0[0]]) < 0f)
                {
                    for (int i = 0; i < t0.Length; i += 3) { int tmp = t0[i + 1]; t0[i + 1] = t0[i + 2]; t0[i + 2] = tmp; }
                    mesh.triangles = t0;
                }
            }
            shape.Mesh = mesh;
            return shape;
        }

        static bool Intersect((Vector3 n, float d) a, (Vector3 n, float d) b, (Vector3 n, float d) c, out Vector3 x)
        {
            x = Vector3.zero;
            var bc = Vector3.Cross(b.n, c.n);
            float det = Vector3.Dot(a.n, bc);
            if (Mathf.Abs(det) < 1e-5f) return false;
            x = (a.d * bc + b.d * Vector3.Cross(c.n, a.n) + c.d * Vector3.Cross(a.n, b.n)) / det;
            return true;
        }
    }
}
