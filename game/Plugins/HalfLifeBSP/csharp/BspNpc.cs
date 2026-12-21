// ─────────────────────────────────────────────────────────────────────────────
//  Monsters and the sequences that direct them
//
//  A monster stands in its idle, walks its path_corner route when it has one,
//  follows the player when used (scientists and guards), and is taken over by
//  scripted_sequence / aiscripted_sequence entities: walked or run to the
//  sequence's spot (through the AI node graph when there is one), turned to
//  face its angle, played its idle until triggered and then its action, after
//  which the sequence fires its target. scripted_sentence makes it talk.
//
//  It fights as its class does in the game (BspMonsterInfo): a hostile one
//  that sees or hears the player chases them through the node graph and
//  claws, bites, leaps, zaps or shoots; a guard shoots the hostile ones; a
//  turret deploys and fires. Shots hurt it - it flinches, cries out, and at
//  no health plays a death and stays as a corpse (or bursts, from a blast).
//  Shoot a guard twice and he turns on the player. Scientists and guards say
//  hello, follow when used ("UseSentence" / "UnUseSentence"), and a
//  following scientist patches a badly hurt player up. A barnacle pulls the
//  player up its tongue and chews. "TriggerCondition" fires "TriggerTarget"
//  when the monster sees the player, is hurt, is down to half health, dies,
//  or hears the player.
//
//  The game moves a monster by its animation's ground speed; so does this.
//  Positions are kept on the floor with the map's own hull; the origin is
//  the monster's feet, as the map places it.
// ─────────────────────────────────────────────────────────────────────────────
using System;
using System.Collections.Generic;
using Elintria;

public class BspNpc : BspBehaviour
{
    public enum Mode { Idle, WalkPath, Follow, MoveTo, Scripted, Dead, Combat }
    public Mode mode = Mode.Idle;

    BspStudioModel m_model;
    string m_cls = "";
    float m_yaw, m_yawTarget;
    BspEntity m_corner;               // path_corner being walked to
    List<Vector3> m_route;            // scene positions
    int m_routeIndex;
    float m_moveSpeed;                // Half-Life units/s
    string m_moveAnim;
    Action m_onArrive;
    BspScriptedSequence m_script;
    bool m_dead, m_poseDead, m_flyer;
    float m_nextThink;

    // ── Fighting ─────────────────────────────────────────────────────────────
    BspMonsterInfo m_info;
    BspEntity m_enemy;
    float m_enemySeen = -100f;
    Vector3 m_enemyLast;
    float m_nextSense, m_nextAttack, m_nextRoute, m_nextPain, m_busyUntil, m_nextTouch, m_blockedSince = -1f;
    float m_attackAt = float.MaxValue;
    int m_attackKind, m_burstLeft;            // 1 melee, 2 ranged
    bool m_wasFollowing, m_angry, m_suspicious, m_alerted, m_halfHealth, m_flinching;
    bool m_waitTillSeen, m_prisoner, m_gag, m_waitForScript;
    int m_triggerCondition;
    string m_triggerTarget;
    // Headcrab leaps
    bool m_leaping, m_leapBit;
    Vector3 m_leapFrom, m_leapTo;
    float m_leapStart, m_leapTime;
    // Talking
    bool m_greeted;
    float m_nextHeal, m_healAt = -1f, m_lookUntil;
    static float s_talkUntil;
    // Turrets
    bool m_turretOn, m_deployed;
    float m_retireAt = -1f;
    // Barnacles
    float m_tongue = -1f, m_nextChew;
    bool m_holding;
    float m_fadeAt = -1f;
    // On the floor: settled when it first appears, falling when it walks off
    // an edge (or dies in the air).
    bool m_settled, m_grounded = true;
    float m_fall, m_nextGround;

    /// <summary>The class's fighting sheet.</summary>
    public BspMonsterInfo Info => m_info ?? (m_info = BspMonsterInfo.For(e.className));
    public float Health { get; private set; }
    public float MaxHealth { get; private set; }
    public bool Alive => !m_dead;
    /// <summary>What it is fighting, or null.</summary>
    public BspEntity Enemy => m_enemy;
    /// <summary>A guard the player has shot twice: he fights the player now.</summary>
    public bool Angry => m_angry;
    public bool IsBusy => mode == Mode.Scripted || mode == Mode.MoveTo;
    public BspStudioModel Model => m_model;
    /// <summary>In the game now: not removed, and not a hidden monstermaker copy.</summary>
    public bool Present => !e.killed && e.gameObject != null && e.gameObject.activeSelf;
    /// <summary>Following the player (or will again after a fight).</summary>
    public bool Following => mode == Mode.Follow || (mode == Mode.Combat && m_wasFollowing);
    /// <summary>Before the disaster: busy, and won't follow.</summary>
    public bool PreDisaster => e.HasFlag(256);

    bool IsTalker => Info.talker;
    bool IsBarney => m_cls == "monster_barney";
    bool IsScientist => m_cls == "monster_scientist" || m_cls == "monster_sitting_scientist";
    bool IsTurret => Info.mechanical && Info.stationary && m_cls != "monster_apache";
    bool IsBarnacle => m_cls == "monster_barnacle";
    bool IsRoach => m_cls == "monster_cockroach";

    public override bool Usable => !m_dead && !m_angry && (IsTalker || mode == Mode.Follow) && mode != Mode.Scripted;
    public override bool BlocksMovement => !m_dead && !IsBarnacle && !IsRoach && Info.Radius > 6f;

    public override bool HitBox(out Vector3 mins, out Vector3 maxs)
    {
        Vector3 o = e.HlPosition;
        mins = o + Info.mins;
        maxs = o + Info.maxs;
        return !m_dead && !m_poseDead && Present;
    }

    /// <summary>Forgets the last game's talking (BspWorld calls it when a map starts).</summary>
    public static void ResetStatics() { s_talkUntil = 0f; }

    public override void Start()
    {
        m_cls = (e.className ?? "").ToLowerInvariant();
        m_model = e.gameObject.GetComponent<BspStudioModel>();
        m_yaw = m_yawTarget = Hl.ModelYaw(e.transform.rotation);
        m_info = BspMonsterInfo.For(m_cls);
        if ((m_cls == "monster_human_grunt" || m_cls == "monster_grunt_repel") && (e.GetInt("weapons", 0) & 8) != 0)
        {
            // A shotgunner.
            m_info = m_info.Clone();
            m_info.pellets = 6; m_info.rangeDamage = 3f; m_info.rangeSpread = 0.1f; m_info.burst = 1; m_info.rangeMax = 640f;
            m_info.rangeAnims = new[] { "standing_shotgun" }; m_info.rangeSound = "weapons/sbarrel1.wav"; m_info.drop = "weapon_shotgun";
        }
        m_poseDead = m_cls.EndsWith("_dead");
        m_dead = m_poseDead;
        m_flyer = m_info.flyer || m_cls == "monster_alien_controller" || m_cls == "monster_flyer_flock" || m_cls == "monster_apache" ||
                  m_cls == "monster_osprey" || m_cls == "monster_ichthyosaur" || m_cls == "monster_leech" || m_cls == "monster_nihilanth";
        float hp = e.GetFloat("health", 0f);
        MaxHealth = Health = hp > 0f ? hp : m_info.health;
        m_waitTillSeen = e.HasFlag(1);
        m_gag = e.HasFlag(2);
        m_prisoner = e.HasFlag(16);
        m_waitForScript = e.HasFlag(128);
        m_triggerCondition = e.GetInt("TriggerCondition", 0);
        m_triggerTarget = e.Get("TriggerTarget");
        if (IsTurret)
        {
            // Turrets: "Autostart" (32), "Start inactive" (64); one with a
            // name waits to be switched on.
            m_waitTillSeen = m_prisoner = m_waitForScript = false;
            m_turretOn = (string.IsNullOrEmpty(e.targetName) || e.HasFlag(32)) && !e.HasFlag(64);
            PlayAnim("idle_off", true, 0f, true);
        }
        if (m_dead) mode = Mode.Dead;
        m_nextSense = Now + Elintria.Random.Range(0.05f, 0.4f);
    }

