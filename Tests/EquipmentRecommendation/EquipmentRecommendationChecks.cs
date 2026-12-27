using System;
using System.Collections.Generic;
using System.Linq;
using MixMaster.Core;
using Rules = MixMaster.Core.EquipmentRecommendationRules;

internal static class EquipmentRecommendationChecks
{
    private static int checks;
    private static void Assert(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: " + name);
        checks++;
    }
    private static Rules.Profile Profile(bool ranged = false, bool raid = false) => new Rules.Profile
    {
        hp=1000, mp=500, attack=100, magic=100, defense=100, magicDefense=100,
        ranged=ranged, raid=raid, criticalRate=.05d, criticalMultiplier=1.5d
    };
    private static Rules.Item Item(string id, double attack = 0, double magic = 0,
        bool keep = false, double hp = 0) => new Rules.Item
    {
        id=id, keepIfEquipped=keep, values=new Rules.Values { attack=attack, magic=magic, hp=hp }
    };
    private static Rules.Target Target(string name, bool ranged = false, params string[] slots)
    {
        var t = new Rules.Target { owner=name, profile=Profile(ranged) };
        for (int i=0;i<slots.Length;i++) t.slots[i]=slots[i];
        return t;
    }
    private static Dictionary<string,Rules.Item> Items(params Rules.Item[] items) =>
        items.ToDictionary(i=>i.id);
    private static Dictionary<string,int> Occupied(params string[] ids)
    {
        var map=new Dictionary<string,int>();
        foreach(var id in ids) Rules.AddOccupied(map,id);
        return map;
    }
    private static void Plan(Rules.Target[] targets, Dictionary<string,Rules.Item> items,
        Dictionary<string,int> occupied, Dictionary<string,string> reserved = null)
    {
        Rules.Plan(targets,items,occupied,reserved??new Dictionary<string,string>());
    }

    public static int Main()
    {
        var physical = new Rules.Values { attack=.30d, melee=.10d };
        var magic = new Rules.Values { magic=.30d, shot=.10d };
        Assert(Rules.Score(Profile(),physical) > Rules.Score(Profile(),magic),"melee primary");
        Assert(Rules.Score(Profile(true),magic) > Rules.Score(Profile(true),physical),"ranged primary");
        var p = Profile(); p.criticalRate=1d;
        Assert(Math.Abs(Rules.Score(p,new Rules.Values{criticalRate=.2d})-Rules.Score(p,default))<1e-8,"crit cap");
        p=Profile();p.baseResistances.fire=.8d;
        Assert(Math.Abs(Rules.Score(p,new Rules.Values{fire=.6d})-Rules.Score(p,default))<1e-8,"resistance cap");
        p=Profile();p.criticalRatePassive=1d;
        Assert(Math.Abs(Rules.Score(p,new Rules.Values{criticalRate=.6d})-Rules.Score(p,default))<1e-8,"passive cap");
        Assert(Rules.Score(Profile(false,true),new Rules.Values{boss=.3d}) >
            Rules.Score(Profile(),new Rules.Values{boss=.3d}),"raid weighting");
        Assert(Rules.Score(Profile(),new Rules.Values{material=1}) > Rules.Score(Profile(),default),"material utility");
        Assert(Math.Abs(Rules.Score(Profile(false,true),new Rules.Values{material=1}) -
            Rules.Score(Profile(false,true),default))<1e-8,"raid ignores field material");

        var target=Target("me",false,"great","locked","favorite");
        var items=Items(Item("great",.5),Item("locked",.02,keep:true),Item("favorite",.03,keep:true),Item("weak",.1));
        Plan(new[]{target},items,Occupied("great","locked","favorite"));
        Assert(target.slots.SequenceEqual(new[]{"great","locked","favorite"}),"no downgrade and keep protected");
        items["better"]=Item("better",1);
        Plan(new[]{target},items,Occupied("great","locked","favorite"));
        Assert(target.slots.SequenceEqual(new[]{"better","locked","favorite"}),"upgrade only unprotected");

        target=Target("me");
        items=Items(Item("other",2),Item("free",.5,keep:true),Item("free2",.4),Item("free3",.3),Item("free4",.2));
        Plan(new[]{target},items,Occupied("other"));
        Assert(target.slots.Contains("free"),"free locked/favorite usable");
        Assert(!target.slots.Contains("other"),"someone else's equipment untouched");
        Assert(target.slots.Distinct().Count()==3 && target.slots.All(id=>!string.IsNullOrEmpty(id)),"distinct 3 slots");

        var reserved=new Dictionary<string,string>(); Rules.Reserve(reserved,"other","different");
        Rules.Reserve(reserved,"free2","me"); Rules.Reserve(reserved,"free3","me");
        Rules.Reserve(reserved,"free3","another");
        target=Target("me");
        Plan(new[]{target},items,Occupied(),reserved);
        Assert(!target.slots.Contains("other")&&!target.slots.Contains("free3"),"saved preset owner constraints");
        Assert(target.slots.Contains("free2"),"own preset equipment can be equipped");

        var a=Target("A",false,"weaker", "lock1", "lock2");
        var b=Target("B");
        items=Items(Item("weaker",.4),Item("lock1",.1,keep:true),Item("lock2",.1,keep:true),Item("stronger",.8));
        Plan(new[]{a,b},items,Occupied("weaker","lock1","lock2"));
        Assert(a.slots[0]=="stronger"&&b.slots.Contains("weaker"),"released item shared in next owner turn");
        a=Target("A",false,"weaker","lock1","lock2"); b=Target("B");
        Plan(new[]{a,b},items,Occupied("weaker","weaker","lock1","lock2"));
        Assert(!b.slots.Contains("weaker"),"legacy duplicate still reserved by another owner");

        var first=Target("first"); var second=Target("second");
        items=Items(Item("b",.6),Item("a",.6),Item("c",.3),Item("d",.2),Item("e",.1),Item("f",.05));
        Plan(new[]{first,second},items,Occupied());
        Assert(first.slots[0]=="a"&&second.slots[0]=="b","deterministic tie and round robin");
        Assert(first.slots.Concat(second.slots).Distinct().Count()==6,"fair allocation without duplicates");

        target=Target("unknown",false,"missing","locked","favorite");
        Plan(new[]{target},Items(Item("locked",keep:true),Item("favorite",keep:true),Item("good",1)),Occupied("missing","locked","favorite"));
        Assert(target.slots[0]=="missing","invalid occupied slot preserved");

        var farm=Enumerable.Range(0,20).Select(i=>Target("F"+i,i%2==0)).ToArray();
        items=Enumerable.Range(0,2500).Select(i=>Item("item"+i,(i%30+1)/100d,(i%25+1)/100d)).ToDictionary(i=>i.id);
        var occupied=Occupied("item29","item59","item89");
        Plan(farm,items,occupied);
        var all=farm.SelectMany(t=>t.slots).ToArray();
        Assert(all.Length==60&&all.All(i=>!string.IsNullOrEmpty(i)),"20-monster farm all filled");
        Assert(all.Distinct().Count()==60,"20-monster farm no duplicate items");
        Assert(!all.Contains("item29")&&!all.Contains("item59")&&!all.Contains("item89"),"farm doesn't take other owners' gear");
        Console.WriteLine("EquipmentRecommendationChecks: "+checks+" checks passed.");
        return 0;
    }
}
