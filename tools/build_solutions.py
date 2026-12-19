"""Saca de BossMod Reborn (licencia BSD-3) las indicaciones sencillas del tipo «si tienes el debuff X, haz Y» y las
guarda traducidas en solutions.json. Solo se incluyen las que están en TRADUCCIONES (revisadas a mano) y dependen de un
estado sobre ti mismo.

Uso: python3 build_solutions.py <repo de BossmodReborn> <salida.json>
"""
import glob
import json
import os
import re
import sys

# Texto de BossMod -> texto en español (y número mínimo de acumulaciones, si hace falta)
TRADUCCIONES = {
    "Get hit by one Ancient Circle!": "Deja que te dé UN círculo (Ancient Circle) para quitarte el debuff",
    "Go to the glowing sun symbol!": "Ve al símbolo del SOL que brilla",
    "Go to the glowing moon symbol!": "Ve al símbolo de la LUNA que brilla",
    "Pass Prey to a circling mob before Targeting finishes!": "Pasa la marca (Prey) a un enemigo que da vueltas antes de que acabe",
    "Touch a potion chest to cure the poison, avoid the bomb chests!": "Toca un cofre de POCIÓN para curar el veneno (evita los de bomba)",
    "Go to low ground!": "Ve a la zona BAJA",
    "Go to high ground!": "Ve a la zona ALTA",
    "Targeted by missiles!": "Te persiguen los misiles: aléjate del grupo",
    "Headache x3: the next Gobjab stuns you, swap tanks!": "Dolor de cabeza x3: el siguiente golpe te aturde, ¡cambio de tanque!",
    "Stay in your square and destroy your regulator!": "Quédate en tu casilla y destruye tu regulador",
    "Will of the Wind: attack Ul'sanuwa (water), not So'sanuwa!": "Viento: ataca a Ul'sanuwa (agua), no a So'sanuwa",
    "Will of the Water: attack So'sanuwa (wind), not Ul'sanuwa!": "Agua: ataca a So'sanuwa (viento), no a Ul'sanuwa",
    "Leave the quicksand!": "¡Sal de las arenas movedizas!",
    "Kill the crawler holding you!": "Mata al bicho que te tiene atrapado",
    "Go to a cold quadrant!": "Ve a un cuadrante FRÍO",
    "Go to a hot quadrant!": "Ve a un cuadrante CALIENTE",
    "Use Heavenly Sword on the traps and shields!": "Usa Heavenly Sword en las trampas y los escudos",
    "Stand inside boss hitbox to use actions!": "Ponte dentro del círculo del boss para poder usar habilidades",
    "Bait to the back of the train!": "Llévalo a la parte de atrás del tren",
    "Get caught by a ghost": "Deja que te atrape un fantasma",
    "Doom: get out of the puddle!": "Doom: ¡sal del charco!",
    "Toad breath melts a cage, leave one for curtain call": "El aliento de sapo derrite una jaula: deja una para el final",
    "Stand on red (Ireful) side!": "Ponte en el lado ROJO",
    "Stand on white (Sullen) side!": "Ponte en el lado BLANCO",
    # Estados del boss o de tu objetivo
    "Target is invincible - switch target!": "Tu objetivo es invencible: ¡cambia de objetivo!",
    "Target resists ranged - switch target!": "Tu objetivo resiste el daño a distancia: ¡cambia de objetivo!",
    "Target resists magic - switch target!": "Tu objetivo resiste la magia: ¡cambia de objetivo!",
    "Move the bosses apart! ": "¡Separa a los bosses!",
    "Move the bosses apart!": "¡Separa a los bosses!",
    "Next Spark hits 3 times: tank swap!": "El siguiente Spark pega 3 veces: ¡cambio de tanque!",
    "Next Spark hits 2 times: tank swap!": "El siguiente Spark pega 2 veces: ¡cambio de tanque!",
}
STACKS = {"Headache x3: the next Gobjab stuns you, swap tanks!": 3}
# Indicaciones que solo interesan a un rol aunque BossMod no lo filtre
ROLES = {
    "Next Spark hits 3 times: tank swap!": "tank",
    "Next Spark hits 2 times: tank swap!": "tank",
}

