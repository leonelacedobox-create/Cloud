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
| C | 0.0.102 | HUD de persecución (`EvacuationHud.tsx`): barra Horda → Vos → Helicóptero, números grandes, tendencia, pulso rojo, bloqueo | Hecho |
| D | 0.0.103 | Audio (`audioEngine.ts`): latido y horda por cercanía, pista local .mp3/.ogg, voz con cola y pausa mínima de 12 s, vibración | Hecho |
| E | 0.0.104 | Cierre (`EvacuationSummary.tsx`): extraído o «BAJA EN COMBATE», km reales al historial, registro, deuda opcional | Hecho |
| F | 0.0.105 | Extras: oleadas, puntos de control, Carga Pesada, Sin radar, Extracción Caliente, post-mortem, panel de prueba | Hecho |
| G | 0.0.107 | Voz de la base: parte de situación cada N min, apoyo según cómo venís, tres historias por la radio, variantes | Hecho |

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
- Brecha: `gap += (v_operador − v_horda × oleada) × dt`, con dt de 5 s como máximo y la brecha en [0, 2 × ventaja]
  (desde el Parche C el piso es el margen de 2 s de horda; ver abajo).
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

**Pendiente para C** (resuelto abajo): con el teléfono acostado (alto < 480 px) la vista en carrera ya se desbordaba
antes del add-on.

## Parche C (C2 0.0.102)

**HUD de persecución** (`EvacuationHud.tsx`), arriba de los números de la carrera:

- Barra a escala: la horda (rojo) a la izquierda, vos (verde) en el medio y el helicóptero (ámbar) a la derecha. Lo
  rojo es la ventaja que le llevás a la horda; lo punteado, lo que falta hasta el helicóptero.
- Dos números grandes: «Horda» (metros de ventaja; en rojo bajo 100 m) y «Extracción» (km que faltan, en ámbar).
- Una línea que dice qué hacer: «Ganás X m/s · seguí así», «Ventaja máxima · sostené el ritmo», «Perdés X m/s · te
  alcanza en m:ss», «Frenado · la horda no espera · te alcanza en m:ss» (bajo 0,5 m/s) y «Pausa táctica · la horda no
  espera». La pausa es solo la del botón (mantener presionado): no hay auto-pausa.
- Cuenta regresiva grande con «Guardá el teléfono», de dónde larga la horda y dónde espera el helicóptero.
- Bajo 50 m: estado «Crítico · la horda encima» con el panel latiendo en rojo (1 s). Con «reducir movimiento» del
  sistema o de la app, el panel queda en rojo fijo.
- Bloqueo anti-toque: el de siempre (`runLock`), que se activa solo en el «ya» de una evacuación real (no en el
  simulacro). Los números siguen a la vista; se desbloquea manteniendo presionado.
- El lector de pantalla anuncia solo los cambios de estado, no cada número.
- El aviso de «sin señal» usa el mismo tope de precisión que el filtro de la evacuación (35 m).
- Al entrar a la vista en carrera, la pantalla vuelve arriba (antes quedaba a la altura de la tarjeta de evacuación).

**Pantallas chicas**: durante una evacuación los números de la carrera van compactos y, en pantallas de 700 px de alto
o menos, se pliegan la fila de promedios (Prom., Últ. km, Kcal, GPS ok), la comparación con la última carrera, los
rótulos de la barra y la línea de velocidades. Medido sin desborde en 320 × 568, 360 × 640 y 390 × 844. Con el teléfono
acostado (844 × 390) o en 320 × 480 la vista se desplaza, como ya pasaba con una carrera normal: la persecución queda
arriba, a la vista. La carrera sin evacuación no cambia.

**Error encontrado y corregido**: con la brecha topeada en 0, cada lectura nueva del GPS (+2 m) volvía a poner la brecha
por encima de cero y reiniciaba los 2 s de margen: alguien más lento que la horda podía no ser atrapado nunca. Ahora
la brecha puede bajar hasta lo que la horda recorre en esos 2 s (negativa por dentro, 0 en pantalla), así que el
margen se consume de verdad. Prueba nueva: «más lento que la horda con lecturas que llegan tarde: igual te atrapa».

