"""Genera boss_db.json a partir de los enums AID de BossMod / BossmodReborn (licencia BSD-3).

Uso: python3 build_db.py <repo1> [<repo2> ...] <salida.json>
El primer repo tiene prioridad si un ID aparece en varios.
"""
import json
import os
import re
import sys

ENUM_RE = re.compile(r"enum\s+AID\s*:\s*uint\s*\{(.*?)\n\}", re.S)
NS_RE = re.compile(r"namespace\s+([\w.]+)")
LINE_RE = re.compile(r"^\s*(\w+)\s*=\s*(0x[0-9A-Fa-f]+|\d+)\s*,?\s*(?://\s*(.*))?$")
CAST_RE = re.compile(r"(\d+(?:\.\d+)?)(?:\+(\d+(?:\.\d+)?))?s cast")

SKIP_NAMES = re.compile(r"^(AutoAttack|Attack|Teleport|Visual|Unknown|Helper)", re.I)


def split_name(n: str) -> str:
    n = re.sub(r"(AOE|Visual|Helper|Aoe)$", "", n) or n
    return re.sub(r"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ", n).strip()


def nice_encounter(ns: str) -> str:
    parts = ns.split(".")
    if parts and parts[0] == "BossMod":
        parts = parts[1:]
    return " · ".join(parts)


def num(s):
    try:
        return float(s)
    except (TypeError, ValueError):
        return None


FOLLOW_WORDS = [
    (r"knockback", "empuje"), (r"raidwide", "daño a toda la sala"), (r"stack", "juntarse"),
    (r"spread", "separarse"), (r"tankbuster|buster", "tankbuster"), (r"wide aoe", "AoE ancho"),
    (r"donut", "donut"), (r"circle|out\b", "círculo"), (r"cross", "cruz"), (r"cleave", "cleave"),
    (r"cone", "cono"), (r"line|rect", "línea"), (r"explosion|aoe", "explosión"), (r"tower", "torres"),
    (r"front", "delante"), (r"back|behind|rear", "detrás"), (r"sides?", "lados"),
]


def sequence_suffix(comment: str) -> str:
    """'..., followed by knockback' -> ' → empuje'; 'raidwide x7' -> ' ×7'."""
    c = comment.lower()
    out = ""
    m = re.search(r"\bx\s?(\d+)\b|\b(\d+)x\b", c)
    if m:
        n = int(m.group(1) or m.group(2))
        if 2 <= n <= 20:
            out += f" ×{n}"
    m = re.search(r"\b(?:then|followed by)\s+([a-z /-]+)", c)
    if m:
        tail = m.group(1)
        for pat, es in FOLLOW_WORDS:
            if re.search(pat, tail):
                out += f" → luego {es}"
                break
        else:
            out += " → luego otro golpe"
    return out


def describe(comment: str, name: str):
    text = _describe(comment, name)
    if text:
        text += sequence_suffix(comment)
    return text


