// ─────────────────────────────────────────────────────────────────────────────
//  BspWorld - a Half-Life map while it plays
//
//  One per imported map, on the scene's root. It is the map's
//  "function execution master": every entity registers here by targetname,
//  every trigger fires through here (now, or after a delay - multi_manager,
//  trigger_relay, "delay" keys), masters and global states are kept here, and
//  so is the map's collision (its own clip hulls) and AI node graph.
//
//  With showActivity on it draws each firing as a line from what fired to
//  what it fired, fading over two seconds - the runtime activity gizmo.
//
//  A level change (trigger_changelevel) loads the next map's scene and puts
//  the player at the same place relative to the shared info_landmark.
// ─────────────────────────────────────────────────────────────────────────────
using System;
using System.Collections.Generic;
using System.Globalization;
using Elintria;

public class BspWorld : ElintriaScript
{
    public string mapName = "";
    public string bspPath = "";
    public string contentRoot = "Assets/BSPContent";
    public float unitScale = 0.0254f;
    public string skyName = "";
    public string graphPath = "";
    public bool showActivity = true;
    public int bspVersion = 30;
    public List<string> worldKeys = new List<string>();

    public static BspWorld Instance { get; private set; }

    /// <summary>The map's collision; null until loaded (or when the .bsp is gone).</summary>
    public BspCollision collision { get; private set; }
    public BspPlayer player { get; internal set; }
    public BspNodeGraph graph { get; private set; }

    /// <summary>Global states (env_global), kept across level changes.</summary>
    public static readonly Dictionary<string, int> globals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    readonly List<BspEntity> m_all = new List<BspEntity>();
    readonly Dictionary<string, List<BspEntity>> m_byName = new Dictionary<string, List<BspEntity>>(StringComparer.OrdinalIgnoreCase);

    struct Pending
    {
        public float due;
        public BspEntity source;      // FireTargets of this entity (delayed SUB_UseTargets)...
        public string targetName;     // ...or Use on everything named this
        public BspEntity activator, caller;
        public BspUseType type;
        public float value;
    }
    readonly List<Pending> m_pending = new List<Pending>();

    struct Activity { public Vector3 a, b; public float time; public Color color; }

    // Firing logged to the Console (as well as reported to the host) for a
    // while after the editor's Interact.
    float m_logUntil, m_logStart;
    readonly List<Activity> m_activity = new List<Activity>();
    public int firedCount { get; private set; }

    bool m_started;
    float m_startTime;

    // ── Registration ─────────────────────────────────────────────────────────
    internal void Register(BspEntity e)
    {
        if (m_all.Contains(e)) return;
        m_all.Add(e);
        if (string.IsNullOrEmpty(e.targetName)) return;
        List<BspEntity> l;
        if (!m_byName.TryGetValue(e.targetName, out l)) m_byName[e.targetName] = l = new List<BspEntity>();
        l.Add(e);
    }

    public IReadOnlyList<BspEntity> All => m_all;

    // What combat and touching look through, rather than every entity: kept
    // until an entity registers (all of them have once the map has started).
    // Rebuilt as new lists rather than in place: a monstermaker's monster
    // registering mid-frame must not upset a loop already walking the old ones.
    List<BspEntity> m_shootables = new List<BspEntity>(), m_touchables = new List<BspEntity>(), m_damageables = new List<BspEntity>();
    int m_listsFor = -1;

    void Lists()
    {
        if (m_listsFor == m_all.Count) return;
        m_listsFor = m_all.Count;
        var shootables = new List<BspEntity>();
        var touchables = new List<BspEntity>();
        var damageables = new List<BspEntity>();
        foreach (BspEntity e in m_all)
        {
            BspBehaviour b = e.behaviour;
            if (b == null) continue;
            if (b is BspNpc || b is BspTripmine) shootables.Add(e);
            if (e.IsBrush || b is BspItem) touchables.Add(e);
            if (e.IsBrush && (b is BspBreakable || b is BspButton || b is BspDoor)) damageables.Add(e);
        }
        m_shootables = shootables;
        m_touchables = touchables;
        m_damageables = damageables;
    }

    /// <summary>Monsters and mines: what has a box for shots.</summary>
    public IReadOnlyList<BspEntity> Shootables { get { Lists(); return m_shootables; } }
    /// <summary>Brush entities and items: what can be walked into.</summary>
    public IReadOnlyList<BspEntity> Touchables { get { Lists(); return m_touchables; } }
    /// <summary>Breakables, and buttons and doors that can be shot.</summary>
    public IReadOnlyList<BspEntity> Damageables { get { Lists(); return m_damageables; } }

    public BspEntity FindFirst(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        List<BspEntity> l;
        if (m_byName.TryGetValue(name, out l))
            foreach (var e in l) if (!e.killed) return e;
        return null;
    }

