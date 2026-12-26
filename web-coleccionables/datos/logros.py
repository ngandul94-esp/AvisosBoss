import io,contextlib
with contextlib.redirect_stdout(io.StringIO()):
    from tiendas import *
    from monedas import cg,patch
# Series de reliquias: lista fija (las nuevas se añaden a mano a series.json)
rel=json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)),'series.json'),encoding='utf-8'))
A={int(a['#']):a for a in load('Achievement') if a['Name'] and a['AchievementCategory']!='0'}
C=ix('AchievementCategory');KD={k['#']:list(k.values())[1] for k in load('AchievementKind')};TI=ix('Title')
LIM=set(int(x) for x in re.findall(r'- (\d+)',open(F+'collect/config/achievements.yml').read()))
def exp(i): return 2+sum(i>=b for b in(1133,1787,2246,2892,3429))
CT={'1':{'Dungeons':'Mazmorra','Raids':'Raid','Trials':'Trial','Treasure Hunt':'Mapa del tesoro','The Hunt':'Cacerías','Field Operations':'Zonas de exploración'},'2':'PvP','3':{'Gold Saucer':'Gold Saucer'},'4':{},'5':'Artesanía y recolección','8':{'Seasonal Events':'Evento','Allied Society Quests':'Tribus aliadas'},'13':'Promoción'}
out=[];titA=collections.defaultdict(list)
for i,a in A.items():
    c=C[a['AchievementCategory']];k=c['AchievementKind'];m=CT.get(k,'Logro');m=m if isinstance(m,str) else m.get(c['Name'],'Logro')
    lim=int(i in LIM or m in('Evento','Promoción') or c['Name']=='Ranking')
    t=cl(a['Description']); ex=[]
    s={'c':m,'t':t}
    r=[]
    if a['Title']!='0' and TI.get(a['Title'],{}).get('Masculine'): r.append('título «'+cl(TI[a['Title']]['Masculine'])+'»');titA[a['Title']].append(i)
    if a['Item']!='0': r.append(nm(a['Item']))
    if lim:s['l']=1
    o={'t':'ach','i':i,'n':cl(a['Name']),'p':f'{exp(i)}.0','y':1,'u':KD[k]+' · '+c['Name'],'pt':int(a['Points']),'s':[s]}
    if r:o['r']='Da '+' y '.join(r)
    out.append(o)
O={o['i']:o for o in out};na=len(out)
for t,ids in titA.items():
    r=TI[t];n=cl(r['Masculine']);f=cl(r['Feminine']);b=O[ids[0]]
    s=[{**O[i]['s'][0],'t':f"Logro «{O[i]['n']}»: {O[i]['s'][0]['t']}"} for i in ids]
    out.append({'t':'tit','i':int(t),'n':n+(f' / {f}' if f and f!=n else ''),'p':b['p'],'y':1,'u':b['u'],'a':ids,'s':s})
nt=len(out)-na
# ---- reliquias
shop=collections.defaultdict(list);want={str(i) for r in rel for i in r['ids']}
eq=lambda i:IT[i].get('EquipSlotCategory','0')!='0'
for sh in load('SpecialShop'):
    if 'eplica' in sh['Name']: continue
    for i in range(60):
        k=f'Item[{i}].'
        for j in(0,1):
            g=sh.get(k+f'Item[{j}]')
            if g not in want: continue
            m=[];q=[];bad=0
            for z in range(3):
                a=int(sh[k+f'CurrencyCost[{z}]']);ci=sh[k+f'ItemCost[{z}]'];ty=sh[k+f'CostType[{z}]']
                if not a or ci=='0': continue
                ci=TOM.get(ci) if ty=='2' else SCR.get(ci) if ty=='3' else ci
                if not ci or ty not in('0','1','2','3'): bad=1;continue
                (q if eq(ci) else m).append([nm(ci),a])
            if not bad and (m or q): shop[g].append((m,[x[0] for x in q],npcs_txt(sh['#'])))
