# Prueba de estrés (0.0.87)

Misión sintética generada con el código real de la app (`encodeRoute`, `computeSplits`, `bestEffortMs`):
carreras con GPS a 1 punto cada 2 s y ruido de 2 m, una pausa a mitad de cada una; 3 a 6 comidas por día con
macros; pesaje diario; 4 series de fuerza día por medio. Medido con Playwright sobre el build de producción,
iPhone 13 emulado y **CPU 4× más lenta** (teléfono de gama media).

```
npx tsx scripts/stress/gen.ts 1000 1000 /tmp/s1000.json
npm run build && npx vite preview --port 4173
node scripts/stress/run.cjs /tmp/s1000.json 4
```

## Almacenamiento

| Datos | Puntos GPS crudos | localStorage | De eso, carreras |
|---|---|---|---|
| 500 carreras · 600 días | 709 mil | 1,9 MB | 0,9 MB |
| 1000 carreras · 1000 días | 1,4 millones | 3,5 MB | 1,8 MB |

Las rutas se simplifican a 3 m y se guardan como polilínea codificada: 1,4 millones de puntos ocupan 530 mil
caracteres. 1000 carreras son ~4 años corriendo día por medio; entran holgadas en el límite de ~5 millones de
caracteres de localStorage en Chrome. Safari es más estricto: ver 0.0.89.

## Tiempos (CPU ×4)

| | 500 · 600 | 1000 · 1000 |
|---|---|---|
| Recarga → HUD visible | 522 ms | 870 ms |
| Tarea larga máxima al arrancar | 127 ms | 212 ms |
| Memoria JS en el HUD | 13 MB | 18 MB |
| Pestaña Peso (tarea larga máx.) | 100 ms (era 315 ms) | 81 ms |
| Pestaña Historial | 97 ms | 71 ms |
| Pestaña Ajustes | 227 ms | 131 ms |
| Volver al HUD | 138 ms | 201 ms |
| +250 ml de agua (serializa el store de días) | 53 ms | 59 ms |
| Abrir detalle de carrera | 88 ms | 64 ms |

Sin CPU limitada, el análisis completo ocupa 44 ms y Ajustes 84 ms (16 ms leyendo las copias automáticas de
IndexedDB). Volver al HUD es casi todo layout del navegador (17 ms).

## Hallazgos

- **Peso dibujaba los 1001 pesajes** (botón e ícono cada uno): ahora pagina de a 30 como el historial (de a 25).
  La variación de la primera fila visible se calcula contra el pesaje anterior aunque esté oculto.
- **Sin fugas:** tras recolectar basura, los nodos DOM quedan fijos (1124) en tres vueltas por las cinco pestañas.
- El análisis se precarga en reposo al entrar al historial: ya no espera red al tocar «Análisis».

## Fotos (0.0.88)

Se guardan en WebP cuando el navegador sabe codificarlo (Chrome/Android) y en JPEG si no (Safari devuelve PNG
ante `image/webp`, así que se detecta por el tipo que vuelve). Cada una tiene un tope de bytes: si se pasa, baja la
calidad de a 0,1 hasta 0,45 y después achica ×0,8 (`fitToBudget`, probado con un codificador falso).

| Foto (Poly Haven) | 0.0.87 (JPEG) | 0.0.88 (WebP) | Tope |
|---|---|---|---|
| Escena 8192×4096 → control 720 px | 40 KB | 17 KB | 120 KB |
| Textura de roca 2048² (peor caso de detalle) → control | 72 KB | 45 KB | 120 KB |
| La misma → avatar 256² | 15 KB | 9 KB | 24 KB |

La escena de 8192×4096 se procesa en 369 ms. Un respaldo hecho en Android trae WebP: iOS lo muestra desde la
versión 14.

## Almacenamiento (0.0.89)

Chromium acepta 5,24 millones de caracteres en localStorage; Safari corta en 5 MB contando 2 bytes por
carácter. El presupuesto es el más estricto: **5 MiB en UTF-16** (`core/storage/budget.ts`). Ajustes →
Almacenamiento muestra el uso contra ese tope y qué dato ocupa más. Al cruzar el 60 % avisa en ámbar y al 85 %
en rojo, una vez por subida (si compactás y vuelve a crecer, avisa de nuevo). Medir cuesta menos de 1 ms con 3,5 MB.

**Compactar** simplifica a 10 m las rutas de más de 180 días (Douglas-Peucker por tramo, `core/run/compact.ts`)
y marca la carrera con `routeTolM: 10`. Distancia, tiempos, parciales, mejores 1K/5K ya están guardados aparte y
no cambian. No corre durante una carrera.