    public List<BspEntity> FindAll(string name)
    {
        var o = new List<BspEntity>();
        if (string.IsNullOrEmpty(name)) return o;
        List<BspEntity> l;
        if (m_byName.TryGetValue(name, out l)) foreach (var e in l) if (!e.killed) o.Add(e);
        return o;
    }

    public List<BspEntity> FindByClass(string cls)
    {
        var o = new List<BspEntity>();
        foreach (var e in m_all) if (!e.killed && string.Equals(e.className, cls, StringComparison.OrdinalIgnoreCase)) o.Add(e);
        return o;
    }

    /// <summary>Who targets |name| - the entities whose target is it.</summary>
    public List<BspEntity> FindTargeting(string name)
    {
        var o = new List<BspEntity>();
        foreach (var e in m_all) if (string.Equals(e.target, name, StringComparison.OrdinalIgnoreCase)) o.Add(e);
        return o;
    }

    // ── Firing ───────────────────────────────────────────────────────────────
    /// <summary>Uses every entity named |targetName| (FireTargets).</summary>
    public void FireTargets(string targetName, BspEntity activator, BspEntity caller, BspUseType type = BspUseType.Toggle, float value = 0f)
    {
        if (string.IsNullOrEmpty(targetName)) return;
        foreach (BspEntity e in FindAll(targetName))
            e.Use(activator, caller, type, value);
    }

    /// <summary>|source|'s FireTargets after |delay| seconds.</summary>
    public void Schedule(float delay, BspEntity source, BspEntity activator, BspUseType type, float value, bool sourceTargets)
    {
        m_pending.Add(new Pending { due = Time.time + delay, source = source, activator = activator, caller = source, type = type, value = value });
    }

    /// <summary>Uses everything named |targetName| after |delay| seconds.</summary>
    public void ScheduleTargets(float delay, string targetName, BspEntity activator, BspEntity caller, BspUseType type = BspUseType.Toggle, float value = 0f)
    {
        m_pending.Add(new Pending { due = Time.time + Math.Max(0f, delay), targetName = targetName, activator = activator, caller = caller, type = type, value = value });
    }

    /// <summary>Drops |caller|'s pending firings (a multi_manager restarted).</summary>
    public void CancelScheduled(BspEntity caller)
    {
        m_pending.RemoveAll(p => p.caller == caller && p.source == null);
    }

    // What was due as the frame began; what those firings schedule waits for
    // the next frame, as the game's thinks do - a map whose logic loops on
    // itself with no delay then runs a step a frame instead of hanging.
    void RunPending()
    {
        float now = Time.time;
        int count = m_pending.Count;
        var due = new List<Pending>();
        for (int i = 0; i < count; )
        {
            if (m_pending[i].due > now) { ++i; continue; }
            due.Add(m_pending[i]);
            m_pending.RemoveAt(i);
            --count;
        }
        foreach (Pending p in due)
        {
            if (p.source != null) p.source.FireTargetsNow(p.activator, p.type, p.value);
            else FireTargets(p.targetName, p.activator, p.caller, p.type, p.value);
        }
    }

    // ── Masters and globals ──────────────────────────────────────────────────
    public bool IsMasterOn(string master, BspEntity activator)
    {
        foreach (BspEntity m in FindAll(master))
        {
            var ms = m.behaviour as BspMultisource;
            if (ms != null) return ms.IsTriggered(activator);
            return m.isOn;
        }
        return true;     // a master that does not exist does not lock anything
    }

    /// <summary>0 off, 1 on, 2 dead; -1 when never set.</summary>
    public static int GlobalState(string name)
    {
        int v;
        return !string.IsNullOrEmpty(name) && globals.TryGetValue(name, out v) ? v : -1;
    }

    // ── Activity (the runtime gizmo) ─────────────────────────────────────────
    internal void NoteUse(BspEntity from, BspEntity to, BspUseType type)
    {
        ++firedCount;
        Report("bsp.fired", from, to, type.ToString());
        if (!showActivity || from == null || to == null || from.transform == null || to.transform == null) return;
        Color c = type == BspUseType.Off ? new Color(1f, 0.35f, 0.3f, 1f) : type == BspUseType.On ? new Color(0.4f, 1f, 0.45f, 1f)
                                                                         : new Color(1f, 0.85f, 0.25f, 1f);
        m_activity.Add(new Activity { a = from.transform.position, b = to.transform.position, time = Time.time, color = c });
        if (m_activity.Count > 256) m_activity.RemoveAt(0);
    }

    internal void NoteKill(BspEntity from, BspEntity to)
    {
        Report("bsp.killed", from, to, "Kill");
        if (!showActivity || from == null || to == null || from.transform == null || to.transform == null) return;
        m_activity.Add(new Activity { a = from.transform.position, b = to.transform.position, time = Time.time, color = new Color(1f, 0.2f, 0.2f, 1f) });
    }

