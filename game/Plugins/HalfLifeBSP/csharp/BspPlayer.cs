// ─────────────────────────────────────────────────────────────────────────────
//  BspPlayer - the player of a Half-Life map in Play mode
//
//  Half-Life's own player movement (pm_shared's PM_PlayerMove) on the map's
//  own clip hulls, so corridors, crates, stairs and vents behave as the level
//  designer built them:
//
//      W A S D        move          Shift   walk (or run: Hold Shift To Run)
//      Space          jump          Ctrl    crouch (crouch-jump for height)
//      Mouse wheel    jump too      Mouse   look  (arrow keys as well)
//      E              use: buttons, doors, valves and chargers (hold), people,
//                     mounted guns; hold it on a crate to drag it
//      Left mouse     fire (unarmed: a punch)     Right mouse   secondary fire
//      1 - 5          weapon slots                Q   last weapon    R  reload
//      C              first / third person        V   noclip
//      Escape         free / capture the mouse
//
//  Bunny-hopping works as it does in the game: land with jump pressed and no
//  ground friction is taken, so speed carries over; strafe in the air while
//  turning towards the strafe to gain speed (air acceleration with the 30
//  unit wish-speed cap). Re-press jump for each hop - scrolling the wheel
//  does it every notch - or turn on Auto Bunnyhop to hold Space. Bhop Speed
//  Cap 1.7 adds Half-Life multiplayer's limit (PM_PreventMegaBunnyJumping).
//
//  Triggers, pushes, hurts, teleports, ladders, water, lifts and trains,
//  item pickups and level changes all act on the player as they touch it;
//  E uses whatever the crosshair is on (or, as the game searches, whatever
//  usable thing within reach the view points at most directly), and the
//  HL_Prompt text says what E will do. HL_Health and HL_Speed show health,
//  armour and speed, HL_Ammo the weapon in hand.
//
//  Weapons (BspArsenal, BspWeapons.cs) are Half-Life's fourteen, with their
//  view models; monsters fight back (BspNpc), and their bodies block the
//  player as walls do. Health, suit, weapons and ammo carry over a level
//  change.
//
//  The object's position is the centre of the player's box, as the map's
//  info_player_start marks it; the "Camera" child sits at eye height and a
//  "Body" child (the player model) shows in third person.
//
//  Scripts can drive it as well as the keys (a cutscene, a test, an AI):
//  Drive(move, look, seconds), Jump(), HoldJump(), UseOnce(), ScriptCrouch,
//  Fire(), HoldFire(), ReloadWeapon(), LookAt(), SetThirdPerson(),
//  Respawn(), Teleport(); Weapons.Give() / Select() for the arsenal.
// ─────────────────────────────────────────────────────────────────────────────
using System;
using System.Collections.Generic;
using System.Globalization;
using Elintria;

public class BspPlayer : ElintriaScript
{
    // ── Movement ─────────────────────────────────────────────────────────────
    /// <summary>Running speed, units a second (Half-Life's sv_maxspeed).</summary>
    public float runSpeed = 320f;
    /// <summary>Walking speed, units a second.</summary>
    public float walkSpeed = 150f;
    /// <summary>Off: you run and Shift walks, as in Half-Life. On: you walk
    /// and Shift runs.</summary>
    public bool holdShiftToRun;
    /// <summary>Upward speed of a jump (268 reaches the game's 45 units).</summary>
    public float jumpSpeed = 268f;
    /// <summary>Holding Space keeps hopping on every landing.</summary>
    public bool autoBunnyhop;
    /// <summary>The mouse wheel jumps (a jump per notch), the classic way to bhop.</summary>
    public bool wheelJumps = true;
    /// <summary>A jump pressed this long before landing still counts, seconds.</summary>
    public float jumpBuffer = 0.08f;
    /// <summary>0: no limit. 1.7: Half-Life multiplayer's - a hop faster than
    /// 1.7 x run speed is slowed.</summary>
    public float bhopSpeedCap;
    /// <summary>A bhop aid (off in the game): strafing in the air pushes at the
    /// angle that gains the most speed, without having to turn the mouse in step.</summary>
    public bool autoStrafe;
    /// <summary>Hurt by landing faster than 580 units a second, as in the game.</summary>
    public bool fallDamage = true;

    // ── Looking ──────────────────────────────────────────────────────────────
    public float mouseSensitivity = 0.15f;
    public bool invertMouse;
    public bool lockCursor = true;
    /// <summary>The view bobs while walking (cl_bob).</summary>
    public bool viewBob = true;
    /// <summary>Third-person view: the camera behind the player's body.</summary>
    public bool thirdPerson;
    /// <summary>How far behind, Half-Life units.</summary>
    public float thirdPersonDistance = 96f;

    // ── Using ────────────────────────────────────────────────────────────────
    /// <summary>How far E reaches from the eyes (the game's 64).</summary>
    public float useDistance = 64f;
    /// <summary>Speed in units a second at the bottom of the screen (HL_Speed).</summary>
    public bool showSpeedometer = true;

    // ── State (Half-Life units) ──────────────────────────────────────────────
    public BspEntity Entity { get; private set; }
    public Vector3 HlOrigin { get { return m_origin; } }
    public Vector3 HlVelocity { get { return m_vel; } set { m_vel = value; } }
    public float Yaw { get; private set; }
    public float Pitch { get; private set; }
    public float GravityScale = 1f;
    public bool OnGround => m_onGround;
    public bool Ducked => m_ducked;
    public float Speed => new Vector2(m_vel.x, m_vel.y).magnitude;
    public float Health { get; private set; } = 100f;
    public float Armor { get; private set; }
    public readonly List<string> Inventory = new List<string>();
    /// <summary>The weapons and ammo carried.</summary>
    public BspArsenal Weapons { get; private set; }
    public bool HasSuit { get; private set; }
    /// <summary>The long jump module: crouch and jump while running.</summary>
    public bool HasLongJump { get; private set; }
    /// <summary>Takes no damage ("bsp.player.set god 1").</summary>
    public bool God { get; set; }
    /// <summary>Monsters do not see the player ("bsp.player.set notarget 1").</summary>
    public bool NoTarget { get; set; }
    public bool Alive => Health > 0f && m_respawnAt < 0f;
    public bool Noclip => m_noclip;
    /// <summary>What E would use now, or null.</summary>
    public BspEntity UseTarget { get; private set; }
    /// <summary>Hops in a row without touching the ground between them.</summary>
    public int HopChain { get; private set; }
    /// <summary>What the player stands on (a lift, a crate), or null for the world.</summary>
    public BspEntity GroundEntity => m_ground;
    /// <summary>The eyes, Half-Life units.</summary>
    public Vector3 EyePosition => Eye;
    /// <summary>Where shots go: the view, with its recoil.</summary>
    public Vector3 AimDir => Hl.Forward(new Vector3(Pitch + m_punch.x, Yaw + m_punch.y, 0f));
    /// <summary>The mounted gun being worked, or null.</summary>
    public BspTank Tank { get; private set; }
    /// <summary>The fire button, while working a mounted gun.</summary>
    public bool TankTrigger { get; private set; }
    /// <summary>The barnacle pulling the player up, or null.</summary>
    public BspEntity GrabbedBy { get; private set; }
    /// <summary>Pulled all the way up into the barnacle's mouth.</summary>
    public bool AtMouth { get; private set; }

    // ── Driven by scripts as well as the keys ────────────────────────────────
    /// <summary>Movement a script asks for, with the keys': x right, y forward (-1..1).</summary>
    public Vector2 ScriptMove { get; set; }
    /// <summary>Turning a script asks for, degrees a second: x yaw (left +), y pitch (down +).</summary>
    public Vector2 ScriptLook { get; set; }
    public bool ScriptCrouch { get; set; }
    float m_scriptUntil;
    bool m_scriptJumpHeld, m_scriptUse, m_scriptUseHeld;

    /// <summary>Moves and turns as asked for |seconds| (0: until told otherwise).</summary>
    public void Drive(Vector2 move, Vector2 look, float seconds)
    {
        ScriptMove = move;
        ScriptLook = look;
        m_scriptUntil = seconds > 0f ? Time.time + seconds : 0f;
    }

