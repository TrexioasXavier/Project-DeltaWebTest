// ─────────────────────────────────────────────────────────────────────────────
//  BspCombat - damage, bullets, explosions, and the monsters' fighting sheet
//
//  Everything that hurts goes through here: the player's weapons, monsters'
//  claws and guns, explosions, trigger_hurt. Damage() hands it to whatever was
//  hit - the player, a monster, a breakable, a shootable button or door - and
//  TraceAttack() is the line a bullet takes: the map's own hull 0 and brush
//  entities, then the boxes of the monsters (and the player) on the way.
//
//  BspMonsterInfo is what each Half-Life monster class is like in a fight:
//  its health (the game's medium skill), its size, who it hates, its claws or
//  its gun, and its voice.
// ─────────────────────────────────────────────────────────────────────────────
using System;
using System.Collections.Generic;
using Elintria;

/// <summary>What kind of hurt (Half-Life's DMG_ bits, as far as anything here tells them apart).</summary>
public enum BspDamage { Generic, Bullet, Slash, Club, Blast, Burn, Shock, Sonic, Acid, Fall, Crush, Energy }

/// <summary>How a monster feels about the player.</summary>
public enum BspRelation { Neutral, Ally, Hostile }

public sealed class BspMonsterInfo
{
    public string className = "";
    public float health = 50f;
    public BspRelation relation = BspRelation.Neutral;
    /// <summary>Its box from its origin (the feet), Half-Life units.</summary>
    public Vector3 mins = new Vector3(-16f, -16f, 0f), maxs = new Vector3(16f, 16f, 72f);
    /// <summary>Eye (and gun) height above the origin.</summary>
    public float eye = 64f;
    public bool invulnerable, bulletProof, stationary, flyer, mechanical, yellowBlood, talker, leaps, blast;
    public float sight = 1024f;

    public float meleeRange, meleeDamage, meleeHitAt = 0.45f;
    public string[] meleeAnims = None;
    public BspDamage meleeKind = BspDamage.Slash;
    public string meleeSound, meleeHitSound, meleeMissSound;

    public float rangeMin, rangeMax, rangeDamage, rangeRate = 1.5f, rangeSpread = 0.05f, rangeHitAt = 0.25f;
    public int pellets = 1, burst = 1;
    public float burstGap = 0.1f;
    public string[] rangeAnims = None;
    public string rangeSound;
    public BspDamage rangeKind = BspDamage.Bullet;
    /// <summary>A zap or flame drawn from the gun to what it hit; clear for plain bullets.</summary>
    public Color beam = new Color(0f, 0f, 0f, 0f);
    /// <summary>"spit", "ball" or "hornet": fires one of these instead of a bullet.</summary>
    public string projectile;

    public string painSound, dieSound, alertSound;
    /// <summary>Sentence group prefix for talkers ("SC", "BA").</summary>
    public string sentences;
    /// <summary>What it leaves behind when it dies ("weapon_9mmAR").</summary>
    public string drop;

    static readonly string[] None = new string[0];
    public bool HasMelee => meleeDamage > 0f && meleeRange > 0f;
    public bool HasRanged => rangeDamage > 0f && rangeMax > 0f;
    public bool Fights => HasMelee || HasRanged;
    public float Radius => Mathf.Max(maxs.x, -mins.x);

    static Dictionary<string, BspMonsterInfo> s_table;

    /// <summary>The sheet for a monster class (a plain one for classes not listed).</summary>
    public static BspMonsterInfo For(string className)
    {
        if (s_table == null) Build();
        BspMonsterInfo i;
        if (s_table.TryGetValue((className ?? "").ToLowerInvariant(), out i)) return i;
        return new BspMonsterInfo { className = className ?? "", invulnerable = !(className ?? "").StartsWith("monster_", StringComparison.OrdinalIgnoreCase) };
    }

    static BspMonsterInfo Add(string cls, BspMonsterInfo i)
    {
        i.className = cls;
        s_table[cls] = i;
        return i;
    }

    static string[] A(params string[] s) => s;
    static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