    void DrawActivity()
    {
        float now = Time.time;
        m_activity.RemoveAll(a => now - a.time > 2f);
        foreach (Activity a in m_activity)
        {
            float age = (now - a.time) / 2f;
            Color c = a.color;
            c.a = 1f - age;
            Debug.DrawLine(a.a, a.b, c, 0f, false);
            // A pulse travelling along the line in the first half second.
            float t = Mathf.Clamp01((now - a.time) / 0.5f);
            Vector3 p = Vector3.Lerp(a.a, a.b, t);
            float r = 0.12f;
            Debug.DrawLine(p - Vector3.up * r, p + Vector3.up * r, c, 0f, false);
            Debug.DrawLine(p - Vector3.right * r, p + Vector3.right * r, c, 0f, false);
            Debug.DrawLine(p - Vector3.forward * r, p + Vector3.forward * r, c, 0f, false);
        }
    }

    // ── Reports to the host, and the Interact log ─────────────────────────────
    static int IndexOf(BspEntity e) => e == null ? -2 : e.entityIndex;

    static string Describe(BspEntity e)
    {
        if (e == null) return "?";
        return string.IsNullOrEmpty(e.targetName) ? e.className : e.className + " '" + e.targetName + "'";
    }

    // "bsp.fired <time> <from> <to> <type>": the editor's Inspector lists them
    // in order, and the Scene view shows them.
    void Report(string what, BspEntity from, BspEntity to, string type)
    {
        HostCommands.Reply(what + " " + Time.time.ToString("0.000", CultureInfo.InvariantCulture) + " " + IndexOf(from) + " " +
                           IndexOf(to) + " " + type);
        if (Time.time > m_logUntil) return;
        Debug.Log("[BSP] +" + (Time.time - m_logStart).ToString("0.00", CultureInfo.InvariantCulture) + "s  " + Describe(from) +
                  (what == "bsp.killed" ? "  removes  " : "  fires  ") + Describe(to) + (what == "bsp.killed" ? "" : "  (" + type + ")"));
    }

    /// <summary>The entity the map numbered |index| (its place in the entity lump).</summary>
    public BspEntity FindByIndex(int index)
    {
        foreach (BspEntity e in m_all) if (e.entityIndex == index && !string.Equals(e.className, "player", StringComparison.OrdinalIgnoreCase)) return e;
        return null;
    }

    /// <summary>Where a player starts: the first info_player_start, else the
    /// first deathmatch or co-op spawn, as the game picks one.</summary>
    public BspEntity SpawnPoint()
    {
        foreach (string cls in new[] { "info_player_start", "info_player_deathmatch", "info_player_coop" })
        {
            BspEntity best = null;
            foreach (BspEntity e in m_all)
                if (string.Equals(e.className, cls, StringComparison.OrdinalIgnoreCase) && (best == null || e.entityIndex < best.entityIndex)) best = e;
            if (best != null) return best;
        }
        return null;
    }

    /// <summary>
    /// Sets |e| off the way the player would - walks into a trigger, presses
    /// a button - or, for anything else (a relay, a multi_manager, a scripted
    /// sequence, a sound), uses it. What it fires follows in order, on its own
    /// delays, logged to the Console. The editor's Interact button.
    /// </summary>
    public string Interact(BspEntity e)
    {
        if (e == null) return "no such entity";
        if (e.killed) return Describe(e) + " has been removed (killtarget, or a trigger_once already fired)";
        BspEntity who = player != null ? player.Entity : null;
        m_logStart = Time.time;
        m_logUntil = Time.time + 60f;
        BspBehaviour b = e.behaviour;
        string how;
        if (b is BspNpc) how = ((BspNpc)b).Interact(who ?? e);
        else if (!e.MasterAllows(who)) how = "locked: its master '" + e.Get("master") + "' is off";
        else if (b != null && b.Touchable) { how = "touched by the player"; b.Touch(who ?? e); }
        else if (b != null && b.Usable) { how = "used by the player"; e.Use(who ?? e, who ?? e, BspUseType.Toggle); }
        else { how = "used"; e.Use(who ?? e, who ?? e, BspUseType.Toggle); }
        Debug.Log("[BSP] Interact: " + Describe(e) + " - " + how);
        HostCommands.Reply("bsp.interacted " + Time.time.ToString("0.000", CultureInfo.InvariantCulture) + " " + IndexOf(e) + " " + how);
        return how;
    }