| 1000 carreras (s1000) | Antes | Después |
|---|---|---|
| Carreras compactadas | — | 820 |
| `dos:runs` | 1839 KB | 1388 KB (−474 KB) |
| Uso total | 69 % | 60 % |
| Km totales / mejor 1K | 8577,346 / 4:20 | iguales |

El detalle de una carrera compactada dibuja la ruta con sus colores de ritmo (verificado en el canvas del mapa).

## Carrera larga (0.0.90)

2 h de GPS a 1 lectura/s (`scripts/stress/longrun.cjs`, con 1000 carreras ya guardadas, CPU ×4): GPS falso y reloj
adelantado, cierre forzado a la mitad del camino, recuperación y guardado. Resultado: 5658 puntos, 21,51 km. Tras el
cierre vuelve en pausa con 2:00:04 y se guarda con 21 parciales. El heap pasa de 7,8 a 10 MB, sin fugas.

| | 0.0.89 | 0.0.90 |
|---|---|---|
| Guardado anti-cierre a las 2 h (`dos:activeRun`) | 1225 KB | 137 KB |
| Serializarlo (cada 15 s) | 4,0 ms | 1,8 ms |
| Hilo principal ocupado, minuto 5 (ms por segundo, CPU ×4) | 150 | 98 |
| Hilo principal ocupado, hora 2 | 181 | 114 |
| Mismo, con el mapa apagado | 92 | 62 |

- **Guardado anti-cierre compacto:** los puntos van en polyline delta: lat/lon a 0,1 m, tiempos en ms y distancia
  en dm, unos 13 caracteres por punto en vez de 110. Con 1000 carreras ocupando 69 %, el formato viejo llevaba el
  total a 93 % en plena carrera, y en Safari ese guardado podía fallar justo cuando más falta hacía. Lee también el
  formato anterior.
- **El mapa sigue sin perseguir:** sólo se desplaza cuando el corredor sale del 40 % central. Antes centraba con
  animación en cada lectura y repintaba toda la ruta.
- **El marcador tiene renderer propio (SVG):** moverlo una vez por segundo ya no repinta el canvas de la ruta.
- **La ruta en vivo se redibuja cada 3 s, o cada 2 ms por punto en carreras largas** (unos 11 s en la hora 2).
- **El reloj de 250 ms sólo corre con intervalos:** antes redibujaba toda la vista en carrera 4 veces por segundo.
  Las calorías se memorizan: recorren la ruta entera.

## Batería en reposo (0.0.91)

El punto verde de «en línea» de la barra superior parpadeaba para siempre en todas las pantallas con
`visibility`, que Chrome no puede animar en el compositor: recalculaba estilos 60 veces por segundo con la app
quieta. Medido 5 s en reposo con CPU ×4 (`scripts/stress/idle.cjs`):

| | 0.0.90 | 0.0.91 |
|---|---|---|
| Recálculos de estilo | 300 | 0 |
| Trabajo del hilo principal | 91 ms | 6 ms |
| Con una alerta parpadeando (deuda morosa, pausa) | 300 / 91 ms | 21 / 15 ms |
| Arranque + 2,5 s con 1000 carreras | ~910 ms | ~620 ms |

El punto queda fijo: era decoración. Los parpadeos de alerta siguen, ahora con opacidad, que corre en el
compositor. Con «reducir movimiento» no parpadea nada.

## Almacenamiento lleno hasta el último byte (0.0.92)

Prueba: 500 carreras, localStorage relleno hasta que no entra ni un carácter más, recarga.

| Paso | 0.0.91 | 0.0.92 |
|---|---|---|
| Abrir la app | **onboarding: «Definí la misión»**, como si no hubiera datos | HUD con todos los datos |
| Anotar un peso (no entra en disco) | aviso | aviso + copia de emergencia en IndexedDB |
| «Exportá un respaldo» | sin el peso nuevo (leía de disco) | con el peso nuevo (lo que falló sale de memoria) |
| Recargar sin liberar lugar y que vuelva a fallar | — | otra copia de emergencia; la anterior sigue |
| Liberar lugar y restaurar la copia de emergencia | — | vuelve el peso perdido |

- **La sonda de `getLocalStorage` escribía** una clave de prueba. Con la cuota agotada fallaba, todos los stores
  leían vacío y la app caía al onboarding con los datos intactos en disco. Ahora sólo prueba leer; cada escritura
  atrapa y avisa su propio error.
