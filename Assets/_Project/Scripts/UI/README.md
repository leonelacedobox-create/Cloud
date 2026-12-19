# Módulo INTERFAZ

**Estado:** Puesto de Mando base operativo desde 0.0.6.

## Responsabilidad
Capa de vista del Puesto de Mando: barra superior de existencias, reloj y cadencia,
columna de pestañas, páginas de sección y consola de radio inferior.

## Piezas (`Runtime/`, ensamblado `Retaguardia.UI`)
| Archivo | Función |
|---|---|
| `CommandCenterHost` | MonoBehaviour autoinstanciado: crea `PanelSettings` + `UIDocument`, arma el árbol, refresca (rápido por cuadro, lento a ≈10 Hz), atajos de teclado. |
| `TopBarView` | Identificación, indicadores de recursos (valor, tope, ritmo, barra de llenado) y botones PAUSA/X1/X2/X4. |
| `TabStripView` | MANDO, INDUSTRIA, LOGÍSTICA, FRENTE, DOCTRINA, ARCHIVO; bloqueadas inertes con motivo. |
| `CommandPageView` | Situación, autorizaciones con avance y obras con orden AUTORIZAR OBRA. |
| `IndustryPageView` | Cabecera con resumen y modos LÍNEAS Y PUESTOS / PLANO DE FÁBRICA [P]. Puestos manuales por grupo: barra de ciclo interpolada, cola, órdenes ×1/×5/×10 y anulación. En modo plano solo se refresca el plano. |
| `FactoryFlowView` | PLANO DE FÁBRICA dentro de INDUSTRIA: resumen, filtro de cadena (TODAS y una por caja), leyenda, lienzo desplazable con un nodo por línea, puesto manual en uso, muelle y remesas (indicativo, título, estado, carga, borde por semáforo, LIMITANTE), FICHA DE INSPECCIÓN con estado, máquinas, reparto de la última hora, entradas/salidas y PARAR/PONER EN MARCHA, + MÁQUINA y MANTENIMIENTO; BALANCE DE MATERIALES con existencias, entrada/salida por hora, cobertura y causa. El árbol solo se rehace al cambiar la revisión estructural. |
| `FlowEdgeLayer` | Capa de flujos del plano: curvas de Bézier con punta de flecha dibujadas con `generateVisualContent` (malla de cuadriláteros), color por estado y atenuadas fuera de la cadena filtrada; solo se repinta si cambia la firma de flujos. |
| `LinesView` | LÍNEAS AUTOMÁTICAS dentro de INDUSTRIA: obras CONSTRUIR con coste y plazas, tarjeta por línea con barra de ciclo, entrada/salida por ciclo, capacidad por hora, utillaje (cambio con un botón por receta), tope −/+/SIN TOPE, PARAR/PONER EN MARCHA y + MÁQUINA con coste. Líneas de calor, banco de pruebas y seguridad (riesgo, polvorín y accidentes; en rojo durante la parada de seguridad). Línea de red (carga, instalado, prioridad; en rojo sin energía) y PRIORIDAD BAJA/NORMAL/ALTA. Etiqueta de planta en la cabecera (PLANTA NV n, REFORMA DISPONIBLE en ámbar, EN REFORMA). Línea de desgaste (cadencia, riesgo de avería por ciclo, política, faltas de repuestos; ámbar desde el 70 % o sin repuestos) con barra, botón MANTENIMIENTO con repuestos necesarios y AUTO que rota la política 50/70/90 %/solo por orden; en rojo averiada y atenuada en mantenimiento. COLA DE FABRICACIÓN: cabecera (órdenes, vigente, cambios, lotes, utillaje permanente), fila por orden con avance o cobertura, estado (EN CURSO en verde, alertas en ámbar) y SUBIR/BAJAR/−/+/QUITAR; fila de alta con utillaje, modalidad (LOTE/EXISTENCIAS/CONTINUA) y cantidad en borrador, AÑADIR A COLA y ANULAR COLA. Con cola, el utillaje y el tope de la tarjeta son los permanentes. |
| `PlantsView` | PLANTAS DE PRODUCCIÓN · NIVELES Y REFORMAS dentro de INDUSTRIA (tras las líneas): resumen (nivel medio, reformas disponibles, en curso y concluidas) y tarjeta por planta con nivel, barra de nivel, horas-máquina, pista 1–100 con marcas de hito (alcanzado, en obra, concluido), efectos vigentes y bloque de reforma (efectos, coste y minutos de parada, estado, barra de obra) con ORDENAR REFORMA; ámbar con reforma disponible. |
| `RecyclingView` | PROGRAMA DE RECUPERACIÓN DE VAINAS dentro de INDUSTRIA (tras las líneas, visible con la autorización): próxima remesa o RECEPCIÓN SUSPENDIDA, ocupación del patio de acopio con la parte de vainas servidas superpuesta, fila por vaina servida (existencias/capacidad, próxima y última remesa con pérdidas; ámbar con pérdidas o patio cargado), rendimiento y latón recuperado, y SUSPENDER REMESAS / ACEPTAR REMESAS. |
| `FuelView` | COMBUSTIBLE Y RACIONAMIENTO dentro de INDUSTRIA (tras la red, visible con autorización o refinería): gasóleo, crudo y parque con barra y marca roja de reserva, balance de la última hora (ámbar si drena), autonomía, régimen (ámbar racionado), reserva de flota, órdenes AUTO/LIBRE/RACIONADO/MÍNIMO y RESERVA ±20 L, refinería de diésel, perímetro de trasvase (ámbar bajo el 50 %) y fila por servicio del parque móvil (vehículo, km y litros, próxima salida, salidas y canceladas; rojo en riesgo). |
| `WorkshopView` | TALLER Y SERVICIO TÉCNICO dentro de INDUSTRIA (tras el combustible, visible con autorización o taller): existencias de repuestos, rodamientos y filtros, producción del taller de fabricación, demanda de revisiones por día (ámbar si el taller no la cubre), resumen, PROGRAMACIÓN AUTOMÁTICA y ficha por grupo y vehículo (barra de uso hasta la avería con marca de vencimiento, uso, estado, material y orden REVISAR/REPARAR; ámbar próxima o en taller, rojo vencida o averiada). |
| `DiagnosticsView` | DIAGNÓSTICO DE PRODUCCIÓN al principio de INDUSTRIA (0.0.24): resumen de la última hora, cuello de botella principal con EJECUTAR, parte de radio vigente, RECURSOS QUE FRENAN LA PRODUCCIÓN (líneas frenadas, capacidad perdida, balance, causa raíz y recomendación con EJECUTAR) y LÍNEAS: CAPACIDAD DE LA ÚLTIMA HORA con barra apilada en cinco tramos (trabajo, material, hueco, energía, mantenimiento, parada, transitorio), freno, causa raíz y recomendación; ámbar aviso, rojo crítico, marca de cuello de botella. Las tarjetas de LÍNEAS AUTOMÁTICAS resaltan en la entrada el material que frena y muestran el diagnóstico; el plano de fábrica marca el nodo cuello de botella y añade la columna DIAGNÓSTICO 1H al balance de materiales; el tablero lleva la línea DIAGNÓSTICO. |
| `DirectorateView` | DIRECCIÓN DE PRODUCCIÓN tras el diagnóstico en INDUSTRIA (0.0.25): tres tarjetas de competencia (ÓRDENES DEL DIAGNÓSTICO, OBRAS Y ACOPIOS, EQUILIBRIO DE EXISTENCIAS) con DELEGAR / RETIRAR, botón de cobertura (1, 2, 4, 8 H), recuadro de acopio con barra de material, plazo, líneas paradas y ANULAR ACOPIO, recuadro del ENCARGO DEL MANDO con RETIRAR ENCARGO, próxima obra, TOPES DE EQUILIBRIO (tope, cobertura, existencias y flujo por línea) y DIARIO DE LA DIRECCIÓN. Las tarjetas de LÍNEAS AUTOMÁTICAS indican el tope que fija la dirección, su botón de obra pasa a ENCARGAR A LA DIRECCIÓN sin material (con las obras delegadas) y el tablero lleva la línea DIRECCIÓN. |
| `PowerView` | RED ELÉCTRICA DE RETAGUARDIA dentro de INDUSTRIA: demanda frente a capacidad con barra (roja en sobrecarga), disyuntor/deslastre, gasóleo con consumo, autonomía y próximo cupo; fila por fuente (carga, estado, ARRANCAR/PARAR GRUPO) y obras INSTALAR con coste y plazas. |
| `PlannerView` | Planificador de cadena dentro de INDUSTRIA: producto, cantidad ×1/×5/×10, lista de materiales sangrada por escalón, ORDENAR CADENA y órdenes abiertas con ANULAR ESPERA. |
| `LogisticsPageView` | Muelle de expedición en cabecera; depósitos de Base Central con ocupación compartida, barra de secciones reservadas, zona común (ámbar desde el 80 %, rojo completa) y estado; por artículo, existencias/techo real, ritmo, prioridad de llenado (ciclo NORMAL → ALTA → BAJA), límite de stock en pasos del 10 % y sección −/+ en pasos del 5 % con su ocupación. |
| `DockView` | MUELLE DE EXPEDICIÓN dentro de LOGÍSTICA (visible con la autorización): estado y equipos ocupados, posiciones con barra (ámbar desde el 80 %, rojo sin posiciones), carga lista y expedición por vehículo, fila por equipo con barra de ciclo o PALÉ RETENIDO, palés vacíos con objetivo −/+, fila por calibre con existencias en polvorín y en muelle, PALETIZAR/RETENER y reserva suelta −/+ en medios palés, resumen y SUSPENDER/REANUDAR PALETIZADO. |
| `ArchivePageView` | Estado del archivo de campaña, último arranque, parte de ausencia y GUARDAR AHORA. |
| `RadioConsoleView` | Partes coloreados por precedencia, filtros, seguimiento del último parte, aviso de alerta. |
| `HintLine` | Ayuda contextual en la cabecera de la consola (sustituye al `tooltip`, que no existe en ejecución). |
| `GridBackground` | Papel cuadriculado de plano de mando con elementos de 1 px. |
| `Ui` | Fábrica de elementos sin clases del tema por defecto. |

## Reglas de arquitectura
- Toda decisión de presentación (textos, umbrales, estados) vive en `Retaguardia.Presentation`
  (C# puro, probado). Las vistas solo copian valores a elementos.
- Solo se envían órdenes: `ISimCommand` por `GameManager.Enqueue`, cadencia por
  `ClockModel`, guardado por `GameManagerHost.SaveNow()`. Nunca se toca estado de simulación.
- Elementos creados una vez y reciclados; los textos solo se asignan si cambian.
- Estilo en `Resources/Retaguardia/UI/CommandCenter.uss`, cargado por el tema
  `CommandCenterTheme.tss` y aplicado también a la raíz. Sin UXML.
- Tono: militar, seco, monoespaciado (IBM Plex Mono, OFL 1.1); sin humor ni exclamaciones.

## Atajos
F1–F6 pestañas · ESPACIO pausa · 1/2/3 cadencia x1/x2/x4 · P plano de fábrica (en INDUSTRIA).
