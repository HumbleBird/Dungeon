using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 피격 연출. 파티클 에셋 대신 작은 큐브로 만든다 (픽셀화 화면에서 깔끔하게 보이도록).
    /// 유닛: 피가 튀고 바닥에 핏자국 / 건물: 돌 조각과 부스러기.
    /// </summary>
    public partial class GameManager
    {
        static readonly Color BloodColor = new Color(0.5f, 0.02f, 0.03f);
        static readonly Color BloodDark = new Color(0.28f, 0.01f, 0.02f);
        static readonly Color StoneColor = new Color(0.42f, 0.4f, 0.38f);

        void HitFx(Unit t, Vector3 from, int dmg, bool crit = false)
        {
            if (t == null || root == null || t.Hidden) return;
            var center = t.transform.position + Vector3.up * Mathf.Min(t.VisualHeight * 0.6f, 1.6f);
            var dir = t.transform.position - from;
            dir.y = 0f;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Random.insideUnitSphere.normalized;

            StartCoroutine(ImpactStreaks(center, t.IsBuilding ? new Color(1f, 0.9f, 0.7f) : crit ? new Color(1f, 0.85f, 0.3f) : Color.white, crit ? 8 : 4, crit ? 1.8f : 1f));
            if (t.IsBuilding) StartCoroutine(Chips(center, dir, 6 + Mathf.Min(dmg, 6)));
            else StartCoroutine(Blood(center, dir, (8 + Mathf.Min(dmg * 2, 10)) * (crit ? 2 : 1)));
        }

        /// <summary>맞은 순간 짧게 번쩍이는 하얀 선 몇 가닥.</summary>
        IEnumerator ImpactStreaks(Vector3 at, Color c, int n = 4, float size = 1f)
        {
            var mat = Gfx.SharedMat(c, 3f);
            var list = new List<Transform>();
            float a0 = Random.Range(0f, 90f);
            for (int i = 0; i < n; i++)
            {
                var go = Gfx.PrimShared(PrimitiveType.Cube, root, mat, "Streak");
                go.transform.position = at;
                go.transform.rotation = Quaternion.LookRotation(Cam.transform.forward) * Quaternion.Euler(0, 0, a0 + i * 360f / n);
                list.Add(go.transform);
            }
            float[] len = { 0.25f, 0.45f, 0.3f };
            foreach (var L in len)
            {
                foreach (var t in list)
                {
                    if (t == null) yield break;
                    t.localScale = new Vector3(0.035f * size, L * size, 0.035f * size);
                    t.position = at + t.up * (L * size * 0.6f);
                }
                yield return new WaitForSeconds(1f / 24f);
            }
            foreach (var t in list) if (t != null) Destroy(t.gameObject);
        }

        IEnumerator Blood(Vector3 at, Vector3 dir, int count)
        {
            var mat = Gfx.SharedMat(BloodColor, 0.35f);
            var drops = new List<(Transform t, Vector3 v, bool landed)>();
            for (int i = 0; i < count; i++)
            {
                var go = Gfx.PrimShared(PrimitiveType.Cube, root, mat, "Blood");
                go.transform.position = at + Random.insideUnitSphere * 0.08f;
                go.transform.localScale = Vector3.one * Random.Range(0.04f, 0.085f);
                var v = dir * Random.Range(0.8f, 2.6f) + Random.insideUnitSphere * 1.1f + Vector3.up * Random.Range(0.8f, 2.4f);
                drops.Add((go.transform, v, false));
            }
            // 발밑 핏자국
            var pool = Gfx.PrimShared(PrimitiveType.Cube, root, Gfx.SharedMat(BloodDark, 0.15f), "BloodPool");
            pool.transform.position = new Vector3(at.x, FloorY + 0.012f, at.z) + dir * 0.15f;
            pool.transform.rotation = Quaternion.Euler(0, Random.Range(0f, 90f), 0);
            pool.transform.localScale = new Vector3(Random.Range(0.25f, 0.4f), 0.01f, Random.Range(0.2f, 0.32f));

            for (float t = 0; t < 0.9f; t += Time.deltaTime)
            {
                for (int i = 0; i < drops.Count; i++)
                {
                    var (tr, v, landed) = drops[i];
                    if (tr == null) yield break;
                    if (landed) continue;
                    v.y -= 14f * Time.deltaTime;
                    var np = tr.position + v * Time.deltaTime;
                    if (np.y <= FloorY + 0.01f)
                    {
                        // 바닥에 닿으면 납작한 핏방울로
                        np.y = FloorY + 0.01f;
                        float s = tr.localScale.x * Random.Range(1.3f, 2f);
                        tr.localScale = new Vector3(s, 0.01f, s * Random.Range(0.7f, 1.2f));
                        tr.rotation = Quaternion.Euler(0, Random.Range(0f, 90f), 0);
                        landed = true;
                    }
                    tr.position = np;
                    drops[i] = (tr, v, landed);
                }
                yield return null;
            }

            // 잠시 남았다가 서서히 작아지며 사라짐
            yield return new WaitForSeconds(5f);
            for (float t = 0; t < 1f; t += Time.deltaTime)
            {
                float k = 1f - t;
                foreach (var d in drops) if (d.t != null && d.landed) d.t.localScale = new Vector3(d.t.localScale.x * 0.98f, 0.01f, d.t.localScale.z * 0.98f);
                if (pool != null) pool.transform.localScale = new Vector3(pool.transform.localScale.x * 0.985f, 0.01f, pool.transform.localScale.z * 0.985f);
                if (k <= 0f) break;
                yield return null;
            }
            foreach (var d in drops) if (d.t != null) Destroy(d.t.gameObject);
            if (pool != null) Destroy(pool);
        }

        IEnumerator Chips(Vector3 at, Vector3 dir, int count)
        {
            var mat = Gfx.SharedMat(StoneColor, 0.1f);
            var dust = Gfx.SharedMat(new Color(0.6f, 0.57f, 0.52f), 0.2f);
            var parts = new List<(Transform t, Vector3 v)>();
            for (int i = 0; i < count; i++)
            {
                var go = Gfx.PrimShared(PrimitiveType.Cube, root, i % 3 == 0 ? dust : mat, "Chip");
                go.transform.position = at + Random.insideUnitSphere * 0.15f;
                go.transform.rotation = Random.rotation;
                go.transform.localScale = Vector3.one * Random.Range(0.05f, 0.11f);
                var v = dir * Random.Range(0.5f, 1.8f) + Random.insideUnitSphere * 1.2f + Vector3.up * Random.Range(1.2f, 2.8f);
                parts.Add((go.transform, v));
            }
            for (float t = 0; t < 0.8f; t += Time.deltaTime)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    var (tr, v) = parts[i];
                    if (tr == null) yield break;
                    v.y -= 12f * Time.deltaTime;
                    var np = tr.position + v * Time.deltaTime;
                    if (np.y < FloorY + 0.03f) { np.y = FloorY + 0.03f; v = Vector3.zero; }
                    tr.position = np;
                    parts[i] = (tr, v);
                }
                yield return null;
            }
            yield return new WaitForSeconds(1.5f);
            foreach (var p in parts) if (p.t != null) Destroy(p.t.gameObject);
        }
    }
}
