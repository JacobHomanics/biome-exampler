using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Small immediate-mode style kit shared by every HUD element: rounded "glass" panels,
/// soft bars with a trailing damage ghost, pill buttons, switches and shadowed text.
/// </summary>
public static class Ui
{
    // Palette
    public static readonly Color Ink = new Color(0.06f, 0.07f, 0.11f, 0.82f);      // panel fill
    public static readonly Color Edge = new Color(1f, 1f, 1f, 0.10f);              // panel hairline
    public static readonly Color Track = new Color(0f, 0f, 0f, 0.45f);
    public static readonly Color Text = new Color(0.94f, 0.95f, 0.98f);
    public static readonly Color Dim = new Color(0.64f, 0.67f, 0.74f);
    public static readonly Color Accent = new Color(0.45f, 0.62f, 1f);
    public static readonly Color Good = new Color(0.40f, 0.88f, 0.52f);
    public static readonly Color Bad = new Color(1f, 0.44f, 0.40f);
    public static readonly Color Gold = new Color(1f, 0.84f, 0.45f);
    public static readonly Color Health = new Color(0.32f, 0.80f, 0.45f);
    public static readonly Color Mana = new Color(0.30f, 0.52f, 1f);

    // ---- Resolution scaling ----------------------------------------------------
    // The HUD is laid out for a 1280x720 "virtual" screen. Every OnGUI calls Ui.Begin(), which scales the GUI
    // matrix to fit the real window and exposes the virtual size (Ui.W / Ui.H) for edge and centre anchoring.
    public const float RefW = 1280f, RefH = 720f;
    public static float Scale { get; private set; } = 1f;
    public static float W { get; private set; } = RefW;
    public static float H { get; private set; } = RefH;

    public static void Begin()
    {
        Scale = Mathf.Clamp(Mathf.Min(Screen.width / RefW, Screen.height / RefH), 0.75f, 3f);
        W = Screen.width / Scale; H = Screen.height / Scale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
    }

    static Font font;
    static readonly Dictionary<int, GUIStyle> styles = new Dictionary<int, GUIStyle>();
    static readonly Dictionary<string, float> anim = new Dictionary<string, float>();

