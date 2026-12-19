#!/usr/bin/env python3
"""Compila fuera de Unity los ensamblados que usan el motor (Bootstrap, UI).

Genera en Tools/Dotnet/UnityLayer un .csproj por cada .asmdef con referencias al motor
(salvo pruebas de Editor), con las mismas fuentes y exactamente sus referencias, sin
transitividad (como en Unity), contra los módulos de UnityEngine de NuGet. Después los
compila con advertencias como error. Un tipo de otro ensamblado usado sin referencia
directa en el .asmdef falla aquí igual que fallaría en el Editor.

Uso: python3 Tools/unity_layer.py [--generate-only]
"""
import json
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "Tools" / "Dotnet" / "UnityLayer"
UNITY_MODULES = "2021.3.33"


def engine_assemblies():
    found = {}
    for path in sorted((ROOT / "Assets").rglob("*.asmdef")):
        d = json.loads(path.read_text(encoding="utf-8"))
        if d.get("noEngineReferences") or d.get("includePlatforms") == ["Editor"]:
            continue
        found[d["name"]] = (path, d)
    return found


def project(name, path, asmdef, engine):
    src = path.parent.relative_to(ROOT).as_posix()
    refs = []
    for ref in asmdef.get("references", []):
        short = ref.split(".", 1)[1]
        if ref in engine:
            refs.append("../{0}/{0}.csproj".format(short))
        else:
            refs.append("../../{0}/{1}.csproj".format(short, ref))
    items = "\n".join('    <ProjectReference Include="{}" />'.format(r) for r in refs)
    return """<Project Sdk="Microsoft.NET.Sdk">
  <!-- Generado por Tools/unity_layer.py desde {src}/{asm}.asmdef. No editar. -->
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <AssemblyName>{name}</AssemblyName>
    <DisableTransitiveProjectReferences>true</DisableTransitiveProjectReferences>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="../../../../{src}/**/*.cs" />
    <PackageReference Include="UnityEngine.Modules" Version="{unity}" />
{items}
  </ItemGroup>
</Project>
""".format(src=src, asm=path.stem, name=name, unity=UNITY_MODULES, items=items)


def main():
    engine = engine_assemblies()
    projects = []
    for name, (path, d) in engine.items():
        short = name.split(".", 1)[1]
        target = OUT / short / (short + ".csproj")
        target.parent.mkdir(parents=True, exist_ok=True)
        text = project(name, path, d, engine)
        if not target.exists() or target.read_text(encoding="utf-8") != text:
            target.write_text(text, encoding="utf-8")
        projects.append(target)
    if "--generate-only" in sys.argv:
        return 0
    for target in projects:
        result = subprocess.run(["dotnet", "build", str(target), "-c", "Release", "--nologo", "-v", "quiet"])
        if result.returncode != 0:
            return result.returncode
        print("CAPA DE MOTOR CONFORME: " + target.stem)
    return 0


if __name__ == "__main__":
    sys.exit(main())