**Tocados**: `src/modules/evacuation/EvacuationHud.tsx` (reescrito), `engine.ts` (tendencia y piso de la brecha),
`session.ts` (bloqueo en el «ya»), `src/components/run/LiveRunHud.tsx` (dos props opcionales: tope de precisión y
plegado en pantallas bajas; sin ellas, igual que antes), `src/screens/run/RunScreen.tsx` (pasa las props y vuelve
arriba al entrar), `src/styles/index.css` (animación `evac-pulse`).

## Parche D (C2 0.0.103)

**Voz** (la de la app: `say()`, que en el APK es el TextToSpeech de Android). Todo pasa por una cola
(`callouts.ts`, `createVoiceQueue`) con **12 s como mínimo entre dos frases**; lo más urgente sale primero y lo que
venció esperando turno no se dice.

| Cuándo | Qué dice | Turno |
|---|---|---|
| Al tocar «Iniciar» (o «Simulacro») | «Protocolo de evacuación. Horda a 300 metros, a 7,5 kilómetros por hora. Helicóptero a 3 kilómetros. Guardá el teléfono.» | Ya (corta) |
| El «ya» | «¡Ya! Corré.» | Ya |
| La horda cruza 100 / 50 / 25 / 10 m | «Horda a 100 metros. Apretá el paso.» … «¡Horda a 10 metros! ¡Ahora o nunca!» | Cola, primero |
| Frenado 4 s seguidos (desde 8 s después del «ya») | «Frenaste. La horda no espera.» | Cola |
| Pausa táctica | «Pausa táctica. La horda no espera.» | Cola |
| Km, vuelta y señal GPS de la carrera | Lo de siempre | Cola, última |
| Extracción / atrapado / abortada | «Extracción completada. 3,01 kilómetros reales…» / «Baja en combate…» / «Evacuación abortada…» | Ya |

- Un umbral se dice una vez al cruzarlo hacia abajo; si la ventaja salta de 120 a 40 m se dice solo «50». Se rearma
  cuando la ventaja vuelve a abrirse 10 m o 30 % por encima (el ruido del GPS no lo repite).
- Si dos avisos de la horda caen dentro de los 12 s, se dice el más fresco (el 100 queda reemplazado por el 50).
- Los km, las vueltas y el aviso de señal de la carrera van por la misma cola (enganche `say` de `RunAddon` en
  `src/state/run.ts`; sin evacuación, la carrera habla igual que antes).
- Con «Voz» apagada en Correr no se dice nada; la vibración y el sonido siguen.

**Sonido** (`audioEngine.ts`), en el AudioContext único de la app (el de los pitidos: `audioContext()` en
`src/core/audio/beep.ts`), que se destraba en el mismo toque de «Iniciar»:

- Horda: ruido grave en bucle y un gruñido de dos sierras desafinadas, por un pasa-bajos que se abre a medida que
  se acerca (160 Hz a 250 m, 1760 Hz encima) y un volumen que sube (se oye desde 250 m, muy suave). Respira con un
  trémolo lento.
- Latido: bajo 120 m, de 64 a 150 latidos por minuto; más fuerte cuanto más cerca.
- La voz baja el ambiente mientras habla. Cuenta regresiva: pitidos en 3, 2, 1 y uno agudo en el «ya» (siguen
  «Pitidos» de Correr).
- Final: atrapado, la horda se abalanza y se apaga en 3 s con un zumbido que cae; extracción, se apaga en 1,5 s con
  el arpegio de logro.
- Medido en Chromium con un analizador en la salida: RMS 0,005 con la horda a 150 m, ~0,1 encima, picos hasta 0,79
  (sin saturar), silencio total al terminar.
- Pista local: si existe `src/modules/evacuation/sounds/horda.ogg` (o `.mp3`), reemplaza a la horda sintetizada con
  el mismo filtro y volumen (ver el README de esa carpeta). De fábrica no hay ninguna.
- «Sonido de la horda» (nuevo en la hoja, prendido por defecto; campo `ambience` en `dos:evac`, sigue en `v1`) apaga
  latido y horda. «Probar sonido» toca 4 s de horda a 30 m, dice un aviso y vibra.

**Vibración** (patrones de Ajustes → Patrones de vibración, grupo Carrera; siguen «Vibración en carrera» y la
intensidad; `buzz` ya va en try/catch): largada (martillo), la horda se acerca (triple), crítico (pulso), atrapado
(sirena), extracción (victoria). Distintos entre sí y de los de km, vuelta y señal.

