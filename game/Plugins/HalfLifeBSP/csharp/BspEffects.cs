// ─────────────────────────────────────────────────────────────────────────────
//  Effects - env_sprite, env_glow, env_spark, env_shooter, env_explosion,
//  env_smoker, env_bubbles, env_blood, env_rain/snow, env_beam, env_laser...
//
//  The importer gives each effect entity a Particle System set up for what
//  it is (a glow is one big additive billboard, sparks a short burst of
//  stretched yellow streaks, an explosion a fireball and smoke). Here they are
//  switched on and off and fired the way the map asks: by trigger, on a timer,
//  or once. Beams and lasers are lines drawn every frame between their ends.
// ─────────────────────────────────────────────────────────────────────────────
using System;
using System.Collections.Generic;
using Elintria;

public class BspEffect : BspBehaviour
{
    ParticleEmitter m_ps;
    bool m_on;
    float m_next;
    string m_class;
    BspEntity m_beamStart, m_beamEnd;
    float m_strikeUntil;

    public override void Start()
    {
        m_class = e.className.ToLowerInvariant();
        m_ps = e.gameObject.GetComponent<ParticleEmitter>();
        switch (m_class)
        {
            case "env_sprite":
            case "env_glow":
            case "cycler_sprite":
                // Start On, or no name to be switched on by.
                m_on = e.HasFlag(1) || string.IsNullOrEmpty(e.targetName) || m_class == "cycler_sprite";
                break;
            case "env_spark":
                m_on = e.HasFlag(64) || !e.HasFlag(32);
                m_next = Now + Elintria.Random.Range(0.1f, Spark());
                break;
            case "env_beam":
            case "env_laser":
                m_on = e.HasFlag(1) || string.IsNullOrEmpty(e.targetName);
                break;
            case "env_bubbles":
                m_on = !e.HasFlag(1);
                break;
            case "env_rain":
            case "env_snow":
            case "env_smoker":
                m_on = true;
                break;
            default:
                m_on = false;
                break;
        }
        Apply();
    }

    float Spark()
    {
        float d = e.GetFloat("MaxDelay", 0f);
        return d > 0f ? d : 1.5f;
    }

    void Apply()
    {
        if (m_ps == null) return;
        if (m_on) { if (!m_ps.isEmitting) m_ps.Play(); }
        else m_ps.Stop(m_class == "env_sprite" || m_class == "env_glow");
    }

    public override void Use(BspEntity activator, BspEntity caller, BspUseType type, float value)
    {
        switch (m_class)
        {
            case "env_shooter":
            case "gibshooter":
            {
                int n = Math.Max(1, e.GetInt("m_iGibs", 3));
                if (m_ps != null) m_ps.Emit(n);
                string snd = e.GetInt("m_iGibMaterial", 0) == 1 ? "debris/wood1.wav" : "debris/metal1.wav";
                Sound(snd, 0.6f);
                return;
            }
            case "env_explosion":
            {
                if (m_ps != null) m_ps.Play();
                Sound("weapons/explode" + (3 + (int)(Elintria.Random.value * 2.99f)) + ".wav");
                var p = World != null ? World.player : null;
                if (p != null)
                {
                    float mag = e.GetFloat("iMagnitude", 100f);
                    float d = (p.HlOrigin - e.origin).magnitude;
                    if (d < mag * 2.5f) p.Shake(Mathf.Min(16f, mag / 15f), 1f, 3f);
                }
                if (!e.HasFlag(2)) { /* not repeatable: it can still be retriggered visually */ }
                return;
            }
            case "env_blood":
                if (m_ps != null) m_ps.Emit(Math.Max(8, e.GetInt("amount", 100) / 10));
                return;
            case "env_funnel":
            case "env_smoker":
                if (m_ps != null) m_ps.Play();
                return;
            case "env_spark":
                if (e.HasFlag(32)) { m_on = type == BspUseType.On ? true : type == BspUseType.Off ? false : !m_on; }
                else DoSpark();
                return;
        }
        m_on = type == BspUseType.On ? true : type == BspUseType.Off ? false : !m_on;
        Apply();
    }

    void DoSpark()
    {
        if (m_ps != null) m_ps.Emit(8 + (int)(Elintria.Random.value * 10f));
        Sound("buttons/spark" + (1 + (int)(Elintria.Random.value * 5.99f)) + ".wav", 0.5f);
    }

