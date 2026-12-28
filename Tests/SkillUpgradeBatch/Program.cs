using System;
using MixMaster.Core;

internal static class Program
{
    private static int checks;
    private static void Check(int basis, int rank, int points, int request, int expected, int cost, int maximum = int.MaxValue)
    {
        int actual = SkillUpgradeBatchRules.AffordableCount(basis, rank, points, request, maximum, out int spent);
        if (actual != expected || spent != cost)
            throw new Exception($"basis={basis}, rank={rank}, points={points}, request={request}: got {actual}/{spent}, expected {expected}/{cost}");
        checks++;
    }

    private static void Main()
    {
        Check(2, 0, 2, 1, 1, 2);
        Check(2, 0, 65, 10, 10, 65);
        Check(2, 0, 64, 10, 9, 54);
        Check(2, 0, 14, 10, 4, 14);
        Check(2, 0, 14, int.MaxValue, 4, 14);
        Check(2, 0, 1, int.MaxValue, 0, 0);
        Check(0, 0, 3, 10, 2, 3);
        Check(8, 10, 18, 1, 1, 18);
        Check(8, 10, 0, 10, 0, 0);
        Check(8, 10, 100, 0, 0, 0);
        Check(1, int.MaxValue - 1, int.MaxValue, int.MaxValue, 1, int.MaxValue);
        Check(1, int.MaxValue, int.MaxValue, int.MaxValue, 0, 0);
        Check(1, 0, int.MaxValue, int.MaxValue, 65535, 2147450880);
        Check(int.MaxValue, 0, int.MaxValue, int.MaxValue, 1, int.MaxValue);
        if (SkillUpgradeBatchRules.TotalCost(int.MaxValue, int.MaxValue, int.MaxValue) != long.MaxValue)
            throw new Exception("saturation");
        checks++;
        int active = SkillUpgradeBatchRules.MaximumRank(false);
        int passive = SkillUpgradeBatchRules.MaximumRank(true);
        if (active != 200 || passive != 100) throw new Exception("wrong category cap");
        checks++;
        Check(2, 0, int.MaxValue, int.MaxValue, 200, 20300, active);
        Check(2, 0, int.MaxValue, int.MaxValue, 100, 5150, passive);
        Check(2, 195, int.MaxValue, 10, 5, 995, active);
        Check(2, 95, int.MaxValue, 10, 5, 495, passive);
        Check(2, 200, int.MaxValue, 1, 0, 0, active);
        Check(2, 100, int.MaxValue, int.MaxValue, 0, 0, passive);
        Check(2, 250, int.MaxValue, int.MaxValue, 0, 0, active);
        Check(2, 199, 200, 1, 0, 0, active);
        Check(2, 199, 201, 10, 1, 201, active);
        long excess = SkillUpgradeBatchRules.TotalCost(2, passive, 50);
        if (excess != 6325) throw new Exception("excess cost");
        checks++;
        void CheckRefund(int available, int spent, long cost, int expected)
        {
            int refund = SkillUpgradeBatchRules.RefundExcess(available, spent, cost);
            if (refund != expected || (long)available + refund + spent - refund != (long)available + spent)
                throw new Exception("refund not conserved");
            checks++;
        }
        CheckRefund(50, 10000, excess, 6325);
        CheckRefund(50, 20, excess, 20);
        CheckRefund(0, 0, excess, 0); // protected parent already transferred SP
        CheckRefund(int.MaxValue - 5, 10000, excess, 5);
        CheckRefund(int.MaxValue, int.MaxValue, long.MaxValue, 0);
        CheckRefund(0, int.MaxValue, long.MaxValue, int.MaxValue);
        CheckRefund(10, 20, 0, 0);
        CheckRefund(10, -1, 999, 0);
        var random = new Random(214);
        for (int i = 0; i < 10000; i++)
        {
            int basis = random.Next(0, 50), rank = random.Next(0, 200), points = random.Next(0, 10000);
            int request = i % 3 == 0 ? int.MaxValue : i % 3 == 1 ? 1 : 10;
            int count = 0, cost = 0;
            while (count < request)
            {
                long next = Math.Max(1, basis) + (long)rank + count;
                if (next > points - cost) break;
                cost += (int)next;
                count++;
            }
            Check(basis, rank, points, request, count, cost);
            int categoryMaximum = i % 2 == 0 ? passive : active;
            count = 0; cost = 0;
            while (count < request && rank + count < categoryMaximum)
            {
                long next = Math.Max(1, basis) + (long)rank + count;
                if (next > points - cost) break;
                cost += (int)next;
                count++;
            }
            Check(basis, rank, points, request, count, cost, categoryMaximum);
        }
        Console.WriteLine($"Passed {checks} skill upgrade batch checks.");
    }
}
