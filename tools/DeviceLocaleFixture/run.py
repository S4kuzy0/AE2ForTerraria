"""Run actual pure network-device presentation code with offline culture fixtures."""
from pathlib import Path
from itertools import product
import hashlib,json,os,re,shutil,subprocess,tempfile
import hjson
here=Path(__file__).resolve().parent
root=here.parents[1]/"AE2ForTerraria"
tables={c:hjson.loads((root/'Localization'/f'{c}_Mods.AE2ForTerraria.hjson').read_text(encoding='utf-8-sig'))['UI'] for c in ('en-US','zh-Hans')}
# Compare to a frozen semantic oracle (old Chinese UI and explicit reviewed English)
# and assert important authorization/inventory code wasn't altered by localization.
for file, signatures in json.loads((here/'behavior-digests.json').read_text(encoding='utf-8')).items():
    source=(root/'UI'/file).read_text(encoding='utf-8-sig')
    for start,end,expected in signatures:
        lo=source.index(start); hi=source.index(end,lo+len(start))
        got=hashlib.sha256(source[lo:hi].encode()).hexdigest()
        if got!=expected: raise AssertionError(f"behavior segment differs: {file}: {start}")
bridges=[]; collectors=[]
for near,waiting,enabled,manage,recover in product((False,True),repeat=5):
    channel=17
    zh=[
        "当前频道    17 · "+("已连接" if enabled else "已断开"),
        "网络管理    "+("检查中…" if waiting else "可以管理" if manage else "无管理权限"),
        "本地无线桥    "+("检查中…" if waiting else "你可以管理" if recover else "无原网络管理权限"),
        "靠近此无线桥后操作" if not near else "等待服务器检查权限" if waiting else "此无线桥已断开，网络恢复独立" if not enabled else "无法管理合并网络；可断开自己的无线桥" if not manage and recover else "需要网络管理权限" if not manage else "同频道的已启用无线桥会连接网络",
        "切换频道" if enabled else "换频道并连接",
        "断开此无线桥" if enabled else "已断开"]
    en=[
        "Channel: 17 · "+("Connected" if enabled else "Disconnected"),
        "Network management: "+("Checking…" if waiting else "Allowed" if manage else "Not allowed"),
        "Local bridge: "+("Checking…" if waiting else "You have access" if recover else "No access to manage the original network"),
        "Move closer to this bridge" if not near else "Waiting for the server to check access" if waiting else "Bridge disconnected; networks are separate again" if not enabled else "Cannot manage the merged network; you may disconnect your own bridge" if not manage and recover else "Network management permission required" if not manage else "Enabled bridges on the same channel connect their networks",
        "Change channel" if enabled else "Change channel and connect",
        "Disconnect this bridge" if enabled else "Disconnected"]
    bridges.append(dict(channel=channel,enabled=enabled,manage=manage,recover=recover,waiting=waiting,near=near,expected={'en-US':en,'zh-Hans':zh}))
        # Collector input should be echoed verbatim, not parsed or translated by the view.
for enabled,blacklist,(typing,buffer,world,radius,zh_unit,en_unit),count in product(
        (False,True),(False,True),
        [(True,"",False,4.5,"输入|","Enter value|"),(True,"123.45",True,300,"123.45|","123.45|"),
         (True,"输入abc",False,1,"输入abc|","输入abc|"),(False,"",False,1,"1 格","1 tiles"),
         (False,"",False,12.25,"12.25 格","12.25 tiles"),(False,"",False,256,"256 格","256 tiles"),
         (False,"",True,257,"无限","Unlimited")],(0,12)):
    zh=["开关："+("开" if enabled else "关"),"半径："+zh_unit,"模式："+("黑名单" if blacklist else "白名单"),
        "清单 "+str(count)+" 项 · 点物品加入/移出 · "+("名单内不收集" if blacklist else "仅收集名单内")]
    en=["Toggle: "+("ON" if enabled else "OFF"),"Radius: "+en_unit,"Mode: "+("Blacklist" if blacklist else "Whitelist"),
        "Filter: "+str(count)+" entries · Click an item to add/remove · "+("Do not collect listed items" if blacklist else "Collect listed items only")]
    collectors.append(dict(enabled=enabled,blacklist=blacklist,typing=typing,buffer=buffer,world=world,radius=radius,count=count,expected={'en-US':en,'zh-Hans':zh}))
with tempfile.TemporaryDirectory(prefix="ae2-device-text-") as d:
    out=Path(d)
    shutil.copy(here/'Harness.cs',out/'Harness.cs')
    shutil.copy(root/'UI/NetworkDeviceText.cs',out/'NetworkDeviceText.cs')
    (out/'fixture.json').write_text(json.dumps({'tables':tables,'bridges':bridges,'collectors':collectors},ensure_ascii=False),encoding='utf-8')
    (out/'Harness.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net9.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><RestoreSources>$(MSBuildThisFileDirectory)</RestoreSources><NuGetAudit>false</NuGetAudit></PropertyGroup></Project>',encoding='utf-8')
    subprocess.run(['dotnet','run','--project',str(out/'Harness.csproj'),'-c','Release','--',str(out/'fixture.json')],check=True,env={**os.environ,'DOTNET_CLI_TELEMETRY_OPTOUT':'1'})
print(f"Bridge: {len(bridges)} state combinations; collector: {len(collectors)} parameter combinations; {2*(len(bridges)+len(collectors))} localized snapshots.")
