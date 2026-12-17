# Auditoría C2 · v0.0.50: entrenamiento, estado y respaldo

Checkpoint de la mitad del bloque C (entrenamiento complementario, C2 0.0.41–0.0.49). Se revisó lo que se agregó
contra cuatro cosas: que los datos nuevos no se puedan corromper sin que se note, que entren en el respaldo, que se
usen bien con lector de pantalla y en pantallas chicas, y que no engorden el arranque.

## Lo que se agregó en 0.0.41–0.0.49

| Versión | Qué | Dónde guarda |
|---|---|---|
| 0.0.41 | Rutinas express Quema 10 / Quema 15 guiadas | `dos:workouts` (nuevo) + `dos:activeRoutine` (en curso, no se respalda) |
| 0.0.42 | Temporizador HIIT configurable | `dos:workouts`, configuración en `dos:settings.hiit` |
| 0.0.43 | Series × reps por ejercicio, récords | `dos:strength` (igual que antes), plan en `dos:settings.setPlan` |
| 0.0.44 | Reto 100 diario | `dos:strength`, modo y fecha de activación en `dos:settings` |
| 0.0.45 | Descanso activo (1 por semana) | `dos:workouts` (`kind: activeRest`) |
| 0.0.46 | Carga aguda/crónica y fatiga | derivado, sin datos propios; aviso por foto de estado (`dos:events`) |
| 0.0.47 | Calentamiento 3′/5′ | `dos:workouts` (`kind: warmup`) |
| 0.0.48 | Enfriamiento 5′ | `dos:workouts` (`kind: cooldown`) |
| 0.0.49 | Pasos diarios | `dos:days[día].steps` |

Reglas de «día entrenado» después del bloque: correr ≥ 1 km o ≥ 15 min, fuerza ≥ 100 reps equivalentes, ≥ 10 min de
rutina/HIIT/prueba (calentar, enfriar y descanso activo no suman a esto), descanso activo ≥ 20 min con cupo semanal
(uno, lunes a domingo) o ≥ 10.000 pasos cargados. El tilde manual «10k pasos» queda solo para días sin registro.

## Hallazgos y arreglos

1. **Rutina minimizada sin motor** (encontrado en 0.0.47, arreglado ahí): el reloj, la voz y el cierre automático
   vivían dentro de la hoja; al minimizarla se callaba y no se guardaba al terminar. Ahora `Engine` corre fuera de la
   hoja (`src/components/training/RoutineHost.tsx`).
2. **Quema 10 no llegaba a 10 min** (0.0.41): 9:50 completa no salvaba el día. Pasó a 50/10 → 10:00 justos, con test.
3. **Auditoría de integridad ciega a lo nuevo**: `auditData` no miraba sesiones ni pasos. Ahora detecta sesiones con
   fecha futura, de más de 4 h o con más de 3.000 kcal; series de fuerza de más de 1.800 (reps o segundos); pasos
   cargados en días futuros. Todo se repara con punto para deshacer (`src/core/audit/audit.ts`).
4. **Vista previa del respaldo sin sesiones**: importar/combinar mostraba pesajes, carreras, días, fuerza y fotos,
   pero no las sesiones. Se agregó la fila «Sesiones» y un test de combinación por id.
5. **Nombres accesibles que no coincidían con el texto visible** (axe `label-content-name-mismatch`): el botón de
   mantener presionado decía «(mantener presionado)» por lector y «Mantené presionado» en pantalla; el contador de
   reps tenía un nombre propio distinto del número. Ahora el nombre es el texto visible.
6. **Desborde a 320 px** en la tarjeta de pasos (el campo del podómetro empujaba el botón «Cargar»): `min-w-0`.
7. **Peso del paquete principal**: las hojas de HIIT, descanso activo y la consola de fuerza pasaron a carga diferida
   (se precargan en reposo y están en el precache del service worker, así que abren igual sin red).

## Mediciones

| | C2 v0.0.40 | C2 v0.0.50 |
|---|---|---|
| Paquete principal (`index-*.js`) | 529,5 KB · 167,9 KB gzip | 561,3 KB · 179,7 KB gzip |
| Hojas diferidas nuevas | — | HIIT 3,3 KB · descanso activo 2,9 KB · fuerza 8,3 KB |
| Tests unitarios | 527 | 569 (140 archivos) |
| axe (WCAG 2.2 AA + buenas prácticas) en HUD, hojas nuevas, rutina en curso y pausada, Correr con calentamiento; temas Táctico 100 % y Blanco minimal 130 % | — | 0 violaciones |
| Desborde horizontal del HUD a 320 px | — | ninguno |

El paquete principal creció 31,8 KB (11,8 KB gzip) por todo el bloque: motor de rutinas (tiene que estar siempre
cargado para sonar con la hoja minimizada), tarjetas del HUD y la lógica de carga, pasos y reto.

## Regresiones corridas (navegador, build de producción)

Rutina express completa y cortada, pausar, minimizar, recargar a mitad y retomar, saltar (lo salteado no suma),
HIIT con series y pausa larga, plan de series y récords, reto 100 con ritmo del día, descanso activo y cupo
semanal, carga con escalada y 7 días seguidos (avisos una sola vez), calentar con GPS despierto y largar a mitad,
enfriar después de 1 km, pasos con total del podómetro. Respaldo: importar, deshacer importación (exacto), combinar
(exacto al deshacer), copias automáticas, offline con service worker.

## Sin verificar

Todo lo anterior corrió en Chromium con GPS, voz y reloj simulados. Falta en teléfono real: que la voz suene con
la pantalla bloqueada durante una rutina (depende del navegador; el wake lock la mantiene encendida mientras la
app está al frente), los pitidos con el teléfono en silencio y el podómetro (la carga es manual: la web no lee los
pasos del sistema).
