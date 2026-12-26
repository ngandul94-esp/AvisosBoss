import io,contextlib
with contextlib.redirect_stdout(io.StringIO()): 
    from tiendas import *
LIMACH=set(int(x) for x in re.findall(r'- (\d+)',open(F+'collect/config/achievements.yml').read()))
FEST={r['FestivalId']:r['Name'] for r in load('FestivalName',L)}
NOFEST={'0','93','101','73','120','137','','257','261','262'}
for c in col: c['shop']=c['s']; c['s']=[]
def by(i): 
    return K[i2c[str(i)]] if str(i) in i2c else None
# ---- duties
def duty(id_):
    r=CFC.get(str(id_)); 
    if not r or not r['Name']: return None
    ct=r['ContentType'];n=cap(cl(r['Name']))
    m={'2':'Mazmorra','4':'Trial','5':'Raid','28':'Ultimate','9':'Mapa del tesoro','21':'Deep dungeon','30':'Variant y Criterion','26':'Eureka','29':'Bozja','37':'Raid caótico','16':'Eureka','38':'Occult Crescent','6':'PvP','13':'Gold Saucer','19':'Gold Saucer'}.get(ct)
    if ct=='5' and r.get('AllianceRoulette')=='True': m='Raid de alianza'
    if ct=='5' and '(Savage)' in n: m='Raid Savage'
    if ct=='4' and ('(Extreme)' in n or "Minstrel's Ballad" in n): m='Trial Extreme'
    if m is None: m='CT'+ct
    return m,n
def ad(c,m,t,**k):
    if c is None: return
    s=dict(m=m,t=t,**{('c' if a=='cur' else a):b for a,b in k.items() if b})
    if not any(x['m']==m and x['t']==t for x in c['s']): c['s'].append(s)
for f in('DungeonBossChest','DungeonBossDrop','DungeonDrop'):
    for r in load(f,L):
        c=by(r['ItemId'])
        if c:
            d=duty(r['ContentFinderConditionId']); d and ad(c,*d)
ch={r['RowId']:r['ContentFinderConditionId'] for r in load('DungeonChest',L)}
for r in load('DungeonChestItem',L):
    c=by(r['ItemId'])
    if c:
        d=duty(ch.get(r['ChestId'],'0')); d and ad(c,*d)
IC={}
for r in CFC.values():
    if r['ContentLinkType']=='1': IC.setdefault(r['Content'],r['#'])
TCI=json.load(open(TC+'json/instances.json'))
FA=ix('Fate');AC=ix('Achievement');fj=json.load(open(TC+'json/fates.json'))
FD={r['#']:r for r in load('Quest')} if 0 else Q
def quest(q):
    g=JG.get(q['JournalGenre'],{}).get('Name','');f=q['Festival']
    if f not in NOFEST or 'Seasonal' in g or 'Special Event' in g:
        return 'Evento',cl(q['Name'])+(f' ({FEST[f].replace("+ACY-","y").replace("Yo+AC0-kai","Yo-kai")})' if f in FEST and FEST[f] not in('None','Unknown') else '')
    if q['BeastTribe']!='0' : return 'Tribus aliadas',cl(q['Name'])
    if 'Blue Mage' in g: return 'Blue Mage',cl(q['Name'])
    if 'Beastmaster' in g: return 'Beastmaster',cl(q['Name'])
    if 'Occult' in g or 'Phantom' in g: return 'Occult Crescent',cl(q['Name'])
    if 'Cosmic' in g: return 'Cosmic Exploration',cl(q['Name'])
    if 'Island' in g: return 'Island Sanctuary',cl(q['Name'])
    return 'Quest',cl(q['Name'])
for q in Q.values():
    if not q['Name']: continue
    for k in [f'Reward[{j}]' for j in range(7)]+[f'OptionalItemReward[{j}]' for j in range(5)]:
        c=by(q.get(k,'0'))
        if c and not(k.startswith('Reward') and q['ItemRewardType'] in('3',)): 
            m,t=quest(q); n,p,x=None,None,None
            iss=q['IssuerStart'];pl=place.get(iss);who=cap(cl(ER.get(iss,{}).get('Singular','')))
            ad(c,m,t,n=f'{who}, {cl(pl[0])} ({pl[1]:.1f}, {pl[2]:.1f})' if who and pl else who,l=1 if m=='Evento' else 0)
    if q['EmoteReward']!='0':
        c=K.get(('emote',int(q['EmoteReward'])))
        if c: m,t=quest(q); ad(c,m,t,l=1 if m=='Evento' else 0)
