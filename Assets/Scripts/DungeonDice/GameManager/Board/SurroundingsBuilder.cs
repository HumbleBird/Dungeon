using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DungeonDice
{
    /// <summary>
    /// 맵 바깥 풍경: 던전 가장자리 너머로 동굴 바닥, 바위 무더기, 무너진 기둥, 종유석, 빛나는 수정,
    /// 용암 틈, 해골 무더기, 화로를 깔아 '거대한 지하 던전 속'처럼 보이게 한다.
    /// - 맵 안쪽의 미탐험 지역은 건드리지 않는다 (안개 속 구조가 드러나지 않게).
    /// - 가장자리 가까이는 낮게, 멀수록 높게 쌓아 화면을 가리지 않고 테두리를 만든다.
    /// - 같은 머티리얼끼리 메시를 합쳐 그리기 호출을 줄인다.
    /// </summary>
    public class SurroundingsBuilder
    {
        readonly GameManager gm;
        public SurroundingsBuilder(GameManager gm) { this.gm = gm; }

        internal const int SurroundMargin = 18;

        internal static readonly Color[] DecoColors =
        {
            new Color(0.09f, 0.085f, 0.09f),
            new Color(0.15f, 0.135f, 0.13f),
            new Color(0.22f, 0.2f, 0.18f),
            new Color(0.11f, 0.15f, 0.09f),
            new Color(0.55f, 0.52f, 0.45f),
            new Color(0.2f, 0.19f, 0.2f),
            new Color(0.62f, 0.32f, 1f),
            new Color(0.3f, 0.65f, 1f),
            new Color(1f, 0.33f, 0.08f),
            new Color(1f, 0.62f, 0.2f),
            new Color(0.06f, 0.055f, 0.06f),
            new Color(0.25f, 0.16f, 0.09f),
        };
        internal static readonly float[] DecoEmission = { 0f, 0f, 0f, 0f, 0f, 0f, 0.7f, 0.65f, 2.2f, 2.5f, 0f, 0f };   // 결정체는 은은하게: 밝으면 어둠 속에 뜬 덩어리로 보인다

        internal Dictionary<DecoMat, List<CombineInstance>> deco;
        internal Mesh decoCube, decoCyl, decoSphere;
        internal System.Random decoRng;

        internal float DR(float a, float b) => a + (float)decoRng.NextDouble() * (b - a);
        internal int DRi(int a, int b) => decoRng.Next(a, b);

        internal void BuildSurroundings()
        {
            int w = gm.Map.Width, h = gm.Map.Height;
            decoRng = new System.Random(w * 7919 + h * 104729 + gm.Map.Portal.x * 31 + gm.Map.Portal.y);
            deco = new Dictionary<DecoMat, List<CombineInstance>>();
            if (decoCube == null)
            {
                decoCube = PrimMesh(PrimitiveType.Cube);
                decoCyl = PrimMesh(PrimitiveType.Cylinder);
                decoSphere = PrimMesh(PrimitiveType.Sphere);
            }

            var holder = new GameObject("Surroundings").transform;
            holder.SetParent(gm.root, false);

            // 1) 동굴 바닥: 큰 판 + 울퉁불퉁한 판석 조각
            var center = new Vector3((w - 1) / 2f, 0f, -(h - 1) / 2f);
            Add(DecoMat.Ground, decoCube, center + new Vector3(0, -0.42f, 0), Quaternion.identity, new Vector3(w + SurroundMargin * 2 + 20, 0.1f, h + SurroundMargin * 2 + 20));

            var lights = new List<(Vector3 pos, Color col, float range, float inten)>();
            for (int y = -SurroundMargin; y < h + SurroundMargin; y++)
            for (int x = -SurroundMargin; x < w + SurroundMargin; x++)
            {
                // 다층: 층 사이 간격도 동굴 풍경으로 채운다 (가장 가까운 층의 가장자리에서 잰 거리)
                int d = int.MaxValue;
                foreach (var fr in gm.Map.FloorRects)
                {
                    int dx = x < fr.xMin ? fr.xMin - x : x >= fr.xMax ? x - fr.xMax + 1 : 0;
                    int dy = y < fr.yMin ? fr.yMin - y : y >= fr.yMax ? y - fr.yMax + 1 : 0;
                    d = Mathf.Min(d, Mathf.Max(dx, dy));
                }
                if (d <= 0) continue;                       // 층 안
                if (d > SurroundMargin) continue;
                var pos = new Vector3(x, 0f, -y);

                // 바닥 판석 (가까울수록 촘촘)
                if (decoRng.NextDouble() < (d <= 3 ? 0.75 : 0.4))
                {
                    var m = decoRng.NextDouble() < 0.12 ? DecoMat.Moss : decoRng.NextDouble() < 0.5 ? DecoMat.RockDark : DecoMat.Rock;
                    Add(m, decoCube, pos + new Vector3(DR(-0.1f, 0.1f), -0.36f + DR(-0.04f, 0.04f), DR(-0.1f, 0.1f)),
                        Quaternion.Euler(DR(-3f, 3f), DR(0f, 90f), DR(-3f, 3f)), new Vector3(DR(0.7f, 1f), 0.1f, DR(0.7f, 1f)));
                }

                double r = decoRng.NextDouble();
                float hMul = Mathf.Clamp01((d - 1) / 9f);   // 0 (가장자리) ~ 1 (멀리)
                if (d <= 1)
                {
                    // 가장자리: 낮은 잔돌만
                    if (r < 0.35) Rubble(pos, 0.25f);
                    continue;
                }
                if (r < 0.2 + 0.25 * hMul) RockPile(pos, Mathf.Lerp(0.5f, 3.6f, hMul) * DR(0.6f, 1.2f));
                else if (r < 0.3 + 0.25 * hMul) Stalagmite(pos, Mathf.Lerp(0.6f, 2.8f, hMul) * DR(0.6f, 1.2f));
                else if (r < 0.335 + 0.25 * hMul) { if (d >= 3) Pillar(pos, d); }
                else if (r < 0.36 + 0.25 * hMul) Crystals(pos, lights, d);
                else if (r < 0.385 + 0.25 * hMul) Bones(pos);
                else if (r < 0.395 + 0.25 * hMul && d >= 4) LavaCrack(pos, lights);
                else if (r < 0.40 + 0.25 * hMul && d >= 2 && d <= 6) Brazier(pos, lights);
                else if (r < 0.5 + 0.2 * hMul) Rubble(pos, 0.3f);
            }

            // 가장 바깥: 높은 절벽 벽 (동굴 벽)
            for (int i = -SurroundMargin; i < w + SurroundMargin; i += 2)
            {
                CliffChunk(new Vector3(i, 0, SurroundMargin - 1.5f));
                CliffChunk(new Vector3(i, 0, -(h + SurroundMargin - 2.5f)));
            }
            for (int j = -SurroundMargin; j < h + SurroundMargin; j += 2)
            {
                CliffChunk(new Vector3(-SurroundMargin + 1.5f, 0, -j));
                CliffChunk(new Vector3(w + SurroundMargin - 2.5f, 0, -j));
            }

            // 합치기
            foreach (var kv in deco)
            {
                var list = kv.Value;
                const int chunk = 1500;
                for (int start = 0; start < list.Count; start += chunk)
                {
                    var part = list.GetRange(start, Mathf.Min(chunk, list.Count - start)).ToArray();
                    var mesh = new Mesh { name = "Deco_" + kv.Key, indexFormat = IndexFormat.UInt32 };
                    mesh.CombineMeshes(part, true, true);
                    var go = new GameObject("Deco_" + kv.Key);
                    go.transform.SetParent(holder, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = Gfx.SharedMat(DecoColors[(int)kv.Key], DecoEmission[(int)kv.Key]);
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = true;
                }
            }
            deco = null;

            // 빛: 너무 많으면 무거우니 골고루 몇 개만
            int maxLights = 14;
            for (int i = 0; i < lights.Count && maxLights > 0; i++)
            {
                if (lights.Count > 14 && decoRng.NextDouble() > 14.0 / lights.Count) continue;
                var l = lights[i];
                var lg = Gfx.PointLight(holder, l.pos, l.col, l.range, l.inten);
                lg.renderMode = LightRenderMode.ForceVertex;
                maxLights--;
            }
        }

        internal static Mesh PrimMesh(PrimitiveType t)
        {
            var go = GameObject.CreatePrimitive(t);
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.Destroy(go);
            return m;
        }

        internal void Add(DecoMat mat, Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            if (!deco.TryGetValue(mat, out var list)) deco[mat] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(pos, rot, scale) });
        }

        internal Vector3 Jit(Vector3 p, float r) => p + new Vector3(DR(-r, r), 0f, DR(-r, r));

        internal void Rubble(Vector3 p, float size)
        {
            int n = DRi(1, 4);
            for (int i = 0; i < n; i++)
            {
                float s = DR(0.08f, size);
                Add(decoRng.NextDouble() < 0.5 ? DecoMat.Rock : DecoMat.RockLight, decoCube, Jit(p, 0.4f) + Vector3.up * (s * 0.3f - 0.32f),
                    Quaternion.Euler(DR(0f, 40f), DR(0f, 360f), DR(0f, 40f)), Vector3.one * s);
            }
        }

        internal void RockPile(Vector3 p, float height)
        {
            int n = DRi(2, 5);
            for (int i = 0; i < n; i++)
            {
                float hh = height * DR(0.45f, 1f);
                float wd = DR(0.6f, 1.3f);
                var m = i == 0 ? DecoMat.Rock : decoRng.NextDouble() < 0.3 ? DecoMat.RockLight : decoRng.NextDouble() < 0.15 ? DecoMat.Moss : DecoMat.RockDark;
                Add(m, decoCube, Jit(p, 0.45f) + Vector3.up * (hh * 0.5f - 0.35f),
                    Quaternion.Euler(DR(-8f, 8f), DR(0f, 360f), DR(-8f, 8f)), new Vector3(wd, hh, wd * DR(0.7f, 1.2f)));
            }
        }

        internal void Stalagmite(Vector3 p, float height)
        {
            var b = Jit(p, 0.3f);
            float y = -0.35f;
            float rad = DR(0.35f, 0.6f);
            int segs = 4;
            float tilt = DR(-6f, 6f);
            for (int i = 0; i < segs; i++)
            {
                float sh = height / segs;
                float s = rad * (1f - i / (float)segs * 0.8f);
                Add(i == segs - 1 ? DecoMat.RockLight : DecoMat.Rock, decoCube, b + new Vector3(tilt * 0.01f * i, y + sh * 0.5f, 0f),
                    Quaternion.Euler(0f, DR(0f, 90f), tilt), new Vector3(s, sh * 1.05f, s));
                y += sh;
            }
        }

        internal void Pillar(Vector3 p, int d)
        {
            float hh = Mathf.Lerp(2f, 4.5f, Mathf.Clamp01(d / 10f)) * DR(0.7f, 1.1f);
            bool broken = decoRng.NextDouble() < 0.45;
            if (broken && decoRng.NextDouble() < 0.5)
            {
                // 쓰러진 기둥
                float yaw = DR(0f, 180f);
                Add(DecoMat.RockLight, decoCyl, p + Vector3.up * -0.1f, Quaternion.Euler(90f, yaw, 0f), new Vector3(0.55f, hh * 0.45f, 0.55f));
                Add(DecoMat.Rock, decoCube, p + Vector3.up * -0.2f, Quaternion.identity, new Vector3(0.9f, 0.3f, 0.9f));
                return;
            }
            if (broken) hh *= DR(0.35f, 0.6f);
            Add(DecoMat.Rock, decoCube, p + Vector3.up * -0.2f, Quaternion.identity, new Vector3(0.95f, 0.3f, 0.95f));      // 받침
            Add(DecoMat.RockLight, decoCyl, p + Vector3.up * (hh * 0.5f - 0.1f), Quaternion.Euler(0f, DR(0f, 90f), broken ? DR(-5f, 5f) : 0f), new Vector3(0.55f, hh * 0.5f, 0.55f));
            if (!broken) Add(DecoMat.Rock, decoCube, p + Vector3.up * (hh - 0.05f), Quaternion.identity, new Vector3(0.9f, 0.25f, 0.9f));   // 머리
            if (!broken && decoRng.NextDouble() < 0.4)   // 쇠사슬
                for (int i = 0; i < 5; i++)
                    Add(DecoMat.Iron, decoCube, p + new Vector3(0.32f, hh - 0.35f - i * 0.18f, 0f), Quaternion.Euler(0f, i % 2 == 0 ? 0f : 90f, 0f), new Vector3(0.05f, 0.14f, 0.1f));
            if (broken) Rubble(p, 0.35f);
        }

        internal void Crystals(Vector3 p, List<(Vector3, Color, float, float)> lights, int d)
        {
            bool purple = decoRng.NextDouble() < 0.55;
            var mat = purple ? DecoMat.CrystalPurple : DecoMat.CrystalBlue;
            int n = DRi(3, 6);
            var b = Jit(p, 0.25f);
            for (int i = 0; i < n; i++)
            {
                float hh = DR(0.3f, 1f) * (i == 0 ? 1.4f : 1f);
                Add(mat, decoCube, b + new Vector3(DR(-0.25f, 0.25f), hh * 0.4f - 0.35f, DR(-0.25f, 0.25f)),
                    Quaternion.Euler(DR(-28f, 28f), DR(0f, 360f), DR(-28f, 28f)), new Vector3(0.12f, hh, 0.12f));
            }
            Add(DecoMat.RockDark, decoCube, b + Vector3.up * -0.3f, Quaternion.Euler(0f, DR(0f, 90f), 0f), new Vector3(0.7f, 0.18f, 0.6f));
            if (decoRng.NextDouble() < 0.45) lights.Add((b + Vector3.up * 0.6f, DecoColors[(int)mat], 3.5f, 1.4f));
        }

        internal void Bones(Vector3 p)
        {
            var b = Jit(p, 0.3f);
            Add(DecoMat.Bone, decoSphere, b + new Vector3(0f, -0.22f, 0f), Quaternion.identity, new Vector3(0.22f, 0.2f, 0.24f));   // 해골
            for (int i = 0; i < DRi(2, 5); i++)
                Add(DecoMat.Bone, decoCube, Jit(b, 0.35f) + Vector3.up * -0.3f, Quaternion.Euler(0f, DR(0f, 360f), 0f), new Vector3(0.05f, 0.05f, DR(0.25f, 0.45f)));
            if (decoRng.NextDouble() < 0.3)   // 녹슨 투구/방패
                Add(DecoMat.Iron, decoCyl, Jit(b, 0.3f) + Vector3.up * -0.3f, Quaternion.Euler(DR(60f, 90f), DR(0f, 360f), 0f), new Vector3(0.32f, 0.02f, 0.32f));
        }

        internal void LavaCrack(Vector3 p, List<(Vector3, Color, float, float)> lights)
        {
            float yaw = DR(0f, 180f);
            var dir = Quaternion.Euler(0f, yaw, 0f);
            var cur = p;
            for (int i = 0; i < DRi(3, 6); i++)
            {
                float len = DR(0.5f, 1.1f);
                Add(DecoMat.Lava, decoCube, cur + Vector3.up * -0.33f, dir, new Vector3(DR(0.08f, 0.2f), 0.04f, len));
                cur += dir * Vector3.forward * len * 0.9f;
                dir *= Quaternion.Euler(0f, DR(-40f, 40f), 0f);
            }
            if (decoRng.NextDouble() < 0.6) lights.Add((p + Vector3.up * 0.4f, DecoColors[(int)DecoMat.Lava], 3.5f, 1.6f));
        }

        internal void Brazier(Vector3 p, List<(Vector3, Color, float, float)> lights)
        {
            Add(DecoMat.Iron, decoCyl, p + Vector3.up * 0.05f, Quaternion.identity, new Vector3(0.12f, 0.4f, 0.12f));
            Add(DecoMat.Iron, decoCyl, p + Vector3.up * 0.45f, Quaternion.identity, new Vector3(0.45f, 0.08f, 0.45f));
            Add(DecoMat.Fire, decoSphere, p + Vector3.up * 0.6f, Quaternion.identity, new Vector3(0.3f, 0.32f, 0.3f));
            Add(DecoMat.Fire, decoSphere, p + Vector3.up * 0.78f, Quaternion.identity, new Vector3(0.16f, 0.22f, 0.16f));
            lights.Add((p + Vector3.up * 0.9f, DecoColors[(int)DecoMat.Fire], 4.5f, 2.2f));
        }

        internal void CliffChunk(Vector3 p)
        {
            float hh = DR(4f, 7.5f);
            Add(decoRng.NextDouble() < 0.5 ? DecoMat.RockDark : DecoMat.Rock, decoCube, Jit(p, 0.6f) + Vector3.up * (hh * 0.5f - 0.4f),
                Quaternion.Euler(DR(-4f, 4f), DR(0f, 90f), DR(-4f, 4f)), new Vector3(DR(2.2f, 3.2f), hh, DR(2.2f, 3.2f)));
            if (decoRng.NextDouble() < 0.5)
                Add(DecoMat.Rock, decoCube, Jit(p, 1f) + Vector3.up * (hh * 0.3f), Quaternion.Euler(DR(-10f, 10f), DR(0f, 90f), DR(-10f, 10f)),
                    new Vector3(DR(1.2f, 2f), hh * 0.6f, DR(1.2f, 2f)));
        }
    }

    internal enum DecoMat { RockDark, Rock, RockLight, Moss, Bone, Iron, CrystalPurple, CrystalBlue, Lava, Fire, Ground, Wood }
}
