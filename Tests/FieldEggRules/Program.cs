using System;
using System.Linq;
using System.Collections.Generic;
using MixMaster.World;
using MixMaster.Core;

// Host-side stand-in only: compile the actual candidate rules without Unity.
// Runtime uses MonsterSO's same public fields and catalog.
namespace MixMaster.Core
{
    public sealed class MonsterSO
    {
        public string monsterId;
        public int appearanceStage;
    }
}

internal static class Program
{
    private static int checks;
    private static void Check(bool value, string description)
    {
        if (!value) throw new Exception(description);
        checks++;
    }

    private static MonsterSO M(string id, int stage) => new MonsterSO {monsterId=id,appearanceStage=stage};
    private sealed class FixedRandom : Random
    {
        private readonly int roll;
        private readonly int index;
        internal FixedRandom(int roll, int index = 0) { this.roll=roll; this.index=index; }
        public override int Next(int maxValue) => maxValue == 100 ? roll : index % maxValue;
    }

    private static void Main()
    {
        long now = new DateTime(2026,12,29,13,0,0,DateTimeKind.Utc).Ticks;
        long next = FieldEggRules.ReadyAfterClaim(now);
        Check(next-now == TimeSpan.FromMinutes(30).Ticks, "exact 30 minutes");
        Check(FieldEggRules.NormalizeSavedDeadline(next,now+1)==next, "reload keeps cooldown");
        Check(FieldEggRules.NormalizeSavedDeadline(0,now)==0, "old saves immediately eligible");
        Check(FieldEggRules.NormalizeSavedDeadline(-1,now)==0, "negative corruption");
        Check(FieldEggRules.NormalizeSavedDeadline(long.MaxValue,now)==next, "corrupt future bounded");
        Check(FieldEggRules.ReadyAfterClaim(DateTime.MaxValue.Ticks)==DateTime.MaxValue.Ticks,"no overflow");

        foreach (int stage in Enumerable.Range(1,61))
        {
            Check(FieldEggRules.TryGetStage($"MAP_{stage:000}",out var parsed)&&parsed==stage,"map parse");
            for (int monsterStage=0;monsterStage<=70;monsterStage++)
                foreach ((string id,int kind) in new[] {
                    ("MON_001",1),("MON_366",1),("MON_10000",2),("MON_10199",2),
                    ("MON_20000",0),("MON_30000",0),("MON_000",0),("invalid",0) })
                {
                    int expected = monsterStage>0&&Math.Abs(monsterStage-stage)<=2?kind:0;
                    Check(FieldEggRules.CandidateKind(id,monsterStage,stage)==expected,"stage/ID exact band");
                }
        }
        foreach (string id in new[] {"村","MAP_000","MAP_-1","MAP_","MAP_01x",null})
            Check(!FieldEggRules.TryGetStage(id,out _),"not a field stage");

        MonsterSO n=M("MON_001",10), n2=M("MON_002",12),
            sp=M("MON_10000",8), super=M("MON_20000",10), raid=M("MON_30000",11);
        var catalog=new[]{n,n,n2,sp,super,raid,M("MON_003",13),null};
        for(int roll=0;roll<100;roll++)
            for(int index=0;index<20;index++)
                Check(FieldEggRules.PickMonster(catalog,10,new FixedRandom(roll,index)) ==
                    (roll<5?sp:index%2==0?n:n2),"5% special, unique normal candidates");
        Check(FieldEggRules.PickMonster(new[]{n,super,raid},10,new FixedRandom(0))==n,"no specials fallback");
        Check(FieldEggRules.PickMonster(new[]{sp},10,new FixedRandom(99))==sp,"only special fallback");
        Check(FieldEggRules.PickMonster(new[]{super,raid},10,new Random(1))==null,"no eligible candidates");
        Check(FieldEggRules.CandidateKind("MON_10199",63,61)==2,"final stage may award strength-stage 63");
        Console.WriteLine($"Field egg rules: {checks} checks passed.");
    }
}
