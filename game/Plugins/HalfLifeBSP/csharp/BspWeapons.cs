// ─────────────────────────────────────────────────────────────────────────────
//  BspWeapons - Half-Life's weapons, in the player's hands and in the map
//
//  BspArsenal is what the player carries: the fourteen weapons, their clips
//  and ammo (the game's limits), the view model in front of the camera (the
//  importer puts a "View Model v_*" child under the Player Camera for each
//  v_*.mdl it finds), and how each one fires - the crowbar's swing, bullets
//  with the game's spread and damage, the MP5's grenade, the shotgun's shell
//  by shell reload, the crossbow bolt, the laser-guided rocket, the gauss
//  gun's charge, the gluon beam, hornets, grenades, satchels, tripmines and
//  snarks.
//
//      1 - 5   weapon slots (again to cycle)   Q   last weapon
//      Left    fire                             Right   secondary fire
//      R       reload
//
//  BspProjectiles flies grenades, rockets, bolts, satchels, mines, hornets,
//  snarks and monsters' spit, using the models the importer pools under "BSP
//  Projectiles". BspDrops are what dead soldiers and broken crates leave.
//
//  The map's own weapons are here too: func_tank (and its laser, rocket and
//  mortar kinds) aimed by func_tankcontrols or by itself at the player,
//  monster_tripmine, game_player_equip and player_weaponstrip.
// ─────────────────────────────────────────────────────────────────────────────
using System;
using System.Collections.Generic;
using System.Globalization;
using Elintria;

public sealed class BspWeaponDef
{
    public string id = "", label = "", view, ammo1, ammo2;
    public int slot, position, clip, give, weight;
    public string draw = "draw", idle = "idle1";
    public float drawTime = 0.5f;
    public bool HasClip => clip > 0;
    public bool UsesAmmo => ammo1 != null;
}

public static class BspWeaponTable
{
    public static readonly List<BspWeaponDef> All = new List<BspWeaponDef>();
    static readonly Dictionary<string, BspWeaponDef> s_byId = new Dictionary<string, BspWeaponDef>(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, int> s_max = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        { "9mm", 250 }, { "357", 36 }, { "buckshot", 125 }, { "bolts", 50 }, { "rockets", 5 }, { "uranium", 100 },
        { "Hornets", 8 }, { "ARgrenades", 10 }, { "Hand Grenade", 10 }, { "Satchel Charge", 5 }, { "Trip Mine", 5 }, { "Snarks", 15 },
    };

    static void Add(BspWeaponDef w, params string[] aliases)
    {
        All.Add(w);
        s_byId[w.id] = w;
        foreach (string a in aliases) s_byId[a] = w;
    }

    static BspWeaponTable()
    {
        Add(new BspWeaponDef { id = "weapon_crowbar", label = "Crowbar", view = "v_crowbar", slot = 0, drawTime = 0.4f });
        Add(new BspWeaponDef { id = "weapon_9mmhandgun", label = "9mm Pistol", view = "v_9mmhandgun", slot = 1, ammo1 = "9mm", clip = 17, give = 17, weight = 10 }, "weapon_glock");
        Add(new BspWeaponDef { id = "weapon_357", label = ".357 Magnum", view = "v_357", slot = 1, position = 1, ammo1 = "357", clip = 6, give = 6, weight = 15 }, "weapon_python");
        Add(new BspWeaponDef { id = "weapon_9mmAR", label = "MP5", view = "v_9mmar", slot = 2, ammo1 = "9mm", ammo2 = "ARgrenades", clip = 50, give = 25, weight = 15, draw = "deploy" }, "weapon_mp5");
        Add(new BspWeaponDef { id = "weapon_shotgun", label = "Shotgun", view = "v_shotgun", slot = 2, position = 1, ammo1 = "buckshot", clip = 8, give = 12, weight = 15, idle = "idle4" });
        Add(new BspWeaponDef { id = "weapon_crossbow", label = "Crossbow", view = "v_crossbow", slot = 2, position = 2, ammo1 = "bolts", clip = 5, give = 5, weight = 10, draw = "draw1" });
        Add(new BspWeaponDef { id = "weapon_rpg", label = "RPG", view = "v_rpg", slot = 3, ammo1 = "rockets", clip = 1, give = 1, weight = 20, draw = "draw1", idle = "idle" });
        Add(new BspWeaponDef { id = "weapon_gauss", label = "Tau Cannon", view = "v_gauss", slot = 3, position = 1, ammo1 = "uranium", give = 20, weight = 20, idle = "idle" });
        Add(new BspWeaponDef { id = "weapon_egon", label = "Gluon Gun", view = "v_egon", slot = 3, position = 2, ammo1 = "uranium", give = 20, weight = 20 });
        Add(new BspWeaponDef { id = "weapon_hornetgun", label = "Hivehand", view = "v_hgun", slot = 3, position = 3, ammo1 = "Hornets", give = 8, weight = 10, draw = "up" });
        Add(new BspWeaponDef { id = "weapon_handgrenade", label = "Grenades", view = "v_grenade", slot = 4, ammo1 = "Hand Grenade", give = 5, weight = 5, idle = "idle" });
        Add(new BspWeaponDef { id = "weapon_satchel", label = "Satchel Charges", view = "v_satchel", slot = 4, position = 1, ammo1 = "Satchel Charge", give = 1, weight = -10 });
        Add(new BspWeaponDef { id = "weapon_tripmine", label = "Tripmines", view = "v_tripmine", slot = 4, position = 2, ammo1 = "Trip Mine", give = 1, weight = -10 });
        Add(new BspWeaponDef { id = "weapon_snark", label = "Snarks", view = "v_squeak", slot = 4, position = 3, ammo1 = "Snarks", give = 5, weight = 5, draw = "up" });
    }

    /// <summary>A weapon by class name (aliases too: weapon_glock, weapon_mp5).</summary>
    public static BspWeaponDef Find(string id)
    {
        BspWeaponDef w;
        return !string.IsNullOrEmpty(id) && s_byId.TryGetValue(id, out w) ? w : null;
    }

    /// <summary>How much of an ammo type the player can carry (0: not ammo).</summary>
    public static int MaxAmmo(string type)
    {
        int n;
        return !string.IsNullOrEmpty(type) && s_max.TryGetValue(type, out n) ? n : 0;
    }

    /// <summary>The weapon that is its own ammo (grenades, satchels...).</summary>
    public static string WeaponForAmmo(string type)
    {
        switch ((type ?? "").ToLowerInvariant())
        {
            case "hand grenade": return "weapon_handgrenade";
            case "satchel charge": return "weapon_satchel";
            case "trip mine": return "weapon_tripmine";
            case "snarks": return "weapon_snark";
            default: return null;
        }
    }

    /// <summary>What an ammo_ item gives.</summary>
    public static bool AmmoOf(string cls, out string type, out int amount)
    {
        type = null;
        amount = 0;
        switch ((cls ?? "").ToLowerInvariant())
        {
            case "ammo_9mmclip": case "ammo_glockclip": type = "9mm"; amount = 17; break;
            case "ammo_9mmar": case "ammo_mp5clip": case "ammo_9mmarclip": type = "9mm"; amount = 50; break;
            case "ammo_9mmbox": type = "9mm"; amount = 200; break;
            case "ammo_argrenades": case "ammo_mp5grenades": type = "ARgrenades"; amount = 2; break;
            case "ammo_buckshot": type = "buckshot"; amount = 12; break;
            case "ammo_357": type = "357"; amount = 6; break;
            case "ammo_rpgclip": type = "rockets"; amount = 1; break;
            case "ammo_gaussclip": case "ammo_egonclip": type = "uranium"; amount = 20; break;
            case "ammo_crossbow": type = "bolts"; amount = 5; break;
            default: return false;
        }
        return true;
    }

    /// <summary>The Half-Life weapon standing in for a Counter-Strike armoury item.</summary>
    public static string Armoury(int item)
    {
        if (item >= 8 && item <= 10) return "weapon_crossbow";
        if (item == 11 || item == 12) return "weapon_shotgun";
        if (item == 14 || item == 15 || item == 18) return "weapon_handgrenade";
        if (item == 16 || item == 17) return "item_battery";
        return "weapon_9mmAR";
    }
}

/// <summary>What the player carries, and how each weapon fires.</summary>
public sealed class BspArsenal
{
    readonly BspPlayer m_p;
    readonly List<BspWeaponDef> m_owned = new List<BspWeaponDef>();
    readonly Dictionary<string, int> m_ammo = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, int> m_clip = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, GameObject> m_views = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
    BspWeaponDef m_cur, m_last;
    GameObject m_view;
    BspStudioModel m_viewModel;
    string m_viewName;
    float m_ready, m_nextPrimary, m_nextSecondary, m_nextIdle = float.MaxValue, m_retireAt = -1f, m_pumpAt = -1f;
    bool m_held1, m_held2, m_hidden;
    bool m_reloading;
    float m_reloadAt;
    int m_swing;
    float m_throwStart = -1f;
    float m_chargeStart = -1f, m_nextChargeAmmo;
    bool m_egonOn;
    float m_egonNextAmmo, m_egonNextDamage, m_egonSoundAt;
    float m_hornetRegenAt;

    /// <summary>The RPG's laser: rockets follow the dot while it is on.</summary>
    public bool laser = true;
    /// <summary>Where the RPG's laser dot is (Half-Life units), while it shows.</summary>
    public Vector3 LaserPoint { get; private set; }
    public bool LaserShowing { get; private set; }

    public BspArsenal(BspPlayer p) { m_p = p; }

    public BspWeaponDef Current => m_cur;
    public IReadOnlyList<BspWeaponDef> Owned => m_owned;
    public int ViewModels => m_views.Count;
    public bool Reloading => m_reloading;

    public int Ammo(string type)
    {
        int n;
        return type != null && m_ammo.TryGetValue(type, out n) ? n : 0;
    }

    public int Clip(BspWeaponDef w)
    {
        int n;
        return w != null && m_clip.TryGetValue(w.id, out n) ? n : 0;
    }

    public bool Has(string id)
    {
        BspWeaponDef w = BspWeaponTable.Find(id);
        return w != null && m_owned.Contains(w);
    }

    /// <summary>Weapons put away: controlling a mounted gun.</summary>
    public bool Hidden
    {
        get { return m_hidden; }
        set
        {
            if (m_hidden == value) return;
            m_hidden = value;
            Cancel();
            if (!value && m_cur != null) { Anim(m_cur.draw); m_ready = Time.time + m_cur.drawTime; m_nextIdle = m_ready + 0.4f; }
        }
    }

