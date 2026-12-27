#nullable enable
using System;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// Expected time per reward for the game's actions. These follow the community wiki's models for this game build
    /// (melvor2wiki.github.io, research/training-models.json: derived from the same game assembly, AD27D714, and checked
    /// by Monte Carlo) and reproduce its published level checkpoints. Pure arithmetic, checked by the regression suite.
    /// </summary>
    public static class ActionModels
    {
        /// <summary>
        /// Mining: each swing breaks the rock early with chance p; a miss adds p to prospecting, and a full bar (99.99%)
        /// guarantees the break. Swings per break = (1 − (1 − p)^cap) / p, where cap is the swing that is guaranteed.
        /// XP and ore come only when the rock breaks.
        /// </summary>
        public static double MiningSwingsPerBreak(double breakChance, double prospecting = 0)
        {
            double p = Math.Clamp(breakChance, 0, 1), start = Math.Clamp(prospecting, 0, 1);
            if (p <= 0) return start >= 0.9999 ? 1 : double.PositiveInfinity;
            int cap = Math.Max(1, (int)Math.Ceiling((0.9999 - start) / p));
            if (cap < 10000 && Math.Abs(start + cap * p - 0.9999) < 1e-10)
            {
                // At the boundary, count the way the game adds it up.
                double progress = start;
                cap = 0;
                do { progress += p; cap++; } while (progress < 0.9999);
            }
            return cap == 1 ? 1 : (1 - Math.Pow(1 - p, cap)) / p;
        }

        /// <summary>Ore per break: (quantity + extra-quantity chance) × (1 + doubling) × (1 + 2 × shatter).</summary>
        public static double MiningOrePerBreak(double quantity, double extraChance, double doubling, double shatter) =>
            (Math.Max(0, quantity) + Math.Clamp(extraChance, 0, 1)) * (1 + Math.Clamp(doubling, 0, 1)) * (1 + 2 * Math.Clamp(shatter, 0, 1));

        /// <summary>
        /// Woodcutting: swings to fell a tree of the given health. A swing deals 1 damage (2 with double damage, 3 + 10% of
        /// health on a weak spot, doubled with both), and an instant cut fells it outright.
        /// </summary>
        public static double WoodcuttingSwingsPerTree(int health, double instant = 0, double doubleDamage = 0, double weakSpot = 0)
        {
            int hp = Math.Max(1, health);
            double inst = Math.Clamp(instant, 0, 1), dbl = Math.Clamp(doubleDamage, 0, 1), weak = Math.Clamp(weakSpot, 0, 1);
            int weakDamage = 3 + (int)Math.Floor(0.1 * hp);
            var e = new double[hp + 1];
            for (int h = 1; h <= hp; h++)
                e[h] = h == 1 ? 1 : 1 + (1 - inst) * ((1 - weak) * (1 - dbl) * e[Math.Max(0, h - 1)] + (1 - weak) * dbl * e[Math.Max(0, h - 2)]
                    + weak * (1 - dbl) * e[Math.Max(0, h - weakDamage)] + weak * dbl * e[Math.Max(0, h - 2 * weakDamage)]);
            return e[hp];
        }

        /// <summary>
        /// Thieving: milliseconds per completed theft. Each attempt succeeds with chance p and advances a stage; a failed
        /// attempt keeps the stage and stuns unless avoided. Time = stages × (interval + (1 − p)(1 − avoid) × stun) / p.
        /// </summary>
        public static double ThievingMsPerTheft(double intervalMs, double success, double stages, double stunMs, double stunAvoid)
        {
            double p = Math.Clamp(success, 0, 1);
            if (p <= 0) return double.PositiveInfinity;
            double attempt = Math.Max(1, intervalMs) + (1 - p) * (1 - Math.Clamp(stunAvoid, 0, 1)) * Math.Max(0, stunMs);
            return Math.Max(1, stages) * attempt / p;
        }

        /// <summary>Expected steps when each step may skip the next one: e[s] = 1 + (1 − skip)·e[s−1] + skip·e[s−2].</summary>
        public static double StepsWithSkip(int steps, double skip)
        {
            int n = Math.Max(1, steps);
            double k = Math.Clamp(skip, 0, 1);
            var e = new double[n + 1];
            for (int s = 1; s <= n; s++) e[s] = 1 + (1 - k) * e[s - 1] + k * e[Math.Max(0, s - 2)];
            return e[n];
        }

        /// <summary>Success as a 0..1 share, whether the game reports it as a fraction or a percentage.</summary>
        public static double Share(double value) => value > 1.0001 ? Math.Clamp(value / 100.0, 0, 1) : Math.Clamp(value, 0, 1);
    }
}