    // ── Commands from the host (the Inspector's Interact, the AI bridge) ─────
    void RunCommands()
    {
        string cmd;
        for (int guard = 0; guard < 64 && (cmd = HostCommands.Take("bsp.")) != null; ++guard)
        {
            try { RunCommand(cmd); }
            catch (Exception ex) { Debug.LogWarning("[BSP] " + cmd + ": " + ex.Message); }
        }
    }

    static float F(string[] a, int i, float def) => i < a.Length ? Hl.ParseFloat(a[i], def) : def;

    void RunCommand(string cmd)
    {
        string[] a = cmd.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (a.Length == 0) return;
        BspPlayer p = player;
        switch (a[0])
        {
        case "bsp.interact":
        {
            BspEntity e = null;
            int idx;
            if (a.Length > 1 && int.TryParse(a[1], out idx)) e = FindByIndex(idx);
            else if (a.Length > 1) e = FindFirst(a[1]);
            Interact(e);
            break;
        }
        case "bsp.fire":
            if (a.Length > 1) { m_logStart = Time.time; m_logUntil = Time.time + 60f; FireTargets(a[1], p != null ? p.Entity : null, null); }
            break;
        case "bsp.player.move":       // forward side seconds
            if (p != null) p.Drive(new Vector2(F(a, 2, 0f), F(a, 1, 0f)), p.ScriptLook, F(a, 3, 1f));
            break;
        case "bsp.player.look":       // yaw/s pitch/s seconds
            if (p != null) p.Drive(p.ScriptMove, new Vector2(F(a, 1, 0f), F(a, 2, 0f)), F(a, 3, 1f));
            break;
        case "bsp.player.stop":
            if (p != null) p.Drive(Vector2.zero, Vector2.zero, 0f);
            break;
        case "bsp.player.jump":
            if (p != null) p.Jump();
            break;
        case "bsp.player.jumphold":   // on|off
            if (p != null) p.HoldJump(a.Length > 1 && a[1] != "0" && a[1] != "off");
            break;
        case "bsp.player.use":
            if (p != null) p.UseOnce();
            break;
        case "bsp.player.usehold":    // on|off
            if (p != null) p.HoldUse(a.Length > 1 && a[1] != "0" && a[1] != "off");
            break;
        case "bsp.player.push":       // vx vy vz, units a second added to the velocity
            if (p != null) p.HlVelocity += new Vector3(F(a, 1, 0f), F(a, 2, 0f), F(a, 3, 0f));
            break;
        case "bsp.player.set":        // field value
            if (p != null && a.Length > 2 && !p.SetOption(a[1], a[2])) Debug.LogWarning("[BSP] The player has no setting '" + a[1] + "'.");
            break;
        case "bsp.player.crouch":
            if (p != null) p.ScriptCrouch = a.Length > 1 && a[1] != "0" && a[1] != "off";
            break;
        case "bsp.player.view":
            if (p != null) p.SetThirdPerson(a.Length > 1 && a[1].StartsWith("third", StringComparison.OrdinalIgnoreCase));
            break;
        case "bsp.player.respawn":
            if (p != null) p.Respawn();
            break;
        case "bsp.player.teleport":   // x y z [yaw [pitch]], Half-Life units
            if (p != null) p.Teleport(new Vector3(F(a, 1, 0f), F(a, 2, 0f), F(a, 3, 0f)), F(a, 4, p.Yaw), F(a, 5, 0f), Vector3.zero);
            break;
        case "bsp.player.where":
            if (p == null) { HostCommands.Reply("bsp.player none"); break; }
            HostCommands.Reply("bsp.player " + p.Describe());
            Debug.Log("[BSP] Player: " + p.Describe());
            break;
        case "bsp.player.give":       // class [count] | all
        {
            if (p == null || a.Length < 2) break;
            if (a[1] == "all")
            {
                foreach (BspWeaponDef w in BspWeaponTable.All) p.Weapons.Give(w.id, false);
                foreach (BspWeaponDef w in BspWeaponTable.All) if (w.UsesAmmo) p.Weapons.GiveAmmo(w.ammo1, 999);
                p.Weapons.GiveAmmo("ARgrenades", 999);
                p.Weapons.SelectBest();
                break;
            }
            int n = Math.Max(1, (int)F(a, 2, 1f));
            bool any = false;
            for (int i = 0; i < n; ++i) any |= p.Pickup(a[1], null);
            if (!any) Debug.LogWarning("[BSP] The player did not take " + a[1] + " (unknown, or full).");
            break;
        }
        case "bsp.player.weapon":     // class | slot number | next | prev | last
            if (p == null || a.Length < 2) break;
            if (a[1] == "next") p.Weapons.Cycle(1);
            else if (a[1] == "prev") p.Weapons.Cycle(-1);
            else if (a[1] == "last") p.Weapons.SelectLast();
            else if (a[1].Length == 1 && char.IsDigit(a[1][0])) p.Weapons.SelectSlot(a[1][0] - '1');
            else if (!p.Weapons.Select(a[1])) Debug.LogWarning("[BSP] The player has no " + a[1] + ".");
            break;
        case "bsp.player.fire":       // [primary|secondary]: one click
            if (p != null) p.Fire(a.Length < 2 || !a[1].StartsWith("sec", StringComparison.OrdinalIgnoreCase));
            break;
        case "bsp.player.firehold":   // primary|secondary on|off
            if (p != null && a.Length > 2) p.HoldFire(!a[1].StartsWith("sec", StringComparison.OrdinalIgnoreCase), a[2] != "0" && a[2] != "off");
            break;
        case "bsp.player.reload":
            if (p != null) p.ReloadWeapon();
            break;
        case "bsp.player.goto":       // entity number or name: into a volume, or beside a thing
        {
            if (p == null || a.Length < 2) break;
            int idx;
            BspEntity e = int.TryParse(a[1], out idx) ? FindByIndex(idx) : FindFirst(a[1]);
            if (e == null) { Debug.LogWarning("[BSP] No entity " + a[1] + " to go to."); break; }
            Vector3 at = BspCombat.Centre(e);
            Vector3 mn, mx;
            if (e.IsBrush && e.behaviour != null && e.behaviour.Bounds(out mn, out mx))
                at = new Vector3(at.x, at.y, Mathf.Min(mx.z - 36f, mn.z + 37f));      // standing in it
            else at += new Vector3(0f, 0f, 36f);
            p.Teleport(at, p.Yaw, 0f, Vector3.zero);
            Debug.Log("[BSP] Player sent to " + e + " at " + Mathf.RoundToInt(at.x) + " " + Mathf.RoundToInt(at.y) + " " + Mathf.RoundToInt(at.z) + ".");
            break;
        }
        case "bsp.player.lookat":     // x y z | entity number or name
        {
            if (p == null || a.Length < 2) break;
            if (a.Length >= 4) { p.LookAt(new Vector3(F(a, 1, 0f), F(a, 2, 0f), F(a, 3, 0f))); break; }
            int idx;
            BspEntity e = int.TryParse(a[1], out idx) ? FindByIndex(idx) : FindFirst(a[1]);
            if (e != null) p.LookAt(BspCombat.Centre(e));
            else Debug.LogWarning("[BSP] No entity " + a[1] + " to look at.");
            break;
        }
        case "bsp.npc.list":          // [radius]: the monsters near the player
        {
            float radius = F(a, 1, 1e9f);
            int count = 0;
            foreach (BspEntity e in Shootables)
            {
                var npc = e.behaviour as BspNpc;
                if (npc == null || !npc.Present) continue;
                if (p != null && (e.HlPosition - p.HlOrigin).magnitude > radius) continue;
                Debug.Log("[BSP] NPC " + npc.Describe());
                HostCommands.Reply("bsp.npc " + npc.Describe());
                ++count;
            }
            Debug.Log("[BSP] " + count + " monster(s).");
            break;
        }
        case "bsp.npc.floor":         // the monsters not standing on the floor, and by how much
        {
            int count = 0, off = 0;
            foreach (BspEntity e in Shootables)
            {
                var npc = e.behaviour as BspNpc;
                if (npc == null || !npc.Present) continue;
                ++count;
                float gap = npc.FloorGap();
                if (float.IsNaN(gap) || Mathf.Abs(gap) <= 1.5f) continue;
                ++off;
                Debug.Log("[BSP] Floor: " + e + " #" + e.entityIndex + (float.IsInfinity(gap) ? " has no floor below" :
                          (gap > 0f ? " is " + gap.ToString("0.0", CultureInfo.InvariantCulture) + " above the floor"
                                    : " is " + (-gap).ToString("0.0", CultureInfo.InvariantCulture) + " in the floor")));
            }
            Debug.Log("[BSP] Floor: " + off + " of " + count + " monster(s) off the floor.");
            HostCommands.Reply("bsp.npc.floor " + off + " " + count);
            break;
        }
        case "bsp.npc.hurt":          // entity number or name, amount
        {
            int idx;
            BspEntity e = a.Length > 1 && int.TryParse(a[1], out idx) ? FindByIndex(idx) : a.Length > 1 ? FindFirst(a[1]) : null;
            if (e != null) BspCombat.Damage(e, F(a, 2, 10f), p != null ? p.Entity : null, new Vector3(1f, 0f, 0f), BspDamage.Generic);
            break;
        }
        case "bsp.probe":             // x y z: the floor below, and the longest straight run from it (hull 1)
        {
            if (collision == null) break;
            Vector3 o = new Vector3(F(a, 1, 0f), F(a, 2, 0f), F(a, 3, 0f));
            BspTrace down = Trace(o, o - new Vector3(0f, 0f, 4096f), 1);
            if (down.startSolid || down.allSolid || down.fraction >= 1f)
            {
                Debug.Log("[BSP] Probe: " + a[1] + " " + a[2] + " " + a[3] + " solid");
                break;
            }
            Vector3 floor = down.endPos + new Vector3(0f, 0f, 1f);
            float best = 0f, bestYaw = 0f;
            for (int i = 0; i < 24; ++i)
            {
                float yaw = i * 15f;
                // Clear at the feet and at the top of a jump.
                Vector3 dir = Hl.Forward(new Vector3(0f, yaw, 0f)) * 4096f;
                BspTrace t = Trace(floor, floor + dir, 1);
                Vector3 high = floor + new Vector3(0f, 0f, 48f);
                BspTrace th = Trace(high, high + dir, 1);
                float d = Mathf.Min(t.fraction, th.startSolid ? 0f : th.fraction) * 4096f;
                // ...and with level floor all the way (no ledge to run off).
                Vector3 unit = dir / 4096f;
                for (float s = 32f; s < d; s += 32f)
                {
                    Vector3 q = floor + unit * s;
                    BspTrace g = Trace(q, q - new Vector3(0f, 0f, 20f), 1);
                    if (g.fraction >= 1f || g.normal.z < 0.7f) { d = s - 32f; break; }
                }
                if (d > best) { best = d; bestYaw = yaw; }
            }
            Debug.Log("[BSP] Probe: " + floor.x.ToString("0", CultureInfo.InvariantCulture) + " " + floor.y.ToString("0", CultureInfo.InvariantCulture) +
                      " " + floor.z.ToString("0", CultureInfo.InvariantCulture) + " yaw " + bestYaw.ToString("0", CultureInfo.InvariantCulture) +
                      " free " + best.ToString("0", CultureInfo.InvariantCulture));
            break;
        }
        case "bsp.changelevel":       // map landmark
            if (a.Length > 1) ChangeLevel(a[1], a.Length > 2 ? a[2] : "");
            break;
        default:
            Debug.LogWarning("[BSP] Unknown command: " + cmd);
            break;
        }
    }

