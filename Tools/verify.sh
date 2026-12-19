#!/usr/bin/env bash
# Verificación completa fuera de Unity:
#   1. .meta de Unity presentes y sin huérfanos
#   2. compilación de todos los ensamblados en C# 9 / netstandard2.1 (advertencias = error)
#   3. pruebas EditMode (NUnit) ejecutadas con dotnet
#   4. simulación sin cabeza del flujo operativo con verificaciones
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SLN="$ROOT/Tools/Dotnet/Retaguardia.sln"

echo "== 1/4 METAS DE UNITY =="
python3 "$ROOT/Tools/unity_meta.py" --check

echo "== 2/4 COMPILACIÓN =="
dotnet build "$SLN" -c Release --nologo -v quiet

echo "== 3/4 PRUEBAS =="
dotnet test "$SLN" -c Release --no-build --nologo -v quiet

echo "== 4/4 SIMULACIÓN SIN CABEZA =="
dotnet run --project "$ROOT/Tools/Dotnet/Headless" -c Release --no-build -- --quiet "$@"
