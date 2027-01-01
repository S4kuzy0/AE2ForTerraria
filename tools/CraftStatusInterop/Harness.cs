using System.Text.Json;
using AE2ForTerraria.Systems;
namespace Terraria.ModLoader {
    internal static class ItemLoader { public const int ItemCount=5530; }
    internal static class PrefixLoader { public const int PrefixCount=128; }
}
namespace AE2ForTerraria.Systems {
    internal readonly record struct Point16(short X,short Y);
    internal readonly record struct ItemKey(int Type,int Prefix=0,int Variant=0,string Data=null) { public bool IsAir=>Type<=0; }
    internal class TileEntity {
        internal static Dictionary<Point16,TileEntity> ByPosition=new();
        internal Point16 Position;
    }
    internal class MECraftingCpuEntity:TileEntity {
        public class Job { public ItemKey Key; public long Remaining,Total; public string RequestedBy,Id,LastStatus; public bool Paused; }
        public class KeepEntry { public ItemKey Key; public long Target; }
        public readonly List<Job> Jobs=new(); public readonly List<KeepEntry> Keep=new();
        public string LastStatus; public Job ActiveJob; public bool Paused,OutputToInventory;
    }
    internal class MECraftingTerminalEntity:MECraftingCpuEntity {}
    internal static class UISystem {internal static MECraftingCpuEntity ActiveCraftingCpu=>null; internal static void SetRemoteTerminalPosition(Point16 p) {throw new Exception("not terminal fixture");}}
    internal static class ModText {
        internal static JsonElement Words; internal static string Culture;
        public static string Get(string key,string fallback)=>Words.GetProperty(Culture).GetProperty(key).GetString();
    }
    internal static partial class MENet {
        // Transport and world access are stubs; actual inner-payload producer / consumer and key/count codecs are compiled from the repo.
        // The message constants are taken from the same production source as the sender.
        private static bool IsServer=>true;
        private static byte[] packet; private static MECraftingCpuEntity mirror;
        private static void SendAuthorizedPayload(byte[] bytes,Point16 p,int to,int ignore)=>packet=bytes;
        private static MECraftingCpuEntity GetCpuMirror(Point16 p,bool terminal)=>mirror;
        private static void Check(bool b,string label) {if(!b) throw new InvalidOperationException(label);}
        public static int Main(string[] args) {
            using var fixtures=JsonDocument.Parse(File.ReadAllBytes(args[0]));
            ModText.Words=fixtures.RootElement.GetProperty("tables");
            foreach(var row in fixtures.RootElement.GetProperty("examples").EnumerateArray()) {
                string job=row.GetProperty("job").GetString(), cpu=row.GetProperty("cpu").GetString();
                var p=new Point16(4,9);
                var server=new MECraftingCpuEntity{Position=p,OutputToInventory=true,LastStatus=cpu};
                var j=new MECraftingCpuEntity.Job{Key=new(7),Remaining=1,Total=3,RequestedBy="玩家自定义",Id="job-7",LastStatus=job};
                server.Jobs.Add(j);server.ActiveJob=j;server.Keep.Add(new(){Key=new(5),Target=10});
                TileEntity.ByPosition[p]=server;
                SendCpu(p);
                Check(packet.SequenceEqual(row.GetProperty("bytes").GetBytesFromBase64()),"legacy bytes changed");
                foreach(string c in new[]{"en-US","zh-Hans"}) {
                    ModText.Culture=c;mirror=new();
                    using var stream=new MemoryStream(packet);using var r=new BinaryReader(stream);
                    Check(r.ReadByte()==213 && new Point16(r.ReadInt16(),r.ReadInt16())==p,"inner header");
                    ReceiveCpu(p,r);
                    Check(stream.Position==stream.Length,"trailing bytes");
                    Check(mirror.Jobs.Count==1 && mirror.ActiveJob==mirror.Jobs[0] && mirror.Keep.Single().Key.Type==5 && mirror.Keep[0].Target==10 && !mirror.Paused && mirror.OutputToInventory,"post-status framing");
                    var received=mirror.Jobs[0];
                    Check(received.LastStatus==job && mirror.LastStatus==cpu && received.RequestedBy==j.RequestedBy && received.Id==j.Id && received.Key.Type==7 && received.Remaining==1 && received.Total==3 && !received.Paused,"raw mirror changed");
                    var ex=row.GetProperty("display").GetProperty(c);
                    Check(LegacyCraftStatus.Display(received.LastStatus)==ex[0].GetString() && LegacyCraftStatus.Display(mirror.LastStatus)==ex[1].GetString(),"display: "+c+" "+job);
                }
            }
            Check(LegacyCraftStatus.Display(null)==null,"null preserved");
            return 0;
        }
    }
}
