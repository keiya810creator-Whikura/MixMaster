// node Tests/BreedingInsurance/verify-sp-transfer.js
// Source/behavior model, not a Unity runtime test.
const assert=require("node:assert/strict");
const fs=require("node:fs");
const path=require("node:path");
const root=path.join(__dirname,"../..");
const src=p=>fs.readFileSync(path.join(root,p),"utf8");
let n=0;
const ck=(x,m)=>{assert.ok(x,m);n++};
const max=2147483647;
function total(...v){return Math.min(max,v.reduce((x,y)=>x+Math.max(0,y),0))}
function parent(a,b){return {skillPoints:a,spentSkillPoints:b,level:150,experience:123456,skills:["123","456"],ranks:[2,8],gear:["A","B"],title:"TITLE_001",iv:99}}
function breed(a,b,success,charm,insured,insuranceHit,ordinaryFailureProtection,bonus){
 const preserveOnEither=charm||(insured&&insuranceHit);
 const preserve=preserveOnEither||(!success&&ordinaryFailureProtection);
 const child=success?{skillPoints:Math.min(max,total(a.skillPoints,a.spentSkillPoints,b.skillPoints,b.spentSkillPoints)+bonus)}:null;
 if(success&&preserve)for(const p of [a,b]){p.skillPoints=0;p.spentSkillPoints=0}
 return {child,preserve};
}
for(const a of [0,1,100,1500000,max]) for(const b of [0,10,1000,max])
for(const c of [0,500,max]) for(const d of [0,1,max]) 
for(const success of [false,true]) for(const [charm,insured] of [[false,false],[true,false],[false,true]])
for(const hit of [false,true]) for(const protectFail of [false,true]){
 const first=parent(a,b), second=parent(c,d);
 const originalA=JSON.stringify(first),originalB=JSON.stringify(second);
 const r=breed(first,second,success,charm,insured,hit,protectFail,17);
 ck(r.preserve===(charm||(insured&&hit)||(!success&&protectFail)),"unchanged protection rules");
 if(success)ck(r.child.skillPoints===Math.min(max,total(a,b,c,d)+17),"child inherits both current and spent SP, capped");
 else ck(r.child===null,"failed roll has no child");
 if(success&&r.preserve){
   ck(first.skillPoints===0&&first.spentSkillPoints===0&&second.skillPoints===0&&second.spentSkillPoints===0,"both counters reset");
   ck(JSON.stringify({...first,skillPoints:a,spentSkillPoints:b})===originalA,"other parent A state unchanged");
   ck(JSON.stringify({...second,skillPoints:c,spentSkillPoints:d})===originalB,"other parent B state unchanged");
   const repeat=breed(first,second,true,true,false,false,false,17);
   ck(repeat.child.skillPoints===17,"no inherited duplicate; delivery bonus alone");
   first.skillPoints=3; second.spentSkillPoints=4;
   ck(breed(first,second,true,true,false,false,false,17).child.skillPoints===24,"only newly accrued SP transfers");
 }else{
   ck(JSON.stringify(first)===originalA&&JSON.stringify(second)===originalB,"no SP reset on failure or consumed-path");
 }
}
const m=src("Assets/Scripts/Core/Managers/MonsterManager.cs");
const method=m.slice(m.indexOf("public bool TryCompleteBreedingAttempt("),m.indexOf("public bool TryCompleteBreeding("));
const gate=method.indexOf("bool preserveParents = succeeded ? preserveParentsOnSuccess : preserveParentsOnFailure;");
const inherit=method.indexOf("int inheritedSkillPoints = ReincarnationRules.TotalSkillPoints(");
const reset=method.indexOf("parentA.skillPoints = 0;");
const grant=method.indexOf("child = ObtainMonster(");
ck(inherit>=0&&inherit<gate&&gate<reset&&reset<grant,"capture first, reset only before successful grant callbacks");
ck(/if \(succeeded\)\s*\{[\s\S]*?if \(preserveParents\)\s*\{\s*parentA\.skillPoints = 0;\s*parentA\.spentSkillPoints = 0;\s*parentB\.skillPoints = 0;\s*parentB\.spentSkillPoints = 0;/m.test(method),"reset gated on success and protection");
ck(!/parent[AB]\.(level|experience|learnedSkillIds|equippedItemUniqueIds)\s*=/m.test(method),"parent level/XP/skills/gear not overwritten");
const ui=src("Assets/Scripts/UI/BreedingPanelUI.cs");
ck(ui.includes("if (useCharm || useInsurance)")&&ui.includes("親のSP（使用済み含む）"),"pre-attempt notice");
const help=src("Assets/Scripts/UI/GameHelpContent.cs");
ck(help.includes("配合に失敗して保護された場合はSPも維持されます"),"failure documented");
console.log("PASS: "+n+" model/source checks");
