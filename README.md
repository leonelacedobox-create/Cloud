# DEFICIT//OS

PWA mobile-first para pérdida de peso agresiva y running con GPS.

**Estado: C2 · v0.0.106.** La candidata a 1.0.0 sigue siendo la 0.0.99 ([docs/RELEASE-1.0.0.md](docs/RELEASE-1.0.0.md)); en
curso, por orden explícita, el add-on «Protocolo de Evacuación» ([docs/EVACUACION.md](docs/EVACUACION.md)). Hoja de ruta en
[docs/ROADMAP-C2.md](docs/ROADMAP-C2.md): bloques A (presión y penalizaciones, 0.0.1–0.0.20), B (telemetría GPS,
0.0.21–0.0.40), C (entrenamiento complementario y recuperación, 0.0.41–0.0.60), D (HUD visual, imágenes y
personalización, 0.0.61–0.0.80) y E (respaldo, estabilidad y pruebas, 0.0.81–0.0.99) cerrados. Verificada en el
laboratorio; falta la prueba en teléfonos reales ([docs/CHECKLIST-CELULAR.md](docs/CHECKLIST-CELULAR.md)). La campaña 1
cerró en 0.0.99 como candidata a 0.1.0. Para Android hay APK: ver [App Android](#app-android).
Stack: Vite + React 19 + TypeScript (strict) + Tailwind CSS v4. Estado persistido en `localStorage`.

## Comandos

```bash
npm install
npm run dev        # desarrollo local
npm run host       # expone en la red local (probar desde el celular)
npm run build      # typecheck + build de producción en dist/
npm run preview    # sirve dist/ en la red local
npm test           # tests unitarios (vitest)
```

> El GPS (`navigator.geolocation`) exige HTTPS en el celular (salvo `localhost`).

## App Android

**Descargar:** https://github.com/leonelacedobox-create/Cloud/raw/refs/heads/claude/wizardly-carson-nsn2m5/descargas/DEFICIT-OS.apk

**Esta versión con su número (0.0.106):** https://github.com/leonelacedobox-create/Cloud/raw/refs/heads/claude/wizardly-carson-nsn2m5/descargas/DEFICIT-OS-0.0.106.apk

Abrir el link en el celular y tocar el archivo descargado. Android pide permiso para instalar apps de origen
desconocido una vez. Al iniciar la primera carrera pide la ubicación. Una versión nueva se instala encima y los
datos quedan (misma firma).

Es la misma app web dentro de un WebView (Capacitor, `android/`). Lo que el WebView no trae lo cubre
`android/app/src/main/assets/dos-native.js`, que se inyecta antes que la app, con `DosNative.java`:

- voz con el TextToSpeech de Android (es-AR si está). Sale como guía de navegación: mientras habla, Android baja
  la música de otra app (Spotify, YouTube Music…) sin pausarla y la devuelve 0,4 s después de la última frase
  (`DuckGate.java`, con sus pruebas en `android/app/src/test`). Si la app está en segundo plano, Android 15 o
  más nuevo no deja bajar la música: la voz suena igual, encima. En el navegador no se puede: la voz se mezcla;
- pantalla encendida en carrera (`FLAG_KEEP_SCREEN_ON`);
- compartir tarjetas y respaldos con la hoja de Android;
- descargas en *Descargas/DEFICIT-OS*.

La app web no cambia: usa las mismas APIs que en el navegador. Dentro del APK no registra el service worker, porque
los archivos ya vienen adentro (`isNativeApp()`).

Compilar: Node 24 (lo pide Capacitor), JDK 21 y el SDK de Android 37 (`android/local.properties` con `sdk.dir`).

```bash
npm run android          # build web + cap sync + gradlew assembleRelease
(cd android && ./gradlew :app:testDebugUnitTest)   # pruebas del lado Android (JUnit)
node scripts/gen-android-icons.cjs   # íconos desde public/icon-maskable.svg
```

La versión sale de `package.json` (versión y campaña). Como cada campaña reinicia el contador, el versionCode de
Android es (campaña − 1) × 1000 + x en las 0.0.x (C2 0.0.100 → 1100, C3 0.0.1 → 2001; hasta C2 0.0.99 era × 100,
199 la última): siempre sube y el APK nuevo se instala encima. La firma vive en `privado/` (fuera de git): sin
`privado/firma-android.properties` el release sale sin firmar. Una actualización firmada con otra clave no se
instala encima: hay que desinstalar, y eso borra los datos. Antes de desinstalar, exportar un respaldo.

## Versión web

GitHub Pages de este repo ya lo usa Mis Horas (`github.io/Cloud/`), así que la versión web necesita un repo
propio. Ahí, `.github/workflows/pages.yml` la publica a mano (*Actions → Run workflow*, con *Settings → Pages →
Source: GitHub Actions*). CI (`.github/workflows/ci.yml`) corre typecheck, tests y build en cada push y PR. Qué
falta probar en un teléfono real antes de 0.1.0: [docs/RELEASE-0.1.0.md](docs/RELEASE-0.1.0.md).

## Arquitectura

```
src/
  config/       constantes globales: nombre, versión, claves de storage
  core/         lógica pura y testeada, sin React (misión, GPS, carrera, disciplina,
                fuerza, comida, récords, desafíos, gráficos, tarjetas, respaldo)
  state/        stores persistidos + hooks que cruzan datos (misión, libro de días)
  components/   UI reutilizable por dominio (hud, mission, run, map, discipline…)
  screens/      pantallas (HUD, Correr, Peso, Historial, Ajustes, Onboarding)
  styles/       tokens de diseño (@theme) + CSS base
```

- **Versión**: única fuente en `package.json` → inyectada como `__APP_VERSION__` y `__APP_CAMPAIGN__`. Cada campaña
  de desarrollo reinicia el contador en 0.0.1; la app muestra «C2 · v0.0.1» y registra en el teléfono la fecha de
  inicio de cada campaña (`src/core/campaign/`, `dos:campaign`, entra en el respaldo).
- **Storage**: todas las claves con prefijo `dos:` (`src/config/app.ts`), sobre `{ v, data }`
  con parse/migración por store. La escritura a disco se agrupa (60 ms) y se fuerza al ocultar la app.
- **Respaldo**: Ajustes → *Exportar respaldo .json* (todas las claves menos estado efímero). Desde C2 v0.0.81 lleva
  `items` (conteo por sección) y `sum` (huella `c64:` sobre el JSON canónico de `keys`); al exportar se relee como lo
  haría *Importar* y se avisa si no se podría restaurar. La huella corta (`A1B2-C3D4`) se muestra al usuario; una clave
  ilegible en disco sale de memoria. *Qué incluye el respaldo* lista cada sección con su conteo. Al importar (v0.0.82)
  se muestra la huella y si sigue íntegra; un archivo editado o cortado (huella o conteos que no cierran) exige
  *Lo revisé: importar igual* antes de habilitar el botón, y se avisa si viene de una app más nueva o con fecha
  futura. La tabla suma Medidas, Antojos, Cafeína y Dolores cuando hay algo que mostrar. *Importar* valida el
  archivo clave por clave con el mismo parse/migración de cada store (`store.validate`), muestra ahora vs respaldo y
  reemplaza todo de una (si se llena la cuota a mitad, vuelve atrás). También desde el alta: *Tengo un respaldo*.
  Antes de reemplazar guarda lo actual en una bóveda IndexedDB (`src/core/storage/vault.ts`, fuera de la cuota de
  localStorage) para *Deshacer importación*; si hay misión y esa copia falla, no importa. Sobre una misión existente
  el modo por defecto es *Combinar* (`src/core/backup/merge.ts`): suma historial (pesajes por día, el más nuevo
  manda; carreras, fuerza y comidas por id) y deja perfil, ajustes y avisos del teléfono. Además, la primera apertura
  de cada día guarda una copia automática en la bóveda (`src/core/backup/auto.ts`), restaurable desde Ajustes. Desde
  C2 v0.0.83 quedan las de los últimos 3 días y la última de cada semana durante 4 semanas (`autoRetain`); si el día
  cambia con la app abierta, al volver a ella (o cada 30 min) se guarda la del día nuevo; *Guardar copia ahora* pisa la
  de hoy; las copias con huella rota se marcan *Dañada*, y sin IndexedDB se avisa que el .json es la única red.
- **Candidata a 1.0.0** (C2 v0.0.99): barrido completo de regresión sobre el build de producción (flujo de un día en
  3 teléfonos, estados vacíos, cortes de palabra, desbordes, objetivos táctiles, hojas, carrera en vivo, unidades,
  GPS falso, almacenamiento lleno, respaldo hostil, ida y vuelta, borrado y 5 años con fotos). Qué trae, cómo se
  instala, qué falta confirmar en un teléfono real y el criterio para pasar a 1.0.0:
  [`docs/RELEASE-1.0.0.md`](docs/RELEASE-1.0.0.md).
- **Seguridad y consistencia** (C2 v0.0.98): respaldo hostil (valores imposibles, `__proto__`, HTML en los textos)
  cargado en cada almacén y recorrido pantalla por pantalla. Arreglado: un perfil de 1e9 kg tiraba la pestaña y un
  pesaje de 1e308 kg o una carrera de 10¹² m colgaban los gráficos (ejes con millones de marcas). Ahora los ejes
  tienen tope (`stepTicks`), los hitos también, y el perfil exige valores físicos. *Borrar todos los datos* borra
  también las copias de la bóveda (antes el historial seguía restaurable), y los enlaces del mapa ya no sacan la app
  de la carrera. Ida y vuelta de un respaldo de 2,3 MB con fotos: los 16 almacenes idénticos. Sin `innerHTML`,
  scripts en línea ni vulnerabilidades en dependencias. Informe en
  [`docs/AUDIT-C2-0.0.98.md`](docs/AUDIT-C2-0.0.98.md).
- **Historial largo** (C2 v0.0.97): 1, 3 y 5 años de uso diario en todos los almacenes (el generador de la simulación
  estirado, `scripts/stress/long.ts`) más galería y fotos al tope, medidos con CPU ×4. Abre en 1 s con 5 años y no
  pierde memoria. Cupo de Safari: 1 año con fotos 57 %, 3 años 94 %, 5 años sin fotos 92 %. Al llenarse aparecieron
  dos fallas, arregladas: lo que no entraba quedaba sólo en memoria aunque después se liberara lugar (al cerrar se
  perdía), y el aviso de almacenamiento lleno se anotaba en una bitácora que tampoco entraba y se repetía en bucle
  16 veces por segundo (sonido y vibración de alerta 3 veces por segundo). Prueba de punta a punta en `scripts/stress/full.cjs`; detalle en
  [`docs/STRESS.md`](docs/STRESS.md).
- **Funciones congeladas** (C2 v0.0.96): hasta la 1.0.0 solo entran arreglos de errores, rendimiento, accesibilidad,
  textos y seguridad. El inventario cerrado de la 1.0 y lo que queda para después están en
  [`docs/FREEZE-1.0.md`](docs/FREEZE-1.0.md). `src/config/freeze.test.ts` vigila el contrato de datos: claves y versión
  de los 21 almacenes, claves de la bóveda, formato del respaldo y los identificadores de módulos y casillas del HUD;
  si algo de eso cambia sin migración, la prueba falla antes de que llegue a un teléfono.
- **Código muerto** (C2 v0.0.95): barrido con `npx knip` (configurado en `knip.json`, hoy da cero hallazgos). Se
  borraron 7 funciones y constantes que nadie usaba, se sacó el `export` a ~190 nombres que solo se usan dentro de su
  archivo (la interfaz pública de cada módulo es ahora la real) y se quitaron 23 envoltorios de formato que solo
  llamaban a `dec`/`int`. Sin TODOs, `console.log` ni código comentado; todas las clases propias del CSS están en uso.
- **Flujo completo en el celular** (C2 v0.0.94): prueba de punta a punta de un día real en Android (Pixel 5),
  iPhone 13 e iPhone SE emulados, con GPS falso y reloj simulado: alta con coma decimal → pesaje → comida por atajo →
  agua → carrera de 6 min con pausa → informe «Guardada» y en disco al instante → historial y calendario → serie de
  fuerza → exportar respaldo → recargar → restaurar en otro teléfono; axe y desbordes en cada pantalla clave. Arreglado
  en el camino: Esc no cerraba una hoja si el foco había quedado afuera (un botón que se deshabilita lo suelta); ahora
  cierra siempre la de más arriba. Lo que solo se ve en un teléfono real está en
  [`docs/CHECKLIST-CELULAR.md`](docs/CHECKLIST-CELULAR.md), para recorrer antes de cada versión.
- **Estados vacíos** (C2 v0.0.93): revisado con un alta nueva sin ningún dato, pantalla por pantalla y hoja por hoja
  (390 y 320 px): sin «NaN», «undefined» ni ceros engañosos, sin desbordes y axe limpio. El historial vacío ofrece *Salir
  a correr*; volumen semanal y km del año dicen que no hay km en vez de dibujar ejes vacíos; la deuda de sueño muestra
  «—» sin noches cargadas; los contadores animados llevan punto de miles (1.755 kcal) y el promedio semanal de peso, un
  decimal como todos los pesos.
- **Unidades consistentes** (C2 v0.0.92): todo número que se ve sale de `src/core/format/number.ts` y usa la norma
  argentina igual en todos los navegadores: coma decimal y punto de miles (`dec` 6,01 km · `int` 2.600 kcal · `num` 21,5
  sin ceros de relleno · `pct` 58 % con espacio fijo · `hm` 7:30 h), con el signo menos tipográfico «−». Antes convivían
  «2,50 L» y «2.50 L» en la misma pantalla y «7.597 KCAL ≈ 82.4 KM» usaba el punto para las dos cosas. Los ritmos y horas
  redondean antes de partir: ya no aparece «5:60» ni «7:60 h». `toFixed` queda solo para datos, SVG y coordenadas GPS.
- **Accesibilidad táctil** (C2 v0.0.91): todo botón, campo y selector mide al menos 44 × 44 px (antes había de 32–40 px),
  auditado en todas las pantallas, las hojas (comida, fuerza, HIIT, descanso, pesaje, carrera manual, avisos), el detalle
  de carrera y la carrera en vivo, a 320 y 390 px. El calendario de disciplina es una grilla con una sola parada de
  tabulación: flechas por día y semana, Inicio/Fin, Enter elige; al tocar se elige el día más cercano al dedo y el
  detalle trae botones ‹ › de 44 px para moverse sin acertarle a celdas de 12–16 px. Los marcadores de las frases
  (`~{km}`, `{kg}`) ya no se cortan en dos renglones, y la tarjeta de deuda baja la fecha de vencimiento si no entra.
- **Rendimiento** (C2 v0.0.90, auditado con 1000 carreras, 1000 pesajes y CPU ×4): una sola pasada de estilo y layout
  al arrancar (antes dos): la tipografía se precarga (`fontPreload` en `vite.config.ts`, antes llegaba tarde y
  obligaba a maquetar todo de nuevo), la zona roja se fija antes del primer layout (`useLayoutEffect`) y el shell no
  fuerza un `scrollTo` al montar. `sleepPerf` dejó de hacer una cuenta de fechas por carrera y por día (84 → 9 ms) y
  las conversiones de fecha se memorizan (`src/core/time/dates.ts`). A/B contra v0.0.89 (mediana de 8): primer
  pintado 1224 → 940 ms, bloqueo total (TBT) 593 → 344 ms, tarea más larga 541 → 336 ms. Ajustes → *Diagnóstico*
  muestra el arranque y las trabas de más de 50 ms medidas en el propio teléfono (`src/core/device/perf.ts`).
- **Carrera que no se pierde** (C2 v0.0.89): la carrera en curso se guarda cada 15 s, en cada km, al pausar y al ocultar
  la app (`dos:activeRun`, puntos compactos). Al abrir, `planRecovery` (`src/core/run/persist.ts`) decide: menos de
  3 h → vuelve en pausa con aviso (km, tiempo y «último guardado hace…»); de 3 h a 7 días → se cierra sola en el
  último guardado y queda en el historial con aviso en la bandeja; informe con ruta de vehículo → vuelve el informe
  esperando *Guardar igual* o descartar. Al finalizar, el registro se escribe en disco antes de borrar la copia en
  curso. Con localStorage lleno, la copia en curso y el registro final van a IndexedDB (`run:active`,
  `run:unsaved:<id>`) y pasan al historial solos al haber espacio, sin duplicar.
- **GPS que no anda** (C2 v0.0.88): `src/core/gps/issue.ts` diagnostica la causa (sin HTTPS, navegador sin GPS,
  permiso rechazado o bloqueado, ubicación del teléfono apagada, ubicación aproximada de ±km, sin satélites tras 45 s,
  señal perdida en carrera) y da los pasos para Android, iPhone o el APK, con *Reintentar* cuando sirve. El permiso se
  lee sin abrir el diálogo (`navigator.permissions`) y, al habilitarlo en ajustes o volver a la app con la ubicación
  encendida, el GPS se rearma solo. En carrera, un corte de más de 15 s + 20 s avisa una vez por voz y vibración
  («Señal GPS perdida», o la causa) y avisa al volver; la franja roja dice la causa. Los números grandes de la vista
  en carrera se ajustan al ancho del panel (`cqw`) y no se parten a 320 px ni con 1:02:33.
- **Fotos livianas** (C2 v0.0.87): cada clase de foto tiene su tope (`src/core/media/budget.ts`: avatar 256 px/24 KB,
  control 720 px/120 KB, banner 960 px/48 KB, galería 360 px/22 KB), WebP donde el navegador lo codifica, sin EXIF ni
  ubicación. Al arrancar, las que entraron pasadas de tope más de 25 % (respaldo viejo o editado) se achican solas y
  queda aviso en la bandeja. Ajustes → *Almacenamiento* muestra peso por clase y *Recomprimir fotos* (todas, con copia
  para deshacer; solo reemplaza si ahorra 10 % o más). El selector rechaza con mensaje claro HEIC, archivos que no son
  imagen, de más de 40 MB o dañados.
- **Modo simulación** (C2 v0.0.85): Ajustes → *Modo simulación* (o *Probar con datos de prueba* en el alta) guarda los
  datos reales en la bóveda (`sim:real`, verificada por huella), carga una campaña de prueba de 42 días generada con
  semilla (`src/core/sim/generate.ts`: pesajes, comidas con días fallados, carreras GPS con ruta y splits, manuales,
  intervalos, fuerza, sesiones, medidas, cafeína, dolores, antojos; ids con prefijo `sim-`) y marca `dos:sim` antes de
  escribir. Ajustes, frases, atajos y campaña siguen siendo los del operador. Franja fija «Simulación · datos de
  prueba»; copias automáticas pausadas; exportar marca el archivo (`sim: true`, `deficit-os-simulacion-…`); importar
  queda bloqueado. Al salir vuelven exactos los datos reales y lo cargado se descarta.
  Limpieza (v0.0.86): importar un respaldo de simulación pide *Importar datos de prueba igual*; la auditoría marca los
  registros con id `sim-` mezclados con datos reales (`src/core/sim/clean.ts`, `kind: 'sim'`) y *Modo simulación →
  Mantener para limpiar* los quita con punto para deshacer (pesajes, medidas y antojos no llevan id: se avisa). Si la
  bóveda perdió la copia real, la salida ofrece volver a la última copia automática real o descartar y empezar de cero;
  fuera de simulación, la copia `sim:real` que ya no hace falta se borra al arrancar.
- **Registro de cambios** (C2 v0.0.84): `CHANGELOG.md` entra como texto en un pedazo aparte (precacheado) y se lee con
  `parseChangelog` (`src/core/changes/`). Ajustes → *Registro de cambios*: versión instalada, búsqueda sin tildes, por
  campaña, de a 8 y con *Nuevo* en lo que trajo la última actualización. Al arrancar una versión nueva avisa una vez
  (aviso + campana) cuántos cambios trae desde la anterior (`ui.appSeen`, o el arranque anterior si nunca se anotó);
  en el alta, con carrera en curso o al cambiar de campaña no avisa.
- **Rendimiento**: ver [docs/AUDIT-0.0.50.md](docs/AUDIT-0.0.50.md). HUD y Correr van en el paquete principal;
  Peso, Historial, Ajustes, el alta, la hoja de compartir, el mapa y el análisis se cargan aparte
  (`src/screens/lazy.tsx`), se precargan en reposo y están en el precache del service worker.
- **PWA**: `public/manifest.webmanifest`, íconos generados con `node scripts/gen-icons.cjs`, service worker en
  `src/sw/` (tipado aparte con `tsconfig.sw.json`, empaquetado por `vite.sw.ts` en el build). Sólo se registra en
  producción. Ver [docs/AUDIT-0.0.60.md](docs/AUDIT-0.0.60.md).
- **Avisos**: `notify()` (`src/state/notify.ts`) muestra el toast, dispara sonido/vibración según el tono
  (Ajustes → *Respuesta sensorial*) y con `log: true` lo guarda en la bitácora (campana de la barra superior).
  Los eventos de estado (rango, racha, veredicto de ayer, desafíos, deuda) salen de comparar una foto
  persistida (`src/core/notify/events.ts`); la primera carga es silenciosa.
- **Movimiento**: conteos (`<Tick>`), barras (`bar-fill`), entrada de tarjetas (`screen-stack`) y presión táctil.
  Cambios de estado (`<Changed>` en `components/ui/Changed.tsx`): el valor nuevo cae y se enciende, la línea destella,
  el sello salta (anillo verde al cumplir); nunca al montar. Alerta nueva (`<FreshAlert>`): interferencia una sola vez
  por sesión. Todo se apaga con *reducir movimiento* del sistema o con Ajustes → Apariencia (`html[data-motion=off]`). Nunca queda un `transform` residual en las tarjetas
  (las hojas `fixed` viven dentro de ellas).
- **Predictor**: `src/core/mission/predict.ts` (ritmo de 7 días → fecha, banda, deriva, histéresis de «Vas tarde»)
  y `scenario.ts` (simulador). Gráficos en `src/core/chart/` (cálculo) + `src/components/charts/` (SVG con mira,
  teclado y tabla). Ver [docs/AUDIT-0.0.70.md](docs/AUDIT-0.0.70.md).
- **Presión y penalizaciones** (campaña 2, bloque A): Índice de Disciplina (`core/discipline/disciplineIndex.ts`),
  Zona Roja (`core/mission/redZone.ts`, marca `html[data-zone]`: la marca pasa a rojo y aparece un marco),
  operador inactivo a las 48 h (`html[data-inactive]`, HUD en gris salvo lo marcado `data-keep-color`), semáforo
  diario, tarjeta de estado, modo Sin piedad, escudo de fin de semana y ajuste automático del límite. El límite de
  cada día sale de `limitFor()` (`state/ledger.ts`): base por peso − deuda de la semana − escudo, nunca bajo el piso;
  escudo y ajuste rigen desde el día en que se encienden (`shieldFrom`, `adjustFrom`), nunca para atrás. Medidas
  (`dos:measures`), cintura/altura, hitos, excusas (`note` del día), días limpios (chatarra por nombre o marca) y la
  auditoría de integridad (`core/audit/audit.ts`, reparación con punto para deshacer).
- **Telemetría GPS** (campaña 2, bloque B, `src/core/run/`): señal lista (`core/gps/readiness.ts`), ritmo suavizado
  (EMA que no cruza pausas), desnivel (mediana + histéresis de 4 m), tiempo en movimiento, ritmo objetivo con liebre,
  cuenta regresiva con voz, último km, km/h, bloqueo de pantalla (`state/runLock.ts`), vueltas manuales, kcal por
  minuto, comparación en vivo con la carrera anterior, informe post carrera, gráfico de ritmo por km, etiquetas de
  terreno y clima, calculadora ritmo→kcal, filtro de rutas en vehículo (no se guardan solas), km del mes y del año,
  y modo ahorro extremo con batería (`state/runPower.ts`). En pantallas bajas (≤ 700 px, variante `short:`) el
  mapa en vivo se esconde y todo entra sin superponerse desde 320×568.
- **Entrenamiento complementario** (campaña 2, bloque C, `src/core/training/`, `src/core/strength/`,
  `src/core/body/`): motor de rutinas guiadas por tiempo absoluto (`timeline.ts`, `state/routine.ts`: sigue con la
  hoja minimizada o tras recargar), Quema 10/15, HIIT configurable, series × reps con récords, reto 100, descanso
  activo con cupo semanal, carga aguda/crónica y sobrecarga (`load.ts`), calentamiento y enfriamiento guiados, pasos,
  plan semanal automático con reprogramador de días perdidos (`weekPlan.ts`), prueba de esfuerzo de 1 km o Cooper
  como modo de carrera (`fitnessTest.ts`, corta sola), índice de mejora contra el primer mes (`fitnessIndex.ts`),
  intensidad del día Suave/Estándar/Asalto (`intensity.ts`), sueño con calidad y su correlación con el ritmo
  (`sleep.ts`, `sleepPerf.ts`), cafeína con vida media y hora de corte (`caffeine.ts`, `dos:caffeine`), día de
  recuperación justificado por datos (`recovery.ts`) y molestias/dolores por zona (`pain.ts`, `dos:pains`): el dolor
  fuerte en piernas frena la carrera, sugiere intensidad suave y habilita la recuperación.
- **HUD visual y personalización** (campaña 2, bloque D): tablero de 4 casillas, galería y comparador de fotos,
  parches, banner de misión, modos solar y nocturno, acentos, letra extra grande, vibración por evento, voz
  configurable, frases del comandante, reporte de campo, distancia al objetivo, modo enfoque total
  (`core/focus/`), y en el Historial calendario mensual (`core/history/month.ts`), filtros y orden
  (`core/history/filter.ts`, en `dos:ui`) y salto por fecha (`core/history/jump.ts`, `state/calendar.ts`).
- **Pantallas chicas**: sin palabras partidas ni desbordes desde 280 px (Galaxy Fold plegado), con letra extra grande
  y escala 130 %. Selectores que bajan enteros de renglón, grillas `grid-fit-N` (tantas columnas como entren de
  N×0,25 rem, más anchas con letra grande), filas de 4 datos que pasan a 2×2 (`data-stats4`) y barra inferior en
  un renglón con el teléfono acostado (variante `low:`, alto ≤ 30 rem).
- **Colores**: `void #000`, `panel #111`, `line #222`, `alert #FF2A2A`, `ok #00FF66`, `active #FFB800`.
- **Frases propias** (`src/core/phrases/`, Ajustes → Frases propias): atraso/ventaja/clavado (con `{kg}` y `{km}`
  reemplazados por números reales) y antojo; se mezclan con las del sistema o van solas. El lema reemplaza
  «SIN EXCUSAS.» en las tarjetas compartibles. Entran en el respaldo y se combinan sin duplicar.
- **Accesos rápidos del HUD** (`src/core/hud/actions.ts`, Ajustes → Accesos rápidos): hasta 4 botones bajo el
  mensaje del sistema (agua, pesaje, correr, antojo o una comida). Las comidas piden doble toque.
- **Módulos del HUD** (`src/core/hud/layout.ts`, Ajustes → Módulos del HUD): mensaje, accesos, estado y progreso
  quedan fijos arriba; los módulos restantes (35 en C2 v0.0.80) se reordenan (▲▼, el foco sigue al módulo) y se ocultan. Desvío y
  KM de deuda se pueden mover pero no esconder. Los módulos nuevos de versiones futuras aparecen junto a su vecino.
- **Temas** (`src/core/theme/themes.ts`, Ajustes → Apariencia): Táctico, Rojo sangre, Verde táctico, Blanco minimal.
  Cambian solo `brand` (navegación, botón primario, selectores, foco) y el tinte de `panel`/`line`; los colores de
  estado no cambian nunca. Un test verifica contraste ≥ 4,5:1 y distancia de color contra verde/rojo/ámbar.
- **Escala de interfaz** (Ajustes → Apariencia): 100 / 115 / 130 % sobre la letra que eligió el usuario en el
  sistema. Todo el texto va en `rem`; los gráficos dibujan en px lógicos y el SVG entero se agranda con `viewBox`
  (`src/components/charts/scaled.ts`), así nada se encima. El zoom con pellizco está permitido salvo durante una
  carrera (`src/state/zoomLock.ts`), donde un toque accidental no puede mover la pantalla.
- **Accesibilidad**: hojas y el protocolo anti-antojo son modales de verdad (`src/components/ui/useModal.ts`:
  portal, resto de la app `inert`, foco adentro, Tab cíclico, Esc cierra la de arriba y el foco vuelve). `mute`
  (#4a4a4a) es solo decoración o deshabilitado; todo texto que informa va en `dim` o más claro. Barrido axe
  (WCAG 2.2 AA) en todas las pestañas con los 4 temas y escalas 100/115/130: 0 violaciones en 0.0.82.
- **Legibilidad**: rótulos cortos (1–3 palabras, ejes, unidades) pueden ir a 9–10 px; frases, títulos de tarjeta
  (`HudFrame`) y rótulos de campo (`hud-caption`) van a 12 px como mínimo. Lighthouse: accesibilidad 100.
  Cierre de la personalización: [docs/AUDIT-0.0.85.md](docs/AUDIT-0.0.85.md).
- **Rendimiento y robustez** (0.0.86–0.0.95):
  - pantallas perezosas;
  - fotos WebP con tope de bytes;
  - medidor de almacenamiento contra 5 MB, con «Compactar rutas viejas»;
  - guardado anti-cierre compacto;
  - mapa en vivo que no persigue al corredor;
  - nada animado en reposo;
  - con el almacenamiento lleno: arranque intacto, respaldo desde memoria y copias de emergencia en IndexedDB;
  - tope de escala en pantallas angostas;
  - cambio de día exacto a la medianoche.

  Mediciones en [docs/STRESS.md](docs/STRESS.md), cierre en [docs/AUDIT-0.0.95.md](docs/AUDIT-0.0.95.md).
- **Tarjetas compartibles** (`src/core/share/cards.ts`): post 4:5 (1080×1350) o historia 9:16 (1080×1920, el
  bloque centrado con 300 px arriba y 270 abajo para la interfaz de la red). Logo y paneles toman el tema; el color
  del resultado (verde/rojo/ámbar) no cambia. Se recuerda el último formato.

## Versiones

Ver [CHANGELOG.md](CHANGELOG.md).