COND_RE = re.compile(
    r'(?:else\s+)?if\s*\((?P<c>[^\n]*?SID\.(?P<sid>\w+)[^\n]*?)\)\s*\n?\s*\{?\s*\n?\s*hints\.Add\("(?P<t>[^"{}]{4,120})"')
ENUM_RE = re.compile(r'enum\s+SID\s*:\s*uint\s*\{(?P<body>.*?)\}', re.S)
VAL_RE = re.compile(r'(\w+)\s*=\s*(\d+)')
NS_RE = re.compile(r'^\s*namespace\s+([\w.]+)', re.M)


def main():
    repo, out_path = sys.argv[1], sys.argv[2]
    modules = os.path.join(repo, 'BossMod', 'Modules')
    # SID por namespace
    sids = {}
    for f in glob.glob(os.path.join(modules, '**', '*.cs'), recursive=True):
        s = open(f, encoding='utf-8-sig', errors='ignore').read()
        ns = NS_RE.search(s)
        for e in ENUM_RE.finditer(s):
            d = sids.setdefault(ns.group(1) if ns else '', {})
            for k, v in VAL_RE.findall(e.group('body')):
                d[k] = int(v)

    result, seen = [], set()
    for f in sorted(glob.glob(os.path.join(modules, '**', '*.cs'), recursive=True)):
        s = open(f, encoding='utf-8-sig', errors='ignore').read()
        ns = NS_RE.search(s)
        ns = ns.group(1) if ns else ''
        for m in COND_RE.finditer(s):
            c, sid, text = m.group('c'), m.group('sid'), m.group('t')
            if text not in TRADUCCIONES or c.count('SID.') != 1:
                continue
            if '== null' in c or 'is null' in c:
                continue
            # Sobre quién: tú (0), un enemigo/el boss (1) o tu objetivo (2)
            if re.search(r'\b(actor|pc)\.FindStatus', c):
                subject = 0
            elif re.search(r'\b(boss|Module\.PrimaryActor|PrimaryActor|_boss)\.FindStatus', c):
                subject = 1
            elif re.search(r'\btarget\.FindStatus', c):
                subject = 2
            else:
                continue
            roles = []
            if 'ClassCategory.PhysRanged' in c:
                roles.append('ranged')
            if 'ClassCategory.Caster' in c:
                roles.append('caster')
            if 'ClassCategory.Healer' in c:
                roles.append('healer')
            sid_val = sids.get(ns, {}).get(sid)
            if sid_val is None:
                continue
            enc = ns[len('BossMod.'):] if ns.startswith('BossMod.') else ns
            key = (enc, sid_val, text)
            if key in seen:
                continue
            seen.add(key)
            result.append({
                'Id': f'bm:{enc}:{sid_val}',
                'Encounter': enc,
                'Status': sid_val,
                'Subject': subject,
                'Roles': ROLES.get(text, ','.join(roles)),
                'MinStacks': STACKS.get(text, 0),
                'Cast': 0,
                'Text': TRADUCCIONES[text],
                'Source': 'BossMod',
            })

    # Hecha a mano: Angra Mainyu (Crystal Tower: World of Darkness). Al castear Double Vision (3272) hay que ponerse
    # en el lado del color contrario a tu marca. Sustituye a la versión automática (que no mira el casteo).
    result = [r for r in result if not r['Encounter'].endswith('A31AngraMainyu')]
    for status, text in ((636, 'Ponte en el lado ROJO'), (637, 'Ponte en el lado BLANCO')):
        result.append({
            'Id': f'manual:AngraMainyu:{status}',
            'Encounter': 'RealmReborn.Alliance.A31AngraMainyu',
            'Status': status,
            'Subject': 0,
            'Roles': '',
            'MinStacks': 0,
            'Cast': 3272,
            'Text': text,
            'Source': 'Manual',
        })

    with open(out_path, 'w', encoding='utf-8') as fo:
        json.dump(result, fo, ensure_ascii=False, indent=1)
    print(f'{len(result)} soluciones -> {out_path}')


main()
