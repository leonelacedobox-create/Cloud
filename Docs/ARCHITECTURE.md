# Arquitectura técnica

## 1. Capas y ensamblados

```
                 ┌────────────────────────────┐
                 │ Retaguardia.Bootstrap      │  Unity: GameManagerHost (MonoBehaviour),
                 │ (Scripts/Bootstrap/Runtime)│  GameConfigAsset (ScriptableObject),
                 └─────────────┬──────────────┘  UnityConsoleLogSink
                               │
                 ┌─────────────▼──────────────┐
                 │ Retaguardia.Composition    │  C# puro: único punto que conoce
                 │ (Scripts/Bootstrap/Comp.)  │  todos los módulos de juego
                 └──────┬──────────────┬──────┘
                        │              │
      ┌─────────────────▼───┐   ┌──────▼──────────────────────────┐
      │ Retaguardia.        │   │ Módulos futuros: Economy (0.0.2),│
      │ Simulation          │   │ Data, Industry, Logistics,       │
      │ (calendario)        │   │ Combat, SaveSystem...            │
      └─────────┬───────────┘   └──────┬──────────────────────────┘
                │                      │
          ┌─────▼──────────────────────▼─────┐
          │ Retaguardia.Core                 │  C# puro, sin dependencias
          │ GameManager · TickEngine ·        │
          │ MilitaryLog · DeterministicRandom │
          └──────────────────────────────────┘
```

| Ensamblado | Motor | Depende de |
|---|---|---|
| `Retaguardia.Core` | no (`noEngineReferences`) | — |
| `Retaguardia.Simulation` | no | Core |
| `Retaguardia.Composition` | no | Core, Simulation (y cada módulo nuevo) |
| `Retaguardia.Bootstrap` | sí | Core, Simulation, Composition |
| `Retaguardia.Tests.EditMode` | Editor | Core, Simulation, Composition |

Reglas:

