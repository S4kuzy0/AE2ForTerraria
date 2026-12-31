#!/usr/bin/env python3
"""Non-launching AE2 GUI and multiplayer evidence gate. Explicit disposable workspace; no credentials or user saves."""
import argparse, hashlib, json, re, shutil, subprocess, sys, time
from pathlib import Path

ROOT=Path(__file__).resolve().parent
VERSION="0.29.7"
SUPPORTED_TEST_VERSIONS=("0.29.7","0.29.8","0.29.12")
CASES={
  "zh-Hans": ["help_command","wiki_sources_expand_back","recipe_substitute_back","npc_bestiary_filter",
              "long_wrapped_text_and_scroll","boss_class_stage_page","terminal_sort_and_range"],
  "en-US": ["help_command","wiki_sources_expand_back","recipe_substitute_back","npc_bestiary_filter",
            "long_wrapped_text_and_scroll","boss_class_stage_page","terminal_sort_and_range"]
}
# Separate fixtures; no crafting, chest/bank, other collectors or monster drops.
# tuples: (server network count, A inventory, B inventory, ground, active)
MULTI={
    "concurrent": {
        "initial":(10,7,8,0,False),
        "pending":(10,7,8,0,True),
        "settled":(20,0,0,5,True),
        "restored":(20,0,0,5,False)
    },
    "revoke": {
        "initial":(10,5,0,0,False),
        "pending":(10,5,0,0,True),
        "revoked":(10,5,0,0,False),
        "late_drop":(10,0,0,5,False),
        "reconnect":(10,0,0,5,False)
    },
    "disconnect": {
        "initial":(10,5,0,0,False),
        "pending":(10,5,0,0,True),
        "departed":(10,5,0,0,False),
        "late_drop":(10,0,0,5,False),
        "reconnect":(10,0,0,5,False)
    }
}
LANES=("ui-zh","ui-en","server","client-a","client-b")
COUNTS=("net","a","b","ground","active")
def require(condition, message):
    if not condition: raise ValueError(message)
def read_json(p):
    return json.loads(p.read_text(encoding="utf-8-sig"))
