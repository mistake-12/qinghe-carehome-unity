using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace BattleCity.Editor
{
    public static class FullDemoBuild
    {
        [MenuItem("Battle City/Full Demo/Build Windows Demo")]
        public static void BuildWindows()
        {
            var scenes=EditorBuildSettings.scenes.Where(x=>x.enabled).Select(x=>x.path).ToArray();
            if(scenes.Length==0)throw new InvalidOperationException("No enabled build scenes.");
            var destination=Path.GetFullPath("Builds/BattleCityDemo/BattleCityDemo.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes=scenes,
                locationPathName=destination,
                target=BuildTarget.StandaloneWindows64,
                options=BuildOptions.None
            });
            if(report.summary.result!=BuildResult.Succeeded)
                throw new InvalidOperationException("Windows build failed: "+report.summary.result);
        }
    }
}
