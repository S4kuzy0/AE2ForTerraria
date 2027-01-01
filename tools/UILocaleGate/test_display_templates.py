"""Compile actual selected UI format expressions against deterministic data-only fixtures."""
import json,re,shutil,subprocess,tempfile
from pathlib import Path
import hjson
here=Path(__file__).resolve().parent
root=here.parents[1]/"AE2ForTerraria"
tables={culture:hjson.loads((root/"Localization"/f"{culture}_Mods.AE2ForTerraria.hjson").read_text(encoding="utf-8-sig"))["UI"] for culture in ("en-US","zh-Hans")}
for culture,table in tables.items():
    for key in ("HintPartition","HintLockedList","TipFromMod","TipStored","HelpBody"):
        if not table.get(key): raise ValueError(f"{culture} missing {key}")
    if set(re.findall(r"\{\d+\}",table["HelpBody"]))!={"{0}","{1}","{2}","{3}"}:
        raise ValueError(f"{culture} help binding placeholders")
# Balanced parenthesis extraction from the *real* display expressions, not hand-written copies.
def expr(file,key):
    s=(root/"UI"/file).read_text(encoding="utf-8-sig")
    mark='ModText.Format("'+key+'"'
    if s.count(mark)!=1: raise ValueError("ambiguous/missing "+key)
    i=s.index(mark); j=s.index("(",i); depth=0; quote=False; escaped=False
    for end in range(j,len(s)):
        c=s[end]
        if quote:
            if escaped: escaped=False
            elif c=="\\": escaped=True
            elif c=='"':quote=False
            continue
        if c=='"': quote=True
        elif c=='(': depth+=1
        elif c==')':
            depth-=1
            if depth==0:return s[i:end+1]
    raise ValueError("unterminated "+key)
pairs=[
 ("CraftingCpuUIState.cs","CraftPanelPage","第 2/5 页","Page 2/5"),
 ("DriveUIState.cs","DriveTypeCount","12 / 40 类","12 / 40 types"),
 ("DriveUIState.cs","DriveItemsStored","已存 2345 件物品","Stored: 2345 items"),
 ("DriveUIState.cs","DriveCapacityDetail","类别：12 / 40\n每种物品最多：9000\n不按物品总数消耗容量","Types: 12 / 40\nMaximum per type: 9000\nCapacity is not consumed by the total item count"),
 ("UIRecipePanel.cs","RecipeNewCraft","本次新增合成 99 件 · 已有库存保留","Craft 99 more · Existing stock is retained"),
 ("UIRecipePanel.cs","RecipeOutputLine","产出 / 余料: 外部模组 Item ×7","Output / leftovers: 外部模组 Item ×7"),
]
expressions=",\n".join(expr(file,key) for file,key,_,_ in pairs)
csharp='''using System.Text.Json;
using System.Globalization;
class Ledger { public long StoredTypeCount=12,MaxTypes=40,StoredTotalAmount=2345,MaxAmountPerType=9000; }
class UIFormat { public static string Count(long x)=>x.ToString(CultureInfo.InvariantCulture); public static string Exact(long x)=>x.ToString(CultureInfo.InvariantCulture); }
class UIItemNames { public static string Display(string key)=>key; }
class ModText {
    internal static JsonElement Table;
    internal static string Format(string key,string fallback, params object[] args) => string.Format(Table.GetProperty(key).GetString(),args);
}
class Program {
    static int Main(string[] args) {
        using var d=JsonDocument.Parse(File.ReadAllBytes(args[0]));
        int _page=1,pages=5,_quantity=99;
        var ledger=new Ledger(); var output=(Key:"外部模组 Item", Value:7);
        foreach(var c in new[]{"en-US","zh-Hans"}) {
            ModText.Table=d.RootElement.GetProperty("tables").GetProperty(c);
            string[] got={
''' + expressions + '''
            };
            var want=d.RootElement.GetProperty("expected").GetProperty(c).EnumerateArray().Select(x=>x.GetString()).ToArray();
            if (!want.SequenceEqual(got)) throw new Exception(c+": "+JsonSerializer.Serialize(got));
        }
        return 0;
    }
}'''
with tempfile.TemporaryDirectory(prefix="ae2-display-templates-") as d:
    out=Path(d)
    (out/'Harness.cs').write_text(csharp,encoding='utf-8')
    (out/'Harness.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net9.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings><RestoreSources>$(MSBuildThisFileDirectory)</RestoreSources><NuGetAudit>false</NuGetAudit></PropertyGroup></Project>',encoding='utf-8')
    (out/'fixture.json').write_text(json.dumps(dict(tables=tables,expected={'en-US':[x[3] for x in pairs],'zh-Hans':[x[2] for x in pairs]}),ensure_ascii=False),encoding='utf-8')
    subprocess.run(['dotnet','run','--project',str(out/'Harness.csproj'),'-c','Release','--',str(out/'fixture.json')],check=True)
print(f"{len(pairs)} real UI format expressions / {2*len(pairs)} localized outputs; existing help/partition/tooltip keys present.")