for a in AC.values():
    c=by(a['Item']) if a['Item']!='0' else None
    if c: ad(c,'Logro',cl(a['Name'])+': '+cl(a['Description']),l=1 if int(a['#']) in LIMACH else 0)
CJ=['Carpenter','Blacksmith','Armorer','Goldsmith','Leatherworker','Weaver','Alchemist','Culinarian']
for r in load('Recipe'):
    c=by(r['ItemResult'])
    if c: ad(c,'Artesanía',CJ[int(r['CraftType'])])
for r in load('FateItem',L):
    c=by(r['ItemId'])
    if c and r['FateId'] in FA and FA[r['FateId']]['Name']: ad(c,'FATE',cl(FA[r['FateId']]['Name']))
for r in load('RetainerVentureItem',L):
    c=by(r['ItemId']); c and ad(c,'Retainer ventures','Exploración de criados')
for r in load('SubmarineDrop',L)+load('AirshipDrop',L):
    c=by(r['ItemId']); c and ad(c,'Viajes de Free Company','Aeronave o submarino')
MB=ix('BNpcName') if os.path.exists(D+'BNpcName.csv') else {}
TM=json.load(open(TC+'json/mobs.json'))
for r in load('MobDrop',L):
    c=by(r['ItemId'])
    if c: ad(c,'Enemigos',cap((TM.get(r['BNpcNameId']) or {}).get('en','')) or 'Enemigos del mundo')
for r in load('StoreItem',L):
    c=by(r['ItemId']); c and ad(c,'Tienda online','Mog Station (dinero real)')
FO={'Hydatos':'Eureka','Pagos':'Eureka','Pyros':'Eureka'}
for r in load('FieldOpCoffer',L):
    c=by(r['ItemId'])
    if c:
        ty=r['Type']; ad(c,FO.get(ty,'Occult Crescent'),('Cofres de Eureka '+ty) if ty in FO else ('North Horn' if 'North' in ty else 'South Horn')+(' (cofres y vasijas)'))
SU={'4':('Jardinería','Cruce de semillas'),'5':('Artesanía','Entregas de Ishgard'),'6':('Triple Triad','Sobre: '),'7':('Cofre',''),'8':('Deep dungeon','Palace of the Dead'),'9':('Deep dungeon','Heaven-on-High'),'10':('Deep dungeon','Eureka Orthos'),'11':('Eureka','Anemos'),'12':('Eureka','Pagos'),'13':('Eureka','Pyros'),'14':('Eureka','Hydatos'),'15':('Bozja','Lockbox'),'17':('Deep dungeon',"Pilgrim's Traverse"),'18':('Cosmic Exploration','Oizys'),'19':('Cosmic Exploration','Auxesia'),'1':('Desynthesis','')}
supp=collections.defaultdict(list)
for r in load('ItemSupplement',L):
    c=by(r['ItemId'])
    if c and r['ItemSupplementSource'] in SU or c and r['ItemSupplementSource'] in('3','999'):
        k=r['ItemSupplementSource'];src=nm(r['SourceItemId'])
        if k in('3','999','7'):
            supp[c['t'],c['i']].append(src); ad(c,'Cofre u objeto',src)
        elif k=='1': ad(c,'Desynthesis',src)
        elif k=='6': ad(c,'Triple Triad','Sobre: '+src,cur=[('MGP',0)])
        else: ad(c,SU[k][0],SU[k][1]+': '+src)
