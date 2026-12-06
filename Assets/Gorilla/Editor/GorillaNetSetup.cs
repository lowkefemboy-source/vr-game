using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Puts the Photon Fusion App ID into the project, e.g. from the command line:
/// Unity -batchmode -quit -projectPath . -executeMethod GorillaNetSetup.SetAppIdFromArgs -photonAppId YOUR-APP-ID
/// </summary>
public static class GorillaNetSetup
{
    public static void SetAppIdFromArgs()
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-photonAppId");
        if (i < 0 || i + 1 >= args.Length)
        {
            Debug.LogError("[GorillaNetSetup] pass -photonAppId <your Fusion App ID>");
            return;
        }
        SetAppId(args[i + 1]);
    }

    /// <summary>Set the App ID, then build the Quest APK (one command-line run).</summary>
    public static void SetAppIdAndBuild()
    {
        SetAppIdFromArgs();
        GorillaBuild.BuildQuest();
    }

    public static void SetAppId(string id)
    {
        var settings = Fusion.Photon.Realtime.PhotonAppSettings.Global;
        settings.AppSettings.AppIdFusion = id.Trim();
        // The same App ID can serve other games: a version of our own keeps our rooms apart from theirs.
        settings.AppSettings.AppVersion = "gorilla-vr-1";
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        Debug.Log("[GorillaNetSetup] Fusion App ID saved");
    }
}