- **Respaldo:** los stores cuya última escritura falló se toman de memoria (`backupSource`). El resto sale de disco,
  porque un store con datos de una versión futura tiene en memoria el valor inicial. Lo usan la exportación, la
  copia previa a importar, la diaria y la de emergencia.
- **Copia de emergencia:** una por sesión de la app (`sos:<inicio>`); se guardan las últimas 3, aparte de las
  diarias. Ajustes → Respaldo las lista como «Emergencia» con la hora y se restauran o combinan como cualquier
  respaldo.

## Pantallas chicas (0.0.93)

Barrido de todas las vistas con datos: HUD, Correr, Peso, Historial (lista, calendario y análisis), detalle, Ajustes
y hoja de peso. Se probó en 320×568, 360×640 y 390×844, a escala 100 % y 130 %. Ningún tamaño desborda la
página. Textos que se salían de su caja en 0.0.92:

| | Caso | Arreglo |
|---|---|---|
| Módulos del HUD | El nombre («Hidratación») pasaba por debajo del botón del ojo | Botones de 44 px fijos; si el nombre no entra, bajan a otra línea |
| Barra inferior | «Historial» excedía su columna con letra grande | Columnas según el rótulo (mínimo 48 px) |
| Predicción | «28/01/2027» excedía el panel en 320 px | Tamaño `min(2.25rem, 10vw)` |
| Fuerza, macros, sonidos, metas | Palabras sueltas excedían celdas angostas | Tope de escala por ancho y `overflow-wrap: break-word` global |
| Calendario de disciplina | Meses a 8 px | 9 px |

**Tope de escala por ancho:** `font-size: min(var(--ui-scale), max(100%, 5.6vw))`. El 130 % se aplica entero desde
~372 px; 360 px queda en 126 % y 320 px en 112 %. Nunca baja de la letra del sistema: no pisa la preferencia de
accesibilidad del teléfono. Apariencia avisa cuando aplica menos de lo elegido. Los gráficos escalan con la escala
medida (letra raíz ÷ letra del sistema), así que el cursor sigue cayendo donde se toca (±2 px).

## Medianoche con la app abierta (0.0.94)

Prueba con el reloj de Playwright en hora argentina: app abierta desde las 23:58:40, +250 ml de agua, y el reloj
avanza sin recargar.

| A las 00:00:16 | 0.0.93 | 0.0.94 |
|---|---|---|
| Libro de días (cierra el 17) | hasta 1 min tarde | al instante |
| Aviso «Ayer fallaste» | hasta 1 min tarde | al instante |
| Hidratación (0 L del día nuevo) | hasta 1 min mostrando el agua de ayer | al instante |
| Mensaje del sistema («Sin pesaje hoy») | tarde | al instante |
| +250 ml después de las 00:00 | se guarda en el 18 | igual |

El día salía de relojes que avanzan de a 60 s desde que se montó cada componente. Ahora `useToday()` (App) se
programa a la medianoche local. `useNow` también se despierta a esa hora, así que todo lo que deriva la fecha de
su reloj cambia junto. Ambos se revisan al volver a la app, porque en segundo plano el teléfono congela los
timers.

## GPS en el teléfono (0.0.96, congelamiento de código)

Desde 0.0.96 sólo entran correcciones. Revisión del camino GPS → carrera buscando fallas propias de los teléfonos:

| Falla | Qué pasaba | Arreglo | Verificado |
|---|---|---|---|
| Hora del GPS desfasada (Android/WebViews con horas o un día de diferencia, microsegundos en Firefox viejo) | Sin ritmo, parciales en 0 y «Señal GPS perdida» fijo con buena señal | Si difiere más de 30 s del reloj del teléfono, se usa la hora de recepción (`fixTime`) | GPS falso con un día de atraso: 60 lecturas, ritmo 5:33, sin cartel |
| `watchPosition` deja de entregar (Chrome Android tras segundo plano, Safari tras bloquear) | «Sin señal» hasta salir de la pantalla, imposible en carrera | Perro guardián: con la app visible y 25 s sin lecturas, rearma la escucha. No insiste con el permiso denegado ni con la app oculta | 35 s trabado: rearma y vuelve a sumar distancia; el cartel aparece y se va |
| Wake Lock soltado al ocultar | — | Ya se volvía a pedir al regresar (revisado) | — |

## Sin GPS (0.0.97)

| Caso | 0.0.96 | 0.0.97 |
|---|---|---|
| Permiso denegado, sin HTTPS o navegador sin GPS | Dejaba «Iniciar carrera»: sumaba tiempo con 0 km y podía guardarse así | Botón bloqueado con la razón (`aria-describedby`); quedan registro manual e intervalos, que van por tiempo |
| Habilitar la ubicación después de negarla | Había que recargar la app | «Reintentar GPS» rearma la escucha en el acto |
| Cómo habilitarla | Texto genérico | Pasos de iPhone o de Android según el teléfono |

