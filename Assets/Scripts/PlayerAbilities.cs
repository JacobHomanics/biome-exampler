using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum Delivery { Projectile, Lightning, Skyfall, Melee }

// One entry on the action bar. Add new spells by adding entries in Awake (or in the Inspector).
[System.Serializable]
public class Ability
{
    public string name = "Frostbolt";
    public Key key = Key.Digit1;
    public DamageSchool school = DamageSchool.Frost;
    public float manaCost = 25f;
    public float castTime = 2f;          // 0 = instant (for channels: the channel duration)
    [Tooltip("> 0 makes this a channeled spell that fires this many missiles evenly over castTime.")]
    public int channelTicks = 0;
    [Tooltip("Only usable while a proc window is open (see PlayerAbilities.TriggerProc). Off the global cooldown.")]
    public bool procOnly = false;
    [Tooltip("Always a critical hit and never misses.")]
    public bool alwaysCrit = false;
    [Tooltip("Optional icon artwork style (wrath, missiles); otherwise the school symbol.")]
    public string iconStyle = "";
    public float cooldown = 0f;          // own cooldown, on top of the global cooldown
    public float range = 30f;
    public Vector2 damage = new Vector2(40, 50); // random min..max
    public float slowPercent = 0.5f, slowDuration = 3f;
    public Delivery delivery = Delivery.Projectile; // Lightning = hits instantly with an arc
    public float projectileSpeed = 25f;
    public Color color = new Color(0.45f, 0.8f, 1f);
    [Tooltip("Action bar icon. Leave empty to generate one from the school and color.")]
    public Texture2D icon;
    [TextArea(2, 4), Tooltip("Tooltip text. Placeholders: {damage} {slow} {slowDuration} {range}")]
    public string description = "Launches a bolt of frost at the enemy, causing {damage} Frost damage and slowing movement speed by {slow}% for {slowDuration} sec.";

    public Texture2D Icon => icon ? icon : (icon = AbilityIcons.Generate(school, color, iconStyle));

    public string TooltipBody(float damageMultiplier = 1f) => description
        .Replace("{damage}", $"{damage.x * damageMultiplier:0} to {damage.y * damageMultiplier:0}")
        .Replace("{slow}", $"{slowPercent * 100f:0}")
        .Replace("{slowDuration}", $"{slowDuration:0.#}")
        .Replace("{range}", $"{range:0}")
        .Replace("{ticks}", channelTicks.ToString())
        .Replace("{channel}", $"{castTime:0.#}");
    [System.NonSerialized] public float cooldownLeft;
}

// WoW-style spellcasting: press the key with an enemy targeted; cast bar fills;
// moving or jumping interrupts; on completion a projectile flies to the target.
[RequireComponent(typeof(WowStyleController))]
public class PlayerAbilities : MonoBehaviour
{
    public List<Ability> abilities = new List<Ability>();
    public float globalCooldown = 1.5f;

    public Ability Casting { get; private set; }
    public bool Channeling => Casting != null && Casting.channelTicks > 0;
    // Casts fill up; channels drain.
    public float CastProgress => Casting == null ? 0 : Channeling ? 1f - castElapsed / Casting.castTime : castElapsed / Casting.castTime;

    WowStyleController ctrl;
    PlayerStats stats;
    Monster castTarget;
    float castElapsed, gcdLeft;
    int ticksFired;
    public float ProcLeft { get; private set; }
    public const float ProcWindow = 5f;
    /// <summary>Opens the short window in which proc-only abilities (Retaliate) can be used.</summary>
    public void TriggerProc(float duration = ProcWindow) { ProcLeft = duration; }
    Transform castOrb;
    string errorMsg; float errorTime;

    public static Ability[] Defaults() => new[] { Frostbolt(), LightningShock(), Starfire(), Wrath(), ArcaneMissiles(), Retaliate() };

    // Proc ability: opens for half a second after the player slips in heavy rain or snow.
    public static Ability Retaliate() => new Ability
    {
        name = "Retaliate",
        key = Key.Digit6,
        manaCost = 0f,
        school = DamageSchool.Physical,
        delivery = Delivery.Melee,
        castTime = 0f,
        range = 3f,
        damage = new Vector2(26, 34),
        slowPercent = 0f, slowDuration = 0f,
        color = new Color(1f, 0.5f, 0.2f),
        procOnly = true, alwaysCrit = true,
        iconStyle = "retaliate",
        description = "Strike back at your target in melee range, instantly dealing {damage} Physical damage as a guaranteed critical hit. Only usable for 5 seconds after you slip in heavy rain or snow.",
    };

