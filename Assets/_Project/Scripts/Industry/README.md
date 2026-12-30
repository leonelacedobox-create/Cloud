# Módulo INDUSTRIA

**Estado:** puestos manuales operativos desde 0.0.7; cadena de transformación y planificador desde 0.0.9; líneas de prensa y empaquetado automáticas desde 0.0.11; fundición de metales y refinería química (hornos con precalentamiento) desde 0.0.12; calibre pesado 0.0.13; explosivos 0.0.14; red eléctrica 0.0.15; desgaste y mantenimiento 0.0.16; colas de fabricación 0.0.17; reciclaje de vainas servidas desde 0.0.18; telemetría por línea para el plano de fábrica 0.0.20; plantas con niveles por horas-máquina y reformas por hitos 0.0.21; combustible, refinería de diésel y racionamiento 0.0.22; taller de fabricación y servicio técnico de grupos y vehículos 0.0.23; diagnóstico automático de cuellos de botella 0.0.24; dirección de producción con competencias delegadas 0.0.25 (cierre de la fase 2).

## Responsabilidad
Transformar materiales en munición y suministros según las recetas del catálogo
(`Resources/Retaguardia/Catalog/recipes.json`).

## Puestos manuales (`Manual/`)
- Un puesto por receta con `"station": "Manual"` (14): recolección de chatarra y requisa de
  reactivos; fundición manual de latón y nitración de pólvora; subcomponentes (cajas vacías,
  vainas, puntas y fulminantes de calibre ligero y de fusil); prensas 9 mm / 5.56 mm que
  ensamblan cartuchos desde subcomponentes; empaquetado 9 mm / 5.56 mm.
- El jugador encola ciclos (`ManualOrderCommand`); la cola admite 10 ciclos por puesto
  (`manual.queue` la amplía). `ManualCancelCommand` anula lo pendiente.
- Al **empezar** un ciclo se retiran las entradas de Base Central; al **completarlo** se
  entregan las salidas × rendimiento (`yieldStat`). La cadencia (`speedStat`) acorta el ciclo.
- Sin material el puesto queda DETENIDO con el detalle de lo que falta y reanuda solo (un
  parte al cambiar lo que falta, no la cantidad; el texto se compone solo en ese momento:
  un puesto detenido no genera basura por ciclo); sin hueco para su salida principal queda
  DETENIDO con la causa (almacén, límite de stock, prioridad del depósito) y no consume.
- Partes de radio por lote (orden, detención, lote completado), no por ciclo.
- Eventos: `ProductionCompleted` (manual = true) y `ResourceWasted`. Contadores:
  `prod.cycles.manual`, `prod.rounds`, `prod.boxes`, `prod.scrap.collected`, `prod.wasted`.
- Estado guardado en `ind.manual` y en la huella de determinismo.

## Cadena de transformación y planificación (`Planning/`, 0.0.9)
- `RecipeGraph`: productores y consumidores por artículo y escalón de la cadena (chatarra 0 →
  latón 1 → vainas 2 → cartuchos 3 → caja 4). Detecta ciclos (reciclado) y los trata como
  materia prima.
- `ProductionPlanner`: lista de materiales en ciclos completos. Recorre de mayor a menor
  escalón para acumular toda la demanda antes de decidir; descuenta existencias, sobrantes de
  ciclos y subproductos; da plazo máximo por camino crítico y lo que falta sin medios.
- `ProductionPlanning` (servicio): planes sobre la situación real proyectada (existencias +
  ciclos en cola + ciclos que esperan turno − entradas aún no retiradas). Solo lectura.
- `PlanOrderCommand`: abre una orden en el `ChainOrderBook` (máx. 8, guardado en `ind.chains`)
  y despacha lo que cabe; `ChainDispatchSystem` (antes que los puestos) pasa a cola el resto
  en cuanto hay hueco, de la materia prima al producto. `ChainCancelCommand` retira lo que
  espera turno. Cadena inviable (sin receta autorizada para algo): no se ordena nada.

## Líneas automáticas (`Lines/`, 0.0.11)
- Tipos de línea en `lines.json` (`LineDefinition`): puesto de recetas que admite
  (`Press`, `Packing`), coste de obra (incluye la primera máquina), coste de máquina con
  crecimiento, máximo de máquinas y de líneas, tiempo de cambio de utillaje, receta por
  defecto y autorización. La carga exige que cada puesto no manual tenga un tipo de línea y
  que la receta por defecto sea de su puesto y sin autorización propia.
- Recetas automáticas (`recipes.json`, orden ≥ 100 para que el planificador siga usando los
  puestos manuales): prensa 9 mm (latón + chatarra + fulminantes + pólvora → 200 cartuchos
  en 6 min), prensa 5.56 (requiere `unl.press.rifle`), cebadora (200 fulminantes en 6 min) y
  empaquetado 9 mm / 5.56. Autorizaciones `unl.lines.press` (3 cajas) y `unl.lines.pack` (6).
- `ProductionLine`: indicativo (PRN-1, EMP-1), utillaje, N máquinas, marcha/parada, tope de
  existencias de la salida principal. Cada ciclo carga **tantas máquinas como permitan el
  material, el hueco en almacén y el tope** (MARCHA PARCIAL si son menos de N) y entrega N
  veces la receta al completarse.