    float Now => Time.time;
    BspEntity Me => m_p.Entity;
    void Sound(string spec, float volume = 1f) => BspCombat.Sound(spec, m_p.EyePosition, volume);

    // ── View models ──────────────────────────────────────────────────────────
    /// <summary>Finds the "View Model v_*" children of the camera.</summary>
    public void FindViewModels(Transform camera)
    {
        m_views.Clear();
        m_view = null;
        if (camera == null) return;
        for (int i = 0; i < camera.childCount; ++i)
        {
            GameObject g = camera.GetChild(i).gameObject;
            if (g == null || !g.name.StartsWith("View Model ", StringComparison.Ordinal)) continue;
            m_views[g.name.Substring(11).Trim()] = g;
            if (g.activeSelf) g.SetActive(false);
        }
    }

    void ShowView(string name)
    {
        GameObject g = null;
        if (name != null) m_views.TryGetValue(name, out g);
        m_viewName = name;
        if (g == m_view) return;
        if (m_view != null && m_view.activeSelf) m_view.SetActive(false);
        m_view = g;
        m_viewModel = g != null ? g.GetComponent<BspStudioModel>() : null;
        if (m_view != null && !m_hidden && !m_p.thirdPerson) m_view.SetActive(true);
    }

    void Anim(string seq, bool loop = false)
    {
        if (m_view == null || string.IsNullOrEmpty(seq)) return;
        if (!m_view.activeSelf && !m_hidden && !m_p.thirdPerson) m_view.SetActive(true);
        if (m_viewModel != null) m_viewModel.Play(seq, loop, 1f, 0f);
        else SkinnedModel.Get(m_view).Play(seq, 1f, loop, 0f);
    }

    float AnimLength(float fallback)
    {
        if (m_view == null) return fallback;
        float l = m_viewModel != null ? m_viewModel.Model.length : SkinnedModel.Get(m_view).length;
        return l > 0.05f ? l : fallback;
    }

    void IdleLater(float min = 0.3f) => m_nextIdle = Now + Mathf.Max(min, AnimLength(0.6f));

    string ViewName()
    {
        if (m_cur == null) return null;
        if (m_cur.id == "weapon_satchel" && BspProjectiles.Count(BspProjectile.Kind.Satchel, Me) > 0) return "v_satchel_radio";
        return m_cur.view;
    }

    /// <summary>Puts the view model at the eye, turned with the view.</summary>
    public void PlaceViewModel(Vector3 eyeScene, Quaternion viewRotation, float bob, bool firstPerson)
    {
        if (m_view == null) return;
        bool show = firstPerson && !m_hidden && m_cur != null;
        if (m_view.activeSelf != show) m_view.SetActive(show);
        if (!show) return;
        Vector3 forward = viewRotation * new Vector3(0f, 0f, -1f);
        float scale = m_view.transform.localScale.x;
        m_view.transform.position = eyeScene + forward * (bob * 0.4f * Hl.Scale * scale);
        m_view.transform.rotation = viewRotation * Quaternion.Euler(0f, 90f, 0f);
    }

    // ── Getting weapons ──────────────────────────────────────────────────────
    /// <summary>Gives a weapon (with its first load); false when nothing was
    /// taken - owned already and its ammo full.</summary>
    public bool Give(string cls, bool autoSelect = true)
    {
        BspWeaponDef w = BspWeaponTable.Find(cls);
        if (w == null) return false;
        if (m_owned.Contains(w)) return w.UsesAmmo && GiveAmmo(w.ammo1, Math.Max(1, w.give), false);
        m_owned.Add(w);
        int give = w.give;
        if (w.HasClip)
        {
            int c = Math.Min(w.clip, give);
            m_clip[w.id] = c;
            give -= c;
        }
        if (w.UsesAmmo && give > 0) GiveAmmo(w.ammo1, give, false);
        if (w.id == "weapon_hornetgun") m_ammo["Hornets"] = 8;
        Debug.Log("[BSP] The player has the " + w.label + ".");
        if (autoSelect && (m_cur == null || w.weight > m_cur.weight)) Select(w);
        return true;
    }

    /// <summary>Adds ammo up to the carrying limit; false when full.</summary>
    public bool GiveAmmo(string type, int n, bool withWeapon = true)
    {
        int max = BspWeaponTable.MaxAmmo(type);
        if (max <= 0 || n <= 0) return false;
        int cur = Ammo(type), take = Math.Min(n, max - cur);
        if (take <= 0) return false;
        m_ammo[type] = cur + take;
        // Grenades, satchels, mines and snarks are their own weapon.
        string wid = withWeapon ? BspWeaponTable.WeaponForAmmo(type) : null;
        BspWeaponDef w = BspWeaponTable.Find(wid);
        if (w != null && !m_owned.Contains(w))
        {
            m_owned.Add(w);
            if (m_cur == null) Select(w);
        }
        return true;
    }

    /// <summary>A weapon_ or ammo_ class picked up (a drop, game_player_equip).</summary>
    public bool PickupClass(string cls)
    {
        string type;
        int amount;
        if ((cls ?? "").StartsWith("weapon_", StringComparison.OrdinalIgnoreCase)) return Give(cls);
        return BspWeaponTable.AmmoOf(cls, out type, out amount) && GiveAmmo(type, amount);
    }

    /// <summary>An item entity walked over: a weapon, ammo, a weaponbox's
    /// load, a Counter-Strike armoury item.</summary>
    public bool Pickup(BspEntity item)
    {
        string c = (item.className ?? "").ToLowerInvariant();
        if (c == "weaponbox")
        {
            bool any = false;
            foreach (var kv in item.Keys)
            {
                if (kv.Key.StartsWith("weapon_", StringComparison.OrdinalIgnoreCase)) { any |= Give(kv.Key); continue; }
                int n = Hl.ParseInt(kv.Value, 0);
                if (n > 0 && BspWeaponTable.MaxAmmo(kv.Key) > 0) any |= GiveAmmo(kv.Key, n);
            }
            return any;
        }
        if (c == "armoury_entity")
        {
            string w = BspWeaponTable.Armoury(item.GetInt("item", 0));
            bool any = false;
            for (int i = Math.Max(1, item.GetInt("count", 1)); i > 0; --i) any |= PickupClass(w);
            return any;
        }
        return PickupClass(c);
    }

    /// <summary>Takes everything away (player_weaponstrip).</summary>
    public void Strip()
    {
        Cancel();
        m_owned.Clear();
        m_ammo.Clear();
        m_clip.Clear();
        m_cur = m_last = null;
        ShowView(null);
    }

    void Remove(BspWeaponDef w)
    {
        m_owned.Remove(w);
        if (m_cur != w) return;
        m_cur = null;
        ShowView(null);
        SelectBest();
    }

    // ── Choosing ─────────────────────────────────────────────────────────────
    public void Select(BspWeaponDef w)
    {
        if (w == null || !m_owned.Contains(w) || w == m_cur) return;
        Cancel();
        if (m_cur != null) m_last = m_cur;
        m_cur = w;
        ShowView(ViewName());
        Anim(w.draw);
        m_ready = Now + w.drawTime;
        m_nextPrimary = Mathf.Max(m_nextPrimary, m_ready);
        m_nextSecondary = Mathf.Max(m_nextSecondary, m_ready);
        m_nextIdle = Now + Mathf.Max(w.drawTime, AnimLength(w.drawTime));
        Sound("common/wpn_select.wav", 0.5f);
    }

    public bool Select(string id)
    {
        BspWeaponDef w = BspWeaponTable.Find(id);
        if (w == null || !m_owned.Contains(w)) return false;
        Select(w);
        return true;
    }

    List<BspWeaponDef> Ordered()
    {
        var l = new List<BspWeaponDef>(m_owned);
        l.Sort((a, b) => a.slot != b.slot ? a.slot.CompareTo(b.slot) : a.position.CompareTo(b.position));
        return l;
    }

    /// <summary>A number key: the first weapon in that slot, or the next one
    /// in it when one already is out.</summary>
    public void SelectSlot(int slot)
    {
        var inSlot = Ordered().FindAll(w => w.slot == slot);
        if (inSlot.Count == 0) { Sound("common/wpn_denyselect.wav", 0.5f); return; }
        int at = m_cur != null ? inSlot.IndexOf(m_cur) : -1;
        Select(inSlot[(at + 1) % inSlot.Count]);
    }

    public void SelectLast()
    {
        if (m_last != null && m_owned.Contains(m_last)) Select(m_last);
    }

    /// <summary>The next (or previous) weapon carried.</summary>
    public void Cycle(int dir)
    {
        var all = Ordered();
        if (all.Count == 0) return;
        int at = m_cur != null ? all.IndexOf(m_cur) : -1;
        Select(all[((at + dir) % all.Count + all.Count) % all.Count]);
    }

    /// <summary>The best weapon that has something to fire.</summary>
    public void SelectBest()
    {
        BspWeaponDef best = null;
        foreach (BspWeaponDef w in m_owned)
        {
            bool loaded = !w.UsesAmmo || Ammo(w.ammo1) > 0 || Clip(w) > 0;
            if (loaded && (best == null || w.weight > best.weight)) best = w;
        }
        if (best != null) Select(best);
    }

    void Cancel()
    {
        m_reloading = false;
        m_throwStart = -1f;
        m_chargeStart = -1f;
        if (m_egonOn) EgonOff();
        LaserShowing = false;
    }