    // ── Collision ────────────────────────────────────────────────────────────
    /// <summary>Traces a box (hull 0 point, 1 standing, 2 large, 3 crouching)
    /// from |a| to |b| through the world and every solid brush entity.
    /// |ignore| is skipped (the entity doing the moving).</summary>
    public BspTrace Trace(Vector3 a, Vector3 b, int hull, BspEntity ignore = null, bool monsterClip = false)
    {
        var best = new BspTrace { fraction = 1f, endPos = b };
        if (collision == null) return best;
        best = collision.TraceModel(0, hull, a, b);
        Vector3 mins = Vector3.Min(a, b) + BspCollision.HullMins[hull], maxs = Vector3.Max(a, b) + BspCollision.HullMaxs[hull];
        foreach (BspEntity e in m_all)
        {
            if (e == ignore || e.killed || !e.IsBrush || e.behaviour == null || !e.behaviour.Solid) continue;
            if (!monsterClip && string.Equals(e.className, "func_monsterclip", StringComparison.OrdinalIgnoreCase)) continue;
            if (e.brushModel >= collision.models.Length) continue;
            if (!e.behaviour.Overlaps(mins, maxs)) continue;
            Vector3 la = e.ToModelSpace(a), lb = e.ToModelSpace(b);
            BspTrace t = collision.TraceModel(e.brushModel, hull, la, lb);
            if (t.allSolid || t.startSolid || t.fraction < best.fraction)
            {
                if (t.fraction >= best.fraction && !t.startSolid) continue;
                t.endPos = a + (b - a) * t.fraction;
                t.normal = e.FromModelDir(t.normal);
                t.entity = e;
                if (t.startSolid && !best.startSolid) best = t;
                else if (t.fraction < best.fraction) best = t;
            }
        }
        return best;
    }

