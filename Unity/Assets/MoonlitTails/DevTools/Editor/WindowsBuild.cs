using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MoonlitTails.EditorTools
{
    /// <summary>
    /// Builds the Windows 64-bit VR executable from the scenes in Build Settings. Command line:
    /// Unity -batchmode -quit -projectPath Unity -executeMethod MoonlitTails.EditorTools.WindowsBuild.Build
    ///   [-exePath out.exe]
    /// </summary>
    public static class WindowsBuild
    {
        [MenuItem("Tools/Moonlit Tails/Automation/Build Windows 64")]
        public static void Build()
        {
            bool batch = Application.isBatchMode;
            string exe = HeadlessRun.Arg("-exePath") ?? @"M:\BUILDS\UNITY\MoonlitTails\MoonlitTails.exe";

            var scenes = new System.Collections.Generic.List<string>();
            foreach (var s in EditorBuildSettings.scenes) if (s.enabled) scenes.Add(s.path);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(exe)));

            var preloaded = PlayerSettings.GetPreloadedAssets();
            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes.ToArray(),
                    locationPathName = exe,
                    target = BuildTarget.StandaloneWindows64,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None,
                });
            }
            finally
            {
                PlayerSettings.SetPreloadedAssets(preloaded);
            }
            bool ok = report.summary.result == BuildResult.Succeeded;
            Debug.Log($"[Moonlit] Windows build {report.summary.result}: {exe} ({report.summary.totalSize / 1048576} MB, {report.summary.totalErrors} errors)");
            if (batch) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
