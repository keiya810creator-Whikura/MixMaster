param([string]$RoslynDirectory = "")
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if (!$RoslynDirectory) {
    $sdk = Get-ChildItem (Join-Path $env:ProgramFiles 'dotnet/sdk') -Directory |
        Where-Object { Test-Path (Join-Path $_.FullName 'Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll') } |
        Sort-Object Name -Descending | Select-Object -First 1
    if (!$sdk) { throw 'Roslyn/bincore not found. Pass -RoslynDirectory.' }
    $RoslynDirectory = Join-Path $sdk.FullName 'Roslyn/bincore'
}
[void][Reflection.Assembly]::LoadFrom((Join-Path $RoslynDirectory 'Microsoft.CodeAnalysis.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $RoslynDirectory 'Microsoft.CodeAnalysis.CSharp.dll'))
$rule = [IO.File]::ReadAllText((Join-Path $root 'Assets/Scripts/Core/Data/SkillUpgradeBatchRules.cs'))
$manager = [IO.File]::ReadAllText((Join-Path $root 'Assets/Scripts/Core/Managers/SkillProgressionManager.cs'))
$start = $manager.IndexOf('        internal void NormalizeSavedEnhancementCaps(')
$end = $manager.IndexOf('        public bool Learned(', $start)
if ($start -lt 0 -or $end -le $start) { throw 'Migration method not found' }
$harness = @'
using System;
using System.Collections.Generic;
namespace MixMaster.Core {
public enum SkillCategory {Active, Passive}
public sealed class SkillSO{public SkillCategory category; public int skillPointCost;}
public sealed class SkillCatalogSO{public readonly Dictionary<string,SkillSO> dict=new Dictionary<string,SkillSO>(); public SkillSO Get(string k)=>dict.TryGetValue(k,out var s)?s:null;public static SkillCatalogSO Load()=>null;}
public static class SkillEnhancementRules{public static int MaximumRank(SkillSO s)=>SkillUpgradeBatchRules.MaximumRank(s!=null&&s.category==SkillCategory.Passive);}
public sealed class OwnedMonsterRecord{public string uniqueId;public int skillPoints,spentSkillPoints;public int level=99;public List<string> learnedSkillIds=new List<string>();}
public sealed class SkillEnhancement{public string ownerId,skillId;public int rank;}
public sealed class SkillSaveData{public List<SkillEnhancement> enhancements=new List<SkillEnhancement>();public List<string> playerLearned=new List<string>();}
public sealed class GameSaveData{public SkillSaveData skills=new SkillSaveData();public List<OwnedMonsterRecord> monsters=new List<OwnedMonsterRecord>();public int playerSkillPoints,playerSpentSkillPoints;}
public sealed class HarnessManager{
public SkillCatalogSO Catalog; private bool saveMigratedSkills;public bool Migrated=>saveMigratedSkills;
/* PRODUCTION_MIGRATION */
}
public static class CapMigrationTests {
private static int n;
private static void Check(bool ok,string message){if(!ok)throw new Exception(message);n++;}
private static SkillEnhancement Rank(string owner,string skill,int rank)=>new SkillEnhancement{ownerId=owner,skillId=skill,rank=rank};
public static int Run(){
var c=new SkillCatalogSO();c.dict["active"]=new SkillSO{category=SkillCategory.Active,skillPointCost=2};c.dict["passive"]=new SkillSO{category=SkillCategory.Passive,skillPointCost=2};
var m=new HarnessManager{Catalog=c};
var s=new GameSaveData{playerSkillPoints=10,playerSpentSkillPoints=31625};s.skills.playerLearned.Add("active");
var a=new OwnedMonsterRecord{uniqueId="a",skillPoints=20,spentSkillPoints=11475};a.learnedSkillIds.Add("passive");s.monsters.Add(a);
var b=new OwnedMonsterRecord{uniqueId="b",skillPoints=10,spentSkillPoints=0};b.learnedSkillIds.Add("passive");s.monsters.Add(b);
var x=new OwnedMonsterRecord{uniqueId="x",skillPoints=int.MaxValue-5,spentSkillPoints=5000};x.learnedSkillIds.Add("passive");s.monsters.Add(x);
var ya=Rank("player","active",250);var yb=Rank("a","passive",150);var duplicate=Rank("a","passive",300);var z=Rank("b","passive",150);var z2=Rank("x","passive",int.MaxValue);var orphan=Rank("orphan","active",500);
s.skills.enhancements.AddRange(new[]{ya,yb,duplicate,z,z2,orphan,Rank("a","active",500)});
m.NormalizeSavedEnhancementCaps(s);
Check(m.Migrated,"save scheduling flag");
Check(ya.rank==200&&s.playerSkillPoints==11335&&s.playerSpentSkillPoints==20300,"player refund");
Check(yb.rank==100&&a.skillPoints==6345&&a.spentSkillPoints==5150&&a.level==99,"passive refund and level");
Check(z.rank==100&&b.skillPoints==10&&b.spentSkillPoints==0,"already transferred SP not minted");
Check(z2.rank==100&&x.skillPoints==int.MaxValue&&x.spentSkillPoints==4995,"capacity safe");
Check(duplicate.rank==300&&orphan.rank==500,"duplicate and orphan ignored for refund");
m.NormalizeSavedEnhancementCaps(s);
Check(s.playerSkillPoints==11335&&a.skillPoints==6345&&b.skillPoints==10&&x.spentSkillPoints==4995,"idempotent");
var empty=new GameSaveData();m.NormalizeSavedEnhancementCaps(empty);Check(empty.playerSkillPoints==0,"empty save unchanged");
return n;
}
}
}
'@
$harness = $harness.Replace('/* PRODUCTION_MIGRATION */', $manager.Substring($start, $end - $start))
$trees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($rule))
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($harness))
$refs = [System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in ([string][AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES')).Split([IO.Path]::PathSeparator)) {
    if (Test-Path -LiteralPath $path) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('SkillCapMigrationChecks', $trees, $refs, $options)
$stream = [IO.MemoryStream]::new()
$result = $comp.Emit($stream)
if (!$result.Success) { throw ($result.Diagnostics -join "`n") }
[void][Reflection.Assembly]::Load($stream.ToArray())
$testCount = [MixMaster.Core.CapMigrationTests]::Run()
Write-Output "Passed $testCount migration checks."
if ($testCount -ne 8) { throw 'Incomplete migration test execution' }
