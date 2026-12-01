using AE2ForTerraria.UI;
using Terraria.ModLoader;

namespace AE2ForTerraria.Systems;

public sealed class MEGuideCommand : ModCommand
{
    public override string Command => "meguide";
    public override CommandType Type => CommandType.Chat;
    public override string Description => ModText.Get("GuideCommandDescription", "打开 ME 终端入门，查看设备配方和搭建步骤。");

    public override void Action(CommandCaller caller, string input, string[] args)
    {
        if (args.Length > 0) throw new UsageException();
        UISystem.OpenGuide(GuidePage.Tutorial);
    }
}
