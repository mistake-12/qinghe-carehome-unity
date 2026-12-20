using System.IO;
using UnityEditor;
using UnityEngine;

namespace BattleCity.Editor
{
    [InitializeOnLoad]
    public static class FullDemoInstaller
    {
        const string AssetPath="Assets/Game/Resources/FullDemoDatabase.asset";
        static FullDemoInstaller(){EditorApplication.delayCall+=()=>{var data=AssetDatabase.LoadAssetAtPath<FullDemoDatabase>(AssetPath);if(!data||data.schemaVersion<5||data.jobs==null||data.jobs.Length!=12||data.agentActionRules==null||data.agentActionRules.Length==0)PrepareData();};}
        [MenuItem("Battle City/Full Demo/Prepare Data")]
        public static void PrepareData()
        {
            Directory.CreateDirectory("Assets/Game/Resources");
            var asset=AssetDatabase.LoadAssetAtPath<FullDemoDatabase>(AssetPath);
            var defaults=FullDemoDatabase.CreateDefaults();
            if(!asset){asset=ScriptableObject.CreateInstance<FullDemoDatabase>();AssetDatabase.CreateAsset(asset,AssetPath);}
            EditorUtility.CopySerialized(defaults,asset);asset.name="FullDemoDatabase";EditorUtility.SetDirty(asset);Object.DestroyImmediate(defaults);
            AssetDatabase.SaveAssets();AssetDatabase.Refresh();
            Debug.Log("Full Demo data prepared: 8 configurable weapons and a seven-day campaign.");
        }
        public static void PrepareDataBatch(){PrepareData();}
    }
}
