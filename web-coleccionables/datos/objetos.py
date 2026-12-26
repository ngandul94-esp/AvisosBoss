import csv,json,re,collections,pickle,os
csv.field_size_limit(10**9)
F=os.environ['FUENTES'].rstrip('/')+'/'
D=F+'juego/csv/en/';L=F+'lumina/src/LuminaSupplemental.Excel/Generated/';TC=F+'teamcraft/libs/data/src/lib/'
def load(n,p=D): return list(csv.DictReader(open(p+n+'.csv',encoding='utf-8-sig')))
def ix(n): return {r['#']:r for r in load(n)}
cl=lambda s:re.sub(r'[\ue000-\uf8ff*]','',s).replace('\xad','').strip()
cap=lambda s:s[:1].upper()+s[1:]
IT=ix('Item'); CFC=ix('ContentFinderCondition'); ACT=ix('ItemAction')
col=[] # dict type,id,name,item
def add(t,i,n,order=0): col.append(dict(t=t,i=int(i),n=cap(cl(n)),items=[],s=[],o=int(order or 0)))
for r in load('Mount'):
    if int(r['Order'])>=0 and r['Singular']: add('mount',r['#'],r['Singular'],r['Order'])
for r in load('Companion'):
    if r['Singular'] and int(r['#'])not in(68,69,70,72,73,74): add('minion',r['#'],r['Singular'],r['Order'])
ui=ix('OrchestrionUiparam')
for r in load('Orchestrion'):
    if r['Name'] and r['#']in ui: add('orch',r['#'],r['Name'],ui[r['#']]['Order'])
for r in load('Emote'):
    if r['Name'] and r['UnlockLink']!='0': add('emote',r['#'],r['Name'],r['Order'])
for r in load('Ornament'):
    if r['Singular']: add('fashion',r['#'],r['Singular'],r['Order'])
for r in load('BuddyEquip'):
    if r['Name'] and r['#']!='0': add('barding',r['#'],r['Name'],r['Order'])
for r in load('GlassesStyle'):
    if r['Name']: add('face',r['#'],r['Name'],r['Order'])
res=ix('TripleTriadCardResident')
for r in load('TripleTriadCard'):
    if r['Name'] and r['#']in res and r['#']!='0' and r['Name']!='0': add('card',r['#'],r['Name'],res[r['#']]['Order'])
K={(c['t'],c['i']):c for c in col}
emU={r['UnlockLink']:int(r['#']) for r in load('Emote') if r['UnlockLink']!='0' and r['Name']}
gl={}
for r in load('Glasses'):
    if r['Name']: gl[r['Name'].lower()]=int(r['Style'])
hair={}; unk=collections.Counter(); i2c={}
for i,r in IT.items():
    n=r['Name']
    if not n or r['ItemAction']=='0': continue
    a=ACT.get(r['ItemAction']); 
    if not a: continue
    k=a['Action'];d=[a[f'Data[{j}]'] for j in range(9)]; c=None
    if k=='853': c=('minion',int(d[0]))
    elif k=='1013': c=('barding',int(d[0]))
    elif k=='1322': c=('mount',int(d[0]))
    elif k=='3357': c=('card',int(d[0]))
    elif k=='20086': c=('fashion',int(d[0]))
    elif r['ItemAction']=='2235' or k=='25183': c=('orch',int(r['AdditionalData']))
    elif r['ItemAction']=='2251' or k=='37312': 
        x=gl.get(n.split(' - ')[-1].lower()) or gl.get(n.lower()); c=('face',x) if x is not None else None
        if x is None: unk['face '+n]+=1
    elif k=='2633':
        if 'Aesthetics' in n:
            hn=cl(n.split(' - ')[-1]); c=('hair',int(d[0]) or int(i))
            if c not in K: add('hair',c[1],hn,int(i)); K[c]=col[-1]
        elif 'Etiquette' in n or 'Ballroom' in n:
            c=next((('emote',emU[x]) for x in d if x in emU),None)
            if not c: unk[n]+=1
        else: unk[f'2633? {n[:22]}']+=1
    elif "Framer's Kit" in n:
        c=('frame',int(i)); add('frame',i,n.replace("Framer's Kit",'').strip(' -')); K[c]=col[-1]
    else: unk[(k)]+=1; continue
    if c and c in K: K[c]['items'].append(i); i2c[i]=c
    elif c: unk[f'nomatch {c} {n}']+=1
if __name__=='__main__':
    print(unk.most_common(70))
    n=collections.Counter(c['t'] for c in col);m=collections.Counter(c['t'] for c in col if c['items'])
    print(n);print(m)
    for t in('mount','minion','orch','emote','fashion','barding','face','card'): print(t,[c['n'] for c in col if c['t']==t and not c['items']][:150])
    print([(r['#'],r['Name'],r['#']) for r in load('Orchestrion')][:3],[ (IT[i]['Name'],IT[i]['ItemAction'],IT[i]['AdditionalData']) for i in IT if 'Orchestrion Roll' in IT[i]['Name']][:3])
    ks=[c for c in col if c['t']=='frame'];print(len(ks),[c['n'] for c in ks][:20]); print([c['n'] for c in col if c['t']=='hair'])
