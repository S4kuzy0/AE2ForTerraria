"""Offline source-literal coverage inventory. Classification uses reviewed source sites;
new/unreviewed sites intentionally require review, rather than guessed auto-approval.
Run with a previously built tools/UILocaleGate Release DLL.
"""
import argparse
import collections
import json
from pathlib import Path, PurePosixPath
import subprocess
import tempfile

root=Path(__file__).resolve().parents[2]
dll=root/'tools/UILocaleGate/bin/Release/net9.0/UILocaleGate.dll'
# These audited files contained exclusively display strings at c4d7644. A future
# unreviewed exact string in one of them is *not* automatically approved.
audited=(root/'tools/UILocaleGate/audited-sites.json')
references=json.loads(audited.read_text(encoding='utf-8'))
expected={(r['file'],r['value'],r['line']):r['class'] for r in references}

def scan(paths):
    r=subprocess.run(['dotnet',str(dll),'--json',*map(str,paths)],capture_output=True,check=False)
    if r.returncode not in (0,1): raise RuntimeError(r.stderr.decode(errors='replace'))
    result=json.loads(r.stdout)
    for finding in result['findings']:
        f=Path(finding['file']).name
        finding['file']=f
        finding['class']=expected.get((f,finding['value'],finding['line']), 'needs_review')
    return result

def main():
    p=argparse.ArgumentParser()
    p.add_argument('--ref',help='Optional local git reference to compare; archive is written only to a temporary directory')
    p.add_argument('--json',action='store_true')
    p.add_argument('--strict',action='store_true', help='Exit 1 on visible findings or unreviewed sites')
    args=p.parse_args()
    if args.ref:
        ls=subprocess.check_output(['git','-C',str(root),'ls-tree','-r','--name-only',args.ref,'AE2ForTerraria/UI']).decode().splitlines()
        with tempfile.TemporaryDirectory(prefix='ae2-locale-inventory-') as d:
            paths=[]
            for path in ls:
                # Original inventory scope: top-level UI *.cs only.
                pp=PurePosixPath(path)
                if pp.suffix!='.cs' or len(pp.parts)!=3:continue
                target=Path(d)/pp.name
                target.write_bytes(subprocess.check_output(['git','-C',str(root),'show',f'{args.ref}:{path}']))
                paths.append(target)
            data=scan(paths)
    else:
        data=scan(sorted((root/'AE2ForTerraria/UI').glob('*.cs')))
    data['counts']=dict(collections.Counter(r['class'] for r in data['findings']))
    if args.json: print(json.dumps(data,ensure_ascii=False,indent=2))
    else:
        print(f"{data['files']} files; {len(data['findings'])} findings")
        for key,num in sorted(data['counts'].items()): print(f"{key}: {num}")
        for name,n in collections.Counter(r['file'] for r in data['findings'] if r['class']=='user_visible').most_common(): print(f"  {name}: {n} visible pieces")
    return 1 if args.strict and any(data['counts'].get(k,0) for k in ('user_visible','needs_review')) else 0
if __name__=='__main__': raise SystemExit(main())