    /// <summary>The func_ladder a hull at |origin| touches, or null: the
    /// game's PM_Ladder, the player's box against the ladder's brush.</summary>
    public BspEntity LadderAt(Vector3 origin, int hull)
    {
        if (collision == null) return null;
        Vector3 mins = origin + BspCollision.HullMins[hull], maxs = origin + BspCollision.HullMaxs[hull];
        foreach (BspEntity e in m_all)
        {
            if (e.killed || !e.IsBrush || !(e.behaviour is BspLadder)) continue;
            if (e.brushModel >= collision.models.Length || !e.behaviour.Overlaps(mins, maxs)) continue;
            if (collision.HullPointContents(e.brushModel, hull, e.ToModelSpace(origin)) != BspCollision.ContentsEmpty) return e;
        }
        return null;
    }

    /// <summary>The outward normal of the face of |ladder| a player at
    /// |origin| climbs: a point trace toward the ladder's middle, as the
    /// game's PM_LadderMove does. From inside the brush (or off a top or
    /// bottom face), the ladder's thin side that faces the player.</summary>
    public Vector3 LadderNormal(BspEntity ladder, Vector3 origin)
    {
        Vector3 a, b;
        if (!ladder.behaviour.Bounds(out a, out b)) return new Vector3(1f, 0f, 0f);
        Vector3 centre = (a + b) * 0.5f;
        BspTrace t = collision.TraceModel(ladder.brushModel, 0, ladder.ToModelSpace(origin), ladder.ToModelSpace(centre));
        if (!t.startSolid && !t.allSolid && t.fraction < 1f)
        {
            Vector3 n = ladder.FromModelDir(t.normal);
            if (Mathf.Abs(n.z) < 0.7f) return n;
        }
        Vector3 d = origin - centre, size = b - a;
        if (size.x <= size.y) return new Vector3(d.x < 0f ? -1f : 1f, 0f, 0f);
        return new Vector3(0f, d.y < 0f ? -1f : 1f, 0f);
    }