for i,e in E.items():
    c=by(i)
    if not c: continue
    for s in e.get('sources',[]):
        t=s['type'];d=s['data']
        if t==6:
            for x in d:
                y=duty(IC.get(str(x),'0')); y and ad(c,*y)
        elif t==9: 
            for x in d: ad(c,'Viajes de Free Company',x['name']['en'] if 'Sea' in x['name']['en'] or 1 else '')
        elif t==10:
            for x in d: ad(c,'Enemigos',cap(TM.get(str(x['id']),{}).get('en','')) or 'Enemigos del mundo')
        elif t==13:
            for x in d: ad(c,'Mapa del tesoro',nm(x))
        elif t==14:
            for x in d:
                y=FA.get(str(x['id']),{}).get('Name'); y and ad(c,'FATE',cl(y))
        elif t==15: ad(c,'Retainer ventures','Exploración de criados')
        elif t==21: ad(c,'Tienda online','Mog Station (dinero real)')
        elif t==4: pass
        elif t==5:
            for x in d[:4]: ad(c,'Desynthesis',nm(x))
        elif t==7: ad(c,'Recolección','Recolección')
        elif t==3 and d:
            z=next((x for x in d if x.get('coords')),d[0]);p=PN.get(str(z.get('zoneId')),{}).get('Name')
            who=cap(cl(ER.get(str(z['npcId']),{}).get('Singular','')))
            ad(c,'Gil','',cur=[('Gil',z['price'])],n=(f"{who}, {cl(p)} ({z['coords']['x']:.1f}, {z['coords']['y']:.1f})" if z.get('coords') and p else who),l=1 if z.get('festival') else 0)
gs=set()
for r in load('GilShopItem'):
    c=by(r['Item'])
    if c and not any(s['m']=='Gil' for s in c['s']): ad(c,'Gil','',cur=[('Gil',int(IT[r['Item']]['PriceMid']))],n=npcs_txt(r['#'].split('.')[0]))
for r in load('GCScripShopItem'):
    c=by(r['Item'])
    if c: ad(c,'Grand Company','',cur=[('Company Seal',int(r['CostGCSeals']))],n='Intendente de tu Grand Company')
for r in load('FccShop'):
    for j in range(10):
        c=by(r.get(f'ItemData[{j}].Item','0'))
        if c: ad(c,'Free Company','',cur=[('Company Credit',int(r[f'ItemData[{j}].Cost']))])
P=load('PvPSeries');last=max([int(r['#']) for r in P if any(v not in('0','','False') for k,v in r.items() if 'RewardItem' in k)] or [0])
for r in P:
    for l in range(33):
        for j in(0,1):
            c=by(r.get(f'LevelRewards[{l}].LevelRewardItem[{j}]','0'))
            if c: ad(c,'PvP',f"Series {r['#']}, nivel {l}",l=0 if int(r['#'])==last else 1)
for i,r in res.items():
    c=K.get(('card',int(i)))
    if not c: continue
    t=r['AcquisitionType'];a=r['Acquisition']
    if t=='6':
        w=cap(cl(ER.get(a,{}).get('Singular','')));p=place.get(a); w and ad(c,'Triple Triad','Ganar a '+w,n=f'{w}, {cl(p[0])} ({p[1]:.1f}, {p[2]:.1f})' if p else w)
    elif t in('2','3'): d=duty(a); d and ad(c,*d)
    elif t in('4','5') and a in FA and FA[a]['Name']: ad(c,'FATE',cl(FA[a]['Name']))
    elif t=='8': ad(c,'Triple Triad','Sobre: '+nm(a),cur=[('MGP',0)])
    elif t=='9': ad(c,'Deep dungeon',nm(a))
    elif t=='11' and a in AC: ad(c,'Logro',cl(AC[a]['Name'])+': '+cl(AC[a]['Description']))
    elif t=='1': ad(c,'Quest','Triple Triad Trial (mazo inicial)')
# kits de retrato
BC=ix('BannerCondition')
# orchestrion por descripcion
cat=ix('OrchestrionCategory')
for r in load('Orchestrion'):
    c=K.get(('orch',int(r['#'])))
    if c: c['d']=cl(r['Description']); c['k']=cat.get(ui[r['#']]['OrchestrionCategory'],{}).get('Name','')
if __name__=='__main__':
    print('serie',last)
    n=collections.Counter(c['t'] for c in col);m=collections.Counter(c['t'] for c in col if c['s'] or c['shop']);print({t:(m[t],n[t]) for t in n})
    print(collections.Counter(s['m'] for c in col for s in c['s']))
    for t in n:
        l=[c['n']+('|'+c['d'] if c.get('d') else '') for c in col if c['t']==t and not c['s'] and not c['shop']]; print('##',t,len(l),l[:90])
pickle.dump((col,i2c),open('s3.pkl','wb'))