**Pantalla apagada**: si el ambiente no suena (apagado, o el sistema cortó el audio), en crítico la vibración se repite
cada 8 s. Si el sistema cortó el audio con la app oculta, al volver avisa una vez cómo sacar la app de la
optimización de batería. Tras un cierre de la app la evacuación vuelve sin briefing; el ambiente vuelve con el primer
toque (el navegador lo exige).

**Tocados**: `src/state/run.ts` (enganche `say` opcional del add-on), `src/core/audio/beep.ts` (`audioContext()`,
lectura del AudioContext existente), `src/core/audio/haptics.ts` (5 eventos nuevos en el grupo Carrera), `session.ts`
(llama al audio), la hoja (interruptor, «Probar sonido» y la nota de batería), `config.ts` (campo `ambience`).

## Parche E (C2 0.0.104)

**Pantalla de cierre** (`EvacuationSummary.tsx`), arriba del informe de la carrera (que sigue igual: mapa, parciales,
kcal, récords):

- «Extracción completada» (verde), «Baja en combate» (rojo) o «Evacuación abortada» (gris), con una línea que dice
  cómo terminó («La horda te alcanzó a 0,71 km del helicóptero»), la barra final y cuatro datos: recorrido real contra
  la distancia pedida, tiempo en fuga (del «ya» al final), tu ritmo (verde si le ganaste a la horda) y el de la horda.
- Si la carrera se guardó: «La carrera ya está en el historial con sus km y kcal reales». Si el filtro la frenó por
  velocidad de vehículo: espera tu decisión, y si la descartás el resultado tampoco cuenta. Si fue muy corta para el
  historial, el resultado queda anotado igual.
- El simulacro termina con el mismo cierre, sin deuda ni historial.

**Historial**: la carrera queda en el historial de siempre, con sus km y kcal reales (eso ya pasaba desde el Parche B).
Además, en la lista lleva «Evac ✓» (extraído), «Evac ✕» (baja) o «Evac –» (abortada) en lugar de «GPS», y su detalle
muestra el mismo cierre arriba. En Correr, la tarjeta de evacuación suma el registro: «1 extracción · 1 baja · 16,7 km
en fuga · 1,3 km de deuda».

**Registro** (`results.ts`): cada evacuación con GPS que termina deja un resultado en `dos:evac` (campo `log`, nuevo y
opcional: el formato sigue en `v1`; un dato roto se descarta, nunca se inventa deuda; tope de 300). Se anota antes de
cerrar la carrera y la carrera le pone su id al guardarse. Abortada con «Finalizar»: se anota. Descartada: no. Borrar
la carrera del historial se lleva su resultado y su deuda (se cuentan solo los de carreras que siguen ahí). Al
combinar un respaldo, la configuración queda la del teléfono y los resultados se unen sin repetir.

**Deuda si te atrapan** (opcional, apagada de fábrica): una baja en combate anota como deuda lo que faltaba hasta el
helicóptero, redondeado hacia arriba a 0,1 km (mínimo 0,1). Entra al libro de deuda de la app (`computeDebt`, nuevo
parámetro opcional `extra`) el mismo día, después de lo que ese día ya pagó: los km de esa carrera siguen pagando lo
anterior, y desde el día siguiente los km pagan también esta. Genera interés como cualquier deuda. En la tarjeta «KM
de deuda» aparece como «Baja en combate». La notificación de la baja lo dice.

**Corregido**: descartar la carrera en plena evacuación dejaba la evacuación «abortada» guardada en disco sin informe
que la mostrara; ahora se borra.

**Tocados**: `src/core/discipline/debt.ts` (castigos del mismo día, tipo `evac`), `src/state/debt.ts`
(`setExtraDebt`), `src/components/discipline/DebtCard.tsx` (rótulo «Baja en combate»), `src/state/backup.ts` (combinar
resultados), `src/components/history/RunList.tsx` (etiqueta), `src/components/history/RunDetail.tsx` (cierre arriba),
`src/screens/run/RunScreen.tsx` (cierre arriba del informe), `session.ts` (anota, enlaza y descarta resultados),
`storageAdapter.ts` (campo `log`), `ChaseBar.tsx` (la barra, ahora compartida).