    static void Build()
    {
        s_table = new Dictionary<string, BspMonsterInfo>(StringComparer.OrdinalIgnoreCase);

        // ── People ───────────────────────────────────────────────────────────
        var sci = new BspMonsterInfo
        {
            health = 20f, relation = BspRelation.Ally, talker = true, sentences = "SC",
            painSound = "scientist/sci_pain*10", dieSound = "scientist/sci_die*4",
        };
        Add("monster_scientist", sci);
        Add("monster_sitting_scientist", new BspMonsterInfo
        {
            health = 20f, relation = BspRelation.Ally, talker = true, sentences = "SC", stationary = true,
            mins = V(-14, -14, 0), maxs = V(14, 14, 36), eye = 30f,
            painSound = sci.painSound, dieSound = sci.dieSound,
        });
        Add("hostage_entity", new BspMonsterInfo
        {
            health = 100f, relation = BspRelation.Ally, talker = true,
            painSound = sci.painSound, dieSound = sci.dieSound,
        });
        Add("monster_barney", new BspMonsterInfo
        {
            health = 35f, relation = BspRelation.Ally, talker = true, sentences = "BA",
            rangeMax = 1024f, rangeDamage = 8f, rangeRate = 0.5f, rangeSpread = 0.04f, rangeHitAt = 0.1f,
            rangeAnims = A("shoot_1", "shoot_2"), rangeSound = "barney/ba_attack2.wav",
            painSound = "barney/ba_pain*3", dieSound = "barney/ba_die*3",
        });
        Add("monster_gman", new BspMonsterInfo { invulnerable = true });
        Add("monster_human_grunt", Grunt());
        Add("monster_grunt_repel", Grunt());
        Add("monster_human_assassin", new BspMonsterInfo
        {
            health = 50f, relation = BspRelation.Hostile,
            rangeMax = 1024f, rangeDamage = 8f, rangeRate = 0.6f, rangeSpread = 0.05f, rangeHitAt = 0.1f,
            rangeAnims = A("shoot"), rangeSound = "weapons/pl_gun1.wav|weapons/pl_gun2.wav",
            meleeRange = 64f, meleeDamage = 20f, meleeKind = BspDamage.Club, meleeAnims = A("kick", "kickshort"),
            meleeHitSound = "zombie/claw_strike*3", dieSound = "common/bodydrop*4",
        });

        // ── Aliens ───────────────────────────────────────────────────────────
        Add("monster_zombie", new BspMonsterInfo
        {
            health = 50f, relation = BspRelation.Hostile, yellowBlood = true, eye = 55f,
            meleeRange = 70f, meleeDamage = 20f, meleeAnims = A("attack1", "attack2"), meleeHitAt = 0.4f,
            meleeSound = "zombie/zo_attack*2", meleeHitSound = "zombie/claw_strike*3", meleeMissSound = "zombie/claw_miss*2",
            painSound = "zombie/zo_pain*2", dieSound = "zombie/zo_pain*2",
            alertSound = "zombie/zo_alert10.wav|zombie/zo_alert20.wav|zombie/zo_alert30.wav",
        });
        var crab = Add("monster_headcrab", new BspMonsterInfo
        {
            health = 10f, relation = BspRelation.Hostile, yellowBlood = true, leaps = true,
            mins = V(-12, -12, 0), maxs = V(12, 12, 24), eye = 20f, sight = 768f,
            meleeRange = 256f, meleeDamage = 10f, meleeAnims = A("jump", "jump_variation1", "jump_variation2"), meleeHitAt = 0.2f,
            meleeSound = "headcrab/hc_attack*3", meleeHitSound = "headcrab/hc_headbite.wav",
            painSound = "headcrab/hc_pain*3", dieSound = "headcrab/hc_die*2", alertSound = "headcrab/hc_alert*2",
        });
        Add("monster_babycrab", new BspMonsterInfo
        {
            health = 3f, relation = BspRelation.Hostile, yellowBlood = true, leaps = true,
            mins = V(-8, -8, 0), maxs = V(8, 8, 12), eye = 10f, sight = 512f,
            meleeRange = 160f, meleeDamage = 3f, meleeAnims = crab.meleeAnims, meleeHitAt = 0.2f,
            meleeSound = crab.meleeSound, meleeHitSound = crab.meleeHitSound,
            painSound = crab.painSound, dieSound = crab.dieSound, alertSound = crab.alertSound,
        });
        Add("monster_houndeye", new BspMonsterInfo
        {
            health = 20f, relation = BspRelation.Hostile, yellowBlood = true, blast = true,
            mins = V(-16, -16, 0), maxs = V(16, 16, 36), eye = 24f,
            rangeMax = 384f, rangeDamage = 15f, rangeRate = 2f, rangeHitAt = 0.85f, rangeKind = BspDamage.Sonic,
            rangeAnims = A("attack"), rangeSound = "houndeye/he_blast*3", beam = new Color(0.4f, 0.6f, 1f, 0.8f),
            meleeSound = "houndeye/he_attack*3",
            painSound = "houndeye/he_pain*5", dieSound = "houndeye/he_die*3", alertSound = "houndeye/he_alert*3",
        });
        Add("monster_bullchicken", new BspMonsterInfo
        {
            health = 40f, relation = BspRelation.Hostile, yellowBlood = true,
            mins = V(-32, -32, 0), maxs = V(32, 32, 64), eye = 28f,
            rangeMin = 64f, rangeMax = 784f, rangeDamage = 10f, rangeRate = 2f, rangeHitAt = 0.4f, rangeKind = BspDamage.Acid,
            rangeAnims = A("range"), rangeSound = "bullchicken/bc_attack2.wav|bullchicken/bc_attack3.wav", projectile = "spit",
            meleeRange = 64f, meleeDamage = 25f, meleeAnims = A("bite", "whip"), meleeHitAt = 0.5f,
            meleeHitSound = "bullchicken/bc_bite*3",
            painSound = "bullchicken/bc_pain*4", dieSound = "bullchicken/bc_die*3", alertSound = "bullchicken/bc_idle*5",
        });
        var slave = new BspMonsterInfo
        {
            health = 30f, relation = BspRelation.Hostile, yellowBlood = true, eye = 43f,
            rangeMax = 1024f, rangeDamage = 10f, rangeRate = 2f, rangeHitAt = 0.55f, rangeKind = BspDamage.Shock, rangeSpread = 0.03f,
            rangeAnims = A("zapattack1"), rangeSound = "weapons/electro4.wav", beam = new Color(0.55f, 1f, 0.35f, 1f),
            meleeRange = 64f, meleeDamage = 10f, meleeAnims = A("attack1"),
            meleeHitSound = "zombie/claw_strike*3", meleeMissSound = "zombie/claw_miss*2",
            painSound = "aslave/slv_pain*2", dieSound = "aslave/slv_die*2",
            alertSound = "aslave/slv_alert1.wav|aslave/slv_alert3.wav|aslave/slv_alert4.wav",
        };
        Add("monster_alien_slave", slave);
        Add("monster_vortigaunt", slave);
        Add("monster_alien_grunt", new BspMonsterInfo
        {
            health = 90f, relation = BspRelation.Hostile, yellowBlood = true,
            mins = V(-32, -32, 0), maxs = V(32, 32, 64), eye = 64f,
            rangeMax = 1024f, rangeDamage = 4f, rangeRate = 1.5f, rangeHitAt = 0.3f, burst = 3, burstGap = 0.2f,
            rangeAnims = A("hornetattack", "quickshoot"), rangeSound = "agrunt/ag_fire*3", projectile = "hornet",
            meleeRange = 64f, meleeDamage = 20f, meleeKind = BspDamage.Club, meleeAnims = A("mattack2", "mattack3"),
            meleeHitSound = "zombie/claw_strike*3",
            painSound = "agrunt/ag_pain*5", dieSound = "agrunt/ag_die*5", alertSound = "agrunt/ag_alert*5",
        });
        Add("monster_alien_controller", new BspMonsterInfo
        {
            health = 60f, relation = BspRelation.Hostile, yellowBlood = true, flyer = true,
            mins = V(-32, -32, 0), maxs = V(32, 32, 64), eye = 32f, sight = 2048f,
            rangeMax = 2048f, rangeDamage = 10f, rangeRate = 2f, rangeHitAt = 0.5f, rangeKind = BspDamage.Shock,
            rangeAnims = A("attack1", "attack2"), rangeSound = "controller/con_attack*3", projectile = "ball",
            painSound = "controller/con_pain*3", dieSound = "controller/con_die*2", alertSound = "controller/con_alert*3",
        });
        Add("monster_gargantua", new BspMonsterInfo
        {
            health = 800f, relation = BspRelation.Hostile, yellowBlood = true, bulletProof = true,
            mins = V(-40, -40, 0), maxs = V(40, 40, 214), eye = 139f, sight = 2048f,
            meleeRange = 120f, meleeDamage = 30f, meleeAnims = A("Attack"), meleeHitAt = 0.5f,
            meleeHitSound = "garg/gar_attack*3",
            rangeMax = 330f, rangeDamage = 8f, rangeRate = 0.25f, rangeHitAt = 0.1f, rangeKind = BspDamage.Burn,
            rangeAnims = A("shootflames1"), rangeSound = "garg/gar_flameon1.wav", beam = new Color(1f, 0.55f, 0.1f, 1f),
            painSound = "garg/gar_pain*3", dieSound = "garg/gar_die*2", alertSound = "garg/gar_alert*3",
        });
        Add("monster_bigmomma", new BspMonsterInfo
        {
            health = 400f, relation = BspRelation.Hostile, yellowBlood = true,
            mins = V(-95, -95, 0), maxs = V(95, 95, 190), eye = 160f,
            meleeRange = 128f, meleeDamage = 50f, meleeAnims = A("attack1", "attack1b"),
        });
        Add("monster_ichthyosaur", new BspMonsterInfo
        {
            health = 200f, relation = BspRelation.Hostile, yellowBlood = true, flyer = true,
            mins = V(-32, -32, -32), maxs = V(32, 32, 32), eye = 0f,
            meleeRange = 128f, meleeDamage = 50f, meleeAnims = A("bite_r", "bite_l"),
            meleeHitSound = "ichy/ichy_bite*2", painSound = "ichy/ichy_pain1.wav|ichy/ichy_pain2.wav|ichy/ichy_pain3.wav|ichy/ichy_pain5.wav", dieSound = "ichy/ichy_die*4", alertSound = "ichy/ichy_alert*3",
        });
        Add("monster_leech", new BspMonsterInfo
        {
            health = 2f, relation = BspRelation.Hostile, yellowBlood = true, flyer = true,
            mins = V(-6, -6, 0), maxs = V(6, 6, 6), eye = 3f, sight = 512f,
            meleeRange = 32f, meleeDamage = 2f, meleeAnims = A("attack1", "attack"),
            meleeHitSound = "leech/leech_bite*3", alertSound = "leech/leech_alert*2",
        });
        Add("monster_barnacle", new BspMonsterInfo
        {
            health = 25f, relation = BspRelation.Hostile, yellowBlood = true, stationary = true,
            mins = V(-16, -16, -32), maxs = V(16, 16, 0), eye = -24f,
            painSound = "barnacle/bcl_alert2.wav", dieSound = "barnacle/bcl_die1.wav|barnacle/bcl_die3.wav",
        });
        Add("monster_snark", new BspMonsterInfo
        {
            health = 2f, relation = BspRelation.Hostile, yellowBlood = true, leaps = true,
            mins = V(-4, -4, 0), maxs = V(4, 4, 8), eye = 4f, sight = 512f,
            meleeRange = 128f, meleeDamage = 10f, meleeAnims = A("jump"), meleeHitAt = 0.2f,
            meleeSound = "squeek/sqk_hunt*3", meleeHitSound = "squeek/sqk_deploy1.wav", dieSound = "squeek/sqk_die1.wav",
        });
        Add("monster_tentacle", new BspMonsterInfo { invulnerable = true, stationary = true, mins = V(-32, -32, 0), maxs = V(32, 32, 64) });
        Add("monster_nihilanth", new BspMonsterInfo { invulnerable = true, flyer = true, mins = V(-64, -64, -64), maxs = V(64, 64, 64) });
        Add("monster_flyer_flock", new BspMonsterInfo { invulnerable = true, flyer = true, mins = V(-4, -4, 0), maxs = V(4, 4, 4) });
        Add("monster_cockroach", new BspMonsterInfo
        {
            health = 1f, yellowBlood = true, mins = V(-4, -4, 0), maxs = V(4, 4, 4), eye = 2f,
            dieSound = "roach/rch_die.wav",
        });
        Add("monster_rat", new BspMonsterInfo { health = 8f, mins = V(-6, -6, 0), maxs = V(6, 6, 6), eye = 4f });

        // ── Machines ─────────────────────────────────────────────────────────
        Add("monster_sentry", Turret(40f, V(-16, -16, 0), V(16, 16, 48), 40f, 4f));
        Add("monster_turret", Turret(50f, V(-32, -32, -32), V(32, 32, 32), 0f, 8f));
        Add("monster_miniturret", Turret(40f, V(-16, -16, -16), V(16, 16, 16), 0f, 4f));
        Add("monster_apache", new BspMonsterInfo
        {
            health = 250f, relation = BspRelation.Hostile, flyer = true, mechanical = true, stationary = true,
            mins = V(-64, -64, -32), maxs = V(64, 64, 32), eye = -24f, sight = 2048f,
            rangeMax = 2048f, rangeDamage = 6f, rangeRate = 1.5f, rangeHitAt = 0f, burst = 8, burstGap = 0.1f, rangeSpread = 0.06f,
            rangeSound = "turret/tu_fire1.wav", dieSound = "weapons/mortarhit.wav",
        });
        Add("monster_osprey", new BspMonsterInfo { invulnerable = true, flyer = true, mechanical = true, mins = V(-200, -200, -64), maxs = V(200, 200, 64) });
    }

