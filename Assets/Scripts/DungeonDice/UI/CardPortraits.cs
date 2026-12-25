using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DungeonDice
{
    /// <summary>
    /// 카드 상단의 그림. 화면 밖 '촬영장'에 실제 유닛/건물 모델을 세워 작은 RenderTexture로 한 번 찍어 둔다.
    /// 저해상도(60x40)로 찍어 2배로 그리므로 게임 화면과 같은 픽셀아트 느낌이 난다.
    /// - 유닛/건물 카드: 그 모델 (유닛은 상반신 위주)
    /// - 소환 스킬 카드: 소환되는 유닛
    /// - 그 밖의 스킬 카드: 스킬의 타격 이펙트를 잠깐 재생한 장면
    /// 한 프레임에 한 장씩 만들어 끊김을 줄인다.
    /// </summary>
    public class CardPortraits : MonoBehaviour
    {
        public const int Width = 60, Height = 40;
        static readonly Vector3 StudioPos = new Vector3(0f, -500f, 0f);

        static CardPortraits inst;
        readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();
        readonly Queue<CardDef> queue = new Queue<CardDef>();
        readonly HashSet<string> queued = new HashSet<string>();

        Transform studio;
        Camera cam;
        RenderTexture rt;
        Light key, fill, rim;
        bool failed;

        // 그려 둔 카드 그림 (Resources/Art/UI/Card/Art/{카드 또는 아이템 Id}). 있으면 3D 촬영 대신 쓴다
        static readonly Dictionary<string, Texture2D> drawn = new Dictionary<string, Texture2D>();

        public static Texture2D Drawn(string id)
        {
            if (!drawn.TryGetValue(id, out var t)) drawn[id] = t = Resources.Load<Texture2D>("Art/UI/Card/Art/" + id);
            return t;
        }

        public static Texture2D Get(CardDef c)
        {
            if (c == null) return null;
            // 유닛 카드: 대화창과 같은 그린 초상화 (Resources/Art/Portraits/{유닛 Id})
            if (c.Type == CardType.Unit && c.Ref != null)
            {
                if (!drawn.TryGetValue("portrait/" + c.Ref, out var p)) drawn["portrait/" + c.Ref] = p = Resources.Load<Texture2D>("Art/Portraits/" + c.Ref);
                if (p != null) return p;
            }
            var d = Drawn(c.ArtId);
            if (d != null) return d;
            if (inst == null || inst.failed) return null;
            if (inst.cache.TryGetValue(c.ArtId, out var t)) return t;
            inst.Enqueue(c);
            return null;
        }

        /// <summary>모든 카드 그림을 미리 만들어 두도록 예약.</summary>
        public static void Prewarm()
        {
            if (inst == null) return;
            foreach (var c in Database.Cards.Values) inst.Enqueue(c);
        }

        // ── 대화창 초상화 (상반신, 세로) ─────────────────
        public const int PortraitW = 56, PortraitH = 72;
        readonly Dictionary<string, Texture2D> portraitCache = new Dictionary<string, Texture2D>();
        readonly Queue<(UnitDef def, Team team, int grade)> portraitQueue = new Queue<(UnitDef, Team, int)>();
        readonly HashSet<string> portraitQueued = new HashSet<string>();
        RenderTexture portraitRt;

        /// <summary>대화창용 상반신 초상화 (아직 없으면 null, 다음 프레임들에 만든다).</summary>
        public static Texture2D Portrait(Unit u)
        {
            if (u == null || inst == null || inst.failed) return null;
            string key = u.Def.Id + "/" + (int)u.Team + "/" + u.Grade;
            if (inst.portraitCache.TryGetValue(key, out var t)) return t;
            if (inst.portraitQueued.Add(key)) inst.portraitQueue.Enqueue((u.Def, u.Team, u.Grade));
            return null;
        }

        // ── 장비 화면 전신 (배경 없음) ────────────────────
        const int FigureW = 600, FigureH = 840;
        readonly Dictionary<string, Texture2D> figures = new Dictionary<string, Texture2D>();
        (string key, Unit unit)? figureAsk;

        /// <summary>유닛 전신 그림 (든 무기까지, 바탕은 투명). 아직 없으면 null.</summary>
        public static Texture2D Figure(Unit u)
        {
            if (u == null || inst == null || inst.failed) return null;
            string key = $"{u.Def.Id}/{(int)u.Team}/{u.Grade}/{u.Hand1}/{u.Hand2}/{u.UsingAlt}";
            if (inst.figures.TryGetValue(key, out var t)) return t;
            inst.figureAsk = (key, u);
            return null;
        }

        /// <summary>검은 바탕과 흰 바탕으로 두 번 찍어 그 차이로 투명도를 얻는다 (셰이더가 알파를 쓰지 않아도 된다).</summary>
        Texture2D ShootFigure(Unit src)
        {
            EnsureStudio();
            var target = RenderTexture.GetTemporary(FigureW, FigureH, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var active = RenderTexture.active;
            var u = new GameObject("FigureSubject").AddComponent<Unit>();
            try
            {
                u.Init(src.Def, src.Team, Vector2Int.zero, studio);
                if (src.Grade > 0) u.SetGrade(src.Grade);
                u.Hand1 = src.Hand1; u.Hand2 = src.Hand2; u.UsingAlt = src.UsingAlt;
                u.ApplyWeaponVisual();
                u.transform.position = StudioPos;
                u.FaceFront();
                var disc = u.transform.Find("TeamDisc");
                if (disc != null) DestroyImmediate(disc.gameObject);
                var col = u.GetComponent<Collider>();
                if (col != null) DestroyImmediate(col);
                u.RefreshVisualNow();
                if (!Art.TryBounds(u.gameObject, out var b)) b = new Bounds(StudioPos + Vector3.up * 0.5f, Vector3.one);

                float aspect = (float)FigureW / FigureH, h = Mathf.Max(0.3f, b.size.y);
                float ortho = Mathf.Max(h * 0.53f, Mathf.Max(b.size.x, b.size.z) * 0.5f / aspect * 0.95f);
                cam.targetTexture = target;
                cam.aspect = aspect;
                cam.orthographicSize = ortho;
                // 발이 그림 아래쪽에 닿게
                var center = new Vector3(b.center.x, b.min.y + ortho * 0.95f, b.center.z);
                var rot = Quaternion.Euler(4f, 180f + 22f, 0f);
                cam.transform.SetPositionAndRotation(center - rot * Vector3.forward * 10f, rot);
                float s = Mathf.Max(1f, h);
                key.color = new Color(1f, 0.78f, 0.52f);
                fill.color = new Color(0.42f, 0.46f, 0.6f);
                rim.color = new Color(1f, 0.66f, 0.36f);
                key.transform.position = center + new Vector3(1.3f, 1.0f, 1.5f) * s;
                fill.transform.position = center + new Vector3(-1.8f, 0.1f, 1.2f) * s;
                rim.transform.position = center + new Vector3(-0.7f, 0.9f, -1.6f) * s;
                key.range = fill.range = rim.range = 6f * s;

                Color32[] Snap(Color bg)
                {
                    cam.backgroundColor = bg;
                    cam.Render();
                    RenderTexture.active = target;
                    var t = new Texture2D(FigureW, FigureH, TextureFormat.RGBA32, false);
                    t.ReadPixels(new Rect(0, 0, FigureW, FigureH), 0, 0);
                    var p = t.GetPixels32();
                    DestroyImmediate(t);
                    return p;
                }
                var dark = Snap(Color.black);
                var lit = Snap(Color.white);
                for (int i = 0; i < dark.Length; i++)
                {
                    var d = dark[i]; var w = lit[i];
                    int diff = Mathf.Max(w.r - d.r, Mathf.Max(w.g - d.g, w.b - d.b));
                    dark[i] = diff > 127 ? new Color32(0, 0, 0, 0) : new Color32(d.r, d.g, d.b, 255);
                }
                var tex = new Texture2D(FigureW, FigureH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                tex.SetPixels32(dark);
                tex.Apply(false);
                return tex;
            }
            finally
            {
                RenderTexture.active = active;
                cam.targetTexture = prevTarget;
                cam.ResetAspect();
                RenderTexture.ReleaseTemporary(target);
                key.color = new Color(1f, 0.9f, 0.78f);
                fill.color = new Color(0.55f, 0.65f, 1f);
                rim.color = new Color(1f, 0.75f, 0.5f);
                if (u != null) DestroyImmediate(u.gameObject);
            }
        }

        public static CardPortraits Ensure(GameObject host)
        {
            if (inst == null) inst = host.AddComponent<CardPortraits>();
            return inst;
        }

        void Enqueue(CardDef c)
        {
            if (cache.ContainsKey(c.ArtId) || !queued.Add(c.ArtId)) return;
            queue.Enqueue(c);
        }

        void LateUpdate()
        {
            if (failed) return;
            if (figureAsk.HasValue)
            {
                var (key, unit) = figureAsk.Value;
                figureAsk = null;
                if (unit == null || unit.Def == null) return;
                if (figures.Count > 12) { foreach (var o in figures.Values) if (o != null) Destroy(o); figures.Clear(); }
                try { figures[key] = ShootFigure(unit); }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[DungeonDice] 전신 그림 생성 실패 ({unit.Def.Id}): {ex.Message}");
                    figures[key] = null;
                }
                return;
            }
            if (portraitQueue.Count > 0)
            {
                var (def, team, grade) = portraitQueue.Dequeue();
                string key = def.Id + "/" + (int)team + "/" + grade;
                portraitQueued.Remove(key);
                try { portraitCache[key] = ShootPortrait(def, team, grade); }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[DungeonDice] 초상화 생성 실패 ({def.Id}): {ex.Message}");
                    portraitCache[key] = null;
                }
                return;   // 한 프레임에 한 장
            }
            if (queue.Count == 0) return;
            var c = queue.Dequeue();
            queued.Remove(c.ArtId);
            try { cache[c.ArtId] = Shoot(c); }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[DungeonDice] 카드 그림 생성 실패 ({c.ArtId}): {ex.Message}");
                cache[c.ArtId] = null;
            }
        }

        void OnDestroy()
        {
            if (rt != null) rt.Release();
            if (portraitRt != null) portraitRt.Release();
            foreach (var t in cache.Values) if (t != null) Destroy(t);
            foreach (var t in portraitCache.Values) if (t != null) Destroy(t);
            foreach (var t in figures.Values) if (t != null) Destroy(t);
            if (inst == this) inst = null;
        }

        void EnsureStudio()
        {
            if (studio != null) return;
            studio = new GameObject("CardPortraitStudio").transform;
            studio.SetParent(transform, false);
            studio.position = StudioPos;

            rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, antiAliasing = 1 };
            rt.Create();

            var camGo = new GameObject("PortraitCamera");
            camGo.transform.SetParent(studio, false);
            cam = camGo.AddComponent<Camera>();
            cam.enabled = false;               // Render()로만 찍는다
            cam.orthographic = true;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 25f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.targetTexture = rt;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = false;
                data.renderShadows = false;
            }

            key = MakeLight("Key", new Color(1f, 0.9f, 0.78f), 4.5f);
            fill = MakeLight("Fill", new Color(0.55f, 0.65f, 1f), 2f);
            rim = MakeLight("Rim", new Color(1f, 0.75f, 0.5f), 3f);
        }

        Light MakeLight(string n, Color c, float intensity)
        {
            var l = new GameObject(n).AddComponent<Light>();
            l.transform.SetParent(studio, false);
            l.type = LightType.Point;
            l.color = c;
            l.intensity = intensity;
            l.range = 6f;
            l.shadows = LightShadows.None;
            return l;
        }

        static Color Background(CardType t) =>
            t == CardType.Unit ? new Color(0.09f, 0.12f, 0.22f) :
            t == CardType.Building ? new Color(0.2f, 0.13f, 0.07f) : new Color(0.13f, 0.07f, 0.2f);

        /// <summary>
        /// 대화창 초상화: 촛불처럼 따뜻한 주광 + 차가운 역광, 어두운 배경. 사람은 머리~허리, 건물/비석은 전체.
        /// 찍은 뒤 색을 살짝 바래게 하고 가장자리를 어둡게(비네트) 해서 오래된 그림처럼 만든다.
        /// </summary>
        Texture2D ShootPortrait(UnitDef def, Team team, int grade)
        {
            EnsureStudio();
            if (portraitRt == null)
            {
                portraitRt = new RenderTexture(PortraitW, PortraitH, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, antiAliasing = 1 };
                portraitRt.Create();
            }
            var prevTarget = cam.targetTexture;
            cam.targetTexture = portraitRt;
            cam.backgroundColor = team == Team.Player ? new Color(0.2f, 0.17f, 0.24f) : new Color(0.27f, 0.17f, 0.11f);

            var u = new GameObject("PortraitSubject").AddComponent<Unit>();
            try
            {
                u.Init(def, team, Vector2Int.zero, studio);
                if (grade > 0) u.SetGrade(grade);
                u.transform.position = StudioPos;
                u.FaceFront();
                var disc = u.transform.Find("TeamDisc");
                if (disc != null) DestroyImmediate(disc.gameObject);
                var col = u.GetComponent<Collider>();
                if (col != null) DestroyImmediate(col);
                u.RefreshVisualNow();
                if (!Art.TryBounds(u.gameObject, out var b)) b = new Bounds(StudioPos + Vector3.up * 0.5f, Vector3.one);

                float aspect = (float)PortraitW / PortraitH;
                float h = Mathf.Max(0.3f, b.size.y);
                float wHalf = Mathf.Max(b.size.x, b.size.z) * 0.5f;
                bool character = !def.IsBuilding;
                float ortho;
                Vector3 center;
                if (character)
                {
                    ortho = Mathf.Max(h * 0.36f, wHalf / aspect * 0.95f);                  // 머리~허리
                    center = new Vector3(b.center.x, b.max.y - ortho * 0.88f, b.center.z);
                }
                else
                {
                    ortho = Mathf.Max(h * 0.56f, wHalf / aspect * 1.1f);
                    center = b.center;
                }
                cam.orthographicSize = ortho;
                cam.aspect = aspect;
                var rot = Quaternion.Euler(6f, 180f + 24f, 0f);
                cam.transform.SetPositionAndRotation(center - rot * Vector3.forward * 10f, rot);

                float s = Mathf.Max(1f, h);
                key.color = new Color(1f, 0.82f, 0.6f);   // 촛불
                fill.color = new Color(0.45f, 0.5f, 0.85f);
                rim.color = new Color(1f, 0.9f, 0.7f);
                key.transform.position = center + new Vector3(1.2f, 0.9f, 1.6f) * s;
                fill.transform.position = center + new Vector3(-1.7f, 0.1f, 1.1f) * s;
                rim.transform.position = center + new Vector3(-0.4f, 1.3f, -1.7f) * s;
                key.range = fill.range = rim.range = 6f * s;

                cam.Render();

                var prev = RenderTexture.active;
                RenderTexture.active = portraitRt;
                var tex = new Texture2D(PortraitW, PortraitH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                tex.ReadPixels(new Rect(0, 0, PortraitW, PortraitH), 0, 0);
                RenderTexture.active = prev;
                var px = tex.GetPixels32();
                for (int y = 0; y < PortraitH; y++)
                for (int x = 0; x < PortraitW; x++)
                {
                    int i = y * PortraitW + x;
                    var c = px[i];
                    float lum = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
                    float dx = (x + 0.5f) / PortraitW - 0.5f, dy = (y + 0.5f) / PortraitH - 0.45f;
                    float vig = Mathf.Clamp01(1.15f - (dx * dx * 2.2f + dy * dy * 1.6f) * 1.6f);
                    float r = Mathf.Lerp(c.r, lum * 1.08f, 0.18f) * vig;
                    float g = Mathf.Lerp(c.g, lum * 0.98f, 0.18f) * vig;
                    float bl = Mathf.Lerp(c.b, lum * 0.8f, 0.18f) * vig;
                    px[i] = new Color32((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(bl, 0, 255), 255);
                }
                tex.SetPixels32(px);
                tex.Apply(false);
                return tex;
            }
            finally
            {
                // 카드 촬영 설정으로 되돌리기
                cam.targetTexture = prevTarget;
                cam.ResetAspect();
                key.color = new Color(1f, 0.9f, 0.78f);
                fill.color = new Color(0.55f, 0.65f, 1f);
                rim.color = new Color(1f, 0.75f, 0.5f);
                if (u != null) DestroyImmediate(u.gameObject);
            }
        }

        Texture2D Shoot(CardDef c)
        {
            EnsureStudio();
            cam.backgroundColor = Background(c.Type);

            UnitDef unitDef = null;
            AbilityDef ability = null;
            if (c.Type == CardType.Skill)
            {
                ability = Database.Ability(c.Ref);
                foreach (var e in ability.Effects)
                    if (e.Kind == EffectKind.Summon) unitDef = Database.Unit(e.SummonId);
            }
            else unitDef = Database.Unit(c.Ref);

            GameObject subject = null;
            Bounds b;
            bool character = false;
            if (unitDef != null)
            {
                var u = new GameObject("PortraitSubject").AddComponent<Unit>();
                u.Init(unitDef, Team.Player, Vector2Int.zero, studio);
                u.transform.position = StudioPos;
                u.FaceFront();
                var disc = u.transform.Find("TeamDisc");
                if (disc != null) DestroyImmediate(disc.gameObject);
                var col = u.GetComponent<Collider>();
                if (col != null) DestroyImmediate(col);
                u.RefreshVisualNow();
                subject = u.gameObject;
                character = !unitDef.IsBuilding;
                if (!Art.TryBounds(subject, out b)) b = new Bounds(StudioPos + Vector3.up * 0.5f, Vector3.one);
            }
            else
            {
                subject = ability != null ? Art.Vfx(ability.ImpactVfx, StudioPos + Vector3.up * 0.3f, 0.32f * ability.ImpactScale, 0f, studio) : null;
                if (subject != null)
                    foreach (var ps in subject.GetComponentsInChildren<ParticleSystem>(true))
                        if (ps.transform.parent == null || ps.transform.parent.GetComponentInParent<ParticleSystem>() == null)
                            ps.Simulate(0.45f, true, true);
                b = new Bounds(StudioPos + Vector3.up * 0.45f, new Vector3(1.2f, 1.1f, 1.2f));
            }

            // 구도: 유닛은 머리~무릎, 건물/이펙트는 전체
            float aspect = (float)Width / Height;
            float h = Mathf.Max(0.3f, b.size.y);
            float wHalf = Mathf.Max(b.size.x, b.size.z) * 0.5f;
            Vector3 center;
            float ortho;
            if (character)
            {
                ortho = Mathf.Max(h * 0.42f, wHalf / aspect * 1.05f);
                center = new Vector3(b.center.x, b.max.y - ortho * 0.92f, b.center.z);
            }
            else
            {
                ortho = Mathf.Max(h * 0.58f, wHalf / aspect * 1.15f);
                center = b.center;
            }
            cam.orthographicSize = ortho;
            var rot = Quaternion.Euler(10f, 180f + 28f, 0f);   // 정면에서 약간 비스듬히 (모델은 +Z를 바라봄)
            cam.transform.SetPositionAndRotation(center - rot * Vector3.forward * 10f, rot);

            float s = Mathf.Max(1f, h);
            key.transform.position = center + new Vector3(1.0f, 1.2f, 1.8f) * s;
            fill.transform.position = center + new Vector3(-1.6f, 0.2f, 1.2f) * s;
            rim.transform.position = center + new Vector3(0.3f, 1.4f, -1.6f) * s;
            key.range = fill.range = rim.range = 6f * s;

            cam.Render();

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply(false);
            RenderTexture.active = prev;

            if (subject != null) DestroyImmediate(subject);
            return tex;
        }
    }
}