- Estados: EN MARCHA, MARCHA PARCIAL, SIN MATERIAL, SIN ESPACIO, EN ESPERA (tope),
  CAMBIO DE UTILLAJE, PARADA POR ORDEN, SIN AUTORIZACIÓN. Una detención real (no el tope ni
  la parada ordenada) se informa por radio **una vez** si dura 20 min de campaña seguidos, y
  la reanudación se informa solo tras un parte; una línea alimentada justo no genera ruido.
  Los textos se guardan en caché por estado: alternar marcha y tope no asigna memoria.
- Órdenes: `BuildLineCommand` (tipo y utillaje opcional), `ExpandLineCommand`,
  `RetoolLineCommand` (devuelve a almacén el ciclo cargado, para la línea el tiempo de montaje
  y anula el tope), `ToggleLineCommand` (el ciclo cargado queda en pausa) y
  `SetLineTargetCommand`.
- **Fundición de metales y refinería química (0.0.12)**: tipos `line.foundry` (desguace
  mecanizado sin entradas → 12 kg de chatarra + 0,4 kg de latón; horno de latón 15 kg de
  chatarra + 0,5 L de fundente → 6 kg, 40 % frente al 25 % manual; estampado de cajas) y
  `line.refinery` (destilación de reactivos → 4 L; nitración continua 3 L → 1,4 kg de
  pólvora). Autorizaciones por cartuchos fabricados (10 000 y 20 000).
- **Calor** (`warmupSeconds`/`cooldownSeconds` en `lines.json`): hornos y reactores salen
  de obra en frío y trabajan al 25 % de cadencia; se calientan linealmente mientras hay un
  ciclo cargado en marcha (40 min la fundición, 30 la refinería) y se enfrían en cualquier
  otra situación (parada, falta, tope, utillaje). La cadencia efectiva es
  `cadencia × (0,25 + 0,75 × calor)`; un tope que hace alternar marcha y espera cuesta
  cadencia. El calor se guarda y entra en la huella.
- **Calibre pesado (0.0.13)**: tipo `line.heavy` (puesto `HeavyPress`, 2 líneas, 6
  máquinas, utillaje 40 min). Prensa pesada 7.62 (100 cartuchos cada 8 min) y 12.7 (20
  cartuchos cada 10 min, autorización `unl.press.127` a los 70 000 cartuchos); la línea se
  autoriza a los 35 000. La fundición estampa ESLABONES DE CINTA (`cmp.link`, 200 por kg de
  chatarra) y la empaquetadora encinta 7.62 (400 cartuchos + 400 eslabones por caja) y 12.7
  (100 + 100).
- **Banco de pruebas** (`rejectRate` en `lines.json`, 0–0,5): cada lote de la salida
  principal pierde la tasa vigente (`rejectRate × factor(ind.heavy.reject)`) en **unidades
  enteras**; el resto fraccionario se arrastra al lote siguiente (`RejectCarry`, guardado).
  El metal rechazado vuelve como chatarra (masa × 0,8). La obra BANCO DE PRUEBAS BALÍSTICAS
  baja el rechazo un 15 % por nivel. Contador `prod.rejected`.
- **Merma por línea** (`ProductionLine.Spilled`): salida principal perdida al entregar con
  el almacén lleno. Para toda línea se cumple `entregado + rechazado + merma = lote`
  (máquinas × salida × rendimiento); la tarjeta muestra la merma junto a lo entregado.
- **Planta de explosivos (0.0.14)**: tipo `line.explosives` (puesto `Explosives`, 4 líneas,
  4 máquinas, utillaje 30 min; autorizada a los 50 000 cartuchos). Fusión de TNT (2,4 L de
  químicos + 0,4 kg de pólvora → 2 kg), carga de ojivas AT, tubos propulsores, ensamblaje de
  cohetes AT (ojiva + motor) y carga de granadas de 81 mm (cuerpo + 0,9 kg de TNT + 0,8 kg de
  pólvora + cebo; autorización `unl.ordnance.mortar` tras 30 cohetes o granadas, contador
  `prod.ordnance`). La fundición cuela cuerpos de granada; la empaquetadora embala 3 cohetes o
  4 granadas por caja. Empaquetadoras hasta 3 líneas y fundiciones hasta 4.
- **Riesgo de accidente** (`incidentRate`, `safetyHoldSeconds` en `lines.json`): al completar
  cada ciclo, probabilidad `1 − (1 − riesgo)^máquinas` con riesgo = tasa ×
  `factor(ind.explosives.risk)` × factor de polvorín (×1 hasta el 60 % de llenado, ×2,5
  lleno). La tirada sale del flujo determinista `ind.lines.incidents` (guardado con la
  partida). Un accidente destruye el lote (`ProductionLine.Lost`), una máquina si hay más de
  una, informa en FLASH y abre una PARADA DE SEGURIDAD de 45 min sin cargas (estado
  `SafetyHold`, guardado). Contadores `ind.incidents` y `ind.machines.lost`. Para toda línea:
  `entregado + rechazado + merma + perdido = lote`. Obras PROTOCOLO DE SEGURIDAD DE PLANTA
  (−20 % de riesgo por nivel) y MEZCLADORAS DE FUSIÓN (+10 % de cadencia).
