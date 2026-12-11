using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// A temporary or conditional effect on the player that modifies stats.
public class Buff
{
    public string id, name, description;
    public Texture2D icon;
    public float duration = -1f;   // seconds; -1 = lasts until removed (e.g. while it rains)
    public float remaining;
    public float hitMod, critMod;  // additive, in 0..1 (0.1 = +10%)
    public float lightningDamageMod; // +% damage for lightning abilities
    public float frostDamageMod;     // +% damage for Frost-school abilities
    public float moveSpeedMod;       // +% movement speed
    public float natureDamageMod;    // +% damage for Nature-school abilities
    public float arcaneDamageMod;    // +% damage for Arcane-school abilities
    public bool harmful;             // force the red debuff styling even with no negative stat
    public float hasteMod;           // +% haste (swing speed, cast speed, global cooldown)
    public float manaRegenMod;       // +% mana regeneration rate
    public bool IsHelpful => !harmful && hitMod + critMod + lightningDamageMod + frostDamageMod + moveSpeedMod + natureDamageMod + arcaneDamageMod + manaRegenMod + hasteMod >= 0;
}

// Player combat stats (hit and crit), the active buffs that modify them, the buff
// bar with tooltips (top right), and the character pane (toggle with C).
[RequireComponent(typeof(WowStyleController))]
public class PlayerStats : MonoBehaviour
{
    [Header("Base stats")]
    [Range(0, 1)] public float baseHitChance = 0.95f;   // 5% base miss chance, like WoW vs. an equal-level mob
    [Range(0, 1)] public float baseCritChance = 0.15f;
    public float meleeCritMultiplier = 2f, spellCritMultiplier = 1.5f;

    [Header("Mana")]
    public float maxMana = 200f;
    [Tooltip("Mana per second, once you've gone this long without spending mana (WoW's \"five-second rule\").")]
    public float manaRegen = 8f, regenDelay = 5f;
    public float Mana { get; private set; }
    float sinceSpend = 99f;
    public bool Regenerating => sinceSpend >= regenDelay;

    public bool HasMana(float cost) => Mana >= cost;
    public void SpendMana(float cost) { Mana = Mathf.Max(0, Mana - cost); if (cost > 0) sinceSpend = 0; }
    public void RestoreMana() { Mana = maxMana; sinceSpend = 99f; }

    public readonly List<Buff> buffs = new List<Buff>();
    public bool PaneOpen { get; set; }

    public float HitChance => Mathf.Clamp01(baseHitChance + Sum(b => b.hitMod));
    public float CritChance => Mathf.Clamp01(baseCritChance + Sum(b => b.critMod));
    public float LightningDamageBonus => Sum(b => b.lightningDamageMod);
    public float FrostDamageBonus => Sum(b => b.frostDamageMod);
    public float HasteBonus => Sum(b => b.hasteMod);
    /// <summary>Time multiplier for swings, casts and the GCD (1 / (1 + haste)).</summary>
    public float HasteScale => 1f / (1f + HasteBonus);
    public float MoveSpeedBonus => Sum(b => b.moveSpeedMod);
    public float NatureDamageBonus => Sum(b => b.natureDamageMod);
    public float ArcaneDamageBonus => Sum(b => b.arcaneDamageMod);
    public float ManaRegenRate => manaRegen * (1f + Sum(b => b.manaRegenMod));

    /// <summary>Damage multiplier from buffs for this ability (lightning spells get the lightning bonus).</summary>
    public float DamageMultiplier(Ability a) => 1f
        + (a.delivery == Delivery.Lightning ? LightningDamageBonus : 0f)
        + (a.school == DamageSchool.Frost ? FrostDamageBonus : 0f)
        + (a.school == DamageSchool.Nature ? NatureDamageBonus : 0f)
        + (a.school == DamageSchool.Arcane ? ArcaneDamageBonus : 0f);

    WowStyleController ctrl;
    PlayerAbilities abilities;
    GUIStyle title, body, right, small;

