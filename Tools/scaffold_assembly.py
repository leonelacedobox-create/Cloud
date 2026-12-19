#!/usr/bin/env python3
"""Crea o actualiza un ensamblado del juego: .asmdef en Assets y .csproj espejo en Tools/Dotnet.

Uso:
    python3 Tools/scaffold_assembly.py <Nombre> <carpeta-en-Scripts> [--refs A,B] [--engine]

Ejemplo:
    python3 Tools/scaffold_assembly.py Economy Economy --refs Core,Data

<Nombre> produce el ensamblado "Retaguardia.<Nombre>". Sin --engine, el ensamblado es C# puro
(noEngineReferences) y se añade a la solución .NET; con --engine solo se crea el .asmdef.
"""

import argparse
import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SCRIPTS = ROOT / "Assets" / "_Project" / "Scripts"
DOTNET = ROOT / "Tools" / "Dotnet"

CSPROJ = """<Project Sdk="Microsoft.NET.Sdk">
  <!-- Espejo de Assets/_Project/Scripts/{folder}/{asm}.asmdef. -->
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <AssemblyName>{asm}</AssemblyName>
    <RootNamespace>{asm}</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$(ProjectScripts){folder}/**/*.cs" />
  </ItemGroup>
  <ItemGroup>
{refs}
  </ItemGroup>
</Project>
"""


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("name")
    parser.add_argument("folder")
    parser.add_argument("--refs", default="")
    parser.add_argument("--engine", action="store_true")
    args = parser.parse_args()

    asm = "Retaguardia." + args.name
    refs = [r for r in args.refs.split(",") if r]
    folder = SCRIPTS / args.folder
    folder.mkdir(parents=True, exist_ok=True)

    asmdef = {
        "name": asm,
        "rootNamespace": asm,
        "references": ["Retaguardia." + r for r in refs],
        "includePlatforms": [],
        "excludePlatforms": [],
        "allowUnsafeCode": False,
        "overrideReferences": False,
        "precompiledReferences": [],
        "autoReferenced": True,
        "defineConstraints": [],
        "versionDefines": [],
        "noEngineReferences": not args.engine,
    }
    path = folder / (asm + ".asmdef")
    path.write_text(json.dumps(asmdef, indent=4, ensure_ascii=False) + "\n", encoding="utf-8")
    print("asmdef: " + str(path.relative_to(ROOT)))

    if args.engine:
        return

    project_dir = DOTNET / args.name
    project_dir.mkdir(parents=True, exist_ok=True)
    ref_lines = "\n".join(
        '    <ProjectReference Include="../{0}/Retaguardia.{0}.csproj" />'.format(r) for r in refs)
    csproj = project_dir / (asm + ".csproj")
    csproj.write_text(CSPROJ.format(folder=args.folder, asm=asm, refs=ref_lines), encoding="utf-8")
    print("csproj: " + str(csproj.relative_to(ROOT)))
    subprocess.run(["dotnet", "sln", str(DOTNET / "Retaguardia.sln"), "add", str(csproj)],
                   check=True, stdout=subprocess.DEVNULL)


if __name__ == "__main__":
    main()
