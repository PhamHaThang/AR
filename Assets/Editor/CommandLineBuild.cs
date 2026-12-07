using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Build iOS from the command line: Unity -batchmode -executeMethod CommandLineBuild.BuildIOS
public static class CommandLineBuild
{
    public static void BuildIOS()
    {
        string outDir = Environment.GetEnvironmentVariable("IOS_OUT") ?? "Builds/iOS";
        string bundleId = Environment.GetEnvironmentVariable("IOS_BUNDLE_ID");
        if (!string.IsNullOrEmpty(bundleId))
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, bundleId);

        PlayerSettings.iOS.appleEnableAutomaticSigning = true;
        string team = Environment.GetEnvironmentVariable("IOS_TEAM");
        if (!string.IsNullOrEmpty(team))
            PlayerSettings.iOS.appleDeveloperTeamID = team;

        string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        Debug.Log("[CommandLineBuild] scenes: " + string.Join(", ", scenes) + " -> " + outDir);

        BuildOptions options = Environment.GetEnvironmentVariable("IOS_APPEND") == "1"
            ? BuildOptions.AcceptExternalModificationsToPlayer : BuildOptions.None;
        BuildReport report = BuildPipeline.BuildPlayer(scenes, outDir, BuildTarget.iOS, options);
        Debug.Log("[CommandLineBuild] result: " + report.summary.result + ", errors: " + report.summary.totalErrors);
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