    // Druid-style nature nuke: quick cast, cheap.
    public static Ability Wrath() => new Ability
    {
        name = "Wrath",
        key = Key.Digit4,
        manaCost = 15f,
        school = DamageSchool.Nature,
        delivery = Delivery.Projectile,
        castTime = 1.5f,
        range = 30f,
        damage = new Vector2(34, 42),
        slowPercent = 0f, slowDuration = 0f,
        projectileSpeed = 28f,
        color = new Color(0.5f, 1f, 0.35f),
        iconStyle = "wrath",
        description = "Hurls a bolt of primal nature energy at the enemy, causing {damage} Nature damage.",
    };

    // Mage-style channel: stand still and fire a volley.
    public static Ability ArcaneMissiles() => new Ability
    {
        name = "Arcane Missiles",
        key = Key.Digit5,
        manaCost = 40f,
        school = DamageSchool.Arcane,
        delivery = Delivery.Projectile,
        castTime = 3f, channelTicks = 5,
        range = 30f,
        damage = new Vector2(13, 17),
        slowPercent = 0f, slowDuration = 0f,
        projectileSpeed = 34f,
        color = new Color(0.85f, 0.5f, 1f),
        iconStyle = "missiles",
        description = "Launches {ticks} arcane missiles at the enemy over {channel} sec, each causing {damage} Arcane damage. Channeled: moving interrupts it.",
    };

    public static Ability Starfire() => new Ability
    {
        name = "Starfire",
        key = Key.Digit3,
        manaCost = 50f,
        school = DamageSchool.Arcane,
        delivery = Delivery.Skyfall,
        castTime = 3.5f,          // long cast, big hit
        cooldown = 0f,
        range = 30f,
        damage = new Vector2(95, 115),
        slowPercent = 0f, slowDuration = 0f,
        projectileSpeed = 45f,
        color = new Color(0.95f, 0.55f, 1f),
        description = "Calls down a star from the heavens on the enemy, causing {damage} Arcane damage.",
    };

    public static Ability Frostbolt() => new Ability();

    public static Ability LightningShock() => new Ability
    {
        name = "Lightning Shock",
        key = Key.Digit2,
        manaCost = 30f,
        school = DamageSchool.Nature,
        delivery = Delivery.Lightning,
        castTime = 0f,            // instant
        cooldown = 6f,
        range = 20f,
        damage = new Vector2(30, 38),
        slowPercent = 0f, slowDuration = 0f,
        color = new Color(0.55f, 0.75f, 1f),
        description = "Instantly shocks an enemy with lightning, causing {damage} Nature damage.",
    };

    void Awake()
    {
        ctrl = GetComponent<WowStyleController>();
        stats = GetComponent<PlayerStats>();
        if (abilities.Count == 0) abilities.AddRange(Defaults());
    }

    void Update()
    {
        gcdLeft = Mathf.Max(0, gcdLeft - Time.deltaTime);
        errorTime -= Time.deltaTime;
        ProcLeft = Mathf.Max(0, ProcLeft - Time.deltaTime);
        foreach (var a in abilities) a.cooldownLeft = Mathf.Max(0, a.cooldownLeft - Time.deltaTime);

        if (ctrl.Dead) { CancelCast(); return; }
        var kb = Keyboard.current;
        if (kb != null)
            foreach (var a in abilities)
                if (kb[a.key].wasPressedThisFrame) TryCast(a);

        if (Casting != null)
        {
            if (ctrl.IsMoving) { CancelCast("Interrupted"); return; }
            if (!castTarget || castTarget.Dead) { CancelCast(); return; }
            castElapsed += Time.deltaTime * (stats ? 1f / stats.HasteScale : 1f); // haste fills the cast faster
            UpdateOrb();
            if (Channeling)
            {
                // One missile every castTime / ticks.
                float interval = Casting.castTime / Casting.channelTicks;
                while (ticksFired < Casting.channelTicks && castElapsed >= (ticksFired + 1) * interval) { FireMissile(Casting); ticksFired++; }
                if (castElapsed >= Casting.castTime) { Casting = null; if (castOrb) castOrb.gameObject.SetActive(false); }
                return;
            }
            if (castElapsed >= Casting.castTime) Release(Casting, castTarget);
        }
    }

