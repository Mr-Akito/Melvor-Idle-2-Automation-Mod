#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Data.Items;

namespace Melvor2MultiSkillMod.Automation
{
    /// <summary>
    /// The formulas of the request-and-pull planner. Pure arithmetic, so the regression suite checks them directly.
    /// </summary>
    public static class PullMath
    {
        /// <summary>
        /// Passive skills whose output takes a long time to arrive (crops grow for minutes to hours, animals mature
        /// slowly). They help only with goal-class requests (class 0 gear and 1: focus upgrades, Mastery and Guild
        /// tasks, quests, unlocks, the focus skill's own training), never with upkeep (2) or reserve/practice (3) stock.
        /// </summary>
        public static readonly IReadOnlyCollection<string> PassiveHelperSkills =
            new HashSet<string>(new[] { "MelvorBase:Farming", "MelvorBase:Ranching" }, StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether a helper may take a request of this ledger class (see <see cref="PassiveHelperSkills"/>).</summary>
        public static bool PassiveHelperAllowed(string helperId, int requestClass) =>
            requestClass <= 1 || !PassiveHelperSkills.Contains(helperId);

        /// <summary>A rate-based request keeps this much of the consumer's fastest use in stock (two minutes).</summary>
        public const double HorizonMs = 120_000;

        /// <summary>Score a helper's current job gets, so it only switches for a clearly more urgent request.</summary>
        public const double SwitchMargin = 0.15;

        /// <summary>
        /// Order-up-to level S for one input: what the consumer uses in the horizon at full speed
        /// (⌈H / craft time⌉ crafts, at least 2 and at most 40) times the amount per craft, plus the kept reserve.
        /// </summary>
        public static int StockTarget(int perCraft, double craftMs, int reserve, double horizonMs = HorizonMs)
        {
            double crafts = Math.Clamp(Math.Ceiling(horizonMs / Math.Max(1, craftMs)), 2, 40);
            return (int)Math.Min(int.MaxValue, (long)crafts * Math.Max(1, perCraft) + Math.Max(0, reserve));
        }

        /// <summary>
        /// Urgency u = 1 − stock / S: the missing share of the target. For a rate-based target S = c·H this is
        /// 1 − (time until the consumer runs out) / H, so a request that runs dry sooner is more urgent.
        /// </summary>
        public static double Urgency(long stock, long target) =>
            target <= 0 ? 0 : Math.Clamp(1.0 - (double)Math.Max(0, stock) / target, 0, 1);

        /// <summary>Efficiency e = the request's quickest producer's time per unit / this helper's time per unit (0..1].</summary>
        public static double Efficiency(double unitMs, double bestUnitMs) =>
            unitMs <= 0 || !double.IsFinite(unitMs) || bestUnitMs <= 0 ? 0 : Math.Clamp(bestUnitMs / unitMs, 0, 1);

        /// <summary>A helper's score for a request in the same priority class: u·e, plus the switch margin for its current job.</summary>
        public static double Score(double urgency, double efficiency, bool currentJob) =>
            urgency * efficiency + (currentJob ? SwitchMargin : 0);

        /// <summary>
        /// Steady-state value per hour when each skill works in parallel: every craft needs some milliseconds of work
        /// from each skill involved (the focus crafting, Mining digging ore, ...), and the busiest skill sets the pace:
        /// rate = value per craft × 3,600,000 / max(load).
        /// </summary>
        public static double BottleneckRate(double valuePerCraft, IEnumerable<double> loadsMsPerCraft)
        {
            double cycle = 0;
            foreach (double load in loadsMsPerCraft) if (load > cycle) cycle = load;
            return cycle > 0 ? valuePerCraft * 3_600_000.0 / cycle : 0;
        }

        /// <summary>
        /// Share of a helper still free for new work: 1 − (work already requested from it ÷ the horizon), at least 10%.
        /// A Mining helper with 100 Mithril Bars' worth of ore and coal queued for an anvil has little time for more.
        /// </summary>
        public static double SpareShare(double committedMs, double horizonMs = HorizonMs) =>
            Math.Clamp(1.0 - Math.Max(0, committedMs) / Math.Max(1, horizonMs), 0.1, 1.0);

        /// <summary>Share of the time the focused skill is busy: its own load / the busiest load.</summary>
        public static double Utilization(double focusLoadMs, IEnumerable<double> loadsMsPerCraft)
        {
            double cycle = focusLoadMs;
            foreach (double load in loadsMsPerCraft) if (load > cycle) cycle = load;
            return cycle > 0 ? Math.Clamp(focusLoadMs / cycle, 0, 1) : 0;
        }
    }