    /// <summary>The contents at a point: solid, water, ladder...</summary>
    public int PointContents(Vector3 p)
    {
        if (collision == null) return BspCollision.ContentsEmpty;
        int c = collision.HullPointContents(0, 0, p);
        if (c != BspCollision.ContentsEmpty) return c;
        foreach (BspEntity e in m_all)
        {
            if (e.killed || !e.IsBrush || e.behaviour == null) continue;
            int bc = e.behaviour.ContentsAt(p);
            if (bc != BspCollision.ContentsEmpty) return bc;
        }
        return c;
    }

    // ── Level changes ────────────────────────────────────────────────────────
    /// <summary>Loads |map|'s scene (imported by the BSP Loader) with the
    /// player placed relative to |landmark|, as the game's changelevel does.</summary>
    public bool ChangeLevel(string map, string landmark)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("hl.changelevel=1\n");
        sb.Append("hl.from=").Append(mapName).Append('\n');
        sb.Append("hl.landmark=").Append(landmark ?? "").Append('\n');
        if (player != null)
        {
            BspEntity lm = FindLandmark(landmark);
            Vector3 lmPos = lm != null ? lm.origin : Vector3.zero;
            Vector3 rel = player.HlOrigin - lmPos;
            sb.Append("hl.offset=").Append(V(rel)).Append('\n');
            sb.Append("hl.velocity=").Append(V(player.HlVelocity)).Append('\n');
            sb.Append("hl.yaw=").Append(player.Yaw.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("hl.pitch=").Append(player.Pitch.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }
        foreach (var g in globals) sb.Append("hl.global.").Append(g.Key).Append('=').Append(g.Value).Append('\n');
        if (player != null) sb.Append(player.SaveState());
        string scene = "Scenes/HalfLife/" + map + ".elscene";
        Debug.Log("[BSP] Changing level: " + mapName + " -> " + map + " at landmark '" + landmark + "'");
        if (SceneManager.LoadScene(scene, sb.ToString())) return true;
        Debug.LogWarning("[BSP] Could not load " + scene + ": import " + map + ".bsp with the BSPLoader window first.");
        return false;
    }

    static string V(Vector3 v) => v.x.ToString(CultureInfo.InvariantCulture) + " " + v.y.ToString(CultureInfo.InvariantCulture) + " " +
                                  v.z.ToString(CultureInfo.InvariantCulture);

    public BspEntity FindLandmark(string name)
    {
        foreach (BspEntity e in FindAll(name))
            if (string.Equals(e.className, "info_landmark", StringComparison.OrdinalIgnoreCase)) return e;
        return FindFirst(name);
    }

    /// <summary>Whether this map was arrived at by a level change (the player
    /// brought their weapons with them).</summary>
    public bool ArrivedByLevelChange { get; private set; }

    void ArriveFromLevelChange()
    {
        string data = SceneManager.sceneData;
        if (string.IsNullOrEmpty(data) || data.IndexOf("hl.changelevel=1", StringComparison.Ordinal) < 0) return;
        ArrivedByLevelChange = true;
        var kv = new Dictionary<string, string>();
        foreach (string line in data.Split('\n'))
        {
            int eq = line.IndexOf('=');
            if (eq > 0) kv[line.Substring(0, eq)] = line.Substring(eq + 1);
        }
        foreach (var p in kv)
            if (p.Key.StartsWith("hl.global.", StringComparison.Ordinal)) globals[p.Key.Substring(10)] = Hl.ParseInt(p.Value);
        string landmark;
        kv.TryGetValue("hl.landmark", out landmark);
        BspEntity lm = FindLandmark(landmark);
        if (player == null) return;
        player.LoadState(kv);
        if (lm == null)
        {
            Debug.LogWarning("[BSP] Landmark '" + landmark + "' is not in " + mapName + "; the player starts at the map's start.");
            return;
        }
        string s;
        Vector3 offset = kv.TryGetValue("hl.offset", out s) ? Hl.ParseVector(s, Vector3.zero) : Vector3.zero;
        Vector3 vel = kv.TryGetValue("hl.velocity", out s) ? Hl.ParseVector(s, Vector3.zero) : Vector3.zero;
        float yaw = kv.TryGetValue("hl.yaw", out s) ? Hl.ParseFloat(s) : player.Yaw;
        float pitch = kv.TryGetValue("hl.pitch", out s) ? Hl.ParseFloat(s) : 0f;
        player.Teleport(lm.origin + offset, yaw, pitch, vel);
        Debug.Log("[BSP] Arrived in " + mapName + " at landmark '" + landmark + "'.");
    }

    // ── Lifecycle ────────────────────────────────────────────────────────────
    public override void Awake()
    {
        Instance = this;
        Hl.Scale = unitScale > 0f ? unitScale : 0.0254f;
        // The map's collision first: nothing below may keep the player out of it.
        var c = new BspCollision();
        string abs = null;
        try { abs = Project.Resolve(bspPath); } catch (Exception) { }
        if (abs != null && c.Load(abs)) collision = c;
        else Debug.LogWarning("[BSP] No collision for " + mapName + ": " + (c.Error ?? "the map file is missing") +
                              " (" + bspPath + "). The player floats instead of walking; import the map again.");
        Guard("loading the node graph", () => graph = BspNodeGraph.Load(graphPath));
        // Nothing the last map (or the last Play) left behind.
        Guard("resetting", () =>
        {
            BspCombat.Reset();
            BspEffects.Reset();
            BspProjectiles.Reset();
            BspDrops.Reset();
            BspNpc.ResetStatics();
        });
    }

    // One part of the frame failing must not stop the rest: each is run on
    // its own and a failure is reported once, not every frame.
    readonly HashSet<string> m_failed = new HashSet<string>();

    void Guard(string what, Action a)
    {
        try { a(); }
        catch (Exception ex)
        {
            if (!m_failed.Add(what)) return;
            bool stale = ex is TypeLoadException || ex is MissingMethodException || ex is MissingFieldException;
            Debug.LogError("[BSP] " + what + " failed: " + ex.GetType().Name + ": " + ex.Message +
                           (stale ? "  The editor's ElintriaSharp.dll is older than this plugin: build the ElintriaSharp project " +
                                    "(it sits beside ElintriaEditor.exe) for the configuration you run, Debug or Release." : "") +
                           "\n" + ex.StackTrace);
        }
    }

    public override void Start()
    {
        m_startTime = Time.time;
    }

    public override void Update()
    {
        if (!m_started && Time.time - m_startTime >= 0.05f)
        {
            // Once every entity has registered (their Start has run).
            m_started = true;
            m_listsFor = -1;
            Guard("arriving from a level change", ArriveFromLevelChange);
            foreach (BspEntity e in m_all.ToArray())
                if (e.behaviour != null)
                {
                    BspEntity en = e;
                    Guard(en.className + " starting", () => en.behaviour.MapStarted());
                }
            Guard("the starting weapons", StartingEquipment);
        }
        if (m_started) Guard("taking the editor's commands", RunCommands);
        Guard("firing delayed targets", RunPending);
        Guard("projectiles", () => BspProjectiles.Tick(Time.deltaTime));
        Guard("dropped items", BspDrops.Tick);
        Guard("sentences", BspSentencePlayer.Tick);
        Guard("the HUD", BspHud.Tick);
        Guard("beams", BspCombat.Tick);
        if (showActivity) Guard("the activity lines", DrawActivity);
    }

    // A multiplayer map (it has deathmatch spawns) gives what the game gives
    // a player who spawns: the crowbar, the pistol and 68 rounds - unless its
    // game_player_equip says otherwise. A single-player map starts
    // empty-handed, as the game does.
    void StartingEquipment()
    {
        if (player == null || player.Weapons == null || ArrivedByLevelChange) return;
        bool multiplayer = false;
        foreach (BspEntity e in m_all)
        {
            var eq = e.behaviour as BspPlayerEquip;
            if (eq != null && eq.GivesAtStart) return;
            multiplayer |= string.Equals(e.className, "info_player_deathmatch", StringComparison.OrdinalIgnoreCase);
        }
        if (!multiplayer) return;
        player.Weapons.Give("weapon_crowbar", false);
        player.Weapons.Give("weapon_9mmhandgun");
        player.Weapons.GiveAmmo("9mm", 68);
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
