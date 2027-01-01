using System.Globalization;
using AE2ForTerraria.Systems;

namespace AE2ForTerraria.UI;

/// <summary>Pure presentation of device state; no inventory, network, permission or saved-data actions.</summary>
internal static class NetworkDeviceText
{
    internal readonly record struct BridgeLabels(string Channel, string Network, string Original, string Feedback, string Cycle, string Disconnect);

    internal static string BridgeDisconnected() => ModText.Get("BridgeDisconnected","此无线桥已断开，网络恢复独立");

    internal static BridgeLabels Bridge(int channel, bool enabled, bool manage, bool recover, bool waiting, bool near)
    {
        var link = enabled ? ModText.Get("BridgeConnectedShort","已连接") : ModText.Get("BridgeDisconnectedShort","已断开");
        var pending = ModText.Get("BridgeWaitingCheck","检查中…");
        string status = !near ? ModText.Get("BridgeNear","靠近此无线桥后操作") : waiting ? ModText.Get("BridgeServerWaiting","等待服务器检查权限")
            : !enabled ? BridgeDisconnected() : !manage && recover ? ModText.Get("BridgeCanDisconnectOwn","无法管理合并网络；可断开自己的无线桥")
            : !manage ? ModText.Get("CraftPanelNeedManage","需要网络管理权限") : ModText.Get("BridgeChannelHint","同频道的已启用无线桥会连接网络");
        return new(
            ModText.Format("BridgeChannel","当前频道    {0} · {1}",channel,link),
            ModText.Format("BridgeManageLabel","网络管理    {0}",waiting ? pending : manage ? ModText.Get("BridgeCanManage","可以管理") : ModText.Get("BridgeNoManage","无管理权限")),
            ModText.Format("BridgeLocalLabel","本地无线桥    {0}",waiting ? pending : recover ? ModText.Get("BridgeCanRecover","你可以管理") : ModText.Get("BridgeNoOriginal","无原网络管理权限")),
            status,
            enabled ? ModText.Get("BridgeCycle","切换频道") : ModText.Get("BridgeReconnect","换频道并连接"),
            enabled ? ModText.Get("BridgeDisconnect","断开此无线桥") : link);
    }

    internal static string CollectorEnabled(bool enabled) =>
        ModText.Format("CollectorEnableLabel","开关：{0}",enabled ? ModText.Get("StatusCollectorOn","开") : ModText.Get("StatusCollectorOff","关"));

    internal static string CollectorRadius(bool typing,string buffer,bool world,float radius)
    {
        string text = typing ? (buffer.Length == 0 ? ModText.Get("CollectorRadiusInput","输入") : buffer) + "|"
            : world ? ModText.Get("CollectorUnlimited","无限") : ModText.Format("CollectorRadiusUnits","{0} 格",radius.ToString("0.##",CultureInfo.InvariantCulture));
        return ModText.Format("CollectorRadiusLabel","半径：{0}",text);
    }

    internal static string CollectorMode(bool blacklist) =>
        ModText.Format("CollectorModeLabel","模式：{0}",blacklist ? ModText.Get("CollectorBlacklist","黑名单") : ModText.Get("CollectorWhitelist","白名单"));

    internal static string CollectorFilter(int count,bool blacklist) => ModText.Format("CollectorListLabel","清单 {0} 项 · 点物品加入/移出 · {1}",
        count,blacklist ? ModText.Get("CollectorBlacklistHint","名单内不收集") : ModText.Get("CollectorWhitelistHint","仅收集名单内"));
}