    public override void MapStarted()
    {
        if (m_dead || mode == Mode.Scripted) return;
        if (!string.IsNullOrEmpty(e.target) && !e.HasFlag(128))
        {
            BspEntity corner = BspEntity.Find(e.target);
            if (corner != null && string.Equals(corner.className, "path_corner", StringComparison.OrdinalIgnoreCase))
                WalkPath(corner);
        }
    }

    // ── Animation ────────────────────────────────────────────────────────────
    /// <summary>Plays |seq|; a loop already playing is left running unless |restart|.</summary>
    public bool PlayAnim(string seq, bool loop = true, float blend = 0.2f, bool restart = false)
    {
        if (m_model == null || string.IsNullOrEmpty(seq)) return false;
        if (!restart && loop && m_model.loop && string.Equals(m_model.sequence, seq, StringComparison.OrdinalIgnoreCase)) return true;
        return m_model.Play(seq, loop, 1f, blend);
    }

    /// <summary>The first of |names| the model has, or null.</summary>
    string Pick(params string[] names)
    {
        if (m_model == null) return null;
        string[] all = m_model.Sequences;
        foreach (string n in names)
            foreach (string s in all)
                if (string.Equals(s, n, StringComparison.OrdinalIgnoreCase)) return s;
        return null;
    }

    /// <summary>One of |names| the model has, at random.</summary>
    string PickAny(string[] names)
    {
        if (m_model == null || names == null || names.Length == 0) return null;
        var have = new List<string>();
        foreach (string n in names) { string s = Pick(n); if (s != null) have.Add(s); }
        return have.Count == 0 ? null : have[Math.Min(have.Count - 1, (int)(Elintria.Random.value * have.Count))];
    }

    float AnimLength(float fallback)
    {
        float l = m_model != null ? m_model.Model.length : 0f;
        return l > 0.05f ? l : fallback;
    }

    public string IdleAnim
    {
        get
        {
            if (IsTurret) return m_deployed ? Pick("spin") ?? "idle_off" : "idle_off";
            return Pick(m_model != null ? m_model.sequence : "idle", "idle1", "idle", "idle2", "look_idle", "deep_idle") ?? (m_model != null ? m_model.sequence : null);
        }
    }
    public string WalkAnim => Pick("walk", "walk1", "walk2", "walk_scared", "crawl") ?? IdleAnim;
    public string RunAnim => Pick("run", "run1", "run2", "runscared") ?? WalkAnim;
    string CombatIdle => IsTurret ? (Pick("spin") ?? IdleAnim) : (Pick("combatidle", "madidle", "idle_angry", "threat") ?? Pick("idle1", "idle", "look_idle") ?? IdleAnim);

    // ── Movement ─────────────────────────────────────────────────────────────
    /// <summary>Walks (or runs) to |hlTarget|, through the node graph when the
    /// straight line is blocked, then calls |onArrive|.</summary>
    public void MoveTo(Vector3 hlTarget, bool run, Action onArrive, Mode asMode = Mode.MoveTo)
    {
        m_onArrive = onArrive;
        string anim = run ? RunAnim : WalkAnim;
        if (anim != m_moveAnim || m_route == null) m_moveSpeed = 0f;
        m_moveAnim = anim;
        mode = asMode;
        m_route = null;
        Vector3 here = e.HlPosition;
        if (World != null && World.graph != null && !Clear(here, hlTarget))
        {
            m_route = World.graph.Route(e.transform.position, Hl.ToScene(hlTarget), BspNodeGraph.LinkHuman, m_flyer);
        }
        if (m_route == null) m_route = new List<Vector3> { Hl.ToScene(hlTarget) };
        m_routeIndex = 0;
        PlayAnim(m_moveAnim, true);
    }

    bool Clear(Vector3 a, Vector3 b)
    {
        if (World == null || World.collision == null) return true;
        BspTrace t = World.Trace(a + new Vector3(0, 0, 8), b + new Vector3(0, 0, 8), 0, e);
        return t.fraction >= 0.99f;
    }

    public void WalkPath(BspEntity corner)
    {
        m_corner = corner;
        if (corner == null) { Idle(); return; }
        MoveTo(corner.origin, false, OnCorner, Mode.WalkPath);
    }

    void OnCorner()
    {
        BspEntity c = m_corner;
        if (c == null) { Idle(); return; }
        string msg = c.Get("message");
        if (!string.IsNullOrEmpty(msg)) World.FireTargets(msg, e, c);
        float wait = c.GetFloat("wait", 0f);
        BspEntity next = BspEntity.Find(c.target);
        if (next == null || c.HasFlag(1)) { Idle(); return; }
        if (wait > 0f)
        {
            Idle();
            m_nextThink = Now + wait;
            m_corner = next;
            mode = Mode.WalkPath;
            m_route = null;
            return;
        }
        WalkPath(next);
    }

    public void Idle()
    {
        mode = Mode.Idle;
        m_route = null;
        PlayAnim(IdleAnim, true);
    }

    public void Follow(bool on)
    {
        if (on) { mode = Mode.Follow; m_route = null; m_nextThink = 0f; }
        else Idle();
    }

    public override void Use(BspEntity activator, BspEntity caller, BspUseType type, float value)
    {
        if (m_dead) return;
        if (IsTurret)
        {
            m_turretOn = type == BspUseType.On ? true : type == BspUseType.Off ? false : !m_turretOn;
            if (!m_turretOn && mode == Mode.Combat) EndCombat(false);
            return;
        }
        if (mode == Mode.Scripted) return;
        var p = World != null ? World.player : null;
        if (p == null || activator != p.Entity || !IsTalker || m_angry) return;
        // Turn to the player and answer.
        FaceYaw(Hl.YawOf(p.HlOrigin - e.HlPosition));
        m_lookUntil = Now + 2.5f;
        m_greeted = true;
        if (Info.stationary || PreDisaster)
        {
            // Sitting at a desk, or before the disaster: busy.
            Speak(PreDisaster ? Group("_POK") : Group("_HELLO"), true);
            return;
        }
        if (!Following)
        {
            Speak(Sentence("UseSentence", "_OK"), true);
            if (mode == Mode.Combat) m_wasFollowing = true; else Follow(true);
        }
        else
        {
            Speak(Sentence("UnUseSentence", "_WAIT"), true);
            if (mode == Mode.Combat) m_wasFollowing = false; else Follow(false);
        }
    }

    public override void Update(float dt)
    {
        if (!Present) return;
        if (!m_settled)
        {
            // The game lifts a monster a unit and drops it onto the floor when
            // it spawns; maps place them a little above or in it.
            m_settled = true;
            if (Drops) DropToFloor();
        }
        // The floor can go from under it (a broken panel, a lift moving
        // away): it lets go and falls, as the game's monsters do when they
        // lose their ground.
        if (m_grounded && Drops && mode != Mode.Scripted && !m_leaping && Now >= m_nextGround)
        {
            m_nextGround = Now + 0.1f;
            if (!OnGround()) { m_grounded = false; m_fall = 0f; }
        }
        if (!m_grounded && Drops && mode != Mode.Scripted && !m_leaping) Fall(dt);
        if (m_dead)
        {
            if (m_fadeAt > 0f && Now >= m_fadeAt) { m_fadeAt = -1f; SetVisible(false); }
            return;
        }
        if (IsBarnacle) { BarnacleThink(); return; }
        if (m_leaping) LeapThink();
        if (Now >= m_nextTouch)
        {
            m_nextTouch = Now + 0.2f;
            TouchTriggers();
            if (m_dead) return;
        }
        if (Now >= m_nextSense)
        {
            m_nextSense = Now + 0.3f;
            Sense();
        }
        if (m_flinching && Now >= m_busyUntil)
        {
            // Back to what it was doing after a flinch (or a heal).
            m_flinching = false;
            if (m_route != null) PlayAnim(m_moveAnim, true, 0.2f, true);
            else if (mode != Mode.Combat && mode != Mode.Scripted) PlayAnim(IdleAnim, true, 0.2f, true);
        }
        if (IsTurret && !m_turretOn && mode == Mode.Combat) EndCombat(false);
        if (IsTurret && m_deployed && mode != Mode.Combat && m_retireAt > 0f && Now >= m_retireAt)
        {
            m_retireAt = -1f;
            m_deployed = false;
            PlayAnim("retire", false, 0.1f, true);
        }
        bool busy = Now < m_busyUntil && mode != Mode.Combat && mode != Mode.Scripted;
        if (!busy)
            switch (mode)
            {
                case Mode.WalkPath:
                    if (m_route == null && m_corner != null && Now >= m_nextThink) WalkPath(m_corner);
                    else FollowRoute(dt);
                    break;
                case Mode.MoveTo:
                    FollowRoute(dt);
                    break;
                case Mode.Follow:
                    FollowPlayer(dt);
                    break;
                case Mode.Scripted:
                    if (m_route != null) FollowRoute(dt);
                    break;
                case Mode.Combat:
                    CombatThink(dt);
                    break;
            }
        if (IsTalker) TalkThink();
        if (Info.stationary && !IsTurret) return;      // seated, or fixed to the ceiling
        // Turn smoothly toward where it wants to face.
        m_yaw += Mathf.Clamp(Hl.AngleDelta(m_yaw, m_yawTarget), -270f * dt, 270f * dt);
        e.transform.rotation = Hl.ModelRotation(m_yaw);
    }

