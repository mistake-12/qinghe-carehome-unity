# Offline crop/import-data preparation only. Does not start or control Unity.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
if(-not ('CharacterPixelBounds' -as [type])) {
Add-Type -TypeDefinition @'
public static class CharacterPixelBounds {
    public static int[] Find(byte[] p,int stride,int x0,int y0,int x1,int y1) {
        int minX=x1,minY=y1,maxX=x0,maxY=y0;
        for(int y=y0;y<y1;y++) for(int x=x0;x<x1;x++) if(p[y*stride+x*4+3]>32) {
            minX=System.Math.Min(minX,x); maxX=System.Math.Max(maxX,x); minY=System.Math.Min(minY,y); maxY=System.Math.Max(maxY,y);
        }
        int footMin=maxX,footMax=minX;
        for(int y=System.Math.Max(minY,maxY-22);y<=maxY;y++) for(int x=minX;x<=maxX;x++) if(p[y*stride+x*4+3]>128) {
            footMin=System.Math.Min(footMin,x);footMax=System.Math.Max(footMax,x);
        }
        return new int[]{minX,minY,maxX,maxY,footMin,footMax};
    }
}
'@
}
$projectRoot=[System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artRoot=Join-Path $projectRoot 'Assets/Game/Art/Characters'
$sourceRoot=Join-Path $projectRoot 'Assets/Game/Art/CharacterSources'
$resourcesRoot=Join-Path $projectRoot 'Assets/Game/Resources'
New-Item -ItemType Directory -Force $artRoot,$sourceRoot,$resourcesRoot | Out-Null
$definitions=@(
    @{id='01_Suit';name='西装男';file='1e2675e4-38df-46a4-8fbb-80f8044552a5';rows=@(@(65,338),@(350,634),@(647,921));cols=@(@(75,246),@(295,456),@(531,664),@(752,896),@(972,1147),@(1180,1387),@(1421,1619))},
    @{id='02_Muscle';name='肌肉男';file='d2ef6d88-5feb-41ed-b286-7b9a0791eb0c';rows=@(@(78,330),@(385,636),@(690,942));cols=@(@(96,262),@(263,443),@(485,641),@(695,839),@(867,1080),@(1080,1306),@(1306,1535))},
    @{id='03_RedHair';name='红发女';file='e2d40d0a-a684-4d17-a7a9-a17063170653';rows=@(@(64,323),@(365,635),@(678,947));cols=@(@(96,240),@(282,432),@(460,640),@(668,855),@(872,1048),@(1096,1282),@(1298,1535))},
    @{id='04_Police';name='战术警察';file='65c6bee6-793c-42be-a8a3-58167371a1b5';rows=@(@(80,333),@(390,643),@(702,955));cols=@(@(96,236),@(266,425),@(472,619),@(667,818),@(859,1042),@(1080,1287),@(1320,1535))},
    @{id='05_Worker';sourceName='05_Worker_Replacement';name='工地工人';file='70708e82-83fc-4072-9470-a0ac23d02ef0';rows=@(@(5,347),@(348,687),@(688,1024));cols=@(@(27,222),@(235,428),@(444,614),@(642,818),@(835,1060),@(1061,1292),@(1293,1536))},
    @{id='06_Chef';name='厨师';file='aed3dda7-9136-4f7b-aa3d-ce9a17c6cc17';rows=@(@(0,333),@(334,662),@(663,1007));cols=@(@(38,230),@(240,431),@(461,630),@(650,823),@(825,1051),@(1052,1308),@(1308,1535))},
    @{id='07_Nurse';name='护士';file='f730a53b-3eff-423a-af2b-c01feac4d335';rows=@(@(0,338),@(340,675),@(678,1018));cols=@(@(40,214),@(251,429),@(453,640),@(656,843),@(883,1070),@(1096,1307),@(1308,1535))},
    @{id='08_Soldier';name='军人';file='853d589c-a23f-4b20-aa0a-e0ad56f04f60';rows=@(@(20,352),@(353,677),@(678,1007));cols=@(@(35,228),@(242,431),@(439,619),@(635,817),@(833,1052),@(1053,1290),@(1291,1535))},
    @{id='09_Patrol';name='巡警';file='9661d132-296d-4c88-b004-4a67ed088539';rows=@(@(20,352),@(355,678),@(680,1015));cols=@(@(24,219),@(225,426),@(445,623),@(645,816),@(835,1060),@(1061,1291),@(1292,1535))},
    @{id='10_Firefighter';name='消防员';file='6f936668-7be3-43ff-9741-4807e16996ef';rows=@(@(8,350),@(351,690),@(692,1024));cols=@(@(24,221),@(230,428),@(437,622),@(633,819),@(830,1057),@(1058,1295),@(1296,1536))},
    @{id='11_Doctor';name='医生';file='1d04188a-e599-4b89-a40b-a62cf667c38d';rows=@(@(0,342),@(345,678),@(680,1018));cols=@(@(31,220),@(237,434),@(460,631),@(648,828),@(833,1058),@(1059,1296),@(1297,1535))}
)
$metaTemplate=Get-Content (Join-Path $projectRoot 'Assets/Game/Art/EnemyDemo/Down.png.meta') -Raw
$names=@('Down','Up','Left','Right','Ready1','Ready2','Ready3')
$manifest=[System.Collections.Generic.List[object]]::new()
$looks=[System.Collections.Generic.List[string]]::new()
for($role=0;$role -lt $definitions.Count;$role++) {
    $definition=$definitions[$role]
    $source=Join-Path $env:LOCALAPPDATA ('Temp/codex-clipboard-'+$definition.file+'.png')
    $sourceName=if($definition.sourceName){$definition.sourceName}else{$definition.id}
    $savedSource=Join-Path $sourceRoot ($sourceName+'.png')
    if(!(Test-Path $savedSource)) { Copy-Item -LiteralPath $source -Destination $savedSource }
    $image=[System.Drawing.Bitmap]::FromFile($savedSource)
    $locked=$image.LockBits([System.Drawing.Rectangle]::new(0,0,$image.Width,$image.Height),[System.Drawing.Imaging.ImageLockMode]::ReadOnly,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride=$locked.Stride
    $pixels=[byte[]]::new($stride*$image.Height)
    [System.Runtime.InteropServices.Marshal]::Copy($locked.Scan0,$pixels,0,$pixels.Length)
    $image.UnlockBits($locked)
    for($skin=0;$skin -lt 3;$skin++) {
        $folder=Join-Path $artRoot ($definition.id+'/Skin'+($skin+1))
        New-Item -ItemType Directory -Force $folder | Out-Null
        $references=@{}
        $ppu=0
        for($pose=0;$pose -lt 7;$pose++) {
            $x0=[int]$definition.cols[$pose][0]; $x1=[int]$definition.cols[$pose][1]
            $y0=[int]$definition.rows[$skin][0]; $y1=[int]$definition.rows[$skin][1]
            # Alpha trimming is confined to hand-inspected per-sheet regions; never fixed-grid slice.
            $bounds=[CharacterPixelBounds]::Find($pixels,$stride,$x0,$y0,$x1,$y1)
            $minX=$bounds[0]; $minY=$bounds[1]; $maxX=$bounds[2]; $maxY=$bounds[3]
            if($minX -gt $maxX) { throw "Empty frame $($definition.id) $skin $pose" }
            $width=$maxX-$minX+1; $height=$maxY-$minY+1
            if($pose -eq 0) { $ppu=$height/1.7 }
            $footMin=$bounds[4]; $footMax=$bounds[5]
            $pivotX=if($footMin -le $footMax) { (($footMin+$footMax)*.5-$minX)/$width } else { .5 }
            $path=Join-Path $folder ($names[$pose]+'.png')
            $crop=$image.Clone([System.Drawing.Rectangle]::new($minX,$minY,$width,$height),[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $crop.Save($path); $crop.Dispose()
            $guid=if(Test-Path ($path+'.meta')) { [regex]::Match((Get-Content ($path+'.meta') -Raw),'guid: ([a-f0-9]+)').Groups[1].Value } else { [guid]::NewGuid().ToString('N') }
            $meta=$metaTemplate -replace '(?m)^guid: .+$',('guid: '+$guid)
            $meta=$meta -replace 'spritePivot: \{[^}]+\}',('spritePivot: {x: '+$pivotX.ToString('0.000000',[cultureinfo]::InvariantCulture)+', y: 0.015}')
            $meta=$meta -replace 'spritePixelsToUnits: [^\r\n]+',('spritePixelsToUnits: '+$ppu.ToString('0.000000',[cultureinfo]::InvariantCulture))
            [IO.File]::WriteAllText($path+'.meta',$meta)
            $references[$names[$pose]]=$guid
            $manifest.Add([pscustomobject]@{role=$role;roleName=$definition.name;skin=$skin;pose=$names[$pose];source=$savedSource;rect=@($minX,$minY,$width,$height);pivot=@($pivotX,.015);ppu=$ppu;requiresCleanup=([bool]$definition.cleanup);path=$path})
        }
        $blocked=if($definition.cleanup){1}else{0}
        $looks.Add("  - characterIndex: $role`n    displayName: $($definition.name)`n    skinIndex: $skin`n    requiresCleanup: $blocked")
        foreach($name in $names) { $field=$name.Substring(0,1).ToLower()+$name.Substring(1); $looks.Add("    ${field}: {fileID: 21300000, guid: $($references[$name]), type: 3}") }
    }
    $image.Dispose()
}
$scriptMeta=Join-Path $projectRoot 'Assets/Game/Scripts/CharacterCatalog.cs.meta'
$scriptGuid=if(Test-Path $scriptMeta){[regex]::Match((Get-Content $scriptMeta -Raw),'guid: ([a-f0-9]+)').Groups[1].Value}else{[guid]::NewGuid().ToString('N')}
if(!(Test-Path $scriptMeta)) { [IO.File]::WriteAllText($scriptMeta,"fileFormatVersion: 2`nguid: $scriptGuid`n") }
$header=@"
%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!114 &11400000
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: 0}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {fileID: 11500000, guid: $scriptGuid, type: 3}
  m_Name: CharacterCatalog
  m_EditorClassIdentifier:
  looks:
"@
[IO.File]::WriteAllText((Join-Path $resourcesRoot 'CharacterCatalog.asset'),$header+"`n"+($looks -join "`n")+"`n")
$manifest | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $artRoot 'CropManifest.json') -Encoding UTF8
Write-Output "Prepared $($manifest.Count) frames, 33 appearances / 11 roles. Unity was not started."
