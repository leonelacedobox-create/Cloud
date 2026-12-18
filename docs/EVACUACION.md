# Protocolo de Evacuación · add-on de persecución

Modo de carrera con una horda detrás y un helicóptero adelante. Entra como módulo aparte sobre la app existente
(`src/modules/evacuation/`), por orden explícita del operador, aunque la 1.0 está congelada desde C2 0.0.96
([FREEZE-1.0.md](FREEZE-1.0.md)). Se hace en micro-parches; cada uno espera el OK del operador antes del siguiente.

## Reglas del add-on

- No se borra ni se reescribe el HUD, el historial, el pesaje, el déficit ni ningún dato guardado.
- Un solo GPS: la evacuación se alimenta del flujo de lecturas de la carrera normal (`onFix` → `handleFix` en
  `src/state/run.ts`). No abre otro `watchPosition`.
- Una sola voz y un solo audio: usa `say()` (en el APK, la voz nativa de Android), `unlockAudio`/pitidos y la
  vibración que ya existen. No crea otro `AudioContext` ni llama a `speechSynthesis` directo.
- Datos propios en `dos:evac` (sobre `{v, data}`, `v1`). Lo que falta o llega roto toma el valor por defecto.
- Los km y kcal reales van siempre al historial de carreras, se llegue o no al helicóptero.

## Parches

| Parche | Versión | Qué | Estado |
|---|---|---|---|
| A | 0.0.100 | Inspección, plan, almacén `dos:evac` con defaults y acceso desde Correr | Hecho |
| B | 0.0.101 | Motor puro (`engine.ts`), clamp de dt, filtro GPS, enganche a la carrera, simulacro, lectura mínima | Hecho |
| C | 0.0.102 | HUD de evacuación (`EvacuationHud.tsx`): brecha, distancia al helicóptero, estado crítico, sin radar | Espera OK |
| D | 0.0.103 | Audio (`audioEngine.ts`): pulso de cercanía, pista local .mp3/.ogg, voz con cola y pausa mínima de 12 s | Espera OK |
| E | 0.0.104 | Cierre (`EvacuationSummary.tsx`): extraído o «BAJA EN COMBATE», km reales al historial, deuda opcional | Espera OK |
| F | 0.0.105 | Extras: oleadas, puntos de control, Carga Pesada, Sin radar, muestras para el post-mortem, panel de prueba | Espera OK |

## Parche A (C2 0.0.100)

**Creados**

- `src/modules/evacuation/config.ts`: formato de la configuración, valores por defecto, topes y cuentas del
  briefing (ritmo de la horda, tiempo a la extracción, tiempo hasta que te alcanzan quieto).
- `src/modules/evacuation/storageAdapter.ts`: almacén `dos:evac` (`v1`) y cómo se cambia.
- `src/modules/evacuation/EvacuationSetupModal.tsx`: tarjeta en Correr y hoja de configuración. «Iniciar evacuación»
  queda deshabilitado hasta el Parche B.
- `src/modules/evacuation/config.test.ts`.

**Tocados (una línea o una entrada cada uno)**

- `src/config/app.ts`: clave `evac` en `STORAGE_KEYS`.
- `src/state/backup.ts`: el almacén entra en los respaldos. Al combinar respaldos queda el del teléfono (es una
  preferencia, como los ajustes).
- `src/core/backup/labels.ts`: rótulo «Evacuación».
- `src/state/sim.ts`: la configuración se conserva al entrar y salir del modo simulación.
- `src/screens/run/RunScreen.tsx`: la tarjeta, debajo de «Registro manual». Nada más de Correr cambia.
- `src/config/freeze.test.ts` y `docs/FREEZE-1.0.md`: el contrato de datos suma `evac` a propósito.
- `android/app/build.gradle` y `README.md`: nueva fórmula del versionCode (abajo).

**Configuración guardada**

| Campo | Rango | Paso | Por defecto |
|---|---|---|---|
| `hordeSpeedKmh` | 4 a 16 km/h (15:00 a 3:45 /km) | 0,5 | 7,5 km/h (8:00 /km) |
| `extractionDistanceKm` | 1 a 21 km | 0,5 | 3 km |
| `initialLeadMeters` | 100 a 1000 m | 50 | 300 m |
| `surgeEnabled` | sí / no | | no |
| `noRadarMode` | sí / no | | no |
| `debtOnCaught` | sí / no | | no |

