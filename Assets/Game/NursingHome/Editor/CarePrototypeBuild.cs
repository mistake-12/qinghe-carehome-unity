using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CareHome.Editor
{
    public static class CarePrototypeBuild
    {
        public static void BuildWindowsBatch()
        {
            try
            {
                EditorSceneManager.OpenScene(NursingHomeBuilder.ScenePath,OpenSceneMode.Single);
                var map=UnityEngine.Object.FindObjectOfType<NursingHomeMap>();map.enableSimulation=true;
                EditorSceneManager.SaveScene(map.gameObject.scene);
                PlayerSettings.productName="青禾养老院";PlayerSettings.companyName="CareHomeResearch";
                PlayerSettings.defaultScreenWidth=1600;PlayerSettings.defaultScreenHeight=900;
                PlayerSettings.fullScreenMode=FullScreenMode.Windowed;PlayerSettings.resizableWindow=true;PlayerSettings.runInBackground=true;
                string destination=Path.GetFullPath("../build-carehome/CareHomePrototype.exe");Directory.CreateDirectory(Path.GetDirectoryName(destination));
                var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{NursingHomeBuilder.ScenePath},locationPathName=destination,target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
                string report="Result: "+result.summary.result+"\nErrors: "+result.summary.totalErrors+"\nWarnings: "+result.summary.totalWarnings+"\nOutput: "+destination+"\n";
                File.WriteAllText("Assets/Game/NursingHome/Documentation/SimulationBuild.txt",report);
                EditorApplication.Exit(result.summary.result==BuildResult.Succeeded?0:1);
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }
    }
}