- **Red eléctrica de retaguardia (0.0.15, `Power/`)**: cada tipo de línea declara `powerKw`
  por máquina (`lines.json`: prensa 6, empaquetado 3, fundición 15, refinería 10, pesada 10,
  explosivos 8); una línea carga la red solo con ciclo en curso (`ProductionLine.LoadKw`).
  Fuentes en `power.json` (`GeneratorDefinition`): ACOMETIDA DE RED CIVIL fija de 80 kW,
  restringida a 45 kW al concederse `unl.power.grid` (30 000 cartuchos: subestación
  saturada), GRUPO ELECTRÓGENO 60 KW (0,3 L/kWh, 4 plazas) y PESADO 150 KW (0,26 L/kWh,
  2 plazas, `unl.power.heavy` a los 60 000). `PowerSystem` (Production, orden 5: antes que las
  líneas) suma capacidad (acometida + grupos en servicio con gasóleo) y demanda, y decide qué
  líneas quedan alimentadas: una sobrecarga sostenida 3 min abre el DISYUNTOR GENERAL (FLASH,
  contador `ind.power.trips`) y deja 10 min de APAGÓN a las líneas sin prioridad ALTA; la
  barra ALTA sigue en servicio si cabe en la capacidad. Con el CUADRO DE DESLASTRE AUTOMÁTICO
  (`ind.power.shedding`) la sobrecarga desconecta líneas BAJA y después NORMAL (de la última
  construida a la primera) sin abrir el disyuntor. Una línea sin energía conserva su ciclo
  congelado (estado `NoPower`, motivo `PowerCut`). La acometida cubre la carga primero y el
  resto se reparte entre grupos según su capacidad; el gasóleo quemado (`ind.power.fuel.burned`,
  INYECTORES REVISADOS −8 % por nivel) sale de `res.fuel`. Sin gasóleo los grupos paran
  (FLASH). Cupo del Alto Mando: 60 L cada 8 h; puesto manual TRASVASE DE COMBUSTIBLE (5 L en
  15 min). Órdenes `BuildGeneratorCommand`, `ToggleGeneratorCommand`,
  `SetLinePriorityCommand` (ALTA/NORMAL/BAJA, guardada por línea). Estado `ind.power`
  (grupos, energía y gasóleo por fuente, disyuntor, sobrecarga, cupo, deslastre, restricción
  civil) en la huella; capacidad, demanda y alimentación son derivadas.
- **Desgaste y mantenimiento (0.0.16)**: cada tipo de línea declara `wearPerCycle`,
  `breakdownRate`, `maintenanceParts` y `maintenanceSeconds` (`lines.json`; sin desgaste no
  hay averías y una línea con desgaste necesita repuestos y tiempo de servicio). Cada ciclo
  completado suma desgaste (`ind.wear`, PROGRAMA DE ENGRASE −10 % por nivel) hasta el 100 %.
  Por encima del 50 % la cadencia cae hasta −30 % (`LineDefinition.WearSpeed`); por encima
  del 40 % hay riesgo de AVERÍA al término de cada ciclo, por máquina, con curva cuadrática
  (`BreakdownCurve`, `ind.breakdown`, flujo `ind.lines.breakdowns`). La avería entrega el lote
  y para la línea (estado `Broken`, parte PRIORITARIO): la reparación cuesta el doble de
  repuestos y el triple de tiempo y deja el desgaste en el 35 %. El MANTENIMIENTO PREVENTIVO
  (estado `Maintenance`) deja la maquinaria a punto (desgaste 0) y se inicia al término del
  ciclo, por política automática (umbral 50/70/90 %, 70 % por defecto; 0 = solo por orden)
  o por orden del mando (`MaintainLineCommand`, `SetMaintenancePolicyCommand`). Repuestos y
  tiempo crecen con las máquinas (+25 % de tiempo por máquina adicional); TALLER DE
  MANTENIMIENTO −15 % de tiempo por nivel. Sin repuestos el mantenimiento se aplaza (la línea
  sigue) y la reparación espera (parte una vez). Puesto manual FABRICACIÓN DE REPUESTOS
  (5 de chatarra + 0,8 de latón → 1 repuesto en 20 min). Durante el servicio no hay ciclo ni
  carga eléctrica. Contadores `ind.breakdowns`, `ind.maintenances`, `ind.parts.used`;
  desgaste, política, orden, avería y servicio en curso son estado guardado y en la huella.
- **Colas de fabricación (0.0.17, `Lines/ProductionQueue.cs`, `Lines/QueueCommands.cs`)**:
  cada línea admite hasta 6 órdenes por prioridad (`QueueEntry`): LOTE (N unidades
  entregadas; se retira al cumplirse con parte), EXISTENCIAS (mantener N en Base Central) y
  CONTINUA (mientras haya material y espacio). `LineQueue.Dispatch` actúa solo entre ciclos
  (después del servicio de mantenimiento y antes de cargar): evalúa cada orden (lista, en
  reserva, cubierta, cumplida, sin material, sin espacio, sin autorización) y hace vigente la
  primera lista. La vigente basta con material para una máquina; una orden no vigente exige
  material para amortizar el cambio (`ReadyCycles`: el mayor de 3 ciclos y 2 × montaje/ciclo,
  sin pasar de lo que falta al lote; desde 0.0.18 un material que la receta montada también
  consume solo exige una carga, porque se lo disputan y nunca acumularía la reserva) y, si es de existencias, que estas hayan caído bajo el
  rearme del 80 %. Una orden anterior lista toma la línea (PRIORIDAD); la vigente sin material,
  sin espacio o sin autorización cede tras 10 min de espera (antes del parte de detención de
  20 min); la de existencias cubierta cede a la siguiente atendible. Con todo cubierto la línea
  espera (COLA DE FABRICACIÓN CUBIERTA) sin ciclos ni partes. El cambio de utillaje lo hace la
  cola (`LineOperations.Mount`, común con la orden del mando) y se informa con su motivo. La
  orden vigente fija el tope (nivel de existencias) y limita las máquinas cargadas al resto
  del lote, que cuadra exacto. La primera orden fija el UTILLAJE PERMANENTE (el montado); al
  agotarse la cola la línea vuelve a él con su tope. Con cola, `RetoolLineCommand` cambia el
  utillaje permanente y `SetLineTargetCommand` el tope permanente. Órdenes
  `QueueOrderCommand` (posición opcional; una sola orden permanente por utillaje),
  `RemoveQueueOrderCommand`, `MoveQueueOrderCommand`, `SetQueueAmountCommand`,
  `ClearQueueCommand`. Contadores `ind.queue.switches` e `ind.queue.lots`. Órdenes, entregado
  de lotes, orden vigente, utillaje permanente y contadores por línea son estado guardado y en
  la huella; la situación de cada orden es derivada.
