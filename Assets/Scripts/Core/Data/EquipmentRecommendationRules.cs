using System;
using System.Collections.Generic;

namespace MixMaster.Core
{
    // A recommendation is a deterministic improvement in a general-purpose
    // combat score, not a guarantee that every individual stat increases.
    // Pure rules use only numeric snapshots, so testing does not require Unity.
    internal static class EquipmentRecommendationRules
    {
        internal const int SlotCount = 3;
        private const double Epsilon = 0.000001d;

        internal struct Values
        {
            public double hp, mp, attack, magic, defense, magicDefense,
                criticalRate, criticalMultiplier, move, speed, range, drop,
                fire, water, wind, lightning, light, dark,
                melee, shot, weakness, boss, guard, receivedHealing,
                material, dungeonMaterial, experience, skillHealing, skillMp;

            public static Values operator +(Values a, Values b) => new Values
            {
                hp=a.hp+b.hp, mp=a.mp+b.mp, attack=a.attack+b.attack, magic=a.magic+b.magic,
                defense=a.defense+b.defense, magicDefense=a.magicDefense+b.magicDefense,
                criticalRate=a.criticalRate+b.criticalRate, criticalMultiplier=a.criticalMultiplier+b.criticalMultiplier,
                move=a.move+b.move, speed=a.speed+b.speed, range=a.range+b.range, drop=a.drop+b.drop,
                fire=a.fire+b.fire, water=a.water+b.water, wind=a.wind+b.wind, lightning=a.lightning+b.lightning,
                light=a.light+b.light, dark=a.dark+b.dark, melee=a.melee+b.melee, shot=a.shot+b.shot,
                weakness=a.weakness+b.weakness, boss=a.boss+b.boss, guard=a.guard+b.guard,
                receivedHealing=a.receivedHealing+b.receivedHealing, material=a.material+b.material,
                dungeonMaterial=a.dungeonMaterial+b.dungeonMaterial, experience=a.experience+b.experience,
                skillHealing=a.skillHealing+b.skillHealing, skillMp=a.skillMp+b.skillMp
            };
        }

        internal struct Profile
        {
            public bool ranged, raid;
            // Permanent base stats after IV/title, before equipment or passives.
            public double hp, mp, attack, magic, defense, magicDefense;
            public double criticalRate, criticalMultiplier, criticalRatePassive, criticalMultiplierPassive;
            public Values baseResistances, passiveResistances;
        }

        internal sealed class Item
        {
            public string id;
            // Keep explicitly protected equipment in its present slot. A free
            // protected item can still be equipped (the flags protect sale).
            public bool keepIfEquipped;
            public Values values;
        }

        internal sealed class Target
        {
            public string owner;
            public string[] slots = new string[SlotCount];
            public Profile profile;
        }

        private static double Clamp(double x, double min, double max) =>
            Math.Max(min, Math.Min(max, x));

        // Smooth diminishing returns, preserving the sign of negative modifiers.
        private static double Benefit(double x) =>
            x < 0d ? Math.Max(-1d, x) : x / (1d + .30d * x);

        private static double Core(double baseValue, double modifier)
        {
            if (baseValue <= 0d) return 0d;
            // Quantize core growth for low-level actors and saturate very large values.
            double after = Math.Min(long.MaxValue, Math.Floor(baseValue * Math.Max(0d, 1d + modifier)));
            return Benefit(after / baseValue - 1d);
        }

        private static double Resistance(double baseValue, double passive, double modifier) =>
            Clamp(Clamp(baseValue + modifier, -10d, .8d) + passive, -10d, .8d);