    static BspMonsterInfo Grunt() => new BspMonsterInfo
    {
        health = 50f, relation = BspRelation.Hostile, eye = 64f, sentences = "HG",
        rangeMax = 1024f, rangeDamage = 4f, rangeRate = 1.2f, rangeHitAt = 0.1f, burst = 3, burstGap = 0.1f, rangeSpread = 0.06f,
        rangeAnims = A("standing_mp5"), rangeSound = "hgrunt/gr_mgun1.wav|hgrunt/gr_mgun2.wav",
        meleeRange = 64f, meleeDamage = 10f, meleeKind = BspDamage.Club, meleeAnims = A("frontkick"),
        meleeHitSound = "zombie/claw_strike*3",
        painSound = "hgrunt/gr_pain*5", dieSound = "hgrunt/gr_die*3", drop = "weapon_9mmAR",
    };

    static BspMonsterInfo Turret(float hp, Vector3 mins, Vector3 maxs, float eye, float dmg) => new BspMonsterInfo
    {
        health = hp, relation = BspRelation.Hostile, mechanical = true, stationary = true,
        mins = mins, maxs = maxs, eye = eye, sight = 1200f,
        rangeMax = 1200f, rangeDamage = dmg, rangeRate = 0.1f, rangeHitAt = 0f, rangeSpread = 0.05f,
        rangeAnims = A("fire"), rangeSound = "turret/tu_fire1.wav",
        alertSound = "turret/tu_deploy.wav", dieSound = "turret/tu_die.wav|turret/tu_die2.wav|turret/tu_die3.wav",
    };