    /// <summary>Jumps once, as a tap of the space bar.</summary>
    public void Jump() { m_jumpPressedAt = Time.time; }
    /// <summary>Holds (or lets go of) the jump key.</summary>
    public void HoldJump(bool held) { if (held && !m_scriptJumpHeld) m_jumpPressedAt = Time.time; m_scriptJumpHeld = held; }
    /// <summary>Presses E once.</summary>
    public void UseOnce() { m_scriptUse = true; }
    /// <summary>Holds (or lets go of) E: valves turn and chargers charge while it is held.</summary>
    public void HoldUse(bool held) { if (held && !m_scriptUseHeld) m_scriptUse = true; m_scriptUseHeld = held; }
    /// <summary>A click of the fire button (|primary|) or the secondary one.</summary>
    public void Fire(bool primary = true) { if (primary) m_tap1 = true; else m_tap2 = true; }
    /// <summary>Holds (or lets go of) a fire button.</summary>
    public void HoldFire(bool primary, bool held) { if (primary) m_scriptFire1 = held; else m_scriptFire2 = held; }
    /// <summary>Presses R.</summary>
    public void ReloadWeapon() { m_scriptReload = true; }
    /// <summary>Turns the view to look at a point (Half-Life units).</summary>
    public void LookAt(Vector3 hl)
    {
        Vector3 d = hl - Eye;
        if (d.sqrMagnitude < 1e-4f) return;
        Yaw = Hl.AngleMod(Hl.YawOf(d));
        Pitch = Mathf.Clamp(Hl.PitchOf(d), -89f, 89f);
    }
    bool m_tap1, m_tap2, m_scriptFire1, m_scriptFire2, m_scriptReload, m_tapHeld1, m_tapHeld2, m_clickCaptured, m_warnedNoWorld;
    // The mouse this frame (ReadMouse).
    bool m_left, m_right, m_prevLeft, m_overGame;
    float m_wheel;

    // The mouse buttons: GameWindow reads them from the OS while the game's
    // window is in front, and Input has the clicks the editor (or a built
    // game's window) hands the engine for the game image - either counts.
    // The wheel (GameWindow's) counts while the mouse is captured or over the
    // game.
    void ReadMouse()
    {
        float mx, my;
        m_overGame = GameWindow.MousePosition(out mx, out my);
        m_left = GameWindow.KeyDown(1) || Input.GetMouseButton(0);
        m_right = GameWindow.KeyDown(2) || Input.GetMouseButton(1);
        m_wheel = GameWindow.TakeWheel();
        if (!m_locked && !m_overGame) m_wheel = 0f;
        bool leftPressed = m_left && !m_prevLeft;
        m_prevLeft = m_left;
        // A click on the game image takes the mouse back (and does not fire);
        // a click on the editor's panels does neither.
        if (!m_locked && lockCursor && leftPressed && m_overGame) { SetLocked(true); m_clickCaptured = true; }
        if (m_clickCaptured && !m_left) m_clickCaptured = false;
    }

    // ── Constants (pm_shared) ────────────────────────────────────────────────
    const float Gravity = 800f, StopSpeed = 100f, Friction = 4f, Accelerate = 10f, AirAccelerate = 10f, AirWishCap = 30f;
    const float StepSize = 18f, StandView = 28f, DuckView = 12f;
    const float FallPunchSpeed = 350f, SafeFallSpeed = 580f, FatalFallSpeed = 1024f;

    Vector3 m_origin, m_vel;
    bool m_onGround, m_ducked, m_noclip, m_locked;
    // On a ladder this frame; after jumping off one, when it can take the
    // player again.
    bool m_onLadder;
    float m_ladderFreeAt;
    bool m_useHeld, m_attackHeld;
    float m_jumpPressedAt = -10f;
    bool m_jumpUsedHeld;           // auto-bhop off: this press already jumped
    float m_fallSpeed;             // downward speed before landing
    BspEntity m_ground;
    Vector3 m_groundLastPos;
    Quaternion m_groundLastRot;
    Transform m_camera;
    GameObject m_bodyGo;
    BspStudioModel m_body;
    string m_bodySeq;
    float m_viewHeight = StandView;
    Vector3 m_punch;               // view punch, degrees: pitch, yaw, roll
    float m_shakeAmp, m_shakeUntil, m_shakeFreq;
    float m_nextUse, m_nextAttack, m_nextStep, m_nextHudAt, m_respawnAt = -1f;
    string m_prompt;
    bool m_hudShown, m_noAmmoElement;
    string m_ammoText;
    readonly HashSet<BspEntity> m_touching = new HashSet<BspEntity>();
    // trigger_push (the game's base velocity) and func_friction, this frame and the next.
    Vector3 m_baseVel, m_baseVelNext, m_lastBase;
    float m_friction = 1f, m_frictionNext = 1f;
    // A crate walked into this frame.
    BspEntity m_pushHit;
    Vector3 m_pushNormal;
    Vector3 m_grabMouth;

    BspWorld World => BspWorld.Instance;
    int Hull => m_ducked ? 3 : 1;

