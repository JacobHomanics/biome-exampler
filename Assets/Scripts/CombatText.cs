using System.Collections.Generic;
using UnityEngine;

// WoW-style floating combat text, drawn in screen space so it stays readable at any
// distance. Outgoing damage pops above the target and arcs up; incoming damage
// scrolls straight up over the player in red. Text is outlined for contrast.
public class CombatText : MonoBehaviour
{
    public enum Kind { Outgoing, Incoming }

    class Entry
    {
        public Vector3 world; public Transform follow; public Vector3 offset;
        public string text; public Color color; public float size, age, life; public Kind kind;
        public float drift; // sideways arc for outgoing numbers
        public bool crit;
        public Vector2 stack; // screen offset so simultaneous numbers don't overlap
    }

    static CombatText instance;
    readonly List<Entry> entries = new List<Entry>();
    GUIStyle style;

    static CombatText Instance
    {
        get
        {
            if (!instance) instance = new GameObject("CombatText").AddComponent<CombatText>();
            return instance;
        }
    }

    /// <summary>Damage dealt to something at <paramref name="worldPos"/>.</summary>
    public static void Spawn(Vector3 worldPos, string msg, Color color, float size = 1f, bool crit = false)
        => Instance.Add(worldPos, null, msg, color, size, Kind.Outgoing, default, crit);

    /// <summary>Damage taken by the player (or anything that follows <paramref name="follow"/>).</summary>
    public static void Incoming(Transform follow, Vector3 offset, string msg, Color color, float size = 1f, bool crit = false)
        => Instance.Add(follow.position + offset, follow, msg, color, size, Kind.Incoming, offset, crit);

    void Add(Vector3 pos, Transform follow, string msg, Color color, float size, Kind kind, Vector3 offset = default, bool crit = false)
    {
        // Numbers spawned close together in time and place stack upward instead of overlapping.
        int recent = 0;
        foreach (var o in entries)
            if (o.kind == kind && o.age < (o.crit ? 1.2f : 0.6f) && Vector3.Distance(o.follow ? o.follow.position + o.offset : o.world, pos) < 3f) recent++;
        var stack = new Vector2(recent % 2 == 0 ? 0 : (recent % 4 == 1 ? 45 : -45), -(crit ? 52f : 34f) * recent);
        entries.Add(new Entry
        {
            stack = stack,
            crit = crit,
            world = pos, follow = follow, offset = offset, text = msg, color = color, size = size, kind = kind,
            life = (kind == Kind.Incoming ? 1.6f : 1.3f) + (crit ? 0.4f : 0f),
            drift = kind == Kind.Outgoing ? Random.Range(-1f, 1f) : Random.Range(-0.3f, 0.3f),
        });
    }

    void Update()
    {
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            entries[i].age += Time.deltaTime;
            if (entries[i].age >= entries[i].life) entries.RemoveAt(i);
        }
    }

    void OnGUI()
    {
        Ui.Begin();
        var cam = Camera.main;
        if (!cam || entries.Count == 0) return;
        if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };

        foreach (var e in entries)
        {
            Vector3 anchor = e.follow ? e.follow.position + e.offset : e.world;
            Vector3 sp = cam.WorldToScreenPoint(anchor);
            if (sp.z < 0) continue; // behind the camera
            float t = e.age / e.life;
            Vector2 p = new Vector2(sp.x, Screen.height - sp.y) / Ui.Scale + e.stack;

            float fontScale;
            if (e.crit)
            {
                // Crit: slam in huge, bounce a few times as it settles, hold, then float up.
                float bounce = Mathf.Exp(-t * 9f) * Mathf.Cos(t * 38f);
                fontScale = 1.7f + 1.3f * bounce;
                float rise = Mathf.Clamp01((t - 0.35f) / 0.65f);
                p += new Vector2(e.drift * 20f * rise, (e.kind == Kind.Incoming ? -110f : -60f) * rise);
            }
            else if (e.kind == Kind.Outgoing)
            {
                // Pop in big, settle, arc up and to the side.
                fontScale = t < 0.08f ? Mathf.Lerp(2.0f, 1.0f, t / 0.08f) : 1f;
                p += new Vector2(e.drift * 60f * t, -90f * t);
            }
            else
            {
                // Scroll steadily upward.
                fontScale = 1f;
                p += new Vector2(e.drift * 30f, -140f * t);
            }
            style.fontSize = Mathf.RoundToInt(26 * e.size * fontScale);
            float alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;

            var r = new Rect(p.x - 150, p.y - 30, 300, 60);
            // Outline: draw dark copies offset around the text.
            style.normal.textColor = new Color(0, 0, 0, alpha * 0.9f);
            for (int dx = -2; dx <= 2; dx += 2)
            for (int dy = -2; dy <= 2; dy += 2)
                if (dx != 0 || dy != 0) GUI.Label(new Rect(r.x + dx, r.y + dy, r.width, r.height), e.text, style);
            var c = e.color; c.a = alpha;
            style.normal.textColor = c;
            GUI.Label(r, e.text, style);
        }
    }
}
