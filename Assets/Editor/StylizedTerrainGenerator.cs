using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Builds a WoW-style zone: a grassy valley of rolling hills with a lake,
// ringed by tall stylized mountains, painted with saturated hand-painted-like
// layers and dotted with chunky cartoon trees.
public static class StylizedTerrainGenerator
{
    const string Root = "Assets/StylizedTerrain";
    const int Res = 513;
    const float Size = 1000f, Height = 220f;

    [MenuItem("Tools/Generate Stylized Terrain")]
    public static void Generate()
    {
        Directory.CreateDirectory(Root);
        Random.InitState(1337);

        // --- Terrain data ----------------------------------------------------
        var data = new TerrainData { heightmapResolution = Res, alphamapResolution = 512 };
        data.size = new Vector3(Size, Height, Size);
        var h = new float[Res, Res];
        for (int y = 0; y < Res; y++)
        for (int x = 0; x < Res; x++)
        {
            float u = x / (float)(Res - 1), v = y / (float)(Res - 1);
            float dx = u - 0.5f, dy = v - 0.5f;
            float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f; // 0 center, 1 edge

            float hills = Fbm(u * 6f, v * 6f, 4) * 0.10f + 0.06f;
            // Mountain ring: rises steeply past r~0.7, ridged noise for peaks.
            float ring = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.95f, r));
            float ridge = 1f - Mathf.Abs(Fbm(u * 5f + 10f, v * 5f + 10f, 5) * 2f - 1f);
            float mountains = ring * (0.45f + ridge * 0.5f);
            // Lake basin, offset from center.
            float ld = Vector2.Distance(new Vector2(u, v), new Vector2(0.42f, 0.55f));
            float lake = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.03f, 0.11f, ld)) * 0.07f;

            float hgt = Mathf.Max(0f, hills + mountains - lake);
            // Terrace slightly for the chunky, sculpted WoW look.
            float t = hgt * 40f;
            hgt = Mathf.Lerp(hgt, (Mathf.Floor(t) + Mathf.SmoothStep(0, 1, t - Mathf.Floor(t))) / 40f, 0.5f);
            h[y, x] = hgt;
        }
        data.SetHeights(0, 0, h);
        AssetDatabase.DeleteAsset($"{Root}/ZoneTerrain.asset");
        AssetDatabase.CreateAsset(data, $"{Root}/ZoneTerrain.asset");

        // --- Layers (procedural painterly textures) --------------------------
        var layers = new[]
        {
            Layer("Grass", new Color(0.35f, 0.62f, 0.18f), new Color(0.55f, 0.78f, 0.25f), 12),
            Layer("Meadow", new Color(0.55f, 0.70f, 0.20f), new Color(0.78f, 0.80f, 0.30f), 10),
            Layer("Dirt", new Color(0.50f, 0.36f, 0.20f), new Color(0.68f, 0.52f, 0.30f), 8),
            Layer("Rock", new Color(0.42f, 0.40f, 0.45f), new Color(0.62f, 0.58f, 0.55f), 20),
            Layer("Snow", new Color(0.85f, 0.90f, 1.00f), new Color(1f, 1f, 1f), 16),
        };
        data.terrainLayers = layers;

        int A = data.alphamapResolution;
        var maps = new float[A, A, layers.Length];
        for (int y = 0; y < A; y++)
        for (int x = 0; x < A; x++)
        {
            float u = x / (float)(A - 1), v = y / (float)(A - 1);
            float ht = data.GetInterpolatedHeight(u, v) / Height;
            float slope = data.GetSteepness(u, v);
            float n = Mathf.PerlinNoise(u * 20f, v * 20f);

            float snow = Mathf.InverseLerp(0.62f, 0.72f, ht + n * 0.05f) * (slope < 40 ? 1 : 0.3f);
            float rock = Mathf.InverseLerp(22f, 38f, slope);
            float dirt = Mathf.InverseLerp(0.03f, 0.0f, ht) // lake shore
                       + Mathf.Max(0, Mathf.PerlinNoise(u * 9 + 3, v * 9 + 3) - 0.68f) * 3f; // paths/patches
            float meadow = Mathf.Clamp01(Mathf.PerlinNoise(u * 7 + 50, v * 7 + 50) * 1.6f - 0.6f);
            float grass = 1f;

            float[] w = { grass, meadow, dirt, rock, snow };
            // Higher layers override lower ones.
            w[0] *= (1 - meadow);
            for (int i = 0; i < 2; i++) { w[i] *= (1 - Mathf.Clamp01(dirt)) * (1 - rock) * (1 - snow); }
            w[2] = Mathf.Clamp01(dirt) * (1 - rock) * (1 - snow);
            w[3] = rock * (1 - snow);
            float sum = 0; foreach (var f in w) sum += f;
            for (int i = 0; i < w.Length; i++) maps[y, x, i] = sum > 0 ? w[i] / sum : (i == 0 ? 1 : 0);
        }
        data.SetAlphamaps(0, 0, maps);
        data.SetBaseMapDirty();

        // --- Trees -----------------------------------------------------------
        data.treePrototypes = new[]
        {
            new TreePrototype { prefab = Tree("OakTree", new Color(0.30f, 0.62f, 0.15f), false) },
            new TreePrototype { prefab = Tree("PineTree", new Color(0.12f, 0.40f, 0.20f), true) },
        };
        var trees = new System.Collections.Generic.List<TreeInstance>();
        for (int i = 0; i < 6000 && trees.Count < 900; i++)
        {
            float u = Random.value, v = Random.value;
            float ht = data.GetInterpolatedHeight(u, v) / Height;
            if (ht < 0.05f || ht > 0.55f || data.GetSteepness(u, v) > 28f) continue;
            if (Mathf.PerlinNoise(u * 8f, v * 8f) < 0.45f) continue; // clustered forests
            bool pine = ht > 0.25f;
            float s = Random.Range(0.8f, 1.4f);
            trees.Add(new TreeInstance
            {
                prototypeIndex = pine ? 1 : 0,
                position = new Vector3(u, 0, v),
                widthScale = s, heightScale = s,
                rotation = Random.value * Mathf.PI * 2,
                color = Color.white, lightmapColor = Color.white,
            });
        }
        data.SetTreeInstances(trees.ToArray(), true);

        // --- Scene objects ---------------------------------------------------
        var old = GameObject.Find("Zone Terrain"); if (old) Object.DestroyImmediate(old);
        var go = Terrain.CreateTerrainGameObject(data);
        go.name = "Zone Terrain";
        go.transform.position = new Vector3(-Size / 2, 0, -Size / 2);
        var terrain = go.GetComponent<Terrain>();
        terrain.treeDistance = 1500; terrain.treeBillboardDistance = 400; terrain.basemapDistance = 1500;

        var oldW = GameObject.Find("Lake"); if (oldW) Object.DestroyImmediate(oldW);
        var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
        water.name = "Lake";
        Object.DestroyImmediate(water.GetComponent<Collider>());
        water.transform.position = new Vector3((0.42f - 0.5f) * Size, Height * 0.035f, (0.55f - 0.5f) * Size);
        water.transform.localScale = Vector3.one * 14f;
        water.GetComponent<Renderer>().sharedMaterial = Mat("Water", new Color(0.15f, 0.55f, 0.75f, 0.8f), 0.9f, true);

        // Warm sun, saturated sky, soft distance fog.
        var sun = Object.FindAnyObjectByType<Light>();
        if (sun && sun.type == LightType.Directional)
        {
            sun.color = new Color(1f, 0.92f, 0.75f);
            sun.intensity = 1.6f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.70f, 0.95f);
        RenderSettings.ambientEquatorColor = new Color(0.55f, 0.60f, 0.45f);
        RenderSettings.ambientGroundColor = new Color(0.25f, 0.22f, 0.15f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.62f, 0.75f, 0.92f);
        RenderSettings.fogStartDistance = 350f;
        RenderSettings.fogEndDistance = 1800f;

        var cam = Camera.main;
        if (cam)
        {
            cam.transform.position = new Vector3(-20f, 90f, -330f);
            cam.transform.rotation = Quaternion.Euler(14f, 8f, 0f);
            cam.farClipPlane = 2000f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
        }

        AssetDatabase.SaveAssets();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/StylizedZone.unity");
        Debug.Log($"Stylized terrain generated with {trees.Count} trees.");
    }

    static float Fbm(float x, float y, int oct)
    {
        float a = 0.5f, f = 1f, s = 0f, n = 0f;
        for (int i = 0; i < oct; i++) { s += Mathf.PerlinNoise(x * f, y * f) * a; n += a; a *= 0.5f; f *= 2f; }
        return s / n;
    }

    static TerrainLayer Layer(string name, Color a, Color b, float tile)
    {
        const int N = 256;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, true);
        float off = name.GetHashCode() % 100;
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            // Tileable painterly blotches: sample noise on a torus.
            float ax = x / (float)N * Mathf.PI * 2, ay = y / (float)N * Mathf.PI * 2;
            float n = Mathf.PerlinNoise(Mathf.Cos(ax) * 2 + off, Mathf.Sin(ax) * 2 + Mathf.Cos(ay) * 2)
                    * 0.6f + Mathf.PerlinNoise(Mathf.Sin(ay) * 6 + off, Mathf.Cos(ax) * 6) * 0.4f;
            n = Mathf.Lerp(n, Mathf.Round(n * 4f) / 4f, 0.5f) * 0.7f + 0.15f; // posterize for a hand-painted feel
            tex.SetPixel(x, y, Color.Lerp(a, b, n));
        }
        tex.Apply();
        string path = $"{Root}/{name}.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        AssetDatabase.ImportAsset(path);
        var layer = new TerrainLayer
        {
            diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path),
            tileSize = new Vector2(tile, tile),
            smoothness = 0f,
        };
        AssetDatabase.CreateAsset(layer, $"{Root}/{name}.terrainlayer");
        return layer;
    }

    static Material Mat(string name, Color c, float smooth = 0f, bool transparent = false)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var m = new Material(shader) { color = c };
        m.SetFloat("_Smoothness", smooth);
        if (transparent)
        {
            m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        AssetDatabase.CreateAsset(m, $"{Root}/{name}.mat");
        return m;
    }

    static GameObject Tree(string name, Color leaf, bool pine)
    {
        var root = new GameObject(name);
        var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        trunk.transform.SetParent(root.transform);
        trunk.transform.localPosition = new Vector3(0, 2.5f, 0);
        trunk.transform.localScale = new Vector3(0.9f, 2.5f, 0.9f);
        trunk.GetComponent<Renderer>().sharedMaterial = Mat(name + "_Bark", new Color(0.40f, 0.25f, 0.13f));
        Object.DestroyImmediate(trunk.GetComponent<Collider>());
        var leafMat = Mat(name + "_Leaves", leaf);
        int parts = pine ? 3 : 4;
        for (int i = 0; i < parts; i++)
        {
            var c = GameObject.CreatePrimitive(pine ? PrimitiveType.Cylinder : PrimitiveType.Sphere);
            c.transform.SetParent(root.transform);
            Object.DestroyImmediate(c.GetComponent<Collider>());
            c.GetComponent<Renderer>().sharedMaterial = leafMat;
            if (pine)
            {
                float w = 5f - i * 1.4f;
                c.transform.localPosition = new Vector3(0, 6f + i * 2.6f, 0);
                c.transform.localScale = new Vector3(w, 1.3f, w);
            }
            else
            {
                var o = i == 0 ? Vector3.zero : Quaternion.Euler(0, i * 120, 0) * new Vector3(1.8f, -0.6f, 0);
                c.transform.localPosition = new Vector3(0, 7f, 0) + o;
                c.transform.localScale = Vector3.one * (i == 0 ? 6f : 4.2f);
            }
        }
        var lod = root.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(0.01f, root.GetComponentsInChildren<Renderer>()) });
        string path = $"{Root}/{name}.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }
}

