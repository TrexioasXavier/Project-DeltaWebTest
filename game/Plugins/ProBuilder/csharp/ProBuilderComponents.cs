// ─────────────────────────────────────────────────────────────────────────────
//  ProBuilder - components for the characters and weapons it makes
//
//  probuilder.setup (and the window's Set Up for a Game) adds these with
//  their bone names filled in; they work on any rigged model whose bones
//  are named the way ProBuilder names them (Hips, UpperLeg.L, Hair1...).
//
//  CreatureIK      feet on uneven ground (any number of legs), hands
//                  reaching targets, the head turning to look at a target
//  CreatureRagdoll goes limp: every listed bone a point mass held to its
//                  parent, tumbling against the world (Activate, or on death)
//  SpringBones     hair, ponytails, capes and tails that swing and settle
//  BoneSocket      keeps an object (a weapon, a hat) on a bone of a model
//  FaceController  blinks now and then, talks (Say), shows expressions -
//                  through the model's blend shapes
// ─────────────────────────────────────────────────────────────────────────────
// @menu ProBuilder
using System;
using System.Collections.Generic;

namespace Elintria.ProBuilder
{
    internal static class PBMath
    {
        public static Quaternion FromTo(Vector3 from, Vector3 to)
        {
            float lf = from.magnitude, lt = to.magnitude;
            if (lf < 1e-6f || lt < 1e-6f) return Quaternion.identity;
            Vector3 a = from / lf, b = to / lt;
            float d = Vector3.Dot(a, b);
            if (d > 0.99999f) return Quaternion.identity;
            if (d < -0.99999f)
            {
                Vector3 axis = Vector3.Cross(Vector3.right, a);
                if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(Vector3.up, a);
                return Quaternion.AngleAxis(180f, axis.normalized);
            }
            Vector3 c = Vector3.Cross(a, b);
            float w = 1f + d;
            float len = Mathf.Sqrt(c.sqrMagnitude + w * w);
            return new Quaternion(c.x / len, c.y / len, c.z / len, w / len);
        }

        public static Quaternion Clamp(Quaternion q, float maxDegrees)
        {
            float ang = Quaternion.Angle(Quaternion.identity, q);
            if (ang <= maxDegrees || ang < 1e-4f) return q;
            return Quaternion.Slerp(Quaternion.identity, q, maxDegrees / ang);
        }

