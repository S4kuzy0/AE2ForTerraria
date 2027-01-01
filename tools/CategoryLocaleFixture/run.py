"""Validate stable item-browser category identities and original predicates offline."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import hjson
here=Path(__file__).resolve().parent
root=here.parents[1]/'AE2ForTerraria'
golden=json.loads((here/'golden.json').read_text(encoding='utf-8'))
words={c:hjson.loads((root/'Localization'/f'{c}_Mods.AE2ForTerraria.hjson').read_text(encoding='utf-8-sig'))['UI'] for c in ('en-US','zh-Hans')}

def sha(text): return hashlib.sha256(text.encode()).hexdigest()
ids={id:zh for zh,id,en,key in golden['rows']}
source=(root/'UI/BrowserCategories.cs').read_text(encoding='utf-8-sig')
construct=re.search(r"(var categories = new List<Category>.*?return _items = categories.ToArray\(\);)",source,re.S)[0]
order=re.findall(r'\b(?:C|Union)\(BrowserCategoryId\.(\w+)',construct)
assert order==golden['order'], "category order or membership changed"
denormalized=re.sub(r'BrowserCategoryId\.(\w+)',lambda m:json.dumps(ids[m[1]],ensure_ascii=False),construct)
assert sha(denormalized)==golden['construct_sha256'], "category predicates or topology changed"
icon_routes=re.search(r"icon = category\.Id switch\s*\{([\s\S]*?)\n\s*_ =>",source)[1]
denormalized_icons=re.sub(r'BrowserCategoryId\.(\w+)',lambda m:json.dumps(ids[m[1]],ensure_ascii=False),icon_routes)
assert sha(denormalized_icons)==golden['icons_sha256'], "representative icons changed"

# UI storage sort order is a persistent integer; localize labels without reordering.
storage=(root/'UI/UIStorageContents.cs').read_text(encoding='utf-8-sig')
menu=re.search(r'UIChoiceMenu.Show\(this,_sortButton,new\[\]\{(.*?)\},\(index,_\)',storage,re.S)[1]
assert re.findall(r'ModText.Get\("([^"]+)"',menu)==['BrowseDefault','BrowseName','LabelQuantity','SortChoicePrefixed']
assert all(key in words[c] for c in words for key in ['BrowseDefault','BrowseName','LabelQuantity','SortChoicePrefixed','BrowseDesc','BrowseAsc','StorageClickHint','StorageLockedWithdraw'])
# Assert that hover labels are deferred, not captured in the old locale in a cached control.
bar=(root/'UI/UIBrowserCategoryBar.cs').read_text(encoding='utf-8-sig')
assert 'Main.hoverItemName = _label();' in bar and 'Func<string> _label' in bar

# Compile the actual presentation mapping, not a second handwritten implementation. Localized data is real; game runtime is absent.
fixtures={'tables':words,'rows':golden['rows']}
with tempfile.TemporaryDirectory(prefix='ae2-category-label-') as d:
    p=Path(d)
    shutil.copy(root/'UI/BrowserCategoryText.cs',p/'BrowserCategoryText.cs')
    shutil.copy(here/'Harness.cs',p/'Harness.cs')
    (p/'fixture.json').write_text(json.dumps(fixtures,ensure_ascii=False),encoding='utf-8')
    (p/'Harness.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net9.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>disable</Nullable><RestoreSources>$(MSBuildThisFileDirectory)</RestoreSources><NuGetAudit>false</NuGetAudit></PropertyGroup></Project>',encoding='utf-8')
    subprocess.run(['dotnet','run','--project',str(p/'Harness.csproj'),'-c','Release','--',str(p/'fixture.json')],check=True,env={**os.environ,'DOTNET_CLI_TELEMETRY_OPTOUT':'1'})
print(f"{len(order)} category nodes, 12 unchanged icon routes, {len(ids)} stable identities / {2*len(ids)} localized labels / {3*len(ids)} language-switch reads; 4 storage sort choices unchanged.")
