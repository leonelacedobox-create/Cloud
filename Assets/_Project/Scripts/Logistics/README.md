# Módulo LOGÍSTICA

**Estado:** muelle de expedición y paletización operativos desde 0.0.19; mapa táctico de rutas
con centro de control desde 0.0.26; parque móvil desde 0.0.27; despacho de convoyes en tiempo
real a los depósitos de los puestos avanzados desde 0.0.28; capacidad y peso de carga con
embalajes de catálogo, carga mixta y manifiesto de carga desde 0.0.29; riesgo en ruta
(emboscadas, averías y pérdidas) desde 0.0.30; escoltas armadas con dotación de munición y
política de escolta automática desde 0.0.31; depósitos avanzados y transbordo desde 0.0.32;
sostenimiento de puestos y órdenes permanentes de ruta desde 0.0.33; puente aéreo con aterrizaje
y lanzamiento de suministros desde 0.0.34; desgaste de la flota y taller del parque móvil desde
0.0.35; plano de operaciones con incidencias situadas (pestaña MAPA) desde 0.0.36; vías
secundarias y obras de vías (apertura, afirmado, puestos de control) desde 0.0.37; salvamento
en ruta (restos de emboscadas, cortes y obras recuperados por equipos de recuperación) desde
0.0.38; red de radio de tránsito (partes de las unidades en ruta, cobertura, enlace, avisos de
amenaza y repetidores de campaña) desde 0.0.39; cadena de suministro con parte logístico diario
y Jefatura de Logística con competencias delegadas desde 0.0.40, que cierra la fase 3.

## Responsabilidad
Todo lo que mueve material desde la retaguardia hasta los sectores: preparación de cargas en
Base Central (0.0.19), red de rutas, flota y convoyes (0.0.26 en adelante). Los almacenes y
sus secciones son de `Economy/Storage` (0.0.8, 0.0.19).

## Muelle de expedición (`Dock/`, 0.0.19)
- Depósito propio `fac.base.dock` (clase `Dock`, medido en **posiciones de palé**, 16 de
  serie; `storage.cap.dock` lo amplía). Cada artículo declara las posiciones que ocupa
  (`positions` en `items.json`: palé cargado 1, palé vacío 0.1).
- Recetas de puesto `Dock` (`rec.dock.*`), operadas por los equipos de muelle y nunca por una
  línea (el cargador lo rechaza):
  - ARMADO DE PALÉ: 12 kg de chatarra → 1 palé vacío (`cmp.pallet`), 15 s.
  - PALETIZADO por calibre: 24 cajas cerradas (18 de mortero) + 1 palé vacío → 1 palé de
    carga (`plt.*`, categoría `Cargo`), 20 s. La masa se conserva: palé = cajas + 12 kg.
  - El cargador exige que un paletizado monte una sola clase de caja sobre un palé vacío y
    entregue un único palé en el propio muelle.
- `DockSystem` (fase Logistics, orden 10, señal JEFE DE MUELLE): cada equipo libre elige el
  calibre con mayor masa sobrante por encima de la **reserva suelta** (cajas que se quedan en
  el polvorín para consumo inmediato) siempre que haya un palé completo de sobrante, un palé
  vacío y una posición libre contando los ciclos en curso. Sin nada que paletizar arma palés
  vacíos hasta el objetivo (4 de serie, 0–40). Las entradas se retiran al empezar; si al
  terminar no hay posición, el equipo **retiene** el palé (contador `log.dock.held`) y lo
  entrega en cuanto se libera hueco.
- Equipos: 1 de serie, `log.dock.crews` (+1 por SEGUNDO EQUIPO DE MUELLE, hasta 3);
  cadencia `log.dock.speed` (CARRETILLAS ELEVADORAS, +20 % por nivel).
- Autorización `unl.palletizing` (100 cajas cerradas producidas). Sin ella el sistema queda
  BLOQUEADO y no consume nada.
- Partes: primer palé por calibre, MUELLE SIN POSICIONES LIBRES (prioritario), MUELLE SIN
  PALÉS VACÍOS NI CHATARRA, PALETIZADO REANUDADO y PARTE DE MUELLE cada 6 h con palés,
  cajas sacadas del polvorín y ocupación.
- Órdenes (`DockCommands`): `SetDockActiveCommand` (suspender/reanudar),
  `SetPalletRuleCommand` (paletizar o retener un calibre), `SetLooseReserveCommand` (reserva
  suelta por calibre, 0–10 000 cajas) y `SetEmptyPalletTargetCommand`. Sin autorización
  responden `Locked` sin tocar el estado.
- `DockManifest`: palés, masa, posiciones y cajas listas en muelle; `LoadsFor(vehicle)` da
  los viajes necesarios por plazas y por carga útil de cada vehículo del catálogo. Es el
  punto de enganche de los convoyes de la fase 3.
- Contadores: `log.pallets`, `log.pallets.boxes`, `log.pallets.frames`, `log.dock.held`.
- Estado guardado en `log.dock` (activo, objetivo de vacíos, estado, temporizador de parte,
  equipos con receta, avance y retención, reglas con reserva y palés montados) y en la huella.

## Mapa táctico de rutas (`Routes/`, 0.0.26)
- Catálogo (`routenodes.json`, `routes.json`): Base Central (`node.base`, origen del plano),
  tres depósitos intermedios (DIN, DIE, DIS) y un puesto avanzado por sector con su indicativo;
  17 rutas de doble sentido con distancia por carretera, clase de vía (`Highway` ×1,0 de
  velocidad, `Road` ×0,8, `Track` ×0,55; desgaste ×0,5 / ×1 / ×2) y riesgo base por tránsito.
  El cargador exige una sola base, un puesto por sector, indicativos únicos, tramos sin
  repetir, línea recta en el plano no mayor que la carretera, red conexa y **ruta mínima a
  cada puesto igual a `distanceKm` del sector** (sectors.json no puede contradecir la red).
- `RouteNetworkState` (`log.routes`): por ruta, estado físico (ABIERTA, FIRME DAÑADO,
  BLOQUEADA), cierre por el mando, actividad hostil [0, 1], reparación o despeje pendiente,
  causa y si trabajan zapadores; por puesto, aislamiento; criterio de ruta, prioridad de
  despeje, secciones de zapadores (`log.engineers`, 1 de serie), fase del día y factores
  `log.risk`/`log.speed` de la última evaluación; parciales de 6 h y totales.
  - Riesgo por tránsito = riesgo base × amenaza del sector más expuesto que toca × fase
    (día 1,0, amanecer 1,2, crepúsculo 1,4, noche 1,7) × (1 + 2 × actividad) × `log.risk`
    (× 1,3 con firme dañado), tope 0,95.
  - Velocidad = marcha del vehículo × clase de vía × `log.speed` (× 0,6 con firme dañado).
- `RoutePlanner`: Dijkstra sobre rutas transitables (ni bloqueadas ni cerradas). Coste de un
  tramo = horas + peso × (−ln(1 − riesgo)), así el riesgo acumulado 1 − Π(1 − r) es aditivo.
  Pesos: RÁPIDA 0, EQUILIBRADA 6 h, SEGURA 200 h. Desempates por índice: determinista.
  `RoutePlan` da nodos, tramos, km, horas y riesgo acumulado; `Connected` comprueba alcance.
  Vehículo de referencia de los tiempos: el terrestre de carga general con más carga útil.
- `RouteNetworkSystem` (fase Logistics, orden 5, señal CONTROL DE RUTAS), con la
  autorización `unl.routes` (sigue a `unl.palletizing`), cada minuto: zapadores sobre los
  bloqueos (primero el priorizado, luego el más antiguo), cuadrilla de vías sobre los firmes
  dañados; cada 10 minutos, tres tiradas fijas por ruta en el flujo `log.routes`:
  avistamiento (+0,25 de actividad; la actividad remite con constante de 6 h y avisa al pasar
  de 0,5), bloqueo (3–9 h de zapadores) y daño del firme (8–20 h de reparación); tras cada
  cambio de topología comprueba puestos sin ruta terrestre (aviso inmediato y aviso de
  restablecimiento con el itinerario); cada 6 h, PARTE DE RUTAS.
- `RouteIncidents`: avistamiento, bloqueo y daño con su parte y contadores; lo usa el sistema
  y lo usarán los convoyes (0.0.28 – 0.0.30).
- Órdenes (`RouteCommands`): `SetRouteClosedCommand`, `PrioritizeClearingCommand` (null
  retira la prioridad) y `SetRouteCriterionCommand`. Sin autorización: `Locked`.
- Contadores: `log.routes.blocks`, `log.routes.cleared`, `log.routes.damage`,
  `log.routes.sightings`, `log.routes.isolations`.

## Parque móvil (`Fleet/`, 0.0.27)
- Catálogo (`vehicles.json`): cada tipo declara `code` (tres letras: LIG, TTE, BLD, CIS, HEL;
  da el indicativo de cada unidad, `TTE-02`), `issue` (unidades de la dotación inicial: 2 LIG
  y 1 TTE) y, si no está disponible desde el inicio, `unlock`: camión blindado con
  `unl.fleet.armored` (5 bloqueos de ruta tras el centro de control), cisterna con la
  refinería de diésel, helicóptero con `unl.fleet.air` (blindados y 250 palés). El cargador
  exige códigos únicos, autorización si y solo si el tipo no está disponible al inicio,
  dotación solo de tipos disponibles y al menos una unidad de dotación.