    // ── Firing ───────────────────────────────────────────────────────────────
    /// <summary>A frame of the weapon in hand: |attack1| and |attack2| are the
    /// fire buttons held, |reload| a press of R.</summary>
    public void Think(bool attack1, bool attack2, bool reload)
    {
        float now = Now;
        bool press1 = attack1 && !m_held1, press2 = attack2 && !m_held2;
        m_held1 = attack1;
        m_held2 = attack2;
        RegenHornets(now, attack1 || attack2);
        LaserShowing = false;
        if (m_cur == null || m_hidden) { if (m_egonOn) EgonOff(); return; }
        if (m_pumpAt > 0f && now >= m_pumpAt) { m_pumpAt = -1f; Sound("weapons/scock1.wav", 0.8f); }
        if (m_retireAt > 0f && now >= m_retireAt)
        {
            m_retireAt = -1f;
            if (Ammo(m_cur.ammo1) <= 0 && BspProjectiles.Count(BspProjectile.Kind.Satchel, Me) == 0) { Remove(m_cur); return; }
        }
        string view = ViewName();
        if (view != m_viewName) { ShowView(view); Anim("draw"); m_nextIdle = now + 0.5f; }
        if (m_cur.id == "weapon_rpg" && laser) Laser();
        if (now < m_ready) return;
        if (m_reloading)
        {
            ReloadThink(now, attack1 || attack2);
            if (m_reloading) return;
        }
        switch (m_cur.id)
        {
            case "weapon_crowbar":
                if (attack1 && now >= m_nextPrimary) Swing();
                break;
            case "weapon_9mmhandgun":
                if (attack1 && now >= m_nextPrimary) Gun(1, 0.01f, 8f, 0.3f, "weapons/pl_gun3.wav", "shoot", "shoot_empty", 2f);
                else if (attack2 && now >= m_nextSecondary) Gun(1, 0.1f, 8f, 0.2f, "weapons/pl_gun3.wav", "shoot", "shoot_empty", 2f);
                break;
            case "weapon_357":
                if (attack1 && now >= m_nextPrimary) Gun(1, 0.00873f, 40f, 0.75f, "weapons/357_shot1.wav|weapons/357_shot2.wav", "fire1", null, 10f);
                break;
            case "weapon_9mmAR":
                if (attack1 && now >= m_nextPrimary) Gun(1, 0.02618f, 5f, 0.1f, "weapons/hks1.wav|weapons/hks2.wav|weapons/hks3.wav", "shoot", null, Elintria.Random.Range(-2f, 2f));
                else if (press2 && now >= m_nextSecondary) LaunchGrenade();
                break;
            case "weapon_shotgun":
                if (attack1 && now >= m_nextPrimary) Shotgun(false);
                else if (attack2 && now >= m_nextSecondary) Shotgun(true);
                break;
            case "weapon_crossbow":
                if (attack1 && now >= m_nextPrimary) Crossbow();
                break;
            case "weapon_rpg":
                if (attack1 && now >= m_nextPrimary) Rocket();
                else if (press2) { laser = !laser; Sound("buttons/lightswitch2.wav", 0.5f); }
                break;
            case "weapon_gauss":
                Gauss(attack1, attack2, now);
                break;
            case "weapon_egon":
                Egon(attack1, now);
                break;
            case "weapon_hornetgun":
                if (attack1 && now >= m_nextPrimary) Hornet(false);
                else if (attack2 && now >= m_nextSecondary) Hornet(true);
                break;
            case "weapon_handgrenade":
                Grenade(attack1, now);
                break;
            case "weapon_satchel":
                if (press1) Satchel(false);
                else if (press2) Satchel(true);
                break;
            case "weapon_tripmine":
                if (press1 && now >= m_nextPrimary) Tripmine();
                break;
            case "weapon_snark":
                if (attack1 && now >= m_nextPrimary) Snark();
                break;
        }
        if (reload) Reload();
        else if (m_cur != null && m_cur.HasClip && Clip(m_cur) == 0 && Ammo(m_cur.ammo1) > 0 && now >= m_nextPrimary && !attack1) Reload();
        if (m_cur != null && now >= m_nextIdle && !m_reloading && !m_egonOn && m_chargeStart < 0f && m_throwStart < 0f)
        {
            Anim(m_cur.idle, true);
            m_nextIdle = float.MaxValue;
        }
    }

    bool TakeClip(int n)
    {
        if (m_cur.HasClip)
        {
            int c = Clip(m_cur);
            if (c < n) return false;
            m_clip[m_cur.id] = c - n;
            return true;
        }
        if (!m_cur.UsesAmmo) return true;
        int a = Ammo(m_cur.ammo1);
        if (a < n) return false;
        m_ammo[m_cur.ammo1] = a - n;
        return true;
    }

    // Where the barrel of the gun in hand is: ahead of the eye, low and right.
    Vector3 Muzzle(Vector3 eye, Vector3 dir)
    {
        Vector3 right = Hl.Right(new Vector3(0f, m_p.Yaw, 0f));
        return eye + dir * 18f + right * 4f - new Vector3(0f, 0f, 4f);
    }

    void Empty()
    {
        Sound("weapons/357_cock1.wav", 0.8f);
        m_nextPrimary = m_nextSecondary = Now + 0.3f;
    }

    // A bullet weapon: |spread| radians, |kick| degrees of view punch.
    void Gun(int pellets, float spread, float damage, float rate, string sound, string anim, string emptyAnim, float kick)
    {
        if (!TakeClip(1)) { Empty(); return; }
        m_nextPrimary = m_nextSecondary = Now + rate;
        Anim(Clip(m_cur) == 0 && emptyAnim != null ? emptyAnim : anim);
        m_p.Kick(kick);
        Vector3 eye = m_p.EyePosition, dir = m_p.AimDir;
        BspCombat.Flash(Muzzle(eye, dir), dir, damage >= 30f ? 8f : 5f);
        BspCombat.FireBullets(eye, dir, pellets, spread, 8192f, damage, Me, BspDamage.Bullet, true);
        Sound(sound);
        BspCombat.Noise(eye, 1024f, Me);
        IdleLater();
    }

    void Swing()
    {
        Vector3 eye = m_p.EyePosition, dir = m_p.AimDir;
        BspTrace t = BspCombat.TraceAttack(eye, eye + dir * 48f, Me, false);
        if (t.fraction >= 1f)
        {
            // A swing is wider than a line: try a little around the crosshair.
            Vector3 right = Vector3.Cross(dir, new Vector3(0f, 0f, 1f));
            right = right.sqrMagnitude > 1e-4f ? right.normalized : new Vector3(1f, 0f, 0f);
            Vector3 up = Vector3.Cross(right, dir);
            foreach (Vector3 off in new[] { right * 0.25f, right * -0.25f, up * 0.2f, up * -0.25f })
            {
                BspTrace t2 = BspCombat.TraceAttack(eye, eye + (dir + off).normalized * 48f, Me, false);
                if (t2.fraction < 1f) { t = t2; break; }
            }
        }
        int n = m_swing++ % 3;
        if (t.fraction < 1f)
        {
            bool yellow;
            bool flesh = BspCombat.Bleeds(t.entity, out yellow);
            Anim(n == 0 ? "attack1" : n == 1 ? "attack2hit" : "attack3hit");
            BspCombat.Struck(t, dir, 10f, Me, BspDamage.Club, true);
            Sound(flesh ? "weapons/cbar_hitbod*3" : "weapons/cbar_hit1.wav|weapons/cbar_hit2.wav");
            m_nextPrimary = Now + 0.25f;
        }
        else
        {
            Anim(n == 0 ? "attack1miss" : n == 1 ? "attack2" : "attack3");
            Sound("weapons/cbar_miss1.wav");
            m_nextPrimary = Now + 0.5f;
        }
        IdleLater();
    }

    void LaunchGrenade()
    {
        if (Ammo("ARgrenades") <= 0) { Empty(); return; }
        m_ammo["ARgrenades"] = Ammo("ARgrenades") - 1;
        Anim("grenade");
        Sound("weapons/glauncher.wav|weapons/glauncher2.wav");
        m_p.Kick(10f);
        Vector3 dir = m_p.AimDir;
        BspProjectiles.Spawn(BspProjectile.Kind.ContactGrenade, m_p.EyePosition + dir * 16f, dir * 800f, Me, 100f);
        m_nextPrimary = m_nextSecondary = Now + 1f;
        IdleLater();
    }

    void Shotgun(bool both)
    {
        int need = both ? 2 : 1, c = Clip(m_cur);
        if (c < need)
        {
            if (c == 1) { Shotgun(false); return; }
            Reload();
            if (!m_reloading) Empty();
            return;
        }
        m_clip[m_cur.id] = c - need;
        Anim(both ? "shoot_big" : "shoot");
        Sound(both ? "weapons/dbarrel1.wav" : "weapons/sbarrel1.wav");
        m_p.Kick(both ? 10f : 5f);
        Vector3 eye = m_p.EyePosition;
        BspCombat.Flash(Muzzle(eye, m_p.AimDir), m_p.AimDir, both ? 10f : 8f);
        BspCombat.FireBullets(eye, m_p.AimDir, both ? 12 : 6, 0.08716f, 2048f, 5f, Me, BspDamage.Bullet, false);
        BspCombat.Noise(eye, 1024f, Me);
        m_nextPrimary = m_nextSecondary = Now + (both ? 1.5f : 0.75f);
        m_pumpAt = Now + (both ? 0.95f : 0.5f);
        IdleLater();
    }

    void Crossbow()
    {
        if (!TakeClip(1)) { Empty(); return; }
        Vector3 dir = m_p.AimDir;
        Anim(Clip(m_cur) > 0 ? "fire1" : "fire3");
        Sound("weapons/xbow_fire1.wav");
        m_p.Kick(2f);
        BspProjectiles.Spawn(BspProjectile.Kind.Bolt, m_p.EyePosition + dir * 2f - new Vector3(0f, 0f, 2f), dir * 2000f, Me, 50f);
        m_nextPrimary = Now + 0.75f;
        IdleLater();
    }

    void Rocket()
    {
        if (!TakeClip(1)) { Empty(); return; }
        Vector3 dir = m_p.AimDir;
        Vector3 right = Hl.Right(new Vector3(0f, m_p.Yaw, 0f));
        Vector3 src = m_p.EyePosition + dir * 16f + right * 8f - new Vector3(0f, 0f, 8f);
        var r = BspProjectiles.Spawn(BspProjectile.Kind.Rocket, src, dir * (250f + Mathf.Max(0f, Vector3.Dot(m_p.HlVelocity, dir))), Me, 100f);
        r.guided = laser;
        Anim("fire");
        Sound("weapons/rocketfire1.wav");
        m_p.Kick(5f);
        BspCombat.Noise(src, 1024f, Me);
        m_nextPrimary = Now + 1.5f;
        IdleLater();
    }

    // The RPG's red dot where the crosshair points.
    void Laser()
    {
        Vector3 eye = m_p.EyePosition;
        BspTrace t = BspCombat.TraceAttack(eye, eye + m_p.AimDir * 8192f, Me, false);
        LaserPoint = t.endPos;
        LaserShowing = true;
        Vector3 n = t.fraction < 1f ? t.normal : -m_p.AimDir;
        Vector3 a = Vector3.Cross(n, new Vector3(0f, 0f, 1f));
        if (a.sqrMagnitude < 1e-4f) a = new Vector3(1f, 0f, 0f);
        a = a.normalized * 3f;
        Vector3 b = Vector3.Cross(n, a).normalized * 3f;
        Vector3 p = t.endPos + n;
        var red = new Color(1f, 0.1f, 0.05f, 1f);
        BspCombat.Beam(p - a, p + a, red, 3f, 0f);
        BspCombat.Beam(p - b, p + b, red, 3f, 0f);
    }