    public override void Update(float dt)
    {
        if (m_class == "env_spark" && m_on && Now >= m_next)
        {
            DoSpark();
            m_next = Now + Elintria.Random.Range(0.1f, Spark());
        }
        if ((m_class == "env_beam" || m_class == "env_laser") && m_on) DrawBeam();
    }

    // ── Beams ────────────────────────────────────────────────────────────────
    void DrawBeam()
    {
        Vector3 a, b;
        if (m_class == "env_laser")
        {
            if (m_beamEnd == null) m_beamEnd = BspEntity.Find(e.Get("LaserTarget"));
            a = e.transform.position;
            b = m_beamEnd != null ? m_beamEnd.transform.position : a + Hl.DirToScene(Hl.Forward(e.angles)) * 4096f * Hl.Scale;
        }
        else
        {
            if (m_beamStart == null) m_beamStart = BspEntity.Find(e.Get("LightningStart"));
            if (m_beamEnd == null) m_beamEnd = BspEntity.Find(e.Get("LightningEnd"));
            a = m_beamStart != null ? m_beamStart.transform.position : e.transform.position;
            if (m_beamEnd == null)
            {
                // A ring or radius strike: strike the nearest wall from here.
                float radius = e.GetFloat("Radius", 256f);
                Vector3 dir = Hl.DirToScene(new Vector3(Elintria.Random.Range(-1f, 1f), Elintria.Random.Range(-1f, 1f), Elintria.Random.Range(-1f, 1f)).normalized);
                b = a + dir * radius * Hl.Scale;
            }
            else b = m_beamEnd.transform.position;
            // Strikes come and go when it has a strike time.
            float strike = e.GetFloat("StrikeTime", 0f), life = e.GetFloat("life", 0f);
            if (strike > 0f && life > 0f)
            {
                if (Now > m_strikeUntil + strike) m_strikeUntil = Now + life;
                if (Now > m_strikeUntil) return;
            }
        }
        Vector3 c = e.GetVector("rendercolor", new Vector3(255, 255, 255));
        float amt = e.GetFloat("renderamt", 255f) / 255f;
        float width = Mathf.Max(1f, e.GetFloat(m_class == "env_laser" ? "width" : "BoltWidth", 20f) / 4f);
        float noise = m_class == "env_laser" ? e.GetFloat("NoiseAmplitude", 0f) : e.GetFloat("NoiseAmplitude", 30f);
        int segs = noise > 0f ? 12 : 1;
        var lines = new float[segs * 10];
        Vector3 prev = a;
        Vector3 side = Vector3.Cross(b - a, Vector3.up).normalized;
        if (side.sqrMagnitude < 0.01f) side = Vector3.right;
        Vector3 up2 = Vector3.Cross(side, (b - a).normalized);
        for (int i = 1; i <= segs; ++i)
        {
            float t = (float)i / segs;
            Vector3 p = Vector3.Lerp(a, b, t);
            if (i < segs && noise > 0f)
            {
                float j = noise * Hl.Scale * 0.5f;
                p += side * Elintria.Random.Range(-j, j) + up2 * Elintria.Random.Range(-j, j);
            }
            int o = (i - 1) * 10;
            lines[o] = prev.x; lines[o + 1] = prev.y; lines[o + 2] = prev.z;
            lines[o + 3] = p.x; lines[o + 4] = p.y; lines[o + 5] = p.z;
            lines[o + 6] = c.x / 255f; lines[o + 7] = c.y / 255f; lines[o + 8] = c.z / 255f; lines[o + 9] = amt;
            prev = p;
        }
        Lines3D.Submit(lines, segs, width);
    }
}

/// <summary>Shared one-off effects: debris when something breaks, blood and
/// sparks where shots land, explosions. Each is one emitter the importer
/// adds to the map's scene ("BSP Debris", "BSP Blood", "BSP Impact", "BSP
/// Explosion"), moved to where it is needed and burst; a scene imported
/// before an emitter existed falls back on the debris one.</summary>
public static class BspEffects
{
    static ParticleEmitter s_debris, s_blood, s_impact, s_explosion;
    static bool s_looked;

