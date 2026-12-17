# Auditoría 0.0.85: personalización (cierre de 0.0.76–0.0.85)

## Qué se entregó

| Versión | Pieza |
|---|---|
| 0.0.76 | Temas: Táctico, Rojo sangre, Verde táctico, Blanco minimal. Cambian marca y tinte de paneles, nunca los colores de estado |
| 0.0.77 | Frases propias (atraso / ventaja / clavado / antojo, con `{kg}` y `{km}`) y lema propio en las tarjetas |
| 0.0.78 | Accesos rápidos del HUD: hasta 4 (agua, pesaje, correr, antojo, comidas con doble toque) |
| 0.0.79 | Escala de interfaz 100 / 115 / 130 % (todo en `rem`), gráficos escalados enteros, zoom con pellizco salvo en carrera |
| 0.0.80 | Tarjetas compartibles en historia 9:16 además de post 4:5, con el tema activo |
| 0.0.81 | Módulos del HUD: reordenar y ocultar; desvío y deuda se mueven pero no se esconden |
| 0.0.82 | Accesibilidad: hojas modales reales, contraste de textos secundarios, nombres accesibles, listas bien formadas |
| 0.0.83 | Legibilidad: frases, títulos de tarjeta y rótulos de campo a 12 px mínimo |
| 0.0.84 | Logros en silencio: los logros menores van a la bitácora; fallos y misión cumplida saltan siempre |

## Decisiones de producto

- **La personalización no puede esconder fallos.** El tema no toca rojo/verde/ámbar. Desvío y KM de deuda no se
  ocultan del HUD. Los avisos de fallo no se silencian. Personalizar cambia cómo se ve, no qué se ve.
- **Marca ≠ estado.** El color del tema es un token propio (`brand`) para la navegación, el botón primario, los
  selectores y el foco. Si el tema pudiera volver rojo el botón primario, el rojo dejaría de significar déficit.
  `themes.test.ts` exige contraste ≥ 4,5:1 y distancia de color contra los tres colores de estado.
- **Escalar es escalar todo.** A 130 % el texto crece y los gráficos también (SVG con `viewBox` lógico). Si solo
  creciera el texto, las etiquetas se encimarían sobre ejes que siguen del mismo tamaño. El toque se traduce a
  coordenadas de dibujo (`localPoint`): la mira cae bajo el dedo a 100, 115 y 130 % (±1 px medido).
- **Zoom con pellizco** permitido salvo durante una carrera, donde un toque accidental no puede mover la pantalla.
- **Tamaños de texto:** un rótulo corto (eje, unidad, 1–3 palabras) puede ir a 9–10 px. Lo que se lee para actuar
  (frases, títulos de tarjeta, rótulos de campo) va a 12 px como mínimo. `mute` es solo decoración o deshabilitado.

## Todo entra en el respaldo

Tema, escala, accesos, módulos, formato de tarjeta y logros en silencio viven en `settings`. Frases y lema viven en
`phrases`. Ambos stores van en el respaldo y se validan con su propio `parse` al importar: un valor desconocido
vuelve al de fábrica (`parseHudLayout`, `isUiScale`, `isCardFormat`, …), y un módulo agregado en una versión futura
aparece junto a su vecino, no al final ni perdido.

## Verificado de punta a punta (Playwright, build de producción)

| Escenario | Resultado |
|---|---|
| Cambiar de tema | Navegación, botón primario y foco cambian en vivo y persisten; rojo/verde/ámbar idénticos en los 4 |
| Frase propia de atraso con `{kg}`/`{km}` | El banner muestra «1.0 KG DE GRASA ENCIMA. 81 KM. YA.»; un duplicado se rechaza |
| Acceso +250 ml / comida | Agua 2500 → 2750; la comida pide doble toque y se desarma a los 3 s |
| Escala 130 % | Raíz 20,8 px, 0 desborde horizontal, botón flotante sobre la barra, gráficos sin encimarse |
| Toque en la curva de peso a 100/115/130 % | Mira a ±1 px del dedo; tooltip a 10 px de la mira |
| Historia 9:16 en Rojo sangre | PNG 1080×1920, logo y panel del tema, archivo `-historia.png`, formato recordado |
| Mover «Curva de peso» arriba con teclado | El foco sigue al módulo; al llegar arriba pasa a «Bajar»; orden y ocultos persisten |
| Hoja modal | Foco adentro al abrir, resto de la app `inert`, Tab no sale (0 de 25), Esc cierra y el foco vuelve al botón |
| Logros en silencio | Ascenso y «De vuelta en fecha» solo en la campana; «Degradado» salta igual |

Ningún escenario tuvo errores de consola. Tests: 86 archivos, 338 casos.

## Accesibilidad medida

- axe-core (WCAG 2.0/2.1/2.2 A y AA + buenas prácticas) sobre HUD, Correr, Peso, Historial (lista, análisis,
  calendario), Ajustes y la hoja de compartir, con Táctico 100 %, Blanco minimal 130 %, Rojo sangre 115 % y Verde
  táctico 100 %: **0 violaciones** (antes de 0.0.82: 6 reglas).
- Lighthouse 12.8 (móvil, pantalla de alta): rendimiento **98**, accesibilidad **100** (era 93 por
  `user-scalable=no`), buenas prácticas **100** (era 96 por letra chica: texto legible 42 % → 85 %).

## Pendiente y riesgos

- **Bundle principal 468 kB (149 kB gzip).** Solo el mapa y el análisis se cargan aparte. Fase 6 (0.0.86–95):
  pantallas perezosas, compresión de fotos, compactación del almacenamiento y pruebas con cientos de carreras.
- Lighthouse solo mide la pantalla de alta (perfil vacío). En el HUD, el 60 % de los elementos de texto sigue bajo
  12 px: son rótulos cortos y ejes, a propósito (estilo HUD). Con escala 115/130 % baja al 31 %.
- No verificado en un teléfono real: lector de pantalla (TalkBack/VoiceOver) sobre las hojas modales y el
  comportamiento de `inert` en Safari iOS < 15.5 (no lo soporta: la hoja sigue funcionando, pero sin aislar el fondo).