Verificado con Pixel 7 y iPhone 13 emulados: denegado → botón bloqueado y pasos de la plataforma → intervalos
habilitados → se otorga el permiso → «Reintentar GPS» → «Señal fijada» y carrera habilitada, sin recargar.

## Publicación en una subcarpeta (0.0.98)

GitHub Pages sirve la app en `/<repo>/`, no en la raíz. Build servido en `/Cloud/` con Pixel 7 emulado: service
worker con alcance `/Cloud/`, manifest e íconos resueltos ahí, 0 respuestas con error. En modo avión recarga y abren
las 5 pestañas con sus módulos perezosos desde el precache. Un clon nuevo con `npm ci` pasa typecheck, tests y build
y da el mismo hash de precache que el build local. Lista para el teléfono real en [RELEASE-0.1.0.md](RELEASE-0.1.0.md).

Corrección del build: Tailwind buscaba clases en todo el repo, así que la documentación y los workflows cambiaban
el CSS publicado (`contents: read` del YAML generaba `.contents`). Ahora sólo lee `src/`
(`@import "tailwindcss" source("..")`): el build de 0.0.98 es idéntico byte a byte al de 0.0.97.

Regresión completa sobre el build de producción, sin fallas: importar, deshacer, combinar, copias automáticas,
frases, accesos del HUD, módulos, escala, toque en gráficos, axe (0), carrera con GPS emulado, GPS desfasado y
trabado, GPS denegado, almacenamiento lleno, medianoche, modo sin conexión y actualización del service worker.

## Candidata a 0.1.0 (0.0.99)

Revisión final del código del congelamiento (0.0.96–0.0.98), `npm audit` sin vulnerabilidades y sin restos de
depuración. Una falla encontrada y corregida:

| Falla | Qué pasaba | Arreglo | Verificado |
|---|---|---|---|
| El perro guardián del GPS (0.0.96) rearmaba antes de la primera lectura | En un arranque en frío (el primer fix puede tardar más de 25 s) o con el diálogo de permiso abierto, reiniciaba la búsqueda cada 25 s y podía demorar o impedir que fije | Sólo rearma una escucha que ya entregó lecturas en esta sesión | Test: 90 s sin primera lectura → 0 rearmes (antes 3). Navegador con reloj simulado: 90 s en frío → 1 sola escucha; primera lectura y 40 s trabado → rearma |

Las lecturas con hora anterior al último punto ya se descartaban (`stale`): si la hora del GPS cruza el umbral de
30 s, no se suma ni tiempo ni distancia falsa.

## App Android (0.0.99)

APK de 1,2 MB (Capacitor 9, minSdk 26, targetSdk 37), firmado (esquema v2), versionCode 99. No hay emulador de
Android en el laboratorio (sin aceleración por hardware): el puente se probó en Chromium con la página real,
`window.Capacitor` y un `DosNative` falso que registra las llamadas, más `assets/dos-native.js` inyectado al inicio.

| Qué | Resultado |
|---|---|
| Service worker | No se registra (0 registros); la versión web sigue registrándolo y actualizándose |
| «Instalá la app» | No aparece; Ajustes muestra «App Android» y modo offline «En el APK» |
| Voz | Intervalos con el reloj adelantado: 16 anuncios llegan a `speak` con su texto («Ronda 2. ¡Corré al máximo!») |
| Pantalla encendida | `keepScreenOn(true)` al iniciar; `false` al ocultar la app; `true` de nuevo al volver |
| Exportar respaldo | Va a la hoja de Android con el `.json` completo (como en Chrome para Android) |
| `<a download>` de un blob | Llega a `saveFile` con el contenido exacto y la página no navega |
| Firma y contenido | `apksigner` verifica; el APK trae la misma web que `dist/` y los 5 métodos del puente sobreviven a R8 |

Lo nativo (TextToSpeech, Descargas, hoja para compartir, permiso de ubicación, botón atrás) queda en la checklist
de teléfono real de [RELEASE-0.1.0.md](RELEASE-0.1.0.md).

## Historial largo en todos los almacenes (C2 0.0.97)

