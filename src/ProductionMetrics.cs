#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Data;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Components.CraftingAction;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Entities.Astrology;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using GamesByMalcs.Melvor2.Goals;
using GamesByMalcs.Melvor2.Data.Items;

namespace Melvor2MultiSkillMod.Automation
{
    internal sealed class ProductionMetrics
    {
        private const double SampleSeconds = 10;
        private const double ReliableSeconds = 120;
        private const double WindowSeconds = 3600;
        private const int MaxTasksPerSkill = 24;
        private readonly Dictionary<string, Skill> _skills = new(StringComparer.OrdinalIgnoreCase);
        private IActiveGoal? _goal;
        private double _startingProgress;
        private DateTime _goalStartedAt;
        private DateTime _walletAt;
        private long _walletBalance;
        private double _walletRate;
        private double _walletSeconds;

        internal void ObserveWallet(long balance, DateTime now)
        {
            double elapsed = (now - _walletAt).TotalSeconds;
            if (elapsed is >= 0 and < SampleSeconds) return;
            if (elapsed is > 0 and <= 30)
            {
                double keep = _walletSeconds == 0 ? 0 : Math.Pow(0.5, elapsed / ReliableSeconds);
                _walletRate = Blend(((double)balance - _walletBalance) * 3600 / elapsed, _walletRate, keep);
                _walletSeconds = Math.Min(WindowSeconds, _walletSeconds + elapsed);
            }
            else { _walletRate = 0; _walletSeconds = 0; }
            _walletBalance = balance;
            _walletAt = now;
        }

        internal double WalletGoldRate(DateTime now) =>
            _walletSeconds >= ReliableSeconds && (now - _walletAt).TotalSeconds is >= 0 and <= 30
                ? Math.Max(0, _walletRate) : 0;
        private readonly record struct Sample(DateTime End, double Seconds, string Wait, double Xp, long Items, double Gold);

        private sealed class Skill
        {
            public readonly Queue<Sample> Hour = new();
            public readonly Dictionary<string, TaskRate> Tasks = new(StringComparer.Ordinal);
            public DateTime At;
            public string Task = "";
            public string Wait = "";
            public double Xp;
            public double Gold;
            public long Items;
            public long OutputCount;
            public Item? Output;
            public bool Delivering;
            public DateTime LastDrop;
            public DateTime RecentAt;
            public double RecentXp;
        }

        private sealed class TaskRate
        {
            public double Xp;
            public double Gold;
            public double OutputItems;
            public double Deliveries;
            public double OutputSeconds;
            public double DeliverySeconds;
            public Item? Output;
            public double Seconds;
            public double XpHigh;
            public double GoldHigh;
            public DateTime Updated;
        }

        internal static string TaskName(object? actionOrRecipe)
        {
            var description = actionOrRecipe switch
            {
                WoodcuttingTree tree => tree.Recipe,
                MiningRock rock => rock.Recipe,
                ActiveFishingRecipe fish => fish.Recipe,
                ActiveThievingRecipe theft => theft.Recipe,
                ActiveHuntingAnimal animal => animal.Animal,
                ActiveAgilityCourse course => course.Course,
                ActiveAstrologyConstellation constellation => constellation.Constellation,
                IActiveCraftingRecipe craft => craft.Recipe,
                ActionComponent action => action.CurrentDescription,
                _ => actionOrRecipe
            };
            return description is IDescribedObject described ? described.DisplayName?.Text ?? "" : "";
        }

        internal static Item? PrimaryOutput(ActionComponent? action) => action switch
        {
            WoodcuttingActionComponent woodcutting => woodcutting.CuttingTree?.Recipe.Product.Item,
            MiningActionComponent mining => mining.CurrentRock?.Recipe.Product.Item,
            FishingActionComponent fishing => fishing.CurrentRecipe?.PriorityProduct,
            ArtisanActionComponent artisan => artisan.CreatingRecipe?.Recipe.Products.FirstOrDefault()?.Item,
            CookingActionComponent cooking => cooking.CreatingRecipe?.Recipe.Products.FirstOrDefault()?.Item,
            FiremakingActionComponent firemaking => firemaking.CreatingRecipe?.Recipe.Products.FirstOrDefault()?.Item,
            HerbloreActionComponent herblore => herblore.CreatingRecipe?.Recipe.Products.FirstOrDefault()?.Item,
            HuntingActionComponent hunting => hunting.CurrentAnimal?.Animal.Products.FirstOrDefault()?.Item,
            _ => null
        };

