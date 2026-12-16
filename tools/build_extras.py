"""Extrae de BossMod los marcadores (IconID), tethers (TetherID) y estados de los bosses (SID) de cada combate
y genera extras.json con un texto en español para cada marcador y tether.

Uso: python3 build_extras.py <salida.json> <repo1> [<repo2> ...]
"""
import json
import os
import re
import sys
from collections import Counter, defaultdict

NS_RE = re.compile(r"namespace\s+([\w.]+)")
LINE_RE = re.compile(r"^\s*(\w+)\s*=\s*(0x[0-9A-Fa-f]+|\d+)\s*,?\s*(?://\s*(.*))?$")
TOKEN_RE = re.compile(r"[A-Z]+(?![a-z])|[A-Z][a-z]+|[a-z]+|\d+")

# palabras clave -> texto (en orden: la primera que encaja gana)
ICON_ES = [
    (r"tank ?buster|buster", "Tankbuster"),
    (r"stack|share|party ?stack|line ?stack|wild ?charge", "Juntarse"),
    (r"spread|bait ?away|baitaway|flare|prey", "Separarse"),
    (r"knock ?back", "Empuje"),
    (r"tower", "Torre"),
    (r"chain", "Cadena"),
    (r"doom|death", "Muerte"),
    (r"rotate ?ccw|counter ?clockwise|\bccw\b", "Gira antihorario"),
    (r"rotate ?cw|clockwise|\bcw\b", "Gira horario"),
    (r"limit ?cut|order|num(ber)?|target ?\d|\b\d\b", "Orden"),
    (r"gaze|eye", "Mirada"),
    (r"donut", "Donut"),
    (r"circle|aoe|puddle", "AoE sobre ti"),
    (r"cone|cleave", "Cono"),
    (r"line|rect|beam", "Línea"),
    (r"meteor", "Meteorito"),
    (r"tether", "Tether"),
]
TETHER_ES = [
    (r"tank ?buster|buster", "Tankbuster"),
    (r"stretch|far", "estíralo"),
    (r"close|near|short", "acércate"),
    (r"bad|danger", "peligroso"),
    (r"good|safe|ok", "bien estirado"),
    (r"chain", "cadena"),
    (r"bait", "bait"),
    (r"stack|share", "juntarse"),
    (r"spread", "separarse"),
    (r"knock ?back", "empuje"),
    (r"\bfire\b", "fuego"), (r"\bice\b", "hielo"), (r"\blightning|thunder\b", "rayo"),
    (r"\bwater\b", "agua"), (r"\bwind\b", "viento"), (r"\bearth\b", "tierra"),
    (r"\blight\b", "luz"), (r"\bdark\b", "oscuridad"),
]
SKIP = re.compile(r"^(Unknown|Unk|_|Visual|Gen)", re.I)


def spaced(name):
    return " ".join(t for t in TOKEN_RE.findall(name))


def translate(name, table, prefix):
    words = spaced(name).lower()
    num = re.search(r"(\d+)$", name)
    for pat, es in table:
        if re.search(pat, words):
            if es == "Orden" and num:
                return f"Orden {num.group(1)}"
            return es if prefix is None else f"{prefix}: {es}"
    rest = re.sub(r"^tether\s*", "", spaced(name), flags=re.I) or spaced(name)
    return (prefix + ": " if prefix else "") + rest


def enc_key(ns):
    parts = ns.split(".")
    if parts and parts[0] == "BossMod":
        parts = parts[1:]
    return " · ".join(parts)


MODINFO_RE = re.compile(r"\[ModuleInfo\((.*?)\)\]", re.S)


def parse_modules(repos):
    """Para cada combate: tipo de contenido, id del contenido (ContentFinderCondition) y del boss (BNpcName)."""
    mods = {}
    for repo in repos:
        for root, _, files in os.walk(repo):
            for fn in files:
                if not fn.endswith(".cs"):
                    continue
                src = open(os.path.join(root, fn), encoding="utf-8-sig", errors="replace").read()
                if "[ModuleInfo(" not in src:
                    continue
                ns_m = NS_RE.search(src)
                if not ns_m:
                    continue
                enc = enc_key(ns_m.group(1))
                for m in MODINFO_RE.finditer(src):
                    body = m.group(1)
                    gt = re.search(r"GroupType\s*=\s*BossModuleInfo\.GroupType\.(\w+)", body)
                    gid = re.search(r"GroupID\s*=\s*(\d+)", body)
                    nid = re.search(r"NameID\s*=\s*(\d+)", body)
                    if enc in mods:
                        old = mods[enc]
                        if not old["NameId"] and nid: old["NameId"] = int(nid.group(1))
                        continue
                    mods[enc] = {
                        "Enc": enc,
                        "Type": gt.group(1) if gt else "",
                        "Cfc": int(gid.group(1)) if gid and gt and gt.group(1) == "CFC" else 0,
                        "NameId": int(nid.group(1)) if nid else 0,
                    }
    return list(mods.values())


def parse(repos):
    icons, tethers, statuses = defaultdict(dict), defaultdict(dict), defaultdict(dict)
    for repo in repos:
        for root, _, files in os.walk(repo):
            for fn in files:
                if not fn.endswith(".cs"):
                    continue
                src = open(os.path.join(root, fn), encoding="utf-8-sig", errors="replace").read()
                if not re.search(r"enum (IconID|TetherID|SID)\b", src):
                    continue
                ns_m = NS_RE.search(src)
                if not ns_m:
                    continue
                enc = enc_key(ns_m.group(1))
                for kind, target in (("IconID", icons), ("TetherID", tethers), ("SID", statuses)):
                    for em in re.finditer(rf"enum\s+{kind}\s*:\s*uint\s*\{{(.*?)\n\}}", src, re.S):
                        for line in em.group(1).splitlines():
                            m = LINE_RE.match(line)
                            if not m or SKIP.match(m.group(1)):
                                continue
                            v = int(m.group(2), 16) if m.group(2).lower().startswith("0x") else int(m.group(2))
                            if v == 0:
                                continue
                            target[enc].setdefault(v, (m.group(1), m.group(3) or ""))
    return icons, tethers, statuses


def main():
    dest, *repos = sys.argv[1:]
    icons, tethers, statuses = parse(repos)

    out = {"Icons": [], "Tethers": [], "Statuses": [], "GlobalIcons": {}, "GlobalTethers": {}, "Modules": parse_modules(repos)}
    votes_i, votes_t = defaultdict(Counter), defaultdict(Counter)
    for enc, d in icons.items():
        for v, (name, comment) in d.items():
            es = translate(name, ICON_ES, None)
            out["Icons"].append({"Id": v, "Enc": enc, "Text": es})
            votes_i[v][es] += 1
    for enc, d in tethers.items():
        for v, (name, comment) in d.items():
            es = translate(name, TETHER_ES, "Tether")
            out["Tethers"].append({"Id": v, "Enc": enc, "Text": es})
            votes_t[v][es] += 1
    for enc, d in statuses.items():
        for v, (name, comment) in d.items():
            out["Statuses"].append({"Id": v, "Enc": enc})
    # Texto "más votado" para cuando no sepamos en qué combate estamos
    out["GlobalIcons"] = {str(k): c.most_common(1)[0][0] for k, c in votes_i.items()}
    out["GlobalTethers"] = {str(k): c.most_common(1)[0][0] for k, c in votes_t.items()}
    json.dump(out, open(dest, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
    print("marcadores:", len(out["Icons"]), "tethers:", len(out["Tethers"]), "estados:", len(out["Statuses"]), "módulos:", len(out["Modules"]))


if __name__ == "__main__":
    main()
