from objetos import *
col,i2c=pickle.load(open('s3.pkl','rb'))
K={(c['t'],c['i']):c for c in col}
ITN={}
# ---- monedas -> (grupo, contenido)
def cg(n):
    g=lambda *a:any(x in n for x in a)
    if g('Irregular Tomestone','Uolon Horn Token'): return 'Tomestones irregulares (Moogle)','Evento'
    if g('Allagan Tomestone'): return 'Tomes (Allagan Tomestones)','Compra a NPC'
    if n in('MGP','MGF'): return 'MGP y Gold Saucer','Gold Saucer'
    if n=='MGC': return 'Otras monedas','Otros'
    if g('Allied Seal','Centurio Seal','Sack of Nuts','Clan Mark Log'): return 'Cacerías (nuts, sellos)','Cacerías'
    if g('Wolf Mark','Trophy Crystal'): return 'PvP (marcas y cristales)','PvP'
    if g('Bicolor Gemstone'): return 'Gemas bicolor (FATEs)','FATE'
    if g('Ixion Horn','Resplendent Feather','Formidable Cog','Ttokrrone Scale','Dancing Wing',"Archaeotania's Horn",'Chi Bolt',"Daivadipa's Bead",'Mica Magicog','Twilight Gemstone','Mount Token'): return 'Materiales de FATEs especiales','FATE'
    if n in("Odin's Mantle",'Eternal Ice'): return 'Otras monedas','FATE'
    if g('Totem',"Heavens' Ward Helm Fragment",'Rathalos Scale','Guardian Scale','Guardian Arkveld','Sassho-seki'): return 'Tótems de trials','Trial'
    if g('Deltascape Bolt','Sigmascape Bolt','Alphascape Bolt','Alexandrian Gear'): return 'Moneda de raid','Raid'
    if g('Clouddark'): return 'Moneda de raid','Raid caótico'
    if g('Movement Score'): return 'Moneda de raid','Raid'
    if g('Remnant of Resilience'): return 'Moneda de raid','Raid'
    if g("Skybuilders' Scrip",'Fête Token'): return "Skybuilders (Ishgard)",'Restauración de Ishgard'
    if g("Gatherers' Scrip","Crafters' Scrip","Crafter's Scrip"): return 'Scrips de artesano y recolector','Artesanía y recolección'
    if g('Cosmocredit','Token Booklet'): return 'Cosmic Exploration','Cosmic Exploration'
    if g("Seafarer's Cowrie"): return 'Conchas del Island Sanctuary','Island Sanctuary'
    if g("Khloe's"): return 'Certificados de Khloe','Wondrous Tails'
    if n=='Faux Leaf': return 'Faux Leaves (Faux Hollows)','Faux Hollows'
    if g('Bozjan'): return 'Bozja','Bozja'
    if g('Enlightenment','Sanguinite','Arcane Amulet'): return 'Occult Crescent','Occult Crescent'
    if g('Potsherd','Orthos','Aetherpool','Illumed Invocations','First Light Relic'):
        if g("Sil'dihn",'Rokkon','Aloalo','Corvosi'): return 'Variant y Criterion','Variant y Criterion'
        return 'Deep dungeon','Deep dungeon'
    if g("Sil'dihn Silver",'Shishu Coin','Aloalo Coin','Corvosi Brass','Corvosi Manuscript'): return 'Variant y Criterion','Variant y Criterion'
    if g("Amalj'ok",'Goldleaf','Cobaltpiece','Psashp','Oaknot','Whitebone','Black Copper Gil','Carved Kupo Nut','Kojin Sango','Ananta Dreamstaff','Namazu Koban','Fae Fancy','Qitari Compliment','Hammered Frogment','Arkasodara Pana','Omicron Omnitoken','Loporrit Carat','Pelplume','Nanook','Yok Huy Ward'): return 'Monedas de tribus aliadas','Tribus aliadas'
    if g('Voyage Spoil'): return 'Botín de viajes (Free Company)','Viajes de Free Company'
    if g('Achievement Certificate'): return 'Certificados de logros','Logro'
    if g('Gold Chocobo Feather'): return 'Promociones','Promoción'
    if g('Luminous Oil'): return 'Otras monedas','Mapa del tesoro'
    if g('Exciting Tonic','Burning Horn'): return 'Otras monedas','Mapa del tesoro'
    if g('Faire Voucher','Pumpkin Cookie','Demonic Cookie','Fallen Star','Fortune Egg','Certificate of','Starlight Box',"Valentione's",'Brilliant Egg','Archon Egg'): return 'Monedas de eventos','Evento'
    if n=='Gil': return 'Gil','Compra a NPC'
    if n=='Company Seal': return 'Sellos de Grand Company','Grand Company'
    if n=='Company Credit': return 'Créditos de Free Company','Compra a NPC'
    return 'Otras monedas','Otros'