- `FleetState` (`log.fleet`): unidades con registro único, indicativo, situación (EN BASE,
  ASIGNADA a una misión, EN TALLER desde 0.0.35), cuentakilómetros, chasis [0, 1], litros en
  depósito y salidas; cola de altas con minutos de montaje; plazas (`fleet.capacity`, 6 de
  serie), naves (`fleet.bays`, 1), caudal del surtidor (`fleet.pump`, 20 L/min); totales.
  - Lista para salir: en base, chasis ≥ 25 % y depósito ≥ 50 %.
  - API para misiones (convoyes desde 0.0.28): `Available(tipo)` (la lista con más depósito,
    luego mejor chasis, luego registro más antiguo), `TryAssign`, `Burn` (litros), `Drive`
    (km × desgaste por 100 km × factor de firme), `Release` y `Remove`.
  - Desguace: mitad del coste × estado del chasis. Cancelar un alta devuelve la parte no montada.
  - **Efectos del desgaste** (0.0.35): la marcha baja hasta un 25 % con el chasis
    (`SpeedKmh` = velocidad del tipo × (1 − 0.25 × (1 − chasis)); el convoy marcha al paso de su
    vehículo más lento) y el consumo sube hasta un 30 % (`FuelFactor`, también en la autonomía).
    Pasado su intervalo de revisión (`serviceKm` desde la última, `ServiceOdometer`), la unidad
    queda FUERA DE REVISIÓN: desgaste ×1.5 y probabilidad de avería ×1.5.
- `FleetSystem` (fase Logistics, orden 7, señal JEFE DEL PARQUE MÓVIL), con `unl.routes`,
  cada minuto: dotación inicial una sola vez con depósitos llenos; plazas, naves y surtidor;
  las naves montan las altas por orden de llegada (aviso al empezar las que esperaron) y dan
  de alta cada vehículo con depósito vacío; el surtidor reposta primero los depósitos más
  bajos, del Alto Mando hasta `unl.lines.diesel` y después del depósito propio de Base
  Central (aviso único de depósito seco y de reanudación); cada 6 h, PARTE DE FLOTA.
- Órdenes (`FleetCommands`): `OrderVehicleCommand` (autorización del tipo, plaza libre, cola
  de 6 y material), `CancelVehicleOrderCommand`, `DecommissionVehicleCommand` (solo en base;
  con depósito propio, el gasóleo del depósito vuelve a Base Central).
- Los vehículos de los servicios fijos del parque (enlace y recogida de vainas, 0.0.22–0.0.23)
  siguen como registros de servicio del taller, fuera de la flota de convoyes.
- Contadores: `log.fleet.acquired`, `log.fleet.decommissioned`, `log.fleet.fuel`.

## Centro de convoyes (`Convoys/`, 0.0.28)
- `ConvoyState` (`log.convoys`) registra en `EconomyState` un depósito por sector
  (`loc.<sector>`, PUESTO AVANZADO …) con capacidad de catálogo × 8 para suministros, × 10 para
  combustible y × 4 para repuestos (0.0.29). Guarda los convoyes en marcha (unidades y masa por unidad, carga de ida y de
  vuelta, fase, nodo, tramo y km del tramo, itinerario, detención, remolque, km, litros, minutos
  de despacho y llegada, entregas), la carga de las órdenes rápidas y los totales. Al cargar
  partida descarta convoyes con destino retirado y devuelve al parque las unidades asignadas a
  convoyes que no se restauraron (`IRestoreFinalizer`).
- `ConvoyPlanner`: reparto puro y determinista (ver «Capacidad y peso de carga»).
  `ComposePallets` reparte por turno entre los calibres con existencias y elige los vehículos
  listos de más posiciones, quitando los que sobran; `ComposeFuel` toma las cisternas listas
  necesarias; `ComposeManifest` compone el convoy de manifiesto.
- Órdenes (`ConvoyCommands`): `DispatchConvoyCommand` (sector, unidades, carga) comprueba
  centro constituido, destino, unidades listas, únicas y terrestres, existencias, reparto, ruta
  transitable y autonomía de ida y vuelta × 1.2; retira la carga, reserva las unidades
  (`CONVOY n`) y lo pone en formación. `QuickConvoyCommand` compone el convoy de palés o la
  cisterna (sin bajar de la reserva indicada) y lo despacha. `SetConvoyLoadCommand` fija palés
  por convoy (1–48) y litros por cisterna (500–7000, pasos de 500).
- `ConvoySystem` (fase Logistics, orden 6, señal CENTRO DE CONVOYES), cada minuto con el centro
  de control y la dotación del parque:
  - formación 10 min + carga (2 min por palé del vehículo más cargado o trasiego a 100 L/min);
  - marcha a la velocidad del vehículo más lento según firme, estado del tramo y `log.speed`;
    en cada nodo comprueba el tramo siguiente y reitinera si está cortado o cerrado; si se corta
    el tramo que recorre, se detiene hasta el despeje; sin ruta, queda retenido y reintenta
    cuando cambia la red;
  - cada unidad suma km y desgaste según el firme y quema `km × L/100 km × (0.7 + 0.3 × carga)
    × log.fuel.use` de su depósito; la que lo agota sigue a remolque y el convoy marcha a la mitad;
  - en el puesto, descarga: despaletiza palés completos que caben (cajas al depósito), descarga
    las cajas sueltas y los repuestos (unidades enteras) y trasiega el combustible; carga de
    vuelta los palés vacíos, los bidones vacíos (su tara) y lo que no cupo;
  - de regreso, entrega la carga de vuelta en Base Central y libera las unidades para repostar.
- Contadores: `log.convoys.dispatched/completed/km/fuel`, `log.delivered.boxes/fuel/pallets`
  y, desde 0.0.29, `log.delivered.parts` y `log.delivered.kg`.

## Capacidad y peso de carga (`Convoys/`, 0.0.29)
- Embalajes de catálogo (`cargo.json`, `GameCatalog.Cargo`, `CargoOf(artículo)`; la regla de
  artículo prevalece sobre la de categoría): CARGA PALETIZADA (categoría `Cargo`, 1 palé por
  posición, 2 min/palé), CAJAS SUELTAS (categoría `Supply`, 20 por posición, 15 s/caja),
  REPUESTOS (`res.parts`, 50 lotes por posición, 3 s/lote) y COMBUSTIBLE (`res.fuel`, líquido:
  a granel en cisterna o en bidones de 20 L en carga general, 600 L por posición, tara 0.2 kg/L,
  1.2 s/L). Un artículo sin embalaje (chatarra, cartuchos sueltos, componentes) no viaja en
  convoy: `ConvoyOrderResult.NotCargo`.
- `ConvoyPlanner.Allocate(catálogo, unidades, carga)`: primero los líquidos a granel en las
  cisternas (litros = carga útil, trasiego a 100 L/min); después cada línea, en orden, por primer
  hueco en los vehículos de carga general: cada posición lleva un solo artículo (las posiciones
  ya empezadas de la línea se completan), y cada vehículo admite tantas unidades como permitan
  sus posiciones libres y su carga útil restante con la tara. `LoadPlan` da por vehículo masa,
  posiciones, litros a granel, minutos de carga y cantidad de cada línea; si algo no cabe, la
  primera línea afectada, la cantidad y el motivo (`CargoShortfall`: sin embalaje, cantidad no
  entera, sin vehículo adecuado, carga útil o posiciones agotadas) con su texto de mando.
- Carga y descarga en paralelo por vehículo: manda el más lento. La masa del convoy incluye la
  tara; tras la descarga la carga de cada unidad queda en lo que vuelve (palés vacíos, bidones y
  lo no entregado), que fija su consumo de regreso.
- Manifiesto de carga (`ConvoyState.Manifest`, guardado): plantilla de carga mixta del mando,
  hasta 8 líneas y 100 000 unidades por línea. `SetManifestLineCommand` (0 retira la línea;
  unidades enteras redondeadas, líquidos a la décima), `ClearManifestCommand` y
  `ManifestConvoyCommand(sector)`: exige existencias de todas las líneas (detalle «FALTAN …»),
  compone con la flota lista el menor vehículo que lo lleve todo o, si no basta uno, cisternas
  primero y vehículos de carga general de más a menos posiciones, quitando los que sobran, y lo
  despacha. El manifiesto queda como plantilla para el siguiente convoy.

## Riesgo en ruta (`Convoys/ConvoyHazards.cs`, `ConvoySystem.Hazards.cs`, 0.0.30)
- Flujo de azar propio `log.convoys.risk`. Cada minuto de marcha, tras avanzar `km` por un tramo:
  - **Contacto**: probabilidad `1 − (1 − riesgo)^(km / km del tramo)`, con el riesgo por
    tránsito de `RouteNetworkState.Risk` (fase del día, actividad hostil, firme dañado y
    `log.risk`). Recorrer el tramo a trozos da la misma probabilidad que un tránsito completo.
  - **Avería**, por unidad: `1 − exp(−0.0012 × firme × (1 + 3·(1 − condición)) ×
    (0.7 + 0.3·carga) × log.breakdown × km)`; el firme pesa 0.5 en autovía, 1 en carretera y 2
    en pista.
  - Un suceso por minuto como máximo: el convoy queda detenido (`ConvoyHalt.Contact` o
    `ConvoyHalt.Repair`, con `HaltMinutes` y `HaltTotal`) y no avanza hasta cumplir la detención.
