// Run: node Tests/DungeonRewardPerformance/verify.js
// Model tests for paging boundaries and reward equivalence (not Unity profiling).
const assert = (condition, message) => { if (!condition) throw new Error(message); };
let checks = 0;
const check = (condition, message) => { assert(condition, message); checks++; };
const pageSize = 20;
for (const n of [...Array.from({length:1001},(_,i)=>i), 2500, 10000, 100000]) {
  for (const danger of [false,true]) {
    const offset = Number(danger), total = n + offset;
    const pages = Math.max(1, total === 0 ? 1 : Math.floor((total-1)/pageSize)+1);
    let next = 0, materialRows = 0;
    for (let page=0; page<pages; page++) {
      const start=page*pageSize, end=start+Math.min(pageSize,total-start);
      let rows=0;
      if (danger && start===0) { materialRows++; rows++; }
      for (let i=Math.max(0,start-offset);i<end-offset;i++) {
        check(i===next++, "reward missing, reordered, or duplicated"); rows++;
      }
      check(rows<=20 && rows>=0,"row pool must be bounded");
    }
    check(next===n && materialRows===offset,"complete coverage");
  }
}
const cap=(1n<<63n)-1n;
const sat=(a,b)=>a+b>cap?cap:a+b;
for (let n of [0,1,20,21,250,2500,10000]) {
  for (let auto of [false,true]) for (let explicit of [false,true])
  for (let available of [false,true]) for (let initial of [0n,cap-100n]) {
    const old=[], updated=[], acquired=new Set();
    let oldGold=initial, newGold=initial, sold=0;
    for(let i=0;i<n;i++){
      const item={id:i,type:i%3,level:1+i%100,options:i%4,price:BigInt(2+i%100)};
      const targeted=(explicit&&item.type===1)||(auto&&(item.level<50||item.options<2));
      old.push(item);
      acquired.add(item.type);
      if(targeted&&available){ old.pop(); oldGold=sat(oldGold,item.price); }
      if(targeted&&available){ newGold=sat(newGold,item.price); sold++; }
      else updated.push(item);
    }
    check(oldGold===newGold,"sale gold differs");
    check(old.length===updated.length && old.every((x,i)=>x===updated[i]),"kept copy differs");
    check(sold+updated.length===n,"every award accounted for");
    check(acquired.size===Math.min(n,3),"acquisition flags lost");
  }
}
console.log("PASS: "+checks.toLocaleString()+" model assertions");