        internal void ObserveGoal(IActiveGoal? goal, DateTime now)
        {
            if (ReferenceEquals(goal, _goal)) return;
            _goal = goal;
            _goalStartedAt = now;
            _startingProgress = goal?.CurrentProgress ?? 0;
        }

        internal double GoalTimeMs(IActiveGoal goal, DateTime now)
        {
            double elapsed = (now - _goalStartedAt).TotalMilliseconds;
            double progress = goal.CurrentProgress - _startingProgress;
            if (!ReferenceEquals(goal, _goal) || elapsed < 30_000 || progress <= 0) return 0;
            return Math.Max(0, goal.MaxProgress - goal.CurrentProgress) * elapsed / progress;
        }

        internal bool Observe(string skill, DateTime now, string task, string wait, double xp, long items,
            double gold, Item? output, long outputCount, bool delivering)
        {
            if (!_skills.TryGetValue(skill, out var state)) _skills.Add(skill, state = new Skill());
            double seconds = (now - state.At).TotalSeconds;
            if (seconds >= 0 && seconds < SampleSeconds && task == state.Task && wait == state.Wait) return false;
            bool dropped = false;
            Prune(state, now);
            if (seconds > 0 && seconds <= 30)
            {
                bool sameTask = task == state.Task && wait == state.Wait;
                double xpDelta = Math.Max(0, xp - state.Xp);
                long itemsDelta = Math.Max(0, items - state.Items);
                double goldDelta = gold - state.Gold;
                state.Hour.Enqueue(new(now, seconds, state.Wait, xpDelta, itemsDelta, goldDelta));
                if (sameTask && task.Length > 0 && wait.Length == 0)
                {
                    if (!state.Tasks.TryGetValue(task, out var rate) || (now - rate.Updated).TotalSeconds >= WindowSeconds)
                    {
                        if (rate == null && state.Tasks.Count >= MaxTasksPerSkill)
                            state.Tasks.Remove(state.Tasks.MinBy(pair => pair.Value.Updated).Key);
                        state.Tasks[task] = rate = new TaskRate();
                    }
                    // Exponential window with a two-minute half-life, by elapsed time.
                    double keep = rate.Seconds == 0 ? 0 : Math.Pow(0.5, seconds / ReliableSeconds);
                    double hours = seconds / WindowSeconds;
                    rate.Xp = Blend(xpDelta / hours, rate.Xp, keep);
                    rate.Gold = Blend(goldDelta / hours, rate.Gold, keep);
                    if (output != null && output == state.Output && outputCount >= state.OutputCount)
                    {
                        if (rate.Output != output)
                        {
                            rate.Output = output;
                            rate.OutputSeconds = rate.DeliverySeconds = 0;
                        }
                        double units = (outputCount - state.OutputCount) / hours;
                        rate.OutputItems = Blend(units, rate.OutputItems, rate.OutputSeconds > 0 ? keep : 0);
                        rate.OutputSeconds = Math.Min(WindowSeconds, rate.OutputSeconds + seconds);
                        if (delivering && state.Delivering)
                        {
                            rate.Deliveries = Blend(units, rate.Deliveries, rate.DeliverySeconds > 0 ? keep : 0);
                            rate.DeliverySeconds = Math.Min(WindowSeconds, rate.DeliverySeconds + seconds);
                        }
                    }
                    rate.Seconds = Math.Min(WindowSeconds, rate.Seconds + seconds);
                    rate.Updated = now;
                    if (rate.Seconds >= ReliableSeconds)
                    {
                        rate.XpHigh = Math.Max(rate.Xp, rate.XpHigh * Math.Pow(0.5, seconds / 900));
                        rate.GoldHigh = Math.Max(rate.Gold, rate.GoldHigh * Math.Pow(0.5, seconds / 900));
                        if ((now - state.LastDrop).TotalMinutes >= 5 && (FellSharply(rate.Xp, rate.XpHigh)
                            || FellSharply(rate.Gold, rate.GoldHigh)))
                        {
                            state.LastDrop = now;
                            rate.XpHigh = rate.Xp;
                            rate.GoldHigh = rate.Gold;
                            dropped = true;
                        }
                    }
                }
            }
            (state.At, state.Task, state.Wait, state.Xp, state.Items, state.Gold, state.Output, state.OutputCount, state.Delivering) =
                (now, task, wait, xp, items, gold, output, outputCount, delivering);
            return dropped;
        }

