using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public enum WeatherType { Clear, LightRain, HeavyRain, LightThunderstorm, HeavyThunderstorm, LightSnow, HeavySnow, LightManaStorm, HeavyManaStorm, LightArcaneStorm, HeavyArcaneStorm, Drought, Rainbow, LightNatureStorm, HeavyNatureStorm }

// Weather that follows the camera and grants the player a matching buff.
// Each kind comes in a light and a heavy version:
// Stat strength: elemental bonuses are +50% (light) / +100% (heavy); heavy also costs -30% hit for +25% crit.
//   Rain          light: visual only.          heavy: -hit, +crit.
//   Thunderstorm  light: +lightning damage.    heavy: +lightning damage, -hit, +crit.
//   Snow          light: +frost damage.        heavy: +frost damage, -hit, +crit.
//   Mana storm    light: +mana regen.          heavy: much more mana regen, -hit, +crit.
// Heavy weather is denser, darker/foggier, and (for thunder) flashes more often.
// T cycles through every type; the on-screen button opens a picker.
public class Weather : MonoBehaviour
{
    public WeatherType type = WeatherType.Clear;
    public float transitionTime = 3f;
    [Header("Heavy weather (any heavy storm)")]
    public float hitPenalty = -0.30f, critBonus = 0.25f;
    [Header("Elemental storms (thunder, snow, nature, arcane): damage bonus for the matching school")]
    public float lightElementBonus = 0.5f, heavyElementBonus = 1.0f;   // +50% / +100%
    [Header("Drought: after this long in the heat you start taking damage every tick")]
    public float droughtDelay = 6f, droughtDamage = 6f, droughtInterval = 2f;
    [Header("Rainbow")]
    public float rainbowCritBonus = 0.30f, rainbowHasteBonus = 0.50f;
    [Header("Mana storm")]
    public float lightManaRegenBonus = 1f, heavyManaRegenBonus = 4f; // +100% / +400%

    // Rain and snow fade independently so switching storm types cross-fades.
    float rainBlend, snowBlend, manaBlend, arcBlend, droBlend, rbBlend, natBlend;
    Transform arc; Material arcMat; Volume rainbowVolume;
    float droughtExposure, droughtTick; int lastCountdown = -1;
    ParticleSystem rain, snow, motes, arcRain, natRain;
    Volume gradeVolume; ColorAdjustments grade; WhiteBalance whiteBalance;
    Color clearSunColor;
    Light sun;
    float clearSunIntensity, clearFogStart, clearFogEnd;
    Color clearFog, clearSky, clearEquator, clearGround;
    float nextFlash, flash;
    PlayerStats stats;
    Texture2D rainIcon, thunderIcon, snowIcon, manaIcon, arcIcon, droughtIcon, rainbowIcon, natIcon;

    public bool Thunder => type == WeatherType.LightThunderstorm || type == WeatherType.HeavyThunderstorm;
    public bool Raining => type == WeatherType.LightRain || type == WeatherType.HeavyRain || Thunder;
    public bool Snowing => type == WeatherType.LightSnow || type == WeatherType.HeavySnow;
    public bool ManaStorm => type == WeatherType.LightManaStorm || type == WeatherType.HeavyManaStorm;
    public bool NatureStorm => type == WeatherType.LightNatureStorm || type == WeatherType.HeavyNatureStorm;
    public bool ArcaneStorm => type == WeatherType.LightArcaneStorm || type == WeatherType.HeavyArcaneStorm;
    public bool Drought => type == WeatherType.Drought;
    /// <summary>Heavy rain and snow make the ground treacherous: moving players can slip.</summary>
    public bool Slippery => type == WeatherType.HeavyRain || type == WeatherType.HeavyThunderstorm || type == WeatherType.HeavySnow;
    float ElementBonus => Heavy ? heavyElementBonus : lightElementBonus;
    public bool Rainbow => type == WeatherType.Rainbow;
    public bool Heavy => type == WeatherType.HeavyRain || type == WeatherType.HeavyThunderstorm || type == WeatherType.HeavySnow || type == WeatherType.HeavyManaStorm || type == WeatherType.HeavyArcaneStorm || type == WeatherType.HeavyNatureStorm;
    /// <summary>How strongly the weather shows: light storms are about half as dense and dark.</summary>
    float Intensity => Heavy || Drought || Rainbow ? 1f : 0.45f;
    bool pickerOpen;