    internal sealed record PullCandidate(SupplySourceEntry Entry, FocusSupplyRequest Request, double UnitMs);

    internal sealed record PullRequest(Item Output, int Need, int Class, int Seq, IReadOnlyList<PullCandidate> Candidates);

    internal enum SupplyQueueState
    {
        Outstanding,
        Claimed,
        InProgress,
        Blocked,
        Completed
    }

    internal sealed record SupplyQueueDependency(Item Item, int RequiredQuantity, int HaveQuantity);

    internal sealed record SupplyQueueEntry(
        string ConsumerSkillId,
        string ConsumerName,
        string Objective,
        Item OutputItem,
        int TargetQuantity,
        int HaveQuantity,
        int MissingQuantity,
        IReadOnlyList<SupplyQueueDependency> Dependencies,
        string ProducerSkillId,
        string ProducerActionName,
        int PriorityClass,
        SupplyQueueState State,
        string BlockerReason);

    /// <summary>
    /// Every item the plan needs is posted here as a request (what, how many, priority class, and which helpers can
    /// make it). After planning, free helpers pull: each takes the open request it serves best, highest class first,
    /// then by urgency × efficiency. Classes: 0 gear upgrades, 1 the focus, 2 upkeep (food, Prayer, borrowed combat
    /// supplies), 3 practice while the focus waits.
    /// </summary>
    internal sealed class SupplyLedger
    {
        private readonly List<PullRequest> _requests = new();
        private readonly HashSet<string> _planned = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(int Class, Item Item), int> _depthDemands = new();
        internal int Class { get; set; } = 1;
        internal Func<string, FocusSupplyRequest, bool>? CandidateFilter { get; set; }
        internal IReadOnlyList<PullRequest> Requests => _requests;

        internal void Reset()
        {
            _requests.Clear();
            _planned.Clear();
            _depthDemands.Clear();
            Class = 1;
            CandidateFilter = null;
        }

        internal (int Previous, int Cumulative) AccumulateDepthNeed(Item item, int additionalNeed, bool accumulate)
        {
            var key = (Class, item);
            int prev = _depthDemands.GetValueOrDefault(key);
            int clampedAdd = Math.Max(0, additionalNeed);
            int next = accumulate
                ? (int)Math.Min(int.MaxValue, (long)prev + clampedAdd)
                : Math.Max(prev, clampedAdd);
            _depthDemands[key] = next;
            return (prev, next);
        }

        internal void Post(Item output, int need, IReadOnlyList<PullCandidate> candidates)
        {
            if (need <= 0 || candidates.Count == 0) return;
            for (int i = 0; i < _requests.Count; i++)
            {
                var existing = _requests[i];
                if (existing.Output == output && existing.Class == Class)
                {
                    if (need > existing.Need)
                    {
                        var baseCandidates = existing.Candidates.Count > 0 ? existing.Candidates : candidates;
                        int existingTarget = baseCandidates.Count > 0
                            ? baseCandidates.Max(c => c.Request.TargetQuantity)
                            : existing.Need;
                        int targetQty = Math.Max(need, existingTarget);
                        var updated = baseCandidates.Select(c =>
                            c.Request.TargetItem == output && c.Request.TargetQuantity < targetQty
                                ? c with { Request = c.Request with { TargetQuantity = targetQty } }
                                : c).ToList();
                        _requests[i] = existing with { Need = need, Candidates = updated };
                    }
                    return;
                }
            }
            _requests.Add(new PullRequest(output, need, Class, _requests.Count, candidates));
        }

