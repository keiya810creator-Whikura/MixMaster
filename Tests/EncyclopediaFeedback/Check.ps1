# Windows / PowerShell 7: compile the exact pure catalogue helpers in memory.
# No Unity project/build/save changes are made.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$source = Get-Content -LiteralPath (Join-Path $root 'Assets/Scripts/UI/EncyclopediaContent.cs') -Raw -Encoding UTF8
function Extract($begin, $end) {
    $start = $source.IndexOf($begin, [StringComparison]::Ordinal)
    $stop = $source.IndexOf($end, $start + 1, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $stop -le $start) { throw "Catalogue helper boundary changed: $begin" }
    return $source.Substring($start, $stop - $start)
}
$name = Extract '        public static string Name' '        public static List<MonsterSO> Monsters'
$helpers = Extract '        public static UnityEngine.Sprite TitlePortrait' '        public static string TitleSources(TitleSO title, MonsterCatalogSO catalog)'
$rows = @(Import-Csv -LiteralPath (Join-Path $root 'Assets/DataCSV/モンスター.csv') -Encoding UTF8)
$types = @($rows | ForEach-Object {
    if ($_.'攻撃方式' -eq 'Melee') {'0'} elseif ($_.'攻撃方式' -eq 'Ranged') {'1'} else {throw "Unknown type: $($_.ID)"}
})
if ($types.Count -eq 0) { throw 'No monster rows' }
$stub = @'
using System;
using System.Collections.Generic;
using System.Linq;
namespace UnityEngine { public class Sprite { public string ID; public Sprite(string id){ID=id;} } }
public enum MonsterAttackType { Melee, Ranged }
public class MonsterSO { public UnityEngine.Sprite sprite,icon; public string displayName,monsterId; public MonsterAttackType attackType; }
public class TitleSO { public UnityEngine.Sprite icon; }
public static class EncyclopediaFeedbackTests {
'@
$body = @'
static int n=0;
static void Assert(bool condition){n++;if(!condition)throw new Exception("assertion "+n);}
public static int Run() {
 var unknown=new UnityEngine.Sprite("unknown");var authored=new UnityEngine.Sprite("authored");
 var title=new TitleSO{icon=authored};
 var monsters=new List<MonsterSO>();
 int[] types = new int[]{__TYPE_DATA__};
 for(int i=0;i<types.Length;i++){
 var m=new MonsterSO{displayName="M"+i,monsterId=i.ToString(),icon=new UnityEngine.Sprite("I"+i),sprite=new UnityEngine.Sprite("S"+i),attackType=(MonsterAttackType)types[i]};
 monsters.Add(m);
 Assert(MatchesAttackType(m,0));Assert(MatchesAttackType(m,1)==(types[i]==0));Assert(MatchesAttackType(m,2)==(types[i]==1));Assert(!MatchesAttackType(m,3));
 Assert(AttackTypeLabel(m)==(types[i]==0?"近接攻撃":"遠隔攻撃"));
 Assert(TitlePortrait(title,new List<MonsterSO>{m},_=>false,unknown)==unknown);
 Assert(TitleSources(new List<MonsterSO>{m},_=>false)=="未公開のモンスター");
 Assert(TitlePortrait(title,new List<MonsterSO>{m},_=>true,unknown)==m.icon);
 Assert(TitleSources(new List<MonsterSO>{m},_=>true)==m.displayName);
 }
 for(int i=0;i+2<monsters.Count;i++){
 var list=monsters.GetRange(i,3);
 for(int mask=0;mask<8;mask++){
 Func<MonsterSO,bool> visible=m=>(mask&(1<<list.IndexOf(m)))!=0;
 var known=list.Where(visible).ToList(); var portrait=TitlePortrait(title,list,visible,unknown);
 Assert(portrait==(known.Count==0?unknown:known[0].icon));
 var labels=TitleSources(list,visible).Split('・');
 foreach(var m in list) Assert(labels.Contains(m.displayName)==visible(m));
 Assert(labels.Contains("未公開のモンスター")== (mask!=7));
 }
 }
 var noIcon = new MonsterSO{sprite=new UnityEngine.Sprite("fallback")};
 Assert(TitlePortrait(title,new[]{noIcon},_=>true,unknown)==noIcon.sprite);
 noIcon.sprite=null;Assert(TitlePortrait(title,new[]{noIcon},_=>true,unknown)==unknown);
 Assert(TitlePortrait(title,null,_=>true,unknown)==unknown);
 Assert(TitlePortrait(title,null)==authored);
 Assert(TitleSources((IReadOnlyList<MonsterSO>)null)=="未登録");
 Assert(!MatchesAttackType(null,0));Assert(AttackTypeLabel(null)=="不明");
 return n;
}
}
'@
$body = $body.Replace('__TYPE_DATA__', ($types -join ','))
Add-Type -TypeDefinition ($stub + [Environment]::NewLine + $name + $helpers + $body)
$checks = [EncyclopediaFeedbackTests]::Run()
Write-Output "Catalogue rules: $checks assertions across $($types.Count) CSV monsters."
