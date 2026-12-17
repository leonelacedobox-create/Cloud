# Auditoría 0.0.95: rendimiento y robustez (cierre de 0.0.86–0.0.95)

## Qué se entregó

| Versión | Pieza |
|---|---|
| 0.0.86 | Pantallas perezosas: Peso, Historial, Ajustes y la hoja de compartir se cargan aparte, se precargan en reposo y funcionan sin red |
| 0.0.87 | Estrés con 500 y 1000 carreras: Peso pagina de a 30, el análisis se precarga, sin fugas de DOM |
| 0.0.88 | Fotos en WebP (JPEG en Safari) con tope de bytes: 40 → 17 KB por foto de control |
| 0.0.89 | Almacenamiento: medidor contra 5 MB, aviso al 60/85 %, compactar rutas de más de 6 meses |
| 0.0.90 | Carrera larga: guardado anti-cierre 9× más chico; el mapa sigue sin perseguir y el marcador usa SVG |
| 0.0.91 | Batería en reposo: fin del parpadeo eterno; las alertas parpadean en el compositor |
| 0.0.92 | Almacenamiento lleno: la app no arranca vacía; el respaldo incluye lo que no entró; copias de emergencia |
| 0.0.93 | Pantallas chicas: tope de escala por ancho y textos que no se enciman en 320 px |
| 0.0.94 | Medianoche con la app abierta: el día cambia al instante |

Detalle de cada medición en [STRESS.md](STRESS.md).

## Decisiones

- **Medir antes de optimizar, con datos de verdad.** Generador de 500 y 1000 carreras con rutas
  (`scripts/stress/gen.ts`), CPU ×4 para simular un teléfono de gama baja y GPS falso con reloj adelantado para 2 h
  de carrera en segundos (`scripts/stress/longrun.cjs`). Cada versión cita sus números antes y después.
- **Ningún dato se pierde por falta de lugar.** El presupuesto es el límite más estricto (Safari: 5 MB, 2 bytes por
  carácter). Compactar sólo simplifica la geometría de rutas viejas: distancia, tiempos, parciales y récords ya
  están guardados aparte y no cambian. Cuando una escritura falla, lo último vive en memoria. De ahí sale el
  respaldo, y la copia de emergencia va a IndexedDB, que tiene otra cuota.
- **Abrir siempre muestra lo que hay en disco.** Que el almacenamiento esté lleno no puede hacer que la app arranque
  vacía. Ese caso existía y caía en el onboarding.
- **La batería es parte del producto.** Nada se anima para siempre en reposo. En carrera, el mapa se mueve sólo si
  el corredor sale del 40 % central y la ruta se redibuja cada vez menos cuanto más larga es. «Mapa off» sigue
  siendo el modo más barato: 62 ms/s contra 114 en la hora 2, con CPU ×4.
- **La escala elegida se respeta hasta donde no rompe.** En pantallas angostas el agrandado extra se limita por
  ancho y Apariencia lo dice. La letra del sistema nunca se pisa.

## Medido (build de producción, Chromium, CPU ×4)

| | 0.0.85 | 0.0.95 |
|---|---|---|
| Bundle principal | 468 kB (149 kB gzip) | 431 kB (137 kB gzip); mapa 151 kB y análisis 31 kB aparte |
| Arranque hasta el HUD con 1000 carreras | 870 ms | 707 ms |
| Tarea más larga del arranque | 212 ms | 182 ms |
| Peso con 1000 pesajes (tarea más larga) | 315 ms | 104 ms |
| HUD en reposo (5 s) | 300 recálculos de estilo, 91 ms | 0 recálculos, 6 ms |
| Guardado anti-cierre a las 2 h de carrera | 1225 KB | 137 KB |
| Hilo principal en la hora 2 de carrera | 181 ms/s | 114 ms/s |
| `dos:runs` con 1000 carreras tras compactar | 1839 KB | 1388 KB |
| Foto de control (escena 8192×4096) | 40 KB JPEG | 17 KB WebP |
| Heap en el HUD con 1000 carreras | 18 MB | 18 MB; nodos estables tras GC |

## Verificado de punta a punta (Playwright)

| Escenario | Resultado |
|---|---|
| Sin red, con el service worker instalado | Ajustes, Historial y Peso cargan; 24 archivos en precache |
| Compactar 820 carreras viejas | −474 KB; km y mejor 1K idénticos; la carrera compactada dibuja su ruta con colores de ritmo |
| Almacenamiento al 60 % y al 85 % | Aviso ámbar y aviso rojo, una vez cada uno, también en la bitácora |
| Carrera de 2 h, cierre forzado a la mitad | Vuelve en pausa con 21,51 km y 2:00:04; se guarda con 21 parciales |
| Carrera con GPS emulado e intervalos | Distancia correcta; «¡CORRÉ! 1/8 00:54» a los 6 s |
| localStorage lleno hasta el último byte | Abre en el HUD; el peso nuevo queda en el respaldo exportado y en la copia de emergencia |
| Recargar sin liberar lugar y volver a fallar | Otra copia de emergencia sin pisar la anterior; al liberar lugar y restaurarla, vuelve el peso |
| 320, 360 y 390 px a 100 y 130 % | 0 desborde horizontal; ningún texto excede su caja (salvo meses del calendario, a propósito) |
| 23:58:40 → 00:00:16 con la app abierta | Cierra el día, avisa «Ayer fallaste» y el agua vuelve a 0, todo al instante |
| Regresiones: importar, deshacer, combinar, copias automáticas, frases, accesos, módulos | Sin cambios |

Tests: 91 archivos, 355 casos.

## Accesibilidad

- axe-core sobre todas las pestañas, vistas del historial y la hoja de compartir, con 4 combinaciones de tema y
  escala: **0 violaciones**.
- Lighthouse 12.8 (móvil, pantalla de alta): rendimiento **96–97**, accesibilidad **100**, buenas prácticas **100**.
  Rendimiento varía ±1 entre corridas; en 0.0.85 fue 97–98 con un bundle 8 % más grande.

## Pendiente y riesgos (para la Fase 7)

- **Nada de esto corrió en un teléfono real.** El GPS de verdad (precisión, saltos, pantalla apagada), Wake Lock,
  voz y vibración en carrera; instalar en iOS; WebP en un respaldo hecho en Android y abierto en iOS < 14; `inert`
  en Safari < 15.5; lector de pantalla sobre las hojas modales.
- **El límite real de Safari** se supone en 5 MB (no medido). Si fuera menor, el medidor avisa tarde, pero la copia
  de emergencia y el respaldo desde memoria cubren el fallo.
- **IndexedDB puede no existir** (algunos WebViews, modo privado viejo). Ahí no hay copia de emergencia: queda el
  aviso de exportar el respaldo, que sí incluye lo que no entró.
- **La carrera se guarda cada 15 s.** Si el sistema mata la app, se pierden como mucho esos segundos de ruta. La
  distancia se recupera hasta el último guardado.