- **Escolta**: desde 0.0.31, las unidades armadas con perfil de escolta (ver «Escoltas
  armadas»). La protección es el blindaje máximo del convoy.
- **Emboscada**:
  - Detención de 10 a 40 min para reagrupar (menor con escolta que combate).
  - Sin escolta, cada línea de la carga que viaja (la de ida o la de vuelta) pierde
    U(10 %, 35 %) × (1 − protección). Las unidades enteras se redondean al azar sin sesgo y
    los litros a la décima. Los bidones se pierden con su combustible.
  - La masa de ida, el reparto por unidad, los palés y los litros siguen a la carga.
  - Daño de chasis por unidad U(2 %, 8 %) × (1 − blindaje), menor con escolta. La unidad que
    baja de la condición mínima queda inutilizada y el convoy sigue a remolque.
  - Actividad hostil +0.5 en el tramo (`RouteIncidents.Sighting`).
  - Sin escolta, un 15 % de las veces los vehículos calcinados cortan la vía entre 3 y 6 h de
    zapadores (`RouteIncidents.Block`, causa `WreckCause`).
  - Parte INMEDIATO «CONTACTO: CONVOY n EMBOSCADO EN … SIN ESCOLTA. PERDIDOS: …».
- **Avería**:
  - Reparación en ruta de 20 a 60 min. Si la carga lleva 2 lotes de repuestos, se consumen y la
    reparación dura la mitad.
  - Un 10 % son graves: chasis −15 % y el convoy sigue a remolque a la mitad de marcha.
  - Parte PRIORITARIO «CONVOY n: AVERÍA EN LIG-01 (FALLO DE TRANSMISIÓN) EN …».
- **Totales guardados** en `ConvoyState`: emboscadas, rechazadas por la escolta, averías, kg
  perdidos, repuestos gastados y carga perdida por artículo (`Lost`, `LostAmount`). Cada convoy
  guarda lo mismo, más su detención en curso.
- **Contadores**: `log.convoys.ambushes`, `log.convoys.breakdowns`, `log.convoys.lost.kg`.
- **Modificadores**: `log.breakdown` (nuevo, averías en ruta); `fleet.wear` multiplica ya el
  desgaste de chasis en marcha.
- **Conservación**: lo cargado es lo que llega al puesto, más lo perdido, más los repuestos
  gastados en reparaciones.
- `ConvoyHazards.PathRisk` y `RoundTrip` dan el riesgo de contacto de un itinerario y de su ida y
  vuelta para el panel.

## Escoltas armadas (`ConvoyHazards`, `ConvoySystem.Hazards.cs`, `Fleet/`, 0.0.31)
- **Catálogo**: `vehicles.json` admite `escort` (potencia de fuego 0.1–5, caja de munición de
  suministro `ammo`, dotación `loadout` en cajas y `boxesPerContact` por contacto de intensidad 1)
  y la carga `None` (sin carga útil ni posiciones; exige perfil de escolta y rol `Escort`).
  - VEHÍCULO DE ESCOLTA (ESC): sin carga, 80 km/h, blindaje 25 %, potencia 1.0, 8 cajas de
    7.62 mm, 2 cajas por contacto; alta de 10 h con `unl.fleet.escort` (SECCIONES DE ESCOLTA:
    centro de rutas y 3 emboscadas sufridas).
  - CAMIÓN BLINDADO (BLD): carga y armamento, potencia 0.6, 4 cajas, 1 por contacto.
- **Dotación**: `FleetUnit.Ammo` (cajas a bordo), `Armed` (al menos una caja), `Rearming` (en
  base con hueco de una caja). `FleetSystem` rearma en el parque 2 cajas por minuto y unidad de
  las existencias de Base Central, con aviso PRIORITARIO único si faltan cajas y parte de
  reanudación. Un vehículo solo de escolta sale con la mitad de su dotación como mínimo.
- **Potencia de fuego** frente a un ataque de intensidad `I`: Σ potencia × min(1, cajas a bordo /
  cajas que pide el contacto) × `log.escort.fire`, sin contar unidades fuera de servicio.
- **Disuasión**: la probabilidad de contacto del minuto se multiplica por `1 − 0.3 × min(1,
  potencia nominal)`.
- **Combate**: intensidad `U(0.4, 1.2) × amenaza del sector × (1 + 0.5 × actividad del tramo)`.
  - RECHAZADO (potencia ≥ intensidad): sin pérdida de carga ni corte de vía; detención y daños a
    la mitad.
  - CONTENIDO (potencia menor): pérdida, daños y corte de vía escalados por la fracción no
    detenida `1 − potencia / intensidad`; detención y daños × 0.75.
  - Sin escolta armada: el saqueo completo de 0.0.30.
  - Cada escolta gasta `max(1, ⌈cajas por contacto × I × min(1, I / potencia)⌉)` de su dotación;
    la que se queda sin cajas lo comunica en el parte.
  - Partes: «LA ESCOLTA (ESC-01) RECHAZA EL ATAQUE SIN PÉRDIDA DE CARGA: CONSUMO 2 CAJAS 7.62MM»,
    «… CONTIENE EL ATAQUE, 60 % DETENIDO: CONSUMO …».
- **Política de escolta** (`SetEscortPolicyCommand`, guardada en `ConvoyState`): NUNCA, CON
  RIESGO ALTO (ida y vuelta ≥ 25 %, por defecto) o SIEMPRE, con 1–3 escoltas por convoy. Las
  órdenes rápidas y por manifiesto (`DispatchConvoyCommand` con `autoEscort`) agregan las
  escoltas listas con autonomía, de más a menos potencia; si una es más lenta se replanea la
  marcha. Aviso PRIORITARIO si sale sin escolta o con escolta incompleta.
- **Totales guardados**: contenidas, cajas gastadas y gasto por artículo (`Expended`,
  `ExpendedAmount`); por convoy, cajas gastadas por su escolta; en la flota, cajas cargadas
  (`AmmoLoaded`).
- **Contadores**: `log.escort.rearmed`, `log.escort.boxes`, `log.escort.repelled`,
  `log.escort.contained`.
- **Conservación**: las cajas cargadas en el parque están a bordo o se gastaron en combate.

## Depósitos avanzados y nodos de transbordo (`Depots/`, 0.0.32)
- **Catálogo** (`depots.json`): un depósito por nudo de tipo depósito, con factores de capacidad
  sobre la capacidad base de cada artículo (palés, cajas de suministro, gasóleo, repuestos),
  guarnición máxima, surtidor (L/min), material y plazo de obra y autorización `unl.depots`
  (DEPÓSITOS AVANZADOS: centro de rutas y 10 convoyes despachados).
  - DEPÓSITO AVANZADO NORTE (DIN): sirve a PN y DF; guarnición 4, surtidor 15 L/min, 18 h de obra.
  - DEPÓSITO AVANZADO ESTE (DIE): sirve a HC, DF y ZI; guarnición 6, surtidor 20 L/min, 24 h.
  - DEPÓSITO AVANZADO SUR (DIS): sirve a AD y ZI; guarnición 4, surtidor 15 L/min, 20 h.
- **Estado** (`DepotState`, `log.depots`): cada depósito tiene su ubicación económica
  `loc.dep.*` con capacidades por factor, estado PREVISTO → EN OBRA → OPERATIVO, plazo restante y
  registro (recibido, expedido, convoyes de entrada y salida, gasóleo repostado, cajas a las
  escoltas). `StockAt(nudo)` da las existencias de Base Central o del depósito operativo.
- **Obra** (`BuildDepotCommand`): con la autorización y el material en Base Central lo retira y
  arranca el plazo; `DepotSystem` cuenta los minutos y da el parte PRIORITARIO de depósito
  operativo con guarnición, surtidor, capacidad y puestos servidos.
- **Convoyes entre nudos** (`DispatchConvoyCommand(origen, destino, …)`): el origen puede ser
  Base Central o un depósito operativo; el destino, un puesto avanzado o un depósito.
  - Desde un depósito solo salen sus unidades destacadas y sus existencias.
  - TRONCO (Base Central → depósito): almacena la carga tal cual (los palés no se desembalan) y,
    a la vuelta, recoge hasta 10 palés vacíos por posición de carga de los que el depósito acumula.
  - CONVOY CORTO (depósito → puesto): entrega como el convoy de 0.0.28 y regresa al depósito con
    los palés vacíos y lo que no cupo.
  - TRASLADO (`StationUnitCommand`, DESTACAR; `WithdrawUnitCommand`, REPLEGAR): unidad lista sin
    carga, solo ida; al llegar cambia de parque. Se respeta la guarnición contando las unidades
    en traslado.
- **Guarnición**: las unidades destacadas (`FleetUnit.Home`) repostan con el surtidor del
  depósito y de su gasóleo (escalado como el del parque) y las escoltas remunicionan de sus
  cajas; avisos PRIORITARIOS de depósito sin gasóleo o sin munición con parte de reanudación.
  Una unidad destacada no se da de baja; si su depósito deja de estar en el mapa o en servicio
  al cargar la partida, vuelve a Base Central con aviso.