    /// <summary>A copy, for a monster whose keys change it (a shotgun grunt).</summary>
    public BspMonsterInfo Clone() => (BspMonsterInfo)MemberwiseClone();
}

public static class BspCombat
{
    static BspWorld W => BspWorld.Instance;

    /// <summary>Forgets what the last map left (BspWorld calls it when a map starts).</summary>
    public static void Reset() { s_beams.Clear(); }

    // ── Sounds ───────────────────────────────────────────────────────────────
    /// <summary>A file from a sound spec: "zombie/zo_pain*2" is zo_pain1 or
    /// zo_pain2.wav, "a.wav|b.wav" one of them, "!SC_OK" a sentence group.</summary>
    public static string Pick(string spec)
    {
        if (string.IsNullOrEmpty(spec)) return null;
        if (spec.IndexOf('|') >= 0)
        {
            string[] alts = spec.Split('|');
            spec = alts[Math.Min(alts.Length - 1, (int)(Elintria.Random.value * alts.Length))];
        }
        int star = spec.IndexOf('*');
        if (star < 0) return spec;
        int n = Hl.ParseInt(spec.Substring(star + 1), 1);
        int i = 1 + Math.Min(n - 1, (int)(Elintria.Random.value * n));
        return spec.Substring(0, star) + i + ".wav";
    }

