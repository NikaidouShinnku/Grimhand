import json,os
from map import MAP
bad=set(json.load(open('bad.json')))
paths=[x.strip().split()[-1] for f in ('icons.txt','items.txt') for x in open('../'+f) if x.strip()]
by={}
for p in paths:
    if p not in bad: by.setdefault(os.path.basename(p)[:-4],[]).append(p)
out={};miss=[]
for k,v in MAP.items():
    if v.startswith('axe:'): out[k]=v;continue
    c=by.get(v.split('/')[-1])
    if not c: miss.append((k,v));continue
    out[k]=c[0]
u={}
for k,v in out.items(): u.setdefault(v,[]).append(k)
print('missing',miss,'dups',{k:v for k,v in u.items() if len(v)>1})
json.dump(out,open('icons.json','w'))