- **Partes**: cada 6 h, PARTE DE DEPÓSITOS AVANZADOS con existencias, guarnición y convoyes de
  depósito en marcha; los convoyes nombran su origen («CONVOY 12 EN FORMACIÓN EN DIN PARA …»,
  «… TRANSBORDA EN DEPÓSITO AVANZADO NORTE: …», «… CUMPLE EL TRASLADO …»).
- **Contadores**: `log.depots.built`, `log.depots.fuel`, `log.depots.received.kg`,
  `log.depots.shipped.kg`, `log.depots.stationed`, `log.depots.withdrawn`.
- **Guardado**: obra, existencias, registro, parque de cada unidad y convoyes con origen, destino
  y traslado; las partidas anteriores cargan sus convoyes con origen Base Central.

## Sostenimiento de puestos (`Outposts/`, 0.0.33)
- **Catálogo** (`sectors.json`, `upkeep`): consumo diario de cada puesto avanzado en cajas de
  suministro, gasóleo y repuestos (PN 48 cajas 7.62MM, 16 de 9MM, 300 L y 2 lotes; CE 72 de
  7.62MM, 24 de 12.7MM, 8 de mortero, 480 L y 4 lotes…). `StatKeys.OutpostUpkeep`
  (`log.upkeep`, CONSUMO DE LOS PUESTOS) lo escala.
- **Estado** (`OutpostState`, `log.outposts`): dotación inicial del Alto Mando para 3 días de
  consumo con parte de entrega, consumo acumulado, demanda no
  atendida por artículo y avisos activos. `Autonomy` da los días que aguanta cada puesto con
  sus existencias y el artículo que la limita (la carga en camino la suman las órdenes de ruta
  y el puente aéreo al calcular su cobertura).
- **Consumo** (`OutpostSystem`, tras los depósitos): cada minuto retira del depósito del puesto
  su parte del consumo diario; lo que no hay se anota como demanda no atendida.
  - Aviso PRIORITARIO por debajo de 1 día de autonomía y al agotar un artículo; parte de
    reposición al recuperar 1.5 días («PUESTO PN REPUESTO: 200 CAJAS 7.62MM, 4.2 DÍAS DE
    CONSUMO»).
  - Cada 12 h, PARTE DE SOSTENIMIENTO DE PUESTOS con la autonomía de cada puesto (PRIORITARIO si
    alguno está bajo).
- **Contadores**: `log.outposts.boxes`, `log.outposts.fuel`, `log.outposts.unmet`.
- **Municionamiento de las guarniciones (0.0.45)**: `OutpostState` implementa
  `ISectorSupply.Draw`, por el que las escuadras retiran cajas enteras del depósito del puesto
  (consumo, cajas de combate y contador `log.outposts.boxes`; lo que falta, demanda no atendida y
  aviso). Lo retirado de un artículo con asignación diaria se descuenta de ella (`Credit`, hasta
  medio día): el puesto gasta lo mayor entre la asignación y el fuego real. Cada puesto con
  perímetro tiene además líneas solo de combate (`CombatOnly`) para los calibres de sus armas de
  dotación sin asignación; su tasa es el gasto que da `ISectorExpenditure` (el mayor entre el
  previsto y el medido en 24 h) y, al enlazar las guarniciones, el Alto Mando entrega 3 días.
  `Outpost.RateOf` da la tasa de cada línea (asignación × consumo o gasto de combate, la mayor)
  y la usan la autonomía, los avisos, el parte de sostenimiento, la demanda de las órdenes de ruta
  y el puente aéreo.

- **Puesto abandonado (0.0.46)**: al caer un sector, `ISectorSupply.Abandon` vacía el depósito del
  puesto (`LostUnits`) y lo marca caído (`Outpost.Fallen`, guardado en `fallen`): sin consumo,
  autonomía cero y sin retiradas. `ISectorSupply.IsAbandoned` lo publica para Logística:
  `DispatchConvoyCommand` y `LaunchAirliftCommand` lo rechazan (`SECTOR CAÍDO`); un convoy en ruta
  vuelve con toda la carga («SECTOR CAÍDO, PUESTO ABANDONADO. NADA ENTREGADO»), un vuelo aborta y
  regresa con ella, las órdenes permanentes quedan en espera y el puente aéreo automático lo salta.
- **Puesto reabierto (0.0.47)**: al recuperar el sector, `ISectorSupply.Reopen` quita la marca de
  caído y deja el puesto con el depósito vacío y sus líneas de sostenimiento de nuevo en marcha
  (`Outpost.Reopened` guardado en `reopened`; `lostUnits` se guarda aunque no quede ningún puesto
  caído). Convoyes, vuelos y órdenes permanentes vuelven a servirlo.
- **Lo que va en camino (0.0.48)**: `OutpostInbound` implementa `Economy.ISectorInbound`: por puesto,
  los lotes que van hacia él (convoyes con el puesto de destino que no han emprendido el regreso y
  vuelos del puente aéreo no abortados), en unidades del artículo con la hora prevista de llegada y
  el número del convoy o vuelo. Combat los cuenta en el tiempo restante de combate sin referenciar
  Logística.
- **Evacuación del depósito (0.0.54)**: `ISectorSupply.Evacuate(sector, artículo, cantidad)` retira
  del depósito del puesto lo que Combate saca a Base Central (`Outpost.EvacuatedUnits`, guardado en
  `evacuatedUnits`). Mientras `Economy.ISectorEvacuation.IsLiftingDepot` diga que el depósito de un
  puesto está en evacuación, `RouteOrderSystem` deja sus órdenes permanentes en espera CERRADO con
  "SECTOR XX EN EVACUACIÓN: EL DEPÓSITO DEL PUESTO SE SACA A BASE CENTRAL", sin contar el plazo de
  despacho; terminada la saca vuelven a reponer el puesto.

## Órdenes permanentes de ruta (`Orders/`, 0.0.33)
- **Autorización** `unl.orders` (ÓRDENES PERMANENTES): centro de rutas y 15 convoyes cumplidos.
  Hasta 12 órdenes, una por origen, destino y carga.
- **Orden** (`StandingRouteOrder`, `RouteOrderState`, `log.orders`): origen (Base Central o
  depósito operativo), destino (puesto o depósito), carga PALÉS o CISTERNA y disparo:
  - UMBRAL: sale cuando el llenado del destino (contando lo que viene en camino) baja del mínimo
    (40 % por defecto, pasos del 10 % entre 10 % y 90 %). Desde 0.0.87, en un puesto con el sostenimiento en
    marcha el llenado de cada calibre es en días de su consumo vigente (asignación o gasto medido de la
    guarnición, el mayor) sobre 7 días (`RouteOrderSystem.Gauge.CombatDays`); sin sostenimiento, sobre la
    capacidad del depósito.
  - INTERVALO: un servicio cada 1, 2, 3, 4, 6, 8, 12, 24 o 48 h.
  - TIEMPO DE COMBATE (0.0.48, palés a un puesto): sale cuando el tiempo restante de combate del
    sector (`Economy.ISectorEndurance`, contando lo que ya va en camino) baja del mínimo (24 h por
    defecto, pasos de 6 h entre 6 y 72 h). El parte da el tiempo y el calibre que limita. Sin
    seguimiento del frente, o durante su primera hora, dispara por existencias bajo el umbral.
  - Condiciones: riesgo máximo de ida y vuelta (pasos del 5 %, hasta 50 % o sin límite), convoyes
    en marcha a la vez (1–3), SOLO DE DÍA, CON ESCOLTA y reserva de gasóleo del origen (pasos de
    250 L hasta 4000 L; 1000 L por defecto en Base Central).
  - Prioridad: el orden de la lista decide qué orden toma primero las unidades y la carga.
- **Carga según necesidad**: hacia un puesto, la orden de palés compone solo los calibres que el
  puesto consume y en la proporción que le falta (`ConvoyPlanner.ComposePallets` con cupo; desde 0.0.87, palés
  enteros hasta 7 días del consumo vigente de cada calibre, sin pasar del hueco: la producción se reparte entre
  los puestos en lugar de llenar el depósito del primero), y
  añade repuestos sueltos hasta 7 días de consumo (`QuickConvoyCommand.Extras`). Un puesto con
  menos de 1 día de repuestos dispara la orden aunque sus palés estén por encima del mínimo; si
  solo lleva repuestos, sale el vehículo más pequeño que los carga.
- **Despacho** (`RouteOrderSystem`, tras el muelle): evalúa las órdenes por prioridad cada minuto
  y despacha con la orden rápida (con escolta automática según la política de 0.0.31).
  - Si no sale, la orden queda EN ESPERA con el motivo (sin unidades, sin existencias, riesgo,
    noche, depósito cerrado, sin hueco…) y reintenta a los 10 min; tras un despacho espera 20.
    Cada episodio de espera cuenta una sola vez (`log.orders.held`).
  - Destino sin ruta terrestre (puesto aislado o cortado): EN ESPERA por SIN RUTA TERRESTRE antes
    de componer carga, con el itinerario en caché por revisión de la red (0.0.36: sin asignaciones
    en los reintentos mientras dura el aislamiento).
  - Más de 6 h en espera con el destino necesitado: aviso PRIORITARIO de escalado.
  - Orden de intervalo con el destino lleno: SERVICIO OMITIDO y el siguiente al plazo.
