using System.Text.Json;
using AE2ForTerraria.UI;
using AE2ForTerraria.Systems;

namespace AE2ForTerraria.Systems
{
    internal static class ModText
    {
        public static string Culture;
        public static JsonElement Tables;
        public static string Get(string key,string fallback)
        {
            if (!Tables.GetProperty(Culture).TryGetProperty(key,out var t))
                throw new InvalidDataException($"{Culture} is missing {key}");
            return t.GetString();
        }
    }
}
namespace AE2ForTerraria.UI
{
    internal static class Harness
    {
        public static int Main(string[] args)
        {
            using var data = JsonDocument.Parse(File.ReadAllBytes(args[0]));
            ModText.Tables=data.RootElement.GetProperty("tables");
            var seen=new HashSet<BrowserCategoryId>();
            foreach (var row in data.RootElement.GetProperty("rows").EnumerateArray())
            {
                var id=Enum.Parse<BrowserCategoryId>(row[1].GetString());
                if (!seen.Add(id)) throw new Exception("duplicate identity");
                Func<string> hover = () => BrowserCategoryText.Display(id);
                foreach (var (lang,index) in new[]{("en-US",2),("zh-Hans",0),("en-US",2)})
                {
                    ModText.Culture=lang;
                    string actual=hover();
                    if(actual!=row[index].GetString()) throw new Exception($"{id}/{lang}: {actual}");
                }
            }
            if (seen.Count!=Enum.GetValues<BrowserCategoryId>().Length) throw new Exception("incomplete category table");
            return 0;
        }
    }
}