        /// <summary>Upper and middle bones turned so the end reaches |target|,
        /// bending toward |hint|. All world space; returns world rotations.</summary>
        public static void TwoBone(Vector3 a, Vector3 b, Vector3 c, Quaternion ra, Quaternion rb, Vector3 target, Vector3 hint,
                                   out Quaternion newA, out Quaternion newB)
        {
            float la = Vector3.Distance(a, b), lb = Vector3.Distance(b, c);
            Vector3 toT = target - a;
            float d = Mathf.Clamp(toT.magnitude, Mathf.Abs(la - lb) + 1e-3f, la + lb - 1e-3f);
            Vector3 dir = toT.sqrMagnitude > 1e-8f ? toT.normalized : (c - a).normalized;
            Vector3 bend = hint - a;
            bend = bend - dir * Vector3.Dot(bend, dir);
            if (bend.sqrMagnitude < 1e-8f)
            {
                bend = (b - a) - dir * Vector3.Dot(b - a, dir);
                if (bend.sqrMagnitude < 1e-8f) bend = Vector3.Cross(dir, Vector3.right);
            }
            bend = bend.normalized;
            float cosA = Mathf.Clamp((la * la + d * d - lb * lb) / (2f * la * d), -1f, 1f);
            Vector3 newMid = a + dir * (la * cosA) + bend * (la * Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA)));
            Vector3 newEnd = a + dir * d;
            Quaternion q1 = FromTo(b - a, newMid - a);
            newA = q1 * ra;
            Quaternion q2 = FromTo(q1 * (c - b), newEnd - newMid);
            newB = q2 * q1 * rb;
        }

        /// <summary>"a,b,c;d,e,f" as chains of names.</summary>
        public static List<string[]> Chains(string text)
        {
            var list = new List<string[]>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (string part in text.Split(';'))
            {
                string[] names = part.Split(',');
                var clean = new List<string>();
                foreach (string n in names) if (n.Trim().Length > 0) clean.Add(n.Trim());
                if (clean.Count > 0) list.Add(clean.ToArray());
            }
            return list;
        }

        public static int Side(string bone)
        {
            string l = bone.ToLowerInvariant();
            if (l.EndsWith(".l") || l.EndsWith("_l") || l.Contains("left")) return 1;
            if (l.EndsWith(".r") || l.EndsWith("_r") || l.Contains("right")) return -1;
            return 0;
        }
    }

    // =========================================================================
    /// <summary>Feet on uneven ground for any number of legs, hands reaching
    /// targets and the head looking at one - over whatever the animation does.</summary>
    public class CreatureIK : ElintriaScript
    {
        public GameObject model;
        /// <summary>Legs as "upper,lower,foot;upper,lower,foot..." (filled in by ProBuilder).</summary>
        public string legs = "";
        /// <summary>Arms as "upper,lower,hand;..."; a .L / .R name says which side.</summary>
        public string arms = "";
        public string hips = "";
        public bool feetOnGround = true;
        /// <summary>The ankle's height above the sole.</summary>
        public float footHeight = 0.08f;
        public float rayHeight = 0.6f;
        public float maxStepDown = 0.45f;
        public float weight = 1f;
        public float smoothing = 14f;
        public GameObject leftHandTarget;
        public GameObject rightHandTarget;
        public float handWeight = 1f;
        public string headBone = "";
        public GameObject lookTarget;
        public float lookWeight = 1f;
        public float maxLookAngle = 70f;

        [HideInInspector] public float pelvisOffset;
        private SkinnedModel m_m;
        private List<string[]> m_legs, m_arms;
        private float[] m_off;

        public override void Start()
        {
            m_m = SkinnedModel.Get(model != null ? model : gameObject);
            m_legs = PBMath.Chains(legs);
            m_arms = PBMath.Chains(arms);
            m_off = new float[m_legs.Count];
        }

        public override void OnDisable() { if (m_m != null) m_m.ClearBoneOverrides(); }

        public override void LateUpdate()
        {
            if (m_m == null) return;
            GameObject root = model != null ? model : gameObject;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float w = Mathf.Clamp01(weight);
            if (feetOnGround && m_legs.Count > 0)
            {
                float k = 1f - Mathf.Exp(-smoothing * dt);
                float lowest = 0f;
                for (int i = 0; i < m_legs.Count; ++i)
                {
                    float off;
                    bool hit = Probe(m_legs[i][m_legs[i].Length - 1], root, out off);
                    m_off[i] = Mathf.Lerp(m_off[i], hit ? off : 0f, k);
                    lowest = Mathf.Min(lowest, m_off[i]);
                }
                pelvisOffset = lowest;
                Vector3 hp; Quaternion hr;
                if (!string.IsNullOrEmpty(hips) && m_m.AnimatedBonePose(hips, out hp, out hr))
                    m_m.SetBonePose(hips, hp + Vector3.up * pelvisOffset, hr, w);
                for (int i = 0; i < m_legs.Count; ++i)
                    if (m_legs[i].Length >= 3) Reach(m_legs[i], Vector3.up * pelvisOffset, null, m_off[i] - pelvisOffset, w);
            }
            foreach (string[] arm in m_arms)
            {
                if (arm.Length < 3) continue;
                int side = PBMath.Side(arm[0]);
                GameObject t = side >= 0 ? leftHandTarget : rightHandTarget;
                if (side == 0 && t == null) t = rightHandTarget;
                if (t != null) Reach(arm, Vector3.zero, t, 0f, Mathf.Clamp01(handWeight));
            }
            if (lookTarget != null && !string.IsNullOrEmpty(headBone))
            {
                Vector3 p; Quaternion r;
                if (m_m.AnimatedBonePose(headBone, out p, out r))
                {
                    Vector3 fwd = r * Vector3.forward;
                    Quaternion turn = PBMath.Clamp(PBMath.FromTo(fwd, lookTarget.transform.position - p), maxLookAngle);
                    m_m.SetBoneRotation(headBone, turn * r, Mathf.Clamp01(lookWeight));
                }
            }
        }

        private bool Probe(string foot, GameObject root, out float offset)
        {
            offset = 0f;
            Vector3 p; Quaternion r;
            if (!m_m.AnimatedBonePose(foot, out p, out r)) return false;
            RaycastHit hit;
            if (!Physics.SphereCastIgnoring(p + Vector3.up * rayHeight, 0.03f, Vector3.down, rayHeight + maxStepDown + footHeight, root, false, out hit)) return false;
            offset = Mathf.Clamp(hit.point.y + footHeight - p.y, -maxStepDown, rayHeight);
            return true;
        }

        // A limb's end to where it should be: |raise| above its animated
        // place (a foot), or at |target| (a hand). Bends as the animation does.
        private void Reach(string[] chain, Vector3 shift, GameObject target, float raise, float w)
        {
            Vector3 a, b, c; Quaternion ra, rb, rc;
            if (!m_m.AnimatedBonePose(chain[0], out a, out ra) || !m_m.AnimatedBonePose(chain[1], out b, out rb) ||
                !m_m.AnimatedBonePose(chain[2], out c, out rc)) return;
            a += shift; b += shift; c += shift;
            Vector3 goal = target != null ? target.transform.position : c + Vector3.up * raise;
            Vector3 mid = (a + c) * 0.5f;
            Vector3 hint = b + (b - mid) * 2f;
            Quaternion na, nb;
            PBMath.TwoBone(a, b, c, ra, rb, goal, hint, out na, out nb);
            m_m.SetBoneRotation(chain[0], na, w);
            m_m.SetBoneRotation(chain[1], nb, w);
            if (target != null) m_m.SetBoneRotation(chain[2], target.transform.rotation, w);
        }
    }

    // =========================================================================
    /// <summary>Goes limp: the listed bones become point masses held to their
    /// parents, falling and tumbling against the world from the pose they are in.</summary>
    public class CreatureRagdoll : ElintriaScript
    {
        public GameObject model;
        /// <summary>The bones that take part, "Hips;Spine;Chest;Head;..." (filled in by ProBuilder).</summary>
        public string bones = "";
        public bool ragdollOnDeath = true;
        public float gravity = 9.81f;
        public float damping = 0.985f;
        public float partRadius = 0.08f;
        public float friction = 0.6f;
        public int iterations = 8;
        public float blendTime = 0.15f;
        public float getUpTime = 0.6f;

        [HideInInspector] public bool active;
        [HideInInspector] public float blend;
        private SkinnedModel m_m;
        private readonly List<string> m_bones = new List<string>();
        private readonly List<int> m_parent = new List<int>();
        private Vector3[] m_pos, m_prev, m_restPos;
        private Quaternion[] m_restRot;
        private readonly List<int[]> m_links = new List<int[]>();
        private float[] m_len;
        private bool m_up;

        public override void Start() { m_m = SkinnedModel.Get(model != null ? model : gameObject); }

        public void OnDeath() { if (ragdollOnDeath) Activate(); }

        public void Activate()
        {
            if (active || m_m == null || !Build()) return;
            active = true;
            m_up = false;
            blend = 0f;
            CharacterController cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
        }

        public void AddImpulse(Vector3 impulse, Vector3 point)
        {
            if (!active) Activate();
            if (!active) return;
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < m_pos.Length; ++i) { float d = (m_pos[i] - point).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
            float dt = 1f / 60f;
            for (int i = 0; i < m_pos.Length; ++i) m_prev[i] -= impulse * dt * (i == best ? 1f : 0.25f);
        }

        public void GetUp() { if (active) m_up = true; }

        private bool Build()
        {
            m_bones.Clear(); m_parent.Clear(); m_links.Clear();
            int[] parents;
            string[] all = m_m.BoneNames(out parents);
            var chosen = new List<string>();
            foreach (string b in bones.Split(';')) if (b.Trim().Length > 0 && Array.IndexOf(all, b.Trim()) >= 0) chosen.Add(b.Trim());
            if (chosen.Count < 2) for (int i = 0; i < all.Length; ++i) chosen.Add(all[i]);
            if (chosen.Count < 2) return false;
            foreach (string b in chosen)
            {
                int n = Array.IndexOf(all, b), pi = -1;
                for (int p = n >= 0 ? parents[n] : -1; p >= 0 && pi < 0; p = parents[p]) pi = chosen.IndexOf(all[p]);
                m_bones.Add(b);
                m_parent.Add(pi);
            }
            int count = m_bones.Count;
            m_pos = new Vector3[count]; m_prev = new Vector3[count]; m_restPos = new Vector3[count]; m_restRot = new Quaternion[count];
            for (int i = 0; i < count; ++i)
            {
                Vector3 p; Quaternion r;
                m_m.BonePose(m_bones[i], out p, out r);
                m_pos[i] = m_prev[i] = m_restPos[i] = p;
                m_restRot[i] = r;
            }
            for (int i = 0; i < count; ++i)
            {
                int p = m_parent[i];
                if (p >= 0) Link(i, p);
                if (p >= 0 && m_parent[p] >= 0) Link(i, m_parent[p]);
                for (int j = i + 1; j < count; ++j) if (p >= 0 && m_parent[j] == p) Link(i, j);
            }
            m_len = new float[m_links.Count];
            for (int k = 0; k < m_links.Count; ++k) m_len[k] = Vector3.Distance(m_pos[m_links[k][0]], m_pos[m_links[k][1]]);
            return true;
        }

        private void Link(int a, int b)
        {
            foreach (int[] l in m_links) if ((l[0] == a && l[1] == b) || (l[0] == b && l[1] == a)) return;
            m_links.Add(new[] { a, b });
        }

        public override void LateUpdate()
        {
            if (!active || m_pos == null) return;
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            if (m_up)
            {
                blend = Mathf.MoveTowards(blend, 0f, dt / Mathf.Max(0.01f, getUpTime));
                if (blend <= 0f)
                {
                    active = false;
                    m_m.ClearBoneOverrides();
                    CharacterController cc = GetComponent<CharacterController>();
                    if (cc != null) cc.enabled = true;
                    return;
                }
            }
            else
            {
                blend = Mathf.MoveTowards(blend, 1f, dt / Mathf.Max(0.01f, blendTime));
                for (int i = 0; i < m_pos.Length; ++i)
                {
                    Vector3 v = (m_pos[i] - m_prev[i]) * damping;
                    m_prev[i] = m_pos[i];
                    m_pos[i] += v + Vector3.down * gravity * dt * dt;
                }
                GameObject self = model != null ? model : gameObject;
                for (int it = 0; it < Math.Max(1, iterations); ++it)
                {
                    for (int k = 0; k < m_links.Count; ++k)
                    {
                        int a = m_links[k][0], b = m_links[k][1];
                        Vector3 d = m_pos[b] - m_pos[a];
                        float len = d.magnitude;
                        if (len < 1e-6f) continue;
                        Vector3 corr = d * (0.5f * (len - m_len[k]) / len);
                        m_pos[a] += corr;
                        m_pos[b] -= corr;
                    }
                    for (int i = 0; i < m_pos.Length; ++i)
                    {
                        Vector3 from = m_prev[i], d = m_pos[i] - from;
                        float len = d.magnitude;
                        RaycastHit hit;
                        if (len > 1e-5f && Physics.SphereCastIgnoring(from, partRadius, d / len, len, self, false, out hit))
                        {
                            Vector3 stop = from + d / len * Mathf.Max(0f, hit.distance - 0.002f);
                            Vector3 rest = m_pos[i] - stop;
                            rest -= hit.normal * Vector3.Dot(rest, hit.normal);
                            m_pos[i] = stop + rest * (1f - friction);
                        }
                    }
                }
            }
            for (int i = 0; i < m_pos.Length; ++i)
            {
                int c1 = -1, c2 = -1;
                for (int j = 0; j < m_pos.Length; ++j) if (m_parent[j] == i) { if (c1 < 0) c1 = j; else if (c2 < 0) c2 = j; }
                if (c1 < 0) continue;
                Quaternion rot;
                if (c2 < 0) rot = PBMath.FromTo(m_restPos[c1] - m_restPos[i], m_pos[c1] - m_pos[i]) * m_restRot[i];
                else
                {
                    Vector3 r0 = (m_restPos[c1] + m_restPos[c2]) * 0.5f - m_restPos[i], r1 = m_restPos[c2] - m_restPos[c1];
                    Vector3 s0 = (m_pos[c1] + m_pos[c2]) * 0.5f - m_pos[i], s1 = m_pos[c2] - m_pos[c1];
                    rot = r0.sqrMagnitude < 1e-8f || s0.sqrMagnitude < 1e-8f ? m_restRot[i]
                        : Quaternion.LookRotation(s0, Vector3.Cross(s0, s1)) * Quaternion.Inverse(Quaternion.LookRotation(r0, Vector3.Cross(r0, r1))) * m_restRot[i];
                }
                if (m_parent[i] < 0) m_m.SetBonePose(m_bones[i], m_pos[i], rot, blend);
                else m_m.SetBoneRotation(m_bones[i], rot, blend);
            }
        }
    }

    // =========================================================================
    /// <summary>Chains of bones (hair, a ponytail, a cape, a tail) that lag
    /// behind, swing and settle back to the animated pose.</summary>
    public class SpringBones : ElintriaScript
    {
        public GameObject model;
        /// <summary>"Hair1,Hair2,Hair3;Cape1,Cape2,Cape3" (filled in by ProBuilder).</summary>
        public string chains = "";
        /// <summary>How hard each bone is pulled back to the animation (0..1 a frame at 60 fps).</summary>
        public float stiffness = 0.12f;
        public float damping = 0.88f;
        /// <summary>How much they sag (metres per second squared).</summary>
        public float gravity = 3f;
        public float weight = 1f;

        private SkinnedModel m_m;
        private List<string[]> m_chains;
        private readonly List<Vector3[]> m_tip = new List<Vector3[]>(), m_prev = new List<Vector3[]>();

        public override void Start()
        {
            m_m = SkinnedModel.Get(model != null ? model : gameObject);
            m_chains = PBMath.Chains(chains);
            foreach (string[] c in m_chains) { m_tip.Add(null); m_prev.Add(null); }
        }

        public override void OnDisable() { if (m_m != null) foreach (string[] c in m_chains) foreach (string b in c) m_m.ClearBoneOverrides(b); }

        public override void LateUpdate()
        {
            if (m_m == null) return;
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(stiffness), dt * 60f);
            for (int ci = 0; ci < m_chains.Count; ++ci)
            {
                string[] c = m_chains[ci];
                int n = c.Length;
                var pos = new Vector3[n];
                var rot = new Quaternion[n];
                bool ok = true;
                for (int i = 0; i < n; ++i) if (!m_m.AnimatedBonePose(c[i], out pos[i], out rot[i])) ok = false;
                if (!ok || n == 0) continue;
                // Each bone's end: its child, or for the last one a step on.
                var ends = new Vector3[n];
                for (int i = 0; i < n; ++i) ends[i] = i + 1 < n ? pos[i + 1] : pos[i] + (n > 1 ? pos[i] - pos[i - 1] : rot[i] * Vector3.down * 0.1f);
                if (m_tip[ci] == null) { m_tip[ci] = (Vector3[])ends.Clone(); m_prev[ci] = (Vector3[])ends.Clone(); }
                Vector3[] tip = m_tip[ci], prev = m_prev[ci];
                Vector3 from = pos[0];
                for (int i = 0; i < n; ++i)
                {
                    float len = Vector3.Distance(pos[i], ends[i]);
                    Vector3 v = (tip[i] - prev[i]) * damping;
                    prev[i] = tip[i];
                    tip[i] += v + Vector3.down * gravity * dt * dt;
                    // The animated place pulls it back; the bone keeps its length.
                    Vector3 animEnd = from + (ends[i] - pos[i]);
                    tip[i] = Vector3.Lerp(tip[i], animEnd, k);
                    Vector3 dir = tip[i] - from;
                    if (dir.sqrMagnitude < 1e-10f) dir = ends[i] - pos[i];
                    tip[i] = from + dir.normalized * len;
                    Quaternion turn = PBMath.FromTo(ends[i] - pos[i], tip[i] - from);
                    m_m.SetBoneRotation(c[i], turn * rot[i], Mathf.Clamp01(weight));
                    from = tip[i];
                }
            }
        }
    }

    // =========================================================================
    /// <summary>Keeps this object on a bone of a model: a weapon in a hand, a
    /// hat on a head. |offset| is in the bone's space.</summary>
    public class BoneSocket : ElintriaScript
    {
        public GameObject model;
        public string bone = "Hand.R";
        public Vector3 offset = Vector3.zero;
        /// <summary>Degrees, after the bone's own turn.</summary>
        public Vector3 rotationOffset = Vector3.zero;

        private SkinnedModel m_m;

        public override void Start() { if (model != null) m_m = SkinnedModel.Get(model); }

        public override void LateUpdate()
        {
            if (m_m == null || string.IsNullOrEmpty(bone)) return;
            Vector3 p; Quaternion r;
            if (!m_m.BonePose(bone, out p, out r)) return;
            transform.position = p + r * offset;
            transform.rotation = r * Quaternion.Euler(rotationOffset);
        }
    }

    // =========================================================================
    /// <summary>A face through its blend shapes: blinks now and then, moves
    /// the mouth while it talks, and holds expressions.</summary>
    public class FaceController : ElintriaScript
    {
        public GameObject model;
        public bool blink = true;
        /// <summary>Seconds between blinks, on average.</summary>
        public float blinkEvery = 3.5f;
        /// <summary>Seconds a mouth shape lasts while talking.</summary>
        public float syllable = 0.12f;

        private SkinnedModel m_m;
        private float m_nextBlink, m_blinkT = -1f, m_talk, m_talkT;
        private readonly Dictionary<string, float> m_target = new Dictionary<string, float>(), m_now = new Dictionary<string, float>();
        private static readonly string[] k_visemes = { "A", "O", "E", "U", "I" };

        public override void Start()
        {
            m_m = SkinnedModel.Get(model != null ? model : gameObject);
            m_nextBlink = Random.Range(1f, blinkEvery * 1.5f);
        }

        /// <summary>Moves the mouth for |seconds|.</summary>
        public void Say(float seconds) { m_talk = Mathf.Max(m_talk, seconds); }
        /// <summary>Holds |shape| (Smile, Frown, Angry, Surprised...) at |weight| until changed.</summary>
        public void SetExpression(string shape, float weight) { m_target[shape] = Mathf.Clamp01(weight); }
        public void ClearExpressions() { foreach (string k in new List<string>(m_target.Keys)) m_target[k] = 0f; }

        public override void LateUpdate()
        {
            if (m_m == null) return;
            float dt = Time.deltaTime;
            // Blinks.
            float lid = 0f;
            if (blink)
            {
                m_nextBlink -= dt;
                if (m_nextBlink <= 0f && m_blinkT < 0f) { m_blinkT = 0f; m_nextBlink = blinkEvery * Random.Range(0.5f, 1.5f); }
                if (m_blinkT >= 0f)
                {
                    m_blinkT += dt;
                    lid = Mathf.Clamp01(1f - Mathf.Abs(m_blinkT - 0.07f) / 0.07f);
                    if (m_blinkT > 0.14f) m_blinkT = -1f;
                }
            }
            m_m.SetBlend("Blink", Mathf.Max(lid, m_target.ContainsKey("Blink") ? m_target["Blink"] : 0f));
            // Talking: one mouth shape after another.
            foreach (string v in k_visemes) m_m.SetBlend(v, 0f);
            if (m_talk > 0f)
            {
                m_talk -= dt;
                m_talkT += dt;
                int i = (int)(m_talkT / Mathf.Max(0.04f, syllable));
                float u = (m_talkT / Mathf.Max(0.04f, syllable)) - i;
                m_m.SetBlend(k_visemes[(i * 7 + 3) % k_visemes.Length], Mathf.Sin(u * Mathf.PI) * (m_talk > 0f ? 1f : 0f));
            }
            // Expressions ease in and out.
            foreach (KeyValuePair<string, float> kv in new List<KeyValuePair<string, float>>(m_target))
            {
                float now;
                m_now.TryGetValue(kv.Key, out now);
                now = Mathf.MoveTowards(now, kv.Value, dt * 4f);
                m_now[kv.Key] = now;
                if (kv.Key != "Blink") m_m.SetBlend(kv.Key, now);
            }
        }
    }
}
