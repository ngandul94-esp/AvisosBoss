import pickle,json,collections,io,contextlib
with contextlib.redirect_stdout(io.StringIO()):
    from monedas import cg
rows=pickle.load(open('rows.pkl','rb')); out=[]
for r in rows:
    if r[0]=='blu':
        n=r[5]; r[3]='4.45' if n<=49 else '5.15' if n<=80 else '5.45' if n<=104 else '6.45' if n<=124 else None; r[2]=f'{r[2]}'; 
    s=[]
    for c,t,cu,n,l,q in r[4]:
        o={'c':c}
        if t:o['t']=t
        if cu:o['m']=cu;o['g']=cg(cu[0][0])[0]
        if n and not (t and n in t):o['n']=n
        if l:o['l']=1
        if q:o['q']=q.replace('Requiere la quest ','')
        s.append(o)
    out.append({'t':r[0],'i':r[1],'n':r[2],'p':r[3],**({'k':r[5]} if len(r)>5 else {}),'s':s})
# Un tipo nuevo de texto en el juego no debe parar la lista
assert len({(o['t'],o['i']) for o in out})==len(out)
open('site/coleccion.json','w',encoding='utf-8').write('[\n'+',\n'.join(json.dumps(o,ensure_ascii=False,separators=(',',':')) for o in out)+'\n]')
print(len(out))