CONT={'Trial Extreme':'Trial (Extreme)','Raid Savage':'Raid (Savage)','Enemigos':None,'Gil':'Compra a NPC','Free Company':'Compra a NPC','Artesanía':'Artesanía y recolección','Recolección':'Artesanía y recolección','Jardinería':'Artesanía y recolección','Desynthesis':'Artesanía y recolección','Beastmaster':'Otros','Triple Triad':'Triple Triad'}
EXCUR={'Pagos':1}
def out(c):
    S=[]
    def add(ct,tx,cur=None,npc=None,lim=0,req=None):
        for s in S:
            if s[0]==ct and s[2]==(cur or 0) and (cur or s[1]==tx):
                if cur and npc and npc not in s[3] and s[3].count(' · ')<1: s[3]=(s[3]+' · '+npc).strip(' ·')
                return
        S.append([ct,tx,cur or 0,npc or '',1 if lim else 0,req or ''])
    boss={'The Queen':('Bozja','Delubrum Reginae: The Queen'),'Bozjan phantom':('Bozja','Bozjan phantom')}
    for s in c['shop']:
        cs=s['c']; 
        if any(x.startswith('?') for x,_ in cs): continue
        g,ct=cg(cs[0][0]); sn=s['t']
        lim=ct in('Evento','Promoción') or 'Seasonal' in sn
        if 'Seasonal' in sn and ct!='Evento': ct='Evento'
        add(ct,'',[[n,a] for n,a in cs],s.get('n'),lim,s.get('x'))
    for s in c['s']:
        m,t=s['m'],s['t'];cur=[[a,b] for a,b in s['c']] if 'c' in s else None;n=s.get('n');lim=s.get('l',0)
        if m=='Enemigos':
            if t in boss: m,t=boss[t]
            elif any(x['m']=='Variant y Criterion' for x in c['s']): continue
            else: m='Otros'; t='Derrotar a '+t
        if m in('Cofre u objeto','Mapa del tesoro','Deep dungeon') or (m=='Bozja' and t.startswith('Lockbox')):
            b=t.replace('Lockbox: ','')
            if 'Materiel Container' in b and 'Sanctuary' not in b: m='Grand Company';t='Dentro de '+b;cur=None
            elif 'Sanctuary' in b: m='Island Sanctuary';t='Dentro de '+b
            elif 'Fête' in b: m='Restauración de Ishgard';t='Dentro de '+b
            elif 'Ancient Record' in b: m='Cosmic Exploration'
            elif 'Lockbox' in b: m='Bozja';t='Dentro de '+b
            elif 'Map' in b: m='Mapa del tesoro';t=b
            elif 'Sack' in b:
                m='Deep dungeon'
                if ':' not in t: t=("Pilgrim's Traverse: " if ' Light' in b else '')+b
                t=t.replace('Sack','Sack')
            elif m=='Cofre u objeto': m='Otros';t='Dentro de '+b
        if m=='Artesanía' and t in('Carpenter','Blacksmith','Armorer','Goldsmith','Leatherworker','Weaver','Alchemist','Culinarian'): t='Fabricado por '+t
        if m=='Triple Triad' and cur: t=t+' (se compra con MGP)'; cur=None; mg=1
        if m=='Evento' or m=='Promoción': lim=1
        if m=='Occult Crescent' and t in('The Phantom Village',): pass
        ct=CONT.get(m,m) or 'Otros'
        add(ct,t,cur,n,lim)
    seen=set();r=[]
    for s in S:
        if s[1].startswith('Pilgrim') and (s[0],s[1]) in seen: continue
        seen.add((s[0],s[1])) if not s[2] else 0; r.append(s)
    # quitar sobres/duplicados de FC genericos
    if any(s[0]=='Viajes de Free Company' and s[1]!='Aeronave o submarino' for s in r): r=[s for s in r if s[1]!='Aeronave o submarino']
    return r
