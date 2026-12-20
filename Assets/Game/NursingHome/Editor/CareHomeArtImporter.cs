using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace CareHome.Editor
{
    public static class CareHomeArtImporter
    {
        const string Raw="Assets/Game/NursingHome/Art2/Raw/Characters";
        const string Ready="Assets/Game/NursingHome/Resources/CareHomeArt/Characters";
        const int Cell=128,Columns=5,Rows=4;

        [MenuItem("Care Home/Import Character Art")]
        public static void ImportBatch()
        {
            int count=ImportAll();
            File.WriteAllText("Assets/Game/NursingHome/Documentation/ArtImportValidation.txt",
                "Imported "+count+" character sheets with four directions and five frames each.\n");
            AssetDatabase.Refresh();
            if(Application.isBatchMode)EditorApplication.Exit(0);
        }

        public static int ImportAll()
        {
            if(!Directory.Exists(Raw))return 0;
            Directory.CreateDirectory(Ready);
            int count=0;
            foreach(var file in Directory.GetFiles(Raw,"*.png").OrderBy(x=>x,StringComparer.Ordinal))
            {
                string id=Path.GetFileNameWithoutExtension(file);
                if(!IsAgentId(id))continue;
                string path=Ready+"/"+id+".png";
                if(!File.Exists(path)||File.GetLastWriteTimeUtc(path)<File.GetLastWriteTimeUtc(file))
                    Normalize(file,path);
                Configure(path,id);
                count++;
            }
            string icon="Assets/Game/NursingHome/Resources/CareHomeArt/Icons/D01.png";
            if(File.Exists(icon))
            {
                AssetDatabase.ImportAsset(icon,ImportAssetOptions.ForceSynchronousImport);
                var importer=(TextureImporter)AssetImporter.GetAtPath(icon);
                importer.textureType=TextureImporterType.Sprite;importer.spriteImportMode=SpriteImportMode.Single;
                importer.spritePixelsPerUnit=64;importer.filterMode=FilterMode.Bilinear;
                importer.textureCompression=TextureImporterCompression.Uncompressed;importer.mipmapEnabled=false;
                importer.alphaIsTransparency=true;importer.maxTextureSize=256;importer.SaveAndReimport();
            }
            CareHomeVisuals.Invalidate();
            return count;
        }

        static bool IsAgentId(string id)
        {
            if(id.Length!=3||!int.TryParse(id.Substring(1),out int number))return false;
            switch(id[0])
            {
                case 'E':case 'F':return number>=1&&number<=24;
                case 'C':return number>=1&&number<=9;
                case 'N':return number>=1&&number<=2;
                case 'L':case 'M':return number==1;
                default:return false;
            }
        }

        static void Normalize(string file,string target)
        {
            var source=new Texture2D(2,2,TextureFormat.RGBA32,false);
            if(!source.LoadImage(File.ReadAllBytes(file)))throw new InvalidDataException("Invalid sprite sheet: "+file);
            var sourcePixels=source.GetPixels32();
            var pixels=new Color32[Columns*Cell*Rows*Cell];
            int width=source.width,height=source.height;
            for(int row=0;row<Rows;row++)for(int col=0;col<Columns;col++)
            {
                int x0=Mathf.RoundToInt(col*width/(float)Columns),x1=Mathf.RoundToInt((col+1)*width/(float)Columns);
                int y0=height-Mathf.RoundToInt((row+1)*height/(float)Rows);
                int y1=height-Mathf.RoundToInt(row*height/(float)Rows);
                int minX=x1,minY=y1,maxX=x0-1,maxY=y0-1;
                for(int y=y0;y<y1;y++)for(int x=x0;x<x1;x++)
                {
                    if(sourcePixels[y*width+x].a<24)continue;
                    minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
                }
                if(maxX<minX||maxY<minY)throw new InvalidDataException("Empty frame "+id(file)+" row "+row+" col "+col);
                float scale=Mathf.Min(108f/(maxY-minY+1),116f/(maxX-minX+1));
                int targetWidth=Mathf.Clamp(Mathf.RoundToInt((maxX-minX+1)*scale),1,116);
                int targetHeight=Mathf.Clamp(Mathf.RoundToInt((maxY-minY+1)*scale),1,108);
                int left=col*Cell+(Cell-targetWidth)/2,bottom=(Rows-1-row)*Cell+8;
                for(int dy=0;dy<targetHeight;dy++)for(int dx=0;dx<targetWidth;dx++)
                {
                    float sx=minX+(dx+.5f)*(maxX-minX+1)/targetWidth-.5f;
                    float sy=minY+(dy+.5f)*(maxY-minY+1)/targetHeight-.5f;
                    var color=Sample(sourcePixels,width,height,sx,sy);
                    pixels[(bottom+dy)*(Columns*Cell)+left+dx]=color.a<8?new Color32(0,0,0,0):color;
                }
            }
            var ready=new Texture2D(Columns*Cell,Rows*Cell,TextureFormat.RGBA32,false);
            ready.SetPixels32(pixels);ready.Apply();File.WriteAllBytes(target,ready.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(ready);UnityEngine.Object.DestroyImmediate(source);
        }

        static string id(string path)=>Path.GetFileNameWithoutExtension(path);
        static Color32 Sample(Color32[] pixels,int width,int height,float x,float y)
        {
            int x0=Mathf.Clamp(Mathf.FloorToInt(x),0,width-1),y0=Mathf.Clamp(Mathf.FloorToInt(y),0,height-1);
            int x1=Mathf.Min(width-1,x0+1),y1=Mathf.Min(height-1,y0+1);
            float fx=Mathf.Clamp01(x-x0),fy=Mathf.Clamp01(y-y0);
            Color bottom=Color.Lerp(pixels[y0*width+x0],pixels[y0*width+x1],fx);
            Color top=Color.Lerp(pixels[y1*width+x0],pixels[y1*width+x1],fx);
            return Color.Lerp(bottom,top,fy);
        }

        static void Configure(string path,string id)
        {
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Sprite;importer.spriteImportMode=SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit=64;importer.filterMode=FilterMode.Bilinear;
            importer.textureCompression=TextureImporterCompression.Uncompressed;importer.mipmapEnabled=false;
            importer.alphaIsTransparency=true;importer.maxTextureSize=1024;importer.SaveAndReimport();
            var factory=new SpriteDataProviderFactories();factory.Init();
            var provider=factory.GetSpriteEditorDataProviderFromObject(importer);provider.InitSpriteEditorDataProvider();
            var old=provider.GetSpriteRects().ToDictionary(x=>x.name);
            var slices=new List<SpriteRect>();
            for(int row=0;row<Rows;row++)for(int col=0;col<Columns;col++)
            {
                string name=id+"_"+row+"_"+col;
                slices.Add(new SpriteRect{name=name,rect=new Rect(col*Cell,(Rows-1-row)*Cell,Cell,Cell),
                    alignment=SpriteAlignment.Custom,pivot=new Vector2(.5f,8f/Cell),
                    spriteID=old.TryGetValue(name,out var previous)?previous.spriteID:GUID.Generate()});
            }
            provider.SetSpriteRects(slices.ToArray());
            provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(slices.Select(x=>new SpriteNameFileIdPair(x.name,x.spriteID)));
            provider.Apply();importer.SaveAndReimport();
            var imported=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().Where(x=>x.name.StartsWith(id+"_",StringComparison.Ordinal)).ToArray();
            if(imported.Length!=20||imported.Any(x=>Mathf.Abs(x.pivot.x-64)>1||Mathf.Abs(x.pivot.y-8)>1))
                throw new InvalidDataException("Sprite slicing or foot pivot failed: "+id);
        }
    }
}