- **Mandos**: `CreateRouteOrderCommand`, `ConfigureRouteOrderCommand` (activar, disparo, umbral,
  intervalo, riesgo, en marcha, de día, escolta, reserva, prioridad) y `DeleteRouteOrderCommand`,
  con parte en la red MOVIMIENTOS.
- **Contadores y guardado**: `log.orders.dispatched`, `log.orders.held`; las órdenes, su
  espera, plazo y registro y el sostenimiento de los puestos se guardan y entran en la huella.

## Puente aéreo y lanzamiento de suministros (`Air/`, 0.0.34)
- **Catálogo** (`sectors.json`): cada puesto declara su zona de toma (`landing`: `Helipad`
  HELIPUERTO, `Field` ZONA DE TOMA IMPROVISADA o `None`), su fuego antiaéreo por pasada
  (`airThreat`, 0–0.5) y la precisión de lanzamiento (`dropAccuracy`, 0.3–1). HC y AD tienen
  helipuerto, PN y DF zona improvisada, ZI y CE ninguna. `StatKeys.AirThreat` (`log.air.threat`,
  FUEGO ANTIAÉREO) escala la amenaza; el bono de AD (`log.air.fuel.use` −15 %) ya existía.
- **Autorizaciones**: el helicóptero de carga (`veh.helo`, 2.5 t, 6 posiciones, 220 km/h) llega
  con `unl.fleet.air` y se encarga en el parque (72 h de montaje). `unl.airdrop` (LANZAMIENTO
  DE SUMINISTROS) se concede con el puente aéreo y 3 vuelos cumplidos (`log.air.sorties`).
- **Vuelo** (`AirSortie`, `AirliftState`, `log.air`): un helicóptero por vuelo y hasta 4 vuelos a
  la vez, siempre desde Base Central y en línea recta (`RouteNodeDefinition.StraightKm`), sin
  depender de la red viaria: llega a los puestos aislados por tierra.
  - Fases: CARGA (10 min más la manipulación de la carga), VUELO DE IDA, SOBRE EL PUESTO y
    REGRESO. El consumo es el del tipo por km × (0.7 + 0.3 × fracción de carga) ×
    `log.air.fuel.use`; el desgaste, el del tipo con `fleet.wear`.
  - **Carga según necesidad** (`AirPlanner.Compose`): posición a posición, al artículo del puesto
    con menos días cubiertos (existencias, lo que va por tierra y lo que va por aire) hasta 3
    días de consumo. Palé entero si cabe y falta al menos medio palé; si no, cajas sueltas.
    Gasóleo en bidones por pasos de 100 L sin bajar la reserva de 1000 L de Base Central.
  - **Aterrizaje** (solo con zona de toma): descarga despaletizando en el depósito del puesto
    (×1.5 de tiempo en zona improvisada); los palés vacíos y lo que no cabe vuelven a Base
    Central.
  - **Lanzamiento** (solo con `unl.airdrop`): sin aterrizar, a la mitad de exposición y 3 min
    sobre el puesto; gasta un equipo de lanzamiento por posición. Cada posición cae en la zona
    con la precisión del puesto (de noche, el doble de dispersión; bajo fuego, −25 %); lo
    disperso se pierde. El Alto Mando entrega 24 equipos al autorizarse y repone uno cada 3 h.
- **Fuego antiaéreo** (`AirPlanner.Threat`): amenaza del puesto × riesgo general (`log.risk`) ×
  `log.air.threat`; ×1.5 en zona improvisada, ×0.5 al lanzar, ×0.6 de noche y ×0.8 al alba o
  al ocaso, con tope del 90 %. Un impacto daña el chasis del 8 % al 30 % (menos el blindaje) y
  en un 10 % de los casos lo derriba: baja del parque y pérdida de la carga (parte FLASH). Un
  aterrizaje bajo fuego se aborta y la carga regresa; un lanzamiento mantiene la pasada.
- **Puente automático** (`AirPolicy`): SOLO POR ORDEN; PUESTOS AISLADOS (aislados por tierra con
  menos de 1.5 días cubiertos); o AISLADOS Y EN RESERVA CRÍTICA (además, menos de 1 día sin
  convoy en camino). Evalúa cada 5 min por cobertura creciente, aterriza si hay zona de toma y
  lanza si no, con 60 min entre vuelos al mismo puesto. Un puesto que no puede atenderse queda
  EN ESPERA con el motivo, avisado una sola vez por motivo.
- **Mandos**: `LaunchAirliftCommand` (puesto, ATERRIZAJE o LANZAMIENTO, helicóptero opcional) con
  su negativa razonada (`AirliftResult`: sin zona de toma, sin equipos, sin alcance, cubierto,
  sin existencias…) y `SetAirPolicyCommand`. Partes en la red MOVIMIENTOS con indicativo PUENTE
  AÉREO y, cada 12 h con vuelos, PARTE DEL PUENTE AÉREO.
- **Contadores y guardado**: `log.air.sorties`, `log.air.kg`, `log.air.dropped`,
  `log.air.scattered`, `log.air.hits`, `log.air.aborted`, `log.air.lost`, `log.air.fuel`; los
  vuelos en curso, la política, los equipos y los totales se guardan y entran en la huella. Al
  cargar se descartan los vuelos sin helicóptero asignado y se liberan las asignaciones huérfanas.

## Taller del parque móvil (`Repair/`, 0.0.35)
- **Catálogo** (`vehicles.json`): además de `serviceKm` y `serviceCost` (revisión periódica),
  cada tipo declara `serviceHours` (horas de foso de la revisión), `repairHours` (horas para
  reparar el chasis entero) y `repairCost` (material del chasis entero, escalado por el daño).
  Camión 6×6: revisión de 3 h, 16 h y 24 repuestos más 250 kg de chatarra por chasis completo.
- **Trabajo** (`RepairOps.Plan`): reparación si falta al menos un 1 % de chasis (5 % en las
  entradas automáticas) y revisión si está vencida o, por orden, si no hay daño que reparar
  (revisión anticipada). Minutos de foso = daño × `repairHours` + `serviceHours` (mínimo 10 por
  parte); material = `repairCost` × daño + `serviceCost`, redondeado hacia arriba.
- **Fosos y cola** (`RepairState`, `log.repair`): hasta 12 trabajos; cada foso repara un
  vehículo a la vez (1 de serie, `fleet.repair.bays` hasta 4) al ritmo de `fleet.repair.speed`.
  La unidad en el taller queda EN TALLER y no sale. Un trabajo pasa al foso por orden de cola y
  paga el material al entrar; sin material espera (SIN MATERIAL: FALTAN …, aviso PRIORIDAD único)
  y los fosos pasan al siguiente. El chasis se recupera minuto a minuto; al terminar, la revisión
  deja el intervalo a cero y la unidad vuelve al parque.
- **Política automática** (`RepairPolicy`): SOLO POR ORDEN o reparación por debajo del 40, 60 u
  80 % de chasis (y siempre fuera de servicio), más REVISIONES VENCIDAS automáticas. Evalúa cada
  5 min las unidades en el parque de Base Central por peor chasis y nunca retira la última unidad
  lista de su tipo salvo que esté fuera de servicio.
- **Mandos** (`RepairCommands`): `SendToWorkshopCommand`, `WithdrawFromWorkshopCommand` (en cola,
  sin coste; en el foso conserva el chasis recuperado y pierde el material),
  `PrioritizeRepairCommand` (primer puesto de la cola) y `SetRepairPolicyCommand`, con negativa
  razonada (`RepairResult`). Partes en la red MOVIMIENTOS con indicativo TALLER DEL PARQUE y, cada
  12 h con trabajos, PARTE DEL TALLER DEL PARQUE (PRIORIDAD con unidades fuera de servicio o
  trabajos sin material).
- **Obras** (`upgrades.json`, con `unl.routes`): FOSO DE REPARACIÓN ADICIONAL (+1 foso, 2
  niveles) y UTILLAJE DE TALLER (+25 % de ritmo por nivel, 2 niveles).
- **Contadores y guardado**: `log.repair.jobs`, `log.repair.repairs`, `log.repair.services`,
  `log.repair.restored`; trabajos, fosos, ritmo, política, material consumido y totales se
  guardan y entran en la huella. Al cargar se descartan los trabajos sin unidad en el taller y
  vuelve al parque la unidad EN TALLER sin trabajo.

## Plano de operaciones (`Map/`, 0.0.36)
- **Geometría** (`MapGeometry`, C# puro, sin azar): punto de un nodo (coordenadas de catálogo en
  km), punto de una ruta a una fracción de su trazado y a unos km desde uno de sus extremos.
  Convoy: en Base Central o en el nodo de origen mientras carga, en el puesto mientras descarga y,
  en marcha, sobre su tramo a la fracción `LegKm / km del tramo` desde el nodo de salida, con rumbo
  hacia el nodo siguiente. Vuelo: sobre la recta Base Central–puesto según los km que le quedan
  (`1 − LegKm / DistanceKm` de ida, a la inversa de vuelta) y sobre el puesto mientras opera.
  `Spot(ruta, sal)` sitúa los sucesos de red a una fracción determinista entre 0.2 y 0.8 del
  trazado sin consumir el generador de la partida (la evolución no cambia).