    void Awake()
    {
        ctrl = GetComponent<WowStyleController>();
        abilities = GetComponent<PlayerAbilities>();
        Mana = maxMana;
    }

    float Sum(System.Func<Buff, float> f) { float s = 0; foreach (var b in buffs) s += f(b); return s; }

    // --- Buffs -----------------------------------------------------------------
    public void AddBuff(Buff b)
    {
        RemoveBuff(b.id);
        b.remaining = b.duration;
        buffs.Add(b);
    }

    public void RemoveBuff(string id) => buffs.RemoveAll(x => x.id == id);
    public bool HasBuff(string id) => buffs.Exists(x => x.id == id);

    // --- Attack rolls ------------------------------------------------------------
    /// <summary>Rolls hit then crit for one player attack. Returns final damage (0 on a miss).</summary>
    public float RollAttack(float baseDamage, bool spell, out bool crit, out bool miss)
    {
        crit = false;
        miss = Random.value >= HitChance;
        if (miss) return 0;
        crit = Random.value < CritChance;
        return Mathf.Round(crit ? baseDamage * (spell ? spellCritMultiplier : meleeCritMultiplier) : baseDamage);
    }

    /// <summary>Resolves a player attack on a monster, showing "Miss" when it misses.</summary>
    public static void Attack(Monster target, float baseDamage, DamageSchool school, bool spell)
    {
        var stats = FindAnyObjectByType<PlayerStats>();
        bool crit = false, miss = false;
        float dmg = stats ? stats.RollAttack(baseDamage, spell, out crit, out miss)
                          : Crit.Roll(baseDamage, Crit.PlayerChance, spell, out crit);
        if (miss) { target.ShowMiss(); return; }
        target.TakeDamage(dmg, school, crit);
    }

    void Update()
    {
        sinceSpend += Time.deltaTime;
        if (Regenerating && !ctrl.Dead) Mana = Mathf.Min(maxMana, Mana + ManaRegenRate * Time.deltaTime);
        for (int i = buffs.Count - 1; i >= 0; i--)
        {
            if (buffs[i].duration < 0) continue;
            buffs[i].remaining -= Time.deltaTime;
            if (buffs[i].remaining <= 0) buffs.RemoveAt(i);
        }
        var kb = Keyboard.current;
        if (kb != null && kb.cKey.wasPressedThisFrame) PaneOpen = !PaneOpen;
    }

    // --- UI ----------------------------------------------------------------------
    static readonly Color Green = Ui.Good, Red = Ui.Bad;

    void OnGUI()
    {
        Ui.Begin();
        DrawManaBar();
        DrawBuffBar();
        DrawCharacterButton();
        if (PaneOpen) DrawPane();
    }

    // Mana sits inside the player frame, directly under the health bar.
    void DrawManaBar()
    {
        Ui.Bar(new Rect(28, 66, 248, 16), "mana", Mana / maxMana, Ui.Mana, "Mana", $"{Mathf.FloorToInt(Mana)} / {maxMana:0}", 11);
    }

    void DrawBuffBar()
    {
        const float size = 42, gap = 8;
        Buff hovered = null; Rect hoveredRect = default;
        for (int i = 0; i < buffs.Count; i++)
        {
            var b = buffs[i];
            var r = new Rect(Ui.W - 16 - (i + 1) * (size + gap) + gap, 16, size, size);
            var edge = b.IsHelpful ? Ui.Good : Ui.Bad;
            Ui.Rounded(new Rect(r.x - 2, r.y - 2, size + 4, size + 4), new Color(edge.r, edge.g, edge.b, 0.9f), 12);
            if (b.icon) GUI.DrawTexture(r, b.icon, ScaleMode.StretchToFill, true, 0, Color.white, Vector4.zero, new Vector4(10, 10, 10, 10));
            if (b.duration >= 0)
            {
                string time = b.remaining >= 60 ? $"{Mathf.CeilToInt(b.remaining / 60)}m" : $"{Mathf.CeilToInt(b.remaining)}s";
                Ui.Label(new Rect(r.x - 10, r.yMax + 3, size + 20, 14), time, 10, Ui.Dim, false, TextAnchor.MiddleCenter);
            }
            if (r.Contains(Event.current.mousePosition)) { hovered = b; hoveredRect = r; }
        }
        if (hovered != null) DrawBuffTooltip(hovered, hoveredRect);
    }

