"""Busca en los enums AID de BossMod las habilidades que tienen versiones alternativas
(izquierda/derecha, dentro/fuera, elementos, colores, ancho/estrecho...) y genera
variant_callouts.json para que el plugin avise de cuál ha elegido el boss.

Uso: python3 build_variants.py <carpeta Modules> <salida.json> [namespaces a excluir...]
"""
import json
import os
import re
import sys
from collections import defaultdict

ENUM_RE = re.compile(r"enum\s+AID\s*:\s*uint\s*\{(.*?)\n\}", re.S)
NS_RE = re.compile(r"namespace\s+([\w.]+)")
LINE_RE = re.compile(r"^\s*(\w+)\s*=\s*(0x[0-9A-Fa-f]+|\d+)\s*,?\s*(?://\s*(.*))?$")
CAST_RE = re.compile(r"(\d+(?:\.\d+)?)(?:\+[\d.,]+)?s cast")
TOKEN_RE = re.compile(r"[A-Z]+(?![a-z])|[A-Z][a-z]+|[a-z]+|\d+")

# token -> (categoría, texto en español)
VOCAB = {
    # lados
    "Left": ("side", "izquierda"), "Right": ("side", "derecha"),
    "L": ("side", "izquierda"), "R": ("side", "derecha"),
    # delante / detrás
    "Front": ("fb", "delante"), "Forward": ("fb", "delante"), "Fore": ("fb", "delante"),
    "Back": ("fb", "detrás"), "Backward": ("fb", "detrás"), "Rear": ("fb", "detrás"), "Behind": ("fb", "detrás"), "Aft": ("fb", "detrás"),
    # puntos cardinales
    "North": ("card", "norte"), "South": ("card", "sur"), "East": ("card", "este"), "West": ("card", "oeste"),
    "Northeast": ("card", "noreste"), "Northwest": ("card", "noroeste"), "Southeast": ("card", "sureste"), "Southwest": ("card", "suroeste"),
    "N": ("card", "norte"), "S": ("card", "sur"), "E": ("card", "este"), "W": ("card", "oeste"),
    "NE": ("card", "noreste"), "NW": ("card", "noroeste"), "SE": ("card", "sureste"), "SW": ("card", "suroeste"),
    # dentro / fuera
    "In": ("inout", "dentro"), "Inner": ("inout", "dentro"), "Inside": ("inout", "dentro"),
    "Out": ("inout", "fuera"), "Outer": ("inout", "fuera"), "Outside": ("inout", "fuera"),
    "Near": ("inout", "cerca"), "Far": ("inout", "lejos"),
    # giro
    "CW": ("rot", "sentido horario"), "CCW": ("rot", "sentido antihorario"),
    "Clockwise": ("rot", "sentido horario"), "Counterclockwise": ("rot", "sentido antihorario"),
    # elementos
    "Fire": ("elem", "Fuego"), "Ice": ("elem", "Hielo"), "Wind": ("elem", "Viento"), "Earth": ("elem", "Tierra"),
    "Lightning": ("elem", "Rayo"), "Thunder": ("elem", "Rayo"), "Water": ("elem", "Agua"),
    "Light": ("elem", "Luz"), "Dark": ("elem", "Oscuridad"), "Holy": ("elem", "Sagrado"),
    # colores
    "Red": ("color", "Rojo"), "Blue": ("color", "Azul"), "Green": ("color", "Verde"), "Yellow": ("color", "Amarillo"),
    "Purple": ("color", "Morado"), "White": ("color", "Blanco"), "Black": ("color", "Negro"),
    "Orange": ("color", "Naranja"), "Pink": ("color", "Rosa"),
    # tamaño
    "Wide": ("width", "ancho"), "Narrow": ("width", "estrecho"),
    "Big": ("width", "grande"), "Large": ("width", "grande"), "Small": ("width", "pequeño"),
    # forma
    "Circle": ("shape", "círculo"), "Donut": ("shape", "donut"), "Cross": ("shape", "cruz"),
    # pares / impares
    "Odd": ("parity", "impares"), "Even": ("parity", "pares"),
}
WIDE_TOKENS = {"Wide", "Big", "Large"}
# Tokens cortos: solo cuentan al final del nombre (evita falsos positivos)
SHORT_TOKENS = {k for k in VOCAB if len(k) <= 2 or k in ("CCW",)}
# Palabras de relleno que no distinguen variantes
NOISE = {"AOE", "Aoe", "Visual", "Helper", "First", "Second", "Third", "Rest", "Hit", "Cast", "Telegraph",
         "Instant", "Real", "Fake", "Initial", "Repeat", "Long", "Short", "Fast", "Slow", "Main", "Extra",
         "Boss", "Add", "Adds", "End", "Start"}
SKIP_NAME = re.compile(r"^(AutoAttack|Attack|Teleport|Unknown|Enrage)", re.I)
MIN_CAST = 2.0


def tokens(name):
    return [t for t in TOKEN_RE.findall(name) if not t.isdigit()]


SEQ_LETTERS = {"L": "izquierda", "R": "derecha"}


