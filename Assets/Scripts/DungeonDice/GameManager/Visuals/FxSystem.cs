using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 피격 연출. 파티클 에셋 대신 작은 큐브로 만든다 (픽셀화 화면에서 깔끔하게 보이도록).
    /// 유닛: 피가 튀고 바닥에 핏자국 / 건물: 돌 조각과 부스러기.
    /// </summary>
    public class FxSystem
    {
        readonly GameManager gm;
        public FxSystem(GameManager gm) { this.gm = gm; }

        internal static readonly Color BloodColor = new Color(0.5f, 0.02f, 0.03f);
        internal static readonly Color BloodDark = new Color(0.28f, 0.01f, 0.02f);
        internal static readonly Color StoneColor = new Color(0.42f, 0.4f, 0.38f);

        internal void HitFx(Unit t, Vector3 from, int dmg, bool crit = false)
        {
            if (t == null || gm.root == null || t.Hidden) return;
            var center = t.transform.position + Vector3.up * Mathf.Min(t.VisualHeight * 0.6f, 1.6f);
            var dir = t.transform.position - from;
            dir.y = 0f;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Random.insideUnitSphere.normalized;

            gm.StartCoroutine(ImpactStreaks(center, t.IsBuilding ? new Color(1f, 0.9f, 0.7f) : crit ? new Color(1f, 0.85f, 0.3f) : Color.white, crit ? 8 : 4, crit ? 1.8f : 1f));
            if (t.IsBuilding) { gm.StartCoroutine(Chips(center, dir, 6 + Mathf.Min(dmg, 6))); return; }
            var kind = BloodOf(t.Def);
            if (kind == BloodKind.Dust) { gm.StartCoroutine(Chips(center, dir, (6 + Mathf.Min(dmg, 6)) * (crit ? 2 : 1), BoneColor)); return; }
            gm.StartCoroutine(Blood(center, dir, (10 + Mathf.Min(dmg * 2, 10)) * (crit ? 3 : 1), kind, crit));
        }

        // 썩은 시체: 검고 끈적 / 오크 · 고블린 · 슬라임: 초록 / 해골 · 유령: 피 대신 뼛가루
        internal static readonly HashSet<string> RottenBlood = new HashSet<string> { "ghoul", "zombie", "ghoul_matron", "plague_lord", "stalker" };
        internal static readonly HashSet<string> GreenBlood = new HashSet<string> { "orc", "orc_warlord", "gold_goblin", "slime", "king_slime", "boss_slime", "king_slime_1", "king_slime_2", "king_slime_3" };
        internal static readonly HashSet<string> NoBlood = new HashSet<string> { "skeleton", "skel_archer", "skel_mage", "bone_knight", "wraith", "wraith_lord", "wisp" };
        internal static readonly Color BoneColor = new Color(0.78f, 0.74f, 0.64f);

        internal static BloodKind BloodOf(UnitDef d) =>
            d == null ? BloodKind.Red : RottenBlood.Contains(d.Id) ? BloodKind.Rotten : GreenBlood.Contains(d.Id) ? BloodKind.Green
            : NoBlood.Contains(d.Id) ? BloodKind.Dust : BloodKind.Red;

        internal static void BloodColors(BloodKind k, out Color drop, out Color pool)
        {
            switch (k)
            {
                case BloodKind.Rotten: drop = new Color(0.07f, 0.06f, 0.05f); pool = new Color(0.04f, 0.04f, 0.03f); break;
                case BloodKind.Green: drop = new Color(0.22f, 0.5f, 0.08f); pool = new Color(0.12f, 0.3f, 0.05f); break;
                default: drop = BloodColor; pool = BloodDark; break;
            }
        }

        internal IEnumerator ImpactStreaks(Vector3 at, Color c, int n = 4, float size = 1f)
        {
            var mat = Gfx.SharedMat(c, 3f);
            var list = new List<Transform>();
            float a0 = Random.Range(0f, 90f);
            for (int i = 0; i < n; i++)
            {
                var go = Gfx.PrimShared(PrimitiveType.Cube, gm.root, mat, "Streak");
                go.transform.position = at;
                go.transform.rotation = Quaternion.LookRotation(gm.Cam.transform.forward) * Quaternion.Euler(0, 0, a0 + i * 360f / n);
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
            foreach (var t in list) if (t != null) UnityEngine.Object.Destroy(t.gameObject);
        }

        /// <summary>
        /// 피 튀김: 맞은 반대쪽으로 (조금씩 흩어짐), 큼직한 큐브 방울이 8fps 단계로 움직인다 (픽셀화 화면에 맞춤).
        /// 끈적한 피(썩은 시체)는 느리게 늘어지며 떨어지고 바닥에 크게 고인다.
        /// </summary>
        internal IEnumerator Blood(Vector3 at, Vector3 dir, int count, BloodKind kind, bool crit)
        {
            BloodColors(kind, out var dropCol, out var poolCol);
            bool sticky = kind == BloodKind.Rotten;
            var mat = Gfx.SharedMat(dropCol, kind == BloodKind.Green ? 0.6f : 0.35f);
            float speed = sticky ? 0.55f : 1f, grav = sticky ? 8f : 14f;
            var drops = new List<(Transform t, Vector3 v, bool landed)>();
            for (int i = 0; i < count; i++)
            {
                var go = Gfx.PrimShared(PrimitiveType.Cube, gm.root, mat, "Blood");
                go.transform.position = at + Random.insideUnitSphere * 0.08f;
                go.transform.localScale = Vector3.one * Random.Range(0.07f, crit ? 0.15f : 0.12f);
                var v = (dir * Random.Range(0.8f, crit ? 3.4f : 2.6f) + Random.insideUnitSphere * (crit ? 1.6f : 1.1f) + Vector3.up * Random.Range(0.8f, crit ? 3f : 2.4f)) * speed;
                drops.Add((go.transform, v, false));
            }
            // 발밑 핏자국 (치명타 · 끈적한 피는 크게)
            float ps = (crit ? 1.6f : 1f) * (sticky ? 1.4f : 1f);
            var pool = Gfx.PrimShared(PrimitiveType.Cube, gm.root, Gfx.SharedMat(poolCol, 0.15f), "BloodPool");
            pool.transform.position = new Vector3(at.x, GameManager.FloorY + 0.012f, at.z);
            pool.transform.rotation = Quaternion.Euler(0, Random.Range(0f, 90f), 0);
            pool.transform.localScale = new Vector3(Random.Range(0.25f, 0.4f) * ps, 0.01f, Random.Range(0.2f, 0.32f) * ps);

            float step = 1f / ModelAnimator.Fps;
            for (float t = 0; t < (sticky ? 1.4f : 0.9f); t += step)
            {
                for (int i = 0; i < drops.Count; i++)
                {
                    var (tr, v, landed) = drops[i];
                    if (tr == null) yield break;
                    if (landed) continue;
                    v.y -= grav * step;
                    var np = tr.position + v * step;
                    if (np.y <= GameManager.FloorY + 0.01f)
                    {
                        // 바닥에 닿으면 납작한 핏방울로 (끈적하면 더 넓게 퍼짐)
                        np.y = GameManager.FloorY + 0.01f;
                        float s = tr.localScale.x * Random.Range(1.3f, 2f) * (sticky ? 1.5f : 1f);
                        tr.localScale = new Vector3(s, 0.01f, s * Random.Range(0.7f, 1.2f));
                        tr.rotation = Quaternion.Euler(0, Random.Range(0f, 90f), 0);
                        landed = true;
                    }
                    else if (sticky)
                    {
                        // 끈적한 방울: 떨어지면서 세로로 늘어짐
                        float b = tr.localScale.x;
                        tr.localScale = new Vector3(b, Mathf.Min(b * 2.6f, tr.localScale.y + b * 0.35f), b);
                    }
                    tr.position = np;
                    drops[i] = (tr, v, landed);
                }
                yield return new WaitForSeconds(step);
            }

            // 잠시 남았다가 서서히 작아지며 사라짐
            yield return new WaitForSeconds(sticky ? 7f : 5f);
            for (float t = 0; t < 1f; t += Time.deltaTime)
            {
                foreach (var d in drops) if (d.t != null && d.landed) d.t.localScale = new Vector3(d.t.localScale.x * 0.98f, 0.01f, d.t.localScale.z * 0.98f);
                if (pool != null) pool.transform.localScale = new Vector3(pool.transform.localScale.x * 0.985f, 0.01f, pool.transform.localScale.z * 0.985f);
                yield return null;
            }
            foreach (var d in drops) if (d.t != null) UnityEngine.Object.Destroy(d.t.gameObject);
            if (pool != null) UnityEngine.Object.Destroy(pool);
        }

        internal static readonly Color[] DirtColors = { new Color(0.32f, 0.25f, 0.18f), new Color(0.42f, 0.36f, 0.28f), new Color(0.24f, 0.2f, 0.16f), new Color(0.5f, 0.47f, 0.42f) };

        /// <summary>
        /// 흙 · 돌 덩어리 분출 (웜): 둥근 파티클 대신 각진 큐브, 8fps 단계로 움직임 (픽셀 화면에 맞춤).
        /// 굵은 먼지 덩이는 천천히 떠오르며 줄어든다. ground = 떨어져 멈출 바닥 높이.
        /// </summary>
        internal IEnumerator DirtBurst(Vector3 at, Vector3 dir, int count, float power, float ground)
        {
            var parts = new List<(Transform t, Vector3 v, bool dust, float s0)>();
            for (int i = 0; i < count; i++)
            {
                bool dust = i % 3 == 0;
                var mat = Gfx.SharedMat(dust ? new Color(0.55f, 0.5f, 0.44f) : DirtColors[Random.Range(0, DirtColors.Length)], dust ? 0.15f : 0.05f);
                var go = Gfx.PrimShared(PrimitiveType.Cube, gm.root, mat, dust ? "DirtDust" : "Dirt");
                go.transform.position = at + Random.insideUnitSphere * 0.3f;
                go.transform.rotation = Quaternion.Euler(0f, Random.Range(0, 4) * 90f + 45f, 0f);
                float s = dust ? Random.Range(0.14f, 0.24f) : Random.Range(0.06f, 0.14f);
                go.transform.localScale = Vector3.one * s;
                var v = dir * Random.Range(1.5f, 4f) * power + Random.insideUnitSphere * 1.6f * power;
                if (dust) v *= 0.35f;
                parts.Add((go.transform, v, dust, s));
            }
            float step = 1f / ModelAnimator.Fps, life = 1.2f;
            for (float t = 0; t < life; t += step)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    var (tr, v, dust, s0) = parts[i];
                    if (tr == null) yield break;
                    if (dust) { v *= 0.7f; v.y += 0.4f * step * 8f; tr.localScale = Vector3.one * s0 * Mathf.Max(0f, 1f - t / life); }
                    else v.y -= 12f * step;
                    var np = tr.position + v * step;
                    if (!dust && np.y < ground + 0.03f && v.y < 0f) { np.y = ground + 0.03f; v = Vector3.zero; }
                    tr.position = np;
                    parts[i] = (tr, v, dust, s0);
                }
                yield return new WaitForSeconds(step);
            }
            yield return new WaitForSeconds(0.8f);
            foreach (var p in parts) if (p.t != null) UnityEngine.Object.Destroy(p.t.gameObject);
        }

        internal static readonly Color SummonAlly = new Color(0.35f, 0.6f, 1f), SummonDark = new Color(0.6f, 0.2f, 0.85f);

        /// <summary>
        /// 소환: 바닥에 룬 마법진이 그려지고, 가는 빛줄기들과 함께 유닛이 떠오른 뒤 재처럼 흩어진다. 폭발 파티클 대신 큐브로 (픽셀 화면에 맞춤).
        /// u를 주면 그 유닛이 마법진에서 솟아오른다.
        /// </summary>
        internal void Summon(Vector3 at, Color c, Unit u = null) => gm.StartCoroutine(SummonCircle(at, c, u));

        internal IEnumerator SummonCircle(Vector3 at, Color c, Unit u)
        {
            const float Draw = 0.3f, Rise = 0.45f, Fade = 0.5f, R = 0.44f;
            const int Seg = 16, Motes = 12, Rays = 14;
            var root = new GameObject("SummonFx").transform;
            root.SetParent(gm.root, false);
            root.position = at + Vector3.up * 0.03f;
            var line = Gfx.SharedMat(c, 0.7f);
            var core = Gfx.SharedMat(Color.Lerp(c, Color.white, 0.4f), 1.2f);

            // 바깥 고리 + 겹친 삼각형 둘 (룬)
            var ring = new List<Transform>();
            Transform Bar(Vector3 a, Vector3 b, float w)
            {
                var t = Gfx.PrimShared(PrimitiveType.Cube, root, line, "Rune").transform;
                t.localPosition = (a + b) * 0.5f;
                t.localRotation = Quaternion.LookRotation(b - a);
                t.localScale = new Vector3(w, 0.012f, (b - a).magnitude);
                ring.Add(t);
                return t;
            }
            Vector3 P(float deg, float r) => new Vector3(Mathf.Sin(deg * Mathf.Deg2Rad) * r, 0f, Mathf.Cos(deg * Mathf.Deg2Rad) * r);
            for (int i = 0; i < Seg; i++) Bar(P(i * 360f / Seg, R), P((i + 1) * 360f / Seg, R), 0.035f);
            for (int i = 0; i < 6; i++) Bar(P(i * 60f, R * 0.92f), P(i * 60f + 120f, R * 0.92f), 0.022f);
            foreach (var t in ring) t.gameObject.SetActive(false);

            var rays = new List<(Transform t, float height)>();
            for (int i = 0; i < Rays; i++)
            {
                var t = Gfx.PrimShared(PrimitiveType.Cube, root, i % 3 == 0 ? core : line, "Ray").transform;
                t.localPosition = P(i * 360f / Rays, R * (i % 2 == 0 ? 1f : 0.78f));
                t.gameObject.SetActive(false);
                rays.Add((t, Random.Range(0.45f, 1.25f)));
            }
            var light = Gfx.PointLight(root, Vector3.up * 0.5f, c, 2.6f, 0f);
            var motes = new List<(Transform t, float deg, float r, float speed)>();
            for (int i = 0; i < Motes; i++)
            {
                var t = Gfx.PrimShared(PrimitiveType.Cube, root, i % 3 == 0 ? core : line, "Mote").transform;
                t.gameObject.SetActive(false);
                motes.Add((t, i * 360f / Motes, Random.Range(0.2f, R), Random.Range(0.9f, 1.9f)));
            }
            if (u != null) u.transform.localScale = Vector3.one * 0.01f;

            float step = 1f / (ModelAnimator.Fps * 2f), start = Time.time;
            for (float t = 0f; t < Draw + Rise + Fade; t = Time.time - start)
            {
                if (root == null) { if (u != null) u.transform.localScale = Vector3.one; yield break; }
                float draw = Mathf.Clamp01(t / Draw), rise = Mathf.Clamp01((t - Draw) / Rise), fade = Mathf.Clamp01((t - Draw - Rise) / Fade);
                root.localRotation = Quaternion.Euler(0f, t * 40f, 0f);
                for (int i = 0; i < ring.Count; i++)
                {
                    ring[i].gameObject.SetActive(i < draw * ring.Count);
                    var s = ring[i].localScale;
                    ring[i].localScale = new Vector3((i < Seg ? 0.035f : 0.022f) * (1f - fade), s.y, s.z);
                }
                // 빛줄기: 마법진 둘레에서 솟았다가 위로 빠지며 가늘어진다
                float wide = Mathf.Sin(Mathf.Clamp01((t - Draw) / (Rise + Fade * 0.5f)) * Mathf.PI);
                foreach (var (ray, height) in rays)
                {
                    float h = height * wide;
                    ray.gameObject.SetActive(h > 0.03f);
                    ray.localScale = new Vector3(0.022f * wide, h, 0.022f * wide);
                    ray.localPosition = new Vector3(ray.localPosition.x, h * 0.5f + fade * height, ray.localPosition.z);
                }
                light.intensity = 2.4f * Mathf.Max(draw * 0.5f, wide) * (1f - fade);
                foreach (var (m, deg, r, speed) in motes)
                {
                    float k = t - Draw * 0.6f, y = k * speed;
                    m.gameObject.SetActive(k > 0f);
                    m.localPosition = P(deg + t * 90f, r) + Vector3.up * y;
                    m.localScale = Vector3.one * 0.055f * Mathf.Clamp01(1f - k / (Rise + Fade));
                }
                // 납작한 그림자에서 제 키로 자라며 나타난다 (통통 튀지 않게)
                if (u != null && rise > 0f)
                {
                    float e = Mathf.SmoothStep(0f, 1f, rise);
                    u.transform.localScale = new Vector3(Mathf.Lerp(0.55f, 1f, e), Mathf.Max(0.01f, e), Mathf.Lerp(0.55f, 1f, e));
                }
                yield return new WaitForSeconds(step);
            }
            if (u != null) u.transform.localScale = Vector3.one;
            if (root != null) UnityEngine.Object.Destroy(root.gameObject);
        }

        internal IEnumerator Chips(Vector3 at, Vector3 dir, int count, Color? tint = null)
        {
            var mat = Gfx.SharedMat(tint ?? StoneColor, 0.1f);
            var dust = Gfx.SharedMat(new Color(0.6f, 0.57f, 0.52f), 0.2f);
            var parts = new List<(Transform t, Vector3 v)>();
            for (int i = 0; i < count; i++)
            {
                var go = Gfx.PrimShared(PrimitiveType.Cube, gm.root, i % 3 == 0 ? dust : mat, "Chip");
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
                    if (np.y < GameManager.FloorY + 0.03f) { np.y = GameManager.FloorY + 0.03f; v = Vector3.zero; }
                    tr.position = np;
                    parts[i] = (tr, v);
                }
                yield return null;
            }
            yield return new WaitForSeconds(1.5f);
            foreach (var p in parts) if (p.t != null) UnityEngine.Object.Destroy(p.t.gameObject);
        }
    }

    internal enum BloodKind { Red, Rotten, Green, Dust }
}
