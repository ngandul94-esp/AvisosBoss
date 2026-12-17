"""Convierte las líneas de tiempo de cactbot (ui/raidboss/data/**/*.txt, licencia Apache 2.0) al formato del plugin.

Uso: python3 build_cactbot.py <repo de cactbot> <salida.json>

Cada archivo de cactbot es una zona (mazmorra, prueba, raid...) y puede tener varios bosses seguidos; aquí se
parte en un tramo por boss. Solo se guardan los pasos con habilidad (así el texto sale en español con los avisos del
plugin). En el juego, un tramo solo se usa en su zona y solo si BossMod no tiene línea de tiempo para esa zona.
"""
import collections
import glob
import json
import os
import re
import sys

LINE_RE = re.compile(r'^\s*(\d+(?:\.\d+)?)\s+(?:label\s+)?"([^"]*)"(.*)$')
NETREGEX_RE = re.compile(r'\b(?:Ability|StartsUsing|StartsUsingExtra)\s*\{([^}]*)\}')
ID_RE = re.compile(r'\bid:\s*(\[[^\]]*\]|"[^"]*")')
SOURCE_RE = re.compile(r'\bsource:\s*"([^"]*)"')
OLD_SYNC_RE = re.compile(r'sync\s*/([^/]*)/')
OLD_ID_RE = re.compile(r':([0-9A-Fa-f\[\]\-]{3,12}):')
HEX4 = re.compile(r'^[0-9A-Fa-f]{1,6}$')
GAP = 150.0          # segundos sin nada: empieza otro boss
MAX_EVENTS = 500


def expand(pattern):
    """'644[23]' -> ['6442', '6443']; '7A1[0-3]' -> 4 ids; descarta patrones más complicados."""
    pattern = pattern.strip()
    if HEX4.match(pattern):
        return [pattern]
    m = re.match(r'^([0-9A-Fa-f]*)\[([0-9A-Fa-f\-]+)\]([0-9A-Fa-f]*)$', pattern)
    if not m:
        return []
    pre, cls, post = m.groups()
    chars = []
    i = 0
    while i < len(cls):
        if i + 2 < len(cls) and cls[i + 1] == '-':
            a, b = int(cls[i], 16), int(cls[i + 2], 16)
            chars += [format(x, 'X') for x in range(a, b + 1)]
            i += 3
        else:
            chars.append(cls[i])
            i += 1
    return [pre + c + post for c in chars]


def ids_from(rest):
    out, source = [], None
    m = NETREGEX_RE.search(rest)
    if m:
        body = m.group(1)
        idm = ID_RE.search(body)
        if idm:
            for raw in re.findall(r'"([^"]*)"', idm.group(1)):
                for p in raw.split('|'):
                    out += expand(p)
        sm = SOURCE_RE.search(body)
        if sm:
            source = sm.group(1)
    else:
        sm = OLD_SYNC_RE.search(rest)
        if sm:
            for p in OLD_ID_RE.findall(sm.group(1)):
                out += expand(p)
    aids = []
    for h in out:
        try:
            v = int(h, 16)
        except ValueError:
            continue
        if v and v not in aids:
            aids.append(v)
    return aids, source


def zone_ids(repo):
    text = open(os.path.join(repo, 'resources', 'zone_id.ts'), encoding='utf-8').read()
    return {k: int(v) for k, v in re.findall(r"'?(\w+)'?:\s*(\d+),", text)}


def parse_timeline(path):
    title = ''
    events = []
    for line in open(path, encoding='utf-8'):
        if not title and line.startswith('# ') and not line.startswith('# -'):
            title = line[2:].strip()
        m = LINE_RE.match(line)
        if not m:
            continue
        t, name, rest = float(m.group(1)), m.group(2), m.group(3)
        if name.startswith('--'):
            continue
        aids, source = ids_from(rest)
        if not aids:
            continue
        events.append((t, aids, name, source))
    return title, events


def split_bosses(events):
    events = sorted(events, key=lambda e: e[0])
    segs, cur, last = [], [], None
    for e in events:
        if last is not None and e[0] - last > GAP and cur:
            segs.append(cur)
            cur = []
        cur.append(e)
        last = e[0]
    if cur:
        segs.append(cur)
    return [s for s in segs if len(s) >= 4]


def main():
    repo, out_path = sys.argv[1], sys.argv[2]
    zones = zone_ids(repo)
    result = []
    files = 0
    for ts in sorted(glob.glob(os.path.join(repo, 'ui', 'raidboss', 'data', '0[2-7]*', '**', '*.ts'), recursive=True)):
        src = open(ts, encoding='utf-8').read()
        zm = re.search(r'zoneId:\s*ZoneId\.(\w+)', src)
        tm = re.search(r"timelineFile:\s*'([^']+)'", src)
        if not zm or not tm or zm.group(1) not in zones:
            continue
        txt = os.path.join(os.path.dirname(ts), tm.group(1))
        if not os.path.exists(txt):
            continue
        zone = zones[zm.group(1)]
        title, events = parse_timeline(txt)
        segs = split_bosses(events)
        if not segs:
            continue
        files += 1
        rel = os.path.relpath(txt, os.path.join(repo, 'ui', 'raidboss', 'data')).replace(os.sep, '/')
        for n, seg in enumerate(segs):
            boss = collections.Counter(s for _, _, _, s in seg if s).most_common(1)
            t0 = seg[0][0]
            result.append({
                'Encounter': f'cactbot:{zone}:{n}',
                'Zone': zone,
                'Title': title or rel,
                'Boss': boss[0][0] if boss else '',
                'File': rel,
                # Con varias habilidades posibles el nombre inglés de cactbot no sirve: el plugin pone el suyo
            'Events': [{'T': round(t - t0, 1), 'Aids': aids, 'Name': name if len(aids) == 1 else '', 'Cast': 0}
                           for t, aids, name, _ in seg[:MAX_EVENTS]],
            })
    with open(out_path, 'w', encoding='utf-8') as f:
        json.dump(result, f, ensure_ascii=False, separators=(',', ':'))
    print(f'cactbot: {files} zonas, {len(result)} bosses, {sum(len(r["Events"]) for r in result)} pasos -> {out_path}')


main()