        internal void BreakSamples()
        {
            _goal = null;
            _walletAt = DateTime.MinValue;
            _walletRate = _walletSeconds = 0;
            foreach (var skill in _skills.Values) skill.At = DateTime.MinValue;
        }

        internal static bool FellSharply(double current, double reference) => reference > 0 && current < reference * 0.60;
        private static double Blend(double current, double previous, double previousWeight) =>
            current * (1 - previousWeight) + previous * previousWeight;

        private static void Prune(Skill state, DateTime now)
        {
            while (state.Hour.TryPeek(out var oldest) && (now - oldest.End).TotalSeconds >= WindowSeconds)
                state.Hour.Dequeue();
            // Status changes can create samples more often than every ten seconds.
            while (state.Hour.Count >= 720) state.Hour.Dequeue();
        }

        private TaskRate? Reliable(string skill, string task, DateTime now) =>
            _skills.TryGetValue(skill, out var state) && state.Tasks.TryGetValue(task, out var rate)
                && rate.Seconds >= ReliableSeconds && (now - rate.Updated).TotalSeconds is >= 0 and < WindowSeconds
                ? rate : null;

        internal const int RecentMinutes = 10;

        /// <summary>XP per hour really earned over the last ten minutes, pauses and waits included; 0 until there is a
        /// minute of data or while nothing was earned.</summary>
        internal double RecentXpRate(string skill, DateTime now)
        {
            if (!_skills.TryGetValue(skill, out var state) || (now - state.At).TotalSeconds is < 0 or > 60) return 0;
            if ((now - state.RecentAt).TotalSeconds is >= 0 and < 5) return state.RecentXp;
            double seconds = 0, xp = 0;
            foreach (var sample in state.Hour)
            {
                if ((now - sample.End).TotalMinutes >= RecentMinutes) continue;
                seconds += sample.Seconds;
                xp += sample.Xp;
            }
            state.RecentAt = now;
            return state.RecentXp = seconds >= 60 && xp > 0 ? xp * WindowSeconds / seconds : 0;
        }

        internal double XpRate(string skill, string task, DateTime now) => Reliable(skill, task, now)?.Xp ?? 0;
        internal double GoldRate(string skill, string task, DateTime now) => Reliable(skill, task, now)?.Gold ?? 0;

        internal double AdjustXp(string skill, object? recipe, double model, DateTime now)
        {
            double measured = XpRate(skill, TaskName(recipe), now);
            return BlendModel(model, measured);
        }

        internal double AdjustUnitMs(string skill, object? recipe, Item? output, double model, DateTime now)
        {
            var rate = Reliable(skill, TaskName(recipe), now);
            // The learned throughput belongs to this exact output. Use measured delivery as a second observation
            // when enough of this task was spent filling helper orders.
            double observed = 0;
            if (rate != null && output != null && rate.Output == output && rate.OutputSeconds >= ReliableSeconds)
                observed = rate.DeliverySeconds >= ReliableSeconds ? (rate.OutputItems + rate.Deliveries) * 0.5 : rate.OutputItems;
            return 3_600_000 / BlendModel(3_600_000 / Math.Max(1, model), observed);
        }

        internal static double BlendModel(double model, double measured) =>
            model <= 0 || measured <= 0 || !double.IsFinite(measured)
                ? model : Blend(Math.Clamp(measured, model * 0.25, model * 4), model, 0.65);

        internal string Report(string skill, DateTime now)
        {
            if (!_skills.TryGetValue(skill, out var state)) return "Collecting data";
            Prune(state, now);
            double total = 0, idle = 0, xp = 0, gold = 0;
            long items = 0;
            var reasons = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var sample in state.Hour)
            {
                total += sample.Seconds;
                xp += sample.Xp;
                items += sample.Items;
                gold += sample.Gold;
                if (sample.Wait.Length == 0) continue;
                idle += sample.Seconds;
                reasons[sample.Wait] = reasons.GetValueOrDefault(sample.Wait) + sample.Seconds;
            }
            if (total <= 0) return "Collecting data";
            string reason = reasons.Count > 0 ? $" ({reasons.MaxBy(pair => pair.Value).Key})" : "";
            return $"{idle / total:P0} idle{reason} · {xp * WindowSeconds / total:N0} XP/h · "
                + $"{items * WindowSeconds / total:N0} items/h · {gold * WindowSeconds / total:N0} GP/h";
        }
    }
}
