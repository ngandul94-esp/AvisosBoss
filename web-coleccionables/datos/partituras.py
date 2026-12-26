import csv,json,os
D=os.environ['FUENTES'].rstrip('/')+'/juego/csv/en/'
rd=lambda f:{r['#']:r for r in csv.DictReader(open(D+f,encoding='utf-8-sig'))}
U,C=rd('OrchestrionUiparam.csv'),rd('OrchestrionCategory.csv')
L=json.load(open('site/coleccion.json'));R=[o for o in L if o['t']=='orch']
def key(o):
    u=U[str(o['i'])];return int(C[u['OrchestrionCategory']]['Order']),int(u['Order']),o['i']
for o in R:
    u=U[str(o['i'])];o['u']=C[u['OrchestrionCategory']]['Name'];n=int(u['Order'])
    if 0<n<65535:o['k']=f'{n:03}'
R.sort(key=key);it=iter(R);L=[next(it) if o['t']=='orch' else o for o in L]
open('site/coleccion.json','w',encoding='utf-8').write('[\n'+',\n'.join(json.dumps(o,ensure_ascii=False,separators=(',',':')) for o in L)+'\n]')
print(len(L),[(o['k'],o['n']) for o in R[:15]]);print(list(dict.fromkeys(o['u'] for o in R)))