# ---- manual
P=lambda t:('Promoción',t,1);O=lambda *a:a
CF=lambda z:('Cosmic Exploration','Cosmic Fortune: '+z,0);FE=lambda s:('PvP',f'The Feast, temporada {s}',1);KF=('Restauración de Ishgard','Kupo of Fortune (The Firmament)',0)
MB2=lambda z:('Cosmic Exploration','Recompensa de piloto mech: '+z,0)
SH=('Tienda online','Mog Station (dinero real)',0)
M={'mount':{'Goobbue':[P('FFXIV 1.0')],'Legacy chocobo':[P('Campaña Legacy')],'Coeurl':[P("Edición coleccionista de A Realm Reborn")],'Fat chocobo':[P("Edición coleccionista de A Realm Reborn")],'Draught chocobo':[P('Recruit a Friend')],'Midgardsormr':[('Quest','Fetters of Lament',0)],'Griffin':[P('Edición coleccionista de Heavensward')],'Flying cumulus':[P('In-Game Item Campaign')],'Original fat chocobo':[P('In-Game Item Campaign')],'Lone hellhound':[FE(3)],'Pack hellhound':[FE(3)],'Lone faehound':[FE(4)],'Pack faehound':[FE(4)],'Syldra':[P('Edición coleccionista de Stormblood')],'Falcon':[P('Campaña Fly the Falcon'),('Evento','Moogle Treasure Trove',1)],'Magitek conveyor':[FE(7)],'Prototype conveyor':[FE(8)],'Juedi':[('Logro','Dressed for Heaven',0)],'Grani':[P('Edición coleccionista de Shadowbringers')],'Magna roader':[FE(11)],'Fat black chocobo':[P('Campañas In-Game Item y Twitch 2021')],'Maxima roader':[FE(12)],'Epimetheus':[FE(14)],'Menoetius':[FE(15)],'Magitek hyperconveyor':[FE(16)],'Arion':[P('Edición coleccionista de Endwalker')],'Prototype roader':[FE(17)],'Chocorpokkur':[P('Butterfinger, Lawson y Twitch (julio de 2024)')],'Dreadnaught':[FE(20)],'Porxie king':[P('Lawson y Gong Cha')],'Aeturna':[('Logro','Vintage Vogue',0)],'Ark':[P('Edición coleccionista de Dawntrail')],'Alsvid':[P('Campaña de Twitch (agosto de 2026)')],'Mountain zu':[P('Mountain Dew (solo Norteamérica)')],'Vacuum suit':[CF('Sinus Ardorum'),MB2('Sinus Ardorum')],'Snowstreamer':[P('Campaña de Twitch (diciembre de 2024)')],'Warp loader':[CF('Phaenna'),MB2('Phaenna')],'Chandelier of First Light':[('Logro','Faerie Favors',0)],'Volatile gravity vacuum suit':[CF('Oizys'),MB2('Oizys')],'Hydra':[('Logro','Requiere A Beast in the Hand V. Se recoge con Kornago Merchant, Bentbranch Meadows',0)],'Cosmic armored weapon beta':[CF('Auxesia'),MB2('Auxesia')]},
'minion':{'Midgardsormr':[('Quest','The Rising Chorus',0)],'Demon box':[('Otros','Asistir a una Ceremony of Eternal Bonding (Gold o Platinum)',0)],'Bridesmoogle':[('Otros','Asistir a una Ceremony of Eternal Bonding (Platinum)',0)],'Weatherproof gaelicat':[KF],'Petit pteranodon':[KF],'Trike':[KF],'Micro rover':[CF('Sinus Ardorum')],'Model suit':[CF('Phaenna')],'Droningway':[CF('Oizys')],'Lite-loader':[CF('Auxesia')],'Little mermaid':[('Variant y Criterion',"The Merchant's Tale",0)],'Laudouble':[('Otros',"Kornago Merchant, tras superar Second Master's Board de Crucible Reforged II",0)]},
'emote':{'Embrace':[('Tienda online','Ceremony of Eternal Bonding (dinero real)',0)],'Fist Bump':[P('Recruit a Friend')],'Eat Apple':[KF],'Eat Chicken':[P('KFC (Japón) o Jollibee (Norteamérica)')],'Drink Green Tea':[],'Eat Taco':[('Artesanía y recolección','Custom Deliveries: quest A Dream Realized (Tiisol Ja, nivel 5)',0)],'Zantetsuken':[P('Figura Meister Quality de Odin')],'Diamond Dust':[P('Figura Meister Quality de Shiva')],'Water Flip':[('Quest','In Soroban We Trust',0)],'Ultima':[P('Figura Meister Quality de Ultima')],'Tomestone':[('Otros','Registrarse en la Companion App',0)],'Tomescroll':[('Otros','Registrarse en la Companion App',0)],'Simulation M':[P('Figura Meister Quality de Omega')],'Simulation F':[P('Figura Meister Quality de Omega')],'Sundering':[P('Figura Meister Quality de Hydaelyn y Zodiark')],'Visage Capture':[CF('Sinus Ardorum')],'Limber Up':[CF('Phaenna')],'Show Right':[('Evento','Make It Rain (2022)',1),SH],'Read':[('Cosmic Exploration','Auxesia: Silver y Gold Ancient Record',0),('Restauración de Ishgard','Fête Present',0)]},
'fashion':{'Great Paraserpent':[P('Eventos de comunidad')],'Mandragora Parasol':[],'Loparasol':[CF('Sinus Ardorum')],'Corvosi Parasol':[('Variant y Criterion',"The Merchant's Tale",0)],'Spriggan Parasol':[P('Concurso del Fan Festival 2026')]},
'barding':{'Lominsan Saddle':[('Grand Company','Maelstrom',0)],'Gridanian Saddle':[('Grand Company','Twin Adder',0)],"Ul'dahn Saddle":[('Grand Company','Immortal Flames',0)],'Paladin Barding':[('Otros','Habilidad de chocobo Choco Strike',0)],'Dragoon Barding':[('Otros','Habilidad de chocobo Choco Blast',0)],'White Mage Barding':[('Otros','Habilidad de chocobo Choco Medica',0)],'Behemoth Barding':[P('Edición coleccionista de A Realm Reborn')],'Noble Barding':[P('Eventos de comunidad')],'Cosmic Barding':[CF('Oizys')]},
'face':{'Tinted Sunglasses':[CF('Sinus Ardorum')],'Scaevan Headgear':[CF('Phaenna')],'Holospecs':[CF('Oizys')],'Holovisor':[CF('Oizys')],'Wrap-around Sunglasses':[CF('Auxesia')]},
'hair':{'Strife':[P('Eventos de comunidad')],'Realms-ruffled':[SH],'Tail of the Teller':[SH],'Fit for a Princess':[SH]},'frame':{},'orch':{},'card':{}}
for x in('Paint It Black','Paint It Red','Paint It Yellow'): M['emote'][x]=[('Mapa del tesoro','The Dungeons y The Shifting Oubliettes of Lyhe Ghiah',0)]
for x in('Squats','Push-ups','Sit-ups','Breath Control'): M['emote'][x]=[('Logro','Dear Leader I',0)]
for x in('Red','Black','Yellow'): M['emote'][x+' Ranger Pose A']=[('Evento','Moonfire Faire (2016)',1),SH]
for x in('1','2','3','4'): M['emote']['Jump for Joy '+x]=[SH]
for x in('Divine Arm','Divine Disk','Divine Tiara'): M['emote'][x]=[SH]
for x in('Gridanian Sip',"Ul'dahn Sip",'Lominsan Sip','Gridanian Gulp',"Ul'dahn Gulp"): M['emote'][x]=[('Evento','Starlight Celebration (2025)',1)]
for x in 'Jibanyan|Komasan|Whisper|Blizzaria|Kyubi|Komajiro|Manjimutt|Noko|Venoct|Shogunyan|Hovernyan|Robonyan F-type|USApyon|Lord Enma|Lord Ananta|Zazel|Damona'.split('|'): M['minion'][x]=[('Evento','Colaboración Yo-kai Watch',1)]
for x,t in {'Cait Sith doll':'Reserva de A Realm Reborn','Baby behemoth':'Edición coleccionista de A Realm Reborn','Wind-up Dalamud':'Banda sonora Before Meteor','Wind-up Bahamut':'Banda sonora A Realm Reborn','Wind-up moogle':'Edición coleccionista de A Realm Reborn','Model Enterprise':'Libro de arte The Art of Eorzea','Wind-up delivery moogle':'Peluche Delivery Moogle','Chocobo chick courier':'Reserva de Heavensward','Wind-up Kain':'Edición coleccionista de Heavensward','Peridot Carbuncle':'Peluche Emerald Carbuncle','Heliodor Carbuncle':'Peluche Topaz Carbuncle','Set of Primogs':'Banda sonora Before the Fall','Wind-up Relm':'Libro de arte Stone and Steel','Spoony bard':'Banda sonora Heavensward','Namingway':'Encyclopaedia Eorzea I','Wind-up Hraesvelgr':'Libro de arte The Scars of War','Wind-up Nidhogg':'Banda sonora The Far Edge of Fate','Wind-up Bartz':'Edición coleccionista de Stormblood','Wind-up red mage':'Reserva de Stormblood','Wind-up Yotsuyu':'Libro de arte Western Memories','Wind-up Tsukuyomi':'Banda sonora Stormblood','Baby gremlin':'Reserva de Shadowbringers','Dress-up Tataru':'Libro de arte Eastern Memories','Wind-up Fran':'Edición coleccionista de Shadowbringers','Wind-up Suzaku':'Banda sonora Shadowbringers','Wind-up Dulia-Chai':'Libro de arte Histories Forsaken','Wind-up Palom':'Reserva de Endwalker','Wind-up Porom':'Edición coleccionista de Endwalker','Wind-up Lyna':'Banda sonora Death Unto Dawn','Wind-up Runar':'Libro de arte Histories Unwritten','Wind-up Vrtra':'Banda sonora Endwalker','Wind-up Ragnarok':'Libro de arte Among the Stars','Hydaelyn idol':'Banda sonora Growing Light','Zodiark idol':'Libro de arte Beyond the Veil','Wind-up Fourchenault':'Encyclopaedia Eorzea III','Wind-up Zidane':'Reserva de Dawntrail','Wind-up Garnet':'Edición coleccionista de Dawntrail','Wind-up Zero':'Banda sonora Dawntrail','Wind-up Erenville':'Libro de arte Relics of Heritage','Musical paca':'Banda sonora Trail to the Heavens','Lolly cat':'Libro de arte Relics of Eternity'}.items(): M['minion'][x]=[P(t)]
MC={('emote','Read'):[['Skybuilders\' Scrip',1800]],('emote','Drink Green Tea'):[['Illumed Aetherpool Glass',50]],('face','Oval Spectacles'):[['MGP',100000]],('face','Monocle'):[['Gil',3000]]}
SKIP={('minion','Boon baboon'),('barding','Oriental Barding'),('emote','Snowball')}
IP=[(int(r['StartItemId']),int(r['EndItemId']),r['PatchNo']) for r in load('ItemPatch',L)]
def patch(i):
    i=int(i)
    for a,b,p in IP:
        if a<=i<=b: return p
