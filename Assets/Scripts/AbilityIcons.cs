using UnityEngine;

// Generates a simple painted icon for an ability when none is assigned:
// a school-colored radial background with a symbol (snowflake, flame, star, sword)
// and a bevelled frame, in the style of WoW spell icons.
public static class AbilityIcons
{
    const int N = 64;

    public static Texture2D Generate(DamageSchool school, Color tint, string style = "")
    {
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        Color dark = tint * 0.25f; dark.a = 1;
        Color light = Color.Lerp(tint, Color.white, 0.35f);
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float u = (x + 0.5f) / N * 2 - 1, v = (y + 0.5f) / N * 2 - 1;
            float r = Mathf.Sqrt(u * u + v * v);
            Color c = Color.Lerp(light, dark, Mathf.Clamp01(r * 0.9f));
            float sym = StyleSymbol(style, u, v) ?? Symbol(school, u, v);
            c = Color.Lerp(c, Color.white, sym);
            // Bevelled frame: light top-left edge, dark bottom-right.
            int edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(N - 1 - x, N - 1 - y));
            if (edge < 3) c = (x < N - y) ? Color.Lerp(c, Color.white, 0.35f) : Color.Lerp(c, Color.black, 0.5f);
            if (edge == 0) c = Color.black;
            c.a = 1; px[y * N + x] = c;
        }
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    /// <summary>Rainbow arcing over soft clouds, for the Rainbow buff.</summary>
    public static Texture2D Rainbow()
    {
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float u = (x + 0.5f) / N * 2 - 1, v = (y + 0.5f) / N * 2 - 1;
            Color c = Color.Lerp(new Color(0.35f, 0.6f, 0.95f), new Color(0.7f, 0.88f, 1f), (1 - v) * 0.5f);
            float r = Mathf.Sqrt(u * u + (v + 0.45f) * (v + 0.45f));
            if (r > 0.42f && r < 0.86f && v > -0.55f)
            {
                float t = (r - 0.42f) / 0.44f;                 // 0 = inner (violet) .. 1 = outer (red)
                var band = Color.HSVToRGB(Mathf.Lerp(0.78f, 0f, t), 0.85f, 1f);
                float edgeA = Mathf.Clamp01(Mathf.Min(r - 0.42f, 0.86f - r) * 30f);
                c = Color.Lerp(c, band, edgeA);
            }
            float cloud = 0f;
            foreach (var cc in new[] { new Vector2(-0.62f, -0.6f), new Vector2(-0.35f, -0.7f), new Vector2(0.62f, -0.6f), new Vector2(0.35f, -0.7f) })
                cloud = Mathf.Max(cloud, Mathf.Clamp01((0.26f - Vector2.Distance(new Vector2(u, v), cc)) * 14f));
            c = Color.Lerp(c, Color.white, cloud);
            int edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(N - 1 - x, N - 1 - y));
            if (edge < 3) c = (x < N - y) ? Color.Lerp(c, Color.white, 0.3f) : Color.Lerp(c, Color.black, 0.5f);
            if (edge == 0) c = Color.black;
            c.a = 1; px[y * N + x] = c;
        }
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    /// <summary>A round leather water pouch with a drawstring, for Hizzgig's Famous Pouch.</summary>
    public static Texture2D Pouch(bool green = false)
    {
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float u = (x + 0.5f) / N * 2 - 1, v = (y + 0.5f) / N * 2 - 1;
            Color c = Color.Lerp(new Color(0.16f, 0.30f, 0.45f), new Color(0.35f, 0.6f, 0.75f), (v + 1) * 0.5f);
            // Bulging body.
            float body = Mathf.Clamp01((0.62f - Mathf.Sqrt(u * u + (v + 0.2f) * (v + 0.2f) * 1.1f)) * 12f);
            Color leather = green ? Color.Lerp(new Color(0.08f, 0.3f, 0.1f), new Color(0.35f, 0.75f, 0.3f), Mathf.Clamp01(0.5f + (-u * 0.5f + v * 0.3f)))
                                  : Color.Lerp(new Color(0.38f, 0.22f, 0.1f), new Color(0.72f, 0.45f, 0.22f), Mathf.Clamp01(0.5f + (-u * 0.5f + v * 0.3f)));
            c = Color.Lerp(c, leather, body);
            // Gathered neck and cork.
            float neck = Mathf.Clamp01((0.2f - Mathf.Abs(u)) * 14f) * (v > 0.3f && v < 0.62f ? 1f : 0f);
            c = Color.Lerp(c, green ? new Color(0.15f, 0.45f, 0.15f) : new Color(0.5f, 0.3f, 0.14f), neck);
            float cork = Mathf.Clamp01((0.13f - Mathf.Abs(u)) * 14f) * (v > 0.6f && v < 0.8f ? 1f : 0f);
            c = Color.Lerp(c, new Color(0.85f, 0.7f, 0.45f), cork);
            // Drawstring bow and a water drop on the front.
            float tie = Mathf.Max(Line(u, v, new Vector2(-0.22f, 0.36f), new Vector2(0.22f, 0.36f), 0.03f),
                        Mathf.Max(Line(u, v, new Vector2(0.22f, 0.36f), new Vector2(0.34f, 0.18f), 0.025f),
                                  Line(u, v, new Vector2(-0.22f, 0.36f), new Vector2(-0.34f, 0.18f), 0.025f)));
            c = Color.Lerp(c, green ? new Color(1f, 0.9f, 0.4f) : new Color(0.95f, 0.85f, 0.55f), tie);
            float dr = Mathf.Sqrt(u * u + (v + 0.25f) * (v + 0.25f) * 0.8f);
            float drop = Mathf.Clamp01((0.17f - dr) * 20f) * body;
            c = Color.Lerp(c, new Color(0.55f, 0.85f, 1f), drop);
            int edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(N - 1 - x, N - 1 - y));
            if (edge < 3) c = (x < N - y) ? Color.Lerp(c, Color.white, 0.3f) : Color.Lerp(c, Color.black, 0.5f);
            if (edge == 0) c = Color.black;
            c.a = 1; px[y * N + x] = c;
        }
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    /// <summary>Blazing sun over scorched ground, for the Drought debuff.</summary>
    public static Texture2D Drought()
    {
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float u = (x + 0.5f) / N * 2 - 1, v = (y + 0.5f) / N * 2 - 1;
            Color c = Color.Lerp(new Color(0.55f, 0.18f, 0.08f), new Color(0.95f, 0.55f, 0.15f), (v + 1) * 0.5f);
            float cy = 0.25f, r = Mathf.Sqrt(u * u + (v - cy) * (v - cy)), a = Mathf.Atan2(v - cy, u);
            float rays = (r > 0.5f && r < 0.85f) ? Mathf.Clamp01((Mathf.Abs(Mathf.Sin(a * 6f)) - 0.8f) * 8f) : 0f;
            c = Color.Lerp(c, new Color(1f, 0.85f, 0.3f), rays);
            c = Color.Lerp(c, new Color(1f, 0.95f, 0.55f), Mathf.Clamp01((0.42f - r) * 14f));
            // Cracked, parched earth along the bottom.
            if (v < -0.6f)
            {
                c = Color.Lerp(c, new Color(0.35f, 0.17f, 0.08f), 0.9f);
                float crack = Mathf.Max(Line(u, v, new Vector2(-0.6f, -0.65f), new Vector2(-0.2f, -0.9f), 0.03f),
                              Mathf.Max(Line(u, v, new Vector2(-0.2f, -0.9f), new Vector2(0.25f, -0.7f), 0.03f),
                                        Line(u, v, new Vector2(0.25f, -0.7f), new Vector2(0.65f, -0.95f), 0.03f)));
                c = Color.Lerp(c, new Color(0.1f, 0.05f, 0.03f), crack);
            }
            int edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(N - 1 - x, N - 1 - y));
            if (edge < 3) c = (x < N - y) ? Color.Lerp(c, Color.white, 0.3f) : Color.Lerp(c, Color.black, 0.5f);
            if (edge == 0) c = Color.black;
            c.a = 1; px[y * N + x] = c;
        }
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    /// <summary>Storm-cloud-with-rain icon for the Rainstorm buff.</summary>
    public static Texture2D Rain(bool withLightning, bool snow = false, bool mana = false, bool arcane = false, bool nature = false)
    {
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float u = (x + 0.5f) / N * 2 - 1, v = (y + 0.5f) / N * 2 - 1;
            Color c = nature ? Color.Lerp(new Color(0.2f, 0.5f, 0.2f), new Color(0.05f, 0.18f, 0.06f), (1 - v) * 0.5f)
                           : arcane ? Color.Lerp(new Color(0.6f, 0.2f, 0.6f), new Color(0.2f, 0.05f, 0.25f), (1 - v) * 0.5f)
                           : mana ? Color.Lerp(new Color(0.45f, 0.25f, 0.7f), new Color(0.12f, 0.05f, 0.25f), (1 - v) * 0.5f)
                           : Color.Lerp(new Color(0.35f, 0.42f, 0.55f), new Color(0.12f, 0.15f, 0.22f), (1 - v) * 0.5f);
            // Cloud: three overlapping blobs in the upper half.
            float cloud = Mathf.Max(Smooth(0.32f - Vector2.Distance(new Vector2(u, v), new Vector2(-0.25f, 0.3f))),
                          Mathf.Max(Smooth(0.4f - Vector2.Distance(new Vector2(u, v), new Vector2(0.1f, 0.42f))),
                                    Smooth(0.28f - Vector2.Distance(new Vector2(u, v), new Vector2(0.4f, 0.28f)))));
            cloud = Mathf.Max(cloud, Smooth(Mathf.Min(0.18f - Mathf.Abs(v - 0.15f), 0.65f - Mathf.Abs(u - 0.05f))));
            // Slanted rain streaks below the cloud.
            float rain = 0;
            for (int i = 0; i < 5; i++)
            {
                float rx = -0.5f + i * 0.25f;
                rain = Mathf.Max(rain, Line(u, v, new Vector2(rx, -0.05f), new Vector2(rx - 0.15f, -0.7f + (i % 2) * 0.15f), 0.035f));
            }
            if (mana)
            {
                // Glowing four-point sparkles drifting below the cloud.
                rain = 0;
                Vector2[] motes = { new(-0.45f, -0.3f), new(0.05f, -0.45f), new(0.45f, -0.25f), new(-0.2f, -0.75f), new(0.35f, -0.72f) };
                for (int m = 0; m < motes.Length; m++)
                {
                    float sz = m % 2 == 0 ? 0.16f : 0.11f;
                    var f = motes[m];
                    rain = Mathf.Max(rain, Line(u, v, f + new Vector2(-sz, 0), f + new Vector2(sz, 0), 0.025f));
                    rain = Mathf.Max(rain, Line(u, v, f + new Vector2(0, -sz), f + new Vector2(0, sz), 0.025f));
                    rain = Mathf.Max(rain, Smooth(0.05f - Vector2.Distance(new Vector2(u, v), f)));
                }
                c = Color.Lerp(c, new Color(0.6f, 0.9f, 1f), rain);
            }
            else if (snow)
            {
                // Swap streaks for scattered snowflake dots.
                rain = 0;
                Vector2[] flakes = { new(-0.5f, -0.25f), new(-0.15f, -0.4f), new(0.2f, -0.2f), new(0.5f, -0.45f), new(-0.35f, -0.7f), new(0.05f, -0.72f), new(0.4f, -0.78f) };
                foreach (var f in flakes)
                {
                    rain = Mathf.Max(rain, Line(u, v, f + new Vector2(-0.07f, 0), f + new Vector2(0.07f, 0), 0.025f));
                    rain = Mathf.Max(rain, Line(u, v, f + new Vector2(0, -0.07f), f + new Vector2(0, 0.07f), 0.025f));
                    rain = Mathf.Max(rain, Smooth(0.04f - Vector2.Distance(new Vector2(u, v), f)));
                }
                c = Color.Lerp(c, Color.white, rain);
            }
            else if (nature) c = Color.Lerp(c, new Color(0.6f, 1f, 0.45f), rain);
            else if (arcane) c = Color.Lerp(c, new Color(1f, 0.55f, 0.95f), rain);
            else c = Color.Lerp(c, new Color(0.55f, 0.75f, 1f), rain);
            c = Color.Lerp(c, nature ? new Color(0.75f, 0.92f, 0.68f) : arcane ? new Color(0.95f, 0.7f, 0.95f) : mana ? new Color(0.8f, 0.7f, 1f) : new Color(0.85f, 0.88f, 0.95f), cloud);
            if (withLightning)
            {
                // Yellow bolt striking down out of the cloud.
                float bolt = Mathf.Max(Line(u, v, new Vector2(0.15f, 0.05f), new Vector2(-0.12f, -0.38f), 0.07f),
                             Mathf.Max(Line(u, v, new Vector2(-0.12f, -0.38f), new Vector2(0.1f, -0.42f), 0.06f),
                                       Line(u, v, new Vector2(0.1f, -0.42f), new Vector2(-0.12f, -0.85f), 0.05f)));
                c = Color.Lerp(c, new Color(1f, 0.92f, 0.35f), bolt);
            }
            int edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(N - 1 - x, N - 1 - y));
            if (edge < 3) c = (x < N - y) ? Color.Lerp(c, Color.white, 0.3f) : Color.Lerp(c, Color.black, 0.5f);
            if (edge == 0) c = Color.black;
            c.a = 1; px[y * N + x] = c;
        }
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    // Returns 0..1 coverage of the school's symbol at (u,v) in -1..1 space.
    // Artwork for spells that need something more specific than their school symbol; null = use the school's.
    static float? StyleSymbol(string style, float u, float v)
    {
        switch (style)
        {
            case "wrath":
            {
                // A leaf, tilted 45 degrees, with a vein cut out of it and a spark above.
                float x = (u + v) * 0.7071f, y = (v - u) * 0.7071f;
                float half = 0.34f * Mathf.Sqrt(Mathf.Clamp01(1f - (x / 0.78f) * (x / 0.78f)));
                float leaf = Smooth(half - Mathf.Abs(y));
                float vein = Mathf.Max(Smooth(0.03f - Mathf.Abs(y)) * Mathf.Clamp01((0.7f - Mathf.Abs(x)) * 30f),
                                       Smooth(0.025f - Mathf.Abs(Mathf.Abs(y) - (0.45f - Mathf.Abs(x) * 0.5f) * 0.55f)) * Mathf.Clamp01((0.5f - Mathf.Abs(x)) * 30f) * 0.0f);
                float spark = Mathf.Max(Line(u, v, new Vector2(-0.55f, 0.6f), new Vector2(-0.35f, 0.8f), 0.04f),
                                        Smooth(0.07f - Vector2.Distance(new Vector2(u, v), new Vector2(-0.7f, 0.5f))));
                return Mathf.Max(Mathf.Clamp01(leaf - vein * 0.8f), spark);
            }
            case "retaliate":
            {
                // A sword strike with an impact burst.
                float blade = Line(u, v, new Vector2(-0.6f, -0.6f), new Vector2(0.35f, 0.35f), 0.08f);
                float guard = Line(u, v, new Vector2(-0.5f, -0.1f), new Vector2(-0.1f, -0.5f), 0.07f);
                Vector2 c = new Vector2(0.45f, 0.45f);
                float rr = Vector2.Distance(new Vector2(u, v), c), aa = Mathf.Atan2(v - c.y, u - c.x);
                float burst = Smooth(0.1f + 0.28f * Mathf.Pow(Mathf.Abs(Mathf.Cos(aa * 4f)), 6f) - rr);
                return Mathf.Max(Mathf.Max(blade, guard), burst);
            }
            case "missiles":
            {
                // Three streaking missiles with glowing heads.
                float best = 0;
                Vector2 d = new Vector2(1f, 1f).normalized, p = new Vector2(1f, -1f).normalized;
                float[] offs = { -0.42f, 0f, 0.42f }, lens = { 0.3f, 0.5f, 0.2f };
                for (int i = 0; i < 3; i++)
                {
                    Vector2 head = d * lens[i] + p * offs[i];
                    Vector2 tail = d * (lens[i] - 0.8f) + p * offs[i];
                    best = Mathf.Max(best, Line(u, v, tail, head, 0.035f));
                    best = Mathf.Max(best, Smooth(0.11f - Vector2.Distance(new Vector2(u, v), head)));
                }
                return best;
            }
        }
        return null;
    }

    static float Symbol(DamageSchool school, float u, float v)
    {
        float r = Mathf.Sqrt(u * u + v * v), a = Mathf.Atan2(v, u);
        switch (school)
        {
            case DamageSchool.Frost:
            {
                // Six-armed snowflake: arms + little branches + center hex.
                float best = 0;
                for (int i = 0; i < 6; i++)
                {
                    float ang = i * Mathf.PI / 3f;
                    Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    best = Mathf.Max(best, Line(u, v, Vector2.zero, dir * 0.75f, 0.07f));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Vector2 b0 = dir * 0.45f;
                        Vector2 bd = new Vector2(Mathf.Cos(ang + s * 0.8f), Mathf.Sin(ang + s * 0.8f));
                        best = Mathf.Max(best, Line(u, v, b0, b0 + bd * 0.22f, 0.05f));
                    }
                }
                return Mathf.Max(best, Smooth(0.16f - r));
            }
            case DamageSchool.Fire:
            {
                // Teardrop flame.
                float w = 0.45f * Mathf.Clamp01((0.8f - v) / 1.2f) * Mathf.Sqrt(Mathf.Clamp01((v + 0.7f) / 0.6f));
                return Smooth(w - Mathf.Abs(u + Mathf.Sin(v * 4f) * 0.08f));
            }
            case DamageSchool.Arcane:
            {
                // Four-point star.
                float star = 0.18f + 0.55f * Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 2f)), 8f);
                return Smooth(star - r);
            }
            case DamageSchool.Nature:
            {
                // Zig-zag lightning bolt.
                Vector2[] pts = { new(0.25f, 0.8f), new(-0.2f, 0.1f), new(0.15f, 0.05f), new(-0.3f, -0.8f) };
                float best = 0;
                for (int i = 0; i < pts.Length - 1; i++) best = Mathf.Max(best, Line(u, v, pts[i], pts[i + 1], 0.1f - i * 0.015f));
                return best;
            }
            default:
            {
                // Diagonal sword.
                float blade = Line(u, v, new Vector2(-0.45f, -0.45f), new Vector2(0.6f, 0.6f), 0.08f);
                float guard = Line(u, v, new Vector2(-0.55f, -0.15f), new Vector2(-0.15f, -0.55f), 0.07f);
                return Mathf.Max(blade, guard);
            }
        }
    }

    static float Line(float u, float v, Vector2 a, Vector2 b, float w)
    {
        Vector2 p = new Vector2(u, v), ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Smooth(w - Vector2.Distance(p, a + ab * t));
    }

    static float Smooth(float d) => Mathf.Clamp01(d * 40f + 0.5f); // antialiased edge
}