def put(p, obj):
    p.write_text(json.dumps(obj,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
def sha(p):
    h=hashlib.sha256()
    with p.open("rb") as f:
        for block in iter(lambda:f.read(1024*1024), b""): h.update(block)
    return h.hexdigest()
def inside(base,path):
    """No symlink/reparse traversal, even within the kit."""
    root=Path(base).absolute()
    current=Path(path).absolute()
    try: rel=current.relative_to(root)
    except ValueError: raise ValueError(f"path outside authorized kit: {current.name}")
    require(".." not in rel.parts,"parent traversal forbidden")
    for candidate in [*reversed(root.parents),root,*[root.joinpath(*rel.parts[:i]) for i in range(1,len(rel.parts)+1)]]:
        if candidate.exists() or candidate.is_symlink():
            st = candidate.lstat()
            require(not candidate.is_symlink() and not (getattr(st,"st_file_attributes",0)&0x400),
                    f"link/junction forbidden: {candidate.name}")
    return current
def tag(value):
    require(re.fullmatch("[a-z0-9][a-z0-9-]{0,47}",value) is not None,"use a short fresh run ID")
    return value
def run_dir(root,id):
    return inside(root,root/"runs"/tag(id))
def template(id, demo=False):
    return {"run":id,"demo":demo,"observed_build":"","tml_product_version":"",
        "package_sha256":"","environment_note":"","operator_reviewed":False,
        "clients":{"a":{"name":"","pid":None,"save_lane":"client-a"},"b":{"name":"","pid":None,"save_lane":"client-b"}},
        "ui":{k:{"observed_culture":"","main_viewport":[],"guide_size":[],"log":"","visual":{
            c:{"status":"pending","note":"","evidence":""} for c in v}} for k,v in CASES.items()},
        "multiplayer":{k:{"conditions":{"two_live_clients":False,"server_authoritative":False,
            "isolated_no_other_sources":False,"original_filter_restored":False,
            "permissions_checked":False if k=="revoke" else None,
            "reconnect_checked":False if k in ("revoke","disconnect") else None},
            "snapshots":{s:{**{k:None for k in COUNTS},"note":"","evidence":""} for s in v}}
            for k,v in MULTI.items()}}
def new_run(root,id,demo=False,version=VERSION):
    require(version in SUPPORTED_TEST_VERSIONS,"unapproved test version")
    d=run_dir(root,id)
    d.mkdir(parents=True,exist_ok=False)
    (d/"evidence").mkdir()
    for lane in LANES:
        s=d/"saves"/lane
        for folder in ("Players","Worlds","Mods","ModConfigs"):
            (s/folder).mkdir(parents=True,exist_ok=False)
        # Intentionally empty: an absent bundle blocks launch; never scans Steam or user saves.
        put(s/"Mods"/"enabled.json",[])
    put(d/"run.json",{"run":id,"created_ns":time.time_ns(),"demo":demo,
        "version":version,"runtime_launch_allowed":False,
        "lanes": {k:{"save_root":f"saves/{k}","validation_root":f"evidence/{k}"} for k in LANES},
        "status":"No clients started. Stage explicitly approved test bundle only."})
    put(d/"evidence-template.json",template(id,demo))
    return d
def stage_bundle(root,id,bundle):
    d=run_dir(root,id)
    run=read_json(inside(d,d/"run.json"))
    require(not run["demo"],"demo run cannot accept live bundle")
    bundle=inside(root,root/"inputs"/tag(bundle))
    m=read_json(inside(bundle,bundle/"manifest.json"))
    require(m.get("ae2_version")==run["version"],"bundle manifest declares wrong AE2 version")
    entries=m.get("mods")
    require(isinstance(entries,dict) and entries and "AE2ForTerraria" in entries,"manifest.mods is a name:sha256 dictionary incl AE2ForTerraria")
    require(all((re.fullmatch(r"[A-Za-z0-9_]+",name) and isinstance(h,str) and re.fullmatch("[0-9a-fA-F]{64}",h)) for name,h in entries.items()),"bad mod entry")
    paths={name:inside(bundle,bundle/(name+".tmod")) for name in entries}
    require(not inside(d,d/"bundle-receipt.json").exists(),"bundle already staged; create a fresh run")
    require(all(p.is_file() and sha(p)==entries[name].lower() for name,p in paths.items()),"bundle incomplete or hash mismatch")
    for lane in LANES:
        mods=inside(d,d/"saves"/lane/"Mods")
        require({p.name for p in mods.iterdir()}=={"enabled.json"} and read_json(inside(d,mods/"enabled.json"))==[],
                "destination is not a fresh blank test lane")
    size=sum(p.stat().st_size for p in paths.values())
    require(shutil.disk_usage(d).free >= 5*size + 1024**3,"not enough free space for five isolated snapshots")
    # Copy, never link. Do only upon explicit invocation. No game launch or production path.
    for lane in LANES:
        mods=d/"saves"/lane/"Mods"
        for name, p in paths.items():
            target=inside(d,mods/p.name)
            with p.open("rb") as src,target.open("xb") as dst:
                shutil.copyfileobj(src,dst)
            require(sha(target)==entries[name].lower(),"copied package hash mismatch")
        put(inside(d,mods/"enabled.json"),sorted(entries))
    put(inside(d,d/"bundle-receipt.json"),{"declared_version":run["version"],"hashes":entries,
        "bytes_per_lane":size,"verified_all_five_copies":True,
        "warning":"Version in manifest is not in-game proof. Verify the actual loaded package, language, mods and runtime."})
    print("Test package copy stage complete. No game launched.")
def preflight(source,tml):
    src=Path(source).resolve()
    def get(relative): return (src/relative).read_text(encoding="utf-8-sig")
    result={"source_build":get("AE2ForTerraria/build.txt").strip(),
        "repo_head":subprocess.run(["git","--no-optional-locks","-C",str(src),"rev-parse","HEAD"],check=True,text=True,capture_output=True).stdout.strip(),
        "repo_dirty":bool(subprocess.run(["git","--no-optional-locks","-C",str(src),"status","--porcelain"],check=True,text=True,capture_output=True).stdout.strip()),
        "launch_performed":False}
    ui=get("AE2ForTerraria/Systems/UiRegressionSystem.cs")
    terminal=get("AE2ForTerraria/UI/TerminalUIState.cs")
    guide=get("AE2ForTerraria/UI/GuideUIState.cs")
    collection=get("AE2ForTerraria/Systems/CollectionRegression.cs")
    regress=get("AE2ForTerraria/Systems/RegressionChecks.cs")
    hooks=get("tools/run_client_validation.ps1")
    dll=Path(tml)/"tModLoader.dll"
    result.update({"dll_exists":dll.is_file(),
        "guide_geometry":re.findall(r"WindowGeometry Geometry = new\(([^)]+)\)",guide),
        "core_marker": "AE2 REGRESSION COMPLETE:" in regress,
        "ui_marker":"AE2 UI REGRESSION COMPLETE:" in ui,
        "menu_800x600":"new Point(800, 600)" in ui,
        "existing_collection_server_checks": {s:s in collection for s in (
            "concurrent external arrivals","a departed owner releases an order",
            "revoking the initiating player's management access")},
        "hardcoded_zh_terminal_source":bool(re.search(r'RangeChoices\s*=\s*\{ "已储存"',terminal))
            and 'new[] { "默认", "名称", "数量"' in terminal,
        "hardcoded_zh_terminal_assert": 'SequenceEqual(new[]{"默认","名称","数量"' in ui,
        "existing_runner_personal_default":"My Games/Terraria/tModLoader" in hooks,
        "existing_runner_rejects_existing_client":"An existing tModLoader process is running" in hooks})
    if dll.is_file() and sys.platform=="win32":
        # fixed arguments as an encoded command-free path parameter; no game process
        env=dict(__import__("os").environ)
        env["AE2_PREFLIGHT_DLL_READONLY"]=str(dll)
        cmd='(Get-Item -LiteralPath $env:AE2_PREFLIGHT_DLL_READONLY).VersionInfo.ProductVersion'
        x=subprocess.run(["powershell.exe","-NoProfile","-Command",cmd],env=env,text=True,capture_output=True,timeout=10)
        result["dll_product_version"]=x.stdout.strip() if x.returncode==0 else None
    result["actual_1_4_5_verified"]=False
    result["status"]="Only source and installation metadata. No GUI, package identity, or multiplayer result."
    return result
def inspect(root,id):
    d=run_dir(root,id)
    run=read_json(inside(d,d/"run.json"))
    # evidence-template is copied to evidence.json by the later live tester
    p=d/"evidence.json"
    if not p.exists(): return ["No live evidence.json; all cases pending."]
    e=read_json(inside(d,p)); failures=[]
    def ck(condition,message):
        if not condition: failures.append(message)
    def proof(rel,suffixes):
        try:
            p=inside(d,d/rel)
            p.relative_to(d/"evidence")
            if not (p.is_file() and p.suffix.lower() in suffixes and p.stat().st_size>0 and p.stat().st_mtime_ns >= run["created_ns"]): return False
            if p.suffix.lower()==".png":
                with p.open("rb") as f: return f.read(8)==b"\x89PNG\r\n\x1a\n"
            if p.suffix.lower() in {".jpg",".jpeg"}:
                with p.open("rb") as f: return f.read(3)==b"\xff\xd8\xff"
            return True
        except (ValueError,TypeError,OSError): return False
    require(isinstance(e,dict),"invalid evidence")
    require(not run["demo"] and not e.get("demo"),"synthetic/demo evidence never eligible to pass")
    ck(e.get("run")==id,"run ID mismatch")
    ck(e.get("observed_build")==run["version"],"actual loaded AE2 build mismatch")
    product=e.get("tml_product_version","")
    ck(isinstance(product,str) and product.startswith(("1.4.4","1.4.5")),"actual tML version absent")
    ck(e.get("operator_reviewed") is True,"operator-review attestation pending")
    ck(bool(e.get("environment_note")),"environment note missing")
    if (d/"bundle-receipt.json").exists():
        m=read_json(inside(d,d/"bundle-receipt.json"))
        ck(e.get("package_sha256","").lower()==m["hashes"]["AE2ForTerraria"].lower(),"AE2 package hash mismatch")
    else: ck(False,"test bundle receipt absent")
    a=e.get("clients",{}).get("a",{}); b=e.get("clients",{}).get("b",{})
    ck(a.get("name") and b.get("name") and a["name"]!=b["name"],"distinct player names missing")
    ck(all(type(x.get("pid")) is int and x["pid"]>0 for x in (a,b)) and a.get("pid")!=b.get("pid"),"distinct live client processes not evidenced")
    ck(a.get("save_lane")=="client-a" and b.get("save_lane")=="client-b","isolation lane mismatch")
    for lang,cases in CASES.items():
        u=e.get("ui",{}).get(lang,{})
        ck(u.get("observed_culture")==lang,f"{lang} actual language missing")
        ck(u.get("main_viewport")==[800,600],f"{lang} 800x600 viewport missing")
        ck(u.get("guide_size")==[360,260],f"{lang} minimum 360x260 guide missing")
        ck(proof(u.get("log"),{".log",".txt"}),f"{lang} client log missing")
        for c in cases:
            v=u.get("visual",{}).get(c,{})
            ck(v.get("status")=="pass" and bool(v.get("note")) and proof(v.get("evidence"),{".png",".jpg",".jpeg"}),
               f"{lang}/{c}: operator PASS with image and note required")
    for case,steps in MULTI.items():
        m=e.get("multiplayer",{}).get(case,{})
        cond=m.get("conditions",{})
        for field in ("two_live_clients","server_authoritative","isolated_no_other_sources","original_filter_restored"):
            ck(cond.get(field) is True,f"{case}: {field} pending")
        if case=="revoke": ck(cond.get("permissions_checked") is True,f"{case}: permission gate not observed")
        if case in ("revoke","disconnect"): ck(cond.get("reconnect_checked") is True,f"{case}: actual reconnect not observed")
        total=sum(next(iter(steps.values()))[:4])
        for step,expect in steps.items():
            x=m.get("snapshots",{}).get(step,{})
            actual=tuple(x.get(k) for k in COUNTS)
            types=all(type(v) is int and v>=0 for v in actual[:4]) and type(actual[4]) is bool
            ck(types and actual==expect,f"{case}/{step}: expected {expect!r}; observed {actual!r}")
            if types: ck(sum(actual[:4])==total,f"{case}/{step}: physical conserved total differs")
            ck(bool(x.get("note")) and proof(x.get("evidence"),{".png",".txt",".log",".jpg"}),f"{case}/{step}: observed evidence and note missing")
    return failures
def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--workspace", help="Existing dedicated scratch outside any mod checkout or game save root; required except for preflight.")
    sub=p.add_subparsers(dest="cmd",required=True)
    q=sub.add_parser("preflight"); q.add_argument("--source",required=True); q.add_argument("--tml-install",required=True)
    q=sub.add_parser("new-run"); q.add_argument("id"); q.add_argument("--version",choices=SUPPORTED_TEST_VERSIONS,default=VERSION)
    q=sub.add_parser("stage-bundle"); q.add_argument("id"); q.add_argument("bundle")
    q=sub.add_parser("check"); q.add_argument("id")
    a=p.parse_args()
    if a.cmd=="preflight": print(json.dumps(preflight(a.source,a.tml_install),ensure_ascii=False,indent=2)); return 0
    require(bool(a.workspace),"explicit disposable --workspace required")
    root=Path(a.workspace).absolute()
    require(root.is_dir(),"workspace must already exist")
    inside(root,root)
    require(root!=Path(root.anchor),"volume root forbidden")
    require(not any((p/".git").exists() for p in [root,*root.parents]),"workspace must be outside any Git checkout")
    require(not any(part.lower() in {"players","worlds","modconfigs","tmodloader","modsources"} for part in root.parts),"game/save directories forbidden")
    if a.cmd=="new-run": print(new_run(root,a.id,version=a.version))
    elif a.cmd=="stage-bundle": stage_bundle(root,a.id,a.bundle)
    else:
        f=inspect(root,a.id)
        if f:
            print("BLOCKED/FAIL: live gate remains open.\n"+"\n".join(f));return 2
        print("Recorded values/required evidence structure complete. Subjective image quality and authenticity must be reviewed independently.")
    return 0
if __name__=="__main__":
    try: sys.exit(main())
    except (ValueError,OSError,KeyError,TypeError,AttributeError,subprocess.SubprocessError) as e:
        print(f"BLOCKED: {e}",file=sys.stderr);sys.exit(2)