    void Gauss(bool attack1, bool attack2, float now)
    {
        if (m_chargeStart >= 0f)
        {
            // Charging: a unit of uranium every 0.3 seconds, full in 4.
            float held = now - m_chargeStart;
            if (held < 4f && now >= m_nextChargeAmmo && Ammo("uranium") > 0)
            {
                m_ammo["uranium"] = Ammo("uranium") - 1;
                m_nextChargeAmmo = now + 0.3f;
            }
            if (held > 10f)
            {
                // Held too long: it discharges into the player.
                m_chargeStart = -1f;
                Sound("weapons/electro4.wav");
                m_p.TakeDamage(50f, Me, BspDamage.Shock, Vector3.zero);
                Anim(m_cur.idle, true);
                m_nextPrimary = m_nextSecondary = now + 1f;
                return;
            }
            m_nextIdle = float.MaxValue;
            if (attack2) { if (now >= m_nextChargeAmmo - 0.25f) Anim("spin", true); return; }
            float dmg = Mathf.Max(20f, 200f * Mathf.Clamp01(held / 4f));
            m_chargeStart = -1f;
            GaussShot(dmg, true);
            // The recoil shoves the player back along the ground.
            Vector3 v = m_p.HlVelocity, push = m_p.AimDir * dmg * 5f;
            m_p.HlVelocity = new Vector3(v.x - push.x, v.y - push.y, v.z);
            m_nextPrimary = m_nextSecondary = now + 1f;
            return;
        }
        if (attack1 && now >= m_nextPrimary)
        {
            if (Ammo("uranium") < 2) { Empty(); return; }
            m_ammo["uranium"] = Ammo("uranium") - 2;
            GaussShot(20f, false);
            m_nextPrimary = m_nextSecondary = now + 0.2f;
            return;
        }
        if (attack2 && now >= m_nextSecondary && Ammo("uranium") > 0)
        {
            m_chargeStart = now;
            m_nextChargeAmmo = now;
            Anim("spinup");
            Sound("ambience/pulsemachine.wav", 0.4f);
        }
    }

    void GaussShot(float dmg, bool charged)
    {
        Anim(charged ? "fire" : "fire2");
        Sound("weapons/gauss2.wav");
        m_p.Kick(charged ? 4f : 1.5f);
        Vector3 eye = m_p.EyePosition, dir = m_p.AimDir;
        Vector3 from = eye + dir * 8f + Hl.Right(new Vector3(0f, m_p.Yaw, 0f)) * 2f - new Vector3(0f, 0f, 2f);
        Color c = charged ? new Color(1f, 1f, 1f, 0.9f) : new Color(1f, 0.55f, 0.1f, 0.9f);
        for (int bounce = 0; bounce < 3 && dmg > 5f; ++bounce)
        {
            BspTrace t = BspCombat.TraceAttack(eye, eye + dir * 8192f, Me, false);
            BspCombat.Beam(from, t.endPos, c, charged ? 4f : 2f, 0.15f);
            if (t.fraction >= 1f) break;
            BspCombat.Struck(t, dir, dmg, Me, BspDamage.Energy, true);
            Vector3 mn, mx;
            if (t.entity != null && BspCombat.BoxOf(t.entity, out mn, out mx)) break;
            // A glancing hit reflects off the wall.
            float dot = -Vector3.Dot(dir, t.normal);
            if (dot > 0.5f) break;
            dir = Vector3.Reflect(dir, t.normal).normalized;
            eye = from = t.endPos + t.normal;
            dmg *= 1f - dot;
        }
        BspCombat.Noise(eye, 1024f, Me);
        IdleLater();
    }

    void Egon(bool attack1, float now)
    {
        if (!attack1 || Ammo("uranium") <= 0)
        {
            if (m_egonOn) EgonOff();
            return;
        }
        if (!m_egonOn)
        {
            m_egonOn = true;
            Anim("fire1");
            Sound("weapons/egon_windup2.wav");
            m_egonSoundAt = now + 0.9f;
            m_egonNextAmmo = now + 0.2f;
            m_egonNextDamage = now;
        }
        Vector3 eye = m_p.EyePosition, dir = m_p.AimDir;
        BspTrace t = BspCombat.TraceAttack(eye, eye + dir * 2048f, Me, false);
        Vector3 from = eye + dir * 10f + Hl.Right(new Vector3(0f, m_p.Yaw, 0f)) * 3f - new Vector3(0f, 0f, 3f);
        BspCombat.Beam(from, t.endPos, new Color(0.45f, 0.65f, 1f, 0.9f), 6f, 0f, 4f);
        BspCombat.Beam(from, t.endPos, new Color(1f, 1f, 1f, 0.75f), 2f, 0f, 1.5f);
        if (now >= m_egonNextDamage)
        {
            m_egonNextDamage = now + 0.1f;
            if (t.fraction < 1f) BspCombat.Struck(t, dir, 12f, Me, BspDamage.Energy, true);
            BspCombat.Noise(eye, 800f, Me);
        }
        if (now >= m_egonNextAmmo)
        {
            m_egonNextAmmo = now + 0.2f;
            m_ammo["uranium"] = Ammo("uranium") - 1;
        }
        if (now >= m_egonSoundAt)
        {
            m_egonSoundAt = now + 1.4f;
            Sound("weapons/egon_run3.wav", 0.6f);
            Anim(Elintria.Random.value < 0.5f ? "fire3" : "fire4", true);
        }
        m_nextIdle = float.MaxValue;
    }

    void EgonOff()
    {
        m_egonOn = false;
        Sound("weapons/egon_off1.wav");
        if (m_cur != null) Anim(m_cur.idle, true);
    }

    void Hornet(bool fast)
    {
        if (Ammo("Hornets") <= 0) { m_nextPrimary = m_nextSecondary = Now + 0.5f; return; }
        m_ammo["Hornets"] = Ammo("Hornets") - 1;
        Vector3 dir = m_p.AimDir;
        Vector3 src = m_p.EyePosition + dir * 16f + Hl.Right(new Vector3(0f, m_p.Yaw, 0f)) * 8f - new Vector3(0f, 0f, 12f);
        var h = BspProjectiles.Spawn(BspProjectile.Kind.Hornet, src, dir * (fast ? 1200f : 600f), Me, 7f);
        h.homing = !fast;
        Anim("Shoot");
        Sound("agrunt/ag_fire*3");
        m_p.Kick(1f);
        m_hornetRegenAt = Now + 0.5f;
        m_nextPrimary = m_nextSecondary = Now + (fast ? 0.1f : 0.25f);
        IdleLater();
    }

    void RegenHornets(float now, bool firing)
    {
        if (!Has("weapon_hornetgun")) return;
        if (firing && m_cur != null && m_cur.id == "weapon_hornetgun") { m_hornetRegenAt = Mathf.Max(m_hornetRegenAt, now + 0.5f); return; }
        if (now >= m_hornetRegenAt && Ammo("Hornets") < 8)
        {
            m_ammo["Hornets"] = Ammo("Hornets") + 1;
            m_hornetRegenAt = now + 0.5f;
        }
    }

    // Hold to pull the pin (the fuse is lit then: three seconds), let go to throw.
    void Grenade(bool held, float now)
    {
        if (m_throwStart < 0f)
        {
            if (held && now >= m_nextPrimary && Ammo("Hand Grenade") > 0)
            {
                m_throwStart = now;
                Anim("pinpull");
                m_nextIdle = float.MaxValue;
            }
            return;
        }
        if (held || now < m_throwStart + 0.5f) return;
        // The game's throw: aimed a little above the crosshair, faster the higher.
        float pitch = m_p.Pitch;
        float p = pitch < 0f ? -10f + pitch * (80f / 90f) : -10f + pitch * (100f / 90f);
        float vel = Mathf.Min(500f, (90f - p) * 4f);
        Vector3 dir = Hl.Forward(new Vector3(p, m_p.Yaw, 0f));
        var g = BspProjectiles.Spawn(BspProjectile.Kind.Grenade, m_p.EyePosition + dir * 16f, dir * vel + m_p.HlVelocity, Me, 100f);
        g.fuse = now + Mathf.Max(0f, 3f - (now - m_throwStart));
        m_ammo["Hand Grenade"] = Ammo("Hand Grenade") - 1;
        Anim(vel < 500f ? "throw1" : "throw2");
        m_throwStart = -1f;
        m_nextPrimary = now + 0.5f;
        IdleLater(0.6f);
        if (Ammo("Hand Grenade") <= 0) m_retireAt = now + 0.5f;
    }

    // Throw a charge; with charges out, the radio sets them all off (secondary
    // throws another instead).
    void Satchel(bool another)
    {
        float now = Now;
        if (now < m_nextPrimary) return;
        if (!another && BspProjectiles.Count(BspProjectile.Kind.Satchel, Me) > 0)
        {
            Anim("fire");
            BspProjectiles.Detonate(Me);
            m_nextPrimary = now + 0.5f;
            m_retireAt = now + 0.5f;
            IdleLater();
            return;
        }
        if (Ammo("Satchel Charge") <= 0) return;
        m_ammo["Satchel Charge"] = Ammo("Satchel Charge") - 1;
        Vector3 dir = m_p.AimDir;
        BspProjectiles.Spawn(BspProjectile.Kind.Satchel, m_p.HlOrigin + dir * 16f, dir * 274f + m_p.HlVelocity, Me, 150f);
        Anim("drop");
        m_nextPrimary = now + 1f;
        IdleLater();
    }

    // On the wall the crosshair is on, within reach.
    void Tripmine()
    {
        var w = BspWorld.Instance;
        if (Ammo("Trip Mine") <= 0 || w == null) return;
        Vector3 eye = m_p.EyePosition, dir = m_p.AimDir;
        BspTrace t = w.Trace(eye, eye + dir * 128f, 0, Me);
        if (t.fraction >= 1f || t.startSolid) { m_nextPrimary = Now + 0.2f; return; }
        m_ammo["Trip Mine"] = Ammo("Trip Mine") - 1;
        var mine = BspProjectiles.Spawn(BspProjectile.Kind.Tripmine, t.endPos + t.normal * 8f, Vector3.zero, Me, 150f);
        mine.normal = t.normal;
        mine.stuckTo = t.entity;
        BspProjectiles.Place(mine);
        Anim("place");
        Sound("weapons/mine_deploy.wav");
        m_nextPrimary = Now + 0.3f;
        IdleLater();
        if (Ammo("Trip Mine") <= 0) m_retireAt = Now + 0.4f;
    }