- **Reciclaje de vainas servidas (0.0.18, `Recycling/`)**: con la autorización PROGRAMA DE
  RECUPERACIÓN DE VAINAS (40 000 cartuchos producidos) el frente devuelve cada 8 h una REMESA
  de vainas servidas (`CasingReturnSystem`, fase Production, orden 3): por calibre con
  `spentItem` y `remesa` en `calibers.json` (9 mm → VSL 6000; 5.56 y 7.62 → VSF 2000 + 1000;
  12.7 → VSP 150; AT y mortero no devuelven), sumadas por artículo recuperado. La recogida
  crece un 2,5 % por remesa (tope ×1,50) y ENLACE CON EL FRENTE (`ind.recycling.return`) la
  amplía un 25 % por nivel. Las vainas entran por `ProductionDelivery` en el depósito a granel
  (categoría `Salvage`, ninguna receta las produce: lo comprueba el cargador); lo que no cabe se
  pierde con parte PRIORITARIO. `SetCasingReturnCommand` suspende o reanuda la recepción: la
  remesa suspendida queda RETENIDA EN EL FRENTE (no llega ni se pierde) y el plazo se reinicia.
  La LÍNEA DE RECICLAJE DE VAINAS (`line.recycling`, estación `Recycling`, 5 kW, desgaste
  0,004) recalibra vaina ligera, de fusil o pesada (descarta un 10 % rajado; CLASIFICACIÓN
  ÓPTICA DE VAINAS `ind.recycling.yield` +5 % por nivel) y el puesto manual RECALIBRADO DE
  VAINA LIGERA hace lo mismo a mano. La fundición admite la vaina ligera como chatarra de
  latón (400 → 1,8 kg). Las prensas tienen utillaje con VAINA RECUPERADA (9MM VR, 5.56 VR,
  7.62 VR, 12.7 VR): el cartucho sale de vaina recalibrada, fulminante, pólvora y punta, sin
  latón nuevo. El banco de pruebas del calibre pesado, con el programa autorizado y aceptando
  remesas, devuelve las vainas de los cartuchos rechazados al patio y solo funde la diferencia
  de masa. `RecyclingLedger` cuenta vainas recalibradas y latón recuperado. Contadores
  `ind.recycling.remesas`, `.withheld`, `.received`, `.lost`, `.reconditioned`, `.brass`.
  Recepción, plazo, remesas recibidas y retenidas y última remesa por artículo son estado
  guardado (`ind.recycling`) y en la huella.
- El cargador exige que el producto principal declarado de una receta siga siendo
  `Outputs[0]` tras ordenar por índice de artículo: un subproducto de índice menor lo
  desplazaría (y con él topes, colas y etiquetas).
- Obras de producción: UTILLAJE DE PRENSA TEMPLADO (`ind.press.speed` +10 %), REVESTIMIENTO
  REFRACTARIO (`ind.foundry.speed` +10 %), CATALIZADORES DE REFINERÍA (`ind.refinery.yield` +8 %).
- `LineSystem` (fase Production, orden 10: después de los puestos manuales). Estado en
  `ind.lines` y en la huella. Contadores `prod.cycles.auto`, `ind.lines.built`,
  `ind.machines`, `ind.retools`, `ind.line.stalls`.
- `ProductionDelivery` es la entrega común de puestos y líneas (existencias, eventos, merma y
  contadores de cartuchos/cajas/chatarra). `BottleneckAnalysis` incluye las líneas detenidas.

## Plantas de producción (`Plants/`, 0.0.21)
- Una planta por tipo de línea (`plants.json`): PRENSADO, EMPAQUETADO, FUNDICIÓN, QUÍMICA,
  CALIBRE PESADO, EXPLOSIVOS, RECICLAJE. Todas las líneas del tipo suman a su planta.
- **Nivel 1–100 por horas-máquina**: cada ciclo completado suma máquinas cargadas × minutos de
  receta. Tramo de nivel = `baseHours` × `growth`^(n−2) (2 h y ×1,055 en el catálogo:
  nivel 10 ≈ 22,5 h, 25 ≈ 95 h, 50 ≈ 466 h, 100 ≈ 7.250 h). `PlantDefinition.LevelFor` busca
  por bisección en la tabla de umbrales precalculada; `Accrue` no asigna memoria salvo al subir.
