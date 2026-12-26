"""Une la lista recién generada con la publicada: nada desaparece y lo nuevo queda señalado.
Uso: python fusionar.py <carpeta generada> <carpeta public> <parche>"""
import json, sys, datetime, collections, os

GEN, PUB, PARCHE = sys.argv[1:4]
leer = lambda d, f: json.load(open(os.path.join(d, f), encoding='utf-8'))
FICHEROS = ('coleccion.json', 'reliquias.json', 'logros.json')
ENTRADA = ('mount', 'minion', 'orch', 'emote', 'hair', 'barding', 'fashion', 'face', 'card', 'frame', 'blu', 'ach', 'tit', 'rel')

salida, nuevos, avisos = {}, [], []
for f in FICHEROS:
    antes, ahora = leer(PUB, f), leer(GEN, f)
    clave = lambda o: (o['t'], o['i'])
    A, N = {clave(o): o for o in antes}, {clave(o): o for o in ahora}
    ca, cn = collections.Counter(k[0] for k in A), collections.Counter(k[0] for k in N)
    for t, n in ca.items():
        perdidos = sum(1 for k in A if k[0] == t and k not in N)
        if perdidos > max(5, n * 0.02):
            sys.exit(f'PARADO: en «{t}» faltan {perdidos} de {n}. Los datos han cambiado de formato; la web se queda como estaba.')
        if cn[t] > n * 1.6 + 60:
            sys.exit(f'PARADO: «{t}» pasa de {n} a {cn[t]}. No parece normal; la web se queda como estaba.')
    cambiados = sum(1 for k, o in A.items() if k in N and N[k]['n'].casefold() != o['n'].casefold())
    if cambiados > max(40, len(A) * 0.05):
        sys.exit(f'PARADO: {cambiados} nombres distintos en {f}. Puede que hayan cambiado los números de los objetos.')
    lista = []
    for k, o in N.items():
        v = A.get(k)
        if v is None:
            assert o['t'] in ENTRADA and isinstance(o['i'], int) and o['n'].strip()
            nuevos.append(list(k))
            o['p'] = PARCHE.split('.')[0] + '.0' if o.get('y') else (o.get('p') or PARCHE)
        else:
            # La expansión de logros y títulos es una estimación: se conserva la que ya tenían
            o['p'] = v['p'] if o.get('y') else (o.get('p') or v['p'])
            if not o['s'] and v['s']: o['s'] = v['s']
        lista.append(o)
    # Lo que el generador ya no saca se conserva: puede estar marcado
    lista += [o for k, o in A.items() if k not in N]
    assert all(isinstance(o['p'], str) and o['p'][0].isdigit() for o in lista)
    salida[f] = (lista, antes)

if all(json.dumps(l, sort_keys=True) == json.dumps(a, sort_keys=True) for l, a in salida.values()):
    print('Sin cambios.')
    sys.exit(0)
nombres = {}
for f, (lista, _) in salida.items():
    with open(os.path.join(PUB, f), 'w', encoding='utf-8', newline='\n') as h:
        h.write('[\n' + ',\n'.join(json.dumps(o, ensure_ascii=False, separators=(',', ':')) for o in lista) + '\n]')
    for o in lista: nombres.setdefault(o['t'], {})[str(o['i'])] = o['n']
with open(os.path.join(PUB, 'nombres.json'), 'w', encoding='utf-8', newline='\n') as h:
    json.dump(nombres, h, ensure_ascii=False, separators=(',', ':'))
info = leer(PUB, 'datos.json') if os.path.exists(os.path.join(PUB, 'datos.json')) else {'nuevos': []}
if nuevos: info['nuevos'], info['parche_nuevos'] = nuevos, PARCHE
info['parche'], info['fecha'] = PARCHE, datetime.date.today().isoformat()
with open(os.path.join(PUB, 'datos.json'), 'w', encoding='utf-8', newline='\n') as h:
    json.dump(info, h, ensure_ascii=False, separators=(',', ':'))
print(f'Lista actualizada al parche {PARCHE}: {len(nuevos)} nuevos', dict(collections.Counter(t for t, _ in nuevos)))
