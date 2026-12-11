using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>One-click WebGL build for itch.io: Tools > Build WebGL (itch.io). Output goes to Builds/WebGL.</summary>
public static class WebBuild
{
    const string OutDir = "Builds/WebGL";

    [MenuItem("Tools/Build WebGL (itch.io)")]
    public static void Build()
    {
        var target = NamedBuildTarget.WebGL;
        PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSize);
        PlayerSettings.SetManagedStrippingLevel(target, ManagedStrippingLevel.Medium);
        // The game adds colliders, particle systems and materials at runtime, so keep engine modules and shaders that
        // nothing in the scene references statically.
        PlayerSettings.stripEngineCode = false;
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = true;   // itch.io-safe: works even if headers aren't applied
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.None;
        PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.initialMemorySize = 512;
        PlayerSettings.WebGL.template = "PROJECT:Responsive";   // canvas fills the page/frame instead of a fixed 1280x720
        PlayerSettings.defaultWebScreenWidth = 960;
        PlayerSettings.defaultWebScreenHeight = 540;
        UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSizeLTO;
        AddAlwaysIncludedShaders("Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Particles/Unlit", "Standard");
        AssetDatabase.SaveAssets();

        if (Directory.Exists(OutDir)) Directory.Delete(OutDir, true);
        var opts = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/StylizedZone.unity" },
            locationPathName = OutDir,
            target = BuildTarget.WebGL,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(opts);
        Debug.Log($"WebGL build {report.summary.result}: {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors, {report.summary.totalTime}");
        if (report.summary.result != BuildResult.Succeeded) throw new System.Exception("WebGL build failed");
    }

    /// <summary>Shaders looked up with Shader.Find at runtime must be in Always Included Shaders or they are stripped from builds.</summary>
    static void AddAlwaysIncludedShaders(params string[] names)
    {
        var gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(gs);
        var list = so.FindProperty("m_AlwaysIncludedShaders");
        foreach (var n in names)
        {
            var sh = Shader.Find(n);
            if (!sh) { Debug.LogWarning($"WebBuild: shader '{n}' not found"); continue; }
            bool has = false;
            for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == sh) { has = true; break; }
            if (has) continue;
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = sh;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
