# Publicación 0.1.0

**Estado: 0.0.99, candidata.** Congelamiento de código desde 0.0.96: sólo entran correcciones. Esta lista dice qué está verificado en el
laboratorio (Chromium + Playwright con teléfonos emulados) y qué sólo se puede confirmar con un teléfono en la mano.

## Publicar

### Android: APK

`descargas/DEFICIT-OS.apk` (ver [App Android](../README.md#app-android)). Se compila con `npm run android` y se firma
con la clave de `privado/` (fuera de git). Es el camino para probar en la calle sin servidor: los archivos van
adentro del APK y el WebView corre en `https://localhost`, que cuenta como seguro para el GPS.

### Web: repo propio

GitHub Pages de este repo ya lo usa Mis Horas (se publica desde la rama `claude/work-hours-tracker-app-6i9j3w` en
`github.io/Cloud/`). Publicar DEFICIT//OS ahí la reemplazaría. Para la versión web (y para iPhone, que no instala
APK) hace falta un repo propio:

1. Subir el código al repo nuevo.
2. Una sola vez: *Settings → Pages → Source: GitHub Actions*.
3. *Actions → Deploy a GitHub Pages → Run workflow* (`.github/workflows/pages.yml`, sólo manual).

`.github/workflows/ci.yml` corre typecheck, tests y build en cada push a `main` o a `claude/**` y en cada PR.

Pages sirve con HTTPS, que es lo que el GPS y el service worker exigen en el teléfono; `npm run host` en la red
local no alcanza, porque es HTTP.

### Verificado para Pages (0.0.98)

Build servido desde una subcarpeta (`/Cloud/`, como lo publica Pages), con Pixel 7 emulado:

| Qué | Resultado |
|---|---|
| Rutas | Todo relativo (`base: './'`, manifest, íconos, `sw.js`); 0 respuestas 4xx/5xx |
| Service worker | Alcance `/Cloud/`, controla la página al recargar |
| Manifest | `start_url` y `scope` = `/Cloud/`; los 5 íconos responden 200 |
| Sin conexión | Recarga en modo avión y las 5 pestañas abren, con sus módulos perezosos desde el precache |
| `?utm=…` en la URL | Abre igual sin conexión |
| Build limpio | Clon nuevo + `npm ci`: typecheck, 92 archivos / 359 tests y build OK. Mismo hash de precache que el build local (reproducible) |
| Jekyll | Ningún archivo empieza con `_` (también funcionaría publicando desde una rama) |

### Ojo con el origen

- **Los datos viven en el origen.** Pasar de otro dominio (o de la IP de la red local) a Pages empieza vacío. Se
  pasan con *Ajustes → Exportar respaldo* en el viejo e *Importar* en el nuevo.
- **`<usuario>.github.io` es un solo origen** para todos los proyectos de Pages de esa cuenta. Comparten los 5 MB
  de `localStorage` (las claves de la app llevan `dos:`, así que no se pisan, pero el lugar se comparte). Si hay
  otros proyectos ahí, conviene un dominio propio.

## Verificado en el laboratorio

Detalle y números en [STRESS.md](STRESS.md) y en las auditorías ([0.0.95](AUDIT-0.0.95.md) es la última).

- Tests: 92 archivos, 359 tests. Typecheck estricto de la app y del service worker.
- axe (WCAG 2.2 AA): 0 violaciones en todas las pestañas, 4 temas y escalas 100/115/130.
- Lighthouse móvil: rendimiento 96–97, accesibilidad 100, buenas prácticas 100.
- 1000 carreras con rutas: arranque 707 ms con CPU ×4, Peso paginado, sin fugas.
- Carrera de 2 h con GPS falso: guardado anti-cierre de 137 KB; recarga forzada a mitad, se recupera y se guarda
  con sus 21 parciales.
- Almacenamiento lleno hasta el último byte: abre con los datos, el respaldo incluye lo que no entró, copia de
  emergencia en IndexedDB y se puede restaurar.
- 320 px de ancho a escala 130 %: nada desborda.
- Medianoche con la app abierta: el día cambia a los segundos.
- GPS con la hora desfasada, GPS que deja de entregar y permiso denegado (Pixel 7 e iPhone 13 emulados).

## Pendiente en un teléfono real

Nada de esto se puede emular de forma confiable. Es lo que hay que probar antes de llamar 0.1.0 a una versión.

### Android (Chrome)

- [ ] Instalar desde el menú y abrir desde el ícono (pantalla completa, sin barra del navegador).
- [ ] Carrera real de 20–30 min con la pantalla encendida: distancia contra un reloj GPS o Strava (±3 %).
- [ ] Bloquear la pantalla 1–2 min en carrera y volver: la distancia sigue o el perro guardián la recupera.
- [ ] Wake Lock: la pantalla no se apaga sola durante la carrera.
- [ ] Voz (parciales por km) y vibración (intervalos, metas).
- [ ] Compartir tarjeta: abre la hoja del sistema con la imagen.
- [ ] Mapa: las teselas cargan y quedan en caché para la próxima salida (CORS del proveedor).
- [ ] Modo avión: abre, registra un pesaje y lo conserva al volver la red.

### iPhone (Safari)

- [ ] Instalar con *Compartir → Agregar a inicio*; la barra de estado y el notch respetan las zonas seguras.
- [ ] Permiso de ubicación: negarlo, seguir los pasos que muestra la app y «Reintentar GPS» sin recargar.
- [ ] Carrera real con la pantalla encendida (Safari corta el GPS con la pantalla bloqueada: confirmar que el cartel
      lo avisa y que al volver suma de nuevo).
- [ ] Datos tras 7 días sin abrir: sin instalar, Safari puede borrar el almacenamiento (ITP). Instalada no debería.
      Mientras tanto, respaldo exportado.
- [ ] Cuota real: el medidor asume 5 MB; ver que el aviso del 85 % llegue antes que el error.
- [ ] Hojas modales con VoiceOver: el foco queda adentro y el fondo no se lee (`inert` existe desde iOS 15.5).
- [ ] Fotos de control: en iOS anterior a 14 no hay WebP; deben guardarse en JPEG.

### APK de Android

- [ ] Instalar desde el link (permitir apps de origen desconocido) y abrir: arranca en negro, sin pantalla blanca.
- [ ] Primera carrera: Android pide la ubicación («Al usar la app») y la carrera suma distancia.
- [ ] Voz: anuncia los kilómetros y las rondas de intervalos (motor de voz del teléfono; si no tiene español,
      instalarlo en *Ajustes → Sistema → Idiomas → Texto a voz*).
- [ ] La pantalla no se apaga durante la carrera y vuelve a apagarse sola al terminar.
- [ ] *Exportar respaldo* abre la hoja de Android (Drive, WhatsApp…); «Descargar» de una tarjeta la guarda en
      *Descargas/DEFICIT-OS*.
- [ ] Botón atrás: cierra la hoja abierta; sin hojas, sale de la app.
- [ ] Barra de estado y de gestos: nada queda tapado.
- [ ] Instalar encima una versión nueva del APK: los datos quedan.

### Ambos

- [ ] Lectores de pantalla (TalkBack / VoiceOver) en HUD, registro de comida y fin de carrera.
- [ ] Letra grande del sistema + escala 130 % en el teléfono más chico disponible.
- [ ] Actualización: publicar una versión nueva con la app abierta. Aparece «Actualización lista» y «Aplicar» recarga
      con los datos intactos. En plena carrera el botón espera («Se aplica al terminar la carrera»).

## Criterio para 0.1.0

- Todo lo de arriba probado al menos en un Android y un iPhone.
- Una falla de GPS, datos o accesibilidad bloquea la salida. Una falla visual menor queda anotada para 0.1.x.
- Si nada bloquea, 0.0.99 pasa a 0.1.0 sin cambios de código: sólo la versión y el CHANGELOG.