## Parche F (C2 0.0.105)

Cada extra tiene su interruptor en la hoja y **viene apagado**: quien no los prende juega exactamente como en el Parche
E. Los campos nuevos de `dos:evac` (`checkpoints`, `heavyLoad`, `hotExtraction`, `qaPanel` en la configuración; reloj,
frenesíes, controles y muestras en la evacuación en curso; extras, controles, frenesíes, horda más cerca y muestras en
cada resultado) entran con su valor por defecto: el formato sigue en `v1` y un respaldo o una evacuación de antes se
leen igual.

| Extra | Qué hace |
|---|---|
| Oleadas | Frenesí: la horda corre un 35 % más rápido durante 40 s. El primero entre 2 y 3 min después del «ya»; los siguientes, entre 2,5 y 4,5 min después del anterior. El orden sale fijo de la hora de largada: recargar la app no lo cambia. Sin aviso previo; al empezar: «¡Frenesí! La horda acelera. Aguantá 40 segundos.» y vibración «la horda acelera». |
| Puntos de control | Al 25, 50 y 75 % del camino. Cada uno suma 50 m de ventaja (un señuelo; con tope en el doble de la ventaja inicial) y la voz dice las kcal reales hasta ahí: «Punto de control 1 de 3. Señuelo: la horda pierde 50 metros. Llevás 212 kilocalorías.» Vibración propia («Llegada», patrón nuevo). En la barra, una marca ámbar por cada control que falta. |
| Carga pesada | Contra la horda tu velocidad cuenta al 90 %: hay que correr un 11 % más rápido que ella (a 7,5 km/h, 8,33 km/h o 7:12 /km). Las kcal y los km del historial no cambian (la app no sabe cuánto peso llevás). El HUD muestra la velocidad real y la que cuenta. |
| Extracción caliente | En el último 20 % del camino (500 m como máximo) la horda corre un 25 % más rápido. Con un frenesí encima no se suman: manda el más fuerte. Tramo rojo antes del helicóptero en la barra; al entrar: «Extracción caliente. Últimos 500 metros: la horda acelera. Dalo todo.» |
| Sin radar | El HUD no muestra los metros de la horda: «Lejos» (150 m o más), «Cerca» o «Encima» (bajo 50 m). La barra muestra solo tu avance hacia el helicóptero y la tendencia no da números. La voz, el latido y la vibración siguen avisando como siempre. En el cierre se ve todo. |

**Estado en el HUD**: el frenesí reemplaza al estado («Frenesí · 0:32», en rojo) y la extracción caliente también. La
línea de velocidades suma la de la carga y el control en que vas («control 1/3»). Durante la cuenta regresiva se listan
los extras activados.

**Post-mortem** (`PostMortem.tsx`): una muestra cada 5 s (tiempo, km recorridos, ventaja, velocidad y si la horda iba
acelerada o hubo un control). Al pasar de 240 se descarta una de cada dos, salvo las que marcan algo, y el paso se
duplica: una persecución de 2 h ocupa lo mismo que una de 20 min. En el cierre (y en el detalle de la carrera del
historial) van dos paneles con el mismo eje de tiempo: arriba la ventaja (franja roja: zona crítica; rombos: controles;
punto final verde, rojo o gris según cómo terminó), abajo tu velocidad contra la mínima para no perder terreno (línea
roja punteada). Los tramos con la horda acelerada van rayados en los dos. Tocá o arrastrá para ver cada muestra
(también con las flechas del teclado); «Tabla» las lista todas. Solo las 20 evacuaciones más nuevas guardan sus
muestras (cada una pesa hasta ~6 KB); las anteriores conservan el resto del resultado. El cierre suma «La horda llegó
a» (lo más cerca que estuvo), los controles alcanzados con su bono, los frenesíes y los extras con que se jugó.

**Panel de prueba** (interruptor «Panel de prueba», apagado de fábrica): solo en el simulacro, nunca en una evacuación
real. Además del deslizador de velocidad de 0 a 18 km/h (que ya estaba): «Forzar frenesí» (40 s a +35 %, con o sin
«Oleadas»), «Cortar GPS 15 s» (el motor deja de ver tu avance; la horda sigue; al volver la señal llegan todos los
metros juntos, como con el GPS real) y «Probar voz» (por la misma voz de la app; si «Voz» está apagada en Correr, lo
dice). Muestra el tiempo de persecución y los frenesíes.