    // ═════════════════════════════════════════════════════════════════════════
    //  Lifecycle
    // ═════════════════════════════════════════════════════════════════════════
    public override void Start()
    {
        Entity = GetComponent<BspEntity>();
        var w = World ?? FindObjectOfType<BspWorld>();
        if (w != null) w.player = this;
        m_origin = Hl.ToHl(transform.position);
        // The object turns with yaw; Elintria cameras look down -Z.
        Yaw = Hl.AngleMod(transform.rotation.eulerAngles.y + 90f);
        for (int i = 0; i < transform.childCount; ++i)
        {
            Transform c = transform.GetChild(i);
            string n = c.gameObject.name;
            if (m_camera == null && n.IndexOf("Camera", StringComparison.OrdinalIgnoreCase) >= 0) m_camera = c;
            else if (m_bodyGo == null && n.IndexOf("Body", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                m_bodyGo = c.gameObject;
                m_body = m_bodyGo.GetComponent<BspStudioModel>();
            }
        }
        if (m_camera == null) Debug.LogWarning("[BSP] The player has no Camera child; it moves, but nothing follows its view.");
        Weapons = new BspArsenal(this);
        Weapons.FindViewModels(m_camera);
        SetThirdPerson(thirdPerson);
        if (lockCursor) SetLocked(true);
        // Start on the floor rather than in the air above it.
        if (w != null && w.collision != null)
        {
            BspTrace t = Trace(m_origin, m_origin - new Vector3(0, 0, 64f));
            if (!t.startSolid && t.fraction < 1f) m_origin = t.endPos;
        }
        Apply();
    }

    public override void OnDestroy()
    {
        if (m_locked) SetLocked(false);
    }

    void SetLocked(bool on)
    {
        m_locked = on;
        GameWindow.SetCursorLocked(on);
        if (on) GameWindow.LockedDelta();      // drop whatever moved before
    }

    /// <summary>First or third person; the body shows in third.</summary>
    public void SetThirdPerson(bool on)
    {
        thirdPerson = on;
        if (m_bodyGo != null) m_bodyGo.SetActive(on);
        m_bodySeq = null;
    }

    /// <summary>Puts the player at |hlOrigin| looking along |yaw|/|pitch|.</summary>
    public void Teleport(Vector3 hlOrigin, float yaw, float pitch, Vector3 velocity)
    {
        Release();
        m_origin = hlOrigin;
        Yaw = yaw;
        Pitch = pitch;
        m_vel = velocity;
        m_ground = null;
        m_fallSpeed = 0f;
        Apply();
    }

    /// <summary>Back to where the map starts the player (its first
    /// info_player_start, or a deathmatch / co-op spawn).</summary>
    public bool Respawn()
    {
        var w = World;
        BspEntity s = w != null ? w.SpawnPoint() : null;
        if (s == null) return false;
        Vector3 ang = s.angles;
        if (s.Has("angle")) ang.y = s.GetFloat("angle");
        Teleport(s.origin, ang.y, 0f, Vector3.zero);
        if (w.collision != null)
        {
            BspTrace t = Trace(m_origin, m_origin - new Vector3(0, 0, 64f));
            if (!t.startSolid && t.fraction < 1f) { m_origin = t.endPos; Apply(); }
        }
        return true;
    }

    // ── Health ───────────────────────────────────────────────────────────────
    public void TakeDamage(float amount, BspEntity from) => TakeDamage(amount, from, BspDamage.Generic, Vector3.zero);

    /// <summary>Hurt by |from|, pushed along |dir| (from it to the player) as
    /// the game pushes: 5 units a second per point of damage, up to 1000 - so
    /// a rocket at the feet throws the player.</summary>
    public void TakeDamage(float amount, BspEntity from, BspDamage kind, Vector3 dir)
    {
        if (amount <= 0f || m_respawnAt > 0f || God) return;
        if (dir.sqrMagnitude > 0.01f && kind != BspDamage.Fall && !m_noclip && GrabbedBy == null)
        {
            m_vel += dir.normalized * Mathf.Min(1000f, amount * 5f);
            if (m_vel.z > 180f) { m_onGround = false; m_ground = null; }
        }
        // The suit takes most of it while it has charge (armour ratio 0.2, bonus 0.5).
        if (Armor > 0f)
        {
            float taken = amount * 0.2f;
            float armorCost = (amount - taken) * 0.5f;
            if (armorCost > Armor) { taken = amount - Armor * 2f; armorCost = Armor; }
            Armor -= armorCost;
            amount = taken;
        }
        Health = Mathf.Max(0f, Health - amount);
        BspHud.Flash(new Color(1f, 0f, 0f, 0.35f));
        m_punch.x -= Mathf.Min(10f, amount * 0.4f);
        BspSound.PlayAt("player/pl_pain" + (2 + (int)(Elintria.Random.value * 5.99f)) + ".wav", transform.position, 0.8f);
        if (Health <= 0f)
        {
            Release();
            if (Tank != null) StopTank();
            Debug.Log("[BSP] The player died (" + (from != null ? from.ToString() : "?") + ").");
            BspHud.Fade(new Color(0.5f, 0f, 0f, 1f), 0.8f, 0.6f, false);
            BspHud.Show("You died", 2f);
            m_respawnAt = Time.time + 1.4f;
        }
        UpdateHud(true);
    }

    public void Charge(bool health)
    {
        if (health) Health = Mathf.Min(100f, Health + 2f); else Armor = Mathf.Min(100f, Armor + 2f);
        UpdateHud(true);
    }

    public void Heal(float amount)
    {
        if (amount <= 0f || !Alive) return;
        Health = Mathf.Min(100f, Health + amount);
        UpdateHud(true);
    }

    /// <summary>An item entity walked over; false when the player cannot use
    /// it (health at 100, ammo full), so it stays.</summary>
    public bool Pickup(BspEntity item) => item != null && Pickup(item.className, item);

    /// <summary>Gives |className| (an item, weapon or ammo class; |item| for
    /// the keys of a weaponbox or armoury_entity). False when not taken.</summary>
    public bool Pickup(string className, BspEntity item)
    {
        string c = (className ?? "").ToLowerInvariant();
        string what;
        switch (c)
        {
            case "item_healthkit":
                if (Health >= 100f) return false;
                Heal(15f);
                what = "Medkit";
                break;
            case "item_battery":
                if (Armor >= 100f) return false;
                Armor = Mathf.Min(100f, Armor + 15f);
                what = "Battery";
                break;
            case "item_suit":
                HasSuit = true;
                what = "HEV suit";
                break;
            case "item_longjump":
                if (HasLongJump) return false;
                HasLongJump = true;
                what = "Long jump module: crouch and jump while running";
                break;
            case "world_items":
            {
                int t = item != null ? item.GetInt("type", 44) : 44;
                return Pickup(t == 42 ? "item_antidote" : t == 43 ? "item_security" : t == 45 ? "item_suit" : "item_battery", null);
            }
            default:
                if (c == "armoury_entity" && item != null && BspWeaponTable.Armoury(item.GetInt("item", 0)) == "item_battery")
                {
                    if (Armor >= 100f) return false;
                    Armor = 100f;
                    what = "Kevlar";
                    break;
                }
                if (c.StartsWith("weapon_") || c.StartsWith("ammo_") || c == "weaponbox" || c == "armoury_entity")
                {
                    bool took = item != null && (c == "weaponbox" || c == "armoury_entity") ? Weapons.Pickup(item) : Weapons.PickupClass(c);
                    if (!took) return false;
                    BspWeaponDef w = BspWeaponTable.Find(c);
                    what = w != null ? w.label : c.StartsWith("ammo_") ? "Ammo" : "Weapons";
                    break;
                }
                Inventory.Add(className);
                what = className.Replace('_', ' ');
                break;
        }
        BspHud.Show(what, 1.5f);
        UpdateHud(true);
        return true;
    }

    // ── Barnacles, mounted guns, pushes ──────────────────────────────────────
    /// <summary>A barnacle has the player: they are pulled up to |mouth|.</summary>
    public void Grab(BspEntity by, Vector3 mouth)
    {
        GrabbedBy = by;
        m_grabMouth = mouth;
        AtMouth = false;
        m_vel = Vector3.zero;
    }

    /// <summary>Let go (the barnacle died, a teleport).</summary>
    public void Release()
    {
        GrabbedBy = null;
        AtMouth = false;
    }

    // Up the tongue at the game's 80 units a second, centred under the mouth.
    void GrabbedMove(float dt)
    {
        var b = GrabbedBy.behaviour as BspNpc;
        if (GrabbedBy.killed || b == null || !b.Alive || m_noclip) { Release(); return; }
        Vector3 want = new Vector3(m_grabMouth.x, m_grabMouth.y, m_grabMouth.z - BspCollision.HullMaxs[Hull].z);
        Vector3 d = want - m_origin;
        Vector3 step = new Vector3(Mathf.Clamp(d.x, -200f * dt, 200f * dt), Mathf.Clamp(d.y, -200f * dt, 200f * dt), Mathf.Clamp(d.z, -80f * dt, 80f * dt));
        BspTrace t = World != null ? World.Trace(m_origin, m_origin + step, Hull, Entity) : new BspTrace { fraction = 1f, endPos = m_origin + step };
        m_origin = t.startSolid ? m_origin + step : t.endPos;
        AtMouth = m_origin.z >= want.z - 2f || t.fraction < 1f;
        m_vel = Vector3.zero;
        m_onGround = false;
        m_ground = null;
        m_fallSpeed = 0f;
    }

    /// <summary>Takes a mounted gun: it aims with the view and fires with the
    /// fire button; the weapons go away until E lets go.</summary>
    public void ControlTank(BspTank tank)
    {
        if (tank == null || !tank.StartControl(this)) return;
        if (Tank != null && Tank != tank) Tank.StopControl();
        Tank = tank;
        Weapons.Hidden = true;
    }

    public void StopTank()
    {
        if (Tank != null) Tank.StopControl();
        Tank = null;
        TankTrigger = false;
        Weapons.Hidden = false;
    }

    /// <summary>A trigger_push this frame: moves the player with it (the game's base velocity).</summary>
    public void AddBaseVelocity(Vector3 v) { m_baseVelNext += v; }

    /// <summary>A func_friction this frame: 1 normal, 0 ice.</summary>
    public void SetFriction(float f) { m_frictionNext = Mathf.Min(m_frictionNext, f); }

    /// <summary>A kick of the view, as a gun's recoil: |up| degrees, a little |sideways|.</summary>
    public void Kick(float up, float sideways = 0f)
    {
        if (up >= 0f) m_punch.x = Mathf.Min(m_punch.x, -up);
        else m_punch.x = Mathf.Max(m_punch.x, -up);
        m_punch.y += sideways;
    }

    /// <summary>The player's box now (for shots and monsters).</summary>
    public bool HitBox(out Vector3 mins, out Vector3 maxs)
    {
        mins = m_origin + BspCollision.HullMins[Hull];
        maxs = m_origin + BspCollision.HullMaxs[Hull];
        return Alive && Entity != null;
    }

    /// <summary>Whether the player is looking toward |hl| and nothing is in between.</summary>
    public bool CanSee(Vector3 hl)
    {
        Vector3 to = hl - Eye;
        float d = to.magnitude;
        if (d < 1f) return true;
        if (Vector3.Dot(to / d, Hl.Forward(new Vector3(Pitch, Yaw, 0f))) < 0.5f) return false;
        return BspCombat.Visible(Eye, hl, Entity);
    }

    public void Shake(float amplitude, float duration, float frequency)
    {
        m_shakeAmp = Mathf.Max(m_shakeAmp, amplitude);
        m_shakeUntil = Mathf.Max(m_shakeUntil, Time.time + duration);
        m_shakeFreq = frequency;
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  Frame
    // ═════════════════════════════════════════════════════════════════════════
    public override void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;

        if (m_respawnAt > 0f && Time.time >= m_respawnAt)
        {
            m_respawnAt = -1f;
            Health = 100f;
            Armor = 0f;
            Respawn();
            BspHud.Fade(new Color(0.5f, 0f, 0f, 1f), 0.8f, 0f, true);
        }

        if (Input.GetKeyDown(KeyCode.Escape)) SetLocked(!m_locked);
        ReadMouse();
        if (Input.GetKeyDown(KeyCode.V)) { m_noclip = !m_noclip; BspHud.Show(m_noclip ? "noclip ON" : "noclip OFF", 1f); }
        if (Input.GetKeyDown(KeyCode.C)) SetThirdPerson(!thirdPerson);
        if (Tank == null)
        {
            // Weapon slots 1 - 5, Q the last weapon; the wheel when it does not jump.
            for (int s = 0; s < 5; ++s)
                if (Input.GetKeyDown(KeyCode.Alpha1 + s)) Weapons.SelectSlot(s);
            if (Input.GetKeyDown(KeyCode.Q)) Weapons.SelectLast();
            if (!wheelJumps && Mathf.Abs(m_wheel) > 0.01f) Weapons.Cycle(m_wheel > 0f ? -1 : 1);
        }
        if (m_scriptUntil > 0f && Time.time >= m_scriptUntil)
        {
            ScriptMove = Vector2.zero;
            ScriptLook = Vector2.zero;
            m_scriptUntil = 0f;
        }
        // Pushes and friction the touches of the last frame asked for.
        m_baseVel = m_baseVelNext;
        m_baseVelNext = Vector3.zero;
        m_friction = m_frictionNext;
        m_frictionNext = 1f;
        if (m_baseVel.sqrMagnitude < 1e-4f && m_lastBase.sqrMagnitude > 1e-4f && !m_noclip)
        {
            // Out of a push: its speed carries on (the game's momentum).
            m_vel.x += m_lastBase.x;
            m_vel.y += m_lastBase.y;
        }
        m_lastBase = m_baseVel;

        Look(dt);
        RideGround();
        if (!m_noclip) Unstick();
        SetDucked(Input.GetKey(KeyCode.Control) || ScriptCrouch);

        // ── What the player wants ────────────────────────────────────────────
        float fmove = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f) + ScriptMove.y;
        float smove = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f) + ScriptMove.x;
        fmove = Mathf.Clamp(fmove, -1f, 1f);
        smove = Mathf.Clamp(smove, -1f, 1f);
        bool shift = Input.GetKey(KeyCode.Shift);
        float speed = holdShiftToRun ? (shift ? runSpeed : walkSpeed) : (shift ? walkSpeed : runSpeed);
        if (m_ducked) speed *= 0.333f;
        Vector3 fwd = Hl.Forward(new Vector3(0f, Yaw, 0f)), right = Hl.Right(new Vector3(0f, Yaw, 0f));
        Vector3 wish = fwd * fmove + right * smove;
        wish.z = 0f;
        float wishSpeed = wish.magnitude > 0.01f ? speed * Mathf.Min(1f, wish.magnitude) : 0f;
        Vector3 wishDir = wish.magnitude > 0.01f ? wish.normalized : Vector3.zero;

