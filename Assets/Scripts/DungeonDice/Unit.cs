using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>맵 위의 유닛/건물. 로직 상태와 외형(모델, 애니메이션, 색)을 함께 가진다.</summary>
    public class Unit : MonoBehaviour
    {
        public UnitDef Def { get; private set; }
        public Team Team { get; private set; }
        public int Hp;
        public int Mp;
        public int Shield;
        public Stance Stance;
        public bool StanceLocked;     // 태세 중 능력치 변화가 생겨 이번 턴엔 바꿀 수 없음
        public Vector2Int Pos;
        public int Ap;
        public int BonusAp;
        public bool Rolled;
        public bool Aggro;
        public bool Dead;
        public bool StunnedThisTurn;

        // 저주 상자 시련 보상 (영구)
        public int BonusAtk;
        public int BonusMaxHp;
        public int BonusApPerTurn;
        public readonly List<Status> Statuses = new List<Status>();

        public bool IsPlayer => Team == Team.Player;
        public bool IsBuilding => Def.IsBuilding;
        public int MaxHp => Def.MaxHp + BonusMaxHp;
        public int MaxMp => Def.MaxMp;

        // 이번 턴 행동 기록 (행동 요약용)
        public int MovedThisTurn;
        public readonly List<string> ActionsThisTurn = new List<string>();
        public bool AttackedThisTurn;
        public string StanceThisTurn;     // 방어 / 휴식 / 매복

        public void ResetTurnLog()
        {
            MovedThisTurn = 0;
            ActionsThisTurn.Clear();
            AttackedThisTurn = false;
            StanceThisTurn = null;
        }

        /// <summary>"이동 3칸 · 베기 2회" 형태의 이번 턴 요약.</summary>
        public string TurnSummary()
        {
            var parts = new List<string>();
            if (MovedThisTurn > 0) parts.Add($"이동 {MovedThisTurn}칸");
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (var a in ActionsThisTurn)
            {
                if (!counts.ContainsKey(a)) { counts[a] = 0; order.Add(a); }
                counts[a]++;
            }
            foreach (var a in order) parts.Add(counts[a] > 1 ? $"{a} {counts[a]}회" : a);
            if (StanceThisTurn != null) parts.Add(StanceThisTurn);
            return parts.Count > 0 ? string.Join(" · ", parts) : "행동 없음";
        }
        public bool Flying => Def.Flying;

        /// <summary>공중 유닛이 떠 있는 높이.</summary>
        public const float FlyHeight = 0.85f;
        public float VisualHeight { get; private set; }
        public Transform Visual { get; private set; }
        /// <summary>모델이 붙는 피벗. 코드 애니메이션(뼈대 없는 모델)과 피격 반동은 여기에 적용된다.</summary>
        public Transform Body { get; private set; }
        public bool Hidden { get; private set; }

        /// <summary>주사위를 굴렸고 AP를 모두 쓴 플레이어 유닛.</summary>
        public bool Exhausted => IsPlayer && !IsBuilding && Rolled && Ap <= 0;

        public static readonly Color PlayerTeam = new Color(0.25f, 0.55f, 1f);
        public static readonly Color EnemyTeam = new Color(0.95f, 0.25f, 0.2f);

        ModelAnimator animator;
        readonly List<(Renderer r, int index, Color baseColor)> tintTargets = new List<(Renderer, int, Color)>();
        MaterialPropertyBlock mpb;
        float flash;
        Color flashColor = Color.white;
        Color lastApplied = new Color(-1, -1, -1);
        Transform wingL, wingR, orbit;
        float flyPhase;

        public void Init(UnitDef def, Team team, Vector2Int pos, Transform parent)
        {
            Def = def;
            Team = team;
            Hp = def.MaxHp;
            Mp = def.MaxMp;
            Pos = pos;
            Aggro = team == Team.Player;
            procSeed = Random.value * 6f;
            name = (team == Team.Player ? "P_" : "E_") + def.Id;
            transform.SetParent(parent, false);
            transform.position = GameManager.GridToWorld(pos);

            // 팀 표시 원판
            var disc = Gfx.Prim(def.IsBuilding ? PrimitiveType.Cube : PrimitiveType.Cylinder, transform,
                new Vector3(0, 0.015f, 0), def.IsBuilding ? new Vector3(0.92f, 0.02f, 0.92f) : new Vector3(0.8f, 0.012f, 0.8f),
                team == Team.Player ? PlayerTeam : EnemyTeam, false, 0.8f, "TeamDisc");
            disc.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Visual = new GameObject("Visual").transform;
            Visual.SetParent(transform, false);
            Body = new GameObject("Body").transform;
            Body.SetParent(Visual, false);

            var model = def.Procedural != null ? null : Art.SpawnModel(def.Model, Body, def.Height, def.Footprint, Color.white);
            if (def.Procedural != null) BuildProcedural(def);
            else if (model != null)
            {
                Art.TryBounds(model, out var b);
                VisualHeight = Mathf.Max(0.5f, b.max.y - transform.position.y);
                var anim = model.GetComponentInChildren<Animator>();
                var clips = Art.Clips(def.AnimSet);
                // 뼈대 없는 모델(구울 등)은 아바타가 비어 있어 휴머노이드 클립을 재생할 수 없다 -> 코드 애니메이션 사용
                bool rigged = anim != null && anim.avatar != null && anim.avatar.isValid;
                if (anim != null && !rigged) { anim.enabled = false; anim = null; }
                if (anim != null && clips != null)
                {
                    animator = model.AddComponent<ModelAnimator>();
                    if (!animator.Init(anim, clips)) { Destroy(animator); animator = null; }
                }
                else if (anim != null) anim.enabled = false;   // 클립이 없으면 T포즈 대신 기본 포즈 유지
            }
            else BuildFallback(def);

            if (def.Flying)
            {
                Visual.localPosition = Vector3.up * FlyHeight;
                VisualHeight += FlyHeight;
                flyPhase = Random.value * 10f;
            }

            if (!string.IsNullOrEmpty(def.Vfx))
                Art.Vfx(def.Vfx, transform.position + Vector3.up * (VisualHeight * 0.85f), 0.35f, 0f, transform);

            CollectTintTargets();

            // 클릭 판정용 콜라이더 (모델의 콜라이더는 제거됨)
            var col = gameObject.AddComponent<BoxCollider>();
            if (def.Flying)
            {
                // 공중 유닛은 몸체 높이만 판정 (아래 칸의 지상 유닛과 구분)
                col.center = new Vector3(0, (FlyHeight + VisualHeight) * 0.5f, 0);
                col.size = new Vector3(0.7f, Mathf.Max(0.4f, VisualHeight - FlyHeight), 0.7f);
            }
            else
            {
                col.center = new Vector3(0, VisualHeight * 0.5f, 0);
                col.size = new Vector3(0.8f, Mathf.Max(0.4f, VisualHeight), 0.8f);
            }

            if (!IsBuilding) FaceYaw(team == Team.Player ? 0f : 180f);
        }

        void BuildFallback(UnitDef def)
        {
            float s = def.Height / 1.1f;
            Vector3 scale;
            float h;
            switch (def.FallbackShape)
            {
                case PrimitiveType.Sphere: scale = new Vector3(0.65f, 0.5f, 0.65f) * s; h = 0.5f * s; break;
                case PrimitiveType.Cylinder: scale = new Vector3(0.55f, 0.42f, 0.55f) * s; h = 0.84f * s; break;
                case PrimitiveType.Cube: scale = new Vector3(0.6f, 0.8f, 0.6f) * s; h = 0.8f * s; break;
                default: scale = new Vector3(0.45f, 0.4f, 0.45f) * s; h = 0.8f * s; break;
            }
            Gfx.Prim(def.FallbackShape, Body, new Vector3(0, h / 2f + 0.03f, 0), scale, def.FallbackColor, false, 0f, "Body");
            VisualHeight = h + 0.03f;
            if (!def.IsBuilding && def.FallbackShape != PrimitiveType.Sphere)
            {
                float hs = 0.3f * s;
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0, h + 0.03f + hs * 0.4f, 0), Vector3.one * hs,
                    new Color(0.95f, 0.8f, 0.65f), false, 0f, "Head");
                VisualHeight += hs * 0.9f;
            }
        }

        /// <summary>모델 에셋이 없는 공중 유닛의 외형 (프리미티브 조합).</summary>
        void BuildProcedural(UnitDef def)
        {
            float s = def.Height / 0.5f;
            if (def.Procedural == "bat")
            {
                var body = new Color(0.22f, 0.12f, 0.24f);
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0, 0.2f * s, 0), new Vector3(0.3f, 0.26f, 0.3f) * s, body, false, 0f, "Body");
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0, 0.36f * s, 0.06f * s), Vector3.one * 0.2f * s, body, false, 0f, "Head");
                // 귀 + 붉은 눈
                Gfx.Prim(PrimitiveType.Cube, Body, new Vector3(-0.06f * s, 0.47f * s, 0.05f * s), new Vector3(0.04f, 0.1f, 0.04f) * s, body, false);
                Gfx.Prim(PrimitiveType.Cube, Body, new Vector3(0.06f * s, 0.47f * s, 0.05f * s), new Vector3(0.04f, 0.1f, 0.04f) * s, body, false);
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(-0.045f * s, 0.38f * s, 0.15f * s), Vector3.one * 0.045f * s, new Color(1f, 0.15f, 0.1f), false, 4f);
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0.045f * s, 0.38f * s, 0.15f * s), Vector3.one * 0.045f * s, new Color(1f, 0.15f, 0.1f), false, 4f);
                wingL = Wing(-1, s, new Color(0.3f, 0.16f, 0.3f));
                wingR = Wing(1, s, new Color(0.3f, 0.16f, 0.3f));
                VisualHeight = 0.5f * s;
            }
            else // wisp
            {
                var c = def.FallbackColor;
                Gfx.Prim(PrimitiveType.Sphere, Body, new Vector3(0, 0.3f * s, 0), Vector3.one * 0.3f * s, c, false, 2.5f, "Core");
                orbit = new GameObject("Orbit").transform;
                orbit.SetParent(Body, false);
                orbit.localPosition = new Vector3(0, 0.3f * s, 0);
                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.PI * 2f / 3f;
                    Gfx.Prim(PrimitiveType.Sphere, orbit, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.32f * s, Vector3.one * 0.08f * s, Color.white, false, 3f);
                }
                Art.Vfx("vfx_arcane_idle", Body.position + Vector3.up * 0.25f * s, 0.18f, 0f, Body);
                Gfx.PointLight(Body, new Vector3(0, 0.3f * s, 0), c, 2.2f, 1.2f);
                VisualHeight = 0.6f * s;
            }
        }

        Transform Wing(int side, float s, Color c)
        {
            var pivot = new GameObject(side < 0 ? "WingL" : "WingR").transform;
            pivot.SetParent(Body, false);
            pivot.localPosition = new Vector3(side * 0.12f * s, 0.25f * s, 0);
            Gfx.Prim(PrimitiveType.Cube, pivot, new Vector3(side * 0.22f * s, 0, 0), new Vector3(0.44f, 0.03f, 0.26f) * s, c, false, 0f, "Wing");
            return pivot;
        }

        /// <summary>공중 유닛: 위아래로 떠다니고 날개짓 (픽셀 느낌을 위해 8fps로 끊음).</summary>
        void UpdateFlight()
        {
            float t = Mathf.Floor((Time.time + flyPhase) * 8f) / 8f;
            Visual.localPosition = Vector3.up * (FlyHeight + Mathf.Sin(t * 2.6f) * 0.07f);
            float flap = Mathf.Sin(t * 14f) * 40f;
            if (wingL != null) wingL.localRotation = Quaternion.Euler(0, 0, flap);
            if (wingR != null) wingR.localRotation = Quaternion.Euler(0, 0, -flap);
            if (orbit != null) orbit.localRotation = Quaternion.Euler(0, t * 120f, 0);
        }

        void CollectTintTargets()
        {
            mpb = new MaterialPropertyBlock();
            foreach (var r in Visual.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].HasProperty("_BaseColor")) continue;
                    tintTargets.Add((r, i, mats[i].GetColor("_BaseColor")));
                }
            }
        }

        // ── 연출 ──────────────────────────────────────────
        public void Flash(Color c)
        {
            flash = 1f;
            flashColor = c;
        }

        public void FaceTowards(Vector3 world)
        {
            if (IsBuilding) return;
            var d = world - transform.position;
            d.y = 0;
            if (d.sqrMagnitude < 0.0001f) return;
            FaceYaw(Quaternion.LookRotation(d).eulerAngles.y);
        }

        void FaceYaw(float yaw) => Visual.rotation = Quaternion.Euler(0, yaw, 0);

        public void SetMoving(bool moving)
        {
            this.moving = moving;
            if (animator == null) return;
            if (moving) animator.PlayMove();
            else animator.PlayIdle();
        }

        /// <summary>스킬 동작 재생. 타격 시점까지의 대기 시간을 돌려준다.</summary>
        public float PlayAction(AnimKind kind)
        {
            if (animator == null || animator.Clips == null)
            {
                // 뼈대 없는 모델/도형: 코드로 할퀴기/덤벼들기
                if (IsBuilding) return 0.1f;
                procAct = ProcAct.Attack;
                procKind = kind;
                procStart = Time.time;
                return kind == AnimKind.Special ? 0.3f : 0.26f;   // 타격 순간까지
            }
            float len = animator.PlayOnce(animator.Clips.For(kind));
            return Mathf.Clamp(len * 0.45f, 0.15f, 0.7f);
        }

        /// <summary>피격: 맞은 방향 반대로 움찔 + (있으면) 피격 애니메이션.</summary>
        public void PlayHit(Vector3 fromWorld)
        {
            if (Dead) return;
            var d = transform.position - fromWorld;
            d.y = 0f;
            hitDir = d.sqrMagnitude > 0.0001f ? d.normalized : -Visual.forward;
            hitStart = Time.time;
            if (animator != null && animator.Clips != null) animator.PlayOnce(animator.Clips.Hit);
        }

        /// <summary>사망 동작 재생. 길이를 돌려준다 (애니메이션이 없으면 0).</summary>
        public float PlayDeath()
        {
            if (animator == null || animator.Clips == null || animator.Clips.Death == null)
            {
                if (IsBuilding) return 0f;
                procAct = ProcAct.Death;
                procStart = Time.time;
                return 0.45f;
            }
            return Mathf.Min(2f, animator.PlayOnce(animator.Clips.Death, true));
        }

        public bool HasAnimation => animator != null;

        void Update()
        {
            if (Def == null) return;
            if (Flying && !Dead) UpdateFlight();
            UpdateBody();
            flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 3.5f);

            Color mul = Def.Tint;
            if (Exhausted) mul *= 0.55f;
            if (StunnedThisTurn || HasStatus(StatusKind.Stun)) mul = Color.Lerp(mul, new Color(0.6f, 0.7f, 1f), 0.4f);
            mul = Color.Lerp(mul, flashColor, flash * 0.75f);
            mul.a = 1f;
            if (mul == lastApplied) return;
            lastApplied = mul;

            foreach (var (r, i, baseColor) in tintTargets)
            {
                if (r == null) continue;
                r.GetPropertyBlock(mpb, i);
                var c = baseColor * mul;
                c.a = baseColor.a;
                mpb.SetColor("_BaseColor", c);
                r.SetPropertyBlock(mpb, i);
            }
        }

        // ── 코드 애니메이션 (8fps 단계) ───────────────────
        enum ProcAct { None, Attack, Death }
        ProcAct procAct;
        float procStart;
        float hitStart = -10f;
        Vector3 hitDir;
        bool moving;

        static float Step(float t) => Mathf.Floor(t * ModelAnimator.Fps) / ModelAnimator.Fps;

        /// <summary>
        /// 뼈대 애니메이션이 없는 유닛(구울 등)은 숨쉬기/뒤뚱 걷기/덤벼들기/쓰러지기를 Body 변환으로 표현한다.
        /// 모든 유닛은 피격 시 맞은 반대 방향으로 움찔한다.
        /// </summary>
        void UpdateBody()
        {
            if (Body == null) return;
            float now = Step(Time.time);
            var pos = Vector3.zero;
            var rot = Quaternion.identity;
            var scl = Vector3.one;

            if (animator == null && !IsBuilding)
            {
                float k = Step(Time.time - procStart);
                if (procAct == ProcAct.Death)
                {
                    float f = Mathf.Clamp01(k / 0.4f);
                    rot = Quaternion.Euler(-85f * f, 0, 0);
                    pos = new Vector3(0, 0, -0.15f * f);
                }
                else if (procAct == ProcAct.Attack && k < ProcAttackTime)
                    AttackPose(k, out pos, out rot, out scl);
                else if (moving)
                {
                    float w = Mathf.Sin(now * 12f);
                    rot = Quaternion.Euler(6f, 0, 9f * w);
                    pos = new Vector3(0, Mathf.Abs(w) * 0.06f, 0);
                }
                else
                {
                    // 숨쉬기 + 살짝 흔들림
                    float b = Mathf.Sin(now * 3f + procSeed);
                    scl = new Vector3(1f - 0.02f * b, 1f + 0.035f * b, 1f - 0.02f * b);
                    rot = Quaternion.Euler(3f * Mathf.Sin(now * 1.3f + procSeed), 0, 0);
                }
                if (procAct == ProcAct.Attack && k >= ProcAttackTime) procAct = ProcAct.None;
            }

            float h = Step(Time.time - hitStart);
            if (h < 0.3f && !Dead)
            {
                float f = 1f - h / 0.3f;
                var local = Visual.InverseTransformDirection(hitDir);
                pos += local * (0.16f * f) + new Vector3(((int)(h * 16f) % 2 == 0 ? 1f : -1f) * 0.03f * f, 0, 0);
                scl = Vector3.Scale(scl, new Vector3(1f + 0.1f * f, 1f - 0.12f * f, 1f + 0.1f * f));
            }

            Body.localPosition = pos;
            Body.localRotation = rot;
            Body.localScale = scl;
        }

        float procSeed;
        AnimKind procKind;
        const float ProcAttackTime = 0.7f;

        /// <summary>
        /// 코드 공격 동작. 일반: 몸을 뒤로 젖혔다가 덤벼들며 할퀴기.
        /// 특수: 좌우로 두 번 할퀴기. 시전: 몸을 일으켜 떨기.
        /// </summary>
        void AttackPose(float k, out Vector3 pos, out Quaternion rot, out Vector3 scl)
        {
            pos = Vector3.zero; rot = Quaternion.identity; scl = Vector3.one;
            if (procKind == AnimKind.Cast)
            {
                float f = Mathf.Sin(Mathf.Clamp01(k / ProcAttackTime) * Mathf.PI);
                pos = new Vector3(((int)(k * 16f) % 2 == 0 ? 0.03f : -0.03f) * f, 0.12f * f, -0.05f * f);
                rot = Quaternion.Euler(-24f * f, 0, 0);
                scl = new Vector3(1f, 1f + 0.12f * f, 1f);
                return;
            }
            if (k < 0.18f)
            {
                // 준비: 뒤로 젖히며 몸을 부풀림
                float f = k / 0.18f;
                pos = new Vector3(0, 0.06f * f, -0.12f * f);
                rot = Quaternion.Euler(-18f * f, 0, 0);
                scl = new Vector3(1f, 1f + 0.1f * f, 1f);
                return;
            }
            if (k < 0.42f)
            {
                // 덤벼들기 + 할퀴기 (특수 공격은 반대쪽으로 한 번 더)
                float f = (k - 0.18f) / 0.24f;
                bool second = procKind == AnimKind.Special && f > 0.5f;
                float sw = second ? -1f : 1f;
                float lunge = Mathf.Min(1f, f * 2f);
                pos = new Vector3(0.06f * sw, 0.02f, 0.48f * lunge);
                rot = Quaternion.Euler(30f * lunge, 26f * sw * (1f - Mathf.Abs(f * 2f % 1f - 0.5f)), -12f * sw);
                scl = new Vector3(1.1f, 0.9f, 1.12f);
                return;
            }
            {
                // 복귀
                float f = 1f - (k - 0.42f) / (ProcAttackTime - 0.42f);
                pos = new Vector3(0, 0, 0.4f * f);
                rot = Quaternion.Euler(18f * f, 0, 0);
            }
        }

        /// <summary>시야 밖의 적: 렌더러/빛/클릭 판정을 끈다 (로직은 그대로).</summary>
        public void SetHidden(bool hidden)
        {
            if (Hidden == hidden) return;
            Hidden = hidden;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = !hidden;
            foreach (var l in GetComponentsInChildren<Light>(true)) l.enabled = !hidden;
            var col = GetComponent<Collider>();
            if (col != null) col.enabled = !hidden;
        }

        // ── 상태 ──────────────────────────────────────────
        public bool HasStatus(StatusKind k)
        {
            foreach (var s in Statuses) if (s.Kind == k) return true;
            return false;
        }

        public int StatusSum(StatusKind k)
        {
            int n = 0;
            foreach (var s in Statuses) if (s.Kind == k) n += s.Amount;
            return n;
        }

        public string StatusText()
        {
            var parts0 = Stance switch
            {
                Stance.Guard => "<color=#9fd0ff>방어 태세</color>",
                Stance.Rest => "<color=#9fffb0>휴식</color>",
                Stance.Ambush => "<color=#b8b8b8>매복</color>",
                _ => null
            };
            string head = parts0 == null ? "" : parts0 + (StanceLocked ? "<color=#888888>(고정)</color>" : "");
            string rest = StatusTextCore();
            return head.Length > 0 && rest.Length > 0 ? head + " " + rest : head + rest;
        }

        string StatusTextCore()
        {
            var parts = new List<string>();
            if (Shield > 0) parts.Add($"보호막{Shield}");
            foreach (var s in Statuses)
            {
                switch (s.Kind)
                {
                    case StatusKind.Dot: parts.Add($"{s.Label}{s.Amount}({s.Turns})"); break;
                    case StatusKind.Stun: parts.Add("기절"); break;
                    case StatusKind.AtkBuff: parts.Add(s.Amount >= 0 ? $"공격+{s.Amount}({s.Turns})" : $"{s.Label}{s.Amount}({s.Turns})"); break;
                    case StatusKind.Trial: parts.Add($"<color=#c080ff>{s.Label}({s.Turns})</color>"); break;

                    case StatusKind.Regen: parts.Add($"재생{s.Amount}({s.Turns})"); break;
                }
            }
            if (BonusAtk > 0) parts.Add($"<color=#ffd34d>★공격+{BonusAtk}</color>");
            if (BonusMaxHp > 0) parts.Add($"<color=#ffd34d>★체력+{BonusMaxHp}</color>");
            if (BonusApPerTurn > 0) parts.Add($"<color=#ffd34d>★AP+{BonusApPerTurn}</color>");
            return string.Join(" ", parts);
        }
    }
}
