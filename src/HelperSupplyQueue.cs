#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Woodcutting;

namespace Melvor2MultiSkillMod.Automation
{
    internal sealed class HelperSupplyQueue
    {
        private readonly Dictionary<string, List<FocusSupplyRequest>> _waiting = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, WorkBatch> _batches = new(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan BatchWindow = TimeSpan.FromSeconds(45);
        internal bool Collecting { get; private set; }

        private sealed record WorkBatch(FocusSupplyRequest Request, int StockToReach, DateTime ReconsiderAt);

        internal void Begin(bool collect)
        {
            _waiting.Clear();
            Collecting = collect;
            if (!collect) _batches.Clear();
        }

        internal void Offer(string helperId, FocusSupplyRequest job)
        {
            if (!Collecting) return;
            if (!_waiting.TryGetValue(helperId, out var choices))
                _waiting[helperId] = choices = new List<FocusSupplyRequest>();
            if (!choices.Any(choice => SameJob(choice, job))) choices.Add(job);
        }

        internal void Apply(Dictionary<string, FocusSupplyRequest> assignments, Func<Item, int> stock, DateTime now)
        {
            if (!Collecting) return;
            Collecting = false;
            foreach (string helperId in _batches.Keys.Where(id => !assignments.ContainsKey(id)).ToArray()) _batches.Remove(helperId);

            foreach (var (helperId, primary) in assignments.ToArray())
            {
                if (!_waiting.TryGetValue(helperId, out var waiting))
                {
                    _batches.Remove(helperId);
                    continue;
                }
                var jobs = new[] { primary }.Concat(waiting.Where(job => SameObjective(primary, job)
                    && job.PullClass <= primary.PullClass
                    && !SameJob(primary, job)
                    && !assignments.Any(other => other.Key != helperId && SameObjective(other.Value, job)
                        && Output(other.Value) == Output(job))))
                    .Where(job => Output(job) is { } item && stock(item) < Target(job)).ToArray();
                if (jobs.Length < 2)
                {
                    _batches.Remove(helperId);
                    continue;
                }

                var ready = jobs.Where(job => job.Ready).ToArray();
                FocusSupplyRequest chosen = ready.FirstOrDefault() ?? primary;
                if (ready.Length > 0 && _batches.TryGetValue(helperId, out var batch))
                {
                    int previous = Array.FindIndex(ready, job => SameJob(job, batch.Request));
                    if (previous >= 0)
                    {
                        var continuing = ready[previous];
                        if (ready.Length == 1 || (stock(Output(continuing)!) < batch.StockToReach && now < batch.ReconsiderAt))
                            chosen = continuing;
                        else
                            chosen = ready[(previous + 1) % ready.Length];
                    }
                }
                if (Output(chosen) is { } output && (!_batches.TryGetValue(helperId, out var last)
                    || !SameJob(last.Request, chosen) || last.StockToReach > Target(chosen)))
                {
                    int multiplier = Math.Clamp(chosen.BatchMultiplier, 1, 6);
                    var window = multiplier > 1 ? TimeSpan.FromSeconds(75) : BatchWindow;
                    _batches[helperId] = new WorkBatch(chosen, BatchTarget(stock(output), Target(chosen), ExpectedYield(chosen) * multiplier), now + window);
                }

                var next = jobs.FirstOrDefault(job => !SameJob(job, chosen));
                if (next != null)
                    assignments[helperId] = chosen with
                    {
                        NextHelperJob = (Output(next)?.DisplayName?.Singular ?? Output(next)?.LocalId ?? next.Requirements)
                            + (jobs.Length > 2 ? $" and {jobs.Length - 2} more" : "")
                    };
            }
        }

        internal static int BatchTarget(int inBank, int requested, int unitsPerAction) =>
            (int)Math.Min(requested, inBank + (long)Math.Max(1, unitsPerAction) * 5);

        private static int ExpectedYield(FocusSupplyRequest job)
        {
            if (job.ContainerOutput != null) return 1;
            return job.Source?.Payload switch
            {
                WoodcuttingTree tree when tree.Recipe.Product.Item == job.TargetItem => tree.Recipe.Product.Quantity,
                MiningRock rock when rock.Recipe.Product.Item == job.TargetItem => rock.Recipe.Product.Quantity,
                ActiveArtisanRecipe recipe => recipe.Recipe.Products.Where(product => product.Item == job.TargetItem && product.Chance >= 1)
                    .Sum(product => product.Quantity),
                _ => 1
            };
        }

        private static Item? Output(FocusSupplyRequest job) => job.ContainerOutput ?? job.TargetItem;
        private static int Target(FocusSupplyRequest job) => job.ContainerOutput != null ? job.ContainerOutputQuantity : job.TargetQuantity;
        private static bool SameObjective(FocusSupplyRequest a, FocusSupplyRequest b) =>
            a.ForSkillId == b.ForSkillId && a.ForSkillName == b.ForSkillName && a.Objective == b.Objective
            && a.GearProjectItem == b.GearProjectItem;
        private static bool SameJob(FocusSupplyRequest a, FocusSupplyRequest b) =>
            SameObjective(a, b) && a.TargetItem == b.TargetItem && a.ContainerOutput == b.ContainerOutput
            && a.Source == b.Source && a.BufferFor == b.BufferFor;
    }
}