    public void FaceYaw(float yaw, bool instant = false)
    {
        m_yawTarget = yaw;
        if (instant) { m_yaw = yaw; e.transform.rotation = Hl.ModelRotation(m_yaw); }
    }

    void FollowRoute(float dt)
    {
        if (m_route == null) return;
        if (m_routeIndex >= m_route.Count)
        {
            m_route = null;
            Action a = m_onArrive;
            m_onArrive = null;
            if (a != null) a(); else Idle();
            return;
        }
        Vector3 here = e.HlPosition;
        Vector3 goal = Hl.ToHl(m_route[m_routeIndex]);
        Vector3 flat = goal - here;
        if (!m_flyer) flat.z = 0f;
        float dist = flat.magnitude;
        if (m_moveSpeed <= 0f)
        {
            float gs = m_model != null ? m_model.GroundSpeed / Hl.Scale : 0f;
            m_moveSpeed = gs > 1f ? gs : (m_moveAnim == RunAnim ? 220f : 70f);
        }
        float step = m_moveSpeed * dt;
        if (dist <= Math.Max(step, 4f))
        {
            ++m_routeIndex;
            return;
        }
        FaceYaw(Hl.YawOf(flat));
        Vector3 next = here + flat * (step / dist);
        if (!m_flyer) next = OnFloor(here, next);
        // The player in the way: wait for them (a scripted walk gives up
        // waiting after a while, so a map cannot stall on the player).
        if (InPlayer(next) && !InPlayer(here))
        {
            if (m_blockedSince < 0f) m_blockedSince = Now;
            if (mode != Mode.Scripted || Now - m_blockedSince < 2f) return;
        }
        else m_blockedSince = -1f;
        e.transform.position = Hl.ToScene(next);
    }

    bool InPlayer(Vector3 at)
    {
        var p = World != null ? World.player : null;
        Vector3 pm, px;
        if (p == null || !BlocksMovement || !p.HitBox(out pm, out px)) return false;
        Vector3 mn = at + Info.mins + new Vector3(2f, 2f, 2f), mx = at + Info.maxs - new Vector3(2f, 2f, 2f);
        return mn.x < px.x && mx.x > pm.x && mn.y < px.y && mx.y > pm.y && mn.z < px.z && mx.z > pm.z;
    }

    /// <summary>The hull it moves with (by its size, as the engine picks one).</summary>
    int Hull => Info.Radius <= 4f ? 0 : Info.maxs.z <= 36f ? 3 : (Info.Radius > 24f ? 2 : 1);
    /// <summary>How far above the feet that hull's centre is.</summary>
    float HalfHeight => BspCollision.HullMaxs[Hull].z;

    /// <summary>Monsters that stand on the floor (not turrets, barnacles,
    /// fliers or swimmers, which stay where the map put them).</summary>
    bool Drops => !m_flyer && !IsBarnacle && !IsTurret && m_cls != "monster_tentacle" && m_cls != "monster_furniture" &&
                  m_cls != "cycler" && !m_cls.StartsWith("xen_", StringComparison.Ordinal);

    /// <summary>Puts it on whatever is below: up out of a floor it was placed
    /// in (a stair's height at most), then down onto the floor within 256
    /// units. False when there is none (it stays put).</summary>
    public bool DropToFloor()
    {
        if (World == null || World.collision == null) return false;
        int hull = Hull;
        float half = HalfHeight;
        Vector3 c = e.HlPosition + new Vector3(0f, 0f, half + 1f);
        BspTrace t = World.Trace(c, c, hull, e, true);
        for (int lift = 0; lift < 18 && (t.startSolid || t.allSolid); ++lift)
        {
            c.z += 1f;
            t = World.Trace(c, c, hull, e, true);
        }
        if (t.startSolid || t.allSolid) return false;
        t = World.Trace(c, c - new Vector3(0f, 0f, 256f), hull, e, true);
        if (t.startSolid || t.fraction >= 1f) return false;
        e.transform.position = Hl.ToScene(t.endPos - new Vector3(0f, 0f, half));
        m_grounded = true;
        m_fall = 0f;
        return true;
    }

    /// <summary>How far its feet are above the floor below (negative: in it);
    /// NaN for monsters that do not stand on floors, infinity for no floor.</summary>
    public float FloorGap()
    {
        if (!Drops || World == null || World.collision == null) return float.NaN;
        int hull = Hull;
        float half = HalfHeight;
        Vector3 c = e.HlPosition + new Vector3(0f, 0f, half);
        BspTrace t = World.Trace(c, c, hull, e, true);
        if (t.startSolid || t.allSolid)
        {
            // In the floor: how far up it has to come to be clear of it.
            for (float up = 1f; up <= 72f; up += 1f)
                if (!World.Trace(c + new Vector3(0f, 0f, up), c + new Vector3(0f, 0f, up), hull, e, true).startSolid) return -up;
            return -72f;
        }
        t = World.Trace(c, c - new Vector3(0f, 0f, 1024f), hull, e, true);
        return t.fraction >= 1f ? float.PositiveInfinity : t.fraction * 1024f;
    }

    /// <summary>Whether something is under its feet (within a couple of
    /// units). Stuck in something counts as standing.</summary>
    bool OnGround()
    {
        if (World == null || World.collision == null) return true;
        Vector3 c = e.HlPosition + new Vector3(0f, 0f, HalfHeight);
        BspTrace t = World.Trace(c, c - new Vector3(0f, 0f, 2f), Hull, e, true);
        return t.startSolid || t.allSolid || t.fraction < 1f;
    }

    // Off an edge (or dead in the air): it falls, as the game's monsters do.
    void Fall(float dt)
    {
        if (World == null || World.collision == null) { m_grounded = true; return; }
        float half = HalfHeight;
        Vector3 c = e.HlPosition + new Vector3(0f, 0f, half);
        m_fall = Mathf.Min(m_fall + 800f * dt, 2000f);
        BspTrace t = World.Trace(c, c - new Vector3(0f, 0f, m_fall * dt + 1f), Hull, e, true);
        if (t.startSolid || t.allSolid) { m_grounded = true; m_fall = 0f; return; }
        e.transform.position = Hl.ToScene(t.endPos - new Vector3(0f, 0f, half));
        if (t.fraction < 1f) { m_grounded = true; m_fall = 0f; }
    }

    // Steps up and down stairs, as the hull lets a walker: the origin is the
    // feet, the hull's centre half its height above them. No floor within a
    // step: it falls.
    Vector3 OnFloor(Vector3 from, Vector3 to)
    {
        if (World == null || World.collision == null) return to;
        int hull = Hull;
        float half = HalfHeight;
        Vector3 c = to + new Vector3(0f, 0f, half);
        BspTrace t = World.Trace(c + new Vector3(0, 0, 18f), c - new Vector3(0, 0, 48f), hull, e, true);
        // A low place (a vent, a duct): no room to step up, so look down from here.
        if (t.startSolid || t.allSolid) t = World.Trace(c, c - new Vector3(0, 0, 48f), hull, e, true);
        if (t.startSolid || t.allSolid) return to;
        if (t.fraction < 1f)
        {
            to.z = t.endPos.z - half;
            m_grounded = true;
            m_fall = 0f;
        }
        else if (mode != Mode.Scripted) m_grounded = false;
        return to;
    }

