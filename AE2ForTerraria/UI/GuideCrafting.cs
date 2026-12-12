using AE2ForTerraria.Core;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.ID;

namespace AE2ForTerraria.UI;

internal static class GuideCrafting
{
    internal static bool Available => PinnedInventory.HasOpenTerminal
        && UISystem.ActiveTerminalViewMode == TerminalViewMode.Craft && UISystem.ActiveCraftingTerminal != null
        && UISystem.TerminalCanUse && UISystem.TerminalPolicyReady && UISystem.ActiveNetworkContents != null;

    internal static long Missing(int type, long target) => Available
        ? CraftingGoal.Missing(type, target, UISystem.ActiveNetworkContents, UISystem.GetCraftingHosts()) : target;

    internal static GuideRow Action(int type, long target, string recipeSignature = null)
    {
        if (!Available || target < 1 || !WikiGuidance.Loaded(type)) return null;
        var recipe = BrowserContent.ExactRecipe(type, recipeSignature);
        if (recipe == null) return null;
        long missing = Missing(type, target);
        if (missing == 0) return null;
        return new GuideRow(ModText.Format("GuideCraftAction", "为网络制作 {0} ×{1}（补至 {2}）",
            Lang.GetItemNameValue(type), UIFormat.Count(missing), UIFormat.Count(target)), type, Link: GuideLink.CraftGoal,
            Quantity: target, Recipe: BrowserContent.RecipeKey(recipe), Terminal: UISystem.ActiveTerminalPos);
    }

    internal static bool Submit(GuideRow row)
    {
        if (row.Link != GuideLink.CraftGoal || !Available || row.Terminal != UISystem.ActiveTerminalPos
            || row.Quantity <= 0 || string.IsNullOrEmpty(row.Recipe))
        {
            UIStatus.Toast(ModText.Get("GuideCraftTerminal", "请打开有使用权限的合成终端。"));
            return false;
        }
        var recipe = BrowserContent.ExactRecipe(row.Item, row.Recipe);
        if (recipe == null)
        {
            UIStatus.Toast(ModText.Get("GuideCraftChanged", "库存、订单或配方已变化，请重新检查。"));
            return false;
        }
        UISystem.RefreshNetwork();
        long missing = Missing(row.Item, row.Quantity);
        if (missing == 0)
        {
            UIStatus.Toast(ModText.Get("GuideCraftCovered", "网络库存和已有入库订单已足够。"));
            return true;
        }
        // The server independently checks its live stock and exact recipe before moving anything.
        if (Main.netMode == NetmodeID.MultiplayerClient)
        {
            if (!TerminalCraftingCacheSystem.Current.Plan(ItemKey.Crafted(row.Item), missing, recipe).FullySatisfied) return false;
            MENet.OrderGoal(UISystem.ActiveTerminalPos, row.Item, row.Quantity, row.Recipe);
            UIStatus.Toast(ModText.Get("GuideCraftSent", "已请求服务器按当前配方补齐网络库存。"));
            return true;
        }
        bool success = TerminalCraftingExecutor.SubmitGoal(UISystem.ActiveTerminalPos, new CraftingGoal(recipe, row.Quantity),
            Main.LocalPlayer.name, out string status, out _);
        UIStatus.Toast(status);
        UISystem.RefreshNetwork();
        return success;
    }
}