LB={('Skysteel Tools',):['Skysteel','Skysteel +1','Dragonsung','Augmented Dragonsung','Skysung',"Skybuilders'"],('Splendorous Tools',):['Splendorous','Augmented Splendorous','Crystalline',"Chora-Zoi's",'Brilliant','Vrandtic','Lodestar'],('Phantom Weapons',):['Penumbrae','Umbrae','Obscurum','Eclipticum','Occultum']}
NM={'A Relic Reborn':'Zodiac Weapons'}
def cont(r):
    t=r['t']
    if t.startswith('Deep Dungeon'): return 'Deep dungeon'
    if r['cat']=='ultimate': return 'Ultimate'
    if r['cat']=='garo': return 'PvP'
    if 'Eureka' in t or 'Elemental' in t: return 'Eureka'
    if r['cat']=='armor' and r['x']==5 or 'Resistance' in t: return 'Bozja'
    if r['x']==7 and r['cat']=='armor' or 'Phantom' in t: return 'Occult Crescent'
    if r['cat']=='tools': return 'Cosmic Exploration' if 'Cosmic' in t else 'Artesanía y recolección'
    return 'Reliquias'
CN={'weapons':'Armas','ultimate':'Armas Ultimate','armor':'Armaduras','tools':'Herramientas','garo':'GARO'}
JB=ix('ClassJob'); CJC=ix('ClassJobCategory') if os.path.exists(D+'ClassJobCategory.csv') else {}
seen=set();nor=[]
for r in rel:
    c=cont(r);t=NM.get(r['t'],r['t']);steps=len(r['ids'])//r['jobs'] if r['cat'] in('weapons','tools') else 1
    lab=LB.get((r['t'],)) or [l for l,n in r['lab'] if n and l]
    for k,i in enumerate(r['ids']):
        si=str(i)
        if si not in IT or not IT[si]['Name'] or i in seen: nor.append(i);continue
        seen.add(i);st=k//r['jobs']
        base=f'Paso {st+1} de {steps}: {lab[st]}' if steps>1 and st<len(lab) else ''
        j=IT[si].get('ClassJobUse','0');job=cap(cl(JB[j]['Name'])).title() if j!='0' and j in JB else ''
        S=[]
        for m,q,n in shop.get(si,[]):
            o={'c':c}
            if m:
                g=cg(m[0][0])[0]
                if c=='Eureka': g='Cristales de Eureka'
                elif c=='Ultimate': g='Tótems de trials'
                elif g=='Otras monedas' : g='Materiales de reliquia'
                o['m']=m;o['g']=g
            elif q: o['t']='Cambio por '+' + '.join(q);q=[]
            if n:o['n']=n
            if q:o['q']=' + '.join(q)
            if not any(x.get('m')==o.get('m') and x.get('q')==o.get('q') and x.get('t')==o.get('t') for x in S): S.append(o)
        if not S: S=[{'c':c,'t':'Quests de '+t+''}]
        o={'t':'rel','i':i,'n':nm(i),'p':patch(i) or f"{r['x'] or 7}.0",'u':f"{CN[r['cat']]} · {t}",'s':S}
        x=' · '.join(z for z in(base,job) if z)
        if x:o['r']=x
        if r['cat']=='garo':
            for z in S:z['l']=1
        if k<len(r['ach']) and r['ach'][k] in O:o['a']=[r['ach'][k]]
        out.append(o)
print(na,nt,len(out)-na-nt,'omitidas',len(nor),nor[:5]);assert len({(o['t'],o['i']) for o in out})==len(out)
w=lambda f,l:open('site/'+f,'w',encoding='utf-8').write('[\n'+',\n'.join(json.dumps(o,ensure_ascii=False,separators=(',',':')) for o in l)+'\n]')
w('logros.json',[o for o in out if o['t']!='rel']);w('reliquias.json',[o for o in out if o['t']=='rel'])
# categoria de partituras
k={c['i']:c.get('k') for c in pickle.load(open('s3.pkl','rb'))[0] if c['t']=='orch'}
L1=json.load(open('site/coleccion.json'))
for o in L1:
    if o['t']=='orch' and k.get(o['i']): o['u']=k[o['i']]
w('coleccion.json',L1)