EM=ix('Emote')
rows=[]
for c in col:
    k=(c['t'],c['n'])
    if '●' in c['n'] or k in SKIP: continue
    src=out(c)
    if not src or (k[0]=='emote' and k[1] in M['emote'] and not src):
        for m,t,l in M[c['t']].get(c['n'],[]): src.append([m,t,0,'',l,''])
    if k in MC:
        cu=MC[k]; src.append([cg(cu[0][0])[1],'',cu,'',0,''])
    if not src and c['t']=='frame':
        n=c['n']
        if 'Yo-kai' in n: src=[['Evento','Colaboración Yo-kai Watch','','',1,'']]
        elif n in('Lauded','Crucible'): src=[]
        elif n=='Ten Year Anniversary': src=[['Evento','Décimo aniversario','','',1,'']]
        elif not n.startswith('Season'): src=[]
        else: src=[['PvP','Crystalline Conflict, clasificatoria'+(' ('+n.split(' ')[1].lower().replace('one','1').replace('two','2').replace('three','3').replace('four','4').replace('five','5').replace('six','6').replace('seven','7').replace('eight','8').replace('nine','9').replace('ten','10')+'.ª temporada)' if n.startswith('Season') else ' (1.ª temporada)'),'','',1,'']]
        for s in src: s[2]=0
    if not src and c['t']=='orch':
        d=c.get('d','');l=0
        if 'promotional' in d or 'item code' in d: src=[['Promoción','Código promocional',0,'',1,'']]
        elif 'treasure hunts' in d: src=[['Mapa del tesoro','Mapas del tesoro',0,'',0,'']]
        elif 'cosmic fortunes' in d: src=[['Cosmic Exploration','Cosmic Fortune: '+re.split(r' (?:in|on) ',d.rstrip('.'))[-1],0,'',0,'']]
        elif 'Kupo' in d: src=[['Restauración de Ishgard',KF[1],0,'',0,'']]
        elif 'Zadnor' in d or 'Bozjan' in d or 'Delubrum' in d: src=[['Bozja',{'Z':'The Dalriada (Zadnor)','D':'Delubrum Reginae','B':'Castrum Lacus Litore'}['Z' if 'Zadnor' in d else 'D' if 'Delubrum' in d else 'B'],0,'',0,'']]
        elif 'Baldesion' in d: src=[['Eureka','The Baldesion Arsenal',0,'',0,'']]
        if 'online store' in d: src=[['Promoción','Tienda online o bonus promocional',0,'',0,'']]
    ps=[patch(i) for i in c['items']]; ps=[p for p in ps if p]
    if ps: p=min(ps,key=lambda x:float(x))
    elif c['t']=='emote':
        v=int(EM[str(c['i'])]['Patch']);p=f'{v//100}.{v%100:02d}'.rstrip('0') if v>=200 else '2.0'
        if p.endswith('.'): p+='0'
    else: p=None   # lo decide fusionar.py
    if c['n'] in('Oval Spectacles','Monocle') : p='7.0'
    rows.append([c['t'],c['i'],c['n'],p,src])