def analyse(name):
    toks = [t for t in tokens(name) if t not in NOISE]
    variants, stem = [], []
    for i, t in enumerate(toks):
        # códigos como "LR" o "RLR" al final del nombre: secuencia izquierda/derecha
        if i == len(toks) - 1 and len(toks) > 1 and re.fullmatch(r"[LR]{2,4}", t):
            variants.append(t)
            continue
        if t in VOCAB and (t not in SHORT_TOKENS or i == len(toks) - 1) and not (t in SHORT_TOKENS and len(toks) == 1):
            variants.append(t)
        else:
            stem.append(t)
    return tuple(stem), tuple(variants)


COMMENT_WORDS = {
    "left": "izquierda", "right": "derecha", "front": "delante", "forward": "delante", "back": "detrás",
    "backward": "detrás", "behind": "detrás", "rear": "detrás", "north": "norte", "south": "sur", "east": "este",
    "west": "oeste", "in": "dentro", "inside": "dentro", "out": "fuera", "outside": "fuera",
    "sides": "lados", "side": "lado",
    "clockwise": "sentido horario", "counterclockwise": "sentido antihorario", "ccw": "sentido antihorario", "cw": "sentido horario",
}
VISUAL_RE = re.compile(r"visual \(([^)]*)\)", re.I)


def comment_hint(comment):
    m = VISUAL_RE.search(comment)
    if not m:
        return None
    words = re.findall(r"[a-z]+", m.group(1).lower())
    then = re.search(r"\bthen\b|\bfollowed\b", m.group(1), re.I)
    found = []
    for w in words:
        if w in COMMENT_WORDS and (then or COMMENT_WORDS[w] not in found):
            found.append(COMMENT_WORDS[w])
    # "in"/"out" son demasiado comunes en inglés; exigimos que no sean lo único si hay más de 4 palabras
    if not found or (set(found) <= {"dentro", "fuera"} and len(words) > 4):
        return None
    sep = " → " if re.search(r"\bthen\b|\bfollowed\b", m.group(1), re.I) else " y "
    return sep.join(found[:4])


def spaced(stem):
    return " ".join(stem)


def token_value(t):
    if re.fullmatch(r"[LR]{2,4}", t):
        return " → ".join(SEQ_LETTERS[c] for c in t)
    return VOCAB[t][1]


def token_cat(t):
    return "side" if re.fullmatch(r"[LR]{2,4}", t) else VOCAB[t][0]


def join_values(variants):
    """Varias direcciones del mismo tipo en un nombre (InOut, LeftRight...) son una secuencia."""
    vals = [token_value(t) for t in variants]
    cats = [token_cat(t) for t in variants]
    if len(vals) > 1 and len(set(cats)) == 1:
        return " → ".join(vals)
    return " ".join(vals)


def parse_file(src, exclude, out):
    nsm = NS_RE.search(src)
    ns = nsm.group(1) if nsm else ""
    if any(ns.endswith(x) for x in exclude):
        return
    for em in ENUM_RE.finditer(src):
        entries = []
        for line in em.group(1).splitlines():
            lm = LINE_RE.match(line)
            if not lm:
                continue
            name, val, comment = lm.group(1), lm.group(2), (lm.group(3) or "")
            if SKIP_NAME.match(name):
                continue
            cm = CAST_RE.search(comment)
            if not cm or float(cm.group(1)) < MIN_CAST:
                continue
            aid = int(val, 16) if val.lower().startswith("0x") else int(val)
            stem, variants = analyse(name)
            if variants and stem:
                entries.append((aid, stem, variants))
            elif not variants:
                hint = comment_hint(comment)
                if hint and aid not in out:
                    stem_all = tuple(t for t in tokens(name) if t not in NOISE) or (name,)
                    out[aid] = {"Id": aid, "Group": f"{ns}.{''.join(stem_all)}", "Label": spaced(stem_all), "Value": hint}

        families = defaultdict(list)
        for aid, stem, variants in entries:
            families[stem].append((aid, variants))

        for stem, members in families.items():
            if len({v for _, v in members}) < 2:
                continue  # sin alternativas: no hay elección que avisar
            cats = {token_cat(t) for _, v in members for t in v}
            has_width = "width" in cats
            other = cats - {"width"}
            group_key = f"{ns}.{''.join(stem)}"
            label = spaced(stem)
            for aid, variants in members:
                if aid in out:
                    continue
                if has_width and other:
                    # p. ej. FireWide / FireNarrow: solo avisamos de los anchos
                    if not any(t in WIDE_TOKENS for t in variants):  # noqa
                        continue
                    value = join_values([t for t in variants if token_cat(t) != "width"])
                    out[aid] = {"Id": aid, "Group": group_key, "Label": f"{label} (anchos)", "Value": value}
                else:
                    value = join_values(variants)
                    out[aid] = {"Id": aid, "Group": group_key, "Label": label, "Value": value}


def main():
    root, dest, *exclude = sys.argv[1:]
    out = {}
    for d, _, files in os.walk(root):
        for fn in files:
            if fn.endswith(".cs"):
                src = open(os.path.join(d, fn), encoding="utf-8-sig", errors="replace").read()
                if "enum AID" in src:
                    parse_file(src, exclude, out)
    items = sorted(out.values(), key=lambda x: (x["Group"], x["Id"]))
    json.dump(items, open(dest, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
    print("habilidades:", len(items), "grupos:", len({x['Group'] for x in items}),
          "combates:", len({x['Group'].rsplit('.', 1)[0] for x in items}))


if __name__ == "__main__":
    main()
