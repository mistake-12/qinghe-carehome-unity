using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CareHome.Editor
{
    [InitializeOnLoad]
    public static class CareHousingValidation
    {
        const string ReportPath="Assets/Game/NursingHome/Documentation/HousingValidation.txt";
        static readonly List<string> report=new List<string>();
        static CareHousingValidation(){EditorApplication.playModeStateChanged+=OnState;}
        public static void RunBatch()
        {
            EditorSceneManager.OpenScene(NursingHomeBuilder.ScenePath,OpenSceneMode.Single);
            UnityEngine.Object.FindObjectOfType<NursingHomeMap>().enableSimulation=false;
            SessionState.SetBool("CareHome.HousingQA",true);
            EditorApplication.isPlaying=true;
        }
        static void OnState(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool("CareHome.HousingQA",false))
                EditorApplication.delayCall+=Run;
        }
        static void Need(bool condition,string description)
        {if(!condition)throw new Exception("HOUSING CHECK FAILED: "+description);report.Add("PASS: "+description);}
        static void Run()
        {
            report.Clear();report.Add("CARE HOME DYNAMIC HOUSING "+DateTime.Now.ToString("s"));
            try
            {
                var map=UnityEngine.Object.FindObjectOfType<NursingHomeMap>();
                var sim=map.GetComponent<CareHomeSimulation>()??map.gameObject.AddComponent<CareHomeSimulation>();
                sim.Initialize(map,0,true,false,true);sim.paused=true;
                Need(sim.housingOperations&&sim.residents.Count==18&&sim.roomPlacements.Count==18,
                    "Operating mode starts with 18 residents and six vacancies");
                Need(sim.housingRules.Any(x=>x.attribute=="Stamina"&&x.target=="Cinema"&&x.near),
                    "Default policy includes stamina-to-cinema proximity rule");
                var application=sim.CreateHousingApplication();
                Need(application!=null&&application.residentId=="E19"&&sim.HousingOptions(application).Count(x=>x.eligible)==6,
                    "First new application has six reachable bed choices");
                var unassigned=sim.HousingOptions(application).First(x=>x.eligible);
                var rule=new HousingRule{attribute="MovieInterest",threshold=60,target="Stage",weight=4};
                Need(sim.AddHousingRule(rule)&&sim.housingPolicyVersion==2&&sim.RemoveHousingRule(rule.id),
                    "Rules can be published and removed with policy versions");
                Need(!sim.ReserveHousingBed(application,sim.residents[0].bedId),
                    "Manual allocation rejects an occupied bed");
                Need(sim.ReserveHousingBed(application,unassigned.bedId)&&application.state=="已预留",
                    "Manual allocation reserves the selected eligible bed");
                Need(sim.CancelHousingReservation(application)&&application.state=="待分房"&&
                    sim.AutoReserveHousing(application),"Cancellation releases the bed and automatic allocation follows current rules");
                var second=sim.CreateHousingApplication();
                Need(second.residentId=="E20"&&
                    !sim.HousingOptions(second).First(x=>x.bedId==application.bedId).eligible,
                    "Later applicants cannot take a reserved bed");
                foreach(var agent in sim.agents)agent.nextDecision=100000;
                for(int i=0;i<220&&application.state!="在住";i++)sim.Advance(1);
                Need(application.state=="在住"&&sim.residents.Count==19&&
                    sim.residents.Last().bedId==application.bedId,"A new resident physically reaches the assigned room before admission completes");
                Need(sim.families.Count==19&&sim.families.Last().linkedResident==18&&
                    sim.phones.Any(x=>x.residentId==application.residentId)&&
                    sim.roomPlacements.Any(x=>x.residentId==application.residentId),
                    "Family, phone, and path-distance placement bind to the admitted resident");
                Need(sim.AllPositionsWalkable(),"Newcomer and existing agents remain on walkable positions");
                sim.StartScenario(0,false,false);
                Need(!sim.housingOperations&&sim.residents.Count==24&&sim.housingApplications.Count==0,
                    "Fixed 24-person research mode remains available");
            }
            catch(Exception e){report.Add("FAIL: "+e);}
            File.WriteAllLines(ReportPath,report);
            SessionState.SetBool("CareHome.HousingQA",false);
            EditorApplication.isPlaying=false;
            EditorApplication.delayCall+=()=>EditorApplication.Exit(report.Any(x=>x.StartsWith("FAIL:"))?1:0);
        }
    }
}
