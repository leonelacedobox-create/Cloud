# Auditoría 0.0.60: PWA (cierre del bloque 0.0.56–0.0.60)

## Qué se entregó

| Versión | Pieza |
|---|---|
| 0.0.56 | Manifest (standalone, vertical, negro absoluto, es-AR) + íconos 192/512, maskable y apple-touch 180 |
| 0.0.57 | Service worker propio (sin dependencias): precache del build + `public/`, shell offline, assets caché-primero, teselas del mapa cacheadas (CORS, tope 1200) |
| 0.0.58 | Aviso de actualización (bloqueado durante una carrera) + indicador OFFLINE + diagnóstico de red/SW/teselas |
| 0.0.59 | Instalación: botón nativo (Android/Chrome), pasos iOS, tarjeta única en HUD; accesos directos del ícono |
| 0.0.60 | Almacenamiento persistente (pedido automático al instalar; botón «Proteger datos»), uso/cuota del origen |

## Verificado (Chromium headless + Playwright)

- **Manifest**: `Page.getAppManifest` sin errores; `Page.getInstallabilityErrors` → `[]`.
- **Offline**: con el SW activo, `setOffline(true)` + recarga → el HUD renderiza completo; la pestaña Correr
  (chunk perezoso del mapa) abre sin red.
- **Bug encontrado y corregido**: el servidor manda `Vary: Origin` y los módulos ES se piden con `Origin`, así que
  `cache.match` fallaba offline (pantalla negra). Se usa `ignoreVary: true`.
- **Actualización**: build nuevo → `reg.update()` → franja «Actualización lista» → Aplicar → recarga con la caché
  nueva, la vieja se borra, la franja desaparece.
- **Instalación**: `beforeinstallprompt` simulado → botón «Instalar app» → `prompt()` llamado, tarjeta oculta al aceptar.
  En iPhone se muestran los pasos de Safari. «Ahora no» persiste.
- **Atajos**: `?go=water` suma 250 ml, muestra aviso y limpia la URL; `?go=craving` abre el protocolo de antojo.

## Lighthouse 12 (móvil, preview local, pantalla de onboarding)

| Categoría | Puntaje |
|---|---|
| Rendimiento | 97 |
| Accesibilidad | 93 |
| Buenas prácticas | 96 |

FCP 1.7 s · LCP 2.1 s · TBT 150 ms · CLS 0 · Speed Index 1.7 s.

Hallazgos que **no** se corrigen, por decisión de diseño (documentados para no ocultarlos):

1. `user-scalable=no` / `maximum-scale=1`: el zoom por pellizco se bloquea a propósito (HUD de app, evita zoom
   accidental corriendo y el auto-zoom de iOS al enfocar inputs). Contrapartida de accesibilidad real:
   **pendiente para Fase 5** una «Escala de interfaz» propia (100/115/130 %) en Ajustes.
2. Texto < 12 px (≈ 69 % del texto en onboarding): etiquetas HUD de 9–11 px en mayúsculas con tracking amplio.
   Misma solución: la escala de interfaz de Fase 5.

## No verificable desde acá (requiere teléfono real)

- iOS: Safari no expone `beforeinstallprompt` ni `navigator.vibrate`; el splash de inicio usa `background_color`.
- Teselas: CARTO debe responder con CORS (se pide con `crossOrigin`); si un día no lo hiciera, el mapa seguiría
  funcionando con red pero sin caché offline.
- El SW exige HTTPS (o `localhost`). En la red local por IP no hay modo offline ni GPS: hace falta publicar
  (GitHub Pages) para probar en el celular.
- `navigator.storage.persist()`: Chrome lo concede solo con la app instalada o sitio usado; Firefox pregunta.