    void Snark()
    {
        if (Ammo("Snarks") <= 0) return;
        Vector3 dir = m_p.AimDir;
        BspProjectiles.Spawn(BspProjectile.Kind.Snark, m_p.HlOrigin + dir * 20f, dir * 200f + m_p.HlVelocity, Me, 10f);
        m_ammo["Snarks"] = Ammo("Snarks") - 1;
        Anim("throw");
        Sound("squeek/sqk_hunt2.wav|squeek/sqk_hunt3.wav");
        m_nextPrimary = Now + 0.3f;
        IdleLater();
        if (Ammo("Snarks") <= 0) m_retireAt = Now + 0.4f;
    }

    // ── Reloading ────────────────────────────────────────────────────────────
    public void Reload()
    {
        if (m_cur == null || !m_cur.HasClip || m_reloading || Now < m_ready) return;
        int c = Clip(m_cur), reserve = Ammo(m_cur.ammo1);
        if (c >= m_cur.clip || reserve <= 0) return;
        float now = Now;
        m_reloading = true;
        m_nextIdle = float.MaxValue;
        switch (m_cur.id)
        {
            case "weapon_shotgun":
                Anim("start_reload");
                m_reloadAt = now + 0.6f;
                return;
            case "weapon_9mmhandgun":
                Anim(c == 0 ? "reload_noshot" : "reload");
                Sound("items/9mmclip2.wav");
                m_reloadAt = now + 1.5f;
                break;
            case "weapon_357":
                Anim("reload");
                Sound("weapons/357_reload1.wav");
                m_reloadAt = now + 2f;
                break;
            case "weapon_9mmAR":
                Anim("reload");
                Sound("items/cliprelease1.wav");
                m_reloadAt = now + 1.5f;
                break;
            case "weapon_crossbow":
                Anim("reload");
                Sound("weapons/xbow_reload1.wav");
                m_reloadAt = now + 4.5f;
                break;
            default:
                Anim("reload");
                m_reloadAt = now + 2f;
                break;
        }
    }

    void ReloadThink(float now, bool fire)
    {
        if (now < m_reloadAt) return;
        int c = Clip(m_cur), reserve = Ammo(m_cur.ammo1);
        if (m_cur.id == "weapon_shotgun")
        {
            // A shell at a time, until full, out of shells, or the trigger
            // is pulled with something to fire.
            if (c < m_cur.clip && reserve > 0 && !(fire && c > 0))
            {
                Anim("reload");
                Sound("weapons/reload1.wav|weapons/reload3.wav", 0.8f);
                m_clip[m_cur.id] = c + 1;
                m_ammo[m_cur.ammo1] = reserve - 1;
                m_reloadAt = now + 0.5f;
                return;
            }
            Anim("pump");
            Sound("weapons/scock1.wav", 0.8f);
            m_reloading = false;
            m_nextPrimary = m_nextSecondary = now + 0.5f;
            IdleLater();
            return;
        }
        int take = Math.Min(m_cur.clip - c, reserve);
        m_clip[m_cur.id] = c + take;
        m_ammo[m_cur.ammo1] = reserve - take;
        m_reloading = false;
        if (m_cur.id == "weapon_9mmAR") Sound("items/clipinsert1.wav");
        else if (m_cur.id == "weapon_9mmhandgun") Sound("items/9mmclip1.wav");
        Anim(m_cur.idle, true);
        m_nextIdle = float.MaxValue;
    }

    // ── For the HUD, tests and level changes ─────────────────────────────────
    /// <summary>"MP5    23 | 150    2 grenades" for HL_Ammo.</summary>
    public string HudText()
    {
        if (m_cur == null) return "";
        BspWeaponDef w = m_cur;
        string s = w.label.ToUpperInvariant();
        if (w.HasClip) s += "     " + Clip(w) + "  |  " + Ammo(w.ammo1);
        else if (w.UsesAmmo) s += "     " + Ammo(w.ammo1);
        if (w.ammo2 != null) s += "     " + Ammo(w.ammo2) + " GREN";
        if (m_reloading) s += "   RELOADING";
        if (w.id == "weapon_rpg" && !laser) s += "   LASER OFF";
        if (m_chargeStart >= 0f) s += "   CHARGE " + Mathf.RoundToInt(Mathf.Clamp01((Now - m_chargeStart) / 4f) * 100f) + "%";
        return s;
    }

    /// <summary>"weapon_9mmAR clip 23 ammo 150 (9mm) +2 ARgrenades" for bsp.player.where.</summary>
    public string Describe()
    {
        if (m_cur == null) return "weapon -";
        return "weapon " + m_cur.id + (m_cur.HasClip ? " clip " + Clip(m_cur) : "") +
               (m_cur.UsesAmmo ? " ammo " + Ammo(m_cur.ammo1) + " (" + m_cur.ammo1 + ")" : "") +
               (m_cur.ammo2 != null ? " +" + Ammo(m_cur.ammo2) + " " + m_cur.ammo2 : "") + (m_reloading ? " reloading" : "") +
               " carried " + m_owned.Count;
    }

    /// <summary>The carried weapons and ammo, for a level change.</summary>
    public string Save()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("cur=").Append(m_cur != null ? m_cur.id : "").Append(";w=");
        foreach (BspWeaponDef w in m_owned) sb.Append(w.id).Append(':').Append(Clip(w)).Append(',');
        sb.Append(";a=");
        foreach (var kv in m_ammo) sb.Append(kv.Key).Append(':').Append(kv.Value).Append(',');
        return sb.ToString();
    }

    public void Load(string s)
    {
        if (string.IsNullOrEmpty(s)) return;
        Strip();
        string cur = null;
        foreach (string part in s.Split(';'))
        {
            int eq = part.IndexOf('=');
            if (eq < 0) continue;
            string k = part.Substring(0, eq), v = part.Substring(eq + 1);
            if (k == "cur") cur = v;
            foreach (string item in v.Split(','))
            {
                int colon = item.LastIndexOf(':');
                if (colon <= 0) continue;
                string name = item.Substring(0, colon);
                int n = Hl.ParseInt(item.Substring(colon + 1), 0);
                if (k == "w")
                {
                    BspWeaponDef w = BspWeaponTable.Find(name);
                    if (w == null || m_owned.Contains(w)) continue;
                    m_owned.Add(w);
                    if (w.HasClip) m_clip[w.id] = Math.Min(w.clip, n);
                }
                else if (k == "a" && BspWeaponTable.MaxAmmo(name) > 0) m_ammo[name] = Math.Min(n, BspWeaponTable.MaxAmmo(name));
            }
        }
        if (!Select(cur)) SelectBest();
    }
}

// ═════════════════════════════════════════════════════════════════════════════
//  Projectiles
// ═════════════════════════════════════════════════════════════════════════════
public sealed class BspProjectile
{
    public enum Kind { Grenade, ContactGrenade, Rocket, Bolt, Satchel, Tripmine, Hornet, Snark, Spit, Ball }
    public Kind kind;
    public Vector3 pos, vel, normal, beamEnd;
    public BspEntity owner, target, stuckTo;
    public float damage, born, fuse = -1f, armAt, nextThink, nextBite;
    public bool alive = true, guided, homing, stuck, armed, resting;
    public GameObject go;
}

public static class BspProjectiles
{
    static readonly List<BspProjectile> s_live = new List<BspProjectile>();
    static readonly HashSet<GameObject> s_busy = new HashSet<GameObject>();
    static Dictionary<string, List<GameObject>> s_pool;

    public static IReadOnlyList<BspProjectile> Live => s_live;

    /// <summary>Forgets the last map's (BspWorld calls it when a map starts).</summary>
    public static void Reset()
    {
        s_live.Clear();
        s_busy.Clear();
        s_pool = null;
    }

    // The importer's pool: "BSP Projectiles" with children "BSP Grenade 1"...
    static void LoadPool()
    {
        s_pool = new Dictionary<string, List<GameObject>>(StringComparer.OrdinalIgnoreCase);
        GameObject root = GameObject.Find("BSP Projectiles");
        if (root == null) return;
        Transform t = root.transform;
        for (int i = 0; i < t.childCount; ++i)
        {
            GameObject g = t.GetChild(i).gameObject;
            string n = g != null ? g.name : "";
            int sp = n.LastIndexOf(' ');
            if (!n.StartsWith("BSP ", StringComparison.Ordinal) || sp <= 4) continue;
            string kind = n.Substring(4, sp - 4);
            List<GameObject> l;
            if (!s_pool.TryGetValue(kind, out l)) s_pool[kind] = l = new List<GameObject>();
            l.Add(g);
            if (g.activeSelf) g.SetActive(false);
        }
    }

    /// <summary>A free pooled model of |kind| ("Grenade", "Drop"...), or null.</summary>
    public static GameObject Take(string kind)
    {
        if (kind == null) return null;
        if (s_pool == null) LoadPool();
        List<GameObject> l;
        if (!s_pool.TryGetValue(kind, out l)) return null;
        foreach (GameObject g in l)
            if (!s_busy.Contains(g)) { s_busy.Add(g); return g; }
        return null;
    }

    public static void Give(GameObject g)
    {
        if (g == null) return;
        s_busy.Remove(g);
        if (g.activeSelf) g.SetActive(false);
    }

    static string PoolName(BspProjectile.Kind k)
    {
        switch (k)
        {
            case BspProjectile.Kind.Grenade: return "Grenade";
            case BspProjectile.Kind.ContactGrenade: return "ARGrenade";
            case BspProjectile.Kind.Rocket: return "Rocket";
            case BspProjectile.Kind.Bolt: return "Bolt";
            case BspProjectile.Kind.Satchel: return "Satchel";
            case BspProjectile.Kind.Tripmine: return "Tripmine";
            case BspProjectile.Kind.Hornet: return "Hornet";
            case BspProjectile.Kind.Snark: return "Snark";
            default: return null;
        }
    }

