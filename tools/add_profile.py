#!/usr/bin/env python3
"""Añade (o actualiza) un perfil compartido a partir del código «AVISOSPERFIL1:...» que copia el plugin.

Uso:  python tools/add_profile.py "AVISOSPERFIL1:..."  [id-opcional]
Crea perfiles/<id>.json y actualiza perfiles/indice.json.
"""
import base64, datetime, gzip, json, re, sys, unicodedata
from pathlib import Path

PREFIX = "AVISOSPERFIL1:"
root = Path(__file__).resolve().parent.parent / "perfiles"


def slug(text):
    t = unicodedata.normalize("NFKD", text).encode("ascii", "ignore").decode().lower()
    return re.sub(r"[^a-z0-9]+", "-", t).strip("-") or "perfil"


def main():
    code = sys.argv[1].strip()
    if not code.startswith(PREFIX):
        sys.exit("No es un código de perfil de Avisos de Boss")
    data = json.loads(gzip.decompress(base64.b64decode(code[len(PREFIX):])).decode("utf-8"))
    pid = sys.argv[2] if len(sys.argv) > 2 else slug(data["Name"])
    json.loads(data["Settings"])  # comprobar que los ajustes son JSON válido
    root.mkdir(exist_ok=True)
    (root / f"{pid}.json").write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")

    idx_path = root / "indice.json"
    index = json.loads(idx_path.read_text(encoding="utf-8")) if idx_path.exists() else []
    index = [e for e in index if e["Id"] != pid]
    index.append({
        "Id": pid,
        "Name": data["Name"],
        "Description": data.get("Description", ""),
        "Author": data.get("Author", ""),
        "Updated": datetime.date.today().strftime("%d/%m/%Y"),
        "Callouts": len(data.get("Callouts", [])),
        "Solutions": len(data.get("Solutions", [])),
    })
    index.sort(key=lambda e: e["Name"].lower())
    idx_path.write_text(json.dumps(index, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Perfil «{data['Name']}» guardado como perfiles/{pid}.json ({len(data.get('Callouts', []))} avisos)")


main()
