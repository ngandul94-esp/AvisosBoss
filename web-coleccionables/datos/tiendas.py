from objetos import *
import math
E=json.load(open(TC+'extracts/extracts.json')); NP=json.load(open(TC+'json/npcs.json'))
nm=lambda i:cap(cl(IT[str(i)]['Name'])) if str(i) in IT else '?'
TOM={r['Tomestones']:r['Item'] for r in load('TomestonesItem') if r['Tomestones']!='0'}
SCR={'1':'25199','2':'33913','3':'25200','4':'33914','5':'10307','6':'41784','7':'41785'}
print('tomes',{k:nm(v) for k,v in TOM.items()})
Q=ix('Quest'); JG=ix('JournalGenre')
def S(c,m,txt,cur=None,amt=None,npc=None,lim=False,x=None):
    s=dict(m=m,t=txt)
    if cur: s['c']=cur; s['a']=amt
    if npc: s['n']=npc
    if lim: s['l']=1
    if x: s['x']=x
    if s not in c['s']: c['s'].append(s)
# npc por tienda
shopnpc=collections.defaultdict(list)
for e in E.values():
    for s in e.get('sources',[]):
        if s['type']==2:
            for d in s['data']:
                k=str(d.get('id'))
                for n in d.get('npcs',[]):
                    if str(n['id']) not in shopnpc[k]: shopnpc[k].append(str(n['id']))
ER=ix('ENpcResident')
par=collections.defaultdict(set) # shop -> padres
for f in('TopicSelect','PreHandler'):
    for r in load(f):
        for k,v in r.items():
            if ('Shop' in k or 'Target' in k) and v not in('0','','-1'): par[v].add(r['#'])
for r in load('InclusionShopSeries'): par[r['SpecialShop']].add('S'+r['#'].split('.')[0])
for r in load('InclusionShopCategory'): par['S'+r['InclusionShopSeries']].add('C'+r['#'])
for r in load('InclusionShop'):
    for j in range(30):
        if r[f'Category[{j}]']!='0': par['C'+r[f'Category[{j}]']].add(r['#'])
eb=collections.defaultdict(list)
for r in load('ENpcBase'):
    for j in range(32):
        v=r.get(f'ENpcData[{j}]','0')
        if v and v!='0': eb[v].append(r['#'])
def npcs(sh):
    l=list(shopnpc.get(sh,[]))
    if not l:
        st=[sh];seen=set()
        while st:
            x=st.pop()
            if x in seen: continue
            seen.add(x); l+=eb.get(x,[]); st+=par.get(x,[])
    return l
TT=ix('TerritoryType');PN=ix('PlaceName');MP=ix('Map')
place={}
for r in load('ENpcPlace',L):
    try:
        x,y=r['Position'].split(';')[:2]; t=TT[r['TerritoryTypeId']]
        place.setdefault(r['ENpcResidentId'],(PN[MP[r['MapId']]['PlaceName']]['Name'] or PN[t['PlaceName']]['Name'],round(float(x),1),round(float(y),1)))
    except Exception: pass
for l in load('Level'):
    if l['Object'] in ER and l['Object'] not in place and l['Map'] in MP:
        m=MP[l['Map']];z=float(m['SizeFactor'])/100
        if not PN[m['PlaceName']]['Name']: continue
        g=lambda v,o:math.floor((41/z*(((float(v)+float(o))*z+1024)/2048)+1)*10)/10
        place[l['Object']]=(PN[m['PlaceName']]['Name'],g(l['X'],m['OffsetX']),g(l['Z'],m['OffsetY']))
def npcs_txt(sh):
    best=None
    for n in npcs(sh):
        nn=cap(cl(ER.get(n,{}).get('Singular','')))
        if not nn: continue
        p=place.get(n)
        if not p:
            q=NP.get(n,{}).get('position')
            if q and q.get('zoneid') and str(q['zoneid']) in PN: p=(PN[str(q['zoneid'])]['Name'],q['x'],q['y'])
        if p and p[0]: return f'{nn}, {cl(p[0])} ({p[1]:.1f}, {p[2]:.1f})'
        best=best or nn
    return best
curs=collections.Counter(); shopn={}
for sh in load('SpecialShop'):
    for i in range(60):
        k=f'Item[{i}].'
        if k+'Item[0]' not in sh: break
        got=[sh[k+f'Item[{j}]'] for j in(0,1)]
        for g in got:
            if g not in i2c: continue
            c=K[i2c[g]]; costs=[]
            for j in range(3):
                pr=sh[k+f'CurrencyCost[{j}]'];ci=sh[k+f'ItemCost[{j}]'];ty=sh[k+f'CostType[{j}]']
                if pr=='0' or ci=='0': continue
                if ty in('0','1'): cu=ci
                elif ty=='2': cu=TOM.get(ci)
                elif ty=='3': cu=SCR.get(ci)
                else: cu=None
                if ty=='0' and int(ci)<10 : cu=SCR.get(ci) if 0 else ci
                costs.append((nm(cu) if cu else f'?{ty}:{ci}',int(pr)))
            if not costs: continue
            for x in costs: curs[x[0]]+=1
            q=sh[k+'Quest'];a=sh[k+'AchievementUnlock']
            ex=[]
            if q in Q and Q[q]['Name']: ex.append('Requiere la quest '+cl(Q[q]['Name']))
            S(c,'shop',cl(sh['Name']),costs,None,npcs_txt(sh['#']),x='; '.join(ex) or None)
print(curs.most_common(300))
pickle.dump((col,i2c),open('s1.pkl','wb'))
if __name__=='__main__':
    n=collections.Counter(c['t'] for c in col if c['s']);print(n)
    print(collections.Counter(bool(s.get('n')) for c in col for s in c['s']))
    for c in col[:60]: 
        if c['s']: print(c['n'],c['s'][:3])
