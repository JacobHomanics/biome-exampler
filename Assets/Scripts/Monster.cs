using UnityEngine;

public enum DamageSchool { Physical, Frost, Fire, Arcane, Nature }

// A roaming monster: wanders near its spawn, chases the player inside its aggro
// range, attacks in melee, leashes back home if dragged too far, and respawns
// a while after it dies. Sticks to the terrain surface.
public class Monster : MonoBehaviour
{
    public float maxHealth = 60f, damage = 8f, attackInterval = 1.6f, attackRange = 2.2f;
    public float aggroRange = 14f, leashRange = 40f, wanderRadius = 12f;
    public float radius = 0.7f;
    public float walkSpeed = 2f, chaseSpeed = 5.5f, respawnTime = 20f;

    public float Health { get; private set; }
    public bool Dead => Health <= 0;
    public bool Slowed => slowTimer > 0;
    public float SlowRemaining => Mathf.Max(0, slowTimer);
    float slowTimer, slowFactor = 1f; // movement multiplier while slowed
    bool engaged;                      // was attacked: chases even outside aggro range

    Vector3 home, wanderTarget;
    float wanderWait, attackTimer, hitFlash, deadTimer;
    bool returning;
    WowStyleController player;
    Transform body, barFill;
    Renderer[] rends; Color[] baseColors;

    void Start()
    {
        home = transform.position;
        // Trigger collider so the player can click-target it (doesn't block movement).
        if (!GetComponent<Collider>())
        {
            var col = gameObject.AddComponent<SphereCollider>();
            col.isTrigger = true; col.radius = radius * 1.3f; col.center = Vector3.up * radius * 1.2f;
        }
        Health = maxHealth;
        player = FindAnyObjectByType<WowStyleController>();
        body = transform.Find("Body");
        barFill = transform.Find("HealthBar/Fill");
        rends = body.GetComponentsInChildren<Renderer>();
        baseColors = new Color[rends.Length];
        for (int i = 0; i < rends.Length; i++) baseColors[i] = rends[i].sharedMaterial.color;
        PickWanderTarget();
    }

    public void TakeDamage(float amount, DamageSchool school = DamageSchool.Physical, bool crit = false)
    {
        if (Dead || returning) return; // evading while leashing home, like WoW
        Health -= amount;
        hitFlash = 0.15f;
        engaged = true;
        CombatText.Spawn(transform.position + Vector3.up * (radius * 2.6f + 0.5f), Mathf.RoundToInt(amount).ToString(),
            school == DamageSchool.Frost ? new Color(0.5f, 0.85f, 1f)
            : school == DamageSchool.Nature ? new Color(0.75f, 0.9f, 1f)
            : school == DamageSchool.Arcane ? new Color(1f, 0.6f, 1f)
            : Color.white, 1f, crit);
        if (Dead) { deadTimer = respawnTime; slowTimer = 0; engaged = false; body.localRotation = Quaternion.Euler(0, 0, 90); return; }
        // Melee hits knock back a little.
        if (school == DamageSchool.Physical && player)
            transform.position += (transform.position - player.transform.position).normalized * 0.6f;
    }

    /// <summary>A player attack missed: show "Miss" and still pull aggro.</summary>
    public void ShowMiss()
    {
        if (Dead || returning) return;
        engaged = true;
        CombatText.Spawn(transform.position + Vector3.up * (radius * 2.6f + 0.5f), "Miss", new Color(0.85f, 0.85f, 0.85f), 0.9f);
    }

    /// <summary>Reduce movement speed by <paramref name="percent"/> (0..1) for <paramref name="duration"/> seconds. Reapplying refreshes it.</summary>
    public void ApplySlow(float percent, float duration)
    {
        if (Dead) return;
        slowFactor = Mathf.Min(slowFactor < 1f && slowTimer > 0 ? slowFactor : 1f, 1f - percent);
        slowTimer = Mathf.Max(slowTimer, duration);
    }