        internal static double Score(Profile p, Values v)
        {
            double chance = Clamp(Clamp(p.criticalRate + v.criticalRate, 0d, 1d) + p.criticalRatePassive, 0d, 1d);
            double multiplier = Math.Max(1d, p.criticalMultiplier * Math.Max(0d, 1d + v.criticalMultiplier)) *
                Math.Max(0d, 1d + p.criticalMultiplierPassive);
            double crit = 1d + chance * (Math.Max(1d, multiplier) - 1d);
            double score = (p.ranged ? .70d : 2.35d) * Core(p.attack, v.attack) +
                (p.ranged ? 2.35d : .70d) * Core(p.magic, v.magic) +
                1.10d * Core(p.hp, v.hp) + .35d * Core(p.mp, v.mp) +
                .85d * Core(p.defense, v.defense) + .85d * Core(p.magicDefense, v.magicDefense) +
                1.6d * Benefit(v.speed) + .45d * Benefit(v.move) + .65d * Benefit(v.range) +
                .95d * Benefit(crit - 1d);
            var b = p.baseResistances;
            var s = p.passiveResistances;
            score += .35d * (Resistance(b.fire,s.fire,v.fire) + Resistance(b.water,s.water,v.water) +
                Resistance(b.wind,s.wind,v.wind) + Resistance(b.lightning,s.lightning,v.lightning) +
                Resistance(b.light,s.light,v.light) + Resistance(b.dark,s.dark,v.dark));
            score += 1.55d * Benefit(p.ranged ? v.shot : v.melee) + .8d * Benefit(v.weakness) +
                (p.raid ? 1.55d : .85d) * Benefit(v.boss) + (p.raid ? 1.45d : .8d) * Clamp(v.guard, 0d, 1d) +
                .6d * Benefit(v.receivedHealing) + .6d * Benefit(v.skillHealing) + .65d * Clamp(v.skillMp, 0d, .6d);
            // Economy effects matter in normal hunting; raid enemies don't
            // produce normal field kills/materials, so prefer fighting power there.
            if (!p.raid)
                score += .18d * Benefit(v.drop) + .15d * Benefit(v.material) +
                    .12d * Benefit(v.dungeonMaterial) + .20d * Benefit(v.experience);
            return score;
        }

        private static Values Stats(string id, IReadOnlyDictionary<string, Item> items) =>
            !string.IsNullOrEmpty(id) && items.TryGetValue(id, out var item) ? item.values : default;

        internal static void AddOccupied(Dictionary<string,int> occupied, string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            occupied.TryGetValue(id, out int count);
            occupied[id] = count + 1;
        }

        private static void RemoveOccupied(Dictionary<string,int> occupied, string id)
        {
            if (string.IsNullOrEmpty(id) || !occupied.TryGetValue(id, out int count)) return;
            if (count <= 1) occupied.Remove(id);
            else occupied[id] = count - 1;
        }

        internal static void Reserve(Dictionary<string,string> reservations, string id, string owner)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(owner)) return;
            if (!reservations.TryGetValue(id, out string previous)) reservations[id] = owner;
            else if (previous != owner) reservations[id] = null; // shared across different saved owners
        }

        internal static bool Plan(IReadOnlyList<Target> targets, IReadOnlyDictionary<string,Item> items,
            Dictionary<string,int> occupied, IReadOnlyDictionary<string,string> reservations)
        {
            bool any = false;
            // One best improvement per owner per round stops the first actor
            // taking all the good gear before the rest has a chance. An item
            // actually released by an earlier improvement can be used later.
            for (int round = 0; round < SlotCount; round++)
            {
                bool progressed = false;
                foreach (var target in targets)
                {
                    if (Improve(target, items, occupied, reservations)) progressed = true;
                }
                if (!progressed) break;
                any = true;
            }
            return any;
        }

        private static bool Improve(Target target, IReadOnlyDictionary<string,Item> items,
            Dictionary<string,int> occupied, IReadOnlyDictionary<string,string> reservations)
        {
            var a = Stats(target.slots[0], items);
            var b = Stats(target.slots[1], items);
            var c = Stats(target.slots[2], items);
            double originalScore = Score(target.profile, a + b + c);
            double bestScore = originalScore;
            int bestSlot = -1;
            string bestId = null;
            for (int slot = 0; slot < SlotCount; slot++)
            {
                string current = target.slots[slot];
                // Unknown/invalid equipped records are not overwritten either.
                if (!string.IsNullOrEmpty(current) &&
                    (!items.TryGetValue(current, out var old) || old.keepIfEquipped)) continue;

                Values other = slot == 0 ? b + c : slot == 1 ? a + c : a + b;
                foreach (var pair in items)
                {
                    var item = pair.Value;
                    if (occupied.ContainsKey(item.id)) continue;
                    if (reservations.TryGetValue(item.id, out string reservedOwner) &&
                        reservedOwner != target.owner) continue;
                    double score = Score(target.profile, other + item.values);
                    if (!(score > originalScore + Epsilon)) continue; // ties keep existing gear
                    if (bestSlot >= 0 && !(score > bestScore + Epsilon) &&
                        (Math.Abs(score - bestScore) > Epsilon || slot > bestSlot ||
                        (slot == bestSlot && StringComparer.Ordinal.Compare(item.id, bestId) >= 0))) continue;
                    bestScore = score;
                    bestSlot = slot;
                    bestId = item.id;
                }
            }
            if (bestSlot < 0) return false;
            RemoveOccupied(occupied, target.slots[bestSlot]);
            target.slots[bestSlot] = bestId;
            AddOccupied(occupied, bestId);
            return true;
        }
    }
}