    void FollowPlayer(float dt)
    {
        var p = World != null ? World.player : null;
        if (p == null) return;
        Vector3 here = e.HlPosition, there = p.HlOrigin;
        Vector3 d = there - here;
        d.z = 0f;
        float dist = d.magnitude;
        FaceYaw(Hl.YawOf(d));
        if (dist < 96f)
        {
            if (m_route != null || m_model == null || m_model.sequence != IdleAnim) { m_route = null; PlayAnim(IdleAnim, true); }
            return;
        }
        if (m_route == null || Now >= m_nextThink)
        {
            m_nextThink = Now + 1f;
            bool run = dist > 300f;
            Action back = () => { mode = Mode.Follow; };
            MoveTo(there - d.normalized * 64f, run, back, Mode.Follow);
        }
        FollowRoute(dt);
    }

    // ── Senses ───────────────────────────────────────────────────────────────
    Vector3 Eye => e.HlPosition + new Vector3(0f, 0f, Info.eye);

    bool InView(Vector3 target, float d)
    {
        if (d < 192f || Info.stationary || m_flyer) return true;
        Vector3 to = target - e.HlPosition;
        to.z = 0f;
        if (to.sqrMagnitude < 1f) return true;
        return Vector3.Dot(Hl.Forward(new Vector3(0f, m_yaw, 0f)), to.normalized) > -0.3f;
    }

    bool CanFight => Info.Fights && !m_prisoner && !m_waitForScript && !m_poseDead && (!IsTurret || m_turretOn);

    // What it can see now: the player, and (a guard) hostile monsters.
    void Sense()
    {
        var w = World;
        if (w == null || mode == Mode.Scripted || m_poseDead) return;
        BspPlayer p = w.player;
        if (p != null && p.Alive && p.Entity != null)
        {
            Vector3 eye = Eye, target = BspCombat.Centre(p.Entity);
            float d = (target - eye).magnitude;
            bool sees = d <= Info.sight && InView(target, d) && BspCombat.Visible(eye, target, e);
            if (sees)
            {
                Condition(10);
                if (mode != Mode.Combat) Condition(11);
                if (m_enemy == p.Entity) { m_enemySeen = Now; m_enemyLast = target; }
                if (m_waitTillSeen && p.CanSee(eye)) m_waitTillSeen = false;
            }
            bool hates = (Info.relation == BspRelation.Hostile || m_angry) && !p.NoTarget;
            if (CanFight && hates && sees && !m_waitTillSeen && (m_enemy == null || m_enemy == p.Entity)) SetEnemy(p.Entity, target);
        }
        if (m_enemy != null && (p == null || m_enemy != p.Entity))
        {
            // Fighting a monster: keep it in view.
            Vector3 c = BspCombat.Centre(m_enemy);
            if (BspCombat.Visible(Eye, c, e, m_enemy)) { m_enemySeen = Now; m_enemyLast = c; }
        }
        else if (m_enemy == null && CanFight && Info.relation == BspRelation.Ally && !m_angry)
        {
            BspEntity foe = NearestFoe();
            if (foe != null) SetEnemy(foe, BspCombat.Centre(foe));
        }
    }

    BspEntity NearestFoe()
    {
        BspEntity best = null;
        float bd = Info.sight;
        Vector3 eye = Eye;
        foreach (BspEntity o in World.Shootables)
        {
            var n = o.behaviour as BspNpc;
            if (n == null || n == this || !n.Alive || !n.Present || n.m_prisoner || n.Info.invulnerable || n.Info.relation != BspRelation.Hostile) continue;
            Vector3 c = BspCombat.Centre(o);
            float d = (c - eye).magnitude;
            if (d >= bd || !BspCombat.Visible(eye, c, e, o)) continue;
            bd = d;
            best = o;
        }
        return best;
    }

    /// <summary>A sound of fighting at |hl| (a gun, an explosion): hostile
    /// monsters come to see.</summary>
    public void Hear(Vector3 hl, BspEntity source)
    {
        if (m_dead || !Present || mode == Mode.Scripted || m_poseDead) return;
        var p = World != null ? World.player : null;
        bool fromPlayer = p != null && source == p.Entity;
        Condition(fromPlayer ? 8 : 9);
        if (!CanFight || mode == Mode.Combat || Info.stationary || m_waitTillSeen || (p != null && p.NoTarget)) return;
        bool hates = Info.relation == BspRelation.Hostile || m_angry;
        if (!hates || !fromPlayer) return;
        m_nextSense = 0f;
        if (mode == Mode.Idle || mode == Mode.WalkPath) MoveTo(hl, true, Idle, Mode.MoveTo);
    }

    void Condition(int c)
    {
        if (m_triggerCondition != c || string.IsNullOrEmpty(m_triggerTarget) || World == null) return;
        m_triggerCondition = 0;
        var p = World.player;
        World.FireTargets(m_triggerTarget, p != null ? p.Entity : e, e);
    }

    // ── Combat ───────────────────────────────────────────────────────────────
    // |seen|: it can see them now. Hurt from out of sight, it knows who did it
    // and goes looking, but does not attack what it cannot see.
    void SetEnemy(BspEntity x, Vector3 at, bool seen = true)
    {
        if (seen || x != m_enemy) m_enemySeen = seen ? Now : Now - 1f;
        m_enemyLast = at;
        if (x == m_enemy && mode == Mode.Combat) return;
        m_enemy = x;
        if (mode != Mode.Combat)
        {
            m_wasFollowing = mode == Mode.Follow;
            mode = Mode.Combat;
            m_route = null;
            m_nextRoute = 0f;
            // A beat before the first blow.
            m_nextAttack = Mathf.Max(m_nextAttack, Now + Elintria.Random.Range(0.2f, 0.6f));
        }
        Alert();
        var p = World != null ? World.player : null;
        if (p != null && x == p.Entity) Condition(1);
    }

    void Alert()
    {
        if (m_alerted) return;
        m_alerted = true;
        if (IsTurret) { Deploy(); return; }
        if (m_gag) return;
        if (Info.sentences == "HG" && Speak("!HG_ALERT")) return;
        if (!string.IsNullOrEmpty(Info.alertSound)) BspCombat.Sound(Info.alertSound, Eye);
    }

    void Deploy()
    {
        if (m_deployed) return;
        m_retireAt = -1f;
        m_deployed = true;
        BspCombat.Sound("turret/tu_deploy.wav", Eye);
        m_busyUntil = Now + (PlayAnim("deploy", false, 0f, true) ? AnimLength(0.5f) : 0.5f);
    }

    bool Gone(BspEntity x)
    {
        if (x == null || x.killed) return true;
        var p = World != null ? World.player : null;
        if (p != null && x == p.Entity) return !p.Alive;
        var n = x.behaviour as BspNpc;
        return n != null && (!n.Alive || !n.Present);
    }

    static float RadiusOf(BspEntity x)
    {
        var n = x != null ? x.behaviour as BspNpc : null;
        return n != null ? n.Info.Radius : 16f;
    }

    /// <summary>How far apart the two bodies are (edge to edge, roughly).</summary>
    float Gap(BspEntity x) =>
        (BspCombat.Centre(x) - BspCombat.Centre(e)).magnitude - Info.Radius - RadiusOf(x);

