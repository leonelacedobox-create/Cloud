# RETAGUARDIA

Juego incremental táctico de logística militar y suministros en una guerra contra un
apocalipsis zombie. El jugador dirige la retaguardia: fabrica munición, la paletiza,
la mueve en convoyes y sostiene los sectores del frente.

**Versión actual:** `0.0.92`. Qué incluye cada versión: [CHANGELOG.md](CHANGELOG.md);
diseño técnico: [Docs/ARCHITECTURE.md](Docs/ARCHITECTURE.md).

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
   el núcleo (o restaura el archivo de campaña) y el **Puesto de Mando** aparece a pantalla
   completa: existencias arriba, secciones a la izquierda, consola de radio abajo.
   La radio también se vuelca en la consola de Unity con el prefijo `[RADIO]`.
3. Cadencia: botones PAUSA/X1/X2/X4 del reloj (o ESPACIO y 1/2/3), o el campo **Speed**
   de `[RETAGUARDIA] GameManagerHost` en el Inspector. Su sección *Telemetría* muestra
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
dotnet run --project Tools/Dotnet/Headless -c Release -- --only Stress --stress-hours 20
dotnet run --project Tools/Dotnet/Headless -c Release -- --only Calibers   # tasación y ensayos de calibres
```

## Estructura

```
Assets/_Project/
  Scripts/
    Core/          Núcleo C# puro: GameManager, reloj, ciclos, radio, determinismo, JSON, modificadores
    Data/          Definiciones de datos y cargador/validador del catálogo JSON
    Economy/       Existencias por ubicación, flujos, capacidades; depósitos, prioridades y límites (Storage/)
    Progression/   Mejoras y autorizaciones (y en fases posteriores investigación, doctrina, repliegue)
    Industry/      Puestos manuales (0.0.7) y, en la fase 2, líneas automáticas
    SaveSystem/    Archivo de campaña, autoguardado, migraciones, progreso fuera de línea
    Presentation/  Modelos de vista del Puesto de Mando (C# puro, probados sin motor)
    UI/Runtime/    Puesto de Mando en UI Toolkit construido en C# (MonoBehaviour)
    Simulation/    Subsistemas de entorno (calendario de campaña)
    Bootstrap/
      Composition/ Raíz de composición C# pura (compartida por Unity, consola y pruebas)
      Runtime/     Host de Unity (MonoBehaviour), configuración ScriptableObject
    Logistics/ Combat/ Audio/   Contratos de módulo (README)
  Resources/Retaguardia/Catalog/   Catálogo de diseño en JSON (fuente única de verdad)
  Resources/Retaguardia/UI/        Hoja de estilo, tema y fuente monoespaciada del Puesto de Mando
  Tests/EditMode/  Pruebas NUnit (Unity Test Runner y dotnet test)
Tools/
  Dotnet/          Proyectos .NET espejo de los .asmdef, pruebas y simulación sin cabeza
  unity_meta.py    Generador/verificador de .meta con GUID estables
  verify.sh        Verificación completa
Docs/              Arquitectura
```
