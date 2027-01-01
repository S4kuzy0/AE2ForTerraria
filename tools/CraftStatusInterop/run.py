"""Compile production CPU send/receive methods into a data-only offline fixture harness."""
import base64
import json
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import tempfile
import hjson

here = Path(__file__).resolve().parent
root = here.parents[1] / "AE2ForTerraria"
sysdir = root / "Systems"


def method(file, name):
    # Match one complete method at its declaration's indentation; compile the result.
    lines = (sysdir / file).read_text(encoding="utf-8-sig").expandtabs(4).splitlines()
    pat = re.compile(r"^([ ]*)(?:public|private) static \w+ " + name + r"\(")
    hits = [(i, len(m[1])) for i,s in enumerate(lines) if (m := pat.search(s))]
    if len(hits) != 1:
        raise ValueError(f"expected one {name} in {file}, got {hits}")
    start, indent = hits[0]
    end = next(i for i in range(start+1,len(lines)) if lines[i] == " "*indent+"}")
    return "\n".join(lines[start:end+1])


def text_bytes(value):
    data = value.encode("utf-8"); n=len(data); prefix=bytearray()
    while n>=128:
        prefix.append((n&127)|128); n>>=7
    return bytes(prefix)+bytes([n])+data


def legacy_packet(job_status,cpu_status):
    # Independent golden: v0.29.12 CPU inner payload, *not* the separate transport envelope.
    key = lambda type_:struct.pack("<ii",type_,0)+text_bytes("")
    return (struct.pack("<Bhh?i",213,4,9,False,1)+key(7)+struct.pack("<qq",1,3)
            +text_bytes("玩家自定义")+text_bytes("job-7")+b"\x00"+text_bytes(job_status)+text_bytes(cpu_status)
            +struct.pack("<i??i",0,False,True,1)+key(5)+struct.pack("<q",10))


def main():
    tables={c:hjson.loads((root/"Localization"/f"{c}_Mods.AE2ForTerraria.hjson").read_text(encoding="utf-8-sig"))["UI"] for c in ("en-US","zh-Hans")}
    # Every supported rule receives both stock strings. Compare the actual catalogues, not translated fixtures.
    rules = re.findall(r'"([^"\n]+)" or "([^"\n]+)" => ModText.Get\("([^"]+)",raw\)',(sysdir/"LegacyCraftStatus.cs").read_text(encoding="utf-8-sig"))
    if not rules: raise ValueError("no fixture rules discovered")
    examples=[]
    def case(a,b,ka=None,kb=None):
        rows={c:[tab[ka] if ka else a,tab[kb] if kb else b] for c,tab in tables.items()}
        examples.append(dict(job=a,cpu=b,display=rows,bytes=base64.b64encode(legacy_packet(a,b)).decode("ascii")))
    for zh,en,key in rules:
        # Frozen aliases remain meaningful even if translations change; don't require translation==alias.
        for source in (zh,en): case(source,source,key,key)
    case("已暂停","Queue cleared","CraftPanelPaused","StatusQueueCleared")
    case("","")
    case("MOD: 已暂停 (custom)","缺少：玩家的原料 ×3")
    case("Paused now","idle ")
    case("等待处理"+"界"*150,"玩家：idle")
    cases_bytes=json.dumps({"tables":tables,"examples":examples},ensure_ascii=False)
    methods=[('MENet.Crafting.cs','SendCpu'),('MENet.CraftingSnapshots.cs','ReceiveCpu')]+[('MENet.Serialization.cs',n) for n in ('ReadCount','WriteKey','ReadKey')]
    protocol=(sysdir/'MENet.cs').read_text(encoding='utf-8-sig')
    constants=[]
    for name in ('MessageTag','ProtocolShift','ServerSyncCpu'):
        matches=re.findall(r"(?m)^\s*((?:public|private) const (?:byte|int) "+name+r"\s*=\s*[^;]+;)", protocol)
        if len(matches)!=1: raise ValueError("missing or ambiguous message constant: "+name)
        constants.extend(matches)
    with tempfile.TemporaryDirectory(prefix="ae2-status-wire-") as tmp:
        out=Path(tmp)
        shutil.copy(here/'Harness.cs',out/'Harness.cs')
        shutil.copy(sysdir/'LegacyCraftStatus.cs',out/'LegacyCraftStatus.cs')
        (out/'Methods.cs').write_text('using System.IO;\nusing System.Collections.Generic;\nnamespace AE2ForTerraria.Systems;\ninternal static partial class MENet {\n'+'\n'.join(constants+[method(f,n) for f,n in methods])+'\n}',encoding='utf-8')
        (out/'fixtures.json').write_text(cases_bytes, encoding='utf-8')
        (out/'Harness.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net9.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings><Nullable>disable</Nullable><RestoreSources>$(MSBuildThisFileDirectory)</RestoreSources><NuGetAudit>false</NuGetAudit></PropertyGroup></Project>',encoding='utf-8')
        subprocess.run(['dotnet','run','--project',str(out/'Harness.csproj'),'-c','Release','--',str(out/'fixtures.json')],check=True,env={**os.environ,'DOTNET_CLI_TELEMETRY_OPTOUT':'1'})
    print(f"{len(rules)} exact status rules; {len(examples)} packets; {len(examples)*2} logical client decodes. Synthetic, no game/network/save I/O.")

if __name__=="__main__": main()