        /// <summary>Milliseconds of work the open requests already ask of each skill (each by its quickest producer).</summary>
        internal Dictionary<string, double> CommittedMs(Func<Item, int> stock)
        {
            var committed = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var request in _requests)
            {
                long missing = request.Need - (long)stock(request.Output);
                if (missing <= 0) continue;
                var quickest = request.Candidates.MinBy(candidate => candidate.UnitMs);
                if (quickest == null || !double.IsFinite(quickest.UnitMs)) continue;
                string id = quickest.Entry.SkillEntityId;
                committed[id] = committed.GetValueOrDefault(id) + missing * quickest.UnitMs;
            }
            return committed;
        }

        /// <summary>A helper the planner gave an item job; the pull decides it again.</summary>
        internal void NotePlanned(string helperId) => _planned.Add(helperId);

        internal void Allocate(Dictionary<string, FocusSupplyRequest> overrides, Func<Item, int> stock, string? focusId,
            IReadOnlyDictionary<string, FocusSupplyRequest> previous, Func<string, bool> canAssign)
        {
            foreach (string helperId in _planned)
                if (overrides.TryGetValue(helperId, out var planned) && planned.TargetItem != null
                    && !string.Equals(helperId, focusId, StringComparison.OrdinalIgnoreCase))
                    overrides.Remove(helperId);

            var pairs = new List<(PullRequest Request, PullCandidate Candidate, double Score)>();
            foreach (var request in _requests)
            {
                double urgency = PullMath.Urgency(stock(request.Output), request.Need);
                if (urgency <= 0) continue;
                double bestUnit = request.Candidates.Min(candidate => candidate.UnitMs);
                foreach (var candidate in request.Candidates)
                {
                    if (candidate.Request.IsBlockedCraft) continue;
                    string helperId = candidate.Entry.SkillEntityId;
                    bool gearHelperForFocus = request.Class == 0
                        && !string.IsNullOrEmpty(candidate.Request.ForSkillId)
                        && !string.Equals(helperId, candidate.Request.ForSkillId, StringComparison.OrdinalIgnoreCase);
                    if ((string.Equals(helperId, focusId, StringComparison.OrdinalIgnoreCase) && !gearHelperForFocus)
                        || overrides.ContainsKey(helperId) || !canAssign(helperId)
                        || !PullMath.PassiveHelperAllowed(helperId, request.Class)
                        || (CandidateFilter != null && !CandidateFilter(helperId, candidate.Request)))
                        continue;
                    bool current = previous.TryGetValue(helperId, out var last) && last.TargetItem == candidate.Request.TargetItem
                        && last.Objective == candidate.Request.Objective && last.ForSkillId == candidate.Request.ForSkillId;
                    pairs.Add((request, candidate,
                        PullMath.Score(urgency, PullMath.Efficiency(candidate.UnitMs, bestUnit), current)));
                }
            }

            var served = new HashSet<PullRequest>();
            foreach (var (request, candidate, _) in pairs.OrderByDescending(pair => pair.Candidate.Request.Ready)
                .ThenBy(pair => pair.Request.Class)
                .ThenBy(pair => pair.Request.Class == 0 && pair.Candidate.Request.GearProjectItem != null ? pair.Request.Seq : 0)
                .ThenByDescending(pair => pair.Score).ThenBy(pair => pair.Request.Seq))
            {
                string helperId = candidate.Entry.SkillEntityId;
                if (served.Contains(request) || overrides.ContainsKey(helperId)) continue;
                overrides[helperId] = candidate.Request with { PullClass = request.Class, GearPriority = request.Class == 0 };
                served.Add(request);
            }
        }
    }
}