    void CombatThink(float dt)
    {
        if (m_enemy == null || Gone(m_enemy)) { EndCombat(m_enemy != null); return; }
        if (Now < m_busyUntil)
        {
            if (m_attackKind != 0 && Now >= m_attackAt) Strike();
            if (m_attackKind != 0 && !m_leaping) FaceYaw(Hl.YawOf(BspCombat.Centre(m_enemy) - e.HlPosition));
            return;
        }
        if (m_attackKind != 0)
        {
            m_attackKind = 0;
            PlayAnim(CombatIdle, true, 0.15f, true);
        }
        Vector3 here = e.HlPosition, eye = Eye, there = BspCombat.Centre(m_enemy);
        bool visible = Now - m_enemySeen < 0.7f;
        if (!visible && Now - m_enemySeen > 12f) { EndCombat(false); return; }
        float dist = (there - eye).magnitude;
        float gap = Gap(m_enemy);
        if (visible) FaceYaw(Hl.YawOf(there - here));
        bool facing = Info.stationary || m_flyer || Mathf.Abs(Hl.AngleDelta(m_yaw, Hl.YawOf(there - here))) < (Info.leaps ? 30f : 50f);
        if (visible && facing && Now >= m_nextAttack)
        {
            if (Info.HasMelee && gap <= Info.meleeRange) { StartAttack(1); return; }
            if (Info.HasRanged && dist <= Info.rangeMax && dist >= Info.rangeMin) { StartAttack(2); return; }
        }
        if (Info.stationary)
        {
            if (IsTurret && !visible && m_retireAt < 0f) m_retireAt = Now + 4f;
            if (visible) m_retireAt = -1f;
            return;
        }
        // Close in: to arm's reach, or near enough for the gun.
        bool near = visible && ((Info.HasMelee && gap <= Info.meleeRange * 0.8f) ||
                                (Info.HasRanged && dist <= Info.rangeMax * 0.75f && dist >= Info.rangeMin));
        if (near)
        {
            if (m_route != null) { m_route = null; PlayAnim(CombatIdle, true); }
            return;
        }
        if (m_route == null || Now >= m_nextRoute)
        {
            m_nextRoute = Now + 0.7f;
            MoveTo(visible ? there : m_enemyLast, true, () => { m_route = null; PlayAnim(CombatIdle, true); }, Mode.Combat);
        }
        FollowRoute(dt);
    }

    void StartAttack(int kind)
    {
        m_route = null;
        m_attackKind = kind;
        string anim = PickAny(kind == 1 ? Info.meleeAnims : Info.rangeAnims);
        float len = 0.6f;
        if (anim != null && PlayAnim(anim, false, 0.1f, true)) len = AnimLength(0.6f);
        m_attackAt = Now + len * (kind == 1 ? Info.meleeHitAt : Info.rangeHitAt);
        m_busyUntil = Now + len;
        m_burstLeft = kind == 2 ? Math.Max(1, Info.burst) : 1;
        if (kind == 2 && m_burstLeft > 1) m_busyUntil = Mathf.Max(m_busyUntil, m_attackAt + Info.burstGap * m_burstLeft);
        if (kind == 1 && !string.IsNullOrEmpty(Info.meleeSound)) BspCombat.Sound(Info.meleeSound, Eye);
        if (kind == 1 && Info.leaps) StartLeap();
        m_nextAttack = m_busyUntil + (kind == 1 ? Elintria.Random.Range(0.1f, 0.4f) : Info.rangeRate * Elintria.Random.Range(0.8f, 1.2f));
    }

    // The blow lands (or the shot goes off) at its moment in the animation.
    void Strike()
    {
        if (m_enemy == null || Gone(m_enemy)) { m_attackAt = float.MaxValue; return; }
        Vector3 eye = Eye, there = BspCombat.Centre(m_enemy);
        Vector3 dir = there - eye;
        float dist = dir.magnitude;
        dir = dist > 0.01f ? dir / dist : Hl.Forward(new Vector3(0f, m_yaw, 0f));
        if (m_attackKind == 1)
        {
            m_attackAt = float.MaxValue;
            if (Info.leaps) return;                 // a leap bites when it lands on them
            if (Gap(m_enemy) <= Info.meleeRange + 12f)
            {
                BspCombat.Damage(m_enemy, Info.meleeDamage, e, dir, Info.meleeKind);
                BspCombat.Sound(Info.meleeHitSound, there);
            }
            else BspCombat.Sound(Info.meleeMissSound, eye);
            return;
        }
        BspCombat.Sound(Info.rangeSound, eye, 0.9f);
        BspCombat.Noise(eye, 1024f, e);
        if (Info.blast) Blast();
        else if (!string.IsNullOrEmpty(Info.projectile)) BspProjectiles.MonsterShot(Info.projectile, eye + dir * 16f, dir, e, Info.rangeDamage, m_enemy);
        else
        {
            Vector3 src = eye + dir * 12f;
            bool beam = Info.beam.a > 0f;
            if (!beam && Info.rangeKind == BspDamage.Bullet) BspCombat.Flash(src, dir, 6f);
            BspTrace t = BspCombat.FireBullets(src, dir, Info.pellets, Info.rangeSpread, Info.rangeMax * 1.5f, Info.rangeDamage, e, Info.rangeKind, !beam);
            if (beam)
            {
                bool zap = Info.rangeKind == BspDamage.Shock;
                BspCombat.Beam(src, t.endPos, Info.beam, zap ? 3f : 6f, zap ? 0.25f : 0.12f, zap ? 14f : 4f);
            }
        }
        if (--m_burstLeft > 0) m_attackAt = Now + Info.burstGap;
        else m_attackAt = float.MaxValue;
    }

