# Auditoría 0.0.70: gráficos avanzados y predictor (cierre de 0.0.61–0.0.70)

## Qué se entregó

| Versión | Pieza |
|---|---|
| 0.0.61 | Curva de ritmo por carrera (≥1 km) con media móvil de 5, mejor marca y tendencia; eje invertido (más rápido = arriba) |
| 0.0.62 | Ritmo vs peso: dispersión + recta de mínimos cuadrados, veredicto solo con ≥6 carreras, ≥1,5 kg de rango y r ≥ 0,3 |
| 0.0.63 | Volumen semanal (12 semanas) contra la meta de km de los desafíos |
| 0.0.64 | Balance calórico diario (barras divergentes sobre el límite) + kg teóricos vs reales con veredicto de subregistro |
| 0.0.65 | Historial con dos vistas (Carreras / Análisis); el análisis se carga diferido |
| 0.0.66 | Predictor de fecha real de llegada con el ritmo de los últimos 7 días (mínimos cuadrados + banda de error) |
| 0.0.67 | Deriva de la predicción: cómo se movió la fecha en los últimos 14 días |
| 0.0.68 | Simulador de escenarios: comer menos / correr más → nueva fecha y brecha contra el límite |
| 0.0.69 | Proyección punteada en la curva de peso + aviso automático «Vas tarde» / «De vuelta en fecha» |
| 0.0.70 | Fecha de llegada en la tarjeta compartible de progreso; tono del predictor unificado en `core` |

## Reglas de los gráficos (todas las piezas)

- Líneas de 2 px, marcadores de 8 px con aro del color del panel, y solo cuando no se pisan (≥ 11 px entre puntos).
- Un solo eje Y por gráfico; nunca doble eje.
- Leyenda más etiquetas directas en los extremos; el texto usa tintas de texto, nunca el color de la serie.
- Mira (crosshair) con tooltip, teclado (← →) y vista de tabla en cada gráfico.
- Rojo / verde / ámbar se reservan para el estado (déficit, meta cumplida, métrica activa).

## Verificado

- **Tests**: 76 archivos, 283 casos (núcleo puro: series, regresión, balance, predicción, escenarios, eventos).
- **Predicción**: fechas sin errores de redondeo (techo con −1e-9) y con pesajes desordenados (la ventana usa
  fechas ordenadas). Estancado (menos de 35 g/semana) → «Nunca». Más de 3 años → «+3 años».
- **Aviso «Vas tarde»**: tiene histéresis. Se activa con más de 3 días de atraso y se apaga con ≤ 0, así que no
  parpadea alrededor del límite. La primera carga no avisa.
- **Rendimiento**: con 1000 pesajes, `predictArrival` tarda 0,05 ms y el historial de 14 días 0,54 ms. Análisis con
  300 carreras y CPU ×4: 467 ms la primera apertura, 140 ms al volver.
- **Bug real encontrado y corregido (0.0.65)**: el botón «Ver carrera» del tooltip nunca funcionaba. El `blur` del
  SVG borraba la selección antes del clic. Ahora el foco se conserva si va a un elemento dentro del gráfico.
- **Capturas revisadas**: semilla en fecha (marca verde «LLEGADA dd/mm») y semilla lenta (marca roja
  «AL LÍMITE xx.x»). Ninguna etiqueta se pisa y la consola queda sin errores.

## Límites conocidos (a propósito)

- El predictor mira solo 7 días: reacciona rápido a un cambio real, pero también a la retención de líquido. Por eso
  muestra la banda temprano–tarde y la deriva, y el aviso pide 3 días de atraso antes de sonar.
- El balance calórico depende de lo que se registra: si faltan comidas, el veredicto «subregistro» lo marca.
  No se inventan datos.