public static class PlayerSpawner
{
    [MenuItem("Tools/Spawn WoW-Style Player")]
    public static void Spawn()
    {
        var old = GameObject.Find("Player"); if (old) Object.DestroyImmediate(old);
        var player = new GameObject("Player");
        var t = Terrain.activeTerrain;
        var pos = new Vector3(-20f, 0, -250f);
        pos.y = t.SampleHeight(pos) + t.transform.position.y + 0.1f;
        player.transform.position = pos;
        var cc = player.AddComponent<CharacterController>();
        cc.height = 2f; cc.center = new Vector3(0, 1f, 0); cc.radius = 0.4f;

        var body = new GameObject("Body").transform; body.SetParent(player.transform, false);
        Material M(string n, Color c)
        {
            var path = $"Assets/StylizedTerrain/Player_{n}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.color = c; m.SetFloat("_Smoothness", 0.1f); return m;
        }
        void Part(PrimitiveType p, string n, Vector3 lp, Vector3 s, Material m)
        {
            var g = GameObject.CreatePrimitive(p); g.name = n;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(body, false); g.transform.localPosition = lp; g.transform.localScale = s;
            g.GetComponent<Renderer>().sharedMaterial = m;
        }
        var armor = M("Armor", new Color(0.25f, 0.35f, 0.75f));
        var gold = M("Gold", new Color(0.95f, 0.75f, 0.2f));
        var skin = M("Skin", new Color(0.95f, 0.75f, 0.6f));
        var dark = M("Leather", new Color(0.3f, 0.2f, 0.12f));
        // Chunky, big-shouldered proportions like WoW characters.
        Part(PrimitiveType.Capsule, "Torso", new Vector3(0, 1.15f, 0), new Vector3(0.8f, 0.5f, 0.5f), armor);
        Part(PrimitiveType.Sphere, "Head", new Vector3(0, 1.85f, 0), Vector3.one * 0.5f, skin);
        Part(PrimitiveType.Sphere, "Pauldron_L", new Vector3(-0.5f, 1.5f, 0), Vector3.one * 0.5f, gold);
        Part(PrimitiveType.Sphere, "Pauldron_R", new Vector3(0.5f, 1.5f, 0), Vector3.one * 0.5f, gold);
        Part(PrimitiveType.Capsule, "Arm_L", new Vector3(-0.55f, 1.05f, 0), new Vector3(0.25f, 0.4f, 0.25f), armor);
        // Right arm hangs from a shoulder pivot so it can swing the sword.
        var shoulder = new GameObject("Shoulder_R").transform;
        shoulder.SetParent(body, false); shoulder.localPosition = new Vector3(0.55f, 1.45f, 0);
        var bodyRoot = body; body = shoulder;
        Part(PrimitiveType.Capsule, "Arm_R", new Vector3(0, -0.4f, 0), new Vector3(0.25f, 0.4f, 0.25f), armor);
        // Sword held in the fist, blade pointing forward.
        var sword = new GameObject("Sword").transform;
        sword.SetParent(shoulder, false); sword.localPosition = new Vector3(0, -0.75f, 0.05f);
        sword.localRotation = Quaternion.Euler(80f, 0, 0);
        body = sword;
        var steel = M("Steel", new Color(0.8f, 0.85f, 0.9f));
        steel.SetFloat("_Metallic", 0.8f); steel.SetFloat("_Smoothness", 0.7f);
        Part(PrimitiveType.Cylinder, "Grip", new Vector3(0, 0, 0), new Vector3(0.07f, 0.14f, 0.07f), dark);
        Part(PrimitiveType.Sphere, "Pommel", new Vector3(0, -0.16f, 0), Vector3.one * 0.12f, gold);
        Part(PrimitiveType.Cube, "Guard", new Vector3(0, 0.16f, 0), new Vector3(0.45f, 0.07f, 0.1f), gold);
        Part(PrimitiveType.Cube, "Blade", new Vector3(0, 0.85f, 0), new Vector3(0.14f, 1.3f, 0.03f), steel);
        Part(PrimitiveType.Cube, "Tip", new Vector3(0, 1.52f, 0), new Vector3(0.1f, 0.1f, 0.03f), steel);
        body = bodyRoot;
        Part(PrimitiveType.Capsule, "Leg_L", new Vector3(-0.2f, 0.4f, 0), new Vector3(0.3f, 0.4f, 0.3f), dark);
        Part(PrimitiveType.Capsule, "Leg_R", new Vector3(0.2f, 0.4f, 0), new Vector3(0.3f, 0.4f, 0.3f), dark);
        Part(PrimitiveType.Cube, "Belt", new Vector3(0, 0.75f, 0), new Vector3(0.7f, 0.12f, 0.45f), gold);
        Part(PrimitiveType.Cube, "Visor", new Vector3(0, 1.88f, 0.22f), new Vector3(0.3f, 0.08f, 0.1f), dark); // shows facing

        var ctrl = player.AddComponent<WowStyleController>();
        ctrl.cam = Camera.main.transform;
        player.AddComponent<PlayerAbilities>();
        player.AddComponent<PlayerStats>();
        player.AddComponent<Inventory>();
        if (!Object.FindAnyObjectByType<Weather>()) new GameObject("Weather").AddComponent<Weather>();

        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }
}