- **Incidencias situadas** (`MapIncidentLog`, `log.map`): cada suceso se anota con número, clase,
  ciclo, punto, ruta o nodo, texto seco y precedencia: AVISTAMIENTO (rutina), BLOQUEO y FIRME
  DAÑADO a su fracción del trazado; EMBOSCADA (INMEDIATO) y AVERÍA (PRIORIDAD) en la posición
  del convoy con su desenlace; IMPACTO ANTIAÉREO (PRIORIDAD), DERRIBO (FLASH) y CARGA DISPERSA
  sobre el puesto; PUESTO AISLADO (INMEDIATO) en el nodo al perder la ruta terrestre. El
  avistamiento que acompaña a una emboscada no se duplica en el plano. Permanencia de 24 h
  (se purgan al registrar) y como mucho 64 en el plano; los totales por clase son de campaña.
- **Contadores y guardado**: `log.map.incidents`; incidencias, numeración y totales por clase se
  guardan y entran en la huella.
- **Presentación** (`LogisticsMapModel`, pestaña MAPA): proyección a escala uniforme con norte
  arriba y barra de 10 km; rutas por banda de riesgo con itinerario elegido, firme dañado, cierre
  del mando, bloqueo, halo de actividad hostil y tráfico; anillo de autonomía de cada puesto
  (sobre 3 días; ámbar bajo 1.5, rojo bajo 0.75) o AISLADO; convoyes con rumbo, regreso y
  detención; vuelos con su recta; incidencias que se desvanecen con la edad. Capas conmutables
  (convoyes, puente aéreo, amenaza e incidencias, sostenimiento), situación general, lista de las
  12 incidencias más recientes y ficha del elemento seleccionado con sus órdenes: convoy de palés
  o de combustible y aterrizaje o lanzamiento al puesto, cerrar o reabrir la ruta y priorizar su
  despeje. El modelo solo lee: el plano no altera la partida.

## Vías secundarias y obras de vías (`Works/`, `Routes/`, 0.0.37)
- **Vías secundarias** (`routes.json`, `"secondary": true`): cinco tramos más que la red
  principal (TRAVESÍA NORTE DIN–DIE, PASO DEL VIADUCTO DF–HC, CAMINO DE LAS GRAVERAS BC–ZI,
  CARRETERA DEL EMBALSE DIE–CE, PISTA DE LAS DUNAS AD–ZI), intransitables hasta que una obra de
  apertura las abre. Sin abrir no cuentan en el tráfico ni en los recuentos de estado, no se
  pueden cerrar y no las usan el planificador, los depósitos (`Served`) ni las distancias de
  sector del catálogo. Sus incidencias se tiran con un generador propio (`log.routes.secondary`):
  abrir una vía no altera la secuencia de la red principal.
- **Estado efectivo de la ruta** (`RouteEdgeState`): `Opened`, firme efectivo `Road` (el
  catálogo no cambia; el afirmado lo sube una clase) y `Fortification` (factor sobre el riesgo
  base). Velocidad, desgaste de convoy, riesgo y planificador usan los valores efectivos. Los
  tres se guardan y entran en la huella; al restaurar, el firme nunca baja del de catálogo.
- **Catálogo de obras** (`roadworks.json`, 13 obras): APERTURA de cada vía secundaria,
  AFIRMADO (pista → carretera → autovía) y PUESTOS DE CONTROL (riesgo base ×0.60–0.65, exigen
  las secciones de escolta). Material, horas de reconocimiento y de obra, obra previa
  (afirmado y puestos de control sobre una vía secundaria exigen su apertura) y autorización.
  `RoadWorkValidator` rechaza aperturas de rutas principales o duplicadas, afirmados de autovía,
  obras duplicadas por clase y ruta, obras previas desconocidas o en ciclo y vías secundarias
  sin apertura.
- **Órdenes** (`RoadWorkCommands`): ORDENAR entrega el material al instante y pone la obra al
  final de la cola (máximo 6); CANCELAR devuelve todo sin empezar y la mitad empezada (lo que no
  cabe en Base Central se pierde y se informa); PRIORIZAR pasa la obra al primer puesto.
- **Ejecución** (`RoadWorksSystem`, orden 14 de la fase logística, por minuto): trabajan las
  secciones de zapadores que no despejan bloqueos (`IdleEngineers`, el despeje tiene precedencia),
  una por obra y por orden de cola. Ritmo día 1, alba y anochecer 0.8, noche 0.5, por
  `log.works.speed`. Retenciones: SIN SECCIÓN, REPLIEGUE tras un ataque, RUTA CORTADA (un
  bloqueo de la propia ruta detiene su afirmado o sus puestos). El reconocimiento puede hallar un
  obstáculo (35 %: firme hundido, puente dañado, restos de vehículos, sembrado de minas) que
  añade un 15–30 % de horas. Cada 10 min, ataque posible (`log.works`, riesgo de la ruta y
  actividad): retroceso de 30–90 min sin bajar del reconocimiento, repliegue de 60 min,
  actividad +0.2 e incidencia ATAQUE A OBRA en el plano. Al terminar, informe con los tiempos
  de los puestos antes y después y los puntos únicos de fallo; parte cada 6 h.
- **Planificador y redundancia**: `RouteVariant` (supuesto de una obra sobre una ruta) entra
  en `RoutePlanner.Plan/Measure/Connected` sin tocar el estado; `RouteRedundancy.WeakPoints`
  lista las rutas cuyo corte aislaría a un puesto hoy conectado (la red principal entera no
  tiene ninguna; aparecen con bloqueos y cierres).
- **Mejoras** (`OBRAS DE VÍAS`, autorización tras 3 despejes de zapadores): SECCIÓN DE ZAPADORES
  ADICIONAL (+1 sección, 2 niveles) y MAQUINARIA DE OBRA PESADA (+25 % de ritmo, 2 niveles).
- **Contadores y guardado**: `log.works.completed/opened/attacks/findings`; cola, avance,
  hallazgos, retenciones y totales se guardan (`log.roadworks`) y entran en la huella.
- **Presentación** (`RoadWorksModel`, panel OBRAS DE VÍAS de LOGÍSTICA): cola, reparto de
  secciones, redundancia con los puntos únicos de fallo, catálogo con ruta, efecto, coste, plazo,
  estado, barra de avance e impacto calculado con el supuesto (tiempos a los puestos y puntos
  cubiertos, o riesgo antes y después) en caché por revisión. En el plano: vía sin abrir en
  punteado tenue, rombo ámbar con el avance de la obra y orden de obra en la ficha de la ruta.

## Salvamento en ruta (`Salvage/`, 0.0.38)
- **Restos en ruta** (`salvage.json`, `SalvageKindDefinition`): una clase por origen.
  CARGA DISPERSA tras una emboscada (chatarra y repuestos más la mitad de la carga perdida en
  unidades enteras, combustible y líquidos en décimas), RESTOS CALCINADOS al despejar un corte
  por convoy calcinado (`RouteNetworkState.WreckCause`), VEHÍCULOS ABANDONADOS al despejar un
  corte por vehículos abandonados (`AbandonedCause`) o localizados por las patrullas de ruta, y
  RESTOS EN LA TRAZA cuando el reconocimiento de una obra halla restos de vehículos. Cada clase
  fija contenido (mínimo y máximo, por `eco.salvage.yield`), probabilidad de trampa explosiva
  (por la amenaza del sector, entre ×0.5 y ×1.5), vida (6–336 h) y saqueo por hora (más rápido
  con actividad hostil, nunca mientras un equipo carga). Los restos quedan en el punto exacto de
  la ruta (`RouteEdgeState.BlockAt` guarda el punto del corte), como mucho 12 a la vez (se
  descarta el más antiguo sin equipo), con incidencia RESTOS EN RUTA en el plano.
- **Patrullas de ruta**: una tirada por hora y vía abierta, no bloqueada y con actividad bajo
  0.35, proporcional a su longitud; sin restos ya registrados en ella.
- **Equipos de recuperación** (`SalvageState`, `RECUPERACIÓN-n`): 1 de dotación, hasta 4 con
  mejoras. Marcha a 40 km/h por la ruta más rápida hasta el extremo más cercano de la ruta de los
  restos y el tramo parcial; espera si un tramo se corta. Carga a 15 kg/min tras 20 min de
  preparación hasta 1.2 t (por `log.salvage.capacity`), primero carga de convoy, después
  repuestos y componentes, combustible y el resto. Al llegar comprueba la trampa: la localiza
  con `log.salvage.eod` (40 % de base; +30 min para desactivarla) o estalla (el sitio pierde la
  mitad, el equipo sufre bajas, se repliega sin carga y queda 12 h fuera de servicio al
  regresar). Cada 10 min, ataque posible (`log.salvage`, riesgo de la ruta, ×1.5 cargando): de
  regreso pierde el 30–60 % de la carga, de ida se repliega el 25 % de las veces; detenido
  20–40 min, actividad +0.15 e incidencia ATAQUE A RECUPERACIÓN. La entrega va a Base Central
  (lo que no cabe se pierde y se informa).
