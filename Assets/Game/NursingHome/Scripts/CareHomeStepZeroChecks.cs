using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public bool RunStepZeroChecks(string output,List<string> report)
        {
            bool passed=true;Action<string,bool> check=(label,ok)=>{report.Add((ok?"PASS: ":"FAIL: ")+label);passed&=ok;};
            outputRootOverride=Path.Combine(output,"runs");
            void NewCase(bool wishes)
            {writeFiles=false;StartScenario(0,false,true);paused=true;ConfigureExperimentControls(wishes,false,out _);}
            NewCase(true);
            check("The step0 comparison profile preserves legacy wishes and keeps communication off",LegacyWishesEnabled&&!CommunicationModelEnabled);
            ConfigurePersonalInformation(false,out _);
            bool rejected=!ConfigureExperimentControls(false,true,out var rejectedMessage);
            check("Communication without the required personal-information layer is rejected",rejected&&LegacyWishesEnabled&&rejectedMessage.Contains("个人信息"));
            ConfigurePersonalInformation(true,out _);
            var parameters=ParameterEvidence();
            check("Parameter evidence has unique IDs, units, source type and explicit calibration status",parameters.Count>=90&&parameters.Select(x=>x.id).Distinct().Count()==parameters.Count&&parameters.All(x=>!string.IsNullOrEmpty(x.unit)&&!string.IsNullOrEmpty(x.sourceKind)&&!string.IsNullOrEmpty(x.calibrationStatus)));
            var units=UnitDefinitions();
            check("Map scale and simulation time are explicitly uncalibrated",units.distance=="map_unit"&&units.time=="simulated_minute"&&!units.realDimensionsVerified&&!units.walkingSpeedCalibrated&&!units.serviceDurationsCalibrated&&JourneyEstimate(10,CareSupport.Independent,50).Contains("模拟分钟"));
            foreach(var a in agents)a.nextDecision=100000;
            float start=minute;Advance(1);roundScale=1.25f;
            writeFiles=true;outputDirectory=Path.Combine(output,"provenance-export");SaveSnapshot("first checkpoint after input freeze");
            string initialFile=Path.Combine(outputDirectory,"initial-inputs.json"),manifestFile=Path.Combine(outputDirectory,"run-manifest.json");
            string frozen=File.ReadAllText(initialFile),manifest=File.ReadAllText(manifestFile);
            var initial=JsonUtility.FromJson<CareInitialInputs>(frozen);
            check("Initial inputs capture the pre-advance state rather than the end checkpoint",initial.simulatedMinute==start&&initial.configuration.roundScale==1&&initial.configuration.population==18&&initial.people.Count==agents.Count);
            roundScale=.75f;SaveSnapshot("second configuration checkpoint");
            var history=File.ReadAllLines(Path.Combine(outputDirectory,"configuration-history.jsonl")).Where(x=>!string.IsNullOrWhiteSpace(x)).Select(JsonUtility.FromJson<CareConfigurationObservation>).ToArray();
            check("Checkpoint revisions retain different configuration hashes without replacing initial files",history.Length==2&&history[0].configurationSha256!=history[1].configurationSha256&&File.ReadAllText(initialFile)==frozen&&File.ReadAllText(manifestFile)==manifest);
            var identity=JsonUtility.FromJson<CareRunManifest>(manifest);
            check("Recorded source descriptor is bound to the executing binary",identity.code.status=="binary_matches_build_source_manifest"&&identity.code.assemblySha256.Length==64&&identity.code.sourceSetSha256.Length==64);
            check("A frozen run refuses an in-place mechanism change",!ConfigureExperimentControls(false,false,out _)&&LegacyWishesEnabled);

            NewCase(false);
            for(int i=0;i<35;i++)Advance(1);
            check("Disabling legacy wishes stops forced goals and wish rewards",residents.All(x=>x.wish==null)&&wishesCompleted==0&&!records.Any(x=>x.action!=null&&x.action.StartsWith("WISH_",StringComparison.Ordinal)));
            tuning.familyVisitMinutes=53;
            writeFiles=true;outputDirectory=Path.Combine(output,"controls-save");SaveSnapshot("controls and effective tuning");
            string saveFile=Path.Combine(outputDirectory,"savegame.json");
            string savedRun=runId;tuning.familyVisitMinutes=97;
            bool restored=LoadPlayableSave(saveFile,out var result);writeFiles=false;
            check("Playable saves restore actual tuning and the chosen wish switch",restored&&!LegacyWishesEnabled&&!CommunicationModelEnabled&&tuning.familyVisitMinutes==53);
            Advance(1);writeFiles=true;SaveSnapshot("resumed provenance");
            var resumed=JsonUtility.FromJson<CareRunManifest>(File.ReadAllText(Path.Combine(outputDirectory,"run-manifest.json")));
            check("A resumed run records its parent and writes to a new archive",resumed.parentRunId==savedRun&&resumed.runId!=savedRun&&File.Exists(saveFile));

            var bad=JsonUtility.FromJson<CareSaveGame>(File.ReadAllText(saveFile));bad.controls.schemaVersion=99;
            string badFile=Path.Combine(output,"unsupported-controls.json");File.WriteAllText(badFile,JsonUtility.ToJson(bad));
            string before=runId;
            check("Unsupported saved mechanisms are rejected before changing the current run",!LoadPlayableSave(badFile,out result)&&runId==before&&!CommunicationModelEnabled);
            var args=Environment.GetCommandLineArgs();int legacyIndex=Array.IndexOf(args,"--carehome-legacy-save");
            string legacy=legacyIndex>=0&&legacyIndex+1<args.Length?args[legacyIndex+1]:"";
            bool actualLegacy=File.Exists(legacy)&&JsonUtility.FromJson<CareSaveGame>(File.ReadAllText(legacy)).provenanceSchemaVersion==0;
            bool legacyLoaded=actualLegacy&&LoadPlayableSave(legacy,out result);writeFiles=false;
            check("An actual frozen v3 save loads with legacy defaults and disclosed parameter fallback (legacy="+actualLegacy+", loaded="+legacyLoaded+", result="+result+")",legacyLoaded&&LegacyWishesEnabled&&!CommunicationModelEnabled&&provenanceTuningSource.Contains("原参数未核实"));

            string foreign=Path.Combine(output,"foreign-output");Directory.CreateDirectory(foreign);
            const string foreignSnapshot="{\"runId\":\"another-run\"}";
            File.WriteAllText(Path.Combine(foreign,"snapshot.json"),foreignSnapshot);
            writeFiles=true;outputDirectory=foreign;SaveSnapshot("must not overwrite another run");
            check("Saving into another run's directory preserves its existing snapshot",File.ReadAllText(Path.Combine(foreign,"snapshot.json"))==foreignSnapshot&&!File.Exists(Path.Combine(foreign,"savegame.json"))&&storageStatus.StartsWith("保存失败",StringComparison.Ordinal));
            writeFiles=false;
            report.Add("API requests: "+ai.Requests);return passed&&ai.Requests==0;
        }
    }
}