public static class MonsterSpawner
{
    [MenuItem("Tools/Scatter Monsters")]
    public static void Scatter() => Scatter(80);

    public static void Scatter(int count)
    {
        var old = GameObject.Find("Monsters"); if (old) Object.DestroyImmediate(old);
        var parent = new GameObject("Monsters").transform;
        var t = Terrain.activeTerrain; var d = t.terrainData;
        var tp = t.transform.position;
        var player = GameObject.Find("Player");
        Random.InitState(4242);

        // Three monster kinds, from weak to tough.
        var kinds = new[]
        {
            (name: "Slime",  col: new Color(0.45f, 0.85f, 0.35f), size: 2.8f, hp: 200f,  dmg: 5f),
            (name: "Murk",   col: new Color(0.55f, 0.30f, 0.75f), size: 3.8f, hp: 350f,  dmg: 9f),
            (name: "Brute",  col: new Color(0.80f, 0.30f, 0.20f), size: 5.3f, hp: 600f, dmg: 15f),
        };
        int placed = 0;
        for (int i = 0; i < 40000 && placed < count; i++)
        {
            float u = Random.Range(0.15f, 0.85f), v = Random.Range(0.15f, 0.85f);
            float ht = d.GetInterpolatedHeight(u, v) / d.size.y;
            if (ht < 0.05f || ht > 0.4f || d.GetSteepness(u, v) > 22f) continue;
            var pos = tp + new Vector3(u * d.size.x, 0, v * d.size.z);
            if (player && Vector3.Distance(pos, player.transform.position) < 40f) continue; // safe start
            pos.y = t.SampleHeight(pos) + tp.y;
            bool tooClose = false;
            foreach (Transform o in parent) if (Vector3.Distance(o.position, pos) < 15f) { tooClose = true; break; }
            if (tooClose) continue;

            // Tougher kinds further from the player's start.
            float far = player ? Vector3.Distance(pos, player.transform.position) / 750f : 0.5f;
            int k = Mathf.Clamp((int)(far * 3f + Random.Range(-0.6f, 0.6f)), 0, 2);
            Build(kinds[k].name, kinds[k].col, kinds[k].size, kinds[k].hp, kinds[k].dmg, pos, parent);
            placed++;
        }
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"Scattered {placed} monsters.");
    }

    static Material M(string n, Color c)
    {
        var path = $"Assets/StylizedTerrain/Monster_{n}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.color = c; m.SetFloat("_Smoothness", 0.35f); return m;
    }

    static void Build(string kind, Color col, float size, float hp, float dmg, Vector3 pos, Transform parent)
    {
        var root = new GameObject(kind); root.transform.SetParent(parent);
        root.transform.position = pos;
        root.transform.rotation = Quaternion.Euler(0, Random.Range(0, 360f), 0);
        var body = new GameObject("Body").transform; body.SetParent(root.transform, false);
        var skin = M(kind, col);
        var white = M("Eye", Color.white); var black = M("Pupil", Color.black);
        var horn = M("Horn", new Color(0.95f, 0.9f, 0.75f));
        void P(PrimitiveType p, Vector3 lp, Vector3 s, Material m, Vector3 rot = default)
        {
            var g = GameObject.CreatePrimitive(p);
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(body, false);
            g.transform.localPosition = lp * size; g.transform.localScale = s * size;
            g.transform.localRotation = Quaternion.Euler(rot);
            g.GetComponent<Renderer>().sharedMaterial = m;
        }
        P(PrimitiveType.Sphere, new Vector3(0, 0.7f, 0), new Vector3(1.4f, 1.3f, 1.4f), skin);          // blob body
        P(PrimitiveType.Sphere, new Vector3(-0.28f, 0.95f, 0.55f), Vector3.one * 0.35f, white);          // eyes
        P(PrimitiveType.Sphere, new Vector3(0.28f, 0.95f, 0.55f), Vector3.one * 0.35f, white);
        P(PrimitiveType.Sphere, new Vector3(-0.28f, 0.95f, 0.7f), Vector3.one * 0.15f, black);
        P(PrimitiveType.Sphere, new Vector3(0.28f, 0.95f, 0.7f), Vector3.one * 0.15f, black);
        P(PrimitiveType.Cube, new Vector3(0, 0.55f, 0.66f), new Vector3(0.5f, 0.08f, 0.05f), black);    // mouth
        if (kind != "Slime")
        {
            P(PrimitiveType.Capsule, new Vector3(-0.45f, 1.4f, 0.1f), new Vector3(0.15f, 0.3f, 0.15f), horn, new Vector3(0, 0, 30));
            P(PrimitiveType.Capsule, new Vector3(0.45f, 1.4f, 0.1f), new Vector3(0.15f, 0.3f, 0.15f), horn, new Vector3(0, 0, -30));
        }
        if (kind == "Brute")
        {
            P(PrimitiveType.Sphere, new Vector3(-0.8f, 0.5f, 0.2f), Vector3.one * 0.5f, skin);           // fists
            P(PrimitiveType.Sphere, new Vector3(0.8f, 0.5f, 0.2f), Vector3.one * 0.5f, skin);
        }

        // World-space health bar.
        var bar = new GameObject("HealthBar").transform; bar.SetParent(root.transform, false);
        bar.localPosition = new Vector3(0, 1.9f * size + 0.3f, 0); bar.localScale = new Vector3(1.2f, 0.12f, 1);
        var bg = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(bg.GetComponent<Collider>());
        bg.name = "Bg"; bg.transform.SetParent(bar, false);
        bg.GetComponent<Renderer>().sharedMaterial = M("BarBg", new Color(0.1f, 0.05f, 0.05f));
        var fill = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(fill.GetComponent<Collider>());
        fill.name = "Fill"; fill.transform.SetParent(bar, false); fill.transform.localPosition = new Vector3(0, 0, -0.01f);
        fill.GetComponent<Renderer>().sharedMaterial = M("BarFill", new Color(0.9f, 0.15f, 0.1f));
        bar.gameObject.SetActive(false);

        var mon = root.AddComponent<Monster>();
        mon.maxHealth = hp; mon.damage = dmg;
        mon.attackRange = 0.7f * size + 1.6f; // body radius + reach
        mon.radius = 0.7f * size;
        mon.chaseSpeed = kind == "Brute" ? 4.5f : 5.5f;
    }
}
