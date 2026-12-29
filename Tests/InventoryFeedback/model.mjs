// Run from repo root: node Tests/InventoryFeedback/model.mjs
// Model tests for the rank, numeric boundary, option, snapshot and page-ID invariants.
// This is not a Unity Play Mode or device UI test.
let assertions = 0;
function check(condition, label) {
  assertions++;
  if (!condition) throw new Error(label);
}
function cutoff(count, percent) {
  return Math.min(count - 1, Math.max(0, Math.floor((count * percent + 99) / 100) - 1));
}
function matches(actual, target, atMost) {
  return atMost ? actual <= target : actual >= target;
}
function optionTotal(options, kind) {
  return (options || []).filter(x => x.kind === kind).reduce((total,x) => total + x.percent, 0);
}
function samePage(rows, filtered, page) {
  const visible = filtered.slice(page*30, (page+1)*30);
  return rows.length === visible.length && rows.every((id,i)=>id===visible[i]);
}
for (let n=1; n<=250; n++) {
  for(let p=1;p<=100;p++) {
    const c=cutoff(n,p);
    check(c>=0 && c<n, "rank in bounds");
    check((c+1)*100>=n*p, "ceil rank includes requested percentage");
    check(c*100<n*p, "ceil rank minimal");
  }
}
for (let value=-100;value<=200;value++) {
  for(let threshold=-100;threshold<=200;threshold+=5) {
    check(matches(value,threshold,true)===(value<=threshold), "at most");
    check(matches(value,threshold,false)===(value>=threshold), "at least");
  }
}
check(matches(100,100,true) && matches(100,100,false), "equality included");
check(matches(9007199254740993n,9007199254740992n,false), "wide long");
check(!matches(9007199254740993n,9007199254740992n,true), "wide long above cutoff");
for(let m=0;m<=200;m++) for(let d=0;d<=200;d++) {
  let options=[{kind:"monster",percent:m},{kind:"dungeon",percent:d}];
  check(optionTotal(options,"monster")===m,"monster sum");
  check(optionTotal(options,"dungeon")===d,"dungeon sum");
}
check(optionTotal(null,"monster")===0,"missing option zero");
check(optionTotal([{kind:"monster",percent:20},{kind:"monster",percent:30}],"monster")===50,"legacy duplicate options sum");
for(let n=1;n<=70;n++){
  let ids=Array.from({length:n},(_,i)=>"id"+i);
  for(let page=0;page<Math.ceil(n/30);page++){
    let rows=ids.slice(page*30,(page+1)*30);
    check(samePage(rows,ids,page),"filtered-out acquisition leaves IDs");
    check(!samePage(rows,["new",...ids],page),"new before anchor changes order");
  }
}
const preview=["a","b","c","d"];
const current=new Set(["a","c","d","new"]);
const protectedIds=new Set(["c"]);
const eligible=preview.filter(id=>current.has(id)&&!protectedIds.has(id));
check(eligible.join(",")==="a,d","snapshot/filters/protection");
check(!eligible.includes("new"),"no unconfirmed new item");
console.log(assertions+" inventory feedback model assertions passed");
