import io,contextlib,json,collections
with contextlib.redirect_stdout(io.StringIO()):
    from tiendas import *
CJ={k:v['Abbreviation'] for k,v in ix('ClassJob').items()};NM={v['Abbreviation']:v['Name'].title() for v in ix('ClassJob').values()}
UP=dict(GLA='PLD',PGL='MNK',MRD='WAR',LNC='DRG',ARC='BRD',CNJ='WHM',THM='BLM',ACN='SMN',ROG='NIN')
C={'59':('Fending','PLD WAR DRK GNB'),'76':('Maiming','DRG RPR'),'65':('Striking','MNK SAM'),'66':('Aiming','BRD MCH DNC'),'103':('Scouting','NIN VPR'),'64':('Healing','WHM SCH AST SGE'),'63':('Casting','BLM SMN RDM PCT BLU')}
IND={'20':'PLD','21':'MNK','22':'WAR','23':'DRG','24':'BRD','25':'WHM','26':'BLM','28':'SMN','29':'SCH','92':'NIN','96':'MCH','98':'DRK','99':'AST','111':'SAM','112':'RDM','149':'GNB','150':'DNC','180':'RPR','38':'PLD','44':'WAR','47':'DRG'}
R=json.load(open('site/reliquias.json'));W={}
for o in R:  # el emparejado categoria-profesion se contrasta con las armas
    i=IT[str(o['i'])]
    if i['ClassJobUse']!='0':
        a=CJ[i['ClassJobUse']];W.setdefault(i['ClassJobCategory'],set()).add(UP.get(a,a))
bad=0
for o in R:
    i=IT[str(o['i'])];u,c=i['ClassJobUse'],i['ClassJobCategory']
    if u!='0': a=CJ[u];o['j']=[UP.get(a,a)]
    elif c in C:
        o['j']=C[c][1].split()
        if ' of ' in o['n'] and C[c][0] not in o['n']: bad+=1;print('?',o['n'],C[c])
    else:
        o['j']=[IND[c]]
        if W.get(c,{IND[c]})!={IND[c]}: bad+=1;print('??',o['n'],c,W[c])
    p=o.get('r','').split(' · ')[0];p=p if p.startswith('Paso') else ''
    o['r']=' · '.join(x for x in(p,', '.join(NM[x] for x in o['j'])) if x)
print('avisos',bad,collections.Counter(x for o in R for x in o['j']))
open('site/reliquias.json','w',encoding='utf-8').write('[\n'+',\n'.join(json.dumps(o,ensure_ascii=False,separators=(',',':')) for o in R)+'\n]')
