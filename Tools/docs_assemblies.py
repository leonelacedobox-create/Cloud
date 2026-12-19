#!/usr/bin/env python3
"""Regenera en Docs/ARCHITECTURE.md la tabla de ensamblados a partir de los .asmdef.

La tabla vive entre los marcadores <!-- ASSEMBLIES:BEGIN --> y <!-- ASSEMBLIES:END -->.
Uso: python3 Tools/docs_assemblies.py [--check]
"""
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DOC = ROOT / "Docs" / "ARCHITECTURE.md"
BEGIN, END = "<!-- ASSEMBLIES:BEGIN -->", "<!-- ASSEMBLIES:END -->"


def table():
    rows = []
    for path in sorted((ROOT / "Assets").rglob("*.asmdef")):
        d = json.loads(path.read_text(encoding="utf-8"))
        refs = [r.replace("Retaguardia.", "") for r in d.get("references", []) if r.startswith("Retaguardia.")]
        editor = d.get("includePlatforms") == ["Editor"]
        engine = "Editor" if editor else ("no" if d.get("noEngineReferences") else "sí")
        folder = path.parent.relative_to(ROOT / "Assets" / "_Project").as_posix()
        rows.append((d["name"], engine, folder, ", ".join(refs) or "—"))
    out = ["| Ensamblado | Motor | Carpeta | Depende de |", "|---|---|---|---|"]
    out += ["| `{}` | {} | `{}` | {} |".format(*r) for r in rows]
    return "\n".join(out)


def main():
    text = DOC.read_text(encoding="utf-8")
    start, end = text.index(BEGIN) + len(BEGIN), text.index(END)
    new = text[:start] + "\n" + table() + "\n" + text[end:]
    if "--check" in sys.argv:
        sys.exit(0 if new == text else 1)
    DOC.write_text(new, encoding="utf-8")


if __name__ == "__main__":
    main()
