using System.Globalization;
using System.Text.Json;
using AE2ForTerraria.Systems;
using AE2ForTerraria.UI;

namespace AE2ForTerraria.Systems
{
    internal static class ModText
    {
        internal static string Culture;
        internal static JsonElement Tables;
        internal static string Get(string key,string fallback)=>Tables.GetProperty(Culture).GetProperty(key).GetString();
        internal static string Format(string key,string fallback,params object[] args)=>string.Format(Get(key,fallback),args);
    }
}
namespace AE2ForTerraria.UI
{
    internal static class Harness
    {
        private static void Check(JsonElement row,string[] got,string culture)
        {
            var expected=row.GetProperty("expected").GetProperty(culture).EnumerateArray().Select(v=>v.GetString()).ToArray();
            if(!got.SequenceEqual(expected)) throw new Exception(culture+": "+row+" actual "+JsonSerializer.Serialize(got));
        }
        public static int Main(string[] args)
        {
            using var doc=JsonDocument.Parse(File.ReadAllBytes(args[0]));
            ModText.Tables=doc.RootElement.GetProperty("tables");
            foreach(string c in new[]{"en-US","zh-Hans"})
            {
                ModText.Culture=c;
                // Using fr-FR's comma decimal convention proves that collector radius stays invariant.
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("fr-FR");
                foreach(var row in doc.RootElement.GetProperty("bridges").EnumerateArray())
                {
                    bool B(string k)=>row.GetProperty(k).GetBoolean();
                    var b=NetworkDeviceText.Bridge(row.GetProperty("channel").GetInt32(),B("enabled"),B("manage"),B("recover"),B("waiting"),B("near"));
                    Check(row,[b.Channel,b.Network,b.Original,b.Feedback,b.Cycle,b.Disconnect],c);
                }
                foreach(var row in doc.RootElement.GetProperty("collectors").EnumerateArray())
                {
                    bool B(string k)=>row.GetProperty(k).GetBoolean();
                    Check(row,[
                        NetworkDeviceText.CollectorEnabled(B("enabled")),
                        NetworkDeviceText.CollectorRadius(B("typing"),row.GetProperty("buffer").GetString(),B("world"),row.GetProperty("radius").GetSingle()),
                        NetworkDeviceText.CollectorMode(B("blacklist")),
                        NetworkDeviceText.CollectorFilter(row.GetProperty("count").GetInt32(),B("blacklist"))],c);
                }
            }
            return 0;
        }
    }
}
