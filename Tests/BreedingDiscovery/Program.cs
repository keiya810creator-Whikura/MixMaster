using System;
using System.Collections.Generic;
using System.Linq;
using MixMaster.UI;

internal static class Program
{
    private sealed class Parent
    {
        internal string type;
        internal int id;
    }

    private static int assertions;
    private static void Check(bool condition)
    {
        if (!condition) throw new Exception($"Assertion {assertions + 1} failed.");
        assertions++;
    }

    private static List<Parent> Make(params string[] types) =>
        types.Select((type, index) => new Parent { type = type, id = index }).ToList();

    private static bool Related(Parent a, Parent b) =>
        a.type == "A" && (b.type == "B" || b.type == "C") ||
        b.type == "A" && (a.type == "B" || a.type == "C") ||
        a.type == "R:LINEAGE" && b.type == "R:LINEAGE";

    private static void Main()
    {
        var plan = new BreedingDiscoveryPriority<Parent>();
        var data = Make("A", "A", "X", "B", "A", "C", "R", "R:LINEAGE", "R:LINEAGE");
        var original = new List<Parent>(data);
        foreach (int _ in plan.Scan(data, x => x.type, Related)) { }
        Check(plan.Matches[data[0]] == plan.Matches[data[3]]);
        Check(plan.Matches[data[1]] == plan.Matches[data[3]]);
        Check(plan.Matches[data[5]] == BreedingDiscoveryPriority<Parent>.SharedPartner);
        Check(!plan.Matches.ContainsKey(data[2]) && !plan.Matches.ContainsKey(data[6]));
        Check(plan.Matches[data[7]] == plan.Matches[data[8]]);
        Check(plan.Matches[data[7]] != plan.Matches[data[0]]);
        plan.Promote(data);
        Check(data[0] == original[0] && data[1] == original[3]);
        Check(data[^2] == original[2] && data[^1] == original[6]);
        plan.Clear();
        Check(plan.Matches.Count == 0);
        plan.SetPartner(original[3]);
        plan.SetPartner(original[5]);
        plan.Promote(original);
        Check(original[0].type == "B" && original[1].type == "C");

        // Thousands of duplicate individuals do not generate quadratic probes.
        var duplicated = Make(Enumerable.Repeat("A", 1200).Concat(
            Enumerable.Repeat("B", 1200)).ToArray());
        int probes = plan.Scan(duplicated, p => p.type, Related).Count();
        Check(probes == 2 && plan.Matches.Count == 2400);
        plan.Promote(duplicated);
        Check(duplicated[0].type == "A" && duplicated[1].type == "B");

        // Compare every candidate against brute force across varied type-pair graphs.
        var random = new Random(510);
        for (int trial = 0; trial < 500; trial++)
        {
            int types = random.Next(1, 14);
            bool[,] edges = new bool[types, types];
            for (int i = 0; i < types; i++)
                for (int j = i; j < types; j++)
                    edges[i, j] = edges[j, i] = random.Next(5) == 0;
            var values = Make(Enumerable.Range(0, random.Next(0, 45))
                .Select(_ => random.Next(types).ToString()).ToArray());
            bool Match(Parent a, Parent b) => a != b &&
                edges[int.Parse(a.type), int.Parse(b.type)];
            foreach (int _ in plan.Scan(values, p => p.type, Match)) { }
            foreach (Parent item in values)
                Check(plan.Matches.ContainsKey(item) == values.Any(other => Match(item, other)));
            foreach (var group in plan.Matches.Where(e =>
                e.Value != BreedingDiscoveryPriority<Parent>.SharedPartner).GroupBy(e => e.Value))
                foreach (var item in group)
                    Check(group.Any(other => Match(item.Key, other.Key)));
            var ordinary = values.Where(p => !plan.Matches.ContainsKey(p)).ToArray();
            int count = values.Count;
            plan.Promote(values);
            Check(values.Count == count && values.Distinct().Count() == count);
            Check(values.Skip(plan.Matches.Count).SequenceEqual(ordinary));
        }
        Console.WriteLine($"PASS: {assertions} discovery priority assertions.");
    }
}
