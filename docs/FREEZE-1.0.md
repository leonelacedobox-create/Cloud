# DEFICIT//OS · congelamiento de funciones hacia 1.0.0

**Vigente desde C2 v0.0.96.** **C2 v0.0.99 es la candidata a 1.0.0:** qué trae, cómo se instala y qué falta probar en
el teléfono está en [RELEASE-1.0.0.md](RELEASE-1.0.0.md).

**Excepción por orden explícita del operador (C2 v0.0.100):** el add-on «Protocolo de Evacuación» entra como módulo
aparte (`src/modules/evacuation/`), en micro-parches, sin tocar el formato de ningún almacén existente. Suma un
almacén propio, `evac` (`v1`). Plan y estado en [EVACUACION.md](EVACUACION.md).

Desde acá hasta la 1.0.0 no entra ninguna función nueva. Solo se aceptan:

1. **Errores**: algo que no hace lo que dice, pierde datos o se cuelga.
2. **Rendimiento**: arranque, trabas, batería.
3. **Accesibilidad y textos**: contraste, objetivos táctiles, lectores de pantalla, ortografía, unidades.
4. **Seguridad y privacidad**.

Todo lo demás (una pantalla nueva, un módulo nuevo, otro gráfico, otro ajuste) va a la lista de después de 1.0.
Un cambio que toque datos guardados necesita **migración** (ver abajo), aunque sea un arreglo.

## Contrato de datos (lo vigila `src/config/freeze.test.ts`)

Los teléfonos ya tienen datos guardados y respaldos .json. Estas cosas **no cambian sin migración**:

| Qué | Valor congelado |
|---|---|
| Prefijo de localStorage | `dos:` |
| Almacenes y versión de formato | 22 almacenes, todos `v1` salvo `profile` en `v2` (`evac` desde C2 0.0.100) |
| Claves sueltas de localStorage | `boot`, `activeRun`, `sim` |
| Bóveda (IndexedDB `dos-vault`) | `run:active`, `run:unsaved:<id>`, `pre-import`, `sim:real`, `auto:<día>`, `sos:<fecha>` |
| Formato del respaldo | `deficit-os-backup` |
| Módulos del HUD (orden guardado del usuario) | 35 identificadores |
| Casillas del tablero principal | 14 identificadores |

Para cambiar un formato: subí la `version` del almacén, convertí lo viejo en su `parse` (los datos `v` anteriores
tienen que seguir cargando), agregá una prueba con un dato viejo real y recién entonces actualizá la lista de la
prueba de congelamiento.

## Inventario de la 1.0

Lo que sigue es la 1.0: si no está acá, no está en la 1.0.

### HUD
Mensaje del sistema y banner de misión · tablero de 4 casillas configurable (14 métricas) · accesos rápidos
(agua, pesaje, correr, enfoque, antojo, comidas) · semáforo del día (déficit, movimiento, agua) · 35 módulos
reordenables y ocultables, dos fijos (desvío de misión y km de deuda): desvío, cuenta regresiva de pesaje, reporte
de campo, plan semanal, intensidad, predicción, distancia al objetivo, proyección 30/60/90, simulador, presupuesto
calórico con calculadora de deuda, hidratación, sueño, sueño vs rendimiento, cafeína, pasos, fuerza, rutinas y
HIIT, reto 100, carga y fatiga, molestias, índice de mejora física, checklist, racha, índice de disciplina, días
limpios, desafíos semanales, parches tácticos, km del mes, calendario de disciplina, km de deuda, tendencia,
semana vs semana, cintura/altura, curva de peso y operador (rangos). Zona roja fija bajo la barra de estado. Modo
sin piedad. Antojo de emergencia. Modo enfoque total.

### Correr
Carrera, intervalos y prueba (1 km y Cooper 12 min) · GPS con diagnóstico por causa y reintento automático ·
meta de sesión (libre, km, tiempo, kcal) · ritmo objetivo · fantasma contra la carrera anterior · vueltas ·
auto-pausa · modo supervivencia, ahorro extremo, mapa opcional, km/h o min/km · voz, pitido y vibración por km ·
bloqueo automático de pantalla · calentamiento y vuelta a la calma · aviso de señal perdida · recuperación tras
cierre (reanudar, cierre automático tras 3 h, rescate con memoria llena) · informe: resumen, debrief contra tus
carreras, récords nuevos, etiquetas de terreno y clima, mapa coloreado por ritmo, ritmo por km, parciales, kcal
por minuto, calidad de GPS y batería · registro manual (cinta / sin GPS).

### Peso
Plan de déficit · metas intermedias · metabolismo (TMB, mantenimiento, límite) · medidas · cintura/altura ·
pesajes con alerta diaria · fotos de control, línea de tiempo y antes/después.

### Historial
Carreras (filtros, carreras sospechosas, récords personales) · calendario mensual con salto a fecha · análisis:
volumen semanal, km del año, balance calórico, evolución de ritmo, ritmo vs peso, ritmo por terreno y clima,
historial de excusas · detalle de carrera con tarjeta para compartir.

### Ajustes
Perfil de misión · pesaje diario · reglas de disciplina (escudo de fin de semana, ajuste automático, sin piedad) ·
modo enfoque · instalación · apariencia (temas, acento, escala, letra, visión solar/nocturna, rojo total) · tablero
principal y módulos del HUD · accesos rápidos · banner · frases del comandante y lema · respuesta sensorial,
vibración y voz · respaldo (exportar, importar con combinar o reemplazar, copias automáticas diarias, copia de
emergencia) · auditoría de datos · almacenamiento (uso, compactar rutas, recomprimir fotos) · modo simulación ·
registro de cambios · diagnóstico de sistema.

### Transversal
PWA instalable sin conexión y APK de Android · accesos directos del ícono · bandeja de avisos · tarjetas para
compartir · formato argentino de números · objetivos táctiles de 44 px · HUD negro puro.

## Fuera de la 1.0 (anotado para después)

- Sincronización entre dispositivos o cuenta en la nube (hoy: respaldo .json manual y copias locales).
- Pulsómetro o reloj por Bluetooth.
- Versión nativa de iPhone (hoy: PWA desde Safari).
- Idiomas además del español rioplatense.