def _describe(comment: str, name: str):
    """Devuelve un aviso en español o None si no sabemos describirlo."""
    c = comment.lower()
    caster, _, rest = c.partition("->")
    caster = caster.strip()
    target = rest.split(",")[0].strip() if rest else ""
    boss_self = target == "self" and caster.startswith("boss")
    other_self = target == "self" and not caster.startswith(("boss", "helper"))
    extras = []

    # --- Palabras clave que pesan más que la forma ---
    if "enrage" in c or name.lower().startswith("enrage"):
        return "Enrage"
    if "tankbuster" in c or "tank buster" in c or re.search(r"\bbuster\b", c):
        base = "Tankbuster"
        if "shared" in c or "stack" in c:
            base = "Tankbuster compartido"
        elif "cleave" in c or "cone" in c:
            base = "Tankbuster en cono"
        return base
    if "raidwide" in c or "raid-wide" in c:
        return "Daño a toda la sala"
    if "gaze" in c:
        return "Mirada"
    if "tower" in c:
        return "Torres"
    if re.search(r"proximity|distance-based|falloff|damage fall", c):
        return "Daño por proximidad"
    if re.search(r"\bstack\b|\bshare\b|\bshared\b", c):
        return "Juntarse"
    if "spread" in c:
        return "Separarse"
    if "knockback" in c:
        extras.append("empuje")
    if re.search(r"\b(pull|attract|draw-in|draw in)\b", c):
        extras.append("atracción")

    # --- Visuales con pista entre paréntesis ---
    m = re.search(r"visual \(([^)]*)\)", c)
    if m and "single-target" in c:
        hint = m.group(1)
        side = None
        if re.search(r"\bright\b", hint):
            side = "derecha"
        elif re.search(r"\bleft\b", hint):
            side = "izquierda"
        if "cleave" in hint and side:
            return f"Cleave a su {side}"
        if re.search(r"\b(in|inside)\b.*\b(out|outside)\b", hint):
            return "Dentro y luego fuera"
        if re.search(r"\b(out|outside)\b.*\b(in|inside)\b", hint):
            return "Fuera y luego dentro"
        if re.search(r"\b(front|forward)\b", hint) and "back" not in hint:
            return "Ataque frontal"
        if re.search(r"\b(back|rear|behind)\b", hint) and "front" not in hint:
            return "Ataque por detrás"
        return None

    def add_extras(text):
        return text + (" + " + " + ".join(extras) if extras else "")

    # --- Formas ---
    m = re.search(r"range (\d+)(?:\+r)? (\d+)-degree cone", c)
    if m:
        ang = int(m.group(2))
        rear = re.search(r"\b(rear|back|behind|tail)\b", c)
        if ang >= 270:
            return add_extras("Cono gigante")
        if ang >= 180:
            if rear:
                return add_extras("Media sala trasera")
            return add_extras("Frontal (media sala)" if boss_self or caster == "boss" else "Media sala")
        if rear:
            return add_extras(f"Cono desde la cola ({ang}°)")
        return add_extras(f"Cono frontal ({ang}°)" if boss_self else f"Cono ({ang}°)")
    if re.search(r"-degree cone|\bcone\b", c):
        return add_extras("Cono")

    m = re.search(r"range (\d+)-(\d+) donut", c)
    if m or "donut" in c:
        if boss_self:
            return add_extras("Donut alrededor del boss")
        if other_self:
            return add_extras("Donut alrededor del enemigo")
        return add_extras("Donut")

    if "cross" in c and "width" in c:
        return add_extras("Cruz")

    if "rect charge" in c or "charge" in c and "rect" in c:
        return add_extras("Carga en línea")

    m = re.search(r"range (\d+)(?:\+r)? width (\d+) rect", c)
    if m:
        rng, width = int(m.group(1)), int(m.group(2))
        if width >= 40 and rng >= 20:
            if width >= 2 * rng:
                return add_extras("Media sala")
            return add_extras("Barrido de media sala")
        if width >= 10:
            return add_extras("Línea ancha")
        return add_extras("Línea")

    m = re.search(r"range (\d+)(?:\+r)? circle", c)
    if m:
        r = int(m.group(1))
        if r >= 30 and target in ("self", ""):
            return add_extras("Daño a toda la sala")
        if target.startswith("player"):
            return add_extras("Círculos sobre jugadores")
        if target == "location":
            return add_extras("Círculos en el suelo")
        if boss_self or caster == "boss":
            return add_extras(f"Círculo alrededor del boss ({r} m)")
        if other_self:
            return add_extras(f"Círculo alrededor del enemigo ({r} m)")
        return add_extras(f"Círculo ({r} m)")

    if extras:
        return extras[0].capitalize()
    return None


def category(text):
    if text.startswith("Enrage"):
        return "enrage"
    if text.startswith("Daño a toda la sala"):
        return "raidwide"
    if text.startswith("Tankbuster"):
        return "tank"
    if text.startswith(("Juntarse", "Separarse", "Torres", "Círculos sobre jugadores")):
        return "group"
    return "aoe"


def parse_repo(repo, out):
    for root, _, files in os.walk(repo):
        for fn in files:
            if not fn.endswith(".cs"):
                continue
            path = os.path.join(root, fn)
            try:
                src = open(path, encoding="utf-8-sig", errors="replace").read()
            except OSError:
                continue
            if "enum AID" not in src:
                continue
            nsm = NS_RE.search(src)
            enc = nice_encounter(nsm.group(1)) if nsm else fn
            for em in ENUM_RE.finditer(src):
                for line in em.group(1).splitlines():
                    lm = LINE_RE.match(line)
                    if not lm:
                        continue
                    name, val, comment = lm.group(1), lm.group(2), (lm.group(3) or "").strip()
                    aid = int(val, 16) if val.lower().startswith("0x") else int(val)
                    if aid in out or aid == 0 or SKIP_NAMES.match(name):
                        continue
                    cm = CAST_RE.search(comment)
                    if not cm:
                        continue  # sin casteo: no se puede anunciar al empezar
                    cast = float(cm.group(1))
                    text = describe(comment, name)
                    if not text:
                        continue
                    out[aid] = {
                        "ActionId": aid,
                        "ActionName": split_name(name),
                        "Text": text,
                        "Note": enc,
                        "CastTime": cast,
                        "Cat": category(text),
                    }


def main():
    *repos, dest = sys.argv[1:]
    out = {}
    for r in repos:
        before = len(out)
        parse_repo(r, out)
        print(f"{r}: +{len(out) - before}")
    items = sorted(out.values(), key=lambda x: (x["Note"], x["ActionId"]))
    with open(dest, "w", encoding="utf-8") as f:
        json.dump(items, f, ensure_ascii=False, separators=(",", ":"))
    print("total", len(items))


if __name__ == "__main__":
    main()
