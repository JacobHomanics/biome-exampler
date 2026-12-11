using UnityEngine;

// Homing spell bolt: flies to its target, then applies damage and the ability's slow.
public class SpellProjectile : MonoBehaviour
{
    Ability ability; Monster target;

    public static Material GlowMaterial(Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = c };
        return m;
    }

    public static void Launch(Ability a, Vector3 from, Monster target, float scale = 1f)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(g.GetComponent<Collider>());
        g.name = a.name + "Bolt";
        g.transform.position = from;
        g.transform.localScale = Vector3.one * 0.45f * scale;
        g.GetComponent<Renderer>().sharedMaterial = GlowMaterial(a.color);

        var trail = g.AddComponent<TrailRenderer>();
        trail.time = 0.35f; trail.startWidth = 0.4f * scale; trail.endWidth = 0f;
        trail.material = GlowMaterial(a.color);
        trail.startColor = a.color; trail.endColor = new Color(1, 1, 1, 0);

        var light = g.AddComponent<Light>();
        light.color = a.color; light.range = 6f * scale; light.intensity = 3f * scale;

        var p = g.AddComponent<SpellProjectile>(); p.ability = a; p.target = target;
    }

    void Update()
    {
        if (!target || target.Dead) { Destroy(gameObject); return; }
        Vector3 aim = target.transform.position + Vector3.up * target.radius * 1.2f;
        Vector3 d = aim - transform.position;
        float step = ability.projectileSpeed * Time.deltaTime;
        transform.Rotate(0, 0, 720f * Time.deltaTime);
        if (d.magnitude <= step + 0.2f) { Hit(); return; }
        transform.position += d.normalized * step;
    }

    void Hit()
    {
        var stats = Object.FindAnyObjectByType<PlayerStats>();
        float mult = stats ? stats.DamageMultiplier(ability) : 1f; // e.g. snowstorms empower frost
        PlayerStats.Attack(target, Random.Range(ability.damage.x, ability.damage.y) * mult, ability.school, true);
        if (ability.slowDuration > 0) target.ApplySlow(ability.slowPercent, ability.slowDuration);
        Burst(transform.position, ability.color);
        Destroy(gameObject);
    }

    // Quick shatter effect: a few shards that fly out and shrink.
    static void Burst(Vector3 at, Color c)
    {
        var mat = GlowMaterial(c);
        for (int i = 0; i < 8; i++)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(s.GetComponent<Collider>());
            s.GetComponent<Renderer>().sharedMaterial = mat;
            s.transform.position = at; s.transform.localScale = Vector3.one * 0.18f;
            s.transform.rotation = Random.rotation;
            s.AddComponent<Shard>().vel = Random.onUnitSphere * 5f + Vector3.up * 2f;
        }
    }

    class Shard : MonoBehaviour
    {
        public Vector3 vel; float age;
        void Update()
        {
            age += Time.deltaTime; vel += Vector3.down * 9f * Time.deltaTime;
            transform.position += vel * Time.deltaTime;
            transform.localScale = Vector3.one * 0.18f * (1f - age / 0.5f);
            if (age > 0.5f) Destroy(gameObject);
        }
    }
}
