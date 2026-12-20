using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public const string ModelVersion="carehome-foundation4-7-v1",ParameterRegistryVersion="carehome-parameters-v5";
        CareExperimentControls runControls=new CareExperimentControls();
        string provenanceRunId,initialInputsJson,initialConfigurationJson,provenanceParentRunId="";
        string provenanceTuningSource="原型参数";
        readonly Dictionary<string,string> provenanceOutputOwners=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,string> provenanceLastConfiguration=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,int> provenanceRevisions=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        CareCodeIdentity provenanceCode;
        public bool LegacyWishesEnabled=>!FoundationEnabled&&(runControls==null||runControls.legacyWishesEnabled);
        public bool CommunicationModelEnabled=>PersonalInformationEnabled&&runControls!=null&&runControls.communicationModelEnabled;
        public bool RunInputsFrozen=>initialInputsJson!=null;
        public string RunMechanismLabel=>LegacyWishesEnabled?"旧模式 · 心愿开启":"旧模式 · 心愿关闭";

        public bool ConfigureExperimentControls(bool legacyWishes,bool communication,out string message)
        {
            if(communication&&!PersonalInformationEnabled){message="交流机制需要先启用第1步个人信息机制；现有设置未改变";return false;}
            if(communication!=CommunicationModelEnabled&&conversations.Any(ConversationOpen)){message="本局已经开始交流；请另开新局切换机制";return false;}
            if(!communication&&commitments.Any(CommitmentOpen)){message="仍有责任事项，请另开新局切换交流机制";return false;}
            if(RunInputsFrozen){message="本局初始输入已冻结；请先开启新局再设置机制";return false;}
            runControls=new CareExperimentControls{legacyWishesEnabled=legacyWishes,personalInformationEnabled=PersonalInformationEnabled,communicationModelEnabled=communication,commitmentsEnabled=communication&&runControls.commitmentsEnabled,foundationEnabled=runControls.foundationEnabled};
            message="已设置本局机制："+RunMechanismLabel;return true;
        }
        void ReadExperimentControlsFromCommandLine()
        {
            var args=Environment.GetCommandLineArgs();
            if(Array.IndexOf(args,"--carehome-stage3-commitments")>=0)runControls.foundationEnabled=false;
            if(Array.IndexOf(args,"--carehome-stage2-communication")>=0)runControls.commitmentsEnabled=false;
            if(Array.IndexOf(args,"--carehome-no-legacy-wishes")>=0)runControls.legacyWishesEnabled=false;
            if(Array.IndexOf(args,"--carehome-legacy-information")>=0){runControls.personalInformationEnabled=false;runControls.communicationModelEnabled=false;}
            if(Array.IndexOf(args,"--carehome-stage1-information")>=0)runControls.communicationModelEnabled=false;
            if(Array.IndexOf(args,"--carehome-communication-model")>=0){runControls.personalInformationEnabled=true;runControls.communicationModelEnabled=true;}
        }
        void BeginRunProvenance()
        {provenanceRunId=runId;initialInputsJson=initialConfigurationJson=null;}
        void FreezeRunInputsBeforeAdvance()
        {
            if(provenanceRunId!=runId)BeginRunProvenance();
            if(initialInputsJson!=null)return;
            var configuration=CurrentRunConfiguration();
            initialConfigurationJson=JsonUtility.ToJson(configuration);
            initialInputsJson=JsonUtility.ToJson(new CareInitialInputs{runId=runId,simulatedMinute=minute,configurationSha256=ProvenanceHash(initialConfigurationJson),configuration=configuration,people=agents,conversations=conversations,commitments=commitments,handovers=handovers,briefTalks=briefTalks,foundation=foundation},true);
        }
        public CareUnitDefinitions UnitDefinitions()=>new CareUnitDefinitions{assumedMetresPerMapUnit=metresPerMapUnit};
        static string EvidenceNumber(float value)=>value.ToString("R",CultureInfo.InvariantCulture);
        static void AddPrototype(List<CareParameterEvidence> list,string id,float value,string unit,string code,string scope,float? min=null,float? max=null,params string[] references)
        {
            list.Add(new CareParameterEvidence{id=id,value=EvidenceNumber(value),unit=unit,codeLocation=code,scope=scope,
                hasSensitivityRange=min.HasValue&&max.HasValue,sensitivityMin=min??0,sensitivityMax=max??0,referenceIds=references.ToList()});
        }
        public List<CareParameterEvidence> ParameterEvidence()
        {
            var list=new List<CareParameterEvidence>();
            foreach(var field in typeof(CareHomeTuning).GetFields(BindingFlags.Public|BindingFlags.Instance).OrderBy(x=>x.Name,StringComparer.Ordinal))
            {
                if(field.FieldType!=typeof(int)&&field.FieldType!=typeof(float))continue;
                string unit=field.Name=="tierA"||field.Name=="tierB"?"resident_count":field.Name=="modelRequestsPer4h"?"requests_per_four_simulated_hours":field.Name=="eventRequestReserve"?"request_count":field.Name=="staffFatigueStop"?"prototype_index_0_100":field.Name=="environmentDeviationC"?"nominal_celsius_difference":"simulated_minute";
                AddPrototype(list,"tuning."+field.Name,Convert.ToSingle(field.GetValue(tuning),CultureInfo.InvariantCulture),unit,"CareHomeTuning / CareHomePartOneParameters","Effective prototype configuration; no institution-level calibration");
            }
            AddPrototype(list,"geometry.metresPerMapUnit",metresPerMapUnit,"assumed_metre_per_map_unit","CareHomeEnvironment","Map scale assumption, not measured building dimensions",.05f,1f);
            AddPrototype(list,"service.scale",calibratedServiceScale,"dimensionless_multiplier","CareHomeSimulation.CreateTask","Default remains 1; aggregate benchmark residuals did not validate individual services",.5f,2f,"P28");
            AddPrototype(list,"round.scale",roundScale,"dimensionless_multiplier","CareHomePartOne.RoundInterval","Player policy multiplier",.75f,1.25f);
            AddPrototype(list,"clock.basePlayback",CareModelConstants.MinutesPerRealSecond,"simulated_minute_per_real_second_at_1x","CareHomeSimulation.Update","Nominal throughput; pause/frame clamping/AI throttling can reduce it");
            AddPrototype(list,"clock.updateStep",CareModelConstants.SimulationStep,"simulated_minute","CareHomeSimulation.Update","Normal update step; explicit research Advance calls may use a different delta");
            var paces=new[]{CareModelConstants.IndependentPace,CareModelConstants.PromptPace,CareModelConstants.AssistOnePace,CareModelConstants.AssistTwoPace,CareModelConstants.StaffPace};
            var paceNames=new[]{"independent","prompt","assistOne","assistTwo","staff"};
            for(int i=0;i<paces.Length;i++)AddPrototype(list,"pace."+paceNames[i],paces[i],"map_unit_per_simulated_minute","CareHomeSpatialEvidence","Prototype base pace; support/stamina/escort modifiers apply; not empirical walking speed");
            var rates=new[]{CareModelConstants.HungerRate,CareModelConstants.AwakeFatigueRate,CareModelConstants.SleepFatigueRate,CareModelConstants.RestFatigueRate,CareModelConstants.HygieneRate,CareModelConstants.NeatHygieneRate,CareModelConstants.LonelinessRate,CareModelConstants.DiscomfortRate};
            var rateNames=new[]{"hunger","awakeFatigue","sleepFatigue","restFatigue","hygiene","neatHygiene","loneliness","discomfort"};
            for(int i=0;i<rates.Length;i++)AddPrototype(list,"needRate."+rateNames[i],rates[i],"prototype_index_per_simulated_minute","CareHomeSimulation.Advance","Prototype state dynamics; context modifiers remain in the simulation",null,null,"P14");
            var durations=new[]{CareModelConstants.MealMinutes,CareModelConstants.HygieneMinutes,CareModelConstants.SocialMinutes,CareModelConstants.ReassureMinutes,CareModelConstants.ComfortMinutes,CareModelConstants.CheckMinutes};
            var kinds=new[]{"Meal","Hygiene","Social","Reassure","Comfort","Check"};
            for(int i=0;i<durations.Length;i++)AddPrototype(list,"service.base."+kinds[i],durations[i],"simulated_minute","CareHomeSimulation.CreateTask","Whole prototype task before service scale and workflow/skill effects; not SONAR action duration",null,null,"D01","P28");
            for(int i=0;i<CarePersonality.Presets.Length;i++)
                foreach(var field in typeof(CarePersonality).GetFields(BindingFlags.Public|BindingFlags.Instance).Where(x=>x.FieldType==typeof(float)).OrderBy(x=>x.Name,StringComparer.Ordinal))
                    AddPrototype(list,"personality."+i+"."+field.Name,(float)field.GetValue(CarePersonality.Presets[i]),field.Name=="patience"?"simulated_minute":"prototype_index_or_multiplier","CarePersonality.Presets","Synthetic persona presets, not validated psychological classes or fitted coefficients",null,null,"P13","P14");
            foreach(var size in new[]{new[]{"wheelchairWidth","0.915"},new[]{"turnDiameter","1.525"},new[]{"bedsideWidth","0.76"},new[]{"bedsideDepth","1.22"}})
                list.Add(new CareParameterEvidence{id="geometry.reference."+size[0],value=size[1],unit="metre",sourceKind="external_standard_reference",calibrationStatus="not_a_building_validation",scope="Reference screening dimensions only; no claim of Chinese code compliance",codeLocation="CareHomeEnvironment",referenceIds=new List<string>{"S01"}});
            AddPrototype(list,"information.selfFeelingThreshold",SelfFeelingThreshold,"prototype_index_0_100","CareHomeInformation","Subjective description boundary; not a validated clinical scale",null,null,"P18");
            AddPrototype(list,"information.noticeableFeelingThreshold",NoticeableFeelingThreshold,"prototype_index_0_100","CareHomeInformation","Sender-side expression boundary; not a clinical cutoff",null,null,"P18");
            AddPrototype(list,"information.activityPreferenceBonus",InformationPreferenceBonus,"prototype_option_score","CareHomeInformation","Synthetic personal preference contribution; no fitted effect size",null,null,"P32");
            var infoValues=new[]{InformationAbilityThreshold,InformationReadingMinimum,InformationCorrectedVisionMinimum,InformationStaffSupportSkill,InformationGestureSkill,InformationMemoryThreshold,InformationRecipientSenseMinimum,InformationFamiliarMultiplier,InformationExtraResponseMinutes};
            var infoNames=new[]{"abilityThreshold","readingMinimum","correctedVisionMinimum","staffSupportSkill","gestureSkill","memoryTimeSupportThreshold","recipientSenseMinimum","familiarPartnerMultiplier","extraResponseMinutes"};
            for(int i=0;i<infoValues.Length;i++)AddPrototype(list,"information."+infoNames[i],infoValues[i],i==7?"dimensionless_multiplier":i==8?"simulated_minute":"prototype_ability_or_skill_index_0_100","CareHomeInformation","Deterministic support rule assumption, not a clinical cutoff or measured intervention effect",null,null,"P32","P42");
            var conversationValues=new[]{ConversationTurnMinutes,ConversationInviteTimeout,ConversationIdleTimeout,ConversationResumeDelay,ConversationQuietMinutes,ConversationNoiseLimit,ConversationComplexUnderstanding,(float)ConversationRepairLimit,ConversationSessionTurnLimit,ConversationTranscriptLimit,ConversationClosedLimit};
            var conversationNames=new[]{"turnMinutes","inviteTimeout","idleTimeout","resumeDelay","quietMinutes","syntheticNoiseLimit","complexUnderstandingThreshold","repairLimit","sessionTurnLimit","recentUtteranceLimit","closedHistoryLimit"};
            for(int i=0;i<conversationValues.Length;i++)AddPrototype(list,"conversation."+conversationNames[i],conversationValues[i],i<5?"simulated_minute":i==5?"nominal_dB_synthetic":i==6?"prototype_ability_index_0_100":"count","CareHomeCommunication","Uncalibrated structured dialogue and retention rule; literature motivates the mechanism, not these numerical effects",null,null,"P18","P32","P42");
            var commitmentValues=new[]{PromiseDelayMinutes,PromiseWindowMinutes,CommitmentContactCooldown,HandoverPrepareMinutes,HandoverReadMinutes,BriefTalkMinutes,BriefReplyTimeout};
            var commitmentNames=new[]{"returnDelay","windowWidth","contactCooldown","handoverPreparation","handoverReading","concurrentTalk","briefReplyTimeout"};
            for(int i=0;i<commitmentValues.Length;i++)AddPrototype(list,"commitment."+commitmentNames[i],commitmentValues[i],"simulated_minute","CareHomeCommitments / CareHomeConcurrentTalk","Uncalibrated prototype timing; literature supports accountable follow-up and protected communication, not these durations",null,null,"P23","P41","P39","P61");
            var socialValues=new[]{SocialFamiliarStep,SocialCompanionStep,SocialCircleThreshold,SocialCircleEvents,FoundationSupportMinutes,foundation.relationshipRate};var socialNames=new[]{"familiarStep","companyStep","circleThreshold","circleExperiences","supportMinutes","relationshipRate"};
            for(int i=0;i<socialValues.Length;i++)AddPrototype(list,"foundation."+socialNames[i],socialValues[i],i==4?"simulated_minute":"prototype_index_or_count","CareHomeSocialDynamics","Foundation only; uncalibrated assumptions, no inferred clinical effect",null,null,"P33","P34","P39","P57");
            return list;
        }
        public CareRunConfiguration CurrentRunConfiguration()
        {
            return new CareRunConfiguration{modelVersion=ModelVersion,parameterRegistryVersion=ParameterRegistryVersion,seed=seed,scenario=scenario,policy=policy,population=residents.Count,
                tuningVersion=tuning.version,tuningSource=provenanceTuningSource,housingPolicyVersion=housingPolicyVersion,interventions=interventions,loungeCapacity=loungeCapacity,bathCapacity=bathCapacity,
                housingOperations=housingOperations,pilotMode=pilotMode,devicesEnabled=devicesEnabled,autoAssignNewHousingApplications=autoAssignNewHousingApplications,
                housingPairAware=housingPairAware,housingWorkloadAware=housingWorkloadAware,housingRandomized=housingRandomized,lifeEventsEnabled=lifeEventsEnabled,
                roundScale=roundScale,metresPerMapUnit=metresPerMapUnit,calibratedServiceScale=calibratedServiceScale,
                controls=new CareExperimentControls{legacyWishesEnabled=LegacyWishesEnabled,personalInformationEnabled=PersonalInformationEnabled,communicationModelEnabled=CommunicationModelEnabled,commitmentsEnabled=CommitmentModelEnabled,foundationEnabled=FoundationEnabled},personalProfilesSha256=PersonalProfilesHash(),parameters=ParameterEvidence(),housingRules=housingRules,shifts=weekShifts,
                staff=CareStaff().OrderBy(x=>x.id,StringComparer.Ordinal).Select(x=>new CareStaffConfiguration{id=x.id,role=x.role.ToString(),level=x.level,recruited=x.recruited,nightShift=x.nightShift,clinicalQualified=x.clinicalQualified,zone=x.workZone,focus=x.workFocus,pendingShift=x.pendingShift,pendingShiftAt=x.pendingShiftAt}).ToList(),
                activities=weekActivities.Select(x=>new CareActivityConfiguration{id=x.id,title=x.title,kind=x.kind,roomId=x.roomId,groupId=x.groupId,week=x.week,day=x.day,start=x.start,duration=x.duration,capacity=x.capacity,requiredStaff=x.requiredStaff}).ToList()};
        }
        public static string ProvenanceHash(string text)
        {using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text??""))).Replace("-","").ToLowerInvariant();}
        CareCodeIdentity CodeIdentity()
        {
            if(provenanceCode!=null)return provenanceCode;
            provenanceCode=new CareCodeIdentity{loadedModuleId=GetType().Assembly.ManifestModule.ModuleVersionId.ToString(),status="assembly_file_unavailable_source_not_verified"};
            try
            {
                string assembly=GetType().Assembly.Location;
                using(var file=File.OpenRead(assembly))using(var sha=SHA256.Create())provenanceCode.assemblySha256=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();
                provenanceCode.status="binary_identified_source_not_verified";
                string descriptor=Path.Combine(Path.GetDirectoryName(assembly),"carehome-build.json");
                if(File.Exists(descriptor))
                {
                    var build=JsonUtility.FromJson<CareBuildDescriptor>(File.ReadAllText(descriptor,Encoding.UTF8));
                    if(build!=null&&build.schemaVersion==1&&string.Equals(build.assemblySha256,provenanceCode.assemblySha256,StringComparison.OrdinalIgnoreCase))
                    {provenanceCode.sourceSetSha256=build.sourceSetSha256;provenanceCode.buildLabel=build.buildLabel;provenanceCode.status="binary_matches_build_source_manifest";}
                    else provenanceCode.status="build_manifest_mismatch_source_not_verified";
                }
            }
            catch(Exception){provenanceCode.status="identity_read_failed_source_not_verified";}
            return provenanceCode;
        }
        void EnsureProvenanceOutputOwner()
        {
            string directory=Path.GetFullPath(outputDirectory);
            if(provenanceOutputOwners.TryGetValue(directory,out var owner)&&owner==runId)return;
            foreach(string file in new[]{"run-manifest.json","snapshot.json"})
            {
                string path=Path.Combine(directory,file);if(!File.Exists(path))continue;
                string existing=JsonUtility.FromJson<CareSnapshot>(File.ReadAllText(path,Encoding.UTF8))?.runId;
                if(existing!=runId)throw new InvalidDataException("Output directory belongs to another run; historical files were not replaced.");
            }
            provenanceOutputOwners[directory]=runId;
        }
        static void WriteProvenanceJson(string path,string text)
        {
            string temp=path+".tmp";File.WriteAllText(temp,text,new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }
        void WriteRunProvenance(string note)
        {
            string manifest=Path.Combine(outputDirectory,"run-manifest.json");
            if(!File.Exists(manifest))
                using(var stream=new FileStream(manifest,FileMode.CreateNew,FileAccess.Write))using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))
                    writer.Write(JsonUtility.ToJson(new CareRunManifest{runId=runId,parentRunId=provenanceParentRunId,modelVersion=ModelVersion,parameterRegistryVersion=ParameterRegistryVersion,createdUtc=DateTime.UtcNow.ToString("o"),mapSignatureSha256=ProvenanceHash(MapSignature()),code=CodeIdentity(),initialUnits=UnitDefinitions()},true));
            string initial=Path.Combine(outputDirectory,"initial-inputs.json");
            if(initialInputsJson!=null&&!File.Exists(initial))WriteProvenanceJson(initial,initialInputsJson);
            WriteProvenanceJson(Path.Combine(outputDirectory,"units.json"),JsonUtility.ToJson(UnitDefinitions(),true));
            string configuration=JsonUtility.ToJson(CurrentRunConfiguration());
            string signature=ProvenanceHash(configuration),key=Path.GetFullPath(outputDirectory);
            if(!provenanceLastConfiguration.TryGetValue(key,out var previous)||previous!=signature)
            {
                int revision=provenanceRevisions.TryGetValue(key,out var old)?old+1:0;
                var observation=new CareConfigurationObservation{revision=revision,runId=runId,observedAtSimulatedMinute=minute,configurationSha256=signature,note=note,configuration=JsonUtility.FromJson<CareRunConfiguration>(configuration)};
                File.AppendAllText(Path.Combine(outputDirectory,"configuration-history.jsonl"),JsonUtility.ToJson(observation)+"\n",new UTF8Encoding(false));
                provenanceLastConfiguration[key]=signature;provenanceRevisions[key]=revision;
            }
            WriteProvenanceJson(Path.Combine(outputDirectory,"configuration-current.json"),configuration);
        }
        static bool ValidSavedTuning(CareHomeTuning value)
        {
            if(value==null||string.IsNullOrEmpty(value.version))return false;
            foreach(var field in typeof(CareHomeTuning).GetFields(BindingFlags.Public|BindingFlags.Instance))
            {
                if(field.FieldType==typeof(float)&&!Finite((float)field.GetValue(value)))return false;
            }
            return value.tierA>=1&&value.tierB>=1&&value.tierA+value.tierB<24&&value.roundDayC>0&&value.modelRequestsPer4h>=1;
        }
    }
}