- **Órdenes** (`SalvageCommands`): RECUPERAR (equipo libre, ruta transitable y llegada antes de
  que caduquen), REPLEGAR (invierte la marcha desde la posición actual), DAR DE BAJA (restos sin
  equipo) y POLÍTICA DE SALIDA: MANUAL, CARGA Y RESTOS MAYORES (carga de convoy o 250 kg o más,
  con riesgo máximo 0.15) o TODO RESTO ACCESIBLE, que puntúa kg (×2 con carga) por horas de
  viaje y hace salir a cada equipo libre.
- **Mejoras** (autorización SALVAMENTO EN RUTA tras dos emboscadas): EQUIPO DE RECUPERACIÓN
  ADICIONAL (+1 equipo, 2 niveles), GRÚA DE RECUPERACIÓN PESADA (+50 % de capacidad, 2
  niveles) y SECCIÓN DE DESACTIVACIÓN DE EXPLOSIVOS (+40 % de localización de trampas).
- **Contadores y guardado**: `log.salvage.sites/missions/kg/looted/traps/defused/attacks`;
  restos, equipos (fase, tramos, carga, retenciones), política, totales y recuento por origen se
  guardan (`log.salvage`) y entran en la huella; al restaurar se validan las referencias entre
  restos y equipos.
- **Presentación** (`SalvageModel`, panel SALVAMENTO EN RUTA de LOGÍSTICA): equipos con fase,
  destino o carga y avance; política; restos con origen, situación, contenido, vida restante,
  itinerario, riesgo y trampa posible, con RECUPERAR y DAR DE BAJA; resumen de campaña y por
  origen. En el plano, capa SALVAMENTO con las marcas R (ámbar con carga de convoy) y RC
  (equipos fuera), ficha con RECUPERAR RESTOS o REPLEGAR EQUIPO y recuento en la ficha de ruta.

## Red de radio de tránsito (`Radio/`, 0.0.39)
- **Emplazamientos** (`radio.json`, `RadioSiteDefinition`): una estación fija por nodo (28 km la
  directora de Base Central, 10 km los depósitos intermedios, 12 km los puestos) y tres
  repetidores de campaña sin instalar (CERRO DE LAS SALINAS, TORRE DEL VERTEDERO, ANTENA DE LAS
  DUNAS) con material, horas de instalación y de reparación. Las rutas tienen sombra de radio
  (`radioShadow`: canal, ribera, trinchera ferroviaria…) que reduce el alcance sobre ellas.
- **Cobertura** (`TransitRadio`): señal en un punto = 1 − distancia / alcance del mejor
  emplazamiento en servicio (alcance × `log.radio.range` × (1 − sombra)); EN CONTACTO desde 0.2,
  SEÑAL DÉBIL por debajo (emisión al doble de tiempo), SIN CONTACTO en ≤ 0. Cobertura de la red =
  km abiertos con señal (1 muestra por km); huecos por ruta. Los supuestos del panel (con o sin un
  repetidor) se calculan sin tocar el estado.
- **Partes** (`TransitRadioSystem`, orden 16, cada minuto): cada convoy y equipo de recuperación en
  ruta tiene un seguimiento (`TransitTrack`) con lo que el mando sabe de él (último parte, posición,
  ruta, estado y ETA). Dan parte de SALIDA, PASO por nodo, POSICIÓN según la cadencia (15/30/60
  min), RETRASO (≥ 20 min sobre la ETA del parte anterior), INCIDENCIA (contacto inmediato; corte,
  sin ruta o reparación prioritarios; reanudación) y LLEGADA o FIN DE MISIÓN. En el muelle de
  carga el mando ve la unidad directamente.
- **Enlace**: sin contacto los partes quedan retenidos (máx. 12; cada posición o retraso sustituye
  al anterior de su clase). Al recuperar la señal, parte de ENLACE con la situación actual por
  delante de los diferidos de esa unidad. Sin noticias 90 min: alarma prioritaria; 180 min:
  inmediata, con incidencia SIN NOTICIAS en el plano en la última posición conocida; cesa con
  un parte reciente.
- **Cola y operadores**: cada operador (`log.radio.operators`) cursa un minuto de emisión por
  minuto (parte ordinario 2 min, breve o inmediato 1); orden: enlace antes que sus diferidos,
  precedencia, tráfico al día antes que diferidos, número. Con más de 40 en cola se descarta el
  parte de posición más antiguo. Tráfico reciente (48 mensajes) para el panel.
- **Avisos de amenaza**: RETAGUARDIA avisa a la unidad en contacto de la actividad hostil (≥ 0.25)
  de su tramo actual y el siguiente (inmediato, una vez por ruta). Avisada y con el aviso
  recibido, su probabilidad de contacto en esa ruta se reduce un 30 % (`log.radio.warning`, hasta
  80 %): gancho en `ConvoySystem.Hazards` (`ContactFactor`) y en los ataques de `SalvageSystem`
  (`TeamFactor`). El aviso caduca al dejar la ruta.
- **Repetidores**: INSTALAR entrega el material y pone el trabajo en la cola de las secciones de
  transmisiones (`log.radio.crews`, una sección por trabajo). Instalado, puede caer (0.4 % por
  hora × (1 + 4 × actividad máxima de las rutas que cubre): incidencia REPETIDOR FUERA DE SERVICIO)
  y la sección lo repara. Cada caída o alta informa de la cobertura antes y después.
- **Órdenes** (`TransitRadioCommands`): INSTALAR REPETIDOR, PETICIÓN DE POSICIÓN (prioritaria;
  recibida, la unidad da posición al minuto siguiente; sin enlace, sin acuse de recibo) y
  CADENCIA DE POSICIÓN. Resultados `Invalid`, `Locked`, `NoChange`, `NoMaterial`, `Done`.
- **Autorización y mejoras**: RED DE RADIO DE TRÁNSITO (`unl.transit`: `unl.routes` y 3 convoyes
  completados); TURNO DE OPERADORES DE RADIO (+1 operador, 2 niveles), EQUIPOS DE RADIO DE LARGO
  ALCANCE (+20 % de alcance, 2 niveles) y SECCIÓN DE TRANSMISIONES ADICIONAL (+1 sección).
- **Contadores y guardado**: `log.radio.reports/deferred/warnings/dropped/nonews/relays/outages`;
  emplazamientos, seguimientos (con retenidos y avisos), cola, tráfico, cadencia y totales se
  guardan (`log.radio`) y entran en la huella.
- **Presentación** (`TransitRadioModel`, panel RED DE TRÁNSITO de LOGÍSTICA): unidades con
  contacto, último parte, posición conocida, ETA y retraso, con PEDIR POSICIÓN; tráfico de la red;
  operadores, cola, latencia, cobertura y huecos; cadencia; repetidores con estado, cobertura que
  aportan y INSTALAR. En el plano, capa RADIO con los anillos de alcance (discontinuos sin
  instalar o caídos) y niebla de guerra: sin enlace, convoyes y equipos se sitúan en su última
  posición conocida con «?».

## Cadena de suministro y Jefatura de Logística (`Chain/`, 0.0.40)
- **Cadena** (`SupplyChainState`, `SupplyChainSystem`, orden 24): entra en servicio con el centro de
  convoyes y los puestos dotados. Sigue cada artículo que consumen los puestos (combustible,
  repuestos y las cinco cajas de munición) con cinco lecturas acumuladas (`ChainProbe`: fabricado,
  paletizado, entregado, consumido y no servido), una muestra por hora en un anillo de 25 y
  análisis cada 10 min: caudal diario por eslabón (`ChainStage`: fábrica, muelle, convoy, sector)
  en la ventana de hasta 24 h, demanda de los puestos, existencias en Base Central (sueltas y en
  palés), en depósitos avanzados, en ruta y en los puestos, y cobertura de cada eslabón. El
  eslabón más débil es el de menor caudal frente a la demanda; **crítico** por debajo del 90 % con
  menos de 2 días por delante. Conservación: entregado = consumido + lo que queda en los puestos.
- **Estado logístico** (`LogisticsReadiness`): ROJO con un puesto desabastecido o por debajo de
  medio día de autonomía; ÁMBAR con un puesto por debajo de los días de recuperación, un eslabón
  crítico o puestos sin ruta terrestre; VERDE en otro caso (con histéresis de 0.25 días). Cada
  cambio es un parte (inmediato al pasar a ROJO, prioritario a ÁMBAR) y se cuentan los minutos en
  cada estado.
- **Parte logístico diario** (`DailyLogisticsReport`, los 7 últimos): cada 24 h de cadena, peor
  estado del día, puesto más comprometido y, por artículo, caudales, no servido, servicio y
  existencias. PARTE INMEDIATO (`RequestLogisticsReportCommand`) redacta el balance del día en
  curso sin cerrarlo.
- **Combustible a cargo del Alto Mando**: hasta GASÓLEO PROPIO (`unl.lines.diesel`) el Alto Mando
  repone el combustible de los puestos (la línea no se descuenta y la cadena lo marca A CARGO DEL
  ALTO MANDO). Con el gasóleo propio la carga pasa a Base Central (`OutpostState.FuelCharged`) y el
  Alto Mando entrega la primera cisterna con el depósito lleno (`FleetState.TankerIssued`). El
  consumo de los sectores se rebaja a la décima parte (30–60 L/día por puesto).