        // Auto Strafe: in the air, a strafe key alone pushes at the angle to
        // the velocity where air acceleration adds the most (cos = (30 - a) / v).
        if (autoStrafe && !m_onGround && Mathf.Abs(smove) > 0.1f && Mathf.Abs(fmove) < 0.1f && Speed > 30f)
        {
            float acc = AirAccelerate * dt * speed;
            float theta = Mathf.Acos(Mathf.Clamp((AirWishCap - acc) / Speed, 0f, 1f)) * Mathf.Rad2Deg;
            float velYaw = Hl.YawOf(new Vector3(m_vel.x, m_vel.y, 0f));
            wishDir = Hl.Forward(new Vector3(0f, velYaw - Mathf.Sign(smove) * theta, 0f));
            wishDir.z = 0f;
            wishDir = wishDir.normalized;
            wishSpeed = speed;
        }

        // Jumping: a press (Space, a wheel notch, a script) counts for a
        // moment, so a press just before landing still hops.
        bool jumpHeld = Input.GetKey(KeyCode.Space) || m_scriptJumpHeld;
        if (Input.GetKeyDown(KeyCode.Space) || (wheelJumps && Mathf.Abs(m_wheel) > 0.01f)) m_jumpPressedAt = Time.time;
        if (!jumpHeld) m_jumpUsedHeld = false;
        bool jumpPressed = Time.time - m_jumpPressedAt <= Mathf.Max(jumpBuffer, 0.0001f);
        bool wantJump = jumpPressed || (autoBunnyhop && jumpHeld) || (jumpHeld && !m_jumpUsedHeld);

        // How fast the player is falling as the frame starts (flFallVelocity):
        // by the end of the move the floor has already stopped it.
        if (!m_onGround) m_fallSpeed = Mathf.Max(0f, -m_vel.z);

        int contents = World != null ? World.PointContents(m_origin) : BspCollision.ContentsEmpty;
        m_pushHit = null;
        // No collision for the map (its .bsp missing): float rather than fall forever.
        bool noWorld = World == null || World.collision == null;
        if (noWorld && !m_warnedNoWorld)
        {
            m_warnedNoWorld = true;
            BspHud.Show("No collision for this map - the player floats (see the Console)", 5f);
        }
        BspEntity ladder = GrabbedBy == null && !m_noclip && !noWorld && Time.time >= m_ladderFreeAt
            ? World.LadderAt(m_origin, Hull) : null;
        m_onLadder = ladder != null;
        if (GrabbedBy != null) GrabbedMove(dt);
        else if (m_noclip || noWorld) NoclipMove(fmove, smove, speed * 1.5f, jumpHeld, dt);
        else if (ladder != null) LadderMove(ladder, fmove, smove, jumpHeld, dt);
        else if (contents == BspCollision.ContentsWater || contents == BspCollision.ContentsSlime || contents == BspCollision.ContentsLava)
            WaterMove(fmove, smove, speed, jumpHeld, dt);
        else
        {
            if (m_onGround)
            {
                if (wantJump) DoJump(jumpHeld);
                else
                {
                    // Friction only when not hopping: land with jump down and
                    // the speed carries into the next hop.
                    ApplyFriction(dt);
                    m_vel.z = 0f;
                    if (HopChain > 0 && Speed < 1f) HopChain = 0;
                }
            }
            // A push moves the player as well as their own speed: sideways
            // for this move only, upward as an acceleration (pm_shared).
            Vector3 baseFlat = new Vector3(m_baseVel.x, m_baseVel.y, 0f);
            m_vel.z += m_baseVel.z * dt;
            if (m_onGround)
            {
                Accel(wishDir, wishSpeed, Accelerate, dt);
                m_vel += baseFlat;
                WalkMove(dt);
                m_vel -= baseFlat;
            }
            else
            {
                // Air control: the wish speed is capped at 30 but accelerates
                // by the full one - turning into a strafe gains speed.
                Accel(wishDir, Mathf.Min(wishSpeed, AirWishCap), AirAccelerate, dt, wishSpeed);
                m_vel.z -= Gravity * GravityScale * dt;
                m_vel += baseFlat;
                FlyMove(dt);
                m_vel -= baseFlat;
            }
            bool wasOnGround = m_onGround;
            Categorize();
            if (!wasOnGround && m_onGround) Landed();
            Conveyors(dt);
            PushCrate(wishDir, wishSpeed, dt);
        }

