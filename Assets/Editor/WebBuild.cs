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
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = true;   // itch.io-safe: works even if headers aren't applied
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.None;
        PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.initialMemorySize = 512;
        PlayerSettings.defaultWebScreenWidth = 1280;
        PlayerSettings.defaultWebScreenHeight = 720;
        UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSizeLTO;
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
}
