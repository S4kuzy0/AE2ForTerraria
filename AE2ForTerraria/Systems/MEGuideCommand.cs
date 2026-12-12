using AE2ForTerraria.UI;
using Terraria.ModLoader;

namespace AE2ForTerraria.Systems;

public sealed class MEGuideCommand : ModCommand
{
    public override string Command => "meguide";
    public override CommandType Type => CommandType.Chat;
    public override string Usage => "/meguide [boss]";
    public override string Description => ModText.Get("GuideCommandDescription", "打开终端入门。输入 /meguide boss 查看 Boss 备战。");

    public override void Action(CommandCaller caller, string input, string[] args)
    {
        if (args.Length == 0) UISystem.OpenGuide(GuidePage.Tutorial);
        else if (args.Length == 1 && args[0] == "boss") UISystem.OpenGuide(GuidePage.BossPrep);
        else throw new UsageException();
    }
}