    void Update()
    {
        UpdateVisuals();
        if (Dead)
        {
            deadTimer -= Time.deltaTime;
            if (deadTimer <= 0) Respawn();
            return;
        }
        if (!player) return;
        if (slowTimer > 0) { slowTimer -= Time.deltaTime; if (slowTimer <= 0) slowFactor = 1f; }

        Vector3 toPlayer = player.transform.position - transform.position; toPlayer.y = 0;
        float distPlayer = toPlayer.magnitude, distHome = Vector3.Distance(Flat(transform.position), Flat(home));

        if (distHome > leashRange) { returning = true; engaged = false; slowTimer = 0; slowFactor = 1f; }
        if (player.Dead) engaged = false;
        if (returning)
        {
            Health = Mathf.Min(maxHealth, Health + maxHealth * Time.deltaTime); // heal while leashing
            if (MoveTo(home, chaseSpeed * 1.2f)) returning = false;
        }
        else if ((distPlayer < aggroRange || engaged) && !player.Dead)
        {
            Face(toPlayer);
            if (distPlayer > attackRange) MoveTo(player.transform.position, chaseSpeed * slowFactor, attackRange * 0.8f);
            attackTimer -= Time.deltaTime;
            if (distPlayer <= attackRange && attackTimer <= 0)
            {
                attackTimer = attackInterval;
                player.TakeDamage(Crit.Roll(damage, Crit.MonsterChance, false, out bool crit), crit);
                body.localPosition += transform.forward * 0.4f; // lunge
            }
        }
        else
        {
            wanderWait -= Time.deltaTime;
            if (wanderWait <= 0 && MoveTo(wanderTarget, walkSpeed)) { wanderWait = Random.Range(2f, 6f); PickWanderTarget(); }
        }
        Ground();
    }

    bool MoveTo(Vector3 target, float speed, float stopDist = 0.5f)
    {
        Vector3 d = Flat(target) - Flat(transform.position);
        if (d.magnitude <= stopDist) return true;
        Face(d);
        transform.position += d.normalized * Mathf.Min(speed * Time.deltaTime, d.magnitude);
        return false;
    }

    void Face(Vector3 dir)
    {
        if (dir.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 8f * Time.deltaTime);
    }

    void Ground()
    {
        var t = Terrain.activeTerrain; if (!t) return;
        var p = transform.position; p.y = t.SampleHeight(p) + t.transform.position.y; transform.position = p;
    }

    void PickWanderTarget()
    {
        var r = Random.insideUnitCircle * wanderRadius;
        wanderTarget = home + new Vector3(r.x, 0, r.y);
    }

    void Respawn()
    {
        transform.position = home; Health = maxHealth; returning = false; engaged = false; slowTimer = 0; slowFactor = 1f;
        body.localRotation = Quaternion.identity;
    }

    void UpdateVisuals()
    {
        // Idle squash-and-stretch bounce; lunge settles back.
        if (!Dead)
        {
            float s = 1f + Mathf.Sin(Time.time * 6f + home.x) * 0.05f;
            body.localScale = new Vector3(1f / s, s, 1f / s);
            body.localPosition = Vector3.Lerp(body.localPosition, Vector3.zero, 10f * Time.deltaTime);
        }
        hitFlash -= Time.deltaTime;
        for (int i = 0; i < rends.Length; i++)
            rends[i].material.color = hitFlash > 0 ? Color.white
                : Slowed ? Color.Lerp(baseColors[i], new Color(0.55f, 0.8f, 1f), 0.55f) // frosty tint
                : baseColors[i];

        if (barFill)
        {
            var bar = barFill.parent;
            bar.gameObject.SetActive(!Dead && Health < maxHealth);
            if (Camera.main) bar.rotation = Camera.main.transform.rotation;
            float f = Mathf.Clamp01(Health / maxHealth);
            barFill.localScale = new Vector3(f, 1, 1);
            barFill.localPosition = new Vector3((f - 1) * 0.5f, 0, -0.01f);
        }
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
}
