using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Content.Items;
using AE2ForTerraria.Content.Tiles;
using AE2ForTerraria.Core;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace AE2ForTerraria.UI;

internal static class TerminalGuide
{
    // The authorized multiplayer inventory snapshot contains stock, not a complete device list.
    private static bool HasLocalTopology => Main.netMode != NetmodeID.MultiplayerClient;

    private static GuideRow StorageConnection()
    {
        if (!HasLocalTopology)
        {
            if (UISystem.ActiveNetworkContents?.Any(entry => entry.Value > 0) == true)
                return new(ModText.Get("HelpRemoteConnected", "存储连接：已从服务器读到库存。设备数量与容量请到设备处核对。"), Link: GuideLink.Network, Satisfied: true);
            return new(ModText.Get("HelpRemoteEmpty", "存储连接待检查：当前库存为空，设备数量与容量请到设备处核对。"), Link: GuideLink.Network);
        }
        int count = UISystem.ActiveNetwork?.Count ?? 0;
        return new(count > 0 ? ModText.Format("HelpStorageCount", "已连接 {0} 个存储设备", count) : ModText.Get("HelpDisconnected", "存储未连接：将终端与驱动器相邻放置或用电缆连通。"),
            Link: GuideLink.Network, Satisfied: count > 0);
    }

    internal static List<GuideRow> Storage()
    {
        var rows = new List<GuideRow> { new(ModText.Get("HelpStorage", "存取失败 · 逐项排查"), Heading: true) };
        bool open = PinnedInventory.HasOpenTerminal;
        if (!open)
        {
            rows.Add(new(ModText.Get("HelpOpenStorage", "先打开要检查的终端，再点状态文字进入这里；当前没有正在读取的终端。")));
            rows.Add(new(ModText.Get("HelpViewNetwork", "查看网络与设备"), Link: GuideLink.Network));
            rows.Add(new(ModText.Get("HelpStart", "查看第一个终端教程"), Link: GuideLink.Tutorial)); return rows;
        }
        rows.Add(new(ModText.Get("HelpRead", "网络读取：") + (UISystem.TerminalReadable ? ModText.Get("HelpReady", "已就绪") : UISystem.TerminalAccessStatus), Satisfied: UISystem.TerminalReadable));
        if (!UISystem.TerminalReadable) return rows;
        rows.Add(new(ModText.Get("HelpAccess", "存取权限：") + (UISystem.TerminalCanUse ? ModText.Get("HelpCanUse", "允许使用") : ModText.Get("HelpGrant", "需要网络所有者授予使用权限")), Satisfied: UISystem.TerminalCanUse));
        rows.Add(StorageConnection());
        var storage = HasLocalTopology ? UISystem.ActiveNetwork : null;
        if (storage != null)
            foreach (var unit in storage)
            {
                var ledger = unit.Ledger;
                rows.Add(new(ModText.Format("HelpSlots", "类别占用 {0} / {1}", ledger.StoredTypeCount, UIFormat.Count(ledger.MaxTypes))
                    + (ledger.StoredTypeCount >= ledger.MaxTypes ? ModText.Get("HelpFull", "：新增类别需扩容；已有类别仍需检查数量额度和其他限制") : ModText.Get("HelpSpace", "：仍有类别位")),
                    Link: GuideLink.Network, Satisfied: ledger.StoredTypeCount < ledger.MaxTypes));
                if (ledger.MaxBytes != long.MaxValue)
                    rows.Add(new(ModText.Format("HelpBytes", "字节占用 {0} / {1} · 还需满足字节额度", UIFormat.Count(ledger.UsedBytes), UIFormat.Count(ledger.MaxBytes)), Link: GuideLink.Network, Satisfied: ledger.UsedBytes < ledger.MaxBytes));
            }
        if (Main.mouseItem is { IsAir: false } item && Main.netMode != NetmodeID.MultiplayerClient)
            rows.Add(new(ModText.Get("HelpPreview", "手持物品预检：") + StorageOperations.PreviewDeposit(storage, item).Message));
        rows.Add(new(ModText.Get("HelpFilters", "过滤：检查驱动器 / 存储设备的黑白名单；物品未通过过滤时，空余容量也不能接收。")));
        rows.Add(new(ModText.Get("HelpLocks", "锁定：被锁定的材料不能由普通使用者取出或用于自动制作，请由管理者检查。")));
        rows.Add(new(ModText.Get("HelpLocate", "打开网络概览，定位驱动器、容量和权限"), Link: GuideLink.Network));
        rows.Add(new(ModText.Get("HelpAddDisk", "右键实际驱动器可继续加盘；盘只提供容量，物品仍保存在驱动器中。")));
        rows.Add(WikiGuidance.ItemLink(ModContent.ItemType<MEDiskDrive>(), ModText.Get("HelpExpand", "扩容设备：")));
        rows.Add(new(ModText.Get("HelpBasics", "查看终端入门"), Link: GuideLink.Tutorial)); return rows;
    }

