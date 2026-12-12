using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Progression;
using Terraria;
using Terraria.GameContent.ItemDropRules;
using Rules = Terraria.GameContent.ItemDropRules.Conditions;

namespace AE2ForTerraria.Systems;

/// <summary>One reported rule; independent conditional rules are never summed into a fabricated chance.</summary>
internal sealed record DropRecord(int ItemType, int NpcType, int ContainerType, float? Probability,
    int StackMin, int StackMax, IReadOnlyList<IItemDropRuleCondition> Conditions)
{
    public static DropRecord From(DropRateInfo info, int npc = 0, int container = 0) => new(
        info.itemId, npc, container,
        float.IsFinite(info.dropRate) && info.dropRate >= 0 && info.dropRate <= 1 ? info.dropRate : null,
        info.stackMin, info.stackMax, Array.AsReadOnly(info.conditions?.ToArray() ?? Array.Empty<IItemDropRuleCondition>()));
    public string Chance => Probability.HasValue ? (Probability.Value * 100).ToString("0.##") + "%" : ModText.Get("DropChanceUnknown", "概率未知");
    public string Quantity => StackMin > 0 && StackMax >= StackMin
        ? ModText.Get("DropAmount", "数量 ") + StackMin + (StackMin == StackMax ? "" : "–" + StackMax) : ModText.Get("DropAmountUnknown", "数量未知");
    public string Summary => Chance + " · " + Quantity;

    // The compact guide can show a conditional route, but the gear picker must
    // exclude unproven conditions. Both use the same difficulty checks.
    internal bool MatchesDifficulty(bool expert, bool master, bool requireKnown)
    {
        foreach (var condition in Conditions)
        {
            var type = condition?.GetType();
            bool matches = type == typeof(Rules.IsExpert) ? expert
                : type == typeof(Rules.NotExpert) ? !expert
                : type == typeof(Rules.IsMasterMode) ? master
                : type == typeof(Rules.NotMasterMode) ? !master
                : !requireKnown;
            if (!matches) return false;
        }
        return true;
    }

    private string KnownCondition(IItemDropRuleCondition condition)
    {
        var type = condition?.GetType();
        if (type == typeof(Rules.NotExpert)) return ModText.Get("DropClassic", "普通模式");
        if (type == typeof(Rules.IsExpert)) return ModText.Get("DropExpert", "专家或大师模式");
        if (type == typeof(Rules.IsMasterMode)) return ModText.Get("DropMaster", "大师模式");
        if (type == typeof(Rules.NotMasterMode)) return ModText.Get("DropBelowMaster", "非大师模式");
        // An unnamed wrapper is only labelled when it is exactly the positive
        // vanilla flag. Do not guess from the NPC, class name or time of day.
        if (condition != null && AdaptiveProgressionConditions.TryRead(condition, NpcType, out var rule)
            && rule.Fields.Count == 1 && rule.Fields[0].DeclaringType == typeof(NPC)
            && rule.Fields[0].Name == nameof(NPC.downedMoonlord)
            && rule.Evaluate(_ => false) == false && rule.Evaluate(_ => true) == true)
            return ModText.Format("DropAfterBoss", "击败{0}后", ModText.Get("Vanilla_moonlord", "月亮领主"));
        return null;
    }

    internal string BriefConditions()
    {
        if (Conditions.Count == 0) return "";
        var names = Conditions.Select(KnownCondition).ToArray();
        return names.All(name => name != null)
            ? " · " + string.Join(" · ", names.Distinct())
            : ModText.Get("WikiConditional", " · 有条件");
    }

    public IEnumerable<string> ConditionDescriptions()
    {
        foreach (var condition in Conditions)
        {
            if (KnownCondition(condition) is { } label)
            {
                yield return label;
                continue;
            }
            string description;
            try { description = condition?.GetConditionDescription(); }
            catch (Exception ex)
            { AE2ForTerraria.Instance.Logger.Warn("Drop condition description failed: " + condition?.GetType().FullName + " " + ex.Message); description = null; }
            yield return string.IsNullOrWhiteSpace(description) ? ModText.Get("DropUnspecified", "未说明具体条件") : description;
        }
    }
}
