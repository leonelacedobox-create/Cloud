#!/usr/bin/env python3
"""Actualiza GameVersion.cs a la versión indicada (p. ej. 0.0.7)."""
import re
import sys
from pathlib import Path

path = Path(__file__).resolve().parent.parent / "Assets/_Project/Scripts/Core/GameVersion.cs"
version = sys.argv[1]
major, minor, patch = (int(p) for p in version.split("."))
text = path.read_text(encoding="utf-8")
text = re.sub(r"public const int Major = \d+;", "public const int Major = %d;" % major, text)
text = re.sub(r"public const int Minor = \d+;", "public const int Minor = %d;" % minor, text)
text = re.sub(r"public const int Patch = \d+;", "public const int Patch = %d;" % patch, text)
text = re.sub(r'public const string Current = "[^"]+";', 'public const string Current = "%s";' % version, text)
path.write_text(text, encoding="utf-8")

readme = path.parents[4] / "README.md"
if readme.exists():
    body = readme.read_text(encoding="utf-8")
    body = re.sub(r"\*\*Versión actual:\*\* `[^`]+`", "**Versión actual:** `%s`" % version, body)
    readme.write_text(body, encoding="utf-8")
print("GameVersion -> " + version)