    public static BspProjectile Spawn(BspProjectile.Kind kind, Vector3 pos, Vector3 vel, BspEntity owner, float damage)
    {
        float now = Time.time;
        var p = new BspProjectile { kind = kind, pos = pos, vel = vel, owner = owner, damage = damage, born = now };
        switch (kind)
        {
            case BspProjectile.Kind.Grenade: p.fuse = now + 3f; break;
            case BspProjectile.Kind.ContactGrenade: p.fuse = now + 10f; break;
            case BspProjectile.Kind.Rocket: p.fuse = now + 15f; break;
            case BspProjectile.Kind.Bolt: p.fuse = now + 10f; break;
            case BspProjectile.Kind.Hornet: p.fuse = now + 4f; break;
            case BspProjectile.Kind.Snark: p.fuse = now + 15f; break;
            case BspProjectile.Kind.Spit: p.fuse = now + 3f; break;
            case BspProjectile.Kind.Ball: p.fuse = now + 5f; break;
            case BspProjectile.Kind.Tripmine:
                p.armAt = now + 2.5f;
                BspCombat.Sound("weapons/mine_charge.wav", pos, 0.6f);
                break;
        }
        p.go = Take(PoolName(kind) ?? "");
        if (p.go == null && kind == BspProjectile.Kind.ContactGrenade) p.go = Take("Grenade");
        if (p.go != null) { p.go.SetActive(true); Place(p); }
        s_live.Add(p);
        if (s_live.Count > 96) Finish(s_live[0], 0);
        return p;
    }

    /// <summary>A monster's shot: bullsquid spit, a controller's energy ball,
    /// an alien grunt's hornet.</summary>
    public static BspProjectile MonsterShot(string what, Vector3 src, Vector3 dir, BspEntity owner, float damage, BspEntity target)
    {
        switch (what)
        {
            case "spit":
            {
                // Lobbed to land on the target.
                Vector3 d = (target != null ? BspCombat.Centre(target) : src + dir * 512f) - src;
                float t = Mathf.Max(0.1f, d.magnitude / 900f);
                Vector3 v = d / t;
                v.z += 0.5f * 400f * t;
                return Spawn(BspProjectile.Kind.Spit, src, v, owner, damage);
            }
            case "hornet":
            {
                var h = Spawn(BspProjectile.Kind.Hornet, src, dir * 500f, owner, damage);
                h.homing = true;
                h.target = target;
                return h;
            }
            case "ball":
            {
                var b = Spawn(BspProjectile.Kind.Ball, src, dir * 400f, owner, damage);
                b.homing = true;
                b.target = target;
                return b;
            }
        }
        return null;
    }

    public static int Count(BspProjectile.Kind kind, BspEntity owner)
    {
        int n = 0;
        foreach (BspProjectile p in s_live) if (p.alive && p.kind == kind && p.owner == owner) ++n;
        return n;
    }

    /// <summary>Sets off every satchel charge |owner| has out.</summary>
    public static void Detonate(BspEntity owner)
    {
        foreach (BspProjectile p in s_live.ToArray())
            if (p.alive && p.kind == BspProjectile.Kind.Satchel && p.owner == owner) Explode(p);
    }

    /// <summary>Flies everything a frame. BspWorld calls it every frame.</summary>
    public static void Tick(float dt)
    {
        if (dt <= 0f) return;
        foreach (BspProjectile p in s_live.ToArray())
            if (p.alive) Think(p, Mathf.Min(dt, 0.05f));
        for (int i = s_live.Count - 1; i >= 0; --i)
            if (!s_live[i].alive) { Give(s_live[i].go); s_live.RemoveAt(i); }
    }

    static void Finish(BspProjectile p, int how)
    {
        p.alive = false;
    }

    static float Gravity(BspProjectile.Kind k)
    {
        switch (k)
        {
            case BspProjectile.Kind.Grenade: case BspProjectile.Kind.ContactGrenade: case BspProjectile.Kind.Satchel: case BspProjectile.Kind.Spit:
                return 0.5f;
            case BspProjectile.Kind.Snark:
                return 1f;
            default:
                return 0f;
        }
    }

    static void Think(BspProjectile p, float dt)
    {
        float now = Time.time;
        var w = BspWorld.Instance;
        if (w == null) { p.alive = false; return; }
        if (p.fuse > 0f && now >= p.fuse)
        {
            switch (p.kind)
            {
                case BspProjectile.Kind.Grenade: case BspProjectile.Kind.ContactGrenade: case BspProjectile.Kind.Rocket:
                case BspProjectile.Kind.Satchel: case BspProjectile.Kind.Tripmine:
                    Explode(p);
                    return;
                case BspProjectile.Kind.Snark:
                    Pop(p);
                    return;
                default:
                    p.alive = false;
                    return;
            }
        }
        switch (p.kind)
        {
            case BspProjectile.Kind.Tripmine: MineThink(p); return;
            case BspProjectile.Kind.Rocket: RocketThink(p, dt); break;
            case BspProjectile.Kind.Hornet: case BspProjectile.Kind.Ball: Home(p, dt); break;
            case BspProjectile.Kind.Snark: SnarkThink(p); break;
        }
        if (p.stuck) return;
        p.vel.z -= 800f * Gravity(p.kind) * dt;
        if (p.resting && p.vel.sqrMagnitude < 2500f) { p.vel = Vector3.zero; return; }
        Vector3 next = p.pos + p.vel * dt;
        // A snark turns on its thrower after a while; everything else flies
        // clear of whoever fired it.
        bool hitsOwner = p.kind == BspProjectile.Kind.Snark && now - p.born > 2f;
        BspTrace t = BspCombat.TraceAttack(p.pos, next, hitsOwner ? null : p.owner, true);
        Vector3 dir = p.vel.sqrMagnitude > 1e-4f ? p.vel.normalized : new Vector3(0f, 0f, -1f);
        if (t.fraction < 1f || t.startSolid)
        {
            p.pos = t.endPos;
            Hit(p, t, dir);
            if (p.alive) Place(p);
            return;
        }
        p.pos = next;
        p.resting = false;
        Trail(p, dir);
        Place(p);
    }

    static void Hit(BspProjectile p, BspTrace t, Vector3 dir)
    {
        bool yellow = false;
        bool body = t.entity != null && BspCombat.Bleeds(t.entity, out yellow);
        switch (p.kind)
        {
            case BspProjectile.Kind.ContactGrenade:
            case BspProjectile.Kind.Rocket:
                p.pos = t.endPos + t.normal * 2f;
                Explode(p);
                return;
            case BspProjectile.Kind.Bolt:
                BspCombat.Struck(t, dir, p.damage, p.owner, BspDamage.Bullet, true);
                if (body) { BspCombat.Sound("weapons/xbow_hitbod1.wav|weapons/xbow_hitbod2.wav", t.endPos); p.alive = false; return; }
                // Into the wall: it sticks there a while.
                BspCombat.Sound("weapons/xbow_hit1.wav", t.endPos);
                p.stuck = true;
                p.fuse = Time.time + 10f;
                return;
            case BspProjectile.Kind.Hornet:
            case BspProjectile.Kind.Ball:
            case BspProjectile.Kind.Spit:
                if (t.entity != null)
                    BspCombat.Damage(t.entity, p.damage, p.owner, dir,
                                     p.kind == BspProjectile.Kind.Spit ? BspDamage.Acid : p.kind == BspProjectile.Kind.Ball ? BspDamage.Shock : BspDamage.Bullet);
                if (body) BspEffects.Blood(t.endPos, -dir, yellow, 6);
                else BspEffects.Impact(t.endPos, t.normal);
                BspCombat.Sound(p.kind == BspProjectile.Kind.Hornet ? "hornet/ag_hornethit*3" :
                                p.kind == BspProjectile.Kind.Spit ? "bullchicken/bc_spithit1.wav|bullchicken/bc_spithit2.wav" : "weapons/electro4.wav", t.endPos, 0.7f);
                p.alive = false;
                return;
            default:
            {
                // Grenades, satchels and snarks bounce, roll and come to rest.
                float speed = p.vel.magnitude;
                p.vel = Vector3.Reflect(p.vel, t.normal) * 0.55f;
                p.pos = t.endPos + t.normal * 0.5f;
                if (t.normal.z > 0.7f)
                {
                    p.vel.x *= 0.8f;
                    p.vel.y *= 0.8f;
                    if (p.vel.magnitude < 50f) { p.vel = Vector3.zero; p.resting = true; }
                }
                if (speed > 80f)
                {
                    if (p.kind == BspProjectile.Kind.Grenade || p.kind == BspProjectile.Kind.ContactGrenade) BspCombat.Sound("weapons/grenade_hit*3", p.pos, 0.6f);
                    else if (p.kind == BspProjectile.Kind.Satchel) BspCombat.Sound("weapons/g_bounce*5", p.pos, 0.6f);
                }
                return;
            }
        }
    }

    static void Explode(BspProjectile p)
    {
        if (!p.alive) return;
        p.alive = false;
        BspCombat.Explode(p.pos + new Vector3(0f, 0f, 2f), p.damage, p.owner);
        // Charges and mines close by go off too.
        foreach (BspProjectile o in s_live)
            if (o.alive && o != p && (o.kind == BspProjectile.Kind.Satchel || o.kind == BspProjectile.Kind.Tripmine || o.kind == BspProjectile.Kind.Grenade) &&
                (o.pos - p.pos).magnitude < p.damage * 1.5f)
                o.fuse = Time.time + 0.1f;
    }

    static void Pop(BspProjectile p)
    {
        p.alive = false;
        BspCombat.Sound("squeek/sqk_blast1.wav", p.pos);
        BspEffects.Blood(p.pos, new Vector3(0f, 0f, 1f), true, 14);
        BspCombat.RadiusDamage(p.pos, 5f, 32f, p.owner, BspDamage.Acid);
    }

    // Speeds up to 2000 after the motor lights, and with the laser on turns
    // toward the dot.
    static void RocketThink(BspProjectile p, float dt)
    {
        float now = Time.time;
        if (now < p.born + 0.4f) return;
        Vector3 dir = p.vel.normalized;
        float speed = Mathf.Min(2000f, p.vel.magnitude + 1500f * dt);
        var pl = BspWorld.Instance != null ? BspWorld.Instance.player : null;
        if (p.guided && pl != null && p.owner == pl.Entity && pl.Weapons != null && pl.Weapons.LaserShowing)
        {
            Vector3 to = pl.Weapons.LaserPoint - p.pos;
            if (to.sqrMagnitude > 1f) dir = (dir + to.normalized * Mathf.Min(1f, 4f * dt)).normalized;
        }
        p.vel = dir * speed;
    }