# ---- blue mage
AC=ix('Action');AT=ix('AozActionTransient');PN=ix('PlaceName')
for r in load('AozAction'):
    if r['#'] in('0',) or r['Action'] not in AC or not AC[r['Action']]['Name']: continue
    t=AT[r['#']];lk=t['LocationKey'];lo=t['Location']; s=[]
    if lk=='1' and lo in PN: s=[['Blue Mage','Aprender en '+cl(PN[lo]['Name']),0,'',0,'']]
    elif lk=='4' and lo in CFC: s=[['Blue Mage','Aprender en '+cap(cl(CFC[lo]['Name'])),0,'',0,'']]
    else: s=[['Blue Mage','Tótem de Whalaqee' if lk!='1' else '',0,'',0,'']]; unk[('blu',lk,lo)]+=1
    rows.append(['blu',int(r['#']),cl(AC[r['Action']]['Name']),None,s,int(t['Number'])])
if __name__=='__main__':
    print({k:v for k,v in unk.items() if k and k[0]=='blu'})
    b=[r for r in rows if r[0]=='blu']; print(len(b),[(r[5],r[2],r[4][0][1]) for r in sorted(b,key=lambda r:r[5])][::6], max(r[5] for r in b))
    print('sin fuente',[(r[0],r[2]) for r in rows if not r[4]])
    print(collections.Counter(s[0] for r in rows for s in r[4]))
    print(collections.Counter(cg(s[2][0][0])[0] for r in rows for s in r[4] if s[2]))
    print({n for r in rows for s in r[4] if s[2] for n,a in s[2] if cg(n)[0]=='Otras monedas'}, [ (r[2],s) for r in rows for s in r[4] if s[2] and s[2][0][0]=='MGC'][:3])
    print(collections.Counter(r[0] for r in rows),collections.Counter(int(float(r[3])) for r in rows if r[3]))
    print([ (r[2],s[1]) for r in rows for s in r[4] if s[0]=='Otros'][:60])
pickle.dump(rows,open('rows.pkl','wb'))
