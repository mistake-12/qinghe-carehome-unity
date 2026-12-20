using System;
using System.Collections.Generic;

namespace CareHome
{
    // Named constants retain the exact v8 float values; none is a clinical calibration.
    public static class CareModelConstants
    {
        public const float MinutesPerRealSecond=2f,SimulationStep=.25f;
        public const float IndependentPace=2.5f,PromptPace=2.15f,AssistOnePace=1.7f,AssistTwoPace=1.35f,StaffPace=3.1f;
        public const float HungerRate=.085f,AwakeFatigueRate=.048f,SleepFatigueRate=-.23f,RestFatigueRate=-.11f;
        public const float HygieneRate=.035f,NeatHygieneRate=.052f,LonelinessRate=.048f,DiscomfortRate=.027f;
        public const float MealMinutes=16,HygieneMinutes=23,SocialMinutes=20,ReassureMinutes=18,ComfortMinutes=16,CheckMinutes=12;
    }
    [Serializable] public sealed class CareExperimentControls
    {
        public int schemaVersion=1;
        public bool legacyWishesEnabled=true,communicationModelEnabled=true;
        public bool personalInformationEnabled=true;
        public bool commitmentsEnabled=true;
        public bool foundationEnabled=true;
    }
    [Serializable] public sealed class CareParameterEvidence
    {
        public string id,value,unit,sourceKind="prototype_assumption",calibrationStatus="not_calibrated",scope,codeLocation;
        public bool hasSensitivityRange;
        public float sensitivityMin,sensitivityMax;
        public string rangeMeaning="sensitivity_only_not_a_clinical_interval";
        public List<string> referenceIds=new List<string>();
    }
    [Serializable] public sealed class CareUnitDefinitions
    {
        public string version="carehome-units-v1",distance="map_unit",time="simulated_minute",work="staff_simulated_person_minute";
        public float assumedMetresPerMapUnit,theoreticalMinutesPerRealSecondAt1x=CareModelConstants.MinutesPerRealSecond,simulationStep=CareModelConstants.SimulationStep;
        public bool realDimensionsVerified=false,walkingSpeedCalibrated=false,serviceDurationsCalibrated=false;
        public string interpretation="Metres use an assumed map scale. Playback speed changes wall-clock pacing, not task or travel duration in simulation time. Frame clamping, pause and pending AI may reduce actual throughput.";
        public string noise="nominal_dB_in_a_synthetic_model_not_a_sound_measurement";
    }
    [Serializable] public sealed class CareStaffConfiguration
    {
        public string id,role;
        public int level,zone,focus,pendingShift;
        public bool recruited,nightShift,clinicalQualified;
        public float pendingShiftAt;
    }
    [Serializable] public sealed class CareActivityConfiguration
    {
        public string id,title,kind,roomId,groupId;
        public int week,day,start,duration,capacity,requiredStaff;
    }
    [Serializable] public sealed class CareRunConfiguration
    {
        public int schemaVersion=1,seed,scenario,policy,population,housingPolicyVersion,interventions,loungeCapacity,bathCapacity;
        public string modelVersion,parameterRegistryVersion,metricSchemaVersion="legacy-metrics-v3-with-separate-unit-manifest",tuningVersion,tuningSource,personalProfilesSha256;
        public string parameterValueNote="Current effective values; ranges are sensitivity proposals, not validated intervals. Registry covers tuning fields, named core constants, persona presets and unit/reference assumptions; other literals remain prototype assumptions.";
        public bool housingOperations,pilotMode,devicesEnabled,autoAssignNewHousingApplications,housingPairAware,housingWorkloadAware,housingRandomized,lifeEventsEnabled;
        public float roundScale,metresPerMapUnit,calibratedServiceScale;
        public CareExperimentControls controls;
        public List<CareParameterEvidence> parameters=new List<CareParameterEvidence>();
        public List<CareStaffConfiguration> staff=new List<CareStaffConfiguration>();
        public List<CareShift> shifts=new List<CareShift>();
        public List<CareActivityConfiguration> activities=new List<CareActivityConfiguration>();
        public List<HousingRule> housingRules=new List<HousingRule>();
    }
    [Serializable] public sealed class CareInitialInputs
    {
        public string runId,captureStage="before_first_advance",configurationSha256;
        public float simulatedMinute;
        public CareRunConfiguration configuration;
        public List<CareAgent> people;
        public List<CareConversation> conversations;
        public List<CareCommitment> commitments;
        public List<CareHandover> handovers;
        public List<CareConcurrentTalk> briefTalks;
        public CareFoundationState foundation;
    }
    [Serializable] public sealed class CareBuildSource
    {public string path,sha256;}
    [Serializable] public sealed class CareBuildDescriptor
    {
        public int schemaVersion;
        public string buildLabel,builtUtc,assemblySha256,sourceSetSha256,compiler;
        public List<CareBuildSource> sources;
    }
    [Serializable] public sealed class CareCodeIdentity
    {public string assemblySha256,loadedModuleId,sourceSetSha256,buildLabel,status;}
    [Serializable] public sealed class CareRunManifest
    {
        public int schemaVersion=1;
        public string runId,parentRunId,modelVersion,parameterRegistryVersion,createdUtc,mapSignatureSha256;
        public CareCodeIdentity code;
        public CareUnitDefinitions initialUnits;
        public string initialInputsFile="initial-inputs.json",configurationHistoryFile="configuration-history.jsonl";
        public string initialCaptureRule="Initial inputs freeze before the first Advance; setup-only saves may not have initial-inputs.json yet. Configuration history records checkpoint observations, not every unobserved direct field mutation.";
    }
    [Serializable] public sealed class CareConfigurationObservation
    {public int revision;public string runId,configurationSha256,note;public float observedAtSimulatedMinute;public CareRunConfiguration configuration;}
}
