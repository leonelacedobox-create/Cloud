#!/usr/bin/env bash
# Verificación completa fuera de Unity:
#   1. .meta de Unity presentes y sin huérfanos
#   2. compilación de todos los ensamblados en C# 9 / netstandard2.1 (advertencias = error)
#   3. pruebas EditMode (NUnit) ejecutadas con dotnet
#   4. simulación sin cabeza del flujo operativo con verificaciones
#   5. capa de motor (Bootstrap, UI) contra UnityEngine, con las referencias exactas del .asmdef
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
SLN="$ROOT/Tools/Dotnet/Retaguardia.sln"

echo "== 1/5 METAS DE UNITY =="
python3 "$ROOT/Tools/unity_meta.py" --check

echo "== 2/5 COMPILACIÓN =="
dotnet build "$SLN" -c Release --nologo -v quiet

echo "== 3/5 PRUEBAS =="
dotnet test "$SLN" -c Release --no-build --nologo -v quiet

echo "== 4/5 SIMULACIÓN SIN CABEZA =="
dotnet run --project "$ROOT/Tools/Dotnet/Headless" -c Release --no-build -- --quiet "$@"

echo "== 5/5 CAPA DE MOTOR =="
python3 "$ROOT/Tools/unity_layer.py"