- **Reserva de gasóleo**: 200 L por defecto en Base Central (la mitad del depósito inicial de
  400 L), pasos de 50 L hasta 2000 L; el puente aéreo guarda 200 L y carga bidones de 20 L. La
  cisterna parada por la reserva lo dice en el motivo (`RouteOrderSystem.BelowReserve`).
- **Jefatura de Logística** (`LogisticsStaffState`, `LogisticsStaffSystem`, orden 25, ciclo de
  30 min): solo actúa en las competencias delegadas (`StaffDelegation`):
  - **Sostenimiento**: alta de una orden permanente de palés por puesto (y de gasóleo si la línea
    corre a cargo de la base); ajuste de umbral, intervalo y riesgo solo de sus propias órdenes,
    con la autonomía calculada por tipo de orden; baja de la reserva de su cisterna (hasta
    100 L) cuando la reserva la detiene y el puesto se queda corto. Nunca toca las órdenes del
    mando, ni reactiva las suspendidas; el servicio que el mando da de baja queda **vetado** y
    no se repone (delegar de nuevo el sostenimiento levanta los vetos).
  - **Protección**: escolta a los convoyes de riesgo alto con 2 emboscadas en 24 h, puente aéreo a
    puestos aislados y salvamento de la carga perdida (cada política, una vez cada 24 h).
  - **Medios**: política del taller y altas de vehículos cuando las órdenes se rechazan por falta
    de unidades (una cada 12 h).
  - Diario de 16 anotaciones (`StaffEntryKind`: alta, ajuste, política, vehículo, sin efecto,
    delegación, veto). Órdenes `SetStaffDelegationCommand`; resultados `Invalid`, `Locked`,
    `NoChange`, `Done`.
- **Autorización**: JEFATURA DE LOGÍSTICA (`unl.logstaff`: `unl.orders` y 25 convoyes cumplidos).
- **Taller**: sin material para la revisión pero sí para el chasis, el foso aplaza la revisión y
  hace solo la reparación (`RepairState.DeferredServices`); la política automática no mete en el
  foso una unidad en condiciones que solo necesita una revisión sin material.
- **Contadores y guardado**: `log.chain.reports/alerts/red/amber`,
  `log.staff.orders/adjust/policies/vehicles`; cadena (lecturas, anillo horario, partes, estado) y
  Jefatura (delegaciones, órdenes propias, vetos, diario, relojes) se guardan (`log.chain`,
  `log.staff`) y entran en la huella. Los sistemas calientes recorren sus listas con índice (sin
  asignación por ciclo).
- **Presentación** (`SupplyChainModel`, panel CADENA DE SUMINISTRO, primero de LOGÍSTICA): estado
  logístico, reparto de minutos, puesto más comprometido, eslabón crítico y PARTE INMEDIATO; por
  artículo, demanda, caudales, existencias en cadena y barras de cobertura por eslabón; últimos
  partes; Jefatura con DELEGAR/RETIRAR por competencia, vetos del mando, diario y totales.

## Reabastecimiento urgente (`Convoys/UrgentResupply.cs`, 0.0.52)
- `UrgentResupply.Plan(contexto, sector)` recorre las reglas del muelle cuya caja es munición de un
  calibre y que el puesto consume: falta lo que cubre 72 h de gasto (`TargetHours`) menos lo que hay
  en el puesto y lo que ya va en camino (`RouteOrderSystem.Gauge.Incoming`); los palés son el techo
  de lo que falta entre las cajas por palé, sin pasar del hueco del depósito. Cada línea lleva los
  palés de ese calibre que hay en el muelle de Base Central.
- `UrgentResupplyCommand(sector, medio)`: por carretera exige el centro de convoyes y despacha un
  `QuickConvoyCommand` de palés con la cuota del plan por regla y el tope de palés del plan
  (`QuickConvoyCommand.Pallets`, nuevo: 0 deja la carga del centro de convoyes); por aire exige el
  puente aéreo y lanza `AirOps.Launch` con toma si el sector tiene zona de toma y con lanzamiento
  si no. Resultados: `Invalid` (no es un puesto), `Locked`, `SectorLost` (puesto perdido),
  `NoNeed` (cubierto con lo que va en camino), `Rejected` (sin palés en el muelle, sin vehículos o
  sin helicóptero) y `Done`, que deja el parte prioritario `REABASTECIMIENTO URGENTE A XX: ...` en
  el canal de logística y cuenta en `log.urgent.convoys` o `log.urgent.flights`.
- El monitor del frente (Presentación) es quien lo ordena: un botón por tarjeta y medio y el botón
  de convoyes urgentes a todos los sectores con tiempo de combate en BAJO o peor.

## Convoy de cajas sueltas (`Convoys/ConvoyPlanner.cs`, `QuickConvoyCommand`, 0.0.86)
- El centro de control de rutas se concede antes que la paletización (8 cajas y una línea automática). Mientras el
  muelle de expedición sigue sin habilitar, `QuickConvoyCommand` de palés intenta primero los palés que haya y, si no
  carga ninguno, compone con cajas sueltas del polvorín.
- `ConvoyPlanner.LooseDemand(economía, puestos, destino)`: los calibres de munición que consume el puesto de destino
  según sus líneas de consumo; para otros nodos, toda la munición en caja. `ConvoyPlanner.ComposeLoose(...)` reparte
  hasta 24 cajas por palé pedido (`LooseBoxesPerPallet`) entre esos calibres, por turnos y en vehículos de carga
  empaquetada, y devuelve las cajas cargadas (`QuickConvoyCommand.LooseBoxes`). Los añadidos (repuestos) van igual.
- Con cuota de palés (órdenes permanentes, Jefatura de Logística, reabastecimiento urgente) y el muelle sin habilitar,
  las cajas sueltas son las de los calibres de la cuota y cada calibre no pasa de las cajas de sus palés
  (cuota × cajas por palé; parámetro `caps` de `ComposeLoose`). Sin esto, la Jefatura y las órdenes no sacaban nada
  de Base Central, el polvorín se llenaba, las líneas de empaquetado paraban y las cajas que habilitan el muelle no
  llegaban nunca.
- Textos con el muelle sin habilitar: la orden permanente espera por «SIN CAJAS DE LOS CALIBRES QUE CONSUME EL PUESTO
  EN BC»; el reabastecimiento urgente se rechaza con «SIN CAJAS EN EL POLVORÍN DE BASE CENTRAL PARA … (MUELLE DE
  EXPEDICIÓN SIN HABILITAR)» y, cumplido, añade «(CAJAS SUELTAS: MUELLE DE EXPEDICIÓN SIN HABILITAR)».
- Desde 0.0.87 la regla vale también con el muelle habilitado: palé entero si lo hay; si no, cajas sueltas. Las cajas
  que no completan un palé ya no quedan retenidas en Base Central mientras el frente las consume. Con el muelle, la
  orden permanente espera por «SIN PALÉS NI CAJAS DE LOS CALIBRES QUE CONSUME EL PUESTO EN BC», el reabastecimiento
  urgente se rechaza con «SIN PALÉS NI CAJAS DE … EN EL MUELLE DE BASE CENTRAL» y, cumplido con cajas sueltas,
  añade «(CAJAS SUELTAS: SIN PALÉS FORMADOS EN EL MUELLE)».
- Con cuota y sin ninguna caja de sus calibres en el origen (`AnyQuotaBox`), no se compone nada: las órdenes
  permanentes reintentan sin asignar memoria.

## Secciones de depósito (`Economy/Storage`, 0.0.19)
- Un depósito puede reservar una **sección** (fracción de su capacidad, pasos del 5 %) para un
  artículo. La suma de secciones no supera el 90 %: siempre queda un 10 % de zona común.
- Hueco de un artículo con sección = lo que le falte para llenar su sección + lo que su
  prioridad le permita en la zona común (lo que cada artículo excede de su sección ocupa la
  zona común). Sin secciones el cálculo es idéntico al de 0.0.8.
- `SetStorageSectionCommand` redondea, recorta al máximo posible y lo dice en el parte;
  fracción 0 suprime la sección. Las secciones se guardan en `eco.storage` (opcional en
  partidas anteriores) y entran en la huella solo en depósitos que las tienen.
- `StorageMonitorSystem` vigila la zona común de cada depósito seccionado (80 %/100 %, con
  histéresis) y el motivo de bloqueo de puestos y líneas distingue SECCIÓN COMPLETA Y ZONA
  COMÚN de ZONA COMÚN SIN ESPACIO.

## Reglas de arquitectura
- Ensamblado `Retaguardia.Logistics` en C# puro (`noEngineReferences: true`), dependiente de
  Core, Data y Economy. Nunca de Industry, UI ni Unity.
- Sus subsistemas se ejecutan en la fase `SimulationPhase.Logistics`.
- Riesgo en ruta, emboscadas y averías solo con `SimulationContext.GetRandomStream("log.*")`
  (`log.routes` para las incidencias de la red).
- Comunica cambios por el EventBus (`ProductionCompleted` para cada palé) y emite partes en la
  red `LogChannel.Logistics`.
- Se instala mediante `LogisticsModule`, registrado en `GameComposition` tras la industria.