    // A houndeye's sonic blast: everything around it, through nothing.
    void Blast()
    {
        Vector3 c = e.HlPosition + new Vector3(0f, 0f, 16f);
        BspCombat.RadiusDamage(c, Info.rangeDamage, Info.rangeMax, e, BspDamage.Sonic, m_cls);
        const int n = 16;
        for (int ring = 1; ring <= 2; ++ring)
        {
            float r = Info.rangeMax * 0.5f * ring;
            for (int i = 0; i < n; ++i)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                BspCombat.Beam(c + new Vector3(Mathf.Cos(a0) * r, Mathf.Sin(a0) * r, 0f), c + new Vector3(Mathf.Cos(a1) * r, Mathf.Sin(a1) * r, 0f),
                               Info.beam, 3f, 0.25f);
            }
        }
    }

    void EndCombat(bool enemyDied)
    {
        m_enemy = null;
        m_attackKind = 0;
        m_route = null;
        m_alerted = false;
        if (enemyDied && IsBarney && !m_angry) Speak("!BA_KILL");
        if (IsTurret)
        {
            mode = Mode.Idle;
            m_retireAt = Now + 2f;
            return;
        }
        if (m_wasFollowing && !m_angry)
        {
            m_wasFollowing = false;
            mode = Mode.Follow;
            m_nextThink = 0f;
        }
        else Idle();
    }

    // ── Headcrab leaps ───────────────────────────────────────────────────────
    void StartLeap()
    {
        if (m_enemy == null) return;
        Vector3 from = e.HlPosition, to = BspCombat.Centre(m_enemy) - new Vector3(0f, 0f, Info.maxs.z * 0.5f);
        Vector3 flat = to - from;
        flat.z = 0f;
        float d = flat.magnitude;
        m_leapFrom = from;
        m_leapTo = to + (d > 1f ? flat / d * 24f : Vector3.zero);
        m_leapStart = Now;
        m_leapTime = Mathf.Clamp(d / 450f, 0.25f, 0.7f);
        m_leaping = true;
        m_leapBit = false;
        m_busyUntil = Mathf.Max(m_busyUntil, Now + m_leapTime + 0.3f);
    }

    void LeapThink()
    {
        float t = (Now - m_leapStart) / Mathf.Max(0.01f, m_leapTime);
        if (t >= 1f) { m_leaping = false; Land(); return; }
        Vector3 cur = e.HlPosition;
        Vector3 next = Vector3.Lerp(m_leapFrom, m_leapTo, t) + new Vector3(0f, 0f, Mathf.Sin(t * Mathf.PI) * 40f);
        Vector3 up = new Vector3(0f, 0f, 4f);
        BspTrace tr = World.Trace(cur + up, next + up, 0, e);
        if (tr.fraction < 1f) { next = cur + (next - cur) * Mathf.Max(0f, tr.fraction - 0.05f); m_leaping = false; }
        e.transform.position = Hl.ToScene(next);
        if (!m_leapBit && m_enemy != null && !Gone(m_enemy))
        {
            Vector3 mn, mx;
            if (BspCombat.BoxOf(m_enemy, out mn, out mx))
            {
                Vector3 c = next + (Info.mins + Info.maxs) * 0.5f;
                float r = Info.Radius + 4f;
                if (c.x > mn.x - r && c.x < mx.x + r && c.y > mn.y - r && c.y < mx.y + r && c.z > mn.z - r && c.z < mx.z + r)
                {
                    m_leapBit = true;
                    BspCombat.Damage(m_enemy, Info.meleeDamage, e, (m_leapTo - m_leapFrom).normalized, BspDamage.Slash);
                    BspCombat.Sound(Info.meleeHitSound, c);
                }
            }
        }
        if (!m_leaping) Land();
    }

    // Down from a leap: it falls onto whatever is below.
    void Land()
    {
        m_grounded = false;
        m_fall = 0f;
        if (mode == Mode.Combat) PlayAnim(CombatIdle, true, 0.1f, true);
    }

    // ── Being hurt ───────────────────────────────────────────────────────────
    public override bool TakeDamage(float amount, BspEntity attacker, Vector3 dir, BspDamage kind)
    {
        if (m_dead || m_poseDead || !Present) return false;
        if (Info.invulnerable) return true;
        if (Info.bulletProof && (kind == BspDamage.Bullet || kind == BspDamage.Club || kind == BspDamage.Slash))
        {
            // A gargantua shrugs off bullets: only blasts and energy hurt it.
            BspCombat.Sound("weapons/ric*5", Eye, 0.5f);
            React(attacker);
            return true;
        }
        if (IsTurret && !m_deployed) amount *= 0.1f;          // closed up, it is armoured
        float before = Health;
        Health -= amount;
        Condition(2);
        if (Health <= 0f) { Die(attacker, kind, amount, dir, before - amount); return true; }
        if (!m_halfHealth && Health < MaxHealth * 0.5f) { m_halfHealth = true; Condition(3); }
        Pain(amount);
        React(attacker);
        return true;
    }

    void Pain(float amount)
    {
        if (Now < m_nextPain) return;
        m_nextPain = Now + Elintria.Random.Range(0.6f, 1.2f);
        BspCombat.Sound(Info.painSound, Eye);
        if (mode == Mode.Scripted || m_attackKind != 0 || m_leaping || amount < 5f || Elintria.Random.value > 0.6f) return;
        string f = Pick("flinch", "smflinch", "flinch1", "flinchsmall", "flinch_small", "smallflinch", "flinchs", "small_flinch", "flinch2", "Flinchlight", "flinch_sm");
        if (f != null && PlayAnim(f, false, 0.05f, true))
        {
            m_busyUntil = Now + AnimLength(0.4f);
            m_flinching = true;
        }
    }

    // Who hurt it: a hostile monster fights back, a scientist screams, a
    // guard warns the player once and then turns on them.
    void React(BspEntity attacker)
    {
        if (attacker == null || attacker == e || m_dead) return;
        var p = World != null ? World.player : null;
        bool byPlayer = p != null && attacker == p.Entity;
        if (mode == Mode.Scripted)
        {
            if (m_script != null && m_script.NoInterruptions) return;
            if (m_script != null) { var s = m_script; m_script = null; s.Release(false); }
            mode = Mode.Idle;
        }
        m_waitForScript = false;
        m_waitTillSeen = false;
        if (IsTalker && byPlayer)
        {
            if (IsBarney)
            {
                if (m_suspicious)
                {
                    m_angry = true;
                    m_wasFollowing = false;
                    Speak("!BA_MAD", true);
                    if (mode == Mode.Follow) mode = Mode.Idle;
                    SetEnemy(attacker, BspCombat.Centre(attacker), CanSee(attacker));
                }
                else
                {
                    m_suspicious = true;
                    Speak("!BA_SHOT", true);
                }
                return;
            }
            Speak("!SC_SCREAM", true);
            if (mode == Mode.Follow) Follow(false);
            return;
        }
        if (!CanFight) return;
        if (Info.relation == BspRelation.Ally && !m_angry)
        {
            // A guard shot by a monster shoots back.
            if (!byPlayer && (m_enemy == null || Gone(m_enemy))) SetEnemy(attacker, BspCombat.Centre(attacker), CanSee(attacker));
            return;
        }
        if (Info.relation == BspRelation.Hostile || m_angry)
            if (m_enemy == null || Gone(m_enemy) || Now - m_enemySeen > 2f) SetEnemy(attacker, BspCombat.Centre(attacker), CanSee(attacker));
    }

    bool CanSee(BspEntity x) => BspCombat.Visible(Eye, BspCombat.Centre(x), e, x);

    void Die(BspEntity attacker, BspDamage kind, float amount, Vector3 dir, float healthLeft)
    {
        if (m_dead) return;
        m_dead = true;
        Health = 0f;
        mode = Mode.Dead;
        m_route = null;
        if (m_leaping) m_grounded = false;
        m_leaping = false;
        m_attackKind = 0;
        m_enemy = null;
        var p = World != null ? World.player : null;
        if (m_holding && p != null && p.GrabbedBy == e) p.Release();
        m_holding = false;
        if (m_script != null) { var s = m_script; m_script = null; s.Release(false); }
        Vector3 eye = Eye;
        BspCombat.Sound(Info.dieSound, eye);
        // Blown apart by a blast that leaves it well below nothing.
        bool gib = !Info.mechanical && (kind == BspDamage.Blast || kind == BspDamage.Crush) && healthLeft < -30f && !IsRoach;
        if (gib)
        {
            BspEffects.Debris(e, 3);
            BspEffects.Blood(eye, new Vector3(0f, 0f, 1f), Info.yellowBlood, 24);
            BspCombat.Sound("common/bodysplat.wav", eye);
            SetVisible(false);
        }
        else
        {
            string anim = DeathAnim(dir);
            if (anim != null) PlayAnim(anim, false, 0.1f, true);
            if (Info.mechanical)
            {
                BspEffects.Impact(eye, new Vector3(0f, 0f, 1f));
                BspEffects.Impact(eye, new Vector3(0f, 0f, -1f));
            }
        }
        Condition(4);
        if (!string.IsNullOrEmpty(Info.drop) && !gib) BspDrops.Drop(e.HlPosition + new Vector3(0f, 0f, 8f), Info.drop);
        if (e.HasFlag(512) && !gib) m_fadeAt = Now + 6f;          // "Fade Corpse"
        Debug.Log("[BSP] " + e + " died" + (attacker != null ? " (" + attacker + ")" : "") + ".");
        HostCommands.Reply("bsp.died " + e.entityIndex + " " + (attacker != null ? attacker.entityIndex : -2));
    }

    string DeathAnim(Vector3 dir)
    {
        // Hit from behind it falls forward, from the front backward.
        Vector3 f = Hl.Forward(new Vector3(0f, m_yaw, 0f));
        Vector3 flat = new Vector3(dir.x, dir.y, 0f);
        bool fromBehind = flat.sqrMagnitude > 0.01f && Vector3.Dot(flat.normalized, f) > 0.3f;
        string pick = fromBehind ? Pick("dieforward", "die_forwards", "dieforward1")
                                 : Pick("diebackward", "die_backwards", "diebackwards", "dieback1", "dieback", "die_backwards1");
        if (pick != null) return pick;
        pick = Pick("diesimple", "die_simple", "die", "die1", "death", "die_crumple", "dieheadshot", "headshot");
        if (pick != null || m_model == null) return pick;
        foreach (string s in m_model.Sequences)
            if (s.StartsWith("die", StringComparison.OrdinalIgnoreCase)) return s;
        return null;
    }

    // ── Talking ──────────────────────────────────────────────────────────────
    string Group(string suffix) => string.IsNullOrEmpty(Info.sentences) ? null : "!" + Info.sentences + suffix;

    string Sentence(string key, string suffix)
    {
        string s = e.Get(key);
        if (!string.IsNullOrEmpty(s)) return s[0] == '!' ? s : "!" + s;
        return Group(suffix);
    }

    /// <summary>Says a sentence (or one of a group), unless someone is already
    /// talking; |force| talks over them.</summary>
    bool Speak(string sentence, bool force = false)
    {
        if (string.IsNullOrEmpty(sentence) || sentence.Length < 2) return false;
        if (!force && Now < s_talkUntil) return false;
        if (BspSentence.Find(sentence) == null) return false;
        float len = BspSentencePlayer.PlayAt(sentence, e.transform.position, 1f, e.gameObject);
        s_talkUntil = Now + Mathf.Max(1.5f, len);
        return true;
    }

    void TalkThink()
    {
        if (m_gag || mode == Mode.Scripted || mode == Mode.Combat || m_angry) return;
        var p = World != null ? World.player : null;
        if (p == null || !p.Alive) return;
        Vector3 to = p.HlOrigin - e.HlPosition;
        float d = to.magnitude;
        if (Now < m_lookUntil && mode == Mode.Idle) FaceYaw(Hl.YawOf(to));
        // Hello, the first time the player comes close.
        if (!m_greeted && d < 192f && Now >= s_talkUntil && BspCombat.Visible(Eye, p.EyePosition, e))
        {
            m_greeted = true;
            if (Speak(PreDisaster ? Group("_PHELLO") : null) || Speak(Group("_HELLO"))) m_lookUntil = Now + 2.5f;
        }
        // A following scientist patches up a badly hurt player.
        if (IsScientist && mode == Mode.Follow && p.Health < 50f && Now >= m_nextHeal && d < 96f)
        {
            m_nextHeal = Now + 60f;
            Speak("!SC_HEAL", true);
            if (PlayAnim("give_shot", false, 0.1f, true)) { m_busyUntil = Now + AnimLength(1f); m_flinching = true; m_route = null; }
            m_healAt = Now + 1f;
        }
        if (m_healAt > 0f && Now >= m_healAt)
        {
            m_healAt = -1f;
            p.Heal(25f);
            BspCombat.Sound("items/medshot4.wav", p.HlOrigin);
        }
    }

    // ── Triggers it walks into ───────────────────────────────────────────────
    void TouchTriggers()
    {
        Vector3 mn, mx;
        if (World == null || !HitBox(out mn, out mx)) return;
        mn -= new Vector3(1f, 1f, 1f);
        mx += new Vector3(1f, 1f, 1f);
        foreach (BspEntity t in World.Touchables)
        {
            BspBehaviour b = t.behaviour;
            if (t == e || t.killed || b == null || !t.IsBrush || !b.Touchable || !b.MonstersTouch) continue;
            if (b.Overlaps(mn, mx)) b.Touch(e);
            if (m_dead) return;
        }
        // A cockroach underfoot.
        var p = World.player;
        Vector3 pm, px;
        if (IsRoach && p != null && p.HitBox(out pm, out px) &&
            mn.x < px.x && mx.x > pm.x && mn.y < px.y && mx.y > pm.y && mn.z < px.z + 2f && mx.z > pm.z - 2f)
        {
            BspCombat.Sound("roach/rch_smash.wav", e.HlPosition);
            Die(p.Entity, BspDamage.Crush, 10f, Vector3.zero, -10f);
        }
    }

    // ── Barnacles ────────────────────────────────────────────────────────────
    // Hangs from the ceiling with its tongue to the floor; whatever walks into
    // the tongue is pulled up to its mouth and chewed until it dies or the
    // barnacle does.
    void BarnacleThink()
    {
        var w = World;
        if (w == null) return;
        var p = w.player;
        Vector3 mouth = e.HlPosition + new Vector3(0f, 0f, -16f);
        if (m_tongue < 0f)
        {
            BspTrace t = w.Trace(mouth, mouth - new Vector3(0f, 0f, 1024f), 0, e);
            m_tongue = Mathf.Max(16f, (mouth.z - t.endPos.z) - 8f);
        }
        Vector3 tip = mouth - new Vector3(0f, 0f, m_tongue);
        if (m_holding && p != null) tip = p.HlOrigin + new Vector3(0f, 0f, 36f);
        BspCombat.Beam(mouth, tip, new Color(0.5f, 0.2f, 0.22f, 0.9f), 2f, 0f);
        if (p == null || !p.Alive) { m_holding = false; return; }
        if (m_holding)
        {
            if (p.GrabbedBy != e) { m_holding = false; PlayAnim(IdleAnim, true, 0.2f, true); return; }
            if (p.AtMouth && Now >= m_nextChew)
            {
                m_nextChew = Now + 1f;
                PlayAnim("chewcycle", true);
                BspCombat.Sound("barnacle/bcl_chew*3", mouth);
                BspCombat.Damage(p.Entity, 10f, e, new Vector3(0f, 0f, 1f), BspDamage.Slash);
            }
            return;
        }
        Vector3 mn, mx;
        if (p.Noclip || p.NoTarget || !p.HitBox(out mn, out mx)) return;
        bool under = mouth.x >= mn.x - 2f && mouth.x <= mx.x + 2f && mouth.y >= mn.y - 2f && mouth.y <= mx.y + 2f;
        if (!under || mx.z < tip.z || mn.z > mouth.z) return;
        m_holding = true;
        m_nextChew = Now + 0.6f;
        PlayAnim("attack1", false, 0.1f, true);
        BspCombat.Sound("barnacle/bcl_alert2.wav", mouth);
        p.Grab(e, mouth);
        Condition(1);
    }

    // ── Scripts ──────────────────────────────────────────────────────────────
    internal bool Possess(BspScriptedSequence s)
    {
        if (m_dead || (m_script != null && m_script != s && m_script.NoInterruptions)) return false;
        if (m_script != null && m_script != s) m_script.Release(false);
        m_script = s;
        mode = Mode.Scripted;
        m_route = null;
        m_attackKind = 0;
        m_busyUntil = 0f;
        m_leaping = false;
        return true;
    }

    internal void Release(BspScriptedSequence s)
    {
        if (m_script != s) return;
        m_script = null;
        m_waitForScript = false;
        if (m_dead) return;
        Idle();
    }

    internal void ScriptMove(Vector3 hlTarget, bool run, Action arrived)
    {
        MoveTo(hlTarget, run, arrived, Mode.Scripted);
    }

    internal void ScriptStop() { m_route = null; }

    /// <summary>
    /// The editor's Interact on a monster: what the map has it do. It starts
    /// the scripted sequence that directs it; failing that it fires its
    /// TriggerTarget (as its TriggerCondition would); a scientist or guard
    /// follows or stops; a hostile monster wakes and comes for the player.
    /// </summary>
    public string Interact(BspEntity who)
    {
        if (m_dead || m_poseDead) return "it is dead: nothing to do";
        BspEntity seq = DirectingSequence();
        if (seq != null)
        {
            seq.Use(who, who, BspUseType.Toggle);
            return "started its sequence " + seq + " (" + (string.IsNullOrEmpty(seq.Get("m_iszPlay")) ? "idle" : seq.Get("m_iszPlay")) + ")";
        }
        if (!string.IsNullOrEmpty(m_triggerTarget) && World != null)
        {
            string target = m_triggerTarget;
            m_triggerCondition = 0;
            World.FireTargets(target, who, e);
            return "fired its TriggerTarget '" + target + "'";
        }
        var p = World != null ? World.player : null;
        if (IsTalker && !m_angry)
        {
            Use(p != null ? p.Entity : who, who, BspUseType.Toggle, 0f);
            return Following ? "follows the player" : "stops and waits";
        }
        if (Info.Fights && Info.relation == BspRelation.Hostile && p != null)
        {
            m_waitTillSeen = m_waitForScript = m_prisoner = false;
            if (IsTurret) m_turretOn = true;
            if (mode == Mode.Scripted && m_script != null) { var s = m_script; m_script = null; s.Release(false); }
            SetEnemy(p.Entity, BspCombat.Centre(p.Entity), CanSee(p.Entity));
            return "comes for the player";
        }
        return "has nothing to do";
    }

    /// <summary>The scripted_sequence (or aiscripted_sequence) that names this
    /// monster - the first in the map, as the editor's Interact lists it.</summary>
    public BspEntity DirectingSequence()
    {
        if (World == null || string.IsNullOrEmpty(e.targetName)) return null;
        BspEntity best = null;
        foreach (BspEntity s in World.All)
        {
            if (s.killed || !(s.behaviour is BspScriptedSequence)) continue;
            if (!string.Equals(s.Get("m_iszEntity"), e.targetName, StringComparison.OrdinalIgnoreCase)) continue;
            if (best == null || s.entityIndex < best.entityIndex) best = s;
        }
        return best;
    }

    public override void OnKilled()
    {
        if (m_script != null) m_script.Release(false);
        var p = World != null ? World.player : null;
        if (m_holding && p != null && p.GrabbedBy == e) p.Release();
    }

    /// <summary>One line for "bsp.npc.list" and tests.</summary>
    public string Describe()
    {
        var p = World != null ? World.player : null;
        float d = p != null ? (p.HlOrigin - e.HlPosition).magnitude : 0f;
        return "#" + e.entityIndex + " " + e + " " + mode + " health " + Mathf.CeilToInt(Health) + "/" + Mathf.CeilToInt(MaxHealth) +
               (m_enemy != null ? " enemy " + m_enemy : "") + (m_angry ? " angry" : "") + (Following ? " following" : "") +
               " dist " + Mathf.RoundToInt(d) + " at " + Mathf.RoundToInt(e.HlPosition.x) + " " + Mathf.RoundToInt(e.HlPosition.y) + " " +
               Mathf.RoundToInt(e.HlPosition.z) + (m_model != null ? " anim " + m_model.sequence : "");
    }
}