    public void TryCast(Ability a)
    {
        if (Casting != null) { Error("Another action is in progress"); return; }
        if (a.procOnly && ProcLeft <= 0) { Error("Not available yet"); return; }
        if ((gcdLeft > 0 && !a.procOnly) || a.cooldownLeft > 0) { Error("Spell is not ready yet"); return; }
        if (stats && !stats.HasMana(a.manaCost)) { Error("Not enough mana"); return; }
        var t = ctrl.Target;
        if (!t || t.Dead) { Error("You have no target"); return; }
        Vector3 d = t.transform.position - transform.position; d.y = 0;
        float reach = a.delivery == Delivery.Melee ? ctrl.swordReach + t.radius : a.range;
        if (d.magnitude > reach) { Error("Out of range"); return; }
        if (Vector3.Angle(transform.forward, d) > 75f) { Error("You are facing the wrong way!"); return; }
        if (a.castTime > 0 && ctrl.IsMoving) { Error("Can't do that while moving"); return; }

        if (!a.procOnly) gcdLeft = globalCooldown * (stats ? stats.HasteScale : 1f);
        if (a.castTime <= 0) { Release(a, t); return; }
        if (a.channelTicks > 0)
        {
            // Channels cost their mana up front, and missiles already fired still land if you get interrupted.
            if (stats) stats.SpendMana(a.manaCost);
            a.cooldownLeft = a.cooldown;
            ticksFired = 0;
        }
        Casting = a; castTarget = t; castElapsed = 0;
    }

    void Release(Ability a, Monster target)
    {
        Casting = null;
        // Mana is spent when the spell goes off (an interrupted cast costs nothing), like WoW.
        if (stats)
        {
            if (!stats.HasMana(a.manaCost)) { if (castOrb) castOrb.gameObject.SetActive(false); Error("Not enough mana"); return; }
            stats.SpendMana(a.manaCost);
        }
        if (castOrb) castOrb.gameObject.SetActive(false);
        a.cooldownLeft = a.cooldown;
        Vector3 from = transform.position + Vector3.up * 1.4f + transform.forward * 0.8f;
        if (a.delivery == Delivery.Melee)
        {
            // Instant sword strike: guaranteed hit, and a guaranteed crit when alwaysCrit.
            ctrl.SwingVisual();
            float mult = stats ? stats.DamageMultiplier(a) : 1f;
            float dmg = Random.Range(a.damage.x, a.damage.y) * mult;
            bool crit = a.alwaysCrit;
            if (crit) dmg *= stats ? stats.meleeCritMultiplier : 2f;
            target.TakeDamage(dmg, a.school, crit);
            ProcLeft = 0;
        }
        else if (a.delivery == Delivery.Lightning) LightningStrike.Strike(a, from, target);
        else if (a.delivery == Delivery.Skyfall)
            SpellProjectile.Launch(a, target.transform.position + Vector3.up * 20f + transform.forward * -3f, target, 1.6f);
        else SpellProjectile.Launch(a, from, target);
    }

    void FireMissile(Ability a)
    {
        if (!castTarget || castTarget.Dead) return;
        Vector3 from = transform.position + Vector3.up * (1.4f + Random.Range(-0.15f, 0.45f)) + transform.forward * 0.8f + transform.right * Random.Range(-0.5f, 0.5f);
        SpellProjectile.Launch(a, from, castTarget, 0.55f);
    }

    public void CancelCast(string why = null)
    {
        if (Casting == null) return;
        Casting = null;
        if (castOrb) castOrb.gameObject.SetActive(false);
        if (why != null) Error(why);
    }

    void Error(string m) { errorMsg = m; errorTime = 1.2f; }

