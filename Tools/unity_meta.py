#!/usr/bin/env python3
"""Generador y verificador de archivos .meta de Unity para Assets/.

El repositorio se desarrolla también fuera del Editor de Unity. Este script garantiza
que todo archivo y carpeta bajo Assets/ tenga su .meta con un GUID estable
(derivado de la ruta), de modo que todos los clones compartan los mismos GUID y
Unity no genere metas distintos en cada máquina.

Uso:
    python3 Tools/unity_meta.py            # crea los .meta que falten
    python3 Tools/unity_meta.py --check    # falla (código 1) si falta o sobra alguno
"""

import argparse
import hashlib
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "Assets"
GUID_NAMESPACE = "retaguardia-unity-asset:"

TEXT_EXTENSIONS = {".md", ".txt", ".json", ".bytes", ".csv", ".xml", ".html", ".htm", ".yaml", ".yml", ".fnt"}

FOLDER_TEMPLATE = """fileFormatVersion: 2
guid: {guid}
folderAsset: yes
DefaultImporter:
  externalObjects: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""

SCRIPT_TEMPLATE = """fileFormatVersion: 2
guid: {guid}
MonoImporter:
  externalObjects: {{}}
  serializedVersion: 2
  defaultReferences: []
  executionOrder: 0
  icon: {{instanceID: 0}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""

ASMDEF_TEMPLATE = """fileFormatVersion: 2
guid: {guid}
AssemblyDefinitionImporter:
  externalObjects: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""

TEXT_TEMPLATE = """fileFormatVersion: 2
guid: {guid}
TextScriptImporter:
  externalObjects: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""

DEFAULT_TEMPLATE = """fileFormatVersion: 2
guid: {guid}
DefaultImporter:
  externalObjects: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""

# Tipos que Unity importa con importadores específicos: su .meta debe crearlo el Editor.
EDITOR_ONLY_EXTENSIONS = {
    ".png", ".jpg", ".jpeg", ".tga", ".psd", ".exr", ".hdr", ".wav", ".ogg", ".mp3", ".aif",
    ".fbx", ".obj", ".blend", ".ttf", ".otf", ".unity", ".prefab", ".asset", ".mat", ".anim",
    ".controller", ".mixer", ".uxml", ".uss", ".tss", ".shader", ".shadergraph", ".dll", ".asmref",
}

# Hojas de estilo y plantillas de UI Toolkit se cargan por ruta, no por GUID: un .meta
# generado por el Editor en cada clon no rompe referencias. Lo mismo vale para cualquier
# recurso bajo una carpeta Resources/ (se carga con Resources.Load). Solo avisan.
EDITOR_GENERATED_OK = {".uss", ".uxml", ".tss"}


def editor_meta_is_optional(path: Path) -> bool:
    return path.suffix.lower() in EDITOR_GENERATED_OK or "Resources" in path.relative_to(ASSETS).parts


def is_ignored(path: Path) -> bool:
    """Unity ignora entradas ocultas, terminadas en '~' y carpetas 'cvs'."""
    for part in path.relative_to(ASSETS).parts:
        if part.startswith(".") or part.endswith("~") or part.lower() == "cvs":
            return True
    return False


def guid_for(path: Path) -> str:
    relative = path.relative_to(ROOT).as_posix()
    return hashlib.md5((GUID_NAMESPACE + relative).encode("utf-8")).hexdigest()


def template_for(path: Path):
    if path.is_dir():
        return FOLDER_TEMPLATE
    suffix = path.suffix.lower()
    if suffix == ".cs":
        return SCRIPT_TEMPLATE
    if suffix == ".asmdef":
        return ASMDEF_TEMPLATE
    if suffix in TEXT_EXTENSIONS:
        return TEXT_TEMPLATE
    if suffix in EDITOR_ONLY_EXTENSIONS:
        return None
    return DEFAULT_TEMPLATE


def scan():
    missing, orphans, editor_only = [], [], []
    for path in sorted(ASSETS.rglob("*")):
        if is_ignored(path):
            continue
        if path.suffix == ".meta":
            target = path.with_suffix("")
            if not target.exists():
                orphans.append(path)
            continue
        meta = path.with_name(path.name + ".meta")
        if not meta.exists():
            if template_for(path) is None:
                editor_only.append(path)
            else:
                missing.append(path)
    return missing, orphans, editor_only


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--check", action="store_true", help="solo verificar; no escribir")
    args = parser.parse_args()

    if not ASSETS.is_dir():
        print("No existe Assets/ en " + str(ROOT), file=sys.stderr)
        return 1

    missing, orphans, editor_only = scan()

    for path in editor_only:
        print("AVISO: " + str(path.relative_to(ROOT)) + " requiere que el Editor de Unity genere su .meta.")

    if args.check:
        for path in missing:
            print("FALTA .meta: " + str(path.relative_to(ROOT)))
        for path in orphans:
            print(".meta HUÉRFANO: " + str(path.relative_to(ROOT)))
        blocking = [p for p in editor_only if not editor_meta_is_optional(p)]
        if missing or orphans or blocking:
            return 1
        print("Metas conformes.")
        return 0

    for path in missing:
        meta = path.with_name(path.name + ".meta")
        meta.write_text(template_for(path).format(guid=guid_for(path)), encoding="utf-8", newline="\n")
        print("CREADO " + str(meta.relative_to(ROOT)))
    for path in orphans:
        print(".meta HUÉRFANO (revisar y borrar a mano): " + str(path.relative_to(ROOT)))
    print("{0} .meta creados, {1} huérfanos.".format(len(missing), len(orphans)))
    return 1 if orphans else 0


if __name__ == "__main__":
    sys.exit(main())