/// <summary>scripted_sequence / aiscripted_sequence: the map directing a monster.</summary>
public class BspScriptedSequence : BspBehaviour
{
    enum Stage { Waiting, Moving, Idling, Playing, Done }
    Stage m_stage = Stage.Waiting;
    BspNpc m_npc;
    BspEntity m_activator;
    bool m_triggered;
    float m_playUntil;

    public bool NoInterruptions => e.HasFlag(32);
    public BspNpc Monster => m_npc;

    public override void MapStarted()
    {
        // With an idle animation (or nothing to wait for), the monster is
        // taken at once and waits in it until the sequence is triggered.
        if (!string.IsNullOrEmpty(e.Get("m_iszIdle")) || string.IsNullOrEmpty(e.targetName))
            Begin(null, string.IsNullOrEmpty(e.targetName));
    }

    public override void Use(BspEntity activator, BspEntity caller, BspUseType type, float value)
    {
        m_activator = activator;
        if (m_stage == Stage.Done && !e.HasFlag(4)) return;          // not repeatable
        if (m_stage == Stage.Waiting || m_stage == Stage.Done) Begin(activator, true);
        else { m_triggered = true; if (m_stage == Stage.Idling) Play(); }
    }

    BspNpc FindMonster()
    {
        string name = e.Get("m_iszEntity");
        if (string.IsNullOrEmpty(name)) return null;
        BspNpc best = null;
        float bestD = float.MaxValue;
        float radius = e.GetFloat("m_flRadius", 512f);
        foreach (BspEntity m in World.All)
        {
            if (m.killed) continue;
            var npc = m.behaviour as BspNpc;
            if (npc == null || !npc.Alive) continue;
            bool byName = string.Equals(m.targetName, name, StringComparison.OrdinalIgnoreCase);
            bool byClass = string.Equals(m.className, name, StringComparison.OrdinalIgnoreCase);
            if (!byName && !byClass) continue;
            float d = (m.HlPosition - e.origin).magnitude;
            if (byClass && d > radius) continue;
            if (d < bestD) { bestD = d; best = npc; }
        }
        return best;
    }

