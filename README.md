# RETAGUARDIA

Juego incremental táctico de logística militar y suministros en una guerra contra un
apocalipsis zombie. El jugador dirige la retaguardia: fabrica munición, la paletiza,
la mueve en convoyes y sostiene los sectores del frente.

**Versión actual:** `0.0.1`: arquitectura base, núcleo de simulación determinista y
registro militar de radio. Historial en [CHANGELOG.md](CHANGELOG.md); diseño técnico en
[Docs/ARCHITECTURE.md](Docs/ARCHITECTURE.md).

## Requisitos

| Uso | Herramienta |
|---|---|
| Jugar / editar | Unity 6 (6000.x). C# 9, sin paquetes adicionales en esta versión. |
| Verificación sin Unity | .NET SDK 8, Python 3 |

## Abrir en Unity

1. Unity Hub → *Add project from disk* → carpeta raíz de este repositorio.
   En la primera apertura Unity genera `Packages/` y `ProjectSettings/`: inclúyelos en
   el siguiente commit.
2. Pulsa **Play** en cualquier escena. El host `GameManagerHost` se crea solo, arranca
   el núcleo y vuelca la radio en la consola de Unity con el prefijo `[RADIO]`.
3. Cadencia: selecciona `[RETAGUARDIA] GameManagerHost` en la jerarquía y cambia
   **Speed** (Paused / X1 / X2 / X4) en el Inspector. La sección *Telemetría* muestra
   ciclo, hora de campaña, fase del día y coste por ciclo.
4. Transcripción de radio: `Application.persistentDataPath/RadioLogs/radio_*.log`
   (se conservan las 10 más recientes).
5. Configuración opcional: *Create → Retaguardia → Configuración del núcleo*, guardada en
   `Assets/_Project/Resources/Retaguardia/GameConfig.asset`, o asignada al host.
6. Pruebas: *Window → General → Test Runner → EditMode*.

## Verificar sin Unity

```bash
Tools/verify.sh                  # metas, compilación, pruebas y simulación sin cabeza
dotnet run --project Tools/Dotnet/Headless -c Release -- --hours 72
dotnet run --project Tools/Dotnet/Headless -c Release -- --transcript radio.log
```

## Estructura

```
Assets/_Project/
  Scripts/
    Core/          Núcleo C# puro: GameManager, reloj, ciclos, radio, determinismo, JSON, modificadores
    Data/          Definiciones de datos y cargador/validador del catálogo JSON
    Economy/       Existencias por ubicación, flujos, capacidades
    Progression/   Mejoras (y en fases posteriores investigación, doctrina, repliegue)
    Simulation/    Subsistemas de entorno (calendario de campaña)
    Bootstrap/
      Composition/ Raíz de composición C# pura (compartida por Unity, consola y pruebas)
      Runtime/     Host de Unity (MonoBehaviour), configuración ScriptableObject
    Logistics/ Combat/ Data/ SaveSystem/ UI/ Audio/   Contratos de módulo (README)
  Resources/Retaguardia/Catalog/   Catálogo de diseño en JSON (fuente única de verdad)
  Tests/EditMode/  Pruebas NUnit (Unity Test Runner y dotnet test)
Tools/
  Dotnet/          Proyectos .NET espejo de los .asmdef, pruebas y simulación sin cabeza
  unity_meta.py    Generador/verificador de .meta con GUID estables
  verify.sh        Verificación completa
Docs/              Arquitectura
```