- **Hitos 10/25/50/100**: al cruzarlos, parte PRIORITARIO de `JEFE DE PLANTA` una sola vez
  (REFORMA DISPONIBLE, minutos de obra, contador `ind.plant.milestones`). La reforma la ordena
  el mando (`PlantReformCommand`): exige autorización del tipo de línea, ninguna obra en curso,
  nivel alcanzado y recursos (chatarra, latón, repuestos y, en química, explosivos y reciclaje,
  reactivos); se paga entera o se deniega sin pago parcial. Las reformas van en orden de hito.
- **Obra**: las líneas del tipo quedan en estado REFORMA (`LineStatus.Refit`) durante 30/60/
  120/240 min: ciclo cargado congelado, sin carga eléctrica, hornos enfriándose. El taller
  (mantenimiento, reparación, investigación de accidente) sigue trabajando. Al concluir, parte
  PRIORITARIO, contador `ind.plant.reforms` y la línea vuelve a su estado de marcha.
- **Efectos acumulados** como fuente de modificadores `plant:<línea>` sobre estadísticas del
  prefijo de la línea (`lines.json` → `stats`): `.speed` (cadencia), `.yield`, `.power`
  (`ProductionLine.PowerFactor`, kW por máquina), `.wear` (desgaste por ciclo), `.machines`
  (plazas extra, `MaxMachines` = catálogo + extra, como mucho 4), `.reject`, `.risk`.
- **Utillaje por reforma**: recetas con `RequiredPlant`/`RequiredPlantLevel` (9MM BM, 5.56 BM,
  7.62 BM de baja merma, LATÓN FS con fundente, POL. DB de doble base, TNT FC por fundido
  continuo). `LineOrders.IsAvailable` combina autorización y reforma; las denegaciones dicen
  PENDIENTE DE REFORMA <NOMBRE> (<PLANTA> NIVEL n).
- `PlantSystem` (fase Production, orden 8: después de la red, antes que las líneas) avanza
  las obras. Estado `ind.plants` (horas, nivel reformado, obra y minutos restantes, último
  hito anunciado) y en la huella; al cargar se reconstruyen las fuentes de modificadores y
  `LineSystem` (`IRestoreFinalizer`) recalcula los factores derivados antes del primer ciclo.

## Combustible y racionamiento (`Fuel/`, 0.0.22)
- **Autorización** `unl.lines.diesel` (300 L quemados en grupos y 60 000 cartuchos): el Alto
  Mando reduce el cupo de los grupos a la mitad (`FuelState.QuotaFactor`: 30 L cada 8 h) y el
  parque móvil pasa a gastar del depósito propio. Sin autorización no cambia nada: reserva 0,
  régimen LIBRE, flota del Alto Mando.
- **Parque de combustibles** (`fac.base.fuel`, 800 L, clase de almacén `Fuel`): gasóleo y
  crudo de recuperación. **Refinería de diésel** (`line.diesel`, estación `Distillery`): BOMBEO
  (sin entradas → 6 L de crudo cada 15 min), GASÓLEO (8 L de crudo → 6,4 L) y, tras la reforma
  de nivel 25 de la PLANTA DE COMBUSTIBLES, GSL HT con hidrotratamiento (8 L + 0,4 químicos →
  8,6 L). Las fracciones ligeras se queman en la columna: la receta pierde masa, no la crea.
- **Perímetro**: lo que trasvasan las cuadrillas (`rec.manual.fuel`) se cuenta en
  `FuelState.Siphoned` (desde el inicio de la campaña, autorizado o no). Rendimiento pleno hasta
  600 L, cae linealmente hasta el 20 % a los 1200 L en escalones de 5 puntos (`PerimeterFactor`),
  como fuente `fuel:perimeter` sobre `manual.fuel.yield`; partes RUTINA al 75/50/25 % y
  PRIORITARIO al agotarse. Las entregas manuales avisan a `FuelState.Siphon` desde
  `ManualOperations`; al cargar partida la fuente se reconstruye en `RestoreState`.