    /// <summary>Plays a sound spec at a Half-Life point.</summary>
    public static void Sound(string spec, Vector3 hl, float volume = 1f)
    {
        string f = Pick(spec);
        if (f != null) BspSound.PlayAt(f, Hl.ToScene(hl), volume);
    }

    // ── Lines and boxes ──────────────────────────────────────────────────────
    static float C(Vector3 v, int i) => i == 0 ? v.x : i == 1 ? v.y : v.z;

    /// <summary>Where the segment a→b enters the box [mn, mx]: the fraction
    /// along it and the face's normal. False when it misses - or starts
    /// inside, so whatever is in a box can always get out of it.</summary>
    public static bool SegmentBox(Vector3 a, Vector3 b, Vector3 mn, Vector3 mx, out float frac, out Vector3 normal)
    {
        frac = 1f;
        normal = Vector3.zero;
        Vector3 d = b - a;
        float tmin = -1e9f, tmax = 1f;
        int axis = -1;
        float sign = 0f;
        for (int i = 0; i < 3; ++i)
        {
            float o = C(a, i), dd = C(d, i), lo = C(mn, i), hi = C(mx, i);
            if (Mathf.Abs(dd) < 1e-7f)
            {
                if (o < lo || o > hi) return false;
                continue;
            }
            float t1 = (lo - o) / dd, t2 = (hi - o) / dd, s = -1f;
            if (t1 > t2) { float tt = t1; t1 = t2; t2 = tt; s = 1f; }
            if (t1 > tmin) { tmin = t1; axis = i; sign = s; }
            if (t2 < tmax) tmax = t2;
            if (tmin > tmax) return false;
        }
        if (axis < 0 || tmin < 0f || tmin > 1f) return false;
        frac = tmin;
        normal = axis == 0 ? new Vector3(sign, 0f, 0f) : axis == 1 ? new Vector3(0f, sign, 0f) : new Vector3(0f, 0f, sign);
        return true;
    }

    /// <summary>The box |e| takes up for shots now, when it has one.</summary>
    public static bool BoxOf(BspEntity e, out Vector3 mins, out Vector3 maxs)
    {
        mins = maxs = Vector3.zero;
        if (e == null || e.killed) return false;
        var w = W;
        if (w != null && w.player != null && e == w.player.Entity) return w.player.HitBox(out mins, out maxs);
        return e.behaviour != null && e.behaviour.HitBox(out mins, out maxs);
    }

    /// <summary>The middle of what |e| is (its box, or where it is).</summary>
    public static Vector3 Centre(BspEntity e)
    {
        Vector3 mn, mx;
        if (BoxOf(e, out mn, out mx)) return (mn + mx) * 0.5f;
        if (e != null && e.behaviour != null && e.IsBrush && e.behaviour.Bounds(out mn, out mx)) return (mn + mx) * 0.5f;
        return e != null ? e.HlPosition : Vector3.zero;
    }

    /// <summary>Folds the boxes of monsters (and the player, unless it is
    /// |ignore|) swept by a hull of [hmins, hmaxs] into |best|.</summary>
    public static void TraceBoxes(Vector3 a, Vector3 b, Vector3 hmins, Vector3 hmaxs, BspEntity ignore, bool player, bool onlyBlockers, ref BspTrace best,
                                  bool insideHits = false)
    {
        var w = W;
        if (w == null) return;
        Vector3 d = b - a;
        float len = d.magnitude;
        foreach (BspEntity e in w.Shootables)
        {
            if (e == ignore || e.behaviour == null || (onlyBlockers && !e.behaviour.BlocksMovement)) continue;
            Vector3 mn, mx;
            if (!e.behaviour.HitBox(out mn, out mx)) continue;
            Hit(a, b, len, mn - hmaxs, mx - hmins, e, ref best, insideHits);
        }
        if (player && w.player != null && w.player.Entity != ignore)
        {
            Vector3 mn, mx;
            if (w.player.HitBox(out mn, out mx)) Hit(a, b, len, mn - hmaxs, mx - hmins, w.player.Entity, ref best, insideHits);
        }
    }