    void DrawBuffTooltip(Buff b, Rect anchor)
    {
        const float w = 280, pad = 14;
        float bodyH = Ui.TextHeight(b.description, w - pad * 2, 13);
        var lines = new List<(string, Color)>();
        void Add(float v, string what) { if (v != 0) lines.Add(($"{(v > 0 ? "+" : "")}{v * 100:0}% {what}", v > 0 ? Green : Red)); }
        Add(b.hitMod, "chance to hit");
        Add(b.critMod, "critical strike chance");
        Add(b.hasteMod, "haste");
        Add(b.moveSpeedMod, "movement speed");
        Add(b.lightningDamageMod, "lightning damage");
        Add(b.frostDamageMod, "frost damage");
        Add(b.natureDamageMod, "nature damage");
        Add(b.arcaneDamageMod, "arcane damage");
        Add(b.manaRegenMod, "mana regeneration");
        float h = pad + 24 + bodyH + 10 + lines.Count * 20 + (b.duration < 0 ? 22 : 0) + pad;
        var box = new Rect(Mathf.Min(anchor.x, Ui.W - w - 8), anchor.yMax + 26, w, h);
        Ui.Panel(box, 12);
        float x = box.x + pad, y = box.y + pad, iw = w - pad * 2;
        Ui.Label(new Rect(x, y, iw, 22), b.name, 16, b.IsHelpful ? Ui.Good : Ui.Bad, true); y += 26;
        Ui.Label(new Rect(x, y, iw, bodyH), b.description, 13, Ui.Gold, false, TextAnchor.UpperLeft, true, true); y += bodyH + 8;
        Ui.Divider(x, y - 2, iw); y += 4;
        foreach (var (text, color) in lines) { Ui.Label(new Rect(x, y, iw, 20), text, 13, color, true); y += 20; }
        if (b.duration < 0) Ui.Label(new Rect(x, y + 2, iw, 18), "Lasts while the storm rages", 11, Ui.Dim);
    }

    void DrawCharacterButton()
    {
        var r = new Rect(16, 104, 124, 30);
        if (Ui.Button(r, "Character", PaneOpen, 13)) PaneOpen = !PaneOpen;
        Ui.KeyCap(new Rect(r.xMax - 26, r.y + 7, 16, 16), "C");
    }

