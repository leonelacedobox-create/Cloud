# Auditoría C2 · v0.0.98: seguridad y consistencia

Revisión final antes de la 1.0.0, con el código congelado (sólo correcciones). Todo lo que sigue se probó sobre el
build de producción en Chromium (Pixel 5 e iPhone 13 emulados), salvo lo marcado como revisión de código.

## Respaldo hostil

Un respaldo es un archivo cualquiera: puede llegar roto, editado a mano o armado a propósito. Se cargaron valores
imposibles en cada almacén y se recorrieron todas las pantallas (`src/state/hostile.test.ts` y una prueba en el
navegador).

| Caso | 0.0.97 | 0.0.98 |
|---|---|---|
| Perfil con peso inicial de 1e9 kg | **la pestaña se cae** (mil millones de hitos de 2 kg en memoria): la app no vuelve a abrir | no se importa («no trae un perfil válido»); si ya estaba en el teléfono, abre en «Definí la misión» con el resto de los datos intactos |
| Perfil con fecha «nope» o «2026-99-99» | «NaN» en el HUD | igual que arriba |
| Un pesaje de 1e308 kg | **cuelgue**: el eje del gráfico sumaba el paso a 1e308 sin moverse | abre; la auditoría lo marca para quitar |
| Una carrera de 10¹² m | **cuelgue al abrir Análisis**: 10 millones de marcas en el eje | abre; la auditoría la marca |
| Comida de −99999 kcal, agua 1e308 ml, sueño −40 h | abre; la auditoría los marca | igual |
| `<img onerror>` como nombre de comida | se muestra como texto (React escapa) | igual |
| Claves `__proto__` y `constructor` en los días | descartadas por el parse, sin contaminar nada | igual (con prueba) |
| Foto `data:text/html` o `javascript:` | descartadas (sólo `data:image/`) | igual |

**Arreglos:**

- `stepTicks` (`core/chart/scale.ts`) genera todas las marcas de eje con un tope de 12: si saldrían más, el paso
  crece ×10. Lo usan `ticks`, el eje de ritmo y el de balance. Con datos normales da exactamente las mismas marcas.
- Hitos y distancia a la meta: tope de 250 (con datos reales son 160 como mucho, de 350 a 30 kg de a 2).
- El perfil exige valores físicos: peso entre 20 y 500 kg (la carga sólo permite 30–350), inicio con fecha real y
  fecha límite `AAAA-MM-DD` válida. Con datos hechos por la app no cambia nada.

## Borrar todos los datos

«Se borra TODO» no era cierto: sólo se vaciaban los almacenes. Las copias automáticas y de emergencia de la bóveda
(IndexedDB) guardaban el historial entero, restaurable por cualquiera desde Ajustes → Respaldo, y quedaban la carrera
en curso y la marca de simulación. Ahora `wipeAll` borra los almacenes, toda clave `dos:` salvo el registro de
arranque y todas las copias, y recarga. Durante una carrera no se puede. El botón confirma «Se borra TODO, copias
incluidas». Verificado: con una copia `auto:` en la bóveda, después de borrar no queda ninguna y la app abre en el
alta.

## Enlaces del mapa

Tocar «OSM» o «CARTO» en el mapa (abajo a la derecha, fácil de rozar en plena carrera) navegaba la app entera a otro
sitio: en la PWA instalada se perdía la pantalla de la carrera. Ahora abren aparte (`target="_blank"`) y sin
`opener` ni `referrer`. En el APK Capacitor ya los mandaba al navegador.

## Consistencia

- **Respaldo de ida y vuelta, 3 años y 24 fotos:** 2,34 MB exportados en 240 ms, leídos y verificados (huella
  íntegra) en 213 ms en un teléfono nuevo, y los 16 almacenes quedan idénticos carácter por carácter.
- **Almacenamiento lleno:** arreglado en 0.0.97 (lo que no entraba se reescribe al liberar lugar y no hay bucle de
  avisos); `scripts/stress/full.cjs` sigue en verde.
- **Versión:** la web, el APK (`versionCode` = 100 + parche, `versionName`) y la pantalla salen de `package.json` al
  compilar; no pueden divergir.
- **Contrato de datos:** `src/config/freeze.test.ts` sin cambios: ninguna clave, versión ni formato se tocó.

## Revisado sin hallazgos

| Qué | Estado |
|---|---|
| HTML inyectado | Ningún `innerHTML`, `dangerouslySetInnerHTML`, `eval` ni `new Function` en `src/`. El único HTML es la atribución fija del mapa |
| Scripts en línea | Ninguno en `dist/index.html` |
| Enlaces armados con datos del usuario | Ninguno (`href` sólo en la atribución; las descargas son `blob:`) |
| Dependencias | `npm audit`: 0 vulnerabilidades, incluidas las de desarrollo |
| Clave de firma | `privado/` ignorado por git y nunca en el historial (`git log --all -- privado`) |
| Flujos de GitHub | CI con `contents: read`; Pages sólo a mano. Ningún secreto |
| Android | `allowBackup="false"`; sólo la actividad principal exportada; `FileProvider` no exportado; permisos: internet, ubicación y vibración; release con R8 y sin depuración del WebView |
| Puente nativo (`DosNative`) | Nombres de archivo saneados antes de escribir en caché o Descargas; sólo la página propia lo ve (lo externo va al navegador) |
| Service worker | Fuera del scope sólo cachea teselas del mapa con CORS, con tope y recorte |
| Fotos | Pasan por canvas: sin EXIF ni ubicación |
| Tarjeta de carrera | Dibuja la forma de la ruta sobre un panel vacío, sin mapa ni coordenadas |
| Tamaño de archivos | Respaldo hasta 25 MB; imágenes hasta 40 MB |

## Decisiones

- **Sin CSP en el HTML.** El APK depende de JavaScript que Capacitor inyecta en la página; una política sin
  `unsafe-inline` lo bloquearía, y no hay un Android real para probarlo. La defensa queda en React (escapa todo
  texto), sin HTML inyectado ni scripts en línea.
- **Las teselas del mapa** revelan a CARTO la zona por donde corrés, como cualquier mapa en línea. Sin mapa (opción
  en la carrera) no se pide ninguna.
- **El `FileProvider`** conserva las rutas por defecto de Capacitor (`external-path`), porque las usa su selector de
  archivos con cámara. No está exportado: sólo se accede a lo que la app comparte explícitamente.

## Sin verificar

En un teléfono real: que el `target="_blank"` de la atribución abra el navegador en Android e iOS sin cerrar la PWA, y
el borrado completo en Safari (IndexedDB del modo standalone). Quedan en `docs/CHECKLIST-CELULAR.md`.
