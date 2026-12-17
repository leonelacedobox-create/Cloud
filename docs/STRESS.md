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