**Sin señal de GPS**: sin lecturas hace más de 15 s (el mismo umbral del aviso de la carrera), la tendencia dice «Sin
señal GPS · la horda no espera» en lugar de «Frenado», y la voz no dice «Frenaste»: la horda sigue avanzando igual.

**Error encontrado y corregido** (con el corte de GPS del panel de prueba): los metros que trae la primera lectura
después de un corte (un túnel, el teléfono que se duerme) se tomaban como un salto de más de 25 m/s y no sumaban a la
ventaja, aunque sí a la distancia: tras 15 s sin señal corriendo a 3 m/s perdías esos 45 m frente a la horda. Ahora el
salto se mide desde el último avance real, así que esos metros cuentan; un salto de verdad (500 m en 2 s) sigue sin
contar. La velocidad promedio toma la del corte entero (no marca un pico).

**Corregido también**: con caminos de 2 km o menos, la extracción caliente empezaba justo en el control del 75 % y las
dos vibraciones se pisaban (por eso es el último 20 % y no el 25 %). En el simulacro a 0 km/h el ritmo («--:--/km») se
partía por el guion en 320 px: ahora dice «quieto».

**Tocados**: `config.ts` (4 interruptores y las reglas de los extras), `engine.ts` (oleadas, controles, carga, zona
caliente, muestras, pico medido desde el último avance), `results.ts` (extras, controles, frenesíes, horda más cerca y
muestras en el resultado; solo los 20 más nuevos guardan muestras), `storageAdapter.ts`, `callouts.ts` (frases nuevas y
la horda más fuerte en frenesí), `audioEngine.ts` (avisos de los extras, «Probar voz», sin «Frenaste» sin señal),
`session.ts` (contexto de sonido, corte simulado, frenesí a mano), `ChaseBar.tsx`, `EvacuationHud.tsx` (estado, sin
radar, panel de prueba), `EvacuationSummary.tsx` (datos nuevos del cierre), `EvacuationSetupModal.tsx` (interruptores),
`src/core/audio/haptics.ts` (patrón «Llegada» y dos eventos del grupo Carrera: «la horda acelera» y «punto de control»).
**Creado**: `PostMortem.tsx`.

## Parche G (C2 0.0.107) · Voz de la base

Pedido: más humanidad en la voz, apoyo cada tanto, la distancia de la horda cada 3 minutos (o el tiempo que se elija) y
una historia. Todo pasa por la **misma cola de voz** del Parche D (12 s entre frases, lo urgente primero, lo vencido se
descarta), así que nada pisa un aviso de la horda. Se escucha con «Voz» prendida en Correr. A diferencia de los extras
del Parche F, esto **viene prendido**: es lo que se pidió. Se apaga en la hoja, sección «Voz de la base».

| Qué | Cómo |
|---|---|
| Parte de situación | Cada 3 min de persecución por defecto (No, 1, 2, 3, 5 o 10). «Minuto 6. Horda a 333 metros: te descontaron 17. Faltan 2,2 kilómetros.» Compara con el parte anterior (el primero, con la ventaja inicial): «les sacaste», «te descontaron», «sin cambios», o «la tenés a raya» con la ventaja en su tope. Sin radar, la horda va en palabras (lejos, cerca, encima) que rotan, nunca en metros. Sale también en peligro (es información), pero no en el tramo final (los últimos 300 m como mucho), donde ya hablan el empujón o la extracción caliente. |
| Apoyo | Cada 2 a 4 min (el primero entre 75 y 135 s del «ya»), según cómo venís contra la horda: ganando, perdiendo o parejo (más o menos de 0,7 km/h, con la carga si la hay). Cada tercero, las kcal reales (no en el simulacro); cada cuarto, un consejo de técnica (si no venís perdiendo). 8 frases por estado y 8 consejos, barajados por evacuación: todas antes de repetir y nunca la misma dos veces seguidas. Solo sale con la radio callada 25 s, nada esperando y fuera de peligro (no en crítico, frenesí, extracción caliente, pausa ni sin señal); si no, prueba 20 s después. |
| Alivio y empujón | Al salir de la zona crítica, una frase de alivio. Al 92 % del camino (300 m como mucho), sin extracción caliente: «Faltan 240 metros. Ya se escucha el rotor. Todo lo que te quede.» Van con «Apoyo». |
| Historia | Tres, cada una con su voz: «La muestra» (Vera, desde la base: llevás la última muestra de la vacuna), «Último vuelo» (Ortega, el piloto) y «Radio Faro» (un locutor transmite tu huida en vivo). Presentación a los 20 s del «ya», seis capítulos al 12, 35, 45, 60, 70 y 85 % del camino (lejos de los controles del 25, 50 y 75 %) y un final distinto si llegás o si te atrapan, pegado a la frase de cierre. En crítico o en pleno frenesí la historia espera y después cuenta el último capítulo alcanzado; si un corte de GPS cruza varios de golpe, solo el último. «Rotan» (de fábrica): una distinta en cada evacuación anotada. La evacuación en curso guarda la elegida, así que al recuperar la app sigue la misma y no repite capítulos. |
| Variantes | Los umbrales de la horda (100, 50, 25 y 10 m), «Pausa táctica», «Frenaste» y el fin del frenesí tienen tres versiones que rotan; la primera es la de siempre y el número va siempre. |

