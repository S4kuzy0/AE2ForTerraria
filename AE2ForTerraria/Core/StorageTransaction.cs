using System.Collections.Generic;
using System.Linq;

namespace AE2ForTerraria.Core;

public enum StorageTransactionFailure
{
    None,
    NoStorage,
    IngredientsChanged,
    OutputRejected
}

/// <summary>Validate on private ledgers, then commit on the game thread. No hooks run between validation and commit.</summary>
public static class StorageTransaction
{
    public static bool TryApply(List<IMEStorage> storage, IReadOnlyDictionary<ItemKey, long> consumed,
        IReadOnlyDictionary<ItemKey, long> produced, out string reason)
        => TryApply(storage, consumed, produced, out reason, out _);

    public static bool TryApply(List<IMEStorage> storage, IReadOnlyDictionary<ItemKey, long> consumed,
        IReadOnlyDictionary<ItemKey, long> produced, out string reason, out StorageTransactionFailure failure)
    {
        reason = null;
        failure = StorageTransactionFailure.None;
        if (storage == null || storage.Count == 0)
        { reason = "没有连接的存储"; failure = StorageTransactionFailure.NoStorage; return false; }
        var units = storage.DistinctBy(unit => unit.Ledger).ToArray();
        var drafts = new StorageLedger[units.Length];
        foreach (var entry in consumed)
        {
            long left = entry.Value;
            for (int i = 0; i < units.Length && left > 0; i++)
            {
                var ledger = drafts[i] ?? units[i].Ledger;
                if (ledger.GetAmount(entry.Key) == 0) continue;
                drafts[i] ??= ledger.Copy();
                left -= drafts[i].Extract(entry.Key, left);
            }
            if (left != 0)
            { reason = "原料库存已变化，正在重新规划"; failure = StorageTransactionFailure.IngredientsChanged; return false; }
        }
        foreach (var entry in produced)
        {
            long left = entry.Value;
            for (int i = 0; i < units.Length && left > 0; i++)
            {
                if (!units[i].Allows(entry.Key)) continue;
                if (drafts[i] == null)
                {
                    var ledger = units[i].Ledger;
                    if (ledger.Insert(entry.Key, left, simulate: true) == 0) continue;
                    drafts[i] = ledger.Copy();
                }
                left -= drafts[i].Insert(entry.Key, left);
            }
            if (left != 0)
            { reason = "产物空间不足或被分区过滤，请腾出容量后重试"; failure = StorageTransactionFailure.OutputRejected; return false; }
        }
        for (int i = 0; i < units.Length; i++)
            if (drafts[i] != null) units[i].Ledger.SwapContents(drafts[i]);
        return true;
    }
}
