using System;
using System.Linq;
using UnityEngine;

namespace CareHome
{
    public sealed partial class CareHomeSimulation
    {
        public bool pilotMode;
        public string ScenarioLabel=>pilotMode?"研究小情境 · 6位老人":ScenarioNames[scenario];

        // Uses the same floor, task engine and role decision loop as the 24-person scene.
        public void StartPilotScenario()
        {
            StartScenario(0,true,false);
            pilotMode=true;minute=720;observedMinute=720;lastPartOneMinute=720;
            lastPeriod=3;nextMetric=960;nextAssessment=750;nextHandover=1190;
            tasks.Clear();taskById.Clear();records.Clear();signals.Clear();taskSequence=signalSequence=0;
            roundsCompleted=visitsCompleted=signalsVerified=0;requestsThisPeriod=0;

            var removed=residents.Skip(6).Concat(caregivers.Skip(2)).Concat(nurses.Skip(1)).Concat(families.Skip(2)).ToArray();
            foreach(var a in removed)
            {
                agents.Remove(a);
                if(a.body){a.body.gameObject.SetActive(false);Destroy(a.body.gameObject);}
            }
            residents.RemoveRange(6,residents.Count-6);
            caregivers.RemoveRange(2,caregivers.Count-2);
            nurses.RemoveRange(1,nurses.Count-1);
            families.RemoveRange(2,families.Count-2);
            careDevices.RemoveAll(x=>x.resident>=6);
            roomPlacements.RemoveAll(x=>!residents.Any(r=>r.id==x.residentId));
            phones.RemoveAll(x=>!residents.Any(r=>r.id==x.residentId));
            weekShifts.RemoveAll(x=>!agents.Any(a=>a.id==x.staffId));
            weekShifts.RemoveAll(x=>x.staffId==caregivers[0].id||x.staffId==caregivers[1].id);
            AddShift(caregivers[0],0,480,960);
            AddShift(caregivers[1],0,720,1200);
            RefreshDeviceVisuals();

            var tiers=new[]{CareTier.A,CareTier.A,CareTier.B,CareTier.B,CareTier.C,CareTier.C};
            var personalities=new[]{0,11,3,6,10,1};
            var ability=new[]{
                new CareAbilities{selfCare=90,mobility=90,understanding=90,memory=85,hearing=80,vision=75,speechClarity=90},
                new CareAbilities{selfCare=85,mobility=85,understanding=90,memory=85,hearing=35,vision=80,speechClarity=90},
                new CareAbilities{selfCare=60,mobility=35,understanding=90,memory=90,hearing=85,vision=80,speechClarity=95},
                new CareAbilities{selfCare=80,mobility=85,understanding=65,memory=40,hearing=80,vision=80,speechClarity=75},
                new CareAbilities{selfCare=25,mobility=15,understanding=90,memory=85,hearing=80,vision=70,speechClarity=90},
                new CareAbilities{selfCare=35,mobility=45,understanding=65,memory=60,hearing=70,vision=45,speechClarity=40}
            };
            for(int i=0;i<residents.Count;i++)
            {
                var r=residents[i];r.careTier=tiers[i];r.personality=personalities[i];r.abilities=ability[i];
                r.mealSupport=tiers[i]==CareTier.C?CareSupport.AssistOne:tiers[i]==CareTier.B?CareSupport.Prompt:CareSupport.Independent;
                r.hygieneSupport=tiers[i]==CareTier.C?CareSupport.AssistTwo:tiers[i]==CareTier.B?CareSupport.AssistOne:CareSupport.Independent;
                r.mobilitySupport=i==4?CareSupport.AssistTwo:tiers[i]==CareTier.B?CareSupport.Prompt:CareSupport.Independent;
                r.nextRound=minute+RoundInterval(r,false)+(i%3)*2;
                r.trust=new[]{65f,50f};r.friendship=new float[6];r.nextDecision=minute+i*2;
                r.taskId=-1;r.route.Clear();r.actionUntil=0;r.activity="研究情境 · 房间休息";
            }
            caregivers[0].nextDecision=minute+2;caregivers[1].nextDecision=minute+3;
            nurses[0].nextDecision=minute+4;careLead.nextDecision=minute+5;
            manager.nextDecision=minute+6;device.nextDecision=minute+7;
            families[0].linkedResident=2;families[0].linkedResidentId=residents[2].id;families[0].name=residents[2].name.Substring(0,1)+"家属";
            families[0].nextVisit=840;families[0].nextVisitPrompt=840;families[0].nextCallOpportunity=1000;families[0].nextDecision=840;
            families[1].linkedResident=4;families[1].linkedResidentId=residents[4].id;families[1].name=residents[4].name.Substring(0,1)+"家属";
            families[1].nextVisit=minute+10080;families[1].nextVisitPrompt=families[1].nextVisit;families[1].nextCallOpportunity=900;families[1].nextDecision=900;
            selectedAgent=roleFilter=0;
            InitializeLife();
            ObserveResidentNeeds();
            lastEvent="6人研究情境：两名护工、一名护士、一名护理主管；探访与电话均为明确的合成事件";
            SaveSnapshot("6人研究情境初始");
        }
    }
}
