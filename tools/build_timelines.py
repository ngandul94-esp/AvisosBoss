"""Extrae las líneas de tiempo de los combates de BossMod (archivos *States.cs) y genera timelines.json:
para cada combate, la lista ordenada de habilidades que lanza el boss y cuándo (segundos desde el inicio).

Uso: python3 build_timelines.py <salida.json> <repo1> [<repo2> ...]
Si un combate está en varios repositorios se queda con la línea de tiempo más larga.
"""
import json
import os
import re
import sys

NS_RE = re.compile(r"namespace\s+([\w.]+)")
ENUM_RE = re.compile(r"enum\s+AID\s*:\s*uint\s*\{(.*?)\n\}", re.S)
ENUM_LINE_RE = re.compile(r"^\s*(\w+)\s*=\s*(0x[0-9A-Fa-f]+|\d+)", re.M)
CLASS_RE = re.compile(r"class\s+(\w+)\s*(?:\([^)]*\))?\s*:\s*StateMachineBuilder")
METHOD_RE = re.compile(r"(?:private|public|protected|internal)\s+(?:static\s+)?void\s+(\w+)\s*\(([^)]*)\)\s*\{")
PHASE_RE = re.compile(r"(?:DeathPhase|SimplePhase|SimplePhaseNoBoss)\s*\(\s*[^,]+,\s*(\w+)")

BUILDER = {"Cast", "CastMulti", "CastStart", "CastStartMulti", "CastEnd", "ActorCast", "ActorCastMulti",
           "ActorCastStart", "ActorCastStartMulti", "ActorCastEnd", "ComponentCondition", "Timeout",
           "Condition", "ActorTargetable", "Targetable", "ActorTargetable"}
MAX_EVENTS = 400
MAX_DEPTH = 12


def split_args(s):
    out, depth, cur, quote = [], 0, "", False
    for ch in s:
        if ch == '"' and not cur.endswith("\\"):
            quote = not quote
        if not quote:
            if ch in "([{":
                depth += 1
            elif ch in ")]}":
                depth -= 1
            elif ch == "," and depth == 0:
                out.append(cur.strip())
                cur = ""
                continue
        cur += ch
    if cur.strip():
        out.append(cur.strip())
    return out


def find_call_end(text, start):
    """text[start] == '('; devuelve el índice del ')' que lo cierra."""
    depth, quote = 0, False
    for i in range(start, len(text)):
        ch = text[i]
        if ch == '"' and text[i - 1] != "\\":
            quote = not quote
        if quote:
            continue
        if ch == "(":
            depth += 1
        elif ch == ")":
            depth -= 1
            if depth == 0:
                return i
    return -1


def method_bodies(src):
    bodies = {}
    for m in METHOD_RE.finditer(src):
        name, params = m.group(1), m.group(2)
        i = m.end() - 1
        depth = 0
        for j in range(i, len(src)):
            if src[j] == "{":
                depth += 1
            elif src[j] == "}":
                depth -= 1
                if depth == 0:
                    pnames = [p.strip().split()[-1].split("=")[0].strip() for p in params.split(",") if p.strip()]
                    bodies[name] = (pnames, src[i + 1:j])
                    break
    return bodies


def evaluate(expr, env):
    e = expr.strip()
    if not e:
        return None
    e = re.sub(r"(?<=\d)[fFdD]\b", "", e)
    e = re.sub(r"\b\d+(\.\d+)?f\b", lambda m: m.group(0)[:-1], e)
    for k, v in env.items():
        e = re.sub(rf"\b{re.escape(k)}\b", repr(v), e)
    if not re.fullmatch(r"[\d.\s+\-*/()]+", e):
        return None
    try:
        return float(eval(e, {"__builtins__": {}}, {}))
    except Exception:
        return None


def aid_list(arg, aids):
    names = re.findall(r"AID\.(\w+)", arg)
    return [aids[n] for n in names if n in aids]


def string_arg(args):
    for a in args:
        m = re.fullmatch(r'\$?"([^"]*)"', a.strip())
        if m:
            return m.group(1)
    return None


class Walker:
    def __init__(self, bodies, aids):
        self.bodies = bodies
        self.aids = aids
        self.events = []
        self.t = 0.0

    def run(self, method, args, depth=0):
        if depth > MAX_DEPTH or method not in self.bodies or len(self.events) >= MAX_EVENTS:
            return
        pnames, body = self.bodies[method]
        env = {}
        for i, p in enumerate(pnames):
            if p in ("id",):
                continue
            if i < len(args):
                v = evaluate(args[i], {})
                if v is not None:
                    env[p] = v
        # Recorre las llamadas en orden de aparición
        for m in re.finditer(r"\b(\w+)\s*(?:<[^>]*>)?\s*\(", body):
            name = m.group(1)
            start = body.find("(", m.end() - 1)
            end = find_call_end(body, start)
            if end < 0:
                continue
            raw_args = split_args(body[start + 1:end])
            # descartar llamadas anidadas dentro de lambdas / expresiones ya procesadas
            if name in BUILDER:
                self.builder(name, raw_args, env)
            elif name in self.bodies and name != method and raw_args and raw_args[0].startswith("id"):
                call_args = [str(evaluate(a, env)) if evaluate(a, env) is not None else a for a in raw_args]
                self.run(name, call_args, depth + 1)
            if len(self.events) >= MAX_EVENTS:
                return

    def builder(self, name, args, env):
        def num(i, default=0.0):
            if i < len(args):
                v = evaluate(args[i], env)
                if v is not None:
                    return v
            return default

        label = string_arg(args[2:]) if len(args) > 2 else None
        if name in ("Cast", "CastMulti"):
            aids = aid_list(args[1] if len(args) > 1 else "", self.aids)
            delay, cast = num(2), num(3)
            self.t += delay
            self.add(aids, label, cast)
            self.t += cast
        elif name in ("ActorCast", "ActorCastMulti"):
            aids = aid_list(args[2] if len(args) > 2 else "", self.aids)
            delay, cast = num(3), num(4)
            label = string_arg(args[3:])
            self.t += delay
            self.add(aids, label, cast)
            self.t += cast
        elif name in ("CastStart", "CastStartMulti"):
            aids = aid_list(args[1] if len(args) > 1 else "", self.aids)
            self.t += num(2)
            self.add(aids, string_arg(args[3:]), 0)
        elif name in ("ActorCastStart", "ActorCastStartMulti"):
            aids = aid_list(args[2] if len(args) > 2 else "", self.aids)
            self.t += num(3)
            self.add(aids, string_arg(args[4:]), 0)
        elif name in ("CastEnd", "ActorCastEnd"):
            idx = 1 if name == "CastEnd" else 2
            self.t += num(idx)
            lab = string_arg(args[idx + 1:])
            if lab:
                self.add([], lab, 0)
        elif name in ("ComponentCondition", "Timeout", "Condition"):
            self.t += num(1)
            lab = string_arg(args[2:])
            if lab:
                self.add([], lab, 0)

    def add(self, aids, label, cast):
        self.events.append({"T": round(self.t, 1), "Aids": aids, "Name": name_es(label or ""), "Cast": round(cast, 1)})