    public static string DisplayName(WeatherType t) => t switch
    {
        WeatherType.LightRain => "Light Rain", WeatherType.HeavyRain => "Heavy Rain",
        WeatherType.LightThunderstorm => "Thunderstorm", WeatherType.HeavyThunderstorm => "Heavy Thunderstorm",
        WeatherType.LightSnow => "Light Snow", WeatherType.HeavySnow => "Blizzard",
        WeatherType.LightManaStorm => "Mana Storm", WeatherType.HeavyManaStorm => "Heavy Mana Storm",
        WeatherType.LightArcaneStorm => "Arcane Storm", WeatherType.HeavyArcaneStorm => "Heavy Arcane Storm",
        WeatherType.LightNatureStorm => "Nature Storm", WeatherType.HeavyNatureStorm => "Heavy Nature Storm",
        WeatherType.Drought => "Drought", WeatherType.Rainbow => "Rainbow",
        _ => "Clear",
    };

    // Look of each weather at full strength.
    struct Look { public float sun, fogStart, fogEnd; public Color fog, sky, equator, ground; }
    static readonly Look RainLook = new Look
    {
        sun = 0.35f, fogStart = 4f, fogEnd = 130f, fog = new Color(0.38f, 0.42f, 0.48f),
        sky = new Color(0.3f, 0.34f, 0.42f), equator = new Color(0.25f, 0.28f, 0.3f), ground = new Color(0.12f, 0.12f, 0.12f),
    };
    // Violet, arcane-lit sky.
    static readonly Look ManaLook = new Look
    {
        sun = 0.55f, fogStart = 6f, fogEnd = 160f, fog = new Color(0.42f, 0.3f, 0.62f),
        sky = new Color(0.55f, 0.4f, 0.85f), equator = new Color(0.4f, 0.3f, 0.6f), ground = new Color(0.18f, 0.12f, 0.28f),
    };
    // Desert: blazing sun, bleached warm sky and a long sandy haze toward the horizon.
    static readonly Look DroughtLook = new Look
    {
        sun = 1.9f, fogStart = 40f, fogEnd = 420f, fog = new Color(0.96f, 0.80f, 0.55f),
        sky = new Color(1f, 0.82f, 0.55f), equator = new Color(0.95f, 0.78f, 0.52f), ground = new Color(0.62f, 0.45f, 0.26f),
    };
    // Fresh, bright and vivid, like the sun breaking through after rain.
    static readonly Look RainbowLook = new Look
    {
        sun = 1.75f, fogStart = 30f, fogEnd = 900f, fog = new Color(0.78f, 0.88f, 0.98f),
        sky = new Color(0.62f, 0.78f, 1f), equator = new Color(0.7f, 0.78f, 0.85f), ground = new Color(0.42f, 0.4f, 0.32f),
    };
    // Magenta, arcane-charged sky.
    // Deep, leafy green.
    static readonly Look NatLook = new Look
    {
        sun = 0.5f, fogStart = 5f, fogEnd = 140f, fog = new Color(0.28f, 0.45f, 0.25f),
        sky = new Color(0.4f, 0.65f, 0.35f), equator = new Color(0.3f, 0.5f, 0.28f), ground = new Color(0.12f, 0.2f, 0.1f),
    };
    static readonly Look ArcLook = new Look
    {
        sun = 0.45f, fogStart = 4f, fogEnd = 130f, fog = new Color(0.5f, 0.22f, 0.55f),
        sky = new Color(0.7f, 0.35f, 0.8f), equator = new Color(0.5f, 0.25f, 0.55f), ground = new Color(0.22f, 0.1f, 0.25f),
    };
    static readonly Look SnowLook = new Look
    {
        sun = 0.8f, fogStart = 0f, fogEnd = 85f, fog = new Color(0.82f, 0.86f, 0.92f),
        sky = new Color(0.75f, 0.8f, 0.9f), equator = new Color(0.65f, 0.68f, 0.75f), ground = new Color(0.45f, 0.47f, 0.52f),
    };