    // ---- Shapes ----------------------------------------------------------------
    public static void Rounded(Rect r, Color c, float radius)
    {
        if (r.width <= 0 || r.height <= 0) return;
        float rad = Mathf.Min(radius, r.width / 2f, r.height / 2f);
        var prev = GUI.color; GUI.color = Color.white;
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, c, Vector4.zero, new Vector4(rad, rad, rad, rad));
        GUI.color = prev;
    }

    static void RoundedTop(Rect r, Color c, float radius)
    {
        float rad = Mathf.Min(radius, r.width / 2f, r.height);
        var prev = GUI.color; GUI.color = Color.white;
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, c, Vector4.zero, new Vector4(rad, rad, 0, 0));
        GUI.color = prev;
    }

    /// <summary>Soft drop shadow + translucent fill + hairline edge.</summary>
    public static void Panel(Rect r, float radius = 12f, float alpha = 1f)
    {
        Rounded(new Rect(r.x - 2, r.y + 2, r.width + 4, r.height + 4), new Color(0, 0, 0, 0.18f * alpha), radius + 3);
        Rounded(r, new Color(Edge.r, Edge.g, Edge.b, Edge.a * alpha), radius);
        Rounded(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), new Color(Ink.r, Ink.g, Ink.b, Ink.a * alpha), radius - 1);
    }

    // ---- Animation -------------------------------------------------------------
    /// <summary>Eases a value toward a target (advances only on repaint so it is frame-rate independent).</summary>
    public static float Ease(string key, float target, float speed = 10f)
    {
        if (!anim.TryGetValue(key, out float v)) v = target;
        if (Event.current != null && Event.current.type == EventType.Repaint)
            v = Mathf.Lerp(v, target, 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime));
        anim[key] = v;
        return v;
    }

    /// <summary>Follows a target upward instantly and downward slowly: the lingering "damage taken" ghost.</summary>
    public static float Trail(string key, float target, float fallPerSecond = 0.35f)
    {
        if (!anim.TryGetValue(key, out float v)) v = target;
        if (target > v) v = target;
        else if (Event.current != null && Event.current.type == EventType.Repaint) v = Mathf.MoveTowards(v, target, fallPerSecond * Time.unscaledDeltaTime);
        anim[key] = v;
        return v;
    }

    // ---- Text ------------------------------------------------------------------
    static GUIStyle Style(int size, bool bold, TextAnchor align)
    {
        int key = size * 1000 + (bold ? 100 : 0) + (int)align;
        if (styles.TryGetValue(key, out var s)) return s;
        if (font == null)
        {
            // Web players have no OS fonts, so fall back to Unity's built-in font there (and if no OS font is found).
#if !UNITY_WEBGL || UNITY_EDITOR
            font = Font.CreateDynamicFontFromOSFont(new[] { "SF Pro Text", "Helvetica Neue", "Segoe UI", "Arial" }, 14);
            if (font == null || font.fontNames == null || font.fontNames.Length == 0) font = null;
#endif
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        s = new GUIStyle(GUI.skin.label)
        {
            font = font, fontSize = size, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
            alignment = align, wordWrap = false, clipping = TextClipping.Overflow,
            padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0),
        };
        styles[key] = s;
        return s;
    }

    public static void Label(Rect r, string text, int size = 13, Color? color = null, bool bold = false,
                             TextAnchor align = TextAnchor.MiddleLeft, bool shadow = true, bool wrap = false)
    {
        var st = Style(size, bold, align);
        var prevWrap = st.wordWrap; st.wordWrap = wrap;
        var prev = GUI.color;
        if (shadow) { GUI.color = new Color(0, 0, 0, 0.55f); GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, st); }
        GUI.color = color ?? Text;
        GUI.Label(r, text, st);
        GUI.color = prev;
        st.wordWrap = prevWrap;
    }

    public static float TextHeight(string text, float width, int size = 13)
    {
        var st = Style(size, false, TextAnchor.UpperLeft);
        var prev = st.wordWrap; st.wordWrap = true;
        float h = st.CalcHeight(new GUIContent(text), width);
        st.wordWrap = prev;
        return h;
    }

    // ---- Bars ------------------------------------------------------------------
    /// <summary>Rounded resource bar: dark track, trailing ghost, glossy fill, optional left/right text.</summary>
    public static void Bar(Rect r, string key, float frac, Color color, string left = null, string right = null, int fontSize = 12)
    {
        frac = Mathf.Clamp01(frac);
        float rad = r.height / 2f;
        Rounded(r, Track, rad);
        var inner = new Rect(r.x + 1.5f, r.y + 1.5f, r.width - 3f, r.height - 3f);

        float ghost = Trail(key + ".g", frac);
        if (ghost > frac + 0.002f)
            Rounded(new Rect(inner.x, inner.y, Mathf.Max(inner.height, inner.width * ghost), inner.height), new Color(1f, 1f, 1f, 0.35f), rad);

        float shown = Ease(key + ".f", frac, 14f);
        if (shown > 0.002f)
        {
            var fill = new Rect(inner.x, inner.y, Mathf.Max(inner.height, inner.width * shown), inner.height);
            Rounded(fill, color, rad);
            RoundedTop(new Rect(fill.x, fill.y, fill.width, fill.height * 0.5f), new Color(1, 1, 1, 0.16f), rad);
        }
        if (left != null) Label(new Rect(r.x + 10, r.y, r.width - 20, r.height), left, fontSize, Text, true);
        if (right != null) Label(new Rect(r.x + 10, r.y, r.width - 20, r.height), right, fontSize, Text, false, TextAnchor.MiddleRight);
    }

    // ---- Controls --------------------------------------------------------------
    public static bool Hover(Rect r) => r.Contains(Event.current.mousePosition);

    /// <summary>Flat pill button. Returns true when clicked.</summary>
    public static bool Button(Rect r, string text, bool active = false, int size = 12, Color? dot = null)
    {
        bool hov = Hover(r);
        var bg = active ? new Color(Accent.r, Accent.g, Accent.b, 0.30f) : hov ? new Color(1, 1, 1, 0.13f) : new Color(1, 1, 1, 0.06f);
        Rounded(r, bg, r.height / 2f > 12 ? 10 : r.height / 2f);
        if (active) Rounded(new Rect(r.x, r.y, r.width, r.height), new Color(Accent.r, Accent.g, Accent.b, 0.0f), 0);
        float tx = r.x + 12;
        if (dot.HasValue) { Rounded(new Rect(r.x + 12, r.center.y - 4, 8, 8), dot.Value, 4); tx += 16; }
        Label(new Rect(tx, r.y, r.width - (tx - r.x) - 8, r.height), text, size, active ? Color.white : Text, active);
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    /// <summary>iOS-style switch with a label. Returns the new value.</summary>
    public static bool Switch(Rect r, string text, bool on, int size = 13)
    {
        bool hov = Hover(r);
        if (hov) Rounded(r, new Color(1, 1, 1, 0.06f), 8);
        Label(new Rect(r.x + 10, r.y, r.width - 70, r.height), text, size, Text);
        float t = Ease("sw." + text, on ? 1f : 0f, 18f);
        var track = new Rect(r.xMax - 46, r.center.y - 10, 36, 20);
        Rounded(track, Color.Lerp(new Color(1, 1, 1, 0.16f), Accent, t), 10);
        Rounded(new Rect(track.x + 2 + 16 * t, track.y + 2, 16, 16), Color.white, 8);
        if (GUI.Button(r, GUIContent.none, GUIStyle.none)) on = !on;
        return on;
    }

    public static void Divider(float x, float y, float w) =>
        Rounded(new Rect(x, y, w, 1), new Color(1, 1, 1, 0.07f), 0);

    /// <summary>Small rounded key hint, e.g. the "T" in "Weather (T)".</summary>
    public static void KeyCap(Rect r, string key, int size = 10)
    {
        Rounded(r, new Color(1, 1, 1, 0.14f), 4);
        Label(r, key, size, Text, true, TextAnchor.MiddleCenter, false);
    }
}
