using System;
using MixMaster.Core;

public static class Program
{
    private static int assertions;
    static void Check(bool condition, string label)
    {
        assertions++;
        if (!condition) throw new Exception(label);
    }

    private static MonsterIndividualValues Create(int[] v) => new MonsterIndividualValues
    {
        hp = v[0], mp = v[1], attack = v[2], magic = v[3],
        defense = v[4], magicDefense = v[5], criticalRate = v[6],
        criticalMultiplier = v[7], moveSpeed = v[8], attackSpeed = v[9], attackRange = v[10]
    };

    public static int Run()
    {
        assertions = 0;
        Check(MonsterAutoSellRules.ClampTotalThreshold(int.MinValue) == 0, "low clamp");
        Check(MonsterAutoSellRules.ClampTotalThreshold(int.MaxValue) == 1100, "high clamp");
        Check(MonsterAutoSellRules.Total(null) == 0, "unknown total");
        var perfect = Create(new[] {100,100,100,100,100,100,100,100,100,100,100});
        var almost = Create(new[] {99,99,99,99,99,99,99,99,99,99,99});
        var onePerfect = Create(new[] {100,0,0,0,0,0,0,0,0,0,0});
        Check(MonsterAutoSellRules.Total(perfect) == 1100, "perfect");
        Check(MonsterAutoSellRules.Total(almost) == 1089, "eleven 99s");
        Check(!MonsterAutoSellRules.ShouldSell(false,true,false,true,onePerfect,90,1,false,900), "old rule retained");
        Check(MonsterAutoSellRules.ShouldSell(false,true,false,true,onePerfect,90,1,true,900), "extra rule alone sells");
        Check(!MonsterAutoSellRules.ShouldSell(false,true,false,true,onePerfect,90,1,true,99), "above total cutoff");
        Check(MonsterAutoSellRules.ShouldSell(false,true,false,true,onePerfect,90,1,true,100), "inclusive cutoff");
        Check(MonsterAutoSellRules.ShouldSell(false,true,false,true,onePerfect,90,2,true,99), "old rule alone sells");
        Check(!MonsterAutoSellRules.ShouldSell(false,true,false,true,perfect,100,11,true,1099), "perfect protected by cutoff");
        Check(MonsterAutoSellRules.ShouldSell(false,true,false,true,perfect,100,11,true,1100), "max cutoff sells all eligible");
        Check(!MonsterAutoSellRules.ShouldSell(false,false,true,false,perfect,100,11,true,1100), "ordinary off");
        Check(MonsterAutoSellRules.ShouldSell(true,false,false,true,perfect,100,11,false,0), "priority independent");
        Check(MonsterAutoSellRules.ShouldSell(false,true,true,false,perfect,100,11,false,0), "untitled independent");
        Check(!MonsterAutoSellRules.ShouldSell(false,true,true,true,null,100,11,true,1100), "unknown IV preserved");
        Check(MonsterAutoSellRules.ShouldSell(true,false,false,true,null,100,11,true,1100), "priority before unknown");
        Check(MonsterAutoSellRules.ShouldSell(false,true,true,false,null,100,11,true,1100), "untitled before unknown");

        var random = new Random(139);
        for (int sample=0; sample<128; sample++)
        {
            var values = new int[11]; int total=0;
            for (int i=0;i<values.Length;i++) { values[i]=random.Next(101); total+=values[i]; }
            var record=Create(values);
            Check(MonsterAutoSellRules.Total(record)==total, "each IV included once");
            foreach (int threshold in new[] {0,1,50,90,99,100})
            for (int required=1;required<=11;required++)
            {
                int count=0; foreach (int iv in values) if (iv>=threshold) count++;
                for (int bits=0;bits<32;bits++)
                {
                    bool priority=(bits&1)!=0, global=(bits&2)!=0, noTitle=(bits&4)!=0,
                         title=(bits&8)!=0, extra=(bits&16)!=0;
                    foreach (int sumLimit in new[] {0, Math.Max(0,total-1),total,Math.Min(1100,total+1),1100})
                    {
                        bool expected = priority || global && (noTitle&&!title || count<required || extra&&total<=sumLimit);
                        Check(MonsterAutoSellRules.ShouldSell(priority,global,noTitle,title,record,
                            threshold,required,extra,sumLimit)==expected, "combined-rule matrix");
                    }
                }
            }
        }
        return assertions;
    }

    public static void Main() => Console.WriteLine(Run() + " policy assertions passed");
}

// Minimal Unity attribute/math stubs for the actual linked StatModifierTypes.
// No gameplay or sale policy doubles.
namespace UnityEngine
{
    public sealed class RangeAttribute : Attribute { public RangeAttribute(float a,float b) {} }
    public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string text) {} }
    public sealed class TooltipAttribute : Attribute { public TooltipAttribute(string text) {} }
    public static class Mathf { public static int Clamp(int n,int min,int max) => Math.Min(max,Math.Max(min,n)); }
}
namespace MixMaster.Core
{
    public sealed class ElementResistanceSet { public float fire,water,wind,lightning,light,dark; }
}
