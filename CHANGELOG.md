# CHANGELOG

| Versión | Cambios |
|---|---|
| 0.0.58 | Aviso de actualización: franja «Actualización lista · vX» con Aplicar (guarda todo, activa el SW nuevo y recarga una vez; bloqueado durante una carrera), chequeo cada 30 min y al volver a la app; indicador OFFLINE rojo en la barra superior; Diagnóstico muestra red, modo offline con versión y teselas de mapa guardadas |
| 0.0.57 | Service worker propio sin dependencias (plugin de Vite que lo empaqueta con precache del build completo + public/ y versión = hash del contenido): abre sin red (shell cacheado), assets caché-primero, teselas del mapa cacheadas al navegar (CORS, tope 1200 FIFO), limpieza de versiones viejas; verificado offline: recarga y pestaña Correr funcionan sin conexión |
| 0.0.56 | PWA: manifest instalable (standalone, vertical, negro absoluto, es-AR) e ícono negro táctico (mira roja + corchetes ámbar) en 192/512, maskable con zona segura y apple-touch-icon 180; generador de íconos en scripts/gen-icons.cjs; test que valida manifest y tamaños reales de los PNG |
| 0.0.55 | Centro de notificaciones (cierre Fase 3): campana en la barra superior con contador de no leídos (rojo si hay alertas), bitácora agrupada Hoy/Ayer/fecha con hora y tono, marcado como leído al cerrar, vaciado con confirmación; carreras, antojos y almacenamiento lleno también quedan registrados |
| 0.0.54 | Micro-animaciones: conteo de números clave (kcal disponibles, agua, % de peso, km de deuda, racha, reps eq.), barras que crecen y transicionan, entrada escalonada de tarjetas, presión táctil en botones y pop del check; sin transform residual (hojas intactas) y todo desactivado con «reducir movimiento» |
| 0.0.53 | Sonidos tácticos de UI opcionales (apagados por defecto, sintetizados con WebAudio: click por control, confirmación, logro, alerta, error) y vibración háptica configurable; cada aviso suena/vibra según su tono con anti-ráfaga; panel Respuesta sensorial con prueba de cada sonido |
| 0.0.52 | Avisos automáticos por cambio de estado (foto persistida, primera carga silenciosa): ascenso/degradación de rango, veredicto de ayer (cumplido o fallado con motivos y km de deuda), hitos de racha (3–365), desafío cumplido, deuda saldada y misión cumplida; bandeja de los últimos 40 eventos |
| 0.0.51 | Notificaciones visuales: pila de avisos tácticos (máx. 3, el más nuevo arriba, barra de tiempo, tocar para cerrar, reemplazo por clave, aria-live) para peso registrado con delta, carrera guardada/descartada, registro manual, agua cumplida, fuerza que cuenta como entrenamiento, antojo resistido/cedido y alerta persistente de almacenamiento lleno |
| 0.0.50 | CHECKPOINT: auditoría de rendimiento con 1 año de datos y CPU 4× (toque 45–74→22–48 ms, historial 190→83 ms): fechas en UTC, índices por fecha, búsqueda binaria, escritura a disco diferida y agrupada (flush al ocultar), memo de disciplina, historial paginado, fuente sólo latina; limpieza de código muerto; exportación de respaldo .json con alerta de antigüedad (docs/AUDIT-0.0.50.md) |
| 0.0.49 | Tarjetas compartibles PNG 1080×1350 (canvas): progreso (kg perdidos, actual/meta/faltan, % y mini curva real vs ideal, racha, km, rango) desde Operador, y carrera (distancia, ruta, tiempo, ritmo, kcal, récords) desde el historial; hoja nativa de compartir con archivo o descarga |
| 0.0.48 | Botón de emergencia ⚠ ANTOJO: protocolo de 5 min a pantalla completa (sobrevive a recargas) con frases agresivas rotativas, costo del antojo en km/min, kcal disponibles, racha, kg faltantes y foto del día 1; acciones agua/correr; cierre Resistí/Cedí con historial y racha de resistencias |
| 0.0.47 | Desafíos semanales automáticos (lunes→domingo): 3 por semana, siempre km (escala con el promedio de 4 semanas) + 2 rotativos (días de déficit, agua, flexiones, pesajes, carrera larga, días de fuerza, días limpios); progreso en vivo, días restantes y resultado de la semana pasada |
| 0.0.46 | Módulo de fuerza: flexiones, abdominales, sentadillas (contador gigante a pulgar, +5/+10) y plancha (cronómetro con objetivo 30–120 s y pitido); descanso de 60 s entre series; kcal por MET al presupuesto; ≥100 reps equivalentes cuenta como día entrenado en racha y checklist |
| 0.0.45 | Récords personales: mejor 1K, mejor 5K, distancia máxima, ritmo medio (≥3 km) y mejor semana de pérdida; tocar abre la carrera, badge de récord vigente en el detalle y banner ★ NUEVO RÉCORD con la mejora al terminar una carrera |
| 0.0.44 | Rangos tácticos (Recluta → Soldado → Cabo → Sargento → Ejecutor → Comando → Máquina → Leyenda) que exigen kg perdidos Y km corridos; insignia con chevrones/estrellas, barras al próximo rango con el eje que te frena; recuperar peso degrada |
| 0.0.43 | Calendario de disciplina tipo contribuciones (16 semanas, lunes→domingo): negro sin datos, verde cumplido (intenso con ≥5 km), rojo fallado (intenso con 2+ motivos), hoy en ámbar; efectividad y detalle del día al tocar (kcal, km, motivos y deuda) |
| 0.0.42 | Hidratación: +250/+500 ml y −250, barra por vasos en azul (tomado) y celeste (atraso según la hora, 07–21 h), alerta con ≥500 ml de atraso; meta 35 ml/kg |
| 0.0.41 | Registro rápido de comidas: atajos de 1 toque (fábrica, propios y recientes) con deshacer, carga manual con nombre y macros P/C/G (kcal calculadas si faltan, aviso si no coinciden), guardar como atajo, lista de hoy con borrado en 2 toques; barras de macros vs objetivo en el presupuesto |
| 0.0.40 | Desvío de misión en gramos: sobre/bajo la curva ideal con su costo en kcal y km de carrera, ritmo real de 7 días vs requerido (g/día) y faltante diario |
| 0.0.39 | Gráfico de peso: proyección ideal punteada vs peso real sólido, meta y HOY; ventanas Misión/30 días, crosshair con tooltip (tap, puntero y teclado), etiquetas directas sin colisión y vista Tabla con desvío por pesaje |
| 0.0.38 | Checklist diario militar: agua (objetivo 35 ml/kg), pasos/carrera (auto por GPS o 10k pasos manual), déficit cumplido (auto) y sueño ≥7 h; marcador X/4 y Día Limpio |
| 0.0.37 | Penalización: cada día fallado genera KM de deuda (exceso kcal→km, sin entrenar 3 km, sin registro 5 km), se paga corriendo después, vence el domingo y crece 20% por semana impaga |
| 0.0.36 | Sistema de racha: libro diario que cierra cada día (déficit + entrenamiento), racha actual y récord, vuelve a 0 en rojo con el motivo del fallo; estado de hoy en vivo |
| 0.0.35 | Validación GPS y batería: carrera en curso persistida (cada 15 s, por km, al ocultar la app) y recuperada en pausa tras un cierre; alerta de señal perdida; aviso pre-salida sin señal fijada; GPS de calentamiento se duerme a los 3 min; redibujo del mapa limitado; calidad GPS en el informe |
| 0.0.34 | Registro manual de carrera (cinta o exterior sin GPS): distancia, tiempo flexible, fecha; valida ritmos plausibles, calcula kcal y parciales, impacta presupuesto e historial |
| 0.0.33 | Integración: al terminar de correr, las kcal se suman automáticamente al presupuesto calórico del día y el HUD muestra km/sesiones/kcal de hoy |
| 0.0.32 | Visor de carreras pasadas: mapa negro con el recorrido (verde/rojo según liebre), informe, parciales, parámetros, mejor 1K/5K, eliminar; el botón atrás del celular cierra la vista |
| 0.0.31 | Cada carrera se guarda sola al finalizar con su ruta GPS (Douglas-Peucker 3 m + polyline delta lat/lon/tiempo, ~80% menos espacio), parciales, mejor 1K/5K; lista en Historial y opción de eliminar |
| 0.0.30 | Modo Supervivencia: Wake Lock API mantiene la pantalla encendida durante la carrera, se re-adquiere al volver a la app, indicador ON/OFF/no soportado |
| 0.0.29 | Entrenamiento de intervalos/sprints: presets (1′/1′, 30″/30″, 2′/1′, Tabata), trabajo/descanso/rondas ajustables, timer gigante rojo/verde, cuenta regresiva de 3 pitidos y aviso de voz/vibración en cada fase |
| 0.0.28 | Parciales km a km al terminar: ritmo por km, barra relativa, mejor en verde/peor en rojo, diferencia vs promedio, tramo parcial final y racha de km acelerando |
| 0.0.27 | Liebre virtual: ritmo objetivo M:SS, diferencia en segundos en vivo (−15 S adelante en verde / +20 S atrás en rojo) y ruta del mapa pintada verde/roja según ritmo |
| 0.0.26 | Barra de progreso de la meta en vivo dentro de la carrera: lo que falta en km/tiempo/kcal y aviso único de voz, pitido y vibración al liquidarla |
| 0.0.25 | Meta por sesión antes de salir: libre, por km, por tiempo o por calorías, con valores rápidos y valor propio; se recuerda la última meta |
| 0.0.24 | Alertas por km: voz sintética en español (kilómetro + ritmo + aviso si aflojás), pitido táctico WebAudio y vibración, configurables; parciales interpolados por km |
| 0.0.23 | Auto-pausa opcional: detecta frenado >5 s (<3.2 km/h) y reanuda tras 2 s en movimiento, con corte retroactivo del tiempo; pausa manual prevalece; opciones de sesión pre-carrera |
| 0.0.22 | Mapa oscuro en vivo (Leaflet + CartoDB Dark Matter, carga diferida) con ruta en verde neón por tramos, seguimiento y botón Centrar; vista de carrera sin scroll y mapa apagable para ahorrar batería |
| 0.0.21 | Resumen post-carrera: distancia, tiempo activo, ritmo promedio, velocidad máxima sostenida (ventana 10 s), kcal borradas, pausas y veredicto del sistema |
| 0.0.20 | Calorías en tiempo real según peso actual y distancia (kg×km×1.036), tramos de caminata ponderados a 0.6 |
| 0.0.19 | Controles seguros: mantener presionado 1 s para pausar y 2 s para finalizar, con barra de carga, vibración y cancelación al soltar |
| 0.0.18 | Filtro GPS: descarta precisión >30 m, saltos de antena (>11 m/s), lecturas viejas y ruido estático adaptativo; re-anclaje tras saltos consecutivos; contador de descartes en vivo |
| 0.0.17 | HUD de carrera en vivo: distancia gigante, cronómetro, ritmo actual (ventana 30 s) y promedio; motor de carrera puro con pausas por tramos; carrera global que sobrevive al cambio de pestaña |
| 0.0.16 | Pantalla Correr: integración watchPosition con permisos, estados (buscando/débil/fijada/denegado/HTTPS), barras de señal, precisión y edad de lectura |
| 0.0.15 | Refactor: utilidades tipográficas hud-label/hud-caption, HUD limpio ordenado por urgencia (plan y metabolismo pasan a Peso), scroll vuelve arriba al cambiar de pestaña, imports ordenados |
| 0.0.14 | Barra de Presupuesto Calórico de Hoy (límite + entreno − comido), excedente en rojo con km para pagarlo, registro rápido de kcal; log diario persistente |
| 0.0.13 | Metabolismo: IMC con categoría, TMB Mifflin-St Jeor, mantenimiento, límite diario estricto con piso y km diarios obligatorios si el piso no alcanza; biometría en onboarding y editable |
| 0.0.12 | Foto de control: comparativa lado a lado Día 1 vs Actualidad, compresión JPEG 720px, fecha y peso de cada foto, diferencia en kg |
| 0.0.11 | Avatar táctico: foto propia (cámara/galería, recorte 1:1, compresión JPEG 256px, escala de grises) o placeholder con retícula; clave de storage propia para imágenes |
| 0.0.10 | Indicador de tendencia: flecha verde si bajaste, roja + alerta si subiste; variación último pesaje y 7 días |
| 0.0.9 | Registro rápido de peso diario: botón + flotante, hoja inferior con ±0.1/±0.5, un pesaje por día, lista con variaciones y borrado en dos toques |
| 0.0.8 | Mensajes dinámicos agresivos según estado (atrasado/adelantado/en línea/vencida/cumplida/irreal) con kg exactos y km equivalentes; curva ideal lineal |
| 0.0.7 | HUD: barra de progreso brutalista inicial → actual → objetivo con % exacto, retroceso en rojo y meta en verde |
| 0.0.6 | HUD: tarjeta Estado de Misión con cuenta regresiva días/horas/minutos, día N de la misión y estado EN CURSO/VENCIDA/CUMPLIDA |
| 0.0.5 | Algoritmo de déficit agresivo: kg/semana, % corporal, kcal/día, clasificación (moderado/agresivo/extremo/irreal) con alerta roja y fecha mínima realista |
| 0.0.4 | Onboarding agresivo en 4 pasos: peso actual, objetivo y fecha límite exacta con validación; utilidades de fechas locales |
| 0.0.3 | Sistema de almacenamiento: stores persistentes versionados (guardar/cargar/resetear/migrar), perfil, pestaña activa persistida, borrado total con doble confirmación |
| 0.0.2 | Barra de navegación inferior fija (HUD, Correr, Peso, Historial, Ajustes) con iconos SVG minimalistas |
| 0.0.1 | Shell móvil: viewport bloqueado, safe-areas, fondo negro, tipografía mono, versión en pantalla, registro de arranque |