    void Start()
    {
        foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Directional) { sun = l; break; }
        if (sun) { clearSunIntensity = sun.intensity; clearSunColor = sun.color; }
        BuildGrade();
        clearFog = RenderSettings.fogColor; clearFogStart = RenderSettings.fogStartDistance; clearFogEnd = RenderSettings.fogEndDistance;
        clearSky = RenderSettings.ambientSkyColor; clearEquator = RenderSettings.ambientEquatorColor; clearGround = RenderSettings.ambientGroundColor;
        stats = FindAnyObjectByType<PlayerStats>();
        rainIcon = AbilityIcons.Rain(false);
        thunderIcon = AbilityIcons.Rain(true);
        snowIcon = AbilityIcons.Rain(false, true);
        manaIcon = AbilityIcons.Rain(false, false, true);
        arcIcon = AbilityIcons.Rain(false, false, false, true);
        natIcon = AbilityIcons.Rain(false, false, false, false, true);
        droughtIcon = AbilityIcons.Drought();
        rainbowIcon = AbilityIcons.Rainbow();
        BuildRainbow();
        rain = BuildRain();
        snow = BuildSnow();
        motes = BuildMotes();
        arcRain = BuildArcaneRain();
        natRain = BuildNatureRain();
        if (randomOnPlay) RandomWeather();   // a different weather every time Play starts
        rainBlend = Raining ? Intensity : 0; snowBlend = Snowing ? Intensity : 0; manaBlend = ManaStorm ? Intensity : 0; arcBlend = ArcaneStorm ? Intensity : 0; droBlend = Drought ? Intensity : 0; rbBlend = Rainbow ? Intensity : 0; natBlend = NatureStorm ? Intensity : 0;
        Apply();
        UpdateBuff();
    }

    /// <summary>Cycles through every weather type in order, back to Clear.</summary>
    public void Toggle() => Set((WeatherType)(((int)type + 1) % System.Enum.GetValues(typeof(WeatherType)).Length));

    public void Set(WeatherType t) { type = t; autoTimer = autoInterval; UpdateBuff(); }

    [Header("Auto-change")]
    public bool autoChange = true;
    public bool randomOnPlay = true;
    public float autoInterval = 30f;
    float autoTimer = 30f;

    /// <summary>Switches to a random weather different from the current one (a rainbow right after any rainstorm).</summary>
    public void RandomWeather()
    {
        // After a rainstorm (rain or thunder) the sun always breaks through: a rainbow comes next.
        if (Raining) { Set(WeatherType.Rainbow); return; }
        var all = (WeatherType[])System.Enum.GetValues(typeof(WeatherType));
        WeatherType next;
        do next = all[Random.Range(0, all.Length)]; while (next == type);
        Set(next);
    }

    void UpdateBuff()
    {
        if (!stats) return;
        stats.RemoveBuff("weather");
        if (type == WeatherType.Clear) return;

        var b = new Buff { id = "weather", name = DisplayName(type) };
        var text = new System.Text.StringBuilder();
        if (Thunder) { b.lightningDamageMod = ElementBonus; b.icon = thunderIcon; text.Append("The charged air empowers your lightning. "); }
        else if (Snowing) { b.frostDamageMod = ElementBonus; b.icon = snowIcon; text.Append("Bitter cold sharpens your frost magic. "); }
        else if (Rainbow)
        {
            b.critMod = rainbowCritBonus; b.hasteMod = rainbowHasteBonus; b.icon = rainbowIcon;
            text.Append("A brilliant rainbow arcs across the sky, sharpening your strikes and quickening your hands.");
        }
        else if (Drought)
        {
            b.harmful = true; b.icon = droughtIcon;
            text.Append("The scorching sun parches the land. ");
        }
        else if (NatureStorm)
        {
            b.natureDamageMod = ElementBonus; b.icon = natIcon;
            text.Append("Verdant rain pours from the sky, empowering your nature magic. ");
        }
        else if (ArcaneStorm)
        {
            b.arcaneDamageMod = ElementBonus; b.icon = arcIcon;
            text.Append("Arcane energy rains from the sky, amplifying your arcane magic. ");
        }
        else if (ManaStorm)
        {
            b.manaRegenMod = Heavy ? heavyManaRegenBonus : lightManaRegenBonus; b.icon = manaIcon;
            text.Append(Heavy ? "Raw arcane energy surges through the air, flooding you with mana. " : "Motes of arcane energy drift on the wind, quickening your mana. ");
        }
        else b.icon = rainIcon;
        if (Heavy)
        {
            b.hitMod = hitPenalty; b.critMod = critBonus;
            text.Append(NatureStorm ? "The slick, churning downpour makes it hard to land a blow, but the attacks that connect strike true."
                      : ManaStorm || ArcaneStorm ? "The crackling haze makes it hard to land a blow, but the attacks that connect strike true."
                      : Snowing ? "Blinding snow makes it hard to land a blow, but the attacks that connect strike true."
                                : "Driving rain makes it hard to land a blow, but the attacks that connect strike true.");
        }
        if (text.Length == 0) return; // light rain is purely cosmetic: no buff
        b.description = text.ToString().Trim();
        stats.AddBuff(b);
    }

    void Update()
    {
        if (autoChange) { autoTimer -= Time.deltaTime; if (autoTimer <= 0) RandomWeather(); }
        var kb = Keyboard.current;
        if (kb != null && kb.tKey.wasPressedThisFrame) Toggle();

        float step = Time.deltaTime / transitionTime;
        rainBlend = Mathf.MoveTowards(rainBlend, Raining ? Intensity : 0, step);
        snowBlend = Mathf.MoveTowards(snowBlend, Snowing ? Intensity : 0, step);
        manaBlend = Mathf.MoveTowards(manaBlend, ManaStorm ? Intensity : 0, step);
        arcBlend = Mathf.MoveTowards(arcBlend, ArcaneStorm ? Intensity : 0, step);
        natBlend = Mathf.MoveTowards(natBlend, NatureStorm ? Intensity : 0, step);
        droBlend = Mathf.MoveTowards(droBlend, Drought ? Intensity : 0, step);
        rbBlend = Mathf.MoveTowards(rbBlend, Rainbow ? Intensity : 0, step);
        UpdateRainbow();
        UpdateDrought();

        // Both emitters sit centered over the camera so turning never reveals an edge.
        var cam = Camera.main;
        if (cam)
        {
            rain.transform.position = cam.transform.position + Vector3.up * 20f;
            snow.transform.position = cam.transform.position + Vector3.up * 14f;
            motes.transform.position = cam.transform.position + Vector3.down * 4f;
            arcRain.transform.position = cam.transform.position + Vector3.up * 20f;
            natRain.transform.position = cam.transform.position + Vector3.up * 20f;
        }
        // Density falls off faster than the fog/darkening: light weather (0.45) gets ~20% of the particles.
        var re = rain.emission; re.rateOverTime = 9000f * rainBlend * rainBlend;
        var se = snow.emission; se.rateOverTime = 2500f * snowBlend * snowBlend;
        var ae = arcRain.emission; ae.rateOverTime = 7000f * arcBlend * arcBlend;
        var ne = natRain.emission; ne.rateOverTime = 7000f * natBlend * natBlend;
        var me = motes.emission; me.rateOverTime = 1800f * manaBlend * manaBlend;

        // Lightning: double flashes in thunderstorms; more often and brighter when heavy.
        if (Thunder && rainBlend > Intensity * 0.8f && Time.time >= nextFlash)
        {
            flash = Heavy ? 1f : 0.6f;
            nextFlash = Time.time + (Heavy ? Random.Range(4f, 10f) : Random.Range(9f, 18f));
            Invoke(nameof(SecondFlash), 0.12f);
        }
        flash = Mathf.MoveTowards(flash, 0, Time.deltaTime * 4f);
        Apply();
    }

    void SecondFlash() => flash = Heavy ? 0.7f : 0.4f;

    void Apply()
    {
        // Weighted mix of the clear, rain, snow and mana looks.
        float r = rainBlend, s = snowBlend, m = manaBlend, a = arcBlend, d = droBlend, q = rbBlend, n = natBlend, total = r + s + m + a + d + q + n;
        if (total > 1f) { r /= total; s /= total; m /= total; a /= total; d /= total; q /= total; n /= total; total = 1f; }
        float c = 1f - total;
        Color Mix(Color clear, System.Func<Look, Color> pick) => clear * c + pick(RainLook) * r + pick(SnowLook) * s + pick(ManaLook) * m + pick(ArcLook) * a + pick(DroughtLook) * d + pick(RainbowLook) * q + pick(NatLook) * n;
        float MixF(float clear, System.Func<Look, float> pick) => clear * c + pick(RainLook) * r + pick(SnowLook) * s + pick(ManaLook) * m + pick(ArcLook) * a + pick(DroughtLook) * d + pick(RainbowLook) * q + pick(NatLook) * n;

        if (sun) { sun.intensity = MixF(clearSunIntensity, l => l.sun) + flash * 2.5f; sun.color = Color.Lerp(clearSunColor, new Color(1f, 0.9f, 0.68f), d); }
        if (gradeVolume) gradeVolume.weight = d;
        if (rainbowVolume) rainbowVolume.weight = q;
        RenderSettings.fogColor = Color.Lerp(Mix(clearFog, l => l.fog), new Color(0.85f, 0.9f, 1f), flash * 0.6f);
        RenderSettings.fogStartDistance = MixF(clearFogStart, l => l.fogStart);
        RenderSettings.fogEndDistance = MixF(clearFogEnd, l => l.fogEnd);
        RenderSettings.ambientSkyColor = Mix(clearSky, l => l.sky);
        RenderSettings.ambientEquatorColor = Mix(clearEquator, l => l.equator);
        RenderSettings.ambientGroundColor = Mix(clearGround, l => l.ground);
        if (Camera.main) Camera.main.backgroundColor = RenderSettings.fogColor;
    }

    static Material ParticleMaterial(Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        // Switching the surface type in script doesn't update URP's blend state, so set it explicitly.
        m.SetFloat("_Surface", 1);
        m.SetFloat("_Blend", 0);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = 3000;
        m.color = c;
        return m;
    }

    static ParticleSystem BaseSystem(string name, Transform parent, float lifetime, int max, Vector3 area)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true; main.startLifetime = lifetime; main.startSpeed = 0f; main.maxParticles = max;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var shape = ps.shape;
        // A flat, wide box overhead; particles fill the whole volume around the camera.
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = area;
        var em = ps.emission; em.rateOverTime = 0;
        return ps;
    }

    ParticleSystem BuildRain()
    {
        var ps = BaseSystem("Rain", transform, 1.6f, 16000, new Vector3(70f, 2f, 70f));
        var main = ps.main;
        main.startSize = 0.025f;
        main.startColor = new Color(0.8f, 0.85f, 0.95f, 0.7f);
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-3f); vel.y = new ParticleSystem.MinMaxCurve(-30f); vel.z = new ParticleSystem.MinMaxCurve(0f); // slight wind
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.025f; r.lengthScale = 1f;
        r.sharedMaterial = ParticleMaterial(new Color(0.85f, 0.9f, 1f, 0.8f));
        ps.Play();
        return ps;
    }

    // Heat exposure: after the delay the player takes damage on every tick (and regen stays suppressed).
    void UpdateDrought()
    {
        if (!Drought || !stats) { droughtExposure = 0; droughtTick = 0; lastCountdown = -1; return; }
        var ctrl = stats.GetComponent<WowStyleController>();
        if (ctrl == null || ctrl.Dead) { droughtExposure = 0; droughtTick = 0; return; }
        float delay = droughtDelay, dmg = droughtDamage, interval = droughtInterval;
        droughtExposure += Time.deltaTime;
        bool burning = droughtExposure >= delay;
        if (burning)
        {
            droughtTick -= Time.deltaTime;
            if (droughtTick <= 0)
            {
                droughtTick = interval;
                // Hizzgig's pouch: take a drink instead of suffering the heat.
                var inv = stats.GetComponent<Inventory>();
                var sip = inv != null ? inv.TryDrinkPouch() : null;
                if (sip != null)
                {
                    bool verdant = sip.sipSpeedBonus > 0f;
                    CombatText.Incoming(ctrl.transform, Vector3.up * 2.2f,
                        verdant ? $"Verdant Pouch: an invigorating sip! ({inv.PouchCharges} left)" : $"Hizzgig's Pouch: a refreshing drink! ({inv.PouchCharges} left)",
                        verdant ? new Color(0.6f, 1f, 0.5f) : new Color(0.55f, 0.85f, 1f), 0.8f);
                    if (verdant)
                        stats.AddBuff(new Buff
                        {
                            id = "verdant_vigor", name = "Verdant Vigor", icon = sip.icon, duration = sip.sipSpeedDuration,
                            moveSpeedMod = sip.sipSpeedBonus,
                            description = "A sip from Hizzgig's Verdant Pouch fills you with energy.",
                        });
                }
                else ctrl.TakeDamage(dmg);
            }
        }
        // Keep the buff tooltip's countdown current.
        var inv2 = stats.GetComponent<Inventory>();
        int pouch = inv2 ? inv2.PouchCharges : 0;
        int cd = (burning ? -2 : Mathf.CeilToInt(delay - droughtExposure)) * 100 + pouch;
        if (cd != lastCountdown)
        {
            lastCountdown = cd;
            var buff = stats.buffs.Find(x => x.id == "weather");
            if (buff != null)
                buff.description = (burning ? (pouch > 0 ? $"The heat is unbearable, but Hizzgig's Famous Pouch quenches it every {interval:0.#} seconds ({pouch} drinks left). "
                                                          : $"The heat is unbearable! You take {dmg:0} damage every {interval:0.#} seconds. ")
                                            : $"The scorching sun parches the land. Heatstroke sets in in {Mathf.CeilToInt(delay - droughtExposure)}s. "
                                              + (pouch > 0 ? "Your pouch will take the sting out of it. " : ""))
                                   ;
        }
    }

    // Screen-space desert grade: shifts greens toward sand and bleaches the colour; fades in with the drought.
    void BuildGrade()
    {
        var go = new GameObject("DroughtGrade");
        go.transform.SetParent(transform);
        gradeVolume = go.AddComponent<Volume>();
        gradeVolume.isGlobal = true; gradeVolume.priority = 10; gradeVolume.weight = 0f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        grade = profile.Add<ColorAdjustments>(true);
        grade.saturation.Override(-22f);
        grade.contrast.Override(14f);
        grade.postExposure.Override(0.45f);
        grade.colorFilter.Override(new Color(1f, 0.92f, 0.76f));
        // Hue-vs-hue: only the greens (foliage, grass) are pushed toward dry sand; sky and trunks keep their hue.
        var curves = profile.Add<ColorCurves>(true);
        var k = new Keyframe[] { new Keyframe(0f, 0.5f), new Keyframe(0.15f, 0.5f), new Keyframe(0.24f, 0.34f), new Keyframe(0.33f, 0.2f), new Keyframe(0.43f, 0.3f), new Keyframe(0.52f, 0.5f), new Keyframe(1f, 0.5f) };
        curves.hueVsHue.Override(new TextureCurve(new AnimationCurve(k), 0.5f, true, new Vector2(0f, 1f)));
        whiteBalance = profile.Add<WhiteBalance>(true);
        whiteBalance.temperature.Override(28f);
        gradeVolume.sharedProfile = profile;

        // Rainbow: a gentle saturation and brightness lift.
        var rgo = new GameObject("RainbowGrade");
        rgo.transform.SetParent(transform);
        rainbowVolume = rgo.AddComponent<Volume>();
        rainbowVolume.isGlobal = true; rainbowVolume.priority = 9; rainbowVolume.weight = 0f;
        var rp = ScriptableObject.CreateInstance<VolumeProfile>();
        var rg = rp.Add<ColorAdjustments>(true);
        rg.saturation.Override(28f); rg.contrast.Override(8f); rg.postExposure.Override(0.25f);
        rainbowVolume.sharedProfile = rp;
        var cam = Camera.main;
        if (cam && cam.TryGetComponent(out UniversalAdditionalCameraData data)) data.renderPostProcessing = true;
    }

    // The rainbow itself: one big soft-edged arc on a quad, parked far away in a fixed world direction.
    void BuildRainbow()
    {
        const int T = 512;
        var tex = new Texture2D(T, T, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color[T * T];
        for (int y = 0; y < T; y++)
        for (int x = 0; x < T; x++)
        {
            float u = (x + 0.5f) / T - 0.5f, v = (y + 0.5f) / T - 0.5f;
            float r = Mathf.Sqrt(u * u + v * v), col = 0f;
            Color c = Color.white;
            if (v > -0.01f && r > 0.36f && r < 0.46f)
            {
                float t = (r - 0.36f) / 0.10f;            // 0 inner violet .. 1 outer red
                c = Color.HSVToRGB(Mathf.Lerp(0.78f, 0f, t), 0.75f, 1f);
                col = Mathf.Clamp01(Mathf.Min(r - 0.36f, 0.46f - r) * 90f);
                col *= Mathf.Clamp01(v * 40f + 0.4f);      // melt into the horizon
            }
            px[y * T + x] = new Color(c.r, c.g, c.b, col * 0.55f);
        }
        tex.SetPixels(px); tex.Apply();
        arcMat = ParticleMaterial(Color.white);
        arcMat.SetTexture("_BaseMap", tex);
        arcMat.SetFloat("_Cull", 0f);
        arcMat.SetFloat("_ZWrite", 0f);
        arcMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
        arcMat.renderQueue = 3000; // depth-tested at 120 m: nearby trees and hills cover it, the distant mountains sit behind it
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "Rainbow";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform);
        go.transform.localScale = new Vector3(360f, 160f, 1f);
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = arcMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        arc = go.transform;
        go.SetActive(false);
    }

    void UpdateRainbow()
    {
        if (!arc) return;
        var cam = Camera.main;
        bool show = rbBlend > 0.01f && cam;
        if (arc.gameObject.activeSelf != show) arc.gameObject.SetActive(show);
        if (!show) return;
        // Opposite the sun, as a real rainbow is, so it sits in front of a player facing away from the sun.
        Vector3 dir = sun ? -sun.transform.forward : Vector3.forward; dir.y = 0; dir = dir.sqrMagnitude < 0.01f ? Vector3.forward : dir.normalized;
        arc.position = cam.transform.position + dir * 120f + Vector3.down * 3f;
        arc.rotation = Quaternion.LookRotation(dir);
        arcMat.SetColor("_BaseColor", new Color(1, 1, 1, rbBlend));
    }

    ParticleSystem BuildArcaneRain()
    {
        // Glowing magenta/cyan streaks of arcane energy falling like rain, with a flat box over the camera.
        var ps = BaseSystem("ArcaneRain", transform, 1.8f, 14000, new Vector3(70f, 2f, 70f));
        var main = ps.main;
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.045f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.4f, 0.95f, 0.9f), new Color(0.6f, 0.5f, 1f, 0.9f));
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-2f, 2f); vel.y = new ParticleSystem.MinMaxCurve(-24f, -16f); vel.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f; r.lengthScale = 1f;
        var mat = ParticleMaterial(Color.white);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One); // additive glow
        r.sharedMaterial = mat;
        ps.Play();
        return ps;
    }

    ParticleSystem BuildNatureRain()
    {
        // Glowing green streaks of living nature energy falling like rain, with a flat box over the camera.
        var ps = BaseSystem("NatureRain", transform, 1.8f, 14000, new Vector3(70f, 2f, 70f));
        var main = ps.main;
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.045f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.4f, 1f, 0.35f, 0.9f), new Color(0.75f, 1f, 0.4f, 0.9f));
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-2f, 2f); vel.y = new ParticleSystem.MinMaxCurve(-24f, -16f); vel.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f; r.lengthScale = 1f;
        var mat = ParticleMaterial(Color.white);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One); // additive glow
        r.sharedMaterial = mat;
        ps.Play();
        return ps;
    }

    ParticleSystem BuildMotes()
    {
        // Glowing arcane motes that rise and swirl around the player.
        var ps = BaseSystem("ManaMotes", transform, 5f, 9000, new Vector3(50f, 2f, 50f));
        var main = ps.main;
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.45f, 1f, 1f), new Color(0.4f, 0.85f, 1f, 1f));
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f); vel.y = new ParticleSystem.MinMaxCurve(1.2f, 2.6f); vel.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        var noise = ps.noise; noise.enabled = true; noise.strength = 1.2f; noise.frequency = 0.5f; noise.scrollSpeed = 0.5f;
        // Twinkle: fade in, pulse, fade out.
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                  new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(1, 0.75f), new GradientAlphaKey(0, 1) });
        col.color = g;
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        var mat = ParticleMaterial(Color.white);
        mat.SetTexture("_BaseMap", SoftDot());
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One); // additive glow
        r.sharedMaterial = mat;
        ps.Play();
        return ps;
    }

    ParticleSystem BuildSnow()
    {
        // Slow, drifting flakes: ~14 m of fall at ~2.5 m/s.
        var ps = BaseSystem("Snow", transform, 6f, 20000, new Vector3(60f, 2f, 60f));
        var main = ps.main;
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.35f);
        main.startColor = new Color(1f, 1f, 1f, 1f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-1.2f, -0.4f); vel.y = new ParticleSystem.MinMaxCurve(-2.8f, -2.0f); vel.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
        // Turbulence makes flakes swirl and flutter instead of falling straight.
        var noise = ps.noise; noise.enabled = true; noise.strength = 0.8f; noise.frequency = 0.4f; noise.scrollSpeed = 0.3f;
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        var mat = ParticleMaterial(new Color(1f, 1f, 1f, 0.9f));
        mat.SetTexture("_BaseMap", SoftDot());   // round, soft-edged flakes instead of squares
        r.sharedMaterial = mat;
        ps.Play();
        return ps;
    }

    // A white dot that fades out toward the edge.
    static Texture2D SoftDot()
    {
        const int N = 32;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f)) / (N / 2f);
            float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a); // smoothstep falloff
            tex.SetPixel(x, y, new Color(1, 1, 1, a));
        }
        tex.Apply();
        return tex;
    }

    // ---- Picker: choose a base effect, then toggle Heavy (and Lightning for rain). ----
    enum Base { Clear, Rain, Snow, Mana, Arcane, Drought, Rainbow, Nature }
    static readonly string[] BaseNames = { "Clear", "Rain", "Snow", "Mana Storm", "Arcane Storm", "Drought", "Rainbow", "Nature Storm" };
    bool optHeavy, optLightning;

    static Base BaseOf(WeatherType t) => t switch
    {
        WeatherType.LightRain or WeatherType.HeavyRain or WeatherType.LightThunderstorm or WeatherType.HeavyThunderstorm => Base.Rain,
        WeatherType.LightSnow or WeatherType.HeavySnow => Base.Snow,
        WeatherType.LightManaStorm or WeatherType.HeavyManaStorm => Base.Mana,
        WeatherType.LightArcaneStorm or WeatherType.HeavyArcaneStorm => Base.Arcane,
        WeatherType.Drought => Base.Drought,
        WeatherType.Rainbow => Base.Rainbow,
        WeatherType.LightNatureStorm or WeatherType.HeavyNatureStorm => Base.Nature,
        _ => Base.Clear,
    };

    static WeatherType Compose(Base b, bool heavy, bool lightning) => b switch
    {
        Base.Rain => lightning ? (heavy ? WeatherType.HeavyThunderstorm : WeatherType.LightThunderstorm)
                               : (heavy ? WeatherType.HeavyRain : WeatherType.LightRain),
        Base.Snow => heavy ? WeatherType.HeavySnow : WeatherType.LightSnow,
        Base.Mana => heavy ? WeatherType.HeavyManaStorm : WeatherType.LightManaStorm,
        Base.Arcane => heavy ? WeatherType.HeavyArcaneStorm : WeatherType.LightArcaneStorm,
        Base.Drought => WeatherType.Drought,
        Base.Rainbow => WeatherType.Rainbow,
        Base.Nature => heavy ? WeatherType.HeavyNatureStorm : WeatherType.LightNatureStorm,
        _ => WeatherType.Clear,
    };

    static readonly Color[] BaseColors = {
        new Color(0.7f, 0.74f, 0.8f), new Color(0.5f, 0.7f, 1f), new Color(0.85f, 0.93f, 1f),
        new Color(0.68f, 0.52f, 1f), new Color(1f, 0.5f, 0.88f), new Color(1f, 0.66f, 0.28f), new Color(0.55f, 0.95f, 0.7f), new Color(0.45f, 0.9f, 0.35f) };

    void OnGUI()
    {
        Ui.Begin();
        GUI.depth = -4;   // the dropdown sits above the Character pane
        // Weather control, top right under the buffs: a pill showing the active weather, opening a dropdown.
        var cur = BaseOf(type);
        var r = new Rect(Ui.W - 16 - 250, 84, 250, 34);
        bool hov = Ui.Hover(r);
        Ui.Panel(r, 17, 0.95f);
        if (hov) Ui.Rounded(r, new Color(1, 1, 1, 0.06f), 17);
        Ui.Rounded(new Rect(r.x + 14, r.center.y - 5, 10, 10), BaseColors[(int)cur], 5);
        Ui.Label(new Rect(r.x + 32, r.y, 160, r.height), DisplayName(type), 13, Ui.Text, true);
        Ui.KeyCap(new Rect(r.xMax - 58, r.y + 9, 16, 16), "T");
        Ui.Label(new Rect(r.xMax - 34, r.y, 24, r.height), pickerOpen ? "▴" : "▾", 12, Ui.Dim, false, TextAnchor.MiddleCenter, false);
        if (GUI.Button(r, GUIContent.none, GUIStyle.none)) pickerOpen = !pickerOpen;
        if (!pickerOpen) return;

        // Keep the toggles in step with the active weather (e.g. after pressing T).
        if (cur != Base.Clear && cur != Base.Drought && cur != Base.Rainbow) { optHeavy = Heavy; optLightning = Thunder; }

        // Compact rows on short screens so the dropdown fits under the pill at 960x540.
        float rowH = Ui.H < 640 ? 25 : 32, tgH = Ui.H < 640 ? 28 : 34;
        const float pad = 10;
        int toggles = cur == Base.Clear || cur == Base.Drought || cur == Base.Rainbow ? 0 : cur == Base.Rain ? 2 : 1;
        float h = pad + 20 + BaseNames.Length * (rowH + 2) + (toggles > 0 ? 12 + toggles * tgH : 0)
                  + 12 + tgH + (autoChange ? 16 : 0) + pad;
        var box = new Rect(r.x, r.yMax + 8, r.width, h);
        Ui.Panel(box, 14);
        float x = box.x + pad, y = box.y + pad, iw = box.width - pad * 2;
        Ui.Label(new Rect(x + 4, y, iw, 18), "EFFECT", 10, Ui.Dim, true); y += 20;
        for (int i = 0; i < BaseNames.Length; i++)
        {
            if (Ui.Button(new Rect(x, y, iw, rowH), BaseNames[i], cur == (Base)i, 13, BaseColors[i]))
            {
                var nb = (Base)i;
                Set(Compose(nb, optHeavy, optLightning && nb == Base.Rain));
            }
            y += rowH + 2;
        }

        if (toggles > 0)
        {
            y += 4; Ui.Divider(x, y, iw); y += 8;
            bool hv = Ui.Switch(new Rect(x, y, iw, 26), "Heavy", optHeavy); y += tgH;
            bool lg = optLightning;
            if (cur == Base.Rain) { lg = Ui.Switch(new Rect(x, y, iw, 26), "Lightning", optLightning); y += tgH; }
            if (hv != optHeavy || lg != optLightning)
            {
                optHeavy = hv; optLightning = lg;
                Set(Compose(cur, hv, lg && cur == Base.Rain));
            }
        }

        // Automatic weather: picks something new at random every autoInterval seconds.
        y += 4; Ui.Divider(x, y, iw); y += 8;
        bool auto = Ui.Switch(new Rect(x, y, iw, 26), "Auto-change", autoChange); y += tgH;
        if (auto != autoChange) { autoChange = auto; autoTimer = autoInterval; }
        if (autoChange)
            Ui.Label(new Rect(x + 10, y - 6, iw, 16), $"Random every {autoInterval:0}s · next in {Mathf.CeilToInt(autoTimer)}s", 11, Ui.Dim, false, TextAnchor.MiddleLeft, false);
    }

    void OnDisable()
    {
        // Leave the scene's lighting as it was when play stops.
        rainBlend = snowBlend = manaBlend = arcBlend = droBlend = rbBlend = natBlend = 0; flash = 0; Apply();
    }
}
