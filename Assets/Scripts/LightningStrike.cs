using UnityEngine;

// Instant lightning: damages the target immediately and draws a jagged,
// flickering arc from the caster's hand to the target, with a flash of light.
public class LightningStrike : MonoBehaviour
{
    const float Life = 0.25f;
    LineRenderer line; Light flash; Vector3 from; Transform to; float toHeight, age;

    public static void Strike(Ability a, Vector3 from, Monster target)
    {
        var stats = Object.FindAnyObjectByType<PlayerStats>();
        float mult = stats ? stats.DamageMultiplier(a) : 1f; // thunderstorms empower lightning
        PlayerStats.Attack(target, Random.Range(a.damage.x, a.damage.y) * mult, a.school, true);
        if (a.slowDuration > 0) target.ApplySlow(a.slowPercent, a.slowDuration);

        var g = new GameObject(a.name + "Arc");
        var ls = g.AddComponent<LightningStrike>();
        ls.from = from; ls.to = target.transform; ls.toHeight = target.radius * 1.2f;

        ls.line = g.AddComponent<LineRenderer>();
        ls.line.positionCount = 12;
        ls.line.material = SpellProjectile.GlowMaterial(Color.white);
        ls.line.startColor = Color.white; ls.line.endColor = a.color;
        ls.line.startWidth = 0.18f; ls.line.endWidth = 0.08f;

        ls.flash = g.AddComponent<Light>();
        ls.flash.color = a.color; ls.flash.range = 12f; ls.flash.intensity = 6f;
        ls.Jag();
    }

    void Update()
    {
        age += Time.deltaTime;
        if (age >= Life || !to) { Destroy(gameObject); return; }
        Jag(); // re-randomize every frame for the flicker
        float k = 1f - age / Life;
        flash.intensity = 6f * k;
        line.widthMultiplier = k;
    }

    void Jag()
    {
        Vector3 end = to ? to.position + Vector3.up * toHeight : from;
        transform.position = Vector3.Lerp(from, end, 0.5f);
        int n = line.positionCount;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)(n - 1);
            Vector3 p = Vector3.Lerp(from, end, t);
            if (i > 0 && i < n - 1) p += Random.insideUnitSphere * 0.45f * Mathf.Sin(t * Mathf.PI);
            line.SetPosition(i, p);
        }
    }
}
