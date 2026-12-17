using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 거대 웜이 판 자리의 외형과 밧줄.
    /// - 구멍(뚫린 층): 굴착기로 다진 듯한 갈색 흙벽이 아래로 이어지고, 벽에 고리 모양 다짐 자국, 가장자리에 다져진 흙 둔덕.
    /// - 다져진 바닥(웜이 지나간 맨 아래층 등): 갈색 흙판 + 바퀴 자국 같은 홈 + 자갈.
    /// - 밧줄: 위층은 구멍 옆 말뚝 · 감긴 밧줄 · 구멍으로 늘어진 줄, 아래층은 천장에서 늘어진 매듭 밧줄.
    /// </summary>
    public class WormFxSystem
    {
        readonly GameManager gm;
        public WormFxSystem(GameManager gm) { this.gm = gm; }

        internal static readonly Color DirtPacked = new Color(0.34f, 0.23f, 0.14f);
        internal static readonly Color DirtDark = new Color(0.2f, 0.135f, 0.08f);
        internal static readonly Color DirtLip = new Color(0.42f, 0.3f, 0.18f);
        internal static readonly Color RopeCol = new Color(0.62f, 0.48f, 0.28f);
        internal static readonly Color StakeCol = new Color(0.35f, 0.24f, 0.13f);

        internal static int TileHash(Vector2Int p) => Mathf.Abs(p.x * 73856093 ^ p.y * 19349663);

        /// <summary>웜이 판 칸 하나의 외형 (칸을 새로 지은 뒤 호출).</summary>
        internal void BuildWormDug(Vector2Int p)
        {
            var cell = gm.FloorSystem.CellOf(p);
            if (cell == null || !gm.Map.WormDug.Contains(p)) return;
            var old = cell.Find("WormDug");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            var h = new GameObject("WormDug").transform;
            h.SetParent(cell, false);
            int hash = TileHash(p);

            if (gm.Map.Get(p) == TileType.Pit && Art.Get<GameObject>("m_cliff_edge") != null)
            {
                // 낭떠러지 (절벽 가장자리는 BuildCell이 VARCO 절벽 모델로 세움): 아래층이 보이면 희미한 빛만
                if (gm.Map.Voids.Contains(p)) Prim(h, Vector3.up * (GameManager.FloorY - 1.1f), new Vector3(0.84f, 0.02f, 0.84f), new Color(0.45f, 0.3f, 0.15f), 0.5f);
            }
            else if (gm.Map.Voids.Contains(p))
            {
                // 굴: 네 벽면을 다진 흙으로 (옆도 웜 구멍이면 벽 없음) + 고리 모양 다짐 자국
                foreach (var d in BoardBuilder.Dirs)
                {
                    var n = p + d;
                    if (gm.Map.Voids.Contains(n) && gm.Map.WormDug.Contains(n)) continue;
                    var wd = BoardBuilder.WorldDir(d);
                    bool alongX = d.y != 0;
                    var size = alongX ? new Vector3(1f, 1.1f, 0.08f) : new Vector3(0.08f, 1.1f, 1f);
                    Prim(h, wd * 0.46f + Vector3.up * (GameManager.FloorY - 0.55f), size, DirtPacked, 0f);
                    for (int i = 0; i < 3; i++)
                    {
                        var band = alongX ? new Vector3(1f, 0.05f, 0.11f) : new Vector3(0.11f, 0.05f, 1f);
                        Prim(h, wd * 0.45f + Vector3.up * (GameManager.FloorY - 0.18f - i * 0.3f), band, DirtDark, 0f);
                    }
                    // 가장자리 둔덕 (바닥 쪽에만)
                    if (gm.Map.IsGround(n))
                    {
                        var lip = alongX ? new Vector3(1.02f, 0.07f, 0.16f) : new Vector3(0.16f, 0.07f, 1.02f);
                        Prim(h, wd * 0.5f + Vector3.up * (GameManager.FloorY + 0.03f), lip, DirtLip, 0f);
                    }
                }
                // 바닥: 아래층 빛이 새어 나오는 흙 구멍
                Prim(h, Vector3.up * (GameManager.FloorY - 1.1f), new Vector3(0.84f, 0.02f, 0.84f), new Color(0.45f, 0.3f, 0.15f), 0.5f);
            }
            else
            {
                // 다져진 바닥: 흙판 + 바퀴 자국 같은 홈 두 줄 + 자갈
                Prim(h, Vector3.up * (GameManager.FloorY + 0.012f), new Vector3(0.98f, 0.02f, 0.98f), DirtPacked, 0f);
                bool alongX = hash % 2 == 0;
                for (int i = -1; i <= 1; i += 2)
                {
                    var g = alongX ? new Vector3(0.98f, 0.012f, 0.12f) : new Vector3(0.12f, 0.012f, 0.98f);
                    var off = alongX ? new Vector3(0f, 0f, i * 0.22f) : new Vector3(i * 0.22f, 0f, 0f);
                    Prim(h, off + Vector3.up * (GameManager.FloorY + 0.026f), g, DirtDark, 0f);
                }
                for (int i = 0; i < 3; i++)
                {
                    int r = (hash >> (i * 5)) & 31;
                    var pos = new Vector3((r % 7) / 7f - 0.43f, GameManager.FloorY + 0.04f, ((r * 3) % 7) / 7f - 0.43f);
                    float s = 0.06f + (r % 3) * 0.02f;
                    Prim(h, pos, new Vector3(s, s * 0.6f, s), new Color(0.3f, 0.26f, 0.22f), 0f);
                }
            }
        }

        internal GameObject Prim(Transform parent, Vector3 local, Vector3 scale, Color c, float emission)
        {
            var go = Gfx.Prim(PrimitiveType.Cube, parent, local, scale, c, false, emission, "Dirt");
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        // ── 밧줄 ─────────────────────────────────────────
        /// <summary>구멍(위층 칸)에 밧줄을 건다: 처음 한 번만 외형을 만들고 이후 계속 남는다.</summary>
        internal void AttachRope(Vector2Int hole)
        {
            if (!gm.Map.Voids.Contains(hole) || !gm.Map.Ropes.Add(hole)) return;
            BuildRope(hole);
        }

        /// <summary>구멍에서 끝까지 떨어진 아래층 착지 칸.</summary>
        internal Vector2Int RopeBottom(Vector2Int hole)
        {
            var b = hole;
            while (gm.Map.Voids.Contains(b) && gm.Map.FloorOf(b) > 0) b = gm.Map.OnFloor(b, gm.Map.FloorOf(b) - 1);
            return b;
        }

        internal void BuildRope(Vector2Int hole)
        {
            // 위층: 구멍 옆 바닥 칸에 말뚝과 감긴 밧줄, 구멍 쪽으로 늘어진 줄
            Vector2Int? anchor = null;
            foreach (var d in BoardBuilder.Dirs) if (gm.Map.IsGround(hole + d)) { anchor = hole + d; break; }
            var hc = gm.FloorSystem.CellOf(hole);
            if (anchor.HasValue && gm.FloorSystem.CellOf(anchor.Value) != null)
            {
                var ac = gm.FloorSystem.CellOf(anchor.Value);
                var old = ac.Find("RopeTop");
                if (old != null) UnityEngine.Object.Destroy(old.gameObject);
                var t = new GameObject("RopeTop").transform;
                t.SetParent(ac, false);
                var toHole = BoardBuilder.WorldDir(hole - anchor.Value);
                var stakePos = -toHole * 0.15f;
                Cyl(t, stakePos + Vector3.up * (GameManager.FloorY + 0.2f), new Vector3(0.09f, 0.2f, 0.09f), StakeCol);
                Cyl(t, stakePos + Vector3.up * (GameManager.FloorY + 0.41f), new Vector3(0.12f, 0.02f, 0.12f), StakeCol * 0.8f);
                // 감긴 밧줄 (납작한 고리 두 겹)
                Cyl(t, stakePos + toHole * 0.02f + Vector3.up * (GameManager.FloorY + 0.07f), new Vector3(0.3f, 0.03f, 0.3f), RopeCol);
                Cyl(t, stakePos + toHole * 0.02f + Vector3.up * (GameManager.FloorY + 0.11f), new Vector3(0.22f, 0.03f, 0.22f), RopeCol * 0.9f);
                // 말뚝 → 구멍 가장자리로 이어지는 줄
                var a = stakePos + Vector3.up * (GameManager.FloorY + 0.3f);
                var b = toHole * 0.5f + Vector3.up * (GameManager.FloorY + 0.04f);
                Line(t, a, b, 0.035f, RopeCol);
            }
            if (hc != null)
            {
                var old = hc.Find("RopeHole");
                if (old != null) UnityEngine.Object.Destroy(old.gameObject);
                var t = new GameObject("RopeHole").transform;
                t.SetParent(hc, false);
                var edge = anchor.HasValue ? BoardBuilder.WorldDir(anchor.Value - hole) * 0.42f : Vector3.zero;
                Line(t, edge + Vector3.up * (GameManager.FloorY + 0.04f), edge * 0.8f + Vector3.up * (GameManager.FloorY - 1.05f), 0.035f, RopeCol);
            }
            // 아래층: 천장(구멍)에서 늘어진 매듭 밧줄
            var bottom = RopeBottom(hole);
            var bc = gm.FloorSystem.CellOf(bottom);
            if (bc != null && bottom != hole)
            {
                var old = bc.Find("RopeBottom");
                if (old != null) UnityEngine.Object.Destroy(old.gameObject);
                var t = new GameObject("RopeBottom").transform;
                t.SetParent(bc, false);
                var x = anchor.HasValue ? BoardBuilder.WorldDir(anchor.Value - hole) * 0.3f : Vector3.zero;
                Line(t, x + Vector3.up * 3.2f, x + Vector3.up * (GameManager.FloorY + 0.05f), 0.04f, RopeCol);
                for (int i = 0; i < 5; i++)
                {
                    var k = Gfx.Prim(PrimitiveType.Sphere, t, x + Vector3.up * (GameManager.FloorY + 0.35f + i * 0.55f), Vector3.one * 0.09f, RopeCol * 0.85f, false, 0f, "Knot");
                    k.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                Cyl(t, x + Vector3.up * (GameManager.FloorY + 0.03f), new Vector3(0.26f, 0.025f, 0.26f), RopeCol * 0.9f);   // 바닥에 늘어진 끝
            }
        }

        internal void Cyl(Transform parent, Vector3 local, Vector3 scale, Color c)
        {
            var go = Gfx.Prim(PrimitiveType.Cylinder, parent, local, scale, c, false, 0f, "Rope");
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>a → b 사이 줄 (원기둥을 늘여서).</summary>
        internal void Line(Transform parent, Vector3 a, Vector3 b, float thick, Color c)
        {
            var go = Gfx.Prim(PrimitiveType.Cylinder, parent, (a + b) / 2f, new Vector3(thick, (b - a).magnitude / 2f, thick), c, false, 0f, "RopeLine");
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>판을 지을 때 / 불러올 때: 웜 자국과 밧줄 외형.</summary>
        internal void BuildWormExtras()
        {
            foreach (var p in gm.Map.WormDug) BuildWormDug(p);
            foreach (var h in gm.Map.Ropes) BuildRope(h);
        }
    }
}
