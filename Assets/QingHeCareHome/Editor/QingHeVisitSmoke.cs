using System;
using System.Linq;
using QingHeCareHome.Core;
using QingHeCareHome.Bridge;
using QingHeCareHome.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace QingHeCareHome.Editor
{
    // Run explicitly via -executeMethod. Only the Cloud entry point permits a paid visit.
    [InitializeOnLoad]
    public static class QingHeVisitSmoke
    {
        const string Key = "QingHe.VisitSmoke";
        static int step;
        static string chosen;
        static double started;
        static QingHeVisitSmoke() { EditorApplication.update += Check; }
        public static void Replay() => Begin("Replay");
        public static void Local() => Begin("Local");
        public static void Cloud() => Begin("Cloud");

        static void Begin(string test)
        {
            EditorSceneManager.OpenScene("Assets/QingHeCareHome/Scenes/QingHeCareHome.unity");
            SessionState.SetString(Key, test);
            EditorApplication.isPlaying = true;
        }

        static void Done(bool ok, string detail)
        {
            SessionState.EraseString(Key);
            Debug.Log("[VisitSmoke] " + (ok ? "PASS " : "FAIL ") + detail);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        static void Check()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            var test = SessionState.GetString(Key, "");
            if (string.IsNullOrEmpty(test)) return;
            if (started == 0) started = EditorApplication.timeSinceStartup;
            try
            {
                var runtime = UnityEngine.Object.FindObjectOfType<CareHomeRuntimeService>();
                var controller = GameplayDialogueController.Instance;
                if (EditorApplication.timeSinceStartup - started > (step == 0 ? 85 : 195))
                {
                    Done(false, test + " timeout " + step + " mode=" + runtime?.ActiveMode + " state=" + runtime?.State);
                    return;
                }
                if (!runtime || !controller || runtime.CurrentFrame == null || Time.frameCount < 4) return;
                if (step == 0)
                {
                    if (test == "Replay")
                    {
                        if (runtime.ActiveMode != DataSourceMode.Replay) return;
                        Done(runtime.Metadata.room_manifest_version == "3.0.0" && runtime.CurrentFrame.agents.Length >= 30,
                            test + " " + runtime.Metadata.room_manifest_version + " tick=" + runtime.CurrentFrame.tick);
                        return;
                    }
                    if (runtime.ActiveMode != DataSourceMode.Live || runtime.State != ConnectionState.Connected) return;
                    string inference = runtime.Metadata.inference_mode;
                    if (inference != (test == "Cloud" ? "qoder_cloud" : "local")) { Done(false, "Unexpected inference " + inference); return; }
                    if (test == "Cloud" && runtime.GetDream("RES_01")?.consolidations?.Any(x => x.branch=="live" && x.qoder_dream_status=="completed") != true) return;
                    runtime.Pause();
                    if (!controller.TryBeginSession("RES_01",RoleplayRole.VisitingFamily)) return;
                    var d = controller.ActiveSession;
                    chosen = d.SessionId;
                    step = 1;
                    started = EditorApplication.timeSinceStartup;
                    if (!controller.SelectOptionByIndex(1) || controller.SelectOptionByIndex(1))
                        Done(false,"Submission or click guard failed");
                    return;
                }
                var session = controller.ActiveSession;
                if (session?.SessionId != chosen) { Done(false,"Lost conversation"); return; }
                if (session.WaitingForResident) return;
                var feedback = session.LastFeedback;
                if (feedback == null || string.IsNullOrWhiteSpace(feedback.ResidentReplyZh) ||
                    session.ResidentLineZh != feedback.ResidentReplyZh || session.CurrentTurn != step+1)
                { Done(false,"Lost server reply: "+session.ResidentBodyCueZh); return; }
                Debug.Log("[VisitSmoke] " + test + " t" + step + " " + feedback.WorldFeedbackCaptionZh + " " + feedback.ResidentReplyZh);
                if (test=="Local" && step==1)
                {
                    step++;
                    if (!controller.SelectOptionByIndex(0)) Done(false,"Second visit failed");
                    return;
                }
                Done(feedback.MemoryPending == (test=="Cloud"), test + " turn=" + step + " mode=" + runtime.Metadata.inference_mode);
            }
            catch(Exception e) { Done(false, e.ToString()); }
        }
    }
}