    // Hornets and energy balls turn toward their target (a hornet the player
    // fires finds the nearest hostile monster ahead of it).
    static void Home(BspProjectile p, float dt)
    {
        if (!p.homing) return;
        var w = BspWorld.Instance;
        if ((p.target == null || p.target.killed) && w != null && Time.time >= p.nextThink)
        {
            p.nextThink = Time.time + 0.25f;
            Vector3 fwd = p.vel.normalized;
            float best = 768f;
            foreach (BspEntity e in w.Shootables)
            {
                var n = e.behaviour as BspNpc;
                if (n == null || e == p.owner || !n.Alive || !n.Present || n.Info.relation != BspRelation.Hostile) continue;
                Vector3 to = BspCombat.Centre(e) - p.pos;
                float d = to.magnitude;
                if (d >= best || Vector3.Dot(to / Mathf.Max(d, 0.01f), fwd) < 0.3f) continue;
                best = d;
                p.target = e;
            }
        }
        if (p.target == null) return;
        Vector3 want = BspCombat.Centre(p.target) - p.pos;
        if (want.sqrMagnitude < 1f) return;
        float speed = p.vel.magnitude;
        Vector3 dir = (p.vel.normalized + want.normalized * Mathf.Min(1f, 3f * dt)).normalized;
        p.vel = dir * speed;
    }

    // Snarks hop at whatever is nearest - after a while that includes whoever threw them.
    static void SnarkThink(BspProjectile p)
    {
        float now = Time.time;
        var w = BspWorld.Instance;
        if (w == null) return;
        if (now >= p.nextThink)
        {
            p.nextThink = now + 0.5f;
            BspEntity best = null;
            float bd = 512f;
            foreach (BspEntity e in w.Shootables)
            {
                var n = e.behaviour as BspNpc;
                if (n == null || e == p.owner || !n.Alive || !n.Present) continue;
                float d = (BspCombat.Centre(e) - p.pos).magnitude;
                if (d < bd) { bd = d; best = e; }
            }
            var pl = w.player;
            if (best == null && pl != null && pl.Alive && now - p.born > 3f && (pl.HlOrigin - p.pos).magnitude < 512f) best = pl.Entity;
            p.target = best;
            if (p.target != null && p.resting)
            {
                Vector3 d = BspCombat.Centre(p.target) - p.pos;
                d.z = 0f;
                p.vel = (d.sqrMagnitude > 1f ? d.normalized : Vector3.zero) * 300f + new Vector3(0f, 0f, 200f);
                p.resting = false;
                BspCombat.Sound("squeek/sqk_hunt*3", p.pos, 0.6f);
            }
        }
        if (p.target == null || now < p.nextBite) return;
        Vector3 mn, mx;
        if (!BspCombat.BoxOf(p.target, out mn, out mx)) return;
        const float r = 10f;
        if (p.pos.x > mn.x - r && p.pos.x < mx.x + r && p.pos.y > mn.y - r && p.pos.y < mx.y + r && p.pos.z > mn.z - r && p.pos.z < mx.z + r)
        {
            p.nextBite = now + 0.5f;
            Vector3 dir = (BspCombat.Centre(p.target) - p.pos).normalized;
            BspCombat.Damage(p.target, p.damage, p.owner, dir, BspDamage.Slash);
            bool yellow;
            if (BspCombat.Bleeds(p.target, out yellow)) BspEffects.Blood(p.pos, -dir, yellow, 6);
            BspCombat.Sound("squeek/sqk_deploy1.wav", p.pos, 0.7f);
            p.vel = -dir * 150f + new Vector3(0f, 0f, 150f);
            p.resting = false;
        }
    }

    // A placed mine: armed after 2.5 seconds, its beam across to the far
    // wall; anyone (or anything) breaking the beam sets it off.
    static void MineThink(BspProjectile p)
    {
        var w = BspWorld.Instance;
        if (!p.armed)
        {
            if (Time.time < p.armAt) return;
            p.armed = true;
            BspTrace t = w.Trace(p.pos, p.pos + p.normal * 2048f, 0, null);
            p.beamEnd = t.endPos;
            BspCombat.Sound("weapons/mine_activate.wav", p.pos, 0.5f);
            return;
        }
        if (p.stuckTo != null && p.stuckTo.killed) { Explode(p); return; }
        BspCombat.Beam(p.pos, p.beamEnd, new Color(0f, 0.85f, 0.8f, 0.55f), 1.5f, 0f);
        if (BspCombat.BeamBlocker(p.pos + p.normal * 2f, p.beamEnd, null) != null) Explode(p);
    }

    static void Trail(BspProjectile p, Vector3 dir)
    {
        switch (p.kind)
        {
            case BspProjectile.Kind.Rocket:
                if (Time.time >= p.born + 0.4f) BspCombat.Beam(p.pos - dir * 32f, p.pos, new Color(1f, 0.7f, 0.3f, 0.8f), 3f, 0.1f);
                break;
            case BspProjectile.Kind.Spit:
                BspCombat.Beam(p.pos - dir * 12f, p.pos, new Color(0.55f, 0.85f, 0.2f, 1f), 5f, 0f);
                break;
            case BspProjectile.Kind.Ball:
                BspCombat.Beam(p.pos - dir * 10f, p.pos + dir * 4f, new Color(1f, 0.55f, 0.9f, 1f), 7f, 0f, 3f);
                break;
            case BspProjectile.Kind.Hornet:
                BspCombat.Beam(p.pos - dir * 16f, p.pos, new Color(1f, 0.8f, 0.2f, 0.6f), 1.5f, 0f);
                break;
        }
    }

    /// <summary>Moves a projectile's model to where it is, nose first.</summary>
    public static void Place(BspProjectile p)
    {
        if (p.go == null) return;
        p.go.transform.position = Hl.ToScene(p.pos);
        Vector3 d = p.kind == BspProjectile.Kind.Tripmine ? p.normal : p.vel;
        if (d.sqrMagnitude < 1e-4f) return;
        switch (p.kind)
        {
            case BspProjectile.Kind.Rocket: case BspProjectile.Kind.Bolt: case BspProjectile.Kind.Hornet: case BspProjectile.Kind.Tripmine:
                p.go.transform.rotation = Hl.ModelRotation(Hl.PitchOf(d), Hl.YawOf(d));
                break;
            default:
                if (d.x * d.x + d.y * d.y > 1f) p.go.transform.rotation = Hl.ModelRotation(Hl.YawOf(d));
                break;
        }
    }
}

// ═════════════════════════════════════════════════════════════════════════════
//  Dropped items: a dead soldier's gun, what a broken crate held
// ═════════════════════════════════════════════════════════════════════════════
public static class BspDrops
{
    sealed class Item { public Vector3 pos; public string cls; public GameObject go; }
    static readonly List<Item> s_items = new List<Item>();

    public static void Reset() { s_items.Clear(); }

    /// <summary>Leaves |cls| (an item, weapon or ammo class) on the floor below |hl|.</summary>
    public static void Drop(Vector3 hl, string cls)
    {
        var w = BspWorld.Instance;
        if (w == null || string.IsNullOrEmpty(cls)) return;
        BspTrace t = w.Trace(hl + new Vector3(0f, 0f, 4f), hl - new Vector3(0f, 0f, 256f), 0, null);
        Vector3 at = !t.startSolid && t.fraction < 1f ? t.endPos : hl;
        var it = new Item { pos = at, cls = cls, go = BspProjectiles.Take("Drop") };
        if (it.go != null)
        {
            it.go.SetActive(true);
            it.go.transform.position = Hl.ToScene(at);
            it.go.transform.rotation = Hl.ModelRotation(Elintria.Random.Range(0f, 360f));
        }
        s_items.Add(it);
        Debug.Log("[BSP] Dropped " + cls + " at " + Mathf.RoundToInt(at.x) + " " + Mathf.RoundToInt(at.y) + " " + Mathf.RoundToInt(at.z) + ".");
    }

    /// <summary>Picks up what the player walks over. BspWorld calls it every frame.</summary>
    public static void Tick()
    {
        var w = BspWorld.Instance;
        var p = w != null ? w.player : null;
        Vector3 mn = Vector3.zero, mx = Vector3.zero;
        bool box = p != null && p.HitBox(out mn, out mx);
        for (int i = s_items.Count - 1; i >= 0; --i)
        {
            Item it = s_items[i];
            if (it.go == null)
            {
                // No model to show it with: a small green marker.
                var c = new Color(0.4f, 1f, 0.5f, 0.9f);
                BspCombat.Beam(it.pos + new Vector3(-6f, 0f, 6f), it.pos + new Vector3(6f, 0f, 6f), c, 2f, 0f);
                BspCombat.Beam(it.pos + new Vector3(0f, -6f, 6f), it.pos + new Vector3(0f, 6f, 6f), c, 2f, 0f);
                BspCombat.Beam(it.pos, it.pos + new Vector3(0f, 0f, 12f), c, 2f, 0f);
            }
            if (!box) continue;
            const float r = 16f;
            if (it.pos.x < mn.x - r || it.pos.x > mx.x + r || it.pos.y < mn.y - r || it.pos.y > mx.y + r || it.pos.z < mn.z - r || it.pos.z > mx.z + r) continue;
            if (!p.Pickup(it.cls, null)) continue;
            BspCombat.Sound(it.cls.StartsWith("weapon_", StringComparison.OrdinalIgnoreCase) ? "items/gunpickup2.wav" : "items/9mmclip1.wav", it.pos);
            BspProjectiles.Give(it.go);
            s_items.RemoveAt(i);
        }
    }
}

// ═════════════════════════════════════════════════════════════════════════════
//  The map's weapons
// ═════════════════════════════════════════════════════════════════════════════
/// <summary>func_tank, func_tanklaser, func_tankrocket, func_tankmortar: a
/// mounted gun. Its func_tankcontrols hand it to the player (it aims where they
/// look, the fire button fires, E lets go); "Active" with "Target player"
/// it turns on the player by itself and fires while it can see them.</summary>
public class BspTank : BspBehaviour
{
    float m_yaw, m_pitch, m_baseYaw, m_basePitch, m_nextFire, m_lastSeen = -100f;
    bool m_active;
    Vector3 m_aim, m_pivot;
    string m_cls = "";
    BspPlayer m_controller;

    public override bool Solid => !e.killed;
    public bool Controlled => m_controller != null;
    public bool Active => m_active;

    float Key(string k, float def) => e.Has(k) ? e.GetFloat(k, def) : def;

    float Spread
    {
        get
        {
            switch (e.GetInt("firespread", 0)) { case 1: return 0.0087f; case 2: return 0.026f; case 3: return 0.0436f; case 4: return 0.087f; default: return 0f; }
        }
    }