**En la hoja**: «Parte de situación · cada cuántos minutos», «Apoyo de la base», «Historia por la radio» y «Escuchar la
radio» (la presentación de la historia que toca, o un parte de ejemplo sin historia; suena aunque «Voz» esté apagada).
**En la cuenta regresiva**: la historia junto a los extras («Historia: La muestra»).

**Formato**: tres campos nuevos en la configuración de `dos:evac` (`reportEveryMin`, `support`, `story`) con su valor
por defecto; lo que no es una opción válida vuelve al defecto. El formato sigue en `v1`. Una evacuación en curso
guardada por la 0.0.106 (con «auto» sin resolver) toma una historia fija por su hora de largada.

**Probado** en una corrida simulada de 3 km (una frase cada 40 a 60 s, ninguna pisada), 2 km sin radar con todos los
extras, una caída y 10 km con parte cada 5 min. Lo que se corrigió al escucharlas: el parte sin radar repetía la misma
frase (ahora rotan las palabras), un capítulo caía en pleno frenesí (ahora espera), con extracción caliente el último
capítulo no se contaba nunca (el tramo caliente ya no lo frena), «ritmo parejo» salía yendo a 7 km/h contra 8 (el
umbral pasó de 1,1 a 0,7 km/h), en 10 km el apoyo se repetía (más frases y los consejos), la ventaja en su tope decía
«sin cambios» (ahora «la tenés a raya») y había un parte de más a 70 m del final. Además, el briefing decía «a 1
kilómetros»: ahora «a 1 kilómetro».

**Creados**: `story.ts` (las tres historias, la rotación y los capítulos), `companion.ts` (parte, apoyo, consejos,
alivio, empujón y la rotación sin repetir), con sus pruebas. **Tocados**: `config.ts` (tres campos),
`callouts.ts` (variantes, «lejos / cerca / encima» compartido con el HUD, «1 kilómetro»), `audioEngine.ts` (la voz de
la base en cada paso, al recuperar la app y «Escuchar la radio»), `session.ts` (la historia de «Rotan» al largar),
`engine.ts` (exporta el número fijo por evacuación), `EvacuationSetupModal.tsx` (sección nueva), `EvacuationHud.tsx`
(historia en la cuenta regresiva).

## Versión

C2 pasa de 0.0.99 a 0.0.100. Con la fórmula anterior del versionCode de Android, (campaña − 1) × 100 + x, la C2 0.0.101
(201) habría chocado con la C3 0.0.1. Desde 0.0.100 es (campaña − 1) × 1000 + x: C2 0.0.100 → 1100, mayor que el 199
de la 0.0.99 instalada, así que el APK nuevo se instala encima sin borrar datos. La pantalla muestra «C2 · v0.0.100».
La candidata a 1.0.0 sigue siendo la 0.0.99 (commit 209e998). `descargas/DEFICIT-OS.apk` sigue al último parche
(0.0.107 → `versionCode` 1107, misma firma): se instala encima como actualización, sin perder datos.