    // A frosty orb gathers in front of the player while casting.
    void UpdateOrb()
    {
        if (!castOrb)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(g.GetComponent<Collider>());
            g.name = "CastOrb";
            g.GetComponent<Renderer>().sharedMaterial = SpellProjectile.GlowMaterial(Casting.color);
            castOrb = g.transform;
        }
        castOrb.gameObject.SetActive(true);
        castOrb.position = transform.position + Vector3.up * 1.4f + transform.forward * 0.8f;
        float s = (Channeling ? 0.3f : Mathf.Lerp(0.05f, 0.4f, CastProgress)) * (1f + Mathf.Sin(Time.time * 30f) * 0.08f);
        castOrb.localScale = Vector3.one * s;
    }

    static Color SchoolColor(DamageSchool sc) => sc switch
    {
        DamageSchool.Frost => new Color(0.55f, 0.82f, 1f),
        DamageSchool.Nature => new Color(1f, 0.9f, 0.45f),
        DamageSchool.Arcane => new Color(0.95f, 0.6f, 1f),
        DamageSchool.Fire => new Color(1f, 0.6f, 0.35f),
        _ => Ui.Text,
    };

    void OnGUI()
    {
        Ui.Begin();
        // Cast bar, above the swing timer.
        if (Casting != null)
        {
            var r = new Rect(Ui.W / 2f - 150, Ui.H - 150, 300, 34);
            Ui.Panel(r, 17);
            Ui.Bar(new Rect(r.x + 6, r.y + 6, r.width - 12, r.height - 12), "cast", CastProgress, SchoolColor(Casting.school) * 0.85f,
                   Casting.name, $"{Mathf.Max(0, Casting.castTime - castElapsed) * (stats ? stats.HasteScale : 1f):0.0}s");
        }

        // Action bar along the bottom, on a frosted dock.
        const float size = 54, gap = 8, pad = 10;
        float total = abilities.Count * (size + gap) - gap;
        float x0 = Ui.W / 2f - total / 2f, y = Ui.H - size - 22;
        Ui.Panel(new Rect(x0 - pad, y - pad, total + pad * 2, size + pad * 2), 16);
        Ability hovered = null;
        for (int i = 0; i < abilities.Count; i++)
        {
            var a = abilities[i];
            var r = new Rect(x0 + i * (size + gap), y, size, size);
            bool hov = r.Contains(Event.current.mousePosition);
            var t = ctrl.Target;
            bool usable = t && !t.Dead && Vector3.Distance(t.transform.position, transform.position) <= a.range;
            bool enoughMana = !stats || stats.HasMana(a.manaCost);

            bool procOn = a.procOnly && ProcLeft > 0;
            if (procOn)
            {
                // Pulsing golden glow while the proc window is open.
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 18f);
                Ui.Rounded(new Rect(r.x - 6, r.y - 6, size + 12, size + 12), new Color(1f, 0.8f, 0.2f, 0.35f * pulse), 16);
                Ui.Rounded(new Rect(r.x - 3, r.y - 3, size + 6, size + 6), new Color(1f, 0.85f, 0.3f, 0.95f), 14);
            }
            Ui.Rounded(new Rect(r.x - 1, r.y - 1, size + 2, size + 2), Casting == a ? Ui.Gold : procOn ? Ui.Gold : hov ? new Color(1, 1, 1, 0.5f) : new Color(1, 1, 1, 0.14f), 12);
            // Icon, tinted blue when out of mana and red when no target is in range.
            var tint = !enoughMana ? new Color(0.45f, 0.55f, 1f) : usable ? Color.white : new Color(1f, 0.55f, 0.55f);
            if (a.procOnly && !procOn) tint = new Color(0.45f, 0.45f, 0.5f, 0.55f); // dormant until it procs
            GUI.DrawTexture(r, a.Icon, ScaleMode.StretchToFill, true, 0, tint, Vector4.zero, new Vector4(11, 11, 11, 11));
            if (procOn) Ui.Rounded(new Rect(r.x + 4, r.yMax - 8, (size - 8) * (ProcLeft / ProcWindow), 4), Ui.Gold, 2);
            // Cooldown / GCD sweep darkens the button from the top, with the seconds left.
            float cd = Mathf.Max(a.cooldown > 0 ? a.cooldownLeft / a.cooldown : 0, gcdLeft / (globalCooldown * (stats ? stats.HasteScale : 1f)));
            if (cd > 0)
            {
                Ui.Rounded(new Rect(r.x, r.y, size, size), new Color(0, 0, 0, 0.35f), 11);
                Ui.Rounded(new Rect(r.x, r.y, size, size * cd), new Color(0, 0, 0, 0.45f), 11);
                if (a.cooldownLeft > 0.05f) Ui.Label(r, a.cooldownLeft >= 10 ? $"{a.cooldownLeft:0}" : $"{a.cooldownLeft:0.0}", 16, Color.white, true, TextAnchor.MiddleCenter);
            }
            // Keybind chip (top-left) and mana cost (bottom-right).
            Ui.KeyCap(new Rect(r.x + 4, r.y + 4, 16, 16), a.key.ToString().Replace("Digit", ""), 10);
            if (a.manaCost > 0) Ui.Label(new Rect(r.x, r.yMax - 17, size - 5, 14), a.manaCost.ToString("0"), 10, enoughMana ? new Color(0.65f, 0.78f, 1f) : new Color(1f, 0.55f, 0.5f), true, TextAnchor.MiddleRight);

            if (hov) hovered = a;
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) TryCast(a);
        }

        if (hovered != null) DrawTooltip(hovered);

        if (ProcLeft > 0)
        {
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 18f);
            var b = new Rect(Ui.W / 2f - 100, Ui.H / 2f - 230, 200, 38);
            Ui.Rounded(b, new Color(0.45f, 0.28f, 0.02f, 0.85f * pulse), 19);
            Ui.Label(b, "Retaliate!", 20, new Color(1f, 0.9f, 0.5f), true, TextAnchor.MiddleCenter);
        }

        if (errorTime > 0)
        {
            float al = Mathf.Clamp01(errorTime * 2);
            var m = new Rect(Ui.W / 2f - 110, Ui.H / 2f - 190, 220, 30);
            Ui.Rounded(m, new Color(0.35f, 0.05f, 0.05f, 0.8f * al), 15);
            Ui.Label(m, errorMsg, 13, new Color(1f, 0.82f, 0.8f, al), true, TextAnchor.MiddleCenter);
        }
    }

    // Tooltip anchored above the action bar, near the mouse.
    void DrawTooltip(Ability a)
    {
        const float w = 290, pad = 14;
        string castLine = a.channelTicks > 0 ? $"{a.castTime:0.#} sec channel" : a.castTime > 0 ? $"{a.castTime:0.#} sec cast" : "Instant cast";
        string cdLine = a.cooldown > 0 ? $"{a.cooldown:0.#} sec cooldown" : "";
        var st = GetComponent<PlayerStats>();
        string body = a.TooltipBody(st ? st.DamageMultiplier(a) : 1f);
        float bodyH = Ui.TextHeight(body, w - pad * 2, 13);
        float h = pad + 26 + 22 + 22 + 10 + bodyH + pad;

        Vector2 m = Event.current.mousePosition;
        var box = new Rect(Mathf.Clamp(m.x + 16, 8, Ui.W - w - 8), Mathf.Max(8, m.y - h - 16), w, h);
        Ui.Panel(box, 12);
        float x = box.x + pad, y = box.y + pad, iw = w - pad * 2;
        Ui.Label(new Rect(x, y, iw - 70, 24), a.name, 17, SchoolColor(a.school), true);
        // Mana cost pill on the right of the title.
        var pill = new Rect(box.xMax - pad - 64, y + 2, 64, 20);
        Ui.Rounded(pill, new Color(Ui.Mana.r, Ui.Mana.g, Ui.Mana.b, 0.28f), 10);
        Ui.Label(pill, a.manaCost > 0 ? $"{a.manaCost:0} mana" : "No cost", 11, new Color(0.75f, 0.85f, 1f), true, TextAnchor.MiddleCenter, false);
        y += 26;
        Ui.Label(new Rect(x, y, iw, 20), $"{a.school} spell", 12, Ui.Dim);
        Ui.Label(new Rect(x, y, iw, 20), a.delivery == Delivery.Melee ? "Melee range" : $"{a.range:0} yd range", 12, Ui.Dim, false, TextAnchor.MiddleRight);
        y += 22;
        Ui.Label(new Rect(x, y, iw, 20), castLine, 12, Ui.Dim);
        if (cdLine != "") Ui.Label(new Rect(x, y, iw, 20), cdLine, 12, Ui.Dim, false, TextAnchor.MiddleRight);
        y += 22;
        Ui.Divider(x, y + 3, iw);
        Ui.Label(new Rect(x, y + 10, iw, bodyH), body, 13, Ui.Gold, false, TextAnchor.UpperLeft, true, true);
    }
}
