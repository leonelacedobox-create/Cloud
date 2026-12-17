# Publicación 1.0.0

**Estado: C2 · v0.0.99, candidata a 1.0.0.** Funciones congeladas desde 0.0.96 ([FREEZE-1.0.md](FREEZE-1.0.md)):
desde ahí sólo entraron correcciones. Esta página dice qué trae, cómo se instala, qué quedó verificado en el
laboratorio (Chromium + Playwright con teléfonos emulados) y qué falta confirmar con un teléfono en la mano.

## Qué trae la 1.0

El inventario cerrado está en [FREEZE-1.0.md](FREEZE-1.0.md#inventario-de-la-10). En corto: HUD táctico con déficit,
deuda calórica, zona roja y 35 módulos que se ordenan; carrera con GPS en vivo, voz, intervalos, mapa y recuperación
si el sistema mata la app; peso con proyección e hitos; historial con calendario y análisis; fuerza, HIIT, sueño,
agua, cafeína y antojos; respaldo .json verificado, copias automáticas, copia de emergencia con el almacenamiento
lleno y modo simulación.

Lo que hizo el Bloque E (0.0.81–0.0.99), además de las funciones de respaldo:

| Versión | Qué quedó firme |
|---|---|
| 0.0.81–0.0.86 | Respaldo con huella e importación validada; copias automáticas; historial de cambios; modo simulación y su limpieza |
| 0.0.87–0.0.90 | Fotos con tope; errores de GPS por causa; recuperación de carrera; arranque con una sola pasada de estilos |
| 0.0.91–0.0.94 | Objetivos de 44 px; coma decimal en toda la app; estados vacíos; flujo de un día completo en 3 teléfonos |
| 0.0.95–0.0.96 | Código muerto en cero; congelamiento y prueba del contrato de datos |
| 0.0.97 | 5 años de uso con fotos: lo que no entraba se reescribe al liberar lugar; sin bucle de avisos con la memoria llena |
| 0.0.98 | Respaldo hostil sin cuelgues; *Borrar todos los datos* borra también las copias; enlaces del mapa fuera de la app |
| 0.0.99 | Barrido completo de regresión; estas notas |

## Instalar

### Android: APK

`descargas/DEFICIT-OS.apk`, versión «0.0.99 · C2» (`versionCode` 199; desde C2 0.0.100 ese archivo trae la 0.0.100, y la 0.0.99 queda en
el commit 209e998). Se compila con `npm run android` y se firma
con la clave de `privado/`, que no está en git. Se instala encima de cualquier APK anterior firmado con la misma
clave y conserva los datos.

### Web e iPhone

GitHub Pages de este repo es de **Mis Horas**: publicar DEFICIT//OS acá la reemplazaría. Para la web (y para iPhone,
que no instala APK) hace falta un repo propio; los pasos están en [RELEASE-0.1.0.md](RELEASE-0.1.0.md#web-repo-propio).

### Actualizar desde una versión anterior

Los datos quedan: ninguna clave, versión de formato ni el formato del respaldo cambió desde 0.0.96
(`src/config/freeze.test.ts`). Igual, **exportá un respaldo antes de actualizar** (Ajustes → Respaldo).

## Verificado en el laboratorio (regresión de 0.0.99)

Build de producción, Chromium. «Sin hallazgos» quiere decir cero desbordes, cero textos cortados, cero violaciones de
axe y cero errores de página.

| Prueba | Dónde | Resultado |
|---|---|---|
| Un día completo: alta con coma → pesaje → comida → agua → carrera con pausa → fuerza → exportar → recargar → restaurar en otro teléfono | Pixel 5, iPhone 13, iPhone SE | Todo OK, axe 0, sin errores |
| Estados vacíos (alta nueva, pantalla por pantalla y hoja por hoja) | 390 y 320 px | Sin hallazgos |
| Palabras cortadas a la mitad | 390 y 320 px, 500 carreras | 0 |
| Textos fuera de su caja, letra extra grande | 320 px | 0 |
| Objetivos táctiles de 24 px o menos | 390 px | 1: las celdas del calendario de disciplina (tienen flechas, teclado y toque cercano) |
| Hojas (comida, fuerza, HIIT, descanso, avisos, pesaje, manual, detalle) | 390 px | 0 objetivos chicos |
| Carrera en vivo: corriendo, en el mapa y en pausa | 390 px | 0 objetivos chicos |
| Calendario de disciplina: teclado, toque, ‹ › | 390 y 320 px | axe 0, sin desbordes |
| Números y unidades en todas las pantallas | 390 px | Coma decimal y punto de miles; 0 unidades pegadas a la vista |
| Números grandes del HUD | 320 a 768 px | Entran en todos |
| Carrera recuperada tras un cierre | 390 px | Banner con «0,10 KM» y la hora del último guardado |
| GPS falso: permiso quitado en plena carrera | Pixel 5 | Avisa y no suma distancia; sin desbordes |
| Almacenamiento lleno (cupo de Safari, 3 años con fotos) | iPhone 13 | 11/11: avisa, copia de emergencia, sin bucles, se reescribe al liberar lugar |
| Respaldo hostil: valores imposibles y perfil dañado | iPhone 13 | Sin cuelgues; el perfil dañado lleva al alta y el resto queda |
| Ida y vuelta de un respaldo de 2,3 MB con 24 fotos | Pixel 5 | 16 almacenes idénticos |
| Borrar todos los datos | Pixel 5 | Sin claves ni copias; abre en el alta |
| 5 años con fotos, CPU ×4 | iPhone 13 | Abre en ~1 s, sin errores ni fugas |
| Tests unitarios, tipos y código muerto | — | 795 tests, `tsc` limpio, knip en cero |

Medidas de rendimiento y capacidad: [STRESS.md](STRESS.md#historial-largo-en-todos-los-almacenes-c2-0097). Seguridad y
consistencia: [AUDIT-C2-0.0.98.md](AUDIT-C2-0.0.98.md).

## Pendiente en un teléfono real

La lista completa, paso por paso, está en [CHECKLIST-CELULAR.md](CHECKLIST-CELULAR.md). Lo que el laboratorio no
puede confirmar:

- Voz con la pantalla bloqueada, pitidos en modo silencio y vibración.
- GPS real: permisos, cambio de permiso con la app abierta, ubicación aproximada, túneles.
- El puente nativo del APK (TextToSpeech, Descargas, hoja de compartir, botón atrás).
- iPhone en general (Safari en modo app, HEIC, borrado de IndexedDB por el sistema).
- Selector nativo de fecha, portapapeles, letra grande del sistema.
- Tiempos reales de arranque y batería en tu teléfono.

## Criterio para 1.0.0

- La checklist del celular completa en al menos un Android (APK) y, si vas a usarlo, un iPhone.
- **Bloquea la salida:** cualquier pérdida de datos, falla de GPS en carrera o pantalla que no se pueda usar.
- **No bloquea:** una falla visual menor; queda anotada para 1.0.x.
- Si nada bloquea, 0.0.99 pasa a 1.0.0 sin cambios de código: sólo la versión y el CHANGELOG.

## La firma del APK

`privado/deficit-os-firma.jks` y `privado/firma-android.properties` están sólo en tu computadora. Sin ellos no se
puede publicar una versión que se instale encima de la actual: habría que desinstalar, y lo que no esté en un
respaldo .json se pierde. Guardá una copia fuera de la computadora.
