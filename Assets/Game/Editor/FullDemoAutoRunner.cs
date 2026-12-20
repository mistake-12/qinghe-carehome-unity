using System;
using System.IO;
using UnityEditor;

namespace BattleCity.Editor
{
    [InitializeOnLoad]
    public static class FullDemoAutoRunner
    {
        static readonly double readyAfter=EditorApplication.timeSinceStartup+3;
        static FullDemoAutoRunner(){EditorApplication.update+=TryRun;}
        static void TryRun()
        {
            const string request="Temp/FullDemoQA.request",running="Temp/FullDemoQA.running";
            if(EditorApplication.timeSinceStartup<readyAfter||EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(request)||File.Exists(running)||EditorApplication.isPlayingOrWillChangePlaymode)return;
            string mode;
            try
            {
                mode=File.ReadAllText(request).Trim();
                File.Move(request,running);
            }
            catch(IOException){return;}
            catch(UnauthorizedAccessException){return;}
            EditorApplication.update-=TryRun;
            try
            {
                AgentDecisionService.ForceOffline=mode=="OFFLINE";
                if(mode=="SOAK")FullDemoSoakCheck.RunMenu();
                else if(mode=="TUTORIAL")FullDemoPlayCheck.RunTutorialMenu();
                else FullDemoPlayCheck.RunMenu();
            }
            catch
            {
                File.Move(running,request);throw;
            }
        }
    }
}