    internal static List<GuideRow> Tutorial()
    {
        bool open = PinnedInventory.HasOpenTerminal;
        bool readable = open && UISystem.TerminalReadable;
        var connection = readable ? StorageConnection()
            : new GuideRow(open ? UISystem.TerminalAccessStatus : ModText.Get("HelpOpen", "待检查：请打开准备使用的终端。"), Link: GuideLink.Storage);
        bool? diskInstalled = readable && HasLocalTopology
            ? UISystem.ActiveNetwork?.OfType<MEDiskDriveEntity>().Any(d => d.Disks.Any(i => i?.ModItem is MEStorageDisk && !i.IsAir)) == true : null;
        var terminal = readable ? UISystem.ActiveCraftingTerminal : null;
        bool? stationInstalled = terminal?.ConnectedStations().Any(i => i != null && WikiGuidance.Loaded(i.type) && i.createTile >= 0);
        if (!HasLocalTopology && stationInstalled != true) stationInstalled = null;
        var rows = new List<GuideRow> { new(ModText.Get("HelpFirst", "第一个终端 · 跟着做"), Heading: true),
            new(ModText.Get("HelpLive", "可以边玩边打开本页。状态反映当前打开的终端；关闭终端后显示待检查，不会冒充已完成。")),
            new(ModText.Get("HelpPrepare", "准备：电缆、驱动器、磁盘、终端"), Heading: true) };
        foreach (int type in new[] { ModContent.ItemType<MECable>(), ModContent.ItemType<MEDiskDrive>(),
            ModContent.ItemType<MEDisk1K>(), ModContent.ItemType<MECraftingTerminal>() })
            rows.Add(WikiGuidance.ItemLink(type, ModText.Get("HelpFind", "查看当前配方与获取方法：")));
        rows.Add(new(ModText.Get("HelpConnect", "第一步：放置并连接"), Heading: true, Satisfied: connection.Satisfied));
        rows.Add(new(ModText.Get("HelpCable", "把驱动器与终端相邻放置，或用连续电缆连接。右键终端，确认读取到存储设备。")));
        rows.Add(new(ModText.Get("HelpDiagram", "连接示意：驱动器 — 电缆 — 终端。可直接相邻；本模组不要求另接 MC 的电力或频道设备。")));
        rows.Add(connection with { Link = GuideLink.Storage });
        rows.Add(new(ModText.Get("HelpInstall", "第二步：给驱动器装盘"), Heading: true, Satisfied: diskInstalled));
        rows.Add(new(ModText.Get("HelpDisk", "右键驱动器，将磁盘放入槽位。换盘前检查剩余容量；物品存在驱动器中，盘只增加容量。")));
        if (readable && !HasLocalTopology) rows.Add(new(ModText.Get("HelpCheckDisk", "装盘状态待检查：请右键驱动器查看磁盘槽。")));
        rows.Add(new(ModText.Get("HelpConnection", "查看连接与容量"), Link: GuideLink.Storage));
        rows.Add(new(ModText.Get("HelpDeposit", "第三步：存入一些材料"), Heading: true, Satisfied: readable ? UISystem.ActiveNetworkContents?.Any(p => p.Value > 0) : null));
        rows.Add(new(ModText.Get("HelpShift", "打开终端，Shift＋左键背包物品存入；也可手持物品点击终端目录。目录左键拿起，放回背包。")));
        rows.Add(new(ModText.Get("HelpPlace", "第四步：安装工作站"), Heading: true, Satisfied: stationInstalled));
        rows.Add(new(ModText.Get("HelpStation", "将工作台、熔炉等物品放进终端工作站槽；所需工作站随配方变化，查看配方检查页确认。")));
        rows.Add(WikiGuidance.ItemLink(ItemID.WorkBench, ModText.Get("HelpBench", "从工作台开始：")));
        rows.Add(new(ModText.Get("HelpCraft", "第五步：检查并制作"), Heading: true));
        rows.Add(new(ModText.Get("HelpInspect", "鼠标悬停物品按 R 打开详情，选择数量。点击制作状态可查看缺料、工作站和环境；满足后再下单。")));
        rows.Add(new(ModText.Get("HelpPractice", "练习：检查当前火把配方"), ItemID.Torch, Link: GuideLink.Recipe));
        rows.Add(new(ModText.Get("HelpTake", "第六步：确认产出并取用"), Heading: true));
        rows.Add(new(ModText.Get("HelpResult", "查看合成完成提示与终端中的新增产物；左键拿到鼠标，再放入背包。材料不够时，Alt＋左键收藏目标，打开“下一步”继续准备。")));
        rows.Add(new(ModText.Get("HelpProblems", "遇到问题：检查容量、过滤和权限"), Link: GuideLink.Storage));
        return rows;
    }
}
