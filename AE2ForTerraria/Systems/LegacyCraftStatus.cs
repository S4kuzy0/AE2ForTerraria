using System;

namespace AE2ForTerraria.Systems;

/// <summary>Presentation-only adapter for 0.29.12's ordinary string status fields.
/// Compare *whole* known stock status messages only: do not parse names, mod text or server-authored messages.
/// Raw packets, mirrors and saved state stay unchanged; mixed old/new clients get the original wire format.</summary>
internal static class LegacyCraftStatus
{
    internal static string Display(string raw) => raw switch
    {
        "已暂停" or "Paused" => ModText.Get("CraftPanelPaused",raw),
        "等待处理" or "Waiting" => ModText.Get("CraftPanelWaiting",raw),
        "空闲" or "idle" => ModText.Get("LabelIdle",raw),
        "没有连接的存储方块(驱动器 / 存储单元)" or "No storage block connected (drive / storage unit)" => ModText.Get("StatusNoNetwork",raw),
        "队列已清空" or "Queue cleared" => ModText.Get("StatusQueueCleared",raw),
        "已清除目标" or "Target cleared" => ModText.Get("StatusTargetCleared",raw),
        "空闲:用物品右键设定目标" or "Idle: right-click with an item to set a target" => ModText.Get("StatusIdleRightClick",raw),
        "队列已暂停" or "Queue paused" => ModText.Get("StatusPaused",raw),
        "你没有这个 ME 网络的权限(找所有者要权限)" or "You do not have permission for this ME network (ask the owner)" => ModText.Get("MsgNoPermission",raw),
        "队列已暂停；任务已保留" or "Queue paused; job retained" => ModText.Get("CraftStateQueueRetained",raw),
        "已加入旧设备队列" or "Queued on the legacy machine" => ModText.Get("CraftStateLegacyQueued",raw),
        "等待连接存储" or "Waiting for storage to connect" => ModText.Get("CraftStateAwaitStorage",raw),
        "等待使用权限" or "Waiting for access permission" => ModText.Get("CraftStateAwaitAccess",raw),
        "等待可用配方" or "Waiting for an available recipe" => ModText.Get("CraftStateAwaitRecipe",raw),
        "规划达到复杂度上限，请拆分任务" or "Planning limit reached; split the job" => ModText.Get("CraftStatePlanLimit",raw),
        "网络已变化，等待重新规划" or "Network changed; waiting to replan" => ModText.Get("CraftStateNetworkChanged",raw),
        "材料已锁定，需要管理权限" or "Materials are locked; management permission required" => ModText.Get("CraftStateMaterialsLocked",raw),
        _ => raw
    };
}