    void DrawPane()
    {
        const float pad = 14, row = 20;
        var rows = new List<(string label, string value, Color color, string section)>();
        void Row(string l, string v, Color c = default) => rows.Add((l, v, c == default ? Ui.Text : c, null));
        void Section(string s) => rows.Add((null, null, default, s));

        float hit = HitChance, crit = CritChance;
        Color Mod(float now, float baseVal) => now > baseVal + 0.0001f ? Green : now < baseVal - 0.0001f ? Red : Ui.Text;
        string Pct(float v) => $"{(v >= 0 ? "+" : "")}{v * 100:0}%";

        Section("General");
        Row("Health", $"{Mathf.CeilToInt(ctrl.Health)} / {ctrl.maxHealth:0}");
        Row("Mana", $"{Mathf.FloorToInt(Mana)} / {maxMana:0}");
        float mr = ManaRegenRate;
        Row("Mana regeneration", $"{mr:0.#}/sec after {regenDelay:0}s", mr > manaRegen + 0.01f ? Green : Regenerating ? Ui.Text : Ui.Dim);
        Row("Movement speed", $"{ctrl.runSpeed * (1f + MoveSpeedBonus):0.#} m/s", Mod(MoveSpeedBonus, 0));
        Section("Melee");
        Row("Damage", $"{ctrl.swordDamage:0}");
        Row("Attack speed", $"{ctrl.SwingTime:0.0##} sec", Mod(HasteBonus, 0));
        Row("Damage per second", $"{ctrl.swordDamage / ctrl.SwingTime:0.0}", Mod(HasteBonus, 0));
        Row("Reach", $"{ctrl.swordReach:0.#} m");
        Section("Combat");
        Row("Hit chance", $"{hit * 100:0}%", Mod(hit, baseHitChance));
        Row("Critical strike chance", $"{crit * 100:0}%", Mod(crit, baseCritChance));
        Row("Haste", Pct(HasteBonus), Mod(HasteBonus, 0));
        Row("Melee critical damage", $"{meleeCritMultiplier * 100:0}%");
        Row("Spell critical damage", $"{spellCritMultiplier * 100:0}%");
        Row("Lightning damage", Pct(LightningDamageBonus), Mod(LightningDamageBonus, 0));
        Row("Frost damage", Pct(FrostDamageBonus), Mod(FrostDamageBonus, 0));
        Row("Nature damage", Pct(NatureDamageBonus), Mod(NatureDamageBonus, 0));
        Row("Arcane damage", Pct(ArcaneDamageBonus), Mod(ArcaneDamageBonus, 0));
        if (abilities && abilities.abilities.Count > 0)
        {
            Section("Spells");
            foreach (var a in abilities.abilities)
            {
                float m = DamageMultiplier(a);
                Row(a.name, $"{a.damage.x * m:0}–{a.damage.y * m:0}  ·  {a.manaCost:0} mana  ·  {(a.castTime > 0 ? a.castTime.ToString("0.#") + "s" : "instant")}", Mod(m, 1f));
            }
        }

        // Lay the rows out in as many columns as the screen height needs, breaking only between rows.
        const float colW = 266, colGap = 18, footer = 24;
        // Stay above the action bar (bottom ~90px of the screen); the columns widen only as far as needed.
        float top = pad + 30, limit = Ui.H - 136 - 92 - pad - footer;
        var colOf = new int[rows.Count]; var yOf = new float[rows.Count];
        int col = 0; float yy = top, maxY = top;
        for (int i = 0; i < rows.Count; i++)
        {
            bool sec = rows[i].section != null;
            float need = sec ? row + 10 + row : row;               // a heading must keep at least one row with it
            if (yy + need > limit && yy > top) { col++; yy = top; }
            colOf[i] = col; yOf[i] = yy;
            yy += sec ? row + 10 : row;
            maxY = Mathf.Max(maxY, yy);
        }
        int cols = col + 1;
        float w = pad * 2 + cols * colW + (cols - 1) * colGap;
        float h = maxY + footer + pad;
        var box = new Rect(16, 136, w, h);
        Ui.Panel(box, 14);
        float x0 = box.x + pad, iw = colW;
        Ui.Label(new Rect(x0, box.y + pad, w, 24), "Character", 18, Ui.Text, true);
        var close = new Rect(box.xMax - pad - 24, box.y + pad, 24, 24);
        if (Ui.Button(close, "", false, 12)) PaneOpen = false;
        Ui.Label(close, "×", 18, Ui.Dim, false, TextAnchor.MiddleCenter, false);
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            float x = x0 + colOf[i] * (colW + colGap), y = box.y + yOf[i];
            if (r.section != null)
            {
                Ui.Label(new Rect(x, y + 10, iw, row), r.section.ToUpper(), 10, Ui.Gold, true);
                Ui.Divider(x + 70, y + 10 + row / 2f, iw - 70);
            }
            else
            {
                Ui.Label(new Rect(x, y, iw, row), r.label, 12, Ui.Dim, false, TextAnchor.MiddleLeft, false);
                Ui.Label(new Rect(x, y, iw, row), r.value, 12, r.color, true, TextAnchor.MiddleRight, false);
            }
        }
        Ui.Label(new Rect(x0, box.yMax - pad - 18, w, 18), "Green = raised by a buff · Red = lowered", 11, Ui.Dim, false, TextAnchor.MiddleLeft, false);
    }
}