Compatibilidad: un respaldo de antes del add-on no trae `evac` y se importa igual (la clave queda en sus valores por
defecto). Un campo nuevo en un parche posterior entra con su valor por defecto sin subir la versión; cambiar el
significado de uno existente obliga a `v2` con migración en `parseEvac`.

## Parche B (C2 0.0.101)

**Motor** (`engine.ts`, puro: sin GPS, reloj ni pantalla). Unidades internas en metros y segundos.

- Estados: `COUNTDOWN` (10 s para guardar el teléfono; la horda no se mueve y la largada se corre con el operador),
  `ACTIVE`, `CRITICAL` (brecha < 50 m), `EXTRACTED`, `CAUGHT`, `ABORTED`. `IDLE` = ninguna en curso.
- Brecha: `gap += (v_operador − v_horda × oleada) × dt`, con dt de 5 s como máximo y la brecha en [0, 2 × ventaja].
  Un tramo de más de 25 m/s (medido sobre 1 s como mínimo) no suma; en simulacro no hay tope.
- Extracción: la distancia **real** desde el «ya» llega a la del helicóptero con la brecha > 0.
- Atrapado: brecha en 0 durante 2 s seguidos (margen por el retraso del GPS).
- Filtro GPS de la carrera mientras dura: precisión hasta 35 m (la normal es 30 m); tras 10 s sin una lectura válida,
  hasta 50 m. Velocidad máxima, ruido y re-anclado: los de siempre (11 m/s, más estricto que los 25 m/s pedidos).

**Sesión** (`session.ts`).

- Con GPS: «Iniciar evacuación» larga una carrera libre (sin objetivo, intervalos ni prueba) con el add-on enganchado
  en `src/state/run.ts` (`RunAddon`: filtro propio, sin auto-pausa, aviso tras cada lectura). Un solo `watchPosition`.
- La horda avanza con un reloj de 1 s, haya lecturas o no, y también en pausa: «Pausar» es pausa táctica.
- Al extraer o caer, la carrera se finaliza y se guarda sola: los km y kcal reales van al historial como siempre.
  «Finalizar» a mitad: evacuación abortada, la carrera se guarda igual. Cerrar el informe la olvida.
- La evacuación en curso se copia en `dos:evac` (campo `live`, nuevo y opcional: el formato sigue en `v1`) cada 5 s,
  en cada cambio de estado y al ocultar la app. Si el sistema mata la app, vuelve con su carrera (en pausa): lo
  recorrido no se pierde y la horda no avanza por el tiempo que la app estuvo cerrada.
- Simulacro: misma física sin GPS, con un deslizador de 0 a 18 km/h; no toca el historial ni sobrevive a un cierre.

**Pantalla** (`EvacuationHud.tsx`, versión mínima): en carrera, estado, brecha, distancia al helicóptero y
velocidades, con «Pausa táctica: la horda no espera». En el informe, cómo terminó. Los números de la carrera pasan a
su versión compacta durante la evacuación (como en intervalos) para que entre en 320 × 568.

**Tocados**: `src/state/run.ts` (enganche `RunAddon`; sin add-on la carrera es idéntica), `src/main.tsx` (recuperar la
evacuación tras la carrera), `src/screens/run/RunScreen.tsx` (lectura en carrera, resultado en el informe, pantalla
del simulacro), la hoja de configuración (botón habilitado y simulacro).

**Pendiente para C**: con el teléfono acostado (alto < 480 px) la vista en carrera ya se desbordaba antes del add-on;
la lectura de la evacuación queda arriba, cortada. El HUD del Parche C se diseña también para ese alto.

## Versión

C2 pasa de 0.0.99 a 0.0.100. Con la fórmula anterior del versionCode de Android, (campaña − 1) × 100 + x, la C2 0.0.101
(201) habría chocado con la C3 0.0.1. Desde 0.0.100 es (campaña − 1) × 1000 + x: C2 0.0.100 → 1100, mayor que el 199
de la 0.0.99 instalada, así que el APK nuevo se instala encima sin borrar datos. La pantalla muestra «C2 · v0.0.100».
La candidata a 1.0.0 sigue siendo la 0.0.99 (commit 209e998). `descargas/DEFICIT-OS.apk` sigue al último parche
(0.0.101 → `versionCode` 1101, misma firma): se instala encima como actualización, sin perder datos.