    /// <summary>Forgets the last map's emitters (BspWorld calls it when a map starts).</summary>
    public static void Reset()
    {
        s_debris = s_blood = s_impact = s_explosion = null;
        s_looked = false;
    }

    static void Look()
    {
        if (s_looked) return;
        s_looked = true;
        s_debris = Emitter("BSP Debris");
        s_blood = Emitter("BSP Blood");
        s_impact = Emitter("BSP Impact");
        s_explosion = Emitter("BSP Explosion");
    }

    static ParticleEmitter Emitter(string name)
    {
        GameObject go = GameObject.Find(name);
        return go != null ? go.GetComponent<ParticleEmitter>() : null;
    }

    /// <summary>A scene rotation that turns an emitter's +Y to |sceneDir|.</summary>
    static Quaternion UpTo(Vector3 sceneDir)
    {
        Vector3 d = sceneDir.normalized;
        float dot = Vector3.Dot(Vector3.up, d);
        if (dot > 0.9999f) return Quaternion.identity;
        if (dot < -0.9999f) return Quaternion.AngleAxis(180f, Vector3.right);
        return Quaternion.AngleAxis(Mathf.Acos(dot) * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, d));
    }

    static void Burst(ParticleEmitter ps, Vector3 hl, Vector3 hlDir, Color c, int n)
    {
        if (ps == null || n <= 0) return;
        ps.transform.position = Hl.ToScene(hl);
        if (hlDir.sqrMagnitude > 1e-6f) ps.transform.rotation = UpTo(Hl.DirToScene(hlDir));
        ps.startColor = c;
        ps.Emit(n);
    }

    /// <summary>Blood from a hit, sprayed back along |hlDir|.</summary>
    public static void Blood(Vector3 hl, Vector3 hlDir, bool yellow, int amount = 10)
    {
        Look();
        Color c = yellow ? new Color(0.75f, 0.7f, 0.1f, 1f) : new Color(0.55f, 0.03f, 0.02f, 1f);
        Burst(s_blood ?? s_debris, hl, hlDir, c, s_blood != null ? amount : Math.Max(3, amount / 3));
    }

    /// <summary>Sparks and grit where a shot hits a wall.</summary>
    public static void Impact(Vector3 hl, Vector3 hlNormal)
    {
        Look();
        if (s_impact != null) Burst(s_impact, hl + hlNormal, hlNormal, new Color(1f, 0.85f, 0.5f, 1f), 10);
        else Burst(s_debris, hl + hlNormal, hlNormal, new Color(0.45f, 0.43f, 0.4f, 1f), 3);
    }

    /// <summary>A fireball and smoke; |magnitude| as env_explosion's.</summary>
    public static void Explosion(Vector3 hl, float magnitude)
    {
        Look();
        int n = (int)Mathf.Clamp(20f + magnitude * 0.25f, 20f, 80f);
        if (s_explosion != null) Burst(s_explosion, hl, new Vector3(0f, 0f, 1f), new Color(1f, 0.85f, 0.55f, 1f), n);
        else Burst(s_debris, hl, new Vector3(0f, 0f, 1f), new Color(1f, 0.55f, 0.15f, 1f), n);
    }

    /// <summary>A burst of chunks from a broken brush, in its material's colour.</summary>
    public static void Debris(BspEntity e, int material)
    {
        Look();
        if (s_debris == null) return;
        Vector3 mins, maxs;
        Vector3 at = e.transform.position;
        if (e.behaviour != null && e.behaviour.Bounds(out mins, out maxs)) at = Hl.ToScene((mins + maxs) * 0.5f);
        s_debris.transform.position = at;
        s_debris.transform.rotation = Quaternion.identity;
        Color c;
        switch (material)
        {
            case 0: case 7: c = new Color(0.75f, 0.9f, 1f, 0.6f); break;     // glass
            case 1: c = new Color(0.55f, 0.38f, 0.2f, 1f); break;            // wood
            case 2: case 6: c = new Color(0.5f, 0.52f, 0.55f, 1f); break;    // metal, computer
            case 3: c = new Color(0.6f, 0.08f, 0.05f, 1f); break;            // flesh
            default: c = new Color(0.55f, 0.55f, 0.52f, 1f); break;          // cinder, rocks
        }
        s_debris.startColor = c;
        s_debris.Emit(material == 0 || material == 7 ? 40 : 24);
    }
}