    public override void Start()
    {
        m_cls = (e.className ?? "").ToLowerInvariant();
        m_baseYaw = e.angles.y;
        m_basePitch = e.angles.x;
        m_active = e.HasFlag(1);
        Vector3 mn, mx;
        m_pivot = e.hasOriginKey ? e.HlPosition : (Bounds(out mn, out mx) ? (mn + mx) * 0.5f : e.HlPosition);
    }

    public override void Use(BspEntity activator, BspEntity caller, BspUseType type, float value)
    {
        if (m_controller != null) return;
        m_active = type == BspUseType.On ? true : type == BspUseType.Off ? false : !m_active;
    }

    public bool StartControl(BspPlayer p)
    {
        if (m_controller != null && m_controller != p) return false;
        m_controller = p;
        BspCombat.Sound("weapons/357_cock1.wav", m_pivot, 0.6f);
        return true;
    }

    public void StopControl() { m_controller = null; }

    Vector3 Angles => new Vector3(m_basePitch + m_pitch, m_baseYaw + m_yaw, 0f);

    /// <summary>The end of the barrel ("barrel", "barrely", "barrelz" from the pivot).</summary>
    public Vector3 Muzzle
    {
        get
        {
            Vector3 a = Angles;
            return m_pivot + Hl.Forward(a) * Key("barrel", 0f) + Hl.Right(a) * Key("barrely", 0f) + Hl.Up(a) * Key("barrelz", 0f);
        }
    }

    public override void Update(float dt)
    {
        float wantYaw = m_yaw, wantPitch = m_pitch;
        bool fire = false;
        float yawRange = Key("yawrange", 180f), pitchRange = Key("pitchrange", 0f);
        if (m_controller != null)
        {
            wantYaw = Hl.AngleDelta(m_baseYaw, m_controller.Yaw);
            wantPitch = m_controller.Pitch - m_basePitch;
            fire = m_controller.TankTrigger;
        }
        else if (m_active && e.HasFlag(2))
        {
            var p = World != null ? World.player : null;
            if (p != null && p.Alive && !p.NoTarget)
            {
                Vector3 target = BspCombat.Centre(p.Entity), d = target - m_pivot;
                float dist = d.magnitude, max = Key("maxRange", 0f);
                bool inRange = dist >= Key("minRange", 0f) && (max <= 0f || dist <= max);
                if (inRange && BspCombat.Visible(Muzzle, target, e)) { m_lastSeen = Now; m_aim = target; }
                if (Now - m_lastSeen < Mathf.Max(0.5f, Key("persistence", 1f)))
                {
                    Vector3 to = m_aim - m_pivot;
                    wantYaw = Hl.AngleDelta(m_baseYaw, Hl.YawOf(to));
                    wantPitch = Hl.PitchOf(to) - m_basePitch;
                    fire = Mathf.Abs(Hl.AngleDelta(m_yaw, Mathf.Clamp(wantYaw, -yawRange, yawRange))) <= Key("yawtolerance", 15f) &&
                           Mathf.Abs(m_pitch - Mathf.Clamp(wantPitch, -pitchRange, pitchRange)) <= Mathf.Max(5f, Key("pitchtolerance", 5f));
                }
            }
        }
        wantYaw = Mathf.Clamp(wantYaw, -yawRange, yawRange);
        wantPitch = Mathf.Clamp(wantPitch, -pitchRange, pitchRange);
        // Someone at the controls turns it faster than its own aiming does.
        float rateBoost = m_controller != null ? 3f : 1f;
        m_yaw += Mathf.Clamp(Hl.AngleDelta(m_yaw, wantYaw), -Key("yawrate", 30f) * rateBoost * dt, Key("yawrate", 30f) * rateBoost * dt);
        m_pitch = Mathf.MoveTowards(m_pitch, wantPitch, Mathf.Max(Key("pitchrate", 30f), 10f) * rateBoost * dt);
        if (e.hasOriginKey)
            e.transform.rotation = Hl.ViewRotation(m_basePitch + m_pitch, m_baseYaw + m_yaw) *
                                   Quaternion.Inverse(Hl.ViewRotation(m_basePitch, m_baseYaw)) * e.startRotation;
        if (fire && Now >= m_nextFire) Fire();
    }

    void Fire()
    {
        m_nextFire = Now + 1f / Mathf.Max(0.1f, Key("firerate", 1f));
        Vector3 src = Muzzle, dir = Hl.Forward(Angles);
        BspEntity by = m_controller != null ? m_controller.Entity : e;
        switch (m_cls)
        {
            case "func_tanklaser":
            {
                BspTrace t = BspCombat.TraceAttack(src, src + dir * 8192f, e);
                if (t.fraction < 1f) BspCombat.Struck(t, dir, Key("bullet_damage", 0f) > 0f ? Key("bullet_damage", 0f) : 10f, by, BspDamage.Energy, true);
                BspCombat.Beam(src, t.endPos, new Color(1f, 0.15f, 0.1f, 0.9f), 3f, 0.1f);
                BspCombat.Sound("weapons/electro4.wav", src, 0.6f);
                break;
            }
            case "func_tankrocket":
            {
                var r = BspProjectiles.Spawn(BspProjectile.Kind.Rocket, src + dir * 16f, dir * 1000f, by, 100f);
                r.born -= 0.4f;            // lit as it leaves
                BspCombat.Sound("weapons/rocketfire1.wav", src);
                break;
            }
            case "func_tankmortar":
            {
                BspTrace t = BspCombat.TraceAttack(src, src + Hl.Forward(Angles) * 8192f, e);
                BspCombat.Sound("weapons/mortar.wav", src);
                BspCombat.Explode(t.endPos + t.normal * 4f, Key("iMagnitude", 100f), by);
                Debug.Log("[BSP] " + e + " shell lands at " + Mathf.RoundToInt(t.endPos.x) + " " + Mathf.RoundToInt(t.endPos.y) + " " +
                          Mathf.RoundToInt(t.endPos.z) + ".");
                break;
            }
            default:
            {
                int bullet = e.GetInt("bullet", 1);
                float dmg = Key("bullet_damage", 0f);
                if (dmg <= 0f) dmg = bullet == 3 ? 15f : bullet == 2 ? 5f : 8f;
                BspCombat.FireBullets(src, dir, 1, Spread, 8192f, dmg, by, BspDamage.Bullet, true);
                BspCombat.Flash(src, dir, 10f);
                BspCombat.Sound(bullet == 3 ? "weapons/357_shot1.wav" : bullet == 2 ? "weapons/hks1.wav|weapons/hks2.wav" : "weapons/pl_gun1.wav|weapons/pl_gun2.wav", src);
                break;
            }
        }
        BspCombat.Noise(src, 1500f, by);
    }
}

/// <summary>func_tankcontrols: stand in it and press E to take its gun.</summary>
public class BspTankControls : BspBehaviour
{
    public override bool Usable => true;
    public override bool Solid => false;

    public BspTank Tank
    {
        get
        {
            foreach (BspEntity t in BspEntity.FindAll(e.target))
            {
                var tank = t.behaviour as BspTank;
                if (tank != null) return tank;
            }
            return null;
        }
    }

    /// <summary>Whether |hl| (the player's origin) is inside the volume.</summary>
    public bool Contains(Vector3 hl) => Inside(hl);

    public override void Use(BspEntity activator, BspEntity caller, BspUseType type, float value)
    {
        var p = World != null ? World.player : null;
        BspTank tank = Tank;
        if (p == null || activator != p.Entity || tank == null) return;
        if (p.Tank == tank) p.StopTank();
        else p.ControlTank(tank);
    }
}

/// <summary>monster_tripmine: a mine the map placed, armed from the start.</summary>
public class BspTripmine : BspBehaviour
{
    bool m_armed, m_done;
    float m_armAt;
    Vector3 m_dir, m_end;

    public override bool HitBox(out Vector3 mins, out Vector3 maxs)
    {
        Vector3 o = e.HlPosition;
        mins = o - new Vector3(6f, 6f, 6f);
        maxs = o + new Vector3(6f, 6f, 6f);
        return !m_done && !e.killed;
    }

    public override void Start()
    {
        m_dir = Hl.Forward(e.angles);
        m_armAt = Now + 1f;
    }

    public override void Update(float dt)
    {
        if (m_done || World == null) return;
        Vector3 o = e.HlPosition;
        if (!m_armed)
        {
            if (Now < m_armAt) return;
            m_armed = true;
            m_end = World.Trace(o + m_dir * 4f, o + m_dir * 2048f, 0, e).endPos;
            return;
        }
        BspCombat.Beam(o + m_dir * 4f, m_end, new Color(0f, 0.85f, 0.8f, 0.55f), 1.5f, 0f);
        BspEntity by = BspCombat.BeamBlocker(o + m_dir * 8f, m_end, e);
        if (by != null) Detonate(by);
    }

    public override bool TakeDamage(float amount, BspEntity attacker, Vector3 dir, BspDamage kind)
    {
        Detonate(attacker);
        return true;
    }

    void Detonate(BspEntity by)
    {
        if (m_done) return;
        m_done = true;
        SetVisible(false);
        BspCombat.Explode(e.HlPosition + m_dir * 8f, 150f, e);
        e.FireTargets(by);
    }
}

/// <summary>game_player_equip: the weapons, ammo and items it lists (key:
/// class, value: how many), given when the map starts - or when triggered,
/// with "Use Only".</summary>
public class BspPlayerEquip : BspBehaviour
{
    public bool GivesAtStart => !e.HasFlag(1);

    public override void MapStarted() { if (GivesAtStart) Equip(); }
    public override void Use(BspEntity activator, BspEntity caller, BspUseType type, float value) => Equip();

    void Equip()
    {
        var p = World != null ? World.player : null;
        if (p == null) return;
        foreach (var kv in e.Keys)
        {
            string k = kv.Key.ToLowerInvariant();
            if (!(k.StartsWith("weapon_") || k.StartsWith("ammo_") || k.StartsWith("item_"))) continue;
            int n = Math.Max(1, Hl.ParseInt(kv.Value, 1));
            for (int i = 0; i < n; ++i) p.Pickup(kv.Key, null);
        }
    }
}

/// <summary>player_weaponstrip: takes the player's weapons away when triggered.</summary>
public class BspWeaponStrip : BspBehaviour
{
    public override void Use(BspEntity activator, BspEntity caller, BspUseType type, float value)
    {
        var p = World != null ? World.player : null;
        if (p != null && p.Weapons != null) p.Weapons.Strip();
    }
}