NAME_ES = [
    (r"\braidwides?\b", "daño a toda la sala"), (r"\btank ?busters?\b", "tankbuster"), (r"\bstacks?\b", "juntarse"),
    (r"\bspreads?\b", "separarse"), (r"\btowers?\b", "torres"), (r"\bknockbacks?\b", "empuje"),
    (r"\bcleaves?\b", "cleave"), (r"\benrage\b", "enrage"), (r"\bdonuts?\b", "donut"), (r"\bcircles?\b", "círculo"),
    (r"\bcross\b", "cruz"), (r"\bcones?\b", "cono"), (r"\blines?\b", "línea"), (r"\bpuddles?\b", "charcos"),
    (r"\btethers?\b", "tethers"), (r"\bbaits?\b", "baits"), (r"\badds?\b", "adds"), (r"\bgaze\b", "mirada"),
    (r"\bsmall arena\b", "arena pequeña"), (r"\bnormal arena\b", "arena normal"), (r"\bresolve\b", "resolución"),
    (r"\bin\b", "dentro"), (r"\bout\b", "fuera"), (r"\bleft\b", "izquierda"), (r"\bright\b", "derecha"),
    (r"\bfront\b", "delante"), (r"\bback\b", "detrás"), (r"\bsides?\b", "lados"), (r"\bside\b", "lado"),
    (r"\bfirst\b", "primero"), (r"\bsecond\b", "segundo"), (r"\bthird\b", "tercero"), (r"\blast\b", "último"),
    (r"\band\b", "y"), (r"\bthen\b", "luego"), (r"\bwith\b", "con"), (r"\bhit\b", "golpe"),
]


def name_es(name):
    s = name
    for pat, es in NAME_ES:
        s = re.sub(pat, es, s, flags=re.I)
    return s[:1].upper() + s[1:] if s else s


def parse_repo(repo, aid_by_ns, out):
    for root, _, files in os.walk(repo):
        for fn in files:
            if not fn.endswith(".cs"):
                continue
            src = open(os.path.join(root, fn), encoding="utf-8-sig", errors="replace").read()
            if "StateMachineBuilder" not in src:
                continue
            ns_m = NS_RE.search(src)
            cls = CLASS_RE.search(src)
            if not ns_m or not cls:
                continue
            ns = ns_m.group(1)
            aids = aid_by_ns.get(ns)
            if not aids:
                continue
            bodies = method_bodies(src)
            # el constructor no es un método 'void': buscamos las fases en todo el archivo
            phases = PHASE_RE.findall(src)
            if not phases:
                continue
            w = Walker(bodies, aids)
            for p in phases:
                w.run(p, ["id", "0"])
            casts = [e for e in w.events if e["Aids"]]
            if len(casts) < 3:
                continue  # sin línea de tiempo útil (módulos "trivial")
            key = ns.replace("BossMod.", "", 1)
            if key not in out or len(out[key]) < len(w.events):
                out[key] = w.events


def collect_aids(repos):
    by_ns = {}
    for repo in repos:
        for root, _, files in os.walk(repo):
            for fn in files:
                if not fn.endswith(".cs"):
                    continue
                src = open(os.path.join(root, fn), encoding="utf-8-sig", errors="replace").read()
                if "enum AID" not in src:
                    continue
                ns_m = NS_RE.search(src)
                if not ns_m:
                    continue
                d = by_ns.setdefault(ns_m.group(1), {})
                for em in ENUM_RE.finditer(src):
                    for name, val in ENUM_LINE_RE.findall(em.group(1)):
                        d.setdefault(name, int(val, 16) if val.lower().startswith("0x") else int(val))
    return by_ns


def main():
    dest, *repos = sys.argv[1:]
    aid_by_ns = collect_aids(repos)
    out = {}
    for r in repos:
        parse_repo(r, aid_by_ns, out)
    items = [{"Encounter": k, "Events": v} for k, v in sorted(out.items())]
    json.dump(items, open(dest, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
    print("combates con línea de tiempo:", len(items), "pasos:", sum(len(i["Events"]) for i in items))


if __name__ == "__main__":
    main()