- **Datos, simulación, estado y presentación separados.** La simulación es C# puro
  (netstandard2.1, C# 9). Los MonoBehaviour solo existen en `Bootstrap` y, desde 0.0.6, en `UI`/`Audio`.
- Los módulos de juego no se referencian entre sí salvo por contratos explícitos; se
  comunican mediante el EventBus (0.0.5) y consultas de solo lectura vía
  `SimulationContext.GetSystem<T>()`.
- Cada `.asmdef` tiene un `.csproj` espejo en `Tools/Dotnet`: el mismo código se compila,
  prueba y ejecuta sin Unity. Si las dependencias de un `.csproj` y su `.asmdef` difieren,
  es un error.

## 2. Núcleo (`GameManager`)

Ciclo de vida: `Created` → `Running` → (`Faulted`) → `Shutdown`.

1. `GameComposition.CreateGame(config)` construye el núcleo e instala los módulos.
2. El host añade sus destinos de radio y llama a `Start()`: se inicializan los subsistemas,
   se emite la secuencia de arranque y el reloj arranca a la cadencia inicial.
3. Cada cuadro, el host llama a `Update(deltaReal)`. Las pruebas y la simulación sin
   cabeza usan `Step(n)`, que ejecuta exactamente `n` ciclos.
4. Una excepción en un subsistema u orden detiene el reloj, emite un parte **FLASH**,
   deja el núcleo en `Faulted` y no se vuelve a simular sobre ese estado.

## 3. Reloj y ciclos (`TickEngine`)

- Paso fijo: 10 ciclos por segundo de simulación (`GameConfig.TicksPerSecond`).
- Cadencias del jugador: pausa, x1, x2, x4. **La cadencia solo cambia cuántos ciclos se
  ejecutan por segundo real; nunca el resultado de un ciclo.**
- El tiempo de simulación y de campaña se derivan del contador entero de ciclos (sin
  deriva de coma flotante).
- Protecciones: cuadros mayores de 0,25 s reales se recortan (`ClampedRealSeconds`);
  más de 40 ciclos por cuadro se descartan (`DroppedTicks`) y se informa por radio.
  Las ausencias largas se recuperan con el progreso offline (0.0.4).
- Pausa limpia: la fracción de ciclo pendiente se descarta al pausar.

Orden dentro de un ciclo:

```
órdenes encoladas (FIFO) → Environment → Production → Logistics → Frontline → Resolution → Reporting
```

Dentro de cada fase, orden por `Order` y después por `Id` (ordinal): el orden de
ejecución no depende del orden de registro.

## 4. Calendario de campaña

- Escala por defecto: 1 s de simulación = 1 min de campaña (un día dura 24 min reales a x1).
- Inicio: D+0 06:00. Fases: AMANECER (06:00), DÍA (07:00–18:59), CREPÚSCULO (19:00),
  NOCHE (20:00–05:59).
- `CampaignCalendarSystem` emite los partes de transición y lleva el cómputo de jornadas
  y noches resistidas.

## 5. Determinismo

Misma semilla + mismas órdenes en los mismos ciclos ⇒ mismo estado, con independencia
de la cadencia y de la frecuencia de cuadros. Entre plataformas distintas (x64 frente a
ARM, Mono frente a IL2CPP) la igualdad bit a bit solo se garantiza si el estado evita
funciones trascendentes (`Math.Sin`, `Math.Exp`...); usar aritmética básica en `double`.

Normas obligatorias para todo subsistema:

1. El estado cambia solo dentro de `Tick` o de una `ISimCommand`.
2. El azar sale únicamente de `SimulationContext.GetRandomStream("<id>")` (xoshiro256**).
   Prohibidos `System.Random`, `UnityEngine.Random`, `DateTime`, `Time.*` y similares.
3. Cálculos con `TickContext.DeltaSeconds`, nunca con tiempo real.
4. Colecciones que alteran el estado se recorren en orden determinista (no iterar
   `Dictionary` para mutar estado sin ordenar las claves).
5. Todo estado que influya en ciclos futuros se vuelca en `IStateHashContributor.WriteStateHash`.

`GameManager.ComputeStateHash()` (FNV-1a 64) combina ciclo, semilla, estado de cada
subsistema y estado de cada flujo de azar. Las pruebas y la simulación sin cabeza
comparan la huella de una partida en tiempo real irregular contra la de un avance directo.

## 6. Registro militar de radio (`MilitaryLog`)

- Memoria circular acotada (1024 partes por defecto) con estadísticas por red y precedencia.
- Redes: SISTEMA, MANDO, INDUSTRIA, LOGÍSTICA, COMBATE, INTELIGENCIA, DOCTRINA.
- Precedencias OTAN: RUTINA (R), PRIORITARIO (P), INMEDIATO (O), FLASH (Z).
- Sello automático con ciclo y hora de campaña del ciclo en ejecución.
- Normas de redacción aplicadas por el propio registro: una línea, mayúsculas, sin
  exclamaciones, punto final.
- Partes idénticos consecutivos dentro de la ventana (50 ciclos) se consolidan (`[x3]`).
- Destinos (`ILogSink`): consola de Unity, transcripción en disco, consola sin cabeza y,
  desde 0.0.6, la consola de radio de la interfaz. Un destino defectuoso no detiene la simulación.

Formato de teletipo:

```
D+0 20:00 P PRIORITARIO MANDO        CENTRO DE OPERACIONES: NOCHE CERRADA. ACTIVIDAD HOSTIL ESPERADA AL ALZA.
```

## 7. Cómo añadir un módulo

1. Carpeta `Assets/_Project/Scripts/<Módulo>/` con `Retaguardia.<Módulo>.asmdef`
   (`noEngineReferences: true`, referencia a `Retaguardia.Core`).
2. Subsistemas derivados de `SimulationSystemBase` con `Id` estable, fase y orden.
3. Un `IGameModule` que los registre; añadirlo en `GameComposition.CreateDefaultModules()`.
4. `.csproj` espejo en `Tools/Dotnet/<Módulo>/`, añadido a `Retaguardia.sln` y referenciado
   desde `Composition` y `Tests`.
5. `python3 Tools/unity_meta.py` para generar los `.meta`; `Tools/verify.sh` debe quedar en verde.

## 8. Versionado

- `GameVersion.Current` refleja la versión del roadmap (`0.0.X`).
- Cada versión deja el proyecto compilando, con pruebas en verde y la simulación sin
  cabeza conforme; se registra en `CHANGELOG.md`.
