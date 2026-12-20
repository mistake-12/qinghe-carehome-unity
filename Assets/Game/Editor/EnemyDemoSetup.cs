using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BattleCity.Editor
{
    [InitializeOnLoad]
    public static class EnemyDemoSetup
    {
        const string Prefab = "Assets/Game/Prefabs/EnemyAttackDemo.prefab";
        static EnemyDemoSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (!File.Exists(Prefab) && File.Exists(CityDemoBuilder.ScenePath) && !EditorApplication.isPlayingOrWillChangePlaymode && !SceneManager.GetActiveScene().isDirty) Install();
            };
        }
        static Sprite Import(string path, float ppu, Vector2 pivot)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = ppu; ti.alphaIsTransparency = true; ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Bilinear; ti.textureCompression = TextureImporterCompression.Uncompressed;
            var data = new TextureImporterSettings(); ti.ReadTextureSettings(data);
            data.spriteAlignment = (int)SpriteAlignment.Custom; data.spritePivot = pivot; ti.SetTextureSettings(data);
            ti.SaveAndReimport(); return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        static Sprite Person(string name, float x, float y, float w, float h, float feetX, float feetY)
        { return Import("Assets/Game/Art/EnemyDemo/" + name + ".png", 165, new Vector2((feetX-x)/w, (y+h-feetY)/h)); }
        static Sprite Fx(string name) { return Import("Assets/Game/Art/SharedAttackFX/" + name + ".png", 160, new Vector2(.5f,.5f)); }
        [MenuItem("Battle City/Enemy Demo/Install In Existing City")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (SceneManager.GetActiveScene().path != CityDemoBuilder.ScenePath) EditorSceneManager.OpenScene(CityDemoBuilder.ScenePath);
            var player = Object.FindObjectOfType<CityPlayer>();
            if (!player) throw new System.Exception("Existing CityPlayer is required; do not create a second controller.");
            var enemy = Object.FindObjectOfType<EnemyAttackDemo>();
            if (!enemy)
            {
                var go = new GameObject("Enemy • shared attack prototype"); go.transform.SetParent(player.transform.parent);
                go.transform.position = player.transform.position + Vector3.right * 3;
                var rb = go.AddComponent<Rigidbody2D>(); rb.gravityScale=0; rb.constraints=RigidbodyConstraints2D.FreezeRotation;
                rb.collisionDetectionMode=CollisionDetectionMode2D.Continuous; rb.interpolation=RigidbodyInterpolation2D.Interpolate;
                var collider = go.AddComponent<CircleCollider2D>(); collider.radius=.3f; collider.sharedMaterial=player.GetComponent<Collider2D>().sharedMaterial;
                go.AddComponent<CityDepthSort>();
                enemy = go.AddComponent<EnemyAttackDemo>();
                var art = new GameObject("Cropped second-row character"); art.transform.SetParent(go.transform,false);
                enemy.character = art.AddComponent<SpriteRenderer>();
            }
            enemy.player=player.transform;
            enemy.down=Person("Down",75,350,171,282,160,620);
            enemy.up=Person("Up",295,350,161,282,374,620);
            enemy.left=Person("Left",531,350,133,282,611,620);
            enemy.right=Person("Right",752,350,144,282,814,621);
            enemy.preparations=new[]{Person("Ready1",972,362,175,270,1059,621),Person("Ready2",1180,365,207,267,1280,621),Person("Ready3",1421,364,198,268,1518,620)};
            enemy.bullet=Fx("Bullet"); enemy.dart=Fx("Dart"); enemy.slash=Fx("Slash"); enemy.hammer=Fx("Hammer"); enemy.electric=Fx("Electric"); enemy.mine=Fx("Mine"); enemy.explosion=Fx("Explosion");
            enemy.character.sprite=enemy.left;
            PrefabUtility.SaveAsPrefabAssetAndConnect(enemy.gameObject,Prefab,InteractionMode.AutomatedAction);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene()); AssetDatabase.SaveAssets();
            Selection.activeObject=enemy.gameObject;
            Debug.Log("Enemy demo installed in existing CityDemo. Map and player controller unchanged. Play: WASD dodge, 1–8 select, T cycle; no damage.");
        }
    }
}