        if (m_onGround && wishSpeed > 0f && Speed > 150f && Time.time > m_nextStep) PlayStep(false);
        if (Tank != null)
        {
            // Walked out of the controls, or the gun is gone: let go.
            bool inside = false;
            foreach (BspEntity e in World.Touchables)
            {
                var tc = e.behaviour as BspTankControls;
                if (tc != null && !e.killed && tc.Tank == Tank && tc.Contains(m_origin)) { inside = true; break; }
            }
            if (!inside || Tank.e.killed) StopTank();
        }
        FindUseTarget();
        HandleUse();
        Touches();
        Apply();
        UpdateHud(false);
    }

    // Walking into a func_pushable shoves it along (not from on top of it).
    void PushCrate(Vector3 wishDir, float wishSpeed, float dt)
    {
        BspEntity hit = m_pushHit;
        m_pushHit = null;
        var crate = hit != null ? hit.behaviour as BspPushable : null;
        if (crate == null || hit == m_ground || wishSpeed <= 0f) return;
        Vector3 n = new Vector3(m_pushNormal.x, m_pushNormal.y, 0f);
        if (n.sqrMagnitude < 0.25f) return;
        n = n.normalized;
        float into = -Vector3.Dot(wishDir * wishSpeed, n);
        if (into > 1f) crate.Move(-n * into * 0.5f * dt);
    }

    void DoJump(bool held)
    {
        // Half-Life multiplayer's limit, when asked for.
        if (bhopSpeedCap > 0f)
        {
            float max = bhopSpeedCap * runSpeed, spd = m_vel.magnitude;
            if (spd > max) m_vel *= (max / spd) * 0.65f;
        }
        // The long jump module: crouched and moving, the jump goes far and low.
        if (HasLongJump && m_ducked && (Input.GetKey(KeyCode.Control) || ScriptCrouch) && m_vel.magnitude > 50f)
        {
            Vector3 f = Hl.Forward(new Vector3(Pitch, Yaw, 0f));
            m_vel = f * 350f * 1.6f;
            m_vel.z = Mathf.Sqrt(2f * 800f * 56f);
            m_punch.x = -5f;
            m_onGround = false;
            m_ground = null;
            m_jumpPressedAt = -10f;
            if (held) m_jumpUsedHeld = true;
            BspSound.PlayAt("player/pl_jump2.wav", transform.position, 0.8f);
            return;
        }
        m_vel.z = jumpSpeed;
        m_onGround = false;
        m_ground = null;
        m_jumpPressedAt = -10f;
        if (held) m_jumpUsedHeld = true;
        ++HopChain;
        PlayStep(true);
    }

    void Landed()
    {
        float fall = m_fallSpeed;
        m_fallSpeed = 0f;
        if (fall > FallPunchSpeed)
        {
            // A roll and a dip of the view, as the game punches it.
            m_punch.z = fall * 0.013f;
            m_punch.x = Mathf.Max(m_punch.x, fall * 0.006f);
            PlayStep(true);
        }
        if (fallDamage && fall > SafeFallSpeed)
        {
            float dmg = (fall - SafeFallSpeed) * (100f / (FatalFallSpeed - SafeFallSpeed));
            BspSound.PlayAt("player/pl_fallpain3.wav", transform.position, 1f);
            TakeDamage(dmg, null);
        }
    }

    void Look(float dt)
    {
        Vector2 d = m_locked ? GameWindow.LockedDelta() : Vector2.zero;
        Yaw = Hl.AngleMod(Yaw - d.x * mouseSensitivity);
        Pitch = Mathf.Clamp(Pitch + (invertMouse ? -d.y : d.y) * mouseSensitivity, -89f, 89f);
        if (Input.GetKey(KeyCode.LeftArrow)) Yaw += 120f * dt;
        if (Input.GetKey(KeyCode.RightArrow)) Yaw -= 120f * dt;
        if (Input.GetKey(KeyCode.UpArrow)) Pitch = Mathf.Clamp(Pitch - 90f * dt, -89f, 89f);
        if (Input.GetKey(KeyCode.DownArrow)) Pitch = Mathf.Clamp(Pitch + 90f * dt, -89f, 89f);
        Yaw = Hl.AngleMod(Yaw + ScriptLook.x * dt);
        Pitch = Mathf.Clamp(Pitch + ScriptLook.y * dt, -89f, 89f);
        // The view punch settles back (PM_DropPunchAngle).
        float len = m_punch.magnitude;
        if (len > 0f)
        {
            float nl = Mathf.Max(0f, len - (10f + len * 0.5f) * dt);
            m_punch *= nl / len;
        }
    }

    static readonly Vector3[] s_unstick =
    {
        new Vector3(0, 0, 1), new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, -1, 0),
        new Vector3(0, 0, -1), new Vector3(1, 1, 0), new Vector3(-1, 1, 0), new Vector3(1, -1, 0), new Vector3(-1, -1, 0),
    };

    // Out of a wall the player was put in (a teleport, a spawn point inside
    // a crate, a door closing on them): the nearest free spot, up first, as
    // the game's PM_CheckStuck nudges.
    void Unstick()
    {
        if (World == null || World.collision == null) return;
        BspTrace t = Trace(m_origin, m_origin);
        if (!t.startSolid && !t.allSolid) return;
        for (float r = 1f; r <= 48f; r += 1f)
            foreach (Vector3 d in s_unstick)
            {
                Vector3 p = m_origin + d * r;
                BspTrace f = Trace(p, p);
                if (f.startSolid || f.allSolid) continue;
                m_origin = p;
                return;
            }
    }

    void SetDucked(bool want)
    {
        if (want == m_ducked) return;
        if (want)
        {
            m_ducked = true;
            // On the ground the feet stay put; in the air the legs tuck up
            // (a crouch-jump clears 18 units more).
            if (m_onGround) m_origin.z -= 18f;
            return;
        }
        // Stand only where there is room.
        Vector3 up = m_onGround ? m_origin + new Vector3(0, 0, 18f) : m_origin;
        if (World != null && World.collision != null)
        {
            BspTrace t = World.Trace(up, up, 1, null);
            if (t.startSolid || t.allSolid) return;
        }
        m_origin = up;
        m_ducked = false;
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  Movement (Half-Life's pm_shared)
    // ═════════════════════════════════════════════════════════════════════════
    // The map's hulls and brush entities, and the monsters' bodies.
    BspTrace Trace(Vector3 a, Vector3 b)
    {
        if (World == null || World.collision == null) return new BspTrace { fraction = 1f, endPos = b };
        BspTrace t = World.Trace(a, b, Hull, Entity);
        if (!t.startSolid && !t.allSolid)
            BspCombat.TraceBoxes(a, b, BspCollision.HullMins[Hull], BspCollision.HullMaxs[Hull], Entity, false, true, ref t);
        if (t.fraction < 1f && t.entity != null && t.entity.behaviour is BspPushable) { m_pushHit = t.entity; m_pushNormal = t.normal; }
        return t;
    }

    void ApplyFriction(float dt)
    {
        float speed = m_vel.magnitude;
        if (speed < 0.1f) { m_vel = Vector3.zero; return; }
        float control = speed < StopSpeed ? StopSpeed : speed;
        float drop = control * Friction * m_friction * dt;
        float ns = Mathf.Max(0f, speed - drop);
        m_vel *= ns / speed;
    }

    void Accel(Vector3 wishDir, float wishSpeed, float accel, float dt, float accelBase = -1f)
    {
        if (wishSpeed <= 0f) return;
        float current = Vector3.Dot(m_vel, wishDir);
        float add = wishSpeed - current;
        if (add <= 0f) return;
        float acc = accel * dt * (accelBase > 0f ? accelBase : wishSpeed);
        if (acc > add) acc = add;
        m_vel += wishDir * acc;
    }

    static Vector3 Clip(Vector3 v, Vector3 n, float overbounce)
    {
        float back = Vector3.Dot(v, n) * overbounce;
        Vector3 o = v - n * back;
        if (Mathf.Abs(o.x) < 0.1f) o.x = 0f;
        if (Mathf.Abs(o.y) < 0.1f) o.y = 0f;
        if (Mathf.Abs(o.z) < 0.1f) o.z = 0f;
        return o;
    }

    void FlyMove(float dt)
    {
        Vector3 primal = m_vel, original = m_vel;
        var planes = new Vector3[5];
        int numPlanes = 0;
        float timeLeft = dt;
        for (int bump = 0; bump < 4; ++bump)
        {
            if (m_vel.sqrMagnitude < 1e-6f) break;
            Vector3 end = m_origin + m_vel * timeLeft;
            BspTrace t = Trace(m_origin, end);
            if (t.allSolid) { m_vel = Vector3.zero; return; }
            if (t.fraction > 0f) { m_origin = t.endPos; original = m_vel; numPlanes = 0; }
            if (t.fraction >= 1f) break;
            timeLeft -= timeLeft * t.fraction;
            if (numPlanes >= 5) { m_vel = Vector3.zero; break; }
            planes[numPlanes++] = t.normal;
            int i;
            for (i = 0; i < numPlanes; ++i)
            {
                m_vel = Clip(original, planes[i], 1.0f);
                int j;
                for (j = 0; j < numPlanes; ++j)
                    if (j != i && Vector3.Dot(m_vel, planes[j]) < 0f) break;
                if (j == numPlanes) break;
            }
            if (i == numPlanes)
            {
                if (numPlanes != 2) { m_vel = Vector3.zero; break; }
                Vector3 dir = Vector3.Cross(planes[0], planes[1]);
                m_vel = dir * Vector3.Dot(dir, m_vel);
            }
            if (Vector3.Dot(m_vel, primal) <= 0f) { m_vel = Vector3.zero; break; }
        }
    }

    void WalkMove(float dt)
    {
        Vector3 dest = m_origin + new Vector3(m_vel.x, m_vel.y, 0f) * dt;
        BspTrace t = Trace(m_origin, dest);
        if (t.fraction >= 1f) { m_origin = t.endPos; StayOnGround(); return; }

        Vector3 start = m_origin, startVel = m_vel;
        FlyMove(dt);
        Vector3 down = m_origin, downVel = m_vel;

        // Try again from a stair's height up.
        m_origin = start;
        m_vel = startVel;
        t = Trace(m_origin, m_origin + new Vector3(0, 0, StepSize));
        if (!t.startSolid && !t.allSolid) m_origin = t.endPos;
        FlyMove(dt);
        t = Trace(m_origin, m_origin - new Vector3(0, 0, StepSize));
        if (t.normal.z < 0.7f && t.fraction < 1f)
        {
            m_origin = down;
            m_vel = downVel;
            return;
        }
        if (!t.startSolid && !t.allSolid) m_origin = t.endPos;
        Vector3 up = m_origin;
        float downDist = (down.x - start.x) * (down.x - start.x) + (down.y - start.y) * (down.y - start.y);
        float upDist = (up.x - start.x) * (up.x - start.x) + (up.y - start.y) * (up.y - start.y);
        if (downDist > upDist) { m_origin = down; m_vel = downVel; }
        else m_vel.z = downVel.z;
    }

    // Walking down stairs and slopes keeps the feet on them instead of
    // stepping off into the air at every edge.
    void StayOnGround()
    {
        BspTrace t = Trace(m_origin, m_origin - new Vector3(0, 0, StepSize));
        if (!t.startSolid && !t.allSolid && t.fraction > 0f && t.fraction < 1f && t.normal.z >= 0.7f) m_origin = t.endPos;
    }

    void Categorize()
    {
        BspEntity was = m_ground;
        if (m_vel.z > 180f) { m_onGround = false; m_ground = null; return; }
        BspTrace t = Trace(m_origin, m_origin - new Vector3(0, 0, 2f));
        if (t.fraction < 1f && t.normal.z >= 0.7f && !t.startSolid)
        {
            m_onGround = true;
            // Standing on a monster: on the ground, but not riding it round as it turns.
            m_ground = t.entity != null && t.entity.behaviour is BspNpc ? null : t.entity;
            if (t.fraction > 0f) m_origin = t.endPos;
        }
        else { m_onGround = false; m_ground = null; }
        if (m_ground != null && m_ground != was)
        {
            m_groundLastPos = m_ground.transform.position;
            m_groundLastRot = m_ground.transform.rotation;
        }
    }

    // Standing on a lift, door or train: go where it went.
    void RideGround()
    {
        if (m_ground == null || m_ground.killed || m_ground.transform == null) return;
        Vector3 now = m_ground.transform.position;
        Quaternion rot = m_ground.transform.rotation;
        Vector3 scenePos = Hl.ToScene(m_origin);
        Vector3 moved = rot * (Quaternion.Inverse(m_groundLastRot) * (scenePos - m_groundLastPos)) + now;
        Vector3 delta = Hl.ToHl(moved) - m_origin;
        if (delta.sqrMagnitude > 1e-6f)
        {
            BspTrace t = Trace(m_origin, m_origin + delta);
            m_origin = t.startSolid ? m_origin + delta : t.endPos;
            float turn = Hl.AngleDelta(Hl.ModelYaw(m_groundLastRot), Hl.ModelYaw(rot));
            Yaw = Hl.AngleMod(Yaw + turn);
        }
        m_groundLastPos = now;
        m_groundLastRot = rot;
    }

    void Conveyors(float dt)
    {
        var c = m_ground != null ? m_ground.behaviour as BspConveyor : null;
        if (c == null) return;
        BspTrace t = Trace(m_origin, m_origin + c.Push * dt);
        m_origin = t.endPos;
    }

    // The game's PM_LadderMove. Forward and back climb along the view, turned
    // onto the ladder's face: looking up climbs faster, looking 45 degrees
    // down stalls, as in the game. Strafing moves across the ladder; back,
    // standing at its foot, steps off it; jump pushes off it at 270.
    void LadderMove(BspEntity ladder, float fmove, float smove, bool jump, float dt)
    {
        const float MaxClimbSpeed = 200f;
        Vector3 n = World.LadderNormal(ladder, m_origin);
        if (jump)
        {
            m_vel = n * 270f;
            m_ladderFreeAt = Time.time + 0.25f;
        }
        else
        {
            float climb = m_ducked ? MaxClimbSpeed * 0.333f : MaxClimbSpeed;
            float forward = Mathf.Clamp(fmove, -1f, 1f) * climb, right = Mathf.Clamp(smove, -1f, 1f) * climb;
            if (Mathf.Abs(forward) < 0.01f && Mathf.Abs(right) < 0.01f) m_vel = Vector3.zero;
            else
            {
                Vector3 vpn = Hl.Forward(new Vector3(Pitch, Yaw, 0f));
                Vector3 vright = Hl.Right(new Vector3(0f, Yaw, 0f));
                Vector3 velocity = vpn * forward + vright * right;
                Vector3 perp = Vector3.Cross(new Vector3(0f, 0f, 1f), n).normalized;
                float normal = Vector3.Dot(velocity, n);
                Vector3 lateral = velocity - n * normal;
                // Into the ladder becomes up it, away from it down it.
                m_vel = lateral - Vector3.Cross(n, perp) * normal;
                bool onFloor = Trace(m_origin, m_origin + new Vector3(0f, 0f, -2f)).fraction < 1f;
                if (onFloor && normal > 0f) m_vel += n * MaxClimbSpeed;
            }
        }
        FlyMove(dt);
        m_onGround = false;
        m_fallSpeed = 0f;
        HopChain = 0;
        if (m_vel.sqrMagnitude > 100f && Time.time > m_nextStep)
        {
            m_nextStep = Time.time + 0.35f;
            BspSound.PlayAt("player/pl_ladder" + (1 + (int)(Elintria.Random.value * 3.99f)) + ".wav", transform.position, 0.4f);
        }
    }

    void WaterMove(float fmove, float smove, float speed, bool jump, float dt)
    {
        Vector3 view = Hl.Forward(new Vector3(Pitch, Yaw, 0f));
        Vector3 right = Hl.Right(new Vector3(0f, Yaw, 0f));
        Vector3 wish = view * fmove + right * smove;
        if (jump) wish.z += 1f;
        if (wish.sqrMagnitude < 1e-4f) wish.z -= 0.3f;      // sink slowly
        float ws = speed * 0.8f;
        ApplyFriction(dt);
        Accel(wish.normalized, ws, Accelerate, dt);
        FlyMove(dt);
        m_onGround = false;
        m_fallSpeed = 0f;
        HopChain = 0;
        if (m_vel.sqrMagnitude > 900f && Time.time > m_nextStep)
        {
            m_nextStep = Time.time + 0.6f;
            BspSound.PlayAt("player/pl_wade" + (1 + (int)(Elintria.Random.value * 3.99f)) + ".wav", transform.position, 0.4f);
        }
    }

    void NoclipMove(float fmove, float smove, float speed, bool jump, float dt)
    {
        Vector3 view = Hl.Forward(new Vector3(Pitch, Yaw, 0f));
        Vector3 right = Hl.Right(new Vector3(0f, Yaw, 0f));
        Vector3 up = new Vector3(0, 0, jump ? 1f : Input.GetKey(KeyCode.Control) ? -1f : 0f);
        m_vel = (view * fmove + right * smove + up) * speed;
        m_origin += m_vel * dt;
        m_onGround = false;
        m_fallSpeed = 0f;
    }

    void PlayStep(bool jump)
    {
        bool walking = holdShiftToRun ? !Input.GetKey(KeyCode.Shift) : Input.GetKey(KeyCode.Shift);
        m_nextStep = Time.time + (walking ? 0.4f : 0.3f);
        int n = 1 + (int)(Elintria.Random.value * 3.99f);
        BspSound.PlayAt("player/pl_step" + n + ".wav", transform.position, jump ? 0.6f : 0.35f);
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  Use, hit, touch
    // ═════════════════════════════════════════════════════════════════════════
    Vector3 Eye => m_origin + new Vector3(0, 0, m_viewHeight);

    static bool CanUse(BspEntity e) => e != null && !e.killed && e.behaviour != null && e.behaviour.Usable;

    // What E would use: the brush the crosshair is on, or - as the game
    // searches - the usable thing within reach the view points at most
    // directly, not behind a wall.
    void FindUseTarget()
    {
        UseTarget = null;
        var w = World;
        if (w == null || m_noclip) return;
        Vector3 dir = Hl.Forward(new Vector3(Pitch, Yaw, 0f));
        Vector3 eye = Eye;
        if (w.collision != null)
        {
            // Standing in a mounted gun's controls: E takes (or leaves) the gun.
            foreach (BspEntity e in w.Touchables)
            {
                var tc = e.behaviour as BspTankControls;
                if (tc != null && !e.killed && tc.Tank != null && tc.Contains(m_origin)) { UseTarget = e; return; }
            }
            BspTrace t = BspCombat.TraceAttack(eye, eye + dir * useDistance, Entity, false);
            if (CanUse(t.entity)) { UseTarget = t.entity; return; }
        }
        BspEntity best = null;
        float bestDot = 0.6f;
        foreach (BspEntity e in w.All)
        {
            if (!CanUse(e) || e == Entity) continue;
            Vector3 centre, nearest;
            Vector3 mins, maxs;
            // A brush or a body (a scientist): measured to the nearest point of it.
            bool box = (e.IsBrush && e.behaviour.Bounds(out mins, out maxs)) || e.behaviour.HitBox(out mins, out maxs);
            if (box)
            {
                centre = (mins + maxs) * 0.5f;
                nearest = new Vector3(Mathf.Clamp(eye.x, mins.x, maxs.x), Mathf.Clamp(eye.y, mins.y, maxs.y), Mathf.Clamp(eye.z, mins.z, maxs.z));
            }
            else
            {
                centre = e.HlPosition;
                nearest = centre;
            }
            if ((nearest - eye).magnitude > useDistance + (box ? 0f : 16f)) continue;
            Vector3 to = centre - eye;
            float d = to.magnitude;
            if (d < 0.01f) continue;
            float dot = Vector3.Dot(to / d, dir);
            if (dot <= bestDot) continue;
            if (w.collision != null)
            {
                BspTrace los = w.Trace(eye, nearest, 0, Entity);
                if (los.fraction < 0.99f && los.entity != e) continue;
            }
            bestDot = dot;
            best = e;
        }
        UseTarget = best;
    }

    void HandleUse()
    {
        bool use = Input.GetKey(KeyCode.E) || m_scriptUse || m_scriptUseHeld;
        bool first = (use && !m_useHeld) || m_scriptUse;
        m_scriptUse = false;
        if (use && Time.time >= m_nextUse)
        {
            BspEntity t = UseTarget;
            if (t == null)
            {
                if (first) BspSound.PlayAt("common/wpn_denyselect.wav", transform.position, 0.6f);
            }
            // Valves and chargers work while E is held; the rest once a press.
            else if (first || t.behaviour.ContinuousUse)
            {
                m_nextUse = Time.time + (first ? 0.1f : 0f);
                t.Use(Entity, Entity, BspUseType.Toggle);
            }
        }
        m_useHeld = use;

        // The fire buttons: the mounted gun's while working one, else the
        // weapon in hand's (unarmed, a punch).
        // The mouse buttons count while the mouse is captured (or always, with
        // Lock Cursor off); not the click that captured it.
        bool mouse = (m_locked || (!lockCursor && m_overGame)) && !m_clickCaptured;
        bool a1 = (m_left && mouse) || m_scriptFire1 || m_tap1;
        bool a2 = (m_right && mouse) || m_scriptFire2 || m_tap2;
        bool reload = Input.GetKeyDown(KeyCode.R) || m_scriptReload;
        // A scripted click is held for two frames, so it reads as press and release.
        if (m_tap1) { if (m_tapHeld1) m_tap1 = false; m_tapHeld1 = !m_tapHeld1; }
        if (m_tap2) { if (m_tapHeld2) m_tap2 = false; m_tapHeld2 = !m_tapHeld2; }
        m_scriptReload = false;
        if (!Alive) { a1 = a2 = reload = false; }
        if (Tank != null)
        {
            TankTrigger = a1;
            Weapons.Think(false, false, false);
            return;
        }
        if (Weapons.Current != null) Weapons.Think(a1, a2, reload);
        else
        {
            Weapons.Think(false, false, false);
            if (a1 && !m_attackHeld && Time.time >= m_nextAttack) Punch();
        }
        m_attackHeld = a1;
    }

    /// <summary>What E would do to |e|, in a word or two ("Press", "Open").</summary>
    public static string UseVerb(BspEntity e)
    {
        if (e == null || e.behaviour == null) return "";
        BspBehaviour b = e.behaviour;
        string c = e.className ?? "";
        if (b is BspMomentaryButton) return "Turn (hold)";
        var button = b as BspButton;
        if (button != null) return button.Locked ? "Press (locked)" : "Press";
        var door = b as BspDoor;
        if (door != null) return door.Locked ? "Open (locked)" : door.IsOpen ? "Close" : "Open";
        if (b is BspCharger)
            return string.Equals(c, "func_healthcharger", StringComparison.OrdinalIgnoreCase) ? "Charge health (hold)" : "Charge suit (hold)";
        var npc = b as BspNpc;
        if (npc != null)
        {
            if (npc.Info.stationary || npc.PreDisaster || !npc.Info.talker) return "Talk";
            return npc.Following ? "Wait here" : "Follow me";
        }
        if (b is BspTankControls)
        {
            var w = BspWorld.Instance;
            return w != null && w.player != null && w.player.Tank != null ? "Let go of the gun" : "Take the gun";
        }
        if (b is BspPushable) return "Drag (hold)";
        if (b is BspTrain) return "Start / stop";
        if (c.StartsWith("item_", StringComparison.OrdinalIgnoreCase) || c.StartsWith("weapon_", StringComparison.OrdinalIgnoreCase) ||
            c.StartsWith("ammo_", StringComparison.OrdinalIgnoreCase)) return "Take";
        return "Use";
    }

    // No weapon: a punch, as hard as a crowbar (breaks glass and crates).
    void Punch()
    {
        m_nextAttack = Time.time + 0.5f;
        if (World == null) return;
        Vector3 dir = AimDir, eye = Eye;
        BspTrace t = BspCombat.TraceAttack(eye, eye + dir * 48f, Entity, false);
        if (t.fraction >= 1f) { BspSound.PlayAt("weapons/cbar_miss1.wav", transform.position, 0.7f); return; }
        bool yellow;
        bool flesh = BspCombat.Bleeds(t.entity, out yellow);
        BspCombat.Struck(t, dir, 10f, Entity, BspDamage.Club, true);
        BspCombat.Sound(flesh ? "weapons/cbar_hitbod*3" : "weapons/cbar_hit1.wav|weapons/cbar_hit2.wav", t.endPos, 0.7f);
    }

    // Triggers, pushes, hurts, teleports, items and the rest: each frame
    // the player's box overlaps them.
    void Touches()
    {
        if (World == null) return;
        Vector3 mins = m_origin + BspCollision.HullMins[Hull] - new Vector3(1, 1, 1);
        Vector3 maxs = m_origin + BspCollision.HullMaxs[Hull] + new Vector3(1, 1, 1);
        var now = new HashSet<BspEntity>();
        foreach (BspEntity e in World.All)
        {
            if (e.killed || e.behaviour == null || !e.behaviour.Touchable || !e.behaviour.PlayersTouch) continue;
            bool touching;
            if (e.IsBrush) touching = e.behaviour.Overlaps(mins, maxs);
            else
            {
                Vector3 p = e.HlPosition;
                touching = p.x > mins.x - 16f && p.x < maxs.x + 16f && p.y > mins.y - 16f && p.y < maxs.y + 16f &&
                           p.z > mins.z - 16f && p.z < maxs.z + 16f;
            }
            if (!touching) continue;
            now.Add(e);
            e.behaviour.Touch(Entity);
        }
        m_touching.Clear();
        foreach (BspEntity e in now) m_touching.Add(e);
    }

    /// <summary>What the player is inside now (triggers, items).</summary>
    public IEnumerable<BspEntity> Touching => m_touching;

    // ═════════════════════════════════════════════════════════════════════════
    //  Out to the scene
    // ═════════════════════════════════════════════════════════════════════════
    void Apply()
    {
        transform.position = Hl.ToScene(m_origin);
        transform.rotation = Quaternion.Euler(0f, Yaw - 90f, 0f);
        float target = m_ducked ? DuckView : StandView;
        m_viewHeight = Mathf.MoveTowards(m_viewHeight, target, 90f * Time.deltaTime);
        if (m_camera != null)
        {
            float bob = viewBob && m_onGround && !thirdPerson ? Bob() : 0f;
            Vector3 local = new Vector3(0f, (m_viewHeight + bob) * Hl.Scale, 0f);
            float roll = m_punch.z;
            if (Time.time < m_shakeUntil)
            {
                float a = m_shakeAmp * Hl.Scale * 0.5f;
                local += new Vector3(Elintria.Random.Range(-a, a), Elintria.Random.Range(-a, a), Elintria.Random.Range(-a, a));
                roll += Elintria.Random.Range(-1f, 1f) * m_shakeAmp * 0.2f;
            }
            else m_shakeAmp = 0f;
            m_camera.rotation = transform.rotation * Quaternion.Euler(-(Pitch + m_punch.x), m_punch.y, roll);
            if (!thirdPerson)
            {
                m_camera.position = transform.position + transform.rotation * local;
                if (Weapons != null) Weapons.PlaceViewModel(m_camera.position, m_camera.rotation, bob, Alive);
            }
            else
            {
                if (Weapons != null) Weapons.PlaceViewModel(m_camera.position, m_camera.rotation, 0f, false);
                // Behind the eyes along the view, pulled in where a wall is closer.
                Vector3 eye = m_origin + new Vector3(0f, 0f, m_viewHeight);
                Vector3 dir = Hl.Forward(new Vector3(Pitch, Yaw, 0f));
                Vector3 want = eye - dir * thirdPersonDistance + new Vector3(0f, 0f, 8f);
                if (World != null && World.collision != null)
                {
                    BspTrace t = World.Trace(eye, want, 0, Entity);
                    want = eye + (want - eye) * Mathf.Max(0f, t.fraction - 0.08f);
                }
                m_camera.position = Hl.ToScene(want);
            }
        }
        UpdateBody();
    }

    // V_CalcBob: up and down with the stride, from the speed.
    float Bob()
    {
        const float cycleTime = 0.8f, up = 0.5f;
        float cycle = Time.time - (int)(Time.time / cycleTime) * cycleTime;
        cycle /= cycleTime;
        cycle = cycle < up ? Mathf.PI * cycle / up : Mathf.PI + Mathf.PI * (cycle - up) / (1f - up);
        float bob = Speed * 0.01f;
        bob = bob * 0.3f + bob * 0.7f * Mathf.Sin(cycle);
        return Mathf.Clamp(bob, -7f, 4f);
    }

    // The body, at the feet, facing the way the player does, moving as it moves.
    void UpdateBody()
    {
        if (m_bodyGo == null || !thirdPerson) return;
        Transform b = m_bodyGo.transform;
        b.position = Hl.ToScene(m_origin + new Vector3(0f, 0f, m_ducked ? -18f : -36f));
        b.rotation = Hl.ModelRotation(Yaw);
        if (m_body == null) return;
        float hs = Speed;
        int contents = World != null ? World.PointContents(m_origin) : BspCollision.ContentsEmpty;
        string seq;
        if (contents == BspCollision.ContentsWater || contents == BspCollision.ContentsSlime || contents == BspCollision.ContentsLava)
            seq = hs > 30f ? "swim" : "treadwater";
        else if (!m_onGround && !m_noclip && !m_onLadder) seq = "jump";
        else if (m_ducked) seq = hs > 10f ? "crawl" : "crouch_idle";
        else if (hs > 220f) seq = "run";
        else if (hs > 10f) seq = "walk";
        else seq = "look_idle";
        if (seq == m_bodySeq) return;
        m_bodySeq = seq;
        if (!m_body.Play(seq, seq != "jump", 1f, 0.15f) && seq == "look_idle") m_body.Play("idle", true, 1f, 0.15f);
    }

    // HL_Health, HL_Speed and HL_Prompt: a few times a second, or now.
    void UpdateHud(bool now)
    {
        // Shown on the first frame rather than in Start: a host may set the
        // UI up after the scripts' Start.
        if (!m_hudShown)
        {
            m_hudShown = true;
            UIRuntime.SetVisible("HL_Health", true);
            UIRuntime.SetVisible("HL_Speed", showSpeedometer);
            m_prompt = null;
            now = true;
        }
        string prompt = UseTarget != null ? "[E]  " + UseVerb(UseTarget) : "";
        if (m_prompt == null || prompt != m_prompt)
        {
            m_prompt = prompt;
            UIRuntime.SetText("HL_Prompt", prompt);
            UIRuntime.SetVisible("HL_Prompt", prompt.Length > 0);
        }
        if (!now && Time.time < m_nextHudAt) return;
        m_nextHudAt = Time.time + 0.1f;
        // The weapon in hand (HL_Ammo); a scene imported before HL_Ammo
        // existed shows it after the health instead.
        string ammo = Weapons != null ? (Tank != null ? "MOUNTED GUN" : Weapons.HudText()) : "";
        if (ammo != m_ammoText)
        {
            m_ammoText = ammo;
            UIRuntime.SetText("HL_Ammo", ammo);
            UIRuntime.SetVisible("HL_Ammo", ammo.Length > 0);
            if (ammo.Length > 0 && !m_noAmmoElement && UIRuntime.GetText("HL_Ammo") != ammo) m_noAmmoElement = true;
        }
        UIRuntime.SetText("HL_Health", "HEALTH " + Mathf.CeilToInt(Health) + "     SUIT " + Mathf.FloorToInt(Armor) +
                          (m_noAmmoElement && ammo.Length > 0 ? "          " + ammo : ""));
        if (showSpeedometer)
            UIRuntime.SetText("HL_Speed", Mathf.RoundToInt(Speed).ToString(CultureInfo.InvariantCulture) + " u/s" +
                              (HopChain > 1 ? "   hop x" + HopChain : ""));
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  For the host's commands and tests
    // ═════════════════════════════════════════════════════════════════════════
    /// <summary>Where the player is, for "bsp.player.where".</summary>
    public string Describe()
    {
        Vector3 s = transform.position;
        return "origin " + Fmt(m_origin) + "  scene " + Fmt(s) + "  yaw " + Yaw.ToString("0.0", CultureInfo.InvariantCulture) +
               "  pitch " + Pitch.ToString("0.0", CultureInfo.InvariantCulture) +
               "  fps " + (Time.deltaTime > 0f ? 1f / Time.deltaTime : 0f).ToString("0", CultureInfo.InvariantCulture) + "  speed " + Speed.ToString("0", CultureInfo.InvariantCulture) +
               "  vz " + m_vel.z.ToString("0", CultureInfo.InvariantCulture) + (m_onLadder ? "  on ladder" : m_onGround ? "  on ground" : "  in air") +
               (m_ducked ? "  ducked" : "") + (thirdPerson ? "  third person" : "  first person") + "  hops " + HopChain +
               "  health " + Mathf.CeilToInt(Health) + "  armor " + Mathf.FloorToInt(Armor) +
               "  use " + (UseTarget != null ? UseTarget.className + " '" + UseTarget.targetName + "' (" + UseVerb(UseTarget) + ")" : "-") +
               "  " + (Weapons != null ? Weapons.Describe() : "weapon -") + (Tank != null ? "  on gun " + Tank.e : "") +
               (GrabbedBy != null ? "  grabbed by " + GrabbedBy + (AtMouth ? " (at its mouth)" : "") : "") +
               (HasLongJump ? "  longjump" : "") + (m_baseVel.sqrMagnitude > 0f ? "  pushed " + Fmt(m_baseVel) : "") +
               (m_friction < 1f ? "  friction " + m_friction.ToString("0.00", CultureInfo.InvariantCulture) : "") +
               (m_left ? "  mouse-left" : "") + (m_right ? "  mouse-right" : "") + (Input.GetMouseButton(0) ? " (input-left)" : "") +
               (m_locked ? "" : "  mouse-free");
    }

    /// <summary>Health, suit, items, weapons and ammo, for a level change.</summary>
    public string SaveState()
    {
        return "hl.player.health=" + Health.ToString(CultureInfo.InvariantCulture) + "\n" +
               "hl.player.armor=" + Armor.ToString(CultureInfo.InvariantCulture) + "\n" +
               "hl.player.flags=" + (HasSuit ? "suit," : "") + (HasLongJump ? "longjump," : "") + "\n" +
               "hl.player.items=" + string.Join(",", Inventory.ToArray()) + "\n" +
               "hl.player.weapons=" + (Weapons != null ? Weapons.Save() : "") + "\n";
    }

    public void LoadState(Dictionary<string, string> kv)
    {
        string s;
        if (kv.TryGetValue("hl.player.health", out s)) Health = Mathf.Clamp(Hl.ParseFloat(s, 100f), 1f, 100f);
        if (kv.TryGetValue("hl.player.armor", out s)) Armor = Mathf.Clamp(Hl.ParseFloat(s, 0f), 0f, 100f);
        if (kv.TryGetValue("hl.player.flags", out s)) { HasSuit = s.Contains("suit"); HasLongJump = s.Contains("longjump"); }
        if (kv.TryGetValue("hl.player.items", out s))
        {
            Inventory.Clear();
            foreach (string i in s.Split(',')) if (i.Length > 0) Inventory.Add(i);
        }
        if (kv.TryGetValue("hl.player.weapons", out s) && Weapons != null) Weapons.Load(s);
        UpdateHud(true);
    }

    /// <summary>Changes a setting by name ("autoBunnyhop", "1"), for "bsp.player.set".</summary>
    public bool SetOption(string name, string value)
    {
        float f = Hl.ParseFloat(value, 0f);
        bool b = value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "on", StringComparison.OrdinalIgnoreCase);
        switch ((name ?? "").ToLowerInvariant())
        {
        case "runspeed": runSpeed = f; return true;
        case "walkspeed": walkSpeed = f; return true;
        case "holdshifttorun": holdShiftToRun = b; return true;
        case "jumpspeed": jumpSpeed = f; return true;
        case "autobunnyhop": autoBunnyhop = b; return true;
        case "wheeljumps": wheelJumps = b; return true;
        case "jumpbuffer": jumpBuffer = f; return true;
        case "bhopspeedcap": bhopSpeedCap = f; return true;
        case "autostrafe": autoStrafe = b; return true;
        case "falldamage": fallDamage = b; return true;
        case "viewbob": viewBob = b; return true;
        case "noclip": m_noclip = b; return true;
        case "god": God = b; return true;
        case "notarget": NoTarget = b; return true;
        case "longjump": HasLongJump = b; return true;
        case "health": Health = Mathf.Clamp(f, 1f, 100f); UpdateHud(true); return true;
        case "armor": Armor = Mathf.Clamp(f, 0f, 100f); UpdateHud(true); return true;
        case "showspeedometer": showSpeedometer = b; UIRuntime.SetVisible("HL_Speed", b); return true;
        default: return false;
        }
    }

    static string Fmt(Vector3 v) => v.x.ToString("0.00", CultureInfo.InvariantCulture) + " " + v.y.ToString("0.00", CultureInfo.InvariantCulture) +
                                    " " + v.z.ToString("0.00", CultureInfo.InvariantCulture);
}