La prueba de la campaña 1 cargaba carreras, pesajes, días y fuerza. Esta usa el generador de la simulación
(`generateSim`, ahora con la cantidad de días como parámetro) para llenar **todos** los almacenes: comidas con
macros, agua, sueño, carreras GPS y manuales, intervalos, fuerza, sesiones, medidas, cafeína, dolores y antojos. Encima
van 20 fotos de galería, control inicial y actual, avatar y banner, codificadas en el navegador con el tope de bytes
de cada clase, como lo hace la app. iPhone 13 emulado, CPU ×4.

```
npx tsx scripts/stress/long.ts 1825 /tmp/long5.json
npm run build && npx vite preview --port 4173
node scripts/stress/long.cjs /tmp/long5.json 4 fotos
```

### Cuánto entra

| Historia | Carreras | Sin fotos | Con fotos al tope |
|---|---|---|---|
| 1 año | 171 | 932 KB · 18 % | 2,8 MB · 57 % |
| 3 años | 544 | 2,8 MB · 55 % | 4,7 MB · **94 %** |
| 5 años | 911 | 4,6 MB · **92 %** | 6,5 MB · **131 %** (en Safari no entra) |

Porcentajes contra el cupo de Safari (5 MiB en UTF-16, `core/storage/budget.ts`). Las fotos al tope ocupan 1,9 MB
(galería 1,2 MB, fijas 0,8 MB). Con 5 años sin fotos, los días ocupan 1,71 MB, las carreras 1,39 MB, la fuerza 620 KB
y el libro de disciplina 613 KB. Compactar rutas viejas libera 186 KB con 3 años. Uso diario intenso: con fotos, el
aviso ámbar (60 %) llega cerca del año y el rojo (85 %) cerca de los dos años y medio.

### Tiempos (CPU ×4, tarea larga máxima)

| | 1 año | 3 años | 5 años | 5 años + fotos |
|---|---|---|---|---|
| Recarga → HUD | 564 ms | 661 ms | 941 ms | 1013 ms |
| Arranque | 267 ms | 309 ms | 364 ms | 414 ms |
| Memoria JS en el HUD | 6 MB | 8 MB | 10 MB | 12 MB |
| Peso | 75 ms | 79 ms | 98 ms | 132 ms |
| Historial / Análisis | 0 / 0 ms | 69 / 65 ms | 114 / 63 ms | 108 / 67 ms |
| Ajustes | 175 ms | 233 ms | 314 ms | 297 ms |
| Volver al HUD | 208 ms | 254 ms | 282 ms | 283 ms |
| +250 ml de agua | 68 ms | 92 ms | 118 ms | 131 ms |

**Sin fugas:** tras recolectar basura, el HUD tiene los mismos nodos antes y después de recorrer las cinco pestañas
(2812 → 2808 con 5 años y fotos). Sin errores de página ni de consola en los seis casos.

### Almacenamiento lleno con historia larga

`scripts/stress/full.cjs`: 3 años con fotos (94 %), localStorage relleno con una clave ajena hasta no dejar ni un
carácter, como el cupo de Safari. Se anota un peso y agua, se compacta, se cierra la app y se vuelve a abrir.

| Paso | 0.0.96 | 0.0.97 |
|---|---|---|
| El peso no entra | aviso + copia de emergencia | igual |
| App quieta después | **50 escrituras fallidas en 3 s**: el aviso se anota en la bitácora, que tampoco entra, y vuelve a avisar en bucle (sonido y vibración de alerta 3 veces por segundo) | 0: se avisa una vez por almacén y sólo la primera vez va a la bitácora |
| Tres avisos más | el de almacenamiento lleno se cae de la pila (sólo se ven 3) | los fijos se quedan: se van primero los pasajeros más viejos |
| Compactar libera 186 KB | «✔ 394 carreras compactadas» y nada más | lo que había fallado se escribe en el acto y avisa «Cambios guardados» |
| Cerrar y volver a abrir | **el peso 77,7 no está** (sólo en la copia de emergencia) | está en disco |

- **Lo que fallaba esperaba su próximo cambio.** Un almacén cuya escritura no entró sólo volvía a intentar si se
  anotaba algo nuevo en él, y al cerrar la app tampoco (no tenía escritura pendiente). Ahora quedan en una lista: se
  reintentan cuando otro almacén achica lo que ocupa (compactar, recomprimir o borrar fotos) y al ocultar o cerrar la
  app. Un reintento sin datos nuevos que vuelve a fallar no avisa ni pide otra copia de emergencia: la copia ya tiene
  eso, y si no, la copia (que fuerza el guardado) y el aviso se pedían uno al otro cada 1,5 s.
- **Releer de disco descarta lo pendiente** (importar un respaldo, cambios desde otra pestaña): no se reintenta ni
  se anuncia como guardado.
