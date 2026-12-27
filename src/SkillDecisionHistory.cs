#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GamesByMalcs.Melvor2;

namespace Melvor2MultiSkillMod.Automation
{
    internal sealed class SkillDecisionHistory
    {
        private const int Limit = 5;
        private static readonly ConditionalWeakTable<Game, SkillDecisionHistory> Histories = new();
        private readonly Dictionary<string, Queue<(string Key, string Text)>> _skills = new(StringComparer.OrdinalIgnoreCase);

        internal static void Record(Game game, AutomationSkillViewModel skill) =>
            Histories.GetValue(game, _ => new()).Add(skill, DateTimeOffset.Now);

        internal static string Read(Game game, string id) =>
            Histories.TryGetValue(game, out var history) ? history.Recent(id) : "";

        internal void Add(AutomationSkillViewModel skill, DateTimeOffset now)
        {
            if (skill.Status is "Idle" or "Off" && skill.SupplyRequest == null && skill.BudgetStatus.Length == 0)
                return;

            var request = skill.SupplyRequest;
            string assignment = request == null ? "" : $"For {request.ForSkillName} · {request.Objective} · {request.ActionName}";
            // Keep progress amounts out of the key. Track actual decisions, not resource counter changes.
            string status = skill.LocalId is "Farming" or "Ranching" && request == null && skill.BudgetStatus.Length == 0
                && !skill.Status.StartsWith("Err:", StringComparison.Ordinal) ? "Upkeep" : skill.Status;
            int separator = skill.IsCombat ? status.LastIndexOf(" ~", StringComparison.Ordinal) : -1;
            if (separator >= 0) status = status[..separator];
            string key = $"{status}\n{assignment}\n{request?.Ready}\n{skill.BudgetStatus}";
            if (!_skills.TryGetValue(skill.EntityId, out var entries))
                _skills.Add(skill.EntityId, entries = new());
            if (entries.Count > 0 && entries.Last().Key == key) return;
            string reason = DescribeStatus(status);
            if (request != null && status.StartsWith("Focus", StringComparison.Ordinal))
                reason = request.Ready ? $"Assigned to help {request.ForSkillName}" : $"Waiting to help {request.ForSkillName}";
            string job = request == null ? "" : status.StartsWith("Focus", StringComparison.Ordinal)
                ? string.Join(" · ", new[] { request.Objective, request.ActionName }.Where(part => part.Length > 0))
                : assignment;
            string detail = string.Join(" · ", new[] { reason, job, skill.BudgetStatus }.Where(part => part.Length > 0));
            entries.Enqueue((key, $"{now:HH:mm:ss}  {detail}"));
            if (entries.Count > Limit) entries.Dequeue();
        }

        private static string DescribeStatus(string status)
        {
            int separator = status.IndexOf(": ", StringComparison.Ordinal);
            if (separator < 0) return status;
            string mode = status[..separator] switch
            {
                "MaxXP" or "ModeXP" => "Best XP",
                "MaxGP" or "ModeGP" => "Best Profit",
                "Pin" => "Pinned",
                "Finish" => "Finishing",
                "Err" => "Needs Attention",
                _ => status[..separator]
            };
            return $"{mode} · {status[(separator + 2)..]}";
        }

        internal string Recent(string id) =>
            _skills.TryGetValue(id, out var entries) ? string.Join("\n", entries.Reverse().Select(entry => entry.Text)) : "";
    }
}