- **Reserva de flota** (40 L por defecto, `SetFleetReserveCommand` en pasos de 20 L hasta la
  capacidad): los grupos no queman por debajo (`GeneratorFloor`; `PowerSystem.Burn` retira
  como mucho existencias − reserva y los grupos paran con el parte "GASÓLEO EN RESERVA DE
  FLOTA"). Las salidas de la flota sí pueden tirar de ella.
- **Régimen de los grupos** (`SetFuelRegimeCommand`): LIBRE, RACIONADO (grupos solo para
  prioridad NORMAL y ALTA) o MÍNIMO (solo ALTA). `PowerSystem.Ration` desconecta las líneas de
  las prioridades excluidas, de la última construida a la primera, hasta que lo que queda cabe
  en la acometida civil (`PowerCut.Rationed`, "RACIONAMIENTO DE GASÓLEO: SIN GRUPOS PARA SU
  PRIORIDAD"). Solo actúa con grupos en servicio y demanda por encima de la acometida.
- **AUTO** (por defecto): `FuelSystem` (Production, orden 6, tras la red) calcula la autonomía
  = (existencias − reserva) / consumo sin racionar (`PowerGridState.ProjectedFuelPerHour`, el
  reparto de la demanda del ciclo antes de racionar) y decide con histéresis, un escalón por
  ciclo (`Decide`): RACIONADO bajo 8 h (sale sobre 16 h), MÍNIMO bajo 3 h (vuelve sobre 6 h).
  Alertas: autonomía baja (< 4 h, se rearma sobre 8 h) y reserva comprometida.
- **Parque móvil** (`motorpool.json`, `MotorPoolDutyDefinition`): ENLACE CON EL ALTO MANDO
  (camioneta 4x4, 120 km, 16,8 L) recoge el cupo de gasóleo; RECOGIDA DE VAINAS EN EL FRENTE
  (camión 6x6, 80 km, 28 L) trae cada remesa. Con autorización, `FuelState.Dispatch` saca el
  gasóleo del viaje o cancela la salida (parte PRIORITARIO, contador `ind.fuel.missed`): el cupo
  no se recoge o la remesa queda retenida. Litros por salida × `fleet.fuel`.
- Contadores `ind.fuel.fleet`, `ind.fuel.missed`, `ind.fuel.ration` (telemetría junto con el
  gasóleo quemado). Estado `ind.fuel` (reserva, régimen, AUTO, régimen efectivo, alertas,
  trasvasado, salidas por servicio) y en la huella.

## Taller de fabricación y servicio técnico (`Workshop/`, 0.0.23)
- **Autorización** `unl.lines.workshop` (refinería de diésel autorizada, 60 repuestos gastados
  en mantenimiento y 150 000 cartuchos): el taller divisional se traslada al frente y las
  revisiones de los grupos electrógenos y de los vehículos del parque móvil pasan a Base
  Central. Sin autorización no se cuenta uso ni se exige material.
- **Taller de fabricación** (`line.workshop`, estación `Workshop`, 8 kW): MECANIZADO DE
  REPUESTOS (8 chatarra + 1,2 latón → 2 repuestos en 16 min), RECTIFICADO DE RODAMIENTOS
  (3 + 0,3 → 6 `cmp.bearing` en 12 min), KITS DE FILTROS (2 chatarra + 1 químicos → 2
  `cmp.filter` en 15 min) y, tras la reforma de nivel 25 de la PLANTA DE MECANIZADO, REPUESTOS
  FORJADOS (11 + 1,2 → 3). Rodamientos y filtros solo salen del taller.
- **Fichas** (`ServiceState`, `ServiceRecord`): una por grupo construible (se da de alta al
  construirlo, clave del grupo) y una por servicio de flota (vehículo asignado). Intervalo y
  material en catálogo: `power.json` (`serviceHours`, `serviceMinutes`, `serviceCost`: GE 120 h,
  30 min, 1 REP + 2 ROD + 1 FLT; GP 150 h, 45 min, el doble) y `vehicles.json` (`serviceKm`,
  `serviceCost`: 4x4 1200 km, 6x6 1500 km).
- **Uso**: `ServiceSystem` (Production, orden 7: tras la red y el combustible, antes de plantas
  y líneas) suma horas de marcha a los grupos que han entregado potencia en el ciclo; los
  kilómetros los anota `FuelState.Dispatch` en cada salida (`ServiceSystem.Drive`).
- **Estados**: EN SERVICIO, REVISIÓN PRÓXIMA (90 % del intervalo), REVISIÓN VENCIDA (100 %:
  consumo de gasóleo ×1,15 en grupos y ×1,2 en vehículos, parte PRIORITARIO), AVERIADO (150 %:
  parte URGENTE; el grupo sale de la red y el vehículo no sale, cancelando su servicio) y EN
  REVISIÓN (parada en taller del grupo; los vehículos se revisan entre salidas). Una reparación
  tras avería cuesta el doble de material y de parada.
- **Programación AUTO** (por defecto, `SetServiceAutoCommand`): el jefe de taller abre la
  revisión de cada activo al 90 % si el material está en almacén (si falta, un parte por ciclo de
  revisión), con un solo grupo en revisión ordinaria a la vez; las reparaciones no esperan
  turno. `ServiceAssetCommand` ordena una revisión o reparación fuera de programación.
- **Red**: `ServiceState.Apply` deja en cada `Generator` `OutOfService` y `FuelFactor`;
  `PowerSystem` no cuenta los grupos parados (`Runnable`) y multiplica su consumo por el factor.
  `OnRestoreCompleted` reenlaza fichas y grupos al cargar partida.
- Contadores `ind.service.orders`, `ind.service.done`, `ind.service.overdue`,
  `ind.service.breakdowns`. Estado `ind.service` (AUTO, totales y por ficha: uso, uso total,
  revisiones, averías, minutos de taller, reparación, avería y partes emitidos) y en la huella.

## Diagnóstico de cuellos de botella (`Diagnostics/`, 0.0.24)
- **Límite de carga**: `LineOperations.TryStart` deja en cada línea qué limitó la última carga
  (`LoadLimit`: material, hueco o tope) y la entrada más escasa (`LimitInput`, posición en las
  entradas de la receta montada). Se guardan en `ind.lines` y entran en la huella.
- **Muestreo** (`DiagnosticsSystem`, fase Reporting, orden 21, indicativo OFICINA TÉCNICA): cada
  ciclo reparte la capacidad de cada línea entre trabajo útil y 14 frenos (`LineBrake`: falta
  de material, sin hueco, tope, energía, repuestos, reparación, mantenimiento, desgaste, horno
  frío, utillaje, reforma, seguridad, parada por orden, utillaje sin autorizar). Una línea
  parcial cuenta las máquinas paradas en su límite de carga; el trabajo descuenta el horno frío y
  el desgaste. Cada minuto de campaña pliega el minuto en una media móvil de 60 minutos (media
  acumulada al principio) por freno y por entrada. Los repartos suman uno.
- **Análisis** (`DiagnosisEngine`, cada minuto, al cargar y antes de cada orden derivada; sin
  asignaciones): balance nominal por artículo (fabricación, consumo, material que falta a las
  frenadas y producción perdida sin hueco), freno dominante por línea (≥ 5 %, gravedad AVISO
  desde el 10 % y CRÍTICO desde el 35 %; tope, parada, utillaje, reforma y horno son
  informativos) y causa raíz: si falta material se sigue al proveedor que más suministro pierde
  (freno ≥ 15 %) o, si todos trabajan, al mayor, que no da abasto; si no hay hueco, al
  consumidor; hasta seis escalones o un ciclo. Sin hueco por un límite de stock o por la
  instalación compartida llena (patio de acopio al tope de la prioridad del artículo), la causa
  es el depósito y no la capacidad de nadie. Sin productor: receta automática disponible
  (construir o reequipar la línea más ociosa de su estación), solo manual o externa.
- **Recomendaciones** (`RemedyKind`): AMPLIAR (las máquinas que cubren el hueco y cuyo coste
  cabe en depósito), CONSTRUIR (misma línea y utillaje si la siguiente máquina ya no cabe),
  REEQUIPAR, PONER EN MARCHA, ELEVAR TOPE, MANTENIMIENTO PREVENTIVO, PRIORIDAD ELÉCTRICA ALTA
  (deslastre, o apagón si la barra ALTA la sostiene), GRUPO ELECTRÓGENO (demanda a plena carga
  sobre la red, grupo autorizado con bancada y gasóleo en base o en fabricación; el menor que
  cubre el déficit) y PRIORIDAD DE LLENADO ALTA (patio lleno por debajo del tope del artículo)
  tienen orden directa; ampliar generación, dar salida, ampliar depósito, elevar el límite de
  stock y esperar se informan sin orden.
- **Clasificación**: recursos que frenan (`ResourceBrake`: freno + artículo; repuestos cuenta
  como material) por líneas equivalentes perdidas; cuello de botella PRINCIPAL si cuesta un
  cuarto de línea. Las líneas raíz por capacidad se marcan como cuello de botella de otras.
- **Partes**: un parte PRIORITARIO cuando el mismo recurso principal se sostiene 30 minutos y
  cuesta media línea (CUELLO DE BOTELLA: recurso, líneas, capacidad perdida, causa y
  recomendación) y uno RUTINARIO cuando lleva 30 minutos por debajo de 0,2 líneas (RESUELTO).
- **Orden derivada** (`ApplyRemedyCommand`): refresca factores, analiza y ejecuta la
  recomendación de la línea con la orden correspondiente (`ExpandLineCommand` tantas veces como
  máquinas, `BuildLineCommand`, `RetoolLineCommand`, `ToggleLineCommand`, `SetLineTargetCommand`,
  `MaintainLineCommand`, `SetLinePriorityCommand`, `BuildGeneratorCommand`,
  `SetFillPriorityCommand`); sin orden directa responde sin cambios con el motivo por radio.
- **Obra de almacén** (0.0.25): si la ampliación o la obra no cabe en el depósito del material
  que pide, la recomendación es la obra de almacén (`RemedyKind.StorageWork`) que eleva la
  capacidad de su clase (`storage.cap.<clase>`), ordenable por la interfaz de Core
  `IUpgradeWorks` (la implementa `UpgradeState`; Industria no referencia Progresión).
- **Obra del gasóleo** (0.0.25): una línea sin energía por el racionamiento (o con los grupos
  secos y el gasóleo agotado) ya no se queda en "reponer gasóleo": se sigue la cadena desde el
  gasóleo. El proveedor principal que trabaja sin freno se amplía (u otra línea igual); el que
  espera un material lleva al proveedor de ese material (el crudo de la destilación); el que se
  queda sin energía por el propio racionamiento recibe PRIORIDAD ELÉCTRICA ALTA; sin proveedor,
  CONSTRUIR la refinería de diésel con el utillaje autorizado que da el artículo.
- Contadores `ind.diag.alerts`, `ind.diag.resolved`, `ind.diag.remedies`. Estado
  `ind.diagnostics` (medias, acumuladores del minuto en curso, partes y candidatos por línea con
  clave y utillaje; se reenlaza por clave al cargar) y en la huella. El análisis es derivado.

## Dirección de producción (`Directorate/`, 0.0.25)
- **Autorización y delegación**: el Alto Mando constituye la DIRECCIÓN DE PRODUCCIÓN a los
  25 000 cartuchos (`unl.directorate`). El mando le delega o retira tres competencias
  (`SetDelegationCommand`): ÓRDENES DEL DIAGNÓSTICO, OBRAS Y ACOPIOS y EQUILIBRIO DE EXISTENCIAS.
  Retirar el equilibrio quita sus topes; retirar las obras cierra el acopio en curso y anula el
  encargo pendiente.
- **Sistema** (`DirectorateSystem`, fase Reporting, orden 22, tras el diagnóstico): cada minuto
  de campaña atiende el acopio; cada 10 minutos fija topes, da órdenes y ordena la obra. Sigue
  en marcha fuera de línea: la ausencia la gobierna la dirección.
- **Órdenes**: de los tres primeros recursos que cuestan un cuarto de línea, ejecuta las
  recomendaciones sin obra (reequipar si la línea pasa la mitad del tiempo frenada,
  mantenimiento, prioridad eléctrica y prioridad de llenado; nunca pone en marcha lo que paró el
  mando) con `ApplyRemedyCommand` firmada por la dirección; espera de 60 min por orden (6 h por
  reequipamiento; la prioridad de llenado cuenta por artículo).
- **Obras**: una por hora. Primero la red por delante de la carga: si las líneas en servicio, a
  plena marcha, piden más de la potencia instalada (obras del mando, ampliaciones), levanta el
  grupo que cubre el déficit sin esperar al apagón. Si no, con el cuello de botella principal
  sostenido 30 minutos, su obra: ampliar, construir, grupo electrógeno u obra de almacén; si
  esa obra dejaría la carga por encima de la potencia instalada, antes el grupo (`PowerFirst`
  cuenta ambos casos). Sin material abre un **acopio**: estima las horas
  para reunir lo que falta al ritmo nominal de quien lo fabrica (líneas y cuadrillas manuales,
  menos lo que gastan las líneas que siguen en marcha). Si pasa de 6 h con un 25 % de margen, la
  obra se aplaza sin parar nada (OBRA APLAZADA, sin repetir la nota). Si no, fija un plazo de
  2 a 6 h, para las líneas que gastan lo que falta sin fabricarlo, abre los topes de equilibrio
  de quien lo fabrica, mantiene en cola los puestos manuales que lo producen sin gastar nada que
  falte y ejecuta la obra en cuanto hay material; vencido el plazo, lo abandona. Las líneas
  paradas vuelven a la marcha si siguen paradas. Dos horas entre acopios.
- **Encargo del mando** (`CommissionBuildCommand`, `CancelCommissionCommand`): con las obras
  delegadas, el mando encarga una línea nueva (tipo y utillaje autorizados, bancada libre) que no
  puede pagar; en LÍNEAS AUTOMÁTICAS el botón de obra pasa a ENCARGAR A LA DIRECCIÓN. El encargo
  va antes que las obras propias, que esperan mientras esté pendiente: se levanta en cuanto hay
  material, precedido de su grupo si la red no lo soporta; sin material abre un acopio con plazo
  de hasta 12 h. Un encargo nuevo sustituye al pendiente; si deja de proceder (autorización,
  nave completa, utillaje) se anula con nota en el diario.
- **Equilibrio**: cada línea sin cola ni tope del mando cuya receta transforma un intermedio
  (con entradas; fuera combustible y material de taller) recibe un tope de equilibrio
  (`ProductionLine.DirectedTargetValue`): las horas de cobertura (1, 2, 4 u 8; 2 por defecto)
  del consumo nominal, al menos dos ciclos de todas sus máquinas y la reserva de obra (lo que
  pide del artículo la línea nueva más cara que el mando puede construir), en cargas completas,
  hasta el 90 % del depósito y, en el polvorín, sin llevarlo por encima del umbral de riesgo de
  accidente (60 %). Cambios por debajo del 10 % se ignoran. Si el tope frena a un consumidor, la
  cobertura del artículo se dobla (hasta 16 h, una vez por hora) y baja a la mitad tras 24 h sin
  frenar. Cualquier tope que fije el mando es suyo; al quitarlo vuelve a la dirección.
- **Diario** de 16 anotaciones; contadores `ind.dir.orders`, `ind.dir.works`, `ind.dir.acopios`,
  `ind.dir.targets`. Estado `ind.directorate` (delegaciones, cobertura, minutos, acopio con su
  plazo, líneas paradas y si es el del encargo, encargo del mando, coberturas elevadas, esperas
  de órdenes, diario y contadores) y en la huella; el coste del acopio es derivado y se rehace al
  cargar.

## Telemetría de producción (`Telemetry/`)
- `ProductionTelemetrySystem` (fase Reporting, orden 20) toma una muestra por minuto de
  campaña en un anillo de 61 muestras: entradas y salidas por artículo, contadores y, desde
  0.0.20, el estado y la carga de cada línea (`RecordLines`: máquinas activas / máquinas, solo
  en marcha o parcial; ranura sin línea = `Absent`).
- `LineLoad(slot)` da la carga media de la última hora y `LineShare(slot, estado)` la fracción
  de muestras en un estado; el plano de fábrica los usa para la ficha de inspección y para
  señalar la línea LIMITANTE. Es estado derivado: no se guarda ni entra en la huella.

## Cadencia general de las líneas (0.0.65)
- `ind.speed` (CADENCIA DE LAS LÍNEAS) multiplica el `SpeedFactor` de toda línea cuya receta lleva una
  estadística de velocidad `ind.*` (`RecipeDefinition.Industrial`), además de la de su estación
  (`ind.press.speed`, `ind.foundry.speed`…). Hasta 0.0.64 la movían el prestigio, la doctrina, el árbol y
  el hito de producción de munición sin efecto en la nave; la producción manual sigue con `manual.speed`.
- La orden ejecutiva JIL (JORNADA INTENSIVA EN LAS LÍNEAS) la sube un 20 % durante 8 h con un 30 % más de
  desgaste (`ind.wear`); REC (RECONEXIÓN ESCALONADA DE LA RED) la baja un 10 % a cambio de un 25 % menos
  de gasóleo de los grupos (`ind.power.fuel`). En el escenario sin cabeza `Executive` la cebadora completa
  92 ciclos en las 8 h de jornada intensiva frente a 78 en CONTROL, con 0,36 de desgaste frente a 0,23.

## Reglas
- C# puro (`Retaguardia.Industry`, sin motor). Depende de Core, Data y Economy; consulta
  autorizaciones mediante el contrato `IUnlockQuery` sin depender de Progresión.