    static void Hit(Vector3 a, Vector3 b, float len, Vector3 mn, Vector3 mx, BspEntity e, ref BspTrace best, bool insideHits)
    {
        float f;
        Vector3 n;
        if (insideHits && a.x >= mn.x && a.x <= mx.x && a.y >= mn.y && a.y <= mx.y && a.z >= mn.z && a.z <= mx.z)
        {
            // A shot fired from inside a body (held in a barnacle's mouth)
            // hits it at once.
            if (best.fraction <= 0f) return;
            best.fraction = 0f;
            best.endPos = a;
            best.normal = len > 0.001f ? -(b - a) / len : new Vector3(0f, 0f, 1f);
            best.entity = e;
            best.startSolid = best.allSolid = false;
            return;
        }
        if (!SegmentBox(a, b, mn, mx, out f, out n) || f >= best.fraction) return;
        // Stop a hair short of the face, as the map's own traces do.
        float back = len > 0.001f ? 0.03125f / len : 0f;
        best.fraction = Mathf.Max(0f, f - back);
        best.endPos = a + (b - a) * best.fraction;
        best.normal = n;
        best.entity = e;
        best.startSolid = best.allSolid = false;
    }

    /// <summary>A bullet's path from a to b: the world and brush entities,
    /// then every monster on the way, and the player when |hitPlayer|.</summary>
    public static BspTrace TraceAttack(Vector3 a, Vector3 b, BspEntity ignore, bool hitPlayer = true)
    {
        var w = W;
        if (w == null) return new BspTrace { fraction = 1f, endPos = b };
        BspTrace t = w.Trace(a, b, 0, ignore);
        if (t.startSolid) t.fraction = 0f;
        TraceBoxes(a, b, Vector3.zero, Vector3.zero, ignore, hitPlayer, false, ref t, true);
        return t;
    }

    /// <summary>The first monster (or the player) whose box the line a→b
    /// passes through or starts in - what breaks a tripmine's beam.</summary>
    public static BspEntity BeamBlocker(Vector3 a, Vector3 b, BspEntity ignore)
    {
        var w = W;
        if (w == null) return null;
        BspEntity best = null;
        float bestF = 2f;
        Vector3 mn, mx;
        foreach (BspEntity e in w.Shootables)
        {
            if (e == ignore || e.behaviour == null || !(e.behaviour is BspNpc) || !e.behaviour.HitBox(out mn, out mx)) continue;
            float f = Touches(a, b, mn, mx);
            if (f < bestF) { bestF = f; best = e; }
        }
        if (w.player != null && w.player.Entity != ignore && w.player.HitBox(out mn, out mx))
        {
            float f = Touches(a, b, mn, mx);
            if (f < bestF) best = w.player.Entity;
        }
        return best;
    }

    // Where along a→b it first is in the box (0 when it starts inside), or 2 for never.
    static float Touches(Vector3 a, Vector3 b, Vector3 mn, Vector3 mx)
    {
        if (a.x >= mn.x && a.x <= mx.x && a.y >= mn.y && a.y <= mx.y && a.z >= mn.z && a.z <= mx.z) return 0f;
        float f;
        Vector3 n;
        return SegmentBox(a, b, mn, mx, out f, out n) ? f : 2f;
    }

    /// <summary>Whether |b| can be seen from |a| (only the world and brushes block).</summary>
    public static bool Visible(Vector3 a, Vector3 b, BspEntity ignore, BspEntity target = null)
    {
        var w = W;
        if (w == null) return true;
        BspTrace t = w.Trace(a, b, 0, ignore);
        return !t.startSolid && (t.fraction >= 0.99f || (target != null && t.entity == target));
    }

    // ── Damage ───────────────────────────────────────────────────────────────
    /// <summary>Hurts |target|: the player, a monster, a breakable, a
    /// shootable button. True when it took the damage.</summary>
    public static bool Damage(BspEntity target, float amount, BspEntity attacker, Vector3 dir, BspDamage kind)
    {
        if (target == null || target.killed || amount <= 0f) return false;
        var w = W;
        if (w != null && w.player != null && target == w.player.Entity)
        {
            w.player.TakeDamage(amount, attacker, kind, dir);
            return true;
        }
        return target.behaviour != null && target.behaviour.TakeDamage(amount, attacker, dir, kind);
    }

    /// <summary>Whether shots at |e| draw blood (and what colour).</summary>
    public static bool Bleeds(BspEntity e, out bool yellow)
    {
        yellow = false;
        var w = W;
        if (e == null) return false;
        if (w != null && w.player != null && e == w.player.Entity) return true;
        var npc = e.behaviour as BspNpc;
        if (npc == null || npc.Info.mechanical || npc.Info.invulnerable) return false;
        yellow = npc.Info.yellowBlood;
        return true;
    }

