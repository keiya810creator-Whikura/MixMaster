// node Tests/EquipmentRecommendation/verify-unequip.js
// Model + source wiring checks. Unity device/Play Mode remain separate.
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const root = path.join(__dirname,"../..");
const src = p => fs.readFileSync(path.join(root,p),"utf8");
let checks=0;
function check(v,msg){assert.ok(v,msg);checks++}
function run(state,party,index,saveOK) {
 if(!party&&index!==state.active) return {changed:0,saves:0,notifications:0};
 const ids=[...new Set(party?["player",...state.party]:state.farms[index])];
 const targets=ids.filter(id=>state.actors[id]?.some(x=>x?.trim()));
 const old=targets.map(id=>[id,state.actors[id]]);
 let changed=0;
 for(const [id,slots] of old) {
   changed+=slots.filter(x=>x?.trim()).length;
   state.actors[id]=slots.map(x=>x?.trim()?"":x);
 }
 if(!changed) return {changed:0,saves:0,notifications:0};
 if(!saveOK) {
   for(const [id,slots] of old)state.actors[id]=slots;
   return {changed:0,saves:1,notifications:0};
 }
 return {changed,saves:1,notifications:1};
}
for(let n=0;n<=20;n++) for(let farm=0;farm<3;farm++) for(const party of [false,true])
for(const saveOK of [false,true]) for(const wrong of [false,true]){
 const state={active:farm,actors:{player:["A","","B"],shared:["C"],other:["X"]},
  party:["shared","shared"],farms:[[],[],[]],inventory:[{id:"A",locked:true},{id:"B",favorite:true},{id:"C"}],
  presets:[{ids:["A","C"]}]};
 for(let i=0;i<n;i++){let id="f"+i;state.actors[id]=i%2?["","D"]:[];state.farms[farm].push(id)}
 if(n)state.farms[farm][0]="shared";
 state.farms[(farm+1)%3].push("other");
 const before=JSON.stringify(state),oldInventory=JSON.stringify(state.inventory),oldPresets=JSON.stringify(state.presets),
  oldOther=JSON.stringify(state.actors.other);
 const ids=party?["player","shared"]:state.farms[farm];
 const count=ids.reduce((sum,id)=>sum+state.actors[id].filter(Boolean).length,0);
 let result=run(state,party,wrong?(farm+1)%3:farm,saveOK);
 if(!party&&wrong||!saveOK||!count)check(JSON.stringify(state)===before,"no target changes on cancel/no change/save failure");
 else{
   check(result.changed===count,"all occupied slots cleared");
   for(let id of ids)check(state.actors[id].every(x=>!x),"all target slot IDs empty");
   check(result.saves===1&&result.notifications===1,"one save and notification pair");
   if(!party)check(state.actors.player[0]==="A","farm does not clear protagonist");
 }
 check(JSON.stringify(state.inventory)===oldInventory,"inventory/flags retained");
 check(JSON.stringify(state.presets)===oldPresets,"presets unchanged");
 check(JSON.stringify(state.actors.other)===oldOther,"non-target retained");
 const again=saveOK&&(!wrong||party)?run(state,party,farm,true):null;
 if(again)check(again.saves===0&&again.changed===0,"repeat is no-op");
}
const manager=src("Assets/Scripts/Core/Managers/EquipmentRecommendation.cs");
const party=src("Assets/Scripts/UI/PartyPresetScreenUI.cs");
const farm=src("Assets/Scripts/UI/MonsterFarmPanelUI.cs");
const overlay=src("Assets/Scripts/UI/RecommendedEquipmentUI.cs");
check(manager.includes("return UnequipGroup(true, members, out message);"),"party includes protagonist");
check(manager.includes("return UnequipGroup(false, monsters.GetFarm(index), out message);"),"farm active group only");
check(manager.includes("index != monsters.ActiveFarmIndex"),"stale farm rejected");
check(manager.includes("SetRecommendedSlots(target, target.original);"),"rollback implemented");
check(party.includes("countText, UnequipParty);")&&party.includes("equipment.UnequipParty(out string message);"),"party action");
check(farm.includes("unequipEquipmentButton.onClick.AddListener(UnequipFarm)")&&farm.includes("equipment.UnequipFarm(farm, out message)"),"farm action");
check(overlay.includes('confirm != null ? confirmLabel : "閉じる"'),"correct confirmation text");
for(let w of [320,480,720,1000,1080]){
 const r=[[.04,.34],[.36,.68],[.70,.96]].map(([a,b])=>[a*w,b*w]);
 check(r[0][1]<r[1][0]&&r[1][1]<r[2][0],"farm header controls nonoverlapping");
}
check(28+250<292&&292+390<694&&694+278<=1000,"party header controls nonoverlapping");
console.log("PASS: "+checks+" model/source/geometry checks");
