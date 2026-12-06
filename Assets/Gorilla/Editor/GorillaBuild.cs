using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds the gorilla test scene as its own Quest app ("Gorilla Test") without changing the
/// project's normal package name or product name (they are restored after the build).
/// Menu: Tools > Gorilla > Build Gorilla Test APK (Quest).
/// </summary>
public static class GorillaBuild
{
    public const string ApkPath = "Builds/GorillaTest.apk";
    public const string PackageId = "com.DefaultCompany.gorillatest";

    /// <summary>Rebuild the prefab + test scene, then build the APK (one batch-mode call).</summary>
    public static void SetupAndBuild()
    {
        GorillaSetup.BuildAll();
        BuildQuest();
    }

    [MenuItem("Tools/Gorilla/Build Gorilla Test APK (Quest)")]
    public static void BuildQuest()
    {
        var android = NamedBuildTarget.Android;
        string oldId = PlayerSettings.GetApplicationIdentifier(android);
        string oldName = PlayerSettings.productName;
        bool ok = false;
        try
        {
            PlayerSettings.SetApplicationIdentifier(android, PackageId);
            PlayerSettings.productName = "Gorilla Test";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Gorilla/GorillaTest.unity", "Assets/Gorilla/GorillaForest.unity", "Assets/Gorilla/GorillaBigForest.unity" },
                locationPathName = ApkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            });
            var s = report.summary;
            ok = s.result == BuildResult.Succeeded;
            Debug.Log($"[GorillaBuild] {s.result}: {ApkPath} {s.totalSize / (1024 * 1024)} MB, " +
                      $"{s.totalErrors} errors, {s.totalTime.TotalSeconds:0}s");
        }
        finally
        {
            PlayerSettings.SetApplicationIdentifier(android, oldId);
            PlayerSettings.productName = oldName;
            AssetDatabase.SaveAssets();
        }
        if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
    }
}