    /// <summary>A spread of |dir| (Half-Life's: up to |spread| radians either way).</summary>
    public static Vector3 Spread(Vector3 dir, float spread)
    {
        if (spread <= 0f) return dir;
        Vector3 right = Vector3.Cross(dir, new Vector3(0f, 0f, 1f));
        if (right.sqrMagnitude < 1e-4f) right = new Vector3(1f, 0f, 0f);
        right = right.normalized;
        Vector3 up = Vector3.Cross(right, dir).normalized;
        float x = Elintria.Random.Range(-0.5f, 0.5f) + Elintria.Random.Range(-0.5f, 0.5f);
        float y = Elintria.Random.Range(-0.5f, 0.5f) + Elintria.Random.Range(-0.5f, 0.5f);
        return (dir + right * (x * spread) + up * (y * spread)).normalized;
    }

    /// <summary>Fires |count| bullets from |src| along |dir|; each hurts what
    /// it hits and marks it (blood, sparks). Returns the last one's trace.</summary>
    public static BspTrace FireBullets(Vector3 src, Vector3 dir, int count, float spread, float range, float damage,
                                       BspEntity attacker, BspDamage kind = BspDamage.Bullet, bool tracer = false)
    {
        var last = new BspTrace { fraction = 1f, endPos = src + dir * range };
        for (int i = 0; i < Math.Max(1, count); ++i)
        {
            Vector3 d = Spread(dir, spread);
            BspTrace t = TraceAttack(src, src + d * range, attacker);
            last = t;
            if (tracer && Elintria.Random.value < 0.35f) Beam(src + d * 24f, t.endPos, new Color(1f, 0.9f, 0.55f, 0.8f), 1.5f, 0.04f);
            if (t.fraction >= 1f) continue;
            Struck(t, d, damage, attacker, kind);
        }
        return last;
    }

    /// <summary>What a bullet (or a crowbar) does where it lands: blood or
    /// sparks, a sound, and the damage.</summary>
    public static void Struck(BspTrace t, Vector3 dir, float damage, BspEntity attacker, BspDamage kind, bool quiet = false)
    {
        bool yellow;
        if (Bleeds(t.entity, out yellow))
        {
            BspEffects.Blood(t.endPos, -dir, yellow, Mathf.Clamp((int)damage, 4, 24));
            if (!quiet && kind == BspDamage.Bullet) Sound("weapons/bullet_hit1.wav|weapons/bullet_hit2.wav", t.endPos, 0.7f);
        }
        else
        {
            BspEffects.Impact(t.endPos, t.normal);
            if (!quiet && kind == BspDamage.Bullet && Elintria.Random.value < 0.3f) Sound("weapons/ric*5", t.endPos, 0.6f);
        }
        Damage(t.entity, damage, attacker, dir, kind);
    }

    /// <summary>Hurts everything within |radius| of |centre| that it can
    /// reach, less with distance (Half-Life's RadiusDamage).</summary>
    public static void RadiusDamage(Vector3 centre, float damage, float radius, BspEntity attacker, BspDamage kind = BspDamage.Blast, string sparedClass = null)
    {
        var w = W;
        if (w == null || radius <= 0f || damage <= 0f) return;
        centre.z += 1f;
        var hit = new List<KeyValuePair<BspEntity, Vector3>>();
        if (w.player != null && w.player.Entity != null) hit.Add(new KeyValuePair<BspEntity, Vector3>(w.player.Entity, Vector3.zero));
        foreach (BspEntity e in w.Shootables) hit.Add(new KeyValuePair<BspEntity, Vector3>(e, Vector3.zero));
        foreach (BspEntity e in w.Damageables) hit.Add(new KeyValuePair<BspEntity, Vector3>(e, Vector3.zero));
        foreach (var kv in hit)
        {
            BspEntity e = kv.Key;
            if (e == null || e.killed) continue;
            if (sparedClass != null && string.Equals(e.className, sparedClass, StringComparison.OrdinalIgnoreCase)) continue;
            Vector3 mn, mx;
            if (!BoxOf(e, out mn, out mx) && !(e.IsBrush && e.behaviour != null && e.behaviour.Bounds(out mn, out mx))) continue;
            Vector3 near = new Vector3(Mathf.Clamp(centre.x, mn.x, mx.x), Mathf.Clamp(centre.y, mn.y, mx.y), Mathf.Clamp(centre.z, mn.z, mx.z));
            float dist = (near - centre).magnitude;
            if (dist > radius) continue;
            Vector3 mid = (mn + mx) * 0.5f;
            if (!Visible(centre, mid, null, e) && !Visible(centre, near, null, e)) continue;
            float dmg = damage * (1f - dist / radius);
            if (dmg <= 0.5f) continue;
            Vector3 dir = mid - centre;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : new Vector3(0f, 0f, 1f);
            Damage(e, dmg, attacker, dir, kind);
        }
    }

