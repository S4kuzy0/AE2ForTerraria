using System;
using System.Linq;
using AE2ForTerraria.UI;
using Terraria;
using Terraria.GameContent.Bestiary;
using Terraria.ID;

namespace AE2ForTerraria.Systems;

internal static class BestiaryRegression
{
    internal static void Run(Action<bool, string> check)
    {
        using var world = new RegressionWorld();
        var original = Main.BestiaryTracker;
        var view = new BestiaryView();
        bool RefreshView()
        {
            for (int tick = 0; tick < 5000; tick++)
                if (view.Advance() && view.Ready) return true;
            return false;
        }

        try
        {
            Main.BestiaryTracker = new BestiaryUnlocksTracker();
            check(NpcBestiary.Read(NPCID.Guide) == BestiaryStatus.Unknown, "menu has no active bestiary");
            Main.gameMenu = false;
            var town = ContentSamples.NpcsByNetId[NPCID.Guide];
            var critter = ContentSamples.NpcsByNetId[NPCID.Squirrel];
            var enemy = ContentSamples.NpcsByNetId[NPCID.Zombie];
            int[] types = { town.type, critter.type, enemy.type };
            check(NpcBestiary.Read(0) == BestiaryStatus.Unknown && NpcBestiary.Read(int.MaxValue) == BestiaryStatus.Unknown,
                "invalid entries are not treated as unseen");
            check(types.All(t => NpcBestiary.Read(t) == BestiaryStatus.Unrecorded), "new tracker starts with no records");
            check(RefreshView() && types.All(t => view.Matches(t, BestiaryStatus.Unrecorded)
                && !view.Matches(t, BestiaryStatus.Recorded) && !view.Matches(t, BestiaryStatus.Unknown)),
                "bestiary snapshot publishes disjoint, complete results");

            Main.BestiaryTracker.Chats.RegisterChatStartWith(town);
            check(NpcBestiary.Read(town.type) == BestiaryStatus.Recorded && Main.BestiaryTracker.Kills.GetKillCount(town) == 0,
                "town NPC chat counts without a kill");
            Main.BestiaryTracker.Sights.RegisterWasNearby(critter);
            check(NpcBestiary.Read(critter.type) == BestiaryStatus.Recorded && Main.BestiaryTracker.Kills.GetKillCount(critter) == 0,
                "critter sighting counts without a kill");
            check(NpcBestiary.Read(enemy.type) == BestiaryStatus.Unrecorded, "unrelated kills do not leak into the view");
            Main.BestiaryTracker.Kills.RegisterKill(enemy);
            check(NpcBestiary.Read(enemy.type) == BestiaryStatus.Recorded
                && NpcBestiary.Describe(enemy.type).Contains("1"), "first enemy kill shows the bestiary record and count");
            check(RefreshView() && types.All(t => view.Matches(t, BestiaryStatus.Recorded)),
                "open browser refreshes changed records");
            check(types.All(t => WikiGuidance.Npc(t).Any(r => r.Text == NpcBestiary.Describe(t))),
                "wiki and catalogue use the same bestiary records");
            Main.BestiaryTracker = new BestiaryUnlocksTracker();
            view.Advance();
            check(!view.Matches(town.type, BestiaryStatus.Recorded) && (view.Ready || RefreshView())
                && types.All(t => view.Matches(t, BestiaryStatus.Unrecorded)), "switching trackers removes the previous world's progress");
            view.Reset();
            check(!view.Ready && !view.Matches(town.type, BestiaryStatus.Unrecorded), "inactive filters release their snapshot");
        }
        finally
        {
            Main.gameMenu = true;
            Main.BestiaryTracker = original;
        }
    }
}
