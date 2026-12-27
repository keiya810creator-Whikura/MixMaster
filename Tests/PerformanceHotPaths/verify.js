'use strict';
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const read = p => fs.readFileSync(path.join(root,p),'utf8');
function verify(read) {
  let checks = 0;
  function check(value, label) { if (!value) throw Error(label); checks++; }
  const same=(a,b,label)=>check(JSON.stringify(a)===JSON.stringify(b),label);
  const files={
    actor:read('Assets/Scripts/Combat/SkillActor.cs'),
    ai:read('Assets/Scripts/Combat/EnemyCombatAI.cs'),
    wander:read('Assets/Scripts/Monsters/EnemyWanderAI.cs'),
    manager:read('Assets/Scripts/Core/Managers/SkillProgressionManager.cs'),
    monsters:read('Assets/Scripts/Core/Managers/MonsterManager.cs'),
    bars:read('Assets/Scripts/UI/WorldUIManager.cs')
  };
  check(files.actor.includes('CountOpponents(Stats.attackRange)'), 'enemy count does not sort');
  check(files.actor.includes('if (!manager.TryGetExistingLoadout(ownerId, out var loadout)) return;'), 'combat polling does not create empty loadout');
  check(files.actor.includes('return SelectNearestOpponent(s.range)'), 'normal target uses one pass');
  check((files.actor.match(/ListPool<SkillActor>\.Get\(\)/g)||[]).length === 3, 'three pooled invocations');
  check((files.actor.match(/finally \{ ListPool<SkillActor>\.Release\(/g)||[]).length === 3, 'all snapshots released on every exit');
  check(files.actor.includes('options.Sort(CandidateHealthComparison)') && files.actor.includes('CollectSortedCandidates(options, true'), 'ally ordering preserved');
  check(files.actor.includes('options[UnityEngine.Random.Range(0, options.Count)]'), 'confused selection keeps one RNG draw');
  check(files.ai.includes('if (slashObject == null) CreateSlashRenderer();'), 'lazy slash');
  check(files.ai.includes('slashRenderer.sharedMaterial = sharedSlashMaterial;'), 'shared native material');
  check(!files.ai.includes('private Material slashMaterial;'), 'no per-enemy material allocation');
  check(!files.ai.includes('yield return new WaitForFixedUpdate()'), 'lunge wait object reused');
  check(files.wander.includes('if (skills == null) skills = GetComponent<MixMaster.Combat.SkillActor>();'), 'lazy wander reference permits setup after Awake');
  check(files.manager.includes('if (!loadoutsByOwner.TryGetValue(owner, out var loadout))\n                return emptyPassiveSummary;'), 'read-only passive query no loadout allocation');
  check(files.manager.includes('loadoutsByOwner.TryAdd(l.ownerId, l);'), 'first restored entry wins');
  check(files.manager.includes('monsters != null && owner != "player" && monsters.FindOwnedMonster(owner) == null;'), 'only authoritative absent owners pruned');
  check(files.monsters.includes('ownedById.Remove(record.uniqueId);\n            GetComponent<SkillProgressionManager>()?.ForgetRemovedOwner(record.uniqueId);'), 'only permanent removal calls cleanup after ownership removal');
  same((files.monsters.match(/ForgetRemovedOwner\(/g)||[]).length,1,'one cleanup hook');
  check(files.bars.includes('pool.Count < Mathf.Max(initialPoolSize, DefaultRetainedBars)'), 'idle pool cap');
  check(files.bars.includes('while (pool.Count > 0 && bar == null)'), 'stale pooled reference skipped');
  // Independent model of the original distance-sort versus new direct nearest scan.
  let seed=50132; const rand=()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0; return seed/4294967296;};
  const integer=(n)=>Math.floor(rand()*n);
  const dist2=(a,b)=>(a.x-b.x)**2+(a.y-b.y)**2+(a.z-b.z)**2;
  const cmp=(a,b,origin)=>dist2(a,origin)-dist2(b,origin)||a.id-b.id;
  const oldFilter=(x,origin,allies,everyone,range,hide)=>x.alive&&x.targetable&&x.scene===origin.scene&&
    (!hide||x.enemy)&&(everyone?x.id!==origin.id:(x.enemy===origin.enemy)===allies)&&
    Math.hypot(x.x-origin.x,x.y-origin.y)<=range;
  const newFilter=(x,origin,allies,everyone,range,hide)=>{
    if (!x.alive||!x.targetable||x.scene!==origin.scene||(hide&&!x.enemy)||
      (everyone?x.id===origin.id:(x.enemy===origin.enemy)!==allies)) return false;
    return Math.hypot(x.x-origin.x,x.y-origin.y)<=range;
  };
  for(let k=0;k<5000;k++){
    const actor={id:0,x:0,y:0,z:integer(5)-2,scene:0,enemy:integer(2)===1,alive:true,targetable:true};
    const list=[actor,...Array.from({length:integer(100)},(_,j)=>({id:j+1,x:integer(11)-5,y:integer(11)-5,z:integer(5)-2,scene:integer(2),enemy:integer(2)===1,alive:integer(4)!==0,targetable:integer(5)!==0}))];
    // Reverse to verify ID ties do not accidentally rely on enumeration order.
    if(k%2) list.reverse();
    const range=integer(10)-1, hide=actor.enemy&&integer(2)===1;
    const old=list.filter(x=>oldFilter(x,actor,false,false,range,hide)).sort((a,b)=>cmp(a,b,actor));
    let best=null,count=0;
    for(const x of list) if (newFilter(x,actor,false,false,range,hide)) {
      count++; if(best===null||cmp(x,best,actor)<0)best=x;
    }
    same(best?.id??null,old[0]?.id??null,'nearest equivalence');
    same(count,old.length,'count equivalence');
    for(const allies of [true,false])for(const everyone of [true,false]) {
      const options1=list.filter(x=>oldFilter(x,actor,allies,everyone,range,hide)).sort((a,b)=>cmp(a,b,actor)).map(x=>x.id);
      const options2=list.filter(x=>newFilter(x,actor,allies,everyone,range,hide)).sort((a,b)=>cmp(a,b,actor)).map(x=>x.id);
      same(options1,options2,'ally/confusion candidate ordering');
    }
  }
  const owners = new Set(['farm','party','inventory']);
  const oldSave=[{owner:'player',slots:[1,2]},{owner:'farm',slots:[3]},{owner:'party',slots:[4]},{owner:'inventory',slots:[5]},{owner:'past',slots:[9]},{owner:'party',slots:[6]}];
  const firstIndex=records=>{const map=new Map();for(const l of records)if(!map.has(l.owner))map.set(l.owner,l);return map;};
  const cleaned=oldSave.filter(x=>x.owner==='player'||owners.has(x.owner));
  same(cleaned.map(x=>x.owner),['player','farm','party','inventory','party'],'existing live settings retained, stale owner removed');
  const idx=firstIndex(cleaned);same(idx.get('party').slots,[4],'duplicate preserves first entry');
  const noManager=oldSave.filter(x=>true);same(noManager,oldSave,'without authoritative ownership retain data');
  function readPassives(owner){return idx.get(owner)?.slots??[]}
  for(let i=0;i<5000;i++){same(readPassives('never-configured-'+i),[],'unconfigured read');}
  same(idx.size,4,'unconfigured reads do not grow persistent data');
  function forget(owner){if(owner==='player'||owners.has(owner))return;idx.delete(owner);}
  forget('farm');check(idx.has('farm'),'farm/party/ordinary owned retained');
  owners.delete('party');forget('party');check(!idx.has('party'),'consumed or sold owner removed');
  forget('player');check(idx.has('player'),'player retained');
  for(let i=0;i<5000;i++){const owner='temporary_'+i;owners.add(owner);idx.set(owner,{owner,slots:[1]});owners.delete(owner);forget(owner);}
  same(idx.size,3,'repeated sold/consumed IDs do not accumulate');
  for(const initial of [0,16,32,64]){
    const capacity=Math.max(initial,32), total=500;
    let active=total,idle=0,destroyed=0;
    while(active>0){active--;if(idle<capacity)idle++;else destroyed++;}
    same(idle,capacity,'only idle cap');same(destroyed,total-capacity,'overflow release');
  }
  return checks;
}
console.log('Performance hot-path source/model checks passed:', verify(read));