    /// <summary>A grenade, a rocket, a barrel: fire and smoke, the sound, a
    /// shake, and damage out to 2.5 x |magnitude| units.</summary>
    public static void Explode(Vector3 hl, float magnitude, BspEntity attacker, bool hurts = true)
    {
        BspEffects.Explosion(hl, magnitude);
        Sound("weapons/explode3.wav|weapons/explode4.wav|weapons/explode5.wav", hl, 1f);
        var w = W;
        if (w != null && w.player != null)
        {
            float d = (w.player.HlOrigin - hl).magnitude;
            if (d < magnitude * 5f) w.player.Shake(Mathf.Clamp(magnitude / 15f, 2f, 12f) * (1f - d / (magnitude * 5f)), 0.8f, 3f);
        }
        if (hurts) RadiusDamage(hl, magnitude, magnitude * 2.5f, attacker);
        Noise(hl, 1500f, attacker);
    }

    /// <summary>Tells the monsters within |radius| they heard fighting.</summary>
    public static void Noise(Vector3 hl, float radius, BspEntity source)
    {
        var w = W;
        if (w == null) return;
        foreach (BspEntity e in w.Shootables)
        {
            var npc = e.behaviour as BspNpc;
            if (npc == null || e == source) continue;
            if ((e.HlPosition - hl).magnitude <= radius) npc.Hear(hl, source);
        }
    }

    /// <summary>A muzzle flash: a burst of short bright lines at |hl|, out along |dir|.</summary>
    public static void Flash(Vector3 hl, Vector3 dir, float size = 6f)
    {
        Vector3 right = Vector3.Cross(dir, new Vector3(0f, 0f, 1f));
        right = right.sqrMagnitude > 1e-4f ? right.normalized : new Vector3(1f, 0f, 0f);
        Vector3 up = Vector3.Cross(right, dir).normalized;
        var core = new Color(1f, 0.95f, 0.7f, 1f);
        var glow = new Color(1f, 0.7f, 0.25f, 0.85f);
        Beam(hl, hl + dir * size * 1.6f, core, 5f, 0.08f);
        Beam(hl - right * size * 0.6f, hl + right * size * 0.6f, glow, 4f, 0.08f);
        Beam(hl - up * size * 0.6f, hl + up * size * 0.6f, glow, 4f, 0.08f);
        Beam(hl + (right + up) * size * 0.35f, hl - (right + up) * size * 0.35f, glow, 3f, 0.08f);
    }

    // ── Beams (tracers, zaps, the gluon gun) ─────────────────────────────────
    struct BeamLine { public Vector3 a, b; public Color c; public float width, until, noise; }
    static readonly List<BeamLine> s_beams = new List<BeamLine>();

    /// <summary>A line from a to b (Half-Life points) for |seconds| (0: this
    /// frame), jagged by |noise| units.</summary>
    public static void Beam(Vector3 hlA, Vector3 hlB, Color c, float width, float seconds, float noise = 0f)
    {
        if (s_beams.Count > 256) s_beams.RemoveAt(0);
        s_beams.Add(new BeamLine { a = hlA, b = hlB, c = c, width = width, until = Time.time + seconds, noise = noise });
    }

    /// <summary>Draws the beams and lets the old ones go. BspWorld calls it every frame.</summary>
    public static void Tick()
    {
        float now = Time.time;
        for (int i = s_beams.Count - 1; i >= 0; --i)
        {
            BeamLine l = s_beams[i];
            Draw(l);
            if (now >= l.until) s_beams.RemoveAt(i);
        }
    }

    static void Draw(BeamLine l)
    {
        Vector3 a = Hl.ToScene(l.a), b = Hl.ToScene(l.b);
        int segs = l.noise > 0f ? 10 : 1;
        var lines = new float[segs * 10];
        Vector3 axis = b - a;
        Vector3 side = Vector3.Cross(axis, Vector3.up);
        if (side.sqrMagnitude < 1e-8f) side = Vector3.right;
        side = side.normalized;
        Vector3 up = Vector3.Cross(side, axis.normalized);
        Vector3 prev = a;
        float j = l.noise * Hl.Scale;
        for (int i = 1; i <= segs; ++i)
        {
            Vector3 p = Vector3.Lerp(a, b, (float)i / segs);
            if (i < segs && j > 0f) p += side * Elintria.Random.Range(-j, j) + up * Elintria.Random.Range(-j, j);
            int o = (i - 1) * 10;
            lines[o] = prev.x; lines[o + 1] = prev.y; lines[o + 2] = prev.z;
            lines[o + 3] = p.x; lines[o + 4] = p.y; lines[o + 5] = p.z;
            lines[o + 6] = l.c.r; lines[o + 7] = l.c.g; lines[o + 8] = l.c.b; lines[o + 9] = l.c.a;
            prev = p;
        }
        Lines3D.Submit(lines, segs, l.width);
    }
}
