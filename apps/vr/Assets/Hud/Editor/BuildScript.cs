using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Hud.Editor
{
    /// <summary>
    /// Command-line Android build for Quest, used by tools/build.sh:
    ///   unity build . --target Android --execute-method Hud.Editor.BuildScript.BuildAndroid --output Builds/quest3hud.apk
    /// </summary>
    public static class BuildScript
    {
        const string DefaultOutput = "Builds/quest3hud.apk";

        public static void BuildAndroid()
        {
            ScanBuildSettings.Apply();
            AppIdentity.Apply();

            string output = Argument("-buildOutput") ?? DefaultOutput;
            bool development = Environment.GetCommandLineArgs().Contains("-hudDevelopment");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));

            if (!File.Exists(HudSceneBuilder.ScenePath)) HudSceneBuilder.Build();

            EditorUserBuildSettings.buildAppBundle = false;
            var options = new BuildPlayerOptions
            {
                scenes = new[] { HudSceneBuilder.ScenePath },
                locationPathName = output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = development ? BuildOptions.Development : BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            Debug.Log("[HUD] Build " + summary.result + ": " + summary.outputPath + " (" + (summary.totalSize / (1024 * 1024)) + " MB, "
                + summary.totalErrors + " errors, " + summary.totalTime + ")");
            if (summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