    void Begin(BspEntity activator, bool triggered)
    {
        m_npc = FindMonster();
        if (m_npc == null)
        {
            if (triggered) Debug.LogWarning("[BSP] " + e + ": no monster '" + e.Get("m_iszEntity") + "' to direct.");
            return;
        }
        if (!m_npc.Possess(this)) return;
        m_triggered = triggered;
        // m_fMoveTo: 0 no, 1 walk, 2 run, 4 instant, 5 turn to face.
        int moveTo = e.GetInt("m_fMoveTo", 0);
        if (moveTo == 1 || moveTo == 2)
        {
            m_stage = Stage.Moving;
            m_npc.ScriptMove(e.origin, moveTo == 2, Arrived);
        }
        else
        {
            if (moveTo == 4) m_npc.e.transform.position = Hl.ToScene(e.origin);
            Arrived();
        }
    }

    void Arrived()
    {
        if (m_npc == null) return;
        int moveTo = e.GetInt("m_fMoveTo", 0);
        if (moveTo != 0) m_npc.FaceYaw(e.angles.y, moveTo == 4);
        string idle = e.Get("m_iszIdle");
        if (!m_triggered && !string.IsNullOrEmpty(idle))
        {
            m_stage = Stage.Idling;
            m_npc.PlayAnim(idle, true);
            return;
        }
        Play();
    }

    void Play()
    {
        string play = e.Get("m_iszPlay");
        if (string.IsNullOrEmpty(play)) { Finish(); return; }
        m_stage = Stage.Playing;
        if (!m_npc.PlayAnim(play, false, 0.1f))
        {
            Debug.LogWarning("[BSP] " + e + ": the monster has no sequence '" + play + "'.");
            Finish();
            return;
        }
        m_playUntil = Now + 30f;     // a guard; the clip's end ends it
    }

    public override void Update(float dt)
    {
        if (m_stage != Stage.Playing || m_npc == null) return;
        if (m_npc.Model == null || m_npc.Model.Finished || Now > m_playUntil) Finish();
    }

    void Finish()
    {
        m_stage = Stage.Done;
        BspNpc npc = m_npc;
        // The animation walked the monster somewhere; the game leaves it there.
        if (npc != null && npc.Model != null && !e.HasFlag(128))
        {
            float gs = npc.Model.GroundSpeed;
            if (gs > 0.01f)
            {
                float len = npc.Model.Model.length;
                Vector3 fwd = Hl.Forward(new Vector3(0, Hl.ModelYaw(npc.e.transform.rotation), 0));
                npc.e.transform.position += Hl.DirToScene(fwd) * gs * len;
            }
        }
        e.FireTargets(m_activator);
        if (npc != null)
        {
            if (e.HasFlag(8)) { /* leave corpse: stays on its last frame */ }
            else npc.Release(this);
        }
    }

    internal void Release(bool fire)
    {
        if (fire) e.FireTargets(m_activator);
        m_stage = Stage.Done;
        m_npc = null;
    }
}

/// <summary>scripted_sentence: a monster says a line.</summary>
public class BspScriptedSentence : BspBehaviour
{
    float m_nextAllowed;
    public override void Use(BspEntity activator, BspEntity caller, BspUseType type, float value)
    {
        if (Now < m_nextAllowed) return;
        string who = e.Get("entity");
        BspEntity speaker = null;
        float bestD = float.MaxValue;
        foreach (BspEntity m in World.All)
        {
            if (m.killed || !(m.behaviour is BspNpc)) continue;
            if (!string.Equals(m.targetName, who, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(m.className, who, StringComparison.OrdinalIgnoreCase)) continue;
            float d = (m.HlPosition - e.origin).magnitude;
            if (d < bestD) { bestD = d; speaker = m; }
        }
        string sentence = e.Get("sentence");
        Vector3 at = speaker != null ? speaker.transform.position : e.transform.position;
        float len = BspSentencePlayer.PlayAt(sentence, at, Mathf.Clamp01(e.GetFloat("volume", 10f) / 10f), speaker != null ? speaker.gameObject : null);
        float refire = e.GetFloat("refire", 3f);
        m_nextAllowed = Now + Math.Max(refire, len);
        float dur = e.GetFloat("duration", len);
        if (!string.IsNullOrEmpty(e.target)) World.ScheduleTargets(Math.Max(0f, dur), e.target, activator, e);
        if (!e.HasFlag(1)) { }      // "Fire Once" is flag 1
        else e.Kill();
    }
}

/// <summary>monstermaker: shows a copy of the monster it makes when triggered.</summary>
public class BspMonsterMaker : BspBehaviour
{
    int m_made;
    public override void Use(BspEntity activator, BspEntity caller, BspUseType type, float value)
    {
        int max = e.GetInt("monstercount", 1);
        if (max > 0 && m_made >= max) return;
        ++m_made;
        Debug.Log("[BSP] " + e + " makes a " + e.Get("monstertype") + " (" + m_made + ").");
        // Spawned monsters share the map's existing model objects when one of
        // that class waits hidden under this maker's name.
        string child = e.Get("netname");
        if (!string.IsNullOrEmpty(child))
            foreach (BspEntity m in BspEntity.FindAll(child))
                if (m.gameObject != null && !m.gameObject.activeSelf) { m.gameObject.SetActive(true); break; }
        e.FireTargets(activator);
    }
}
