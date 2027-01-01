# Módulo DATOS (`Retaguardia.Data`)

**Estado:** operativo desde 0.0.3.

## Responsabilidad
Definiciones estáticas e inmutables de diseño: artículos (recursos, subcomponentes,
munición suelta, cajas de suministro), calibres, vehículos, sectores y mejoras. En
versiones posteriores: recetas, máquinas, red de rutas, escuadras, amenazas, doctrina.

## Reglas
- **JSON como fuente única de verdad** en `Assets/_Project/Resources/Retaguardia/Catalog/`.
  Se eligió JSON frente a ScriptableObjects porque el catálogo debe cargarse igual en
  Unity, en pruebas y en la simulación sin cabeza, ser legible en revisiones de código y
  validarse sin Editor. Unity lo lee como `TextAsset` vía `Resources`.
- Claves estables con prefijo de familia (`res.`, `cmp.`, `ammo.`, `box.`, `plt.`, `prov.`,
  `cal.`, `veh.`, `sec.`, `upg.`, `node.`, `rt.`). La lógica solo referencia claves de `ItemKeys` y `StatKeys`.
- Desde 0.0.19 cada artículo declara las posiciones de palé que ocupa (`positions`, 1 por
  defecto) para depósitos medidos en posiciones (muelle de expedición). Los palés de carga
  (`plt.*`, categoría `Cargo`) solo salen de recetas de muelle que montan una sola clase de
  caja cerrada sobre un palé vacío; el cargador rechaza líneas con puesto `Dock`.
- Desde 0.0.21 cada tipo de línea declara su prefijo de estadísticas (`stats`, p. ej.
  `ind.press`) y `plants.json` define una planta por tipo con curva de nivel (`baseHours`,
  `growth`) e hitos ascendentes (nivel, nombre, minutos de obra, coste, efectos y recetas).
  El cargador exige una planta por tipo de línea, efectos solo sobre estadísticas del prefijo
  de su línea y recetas de la misma estación que no sean la de serie ni estén ya ligadas a
  otra reforma; marca esas recetas con `RequiredPlant` y `RequiredPlantLevel`.
- Desde 0.0.22 `motorpool.json` define los servicios del parque móvil
  (`MotorPoolDutyDefinition`: vehículo, kilómetros por salida, servicio `Ration`/`Casings` y
  autorización; litros por salida = km × consumo del vehículo). El cargador exige un vehículo
  que gaste gasóleo, un viaje que quepa en su depósito y un servicio por tipo. Nueva clase de
  almacén `Fuel` (parque de combustibles: gasóleo y crudo de recuperación `res.crude`) y
  estación `Distillery` (refinería de diésel).
- Desde 0.0.23 `power.json` admite `serviceHours`, `serviceMinutes` y `serviceCost` (revisión
  de los grupos construibles por horas de marcha) y `vehicles.json` `serviceKm` y `serviceCost`.
  El cargador exige material cuando hay intervalo (y viceversa), parada solo con intervalo y
  ninguna revisión en fuentes fijas. Nuevos componentes `cmp.bearing` (rodamientos) y
  `cmp.filter` (kits de filtros), estación `Workshop` (taller de fabricación) y claves
  `ItemKeys.Bearings` / `ItemKeys.Filters`.
- Desde 0.0.26 `routenodes.json` (`RouteNodeDefinition`: indicativo, función `Base`/`Depot`/
  `Outpost`, sector servido, coordenadas en km respecto a Base Central) y `routes.json`
  (`RouteDefinition`: extremos, km por carretera, clase de vía `Highway`/`Road`/`Track` y
  riesgo base por tránsito) forman el mapa táctico. `RouteCatalogValidator` exige una base en
  el origen, un puesto por sector con su indicativo, tramos sin repetir, plano coherente con
  las distancias, red conexa y ruta mínima a cada puesto igual a `distanceKm` del sector.
  Prefijos `node.` y `rt.`; nueva estadística `log.engineers`.
- Desde 0.0.27 `vehicles.json` añade `code` (tres letras mayúsculas, único: indicativo de
  unidad), `issue` (dotación inicial del parque móvil) y `unlock` (autorización del alta del
  tipo, obligatoria si y solo si `availableAtStart` es falso; la dotación solo admite tipos
  disponibles desde el inicio). Nuevas estadísticas `fleet.capacity`, `fleet.bays` y
  `fleet.pump`.
- Desde 0.0.29 `cargo.json` (`CargoDefinition`, prefijo `crg.`) define los embalajes de
  convoy por artículo (`item`) o por categoría (`category`), nunca ambos: unidades por posición,
  minutos por unidad, tara por unidad, paso de las órdenes, `liquid` (admite cisterna a granel) y
  unidad de los textos de mando (`unit`, `unitOne`). El cargador exige una regla por artículo y
  por categoría, categorías con artículos, carga líquida solo por artículo de parque de
  combustibles o líquido, y posiciones y paso enteros en las cargas por unidades.
- Desde 0.0.30 `StatKeys.LogisticsBreakdown` (`log.breakdown`, AVERÍAS EN RUTA) escala la
  probabilidad de avería de los convoyes; `fleet.wear` multiplica el desgaste de chasis en marcha.
- Desde 0.0.31 `vehicles.json` admite `escort` (`EscortProfile`: `firepower`, `ammo` de
  categoría suministro, `loadout` y `boxesPerContact` ≤ `loadout`) y la carga `None`; el
  cargador exige carga útil y posiciones en los vehículos de carga, perfil de escolta y cero
  carga en los de carga `None`, rol `Escort` si y solo si es de escolta sin carga, y ninguna
  aeronave con armamento de escolta. Nueva estadística `StatKeys.EscortFirepower`
  (`log.escort.fire`, POTENCIA DE FUEGO DE ESCOLTA) y autorización `unl.fleet.escort`.
- Desde 0.0.32 `depots.json` (`DepotDefinition`, prefijo `dep.`) define los depósitos
  avanzados: nudo (`node`, de tipo depósito y con un solo depósito), factores de capacidad
  (`palletFactor`, `supplyFactor`, `fuelFactor`, `partsFactor`), guarnición, surtidor, material
  (`cost`), plazo (`buildHours`), autorización y orden. El cargador exige material, capacidad de
  gasóleo y de palés o cajas y una autorización conocida. `GameCatalog.DepotAt(nudo)` y la
  autorización `unl.depots`.
- Desde 0.0.33 `sectors.json` admite `upkeep` (`SectorDefinition.Upkeep`): consumo diario del
  puesto avanzado del sector en cajas de suministro, combustible y repuestos. El cargador rechaza
  artículos no almacenables en un puesto, artículos repetidos y consumos nulos o negativos (sobre
  el JSON crudo, antes de que `ItemBundle` funda o descarte las líneas). Nueva estadística
  `StatKeys.OutpostUpkeep` (`log.upkeep`, CONSUMO DE LOS PUESTOS) y autorización `unl.orders`
  (ÓRDENES PERMANENTES: `unl.routes` y `log.convoys.completed` ≥ 15).
- Desde 0.0.34 cada sector de `sectors.json` declara la zona de toma de su puesto (`landing`:
  `None`, `Field` o `Helipad`; `SectorDefinition.Landing`, enum `LandingZone`), el fuego
  antiaéreo por pasada (`airThreat`, 0–0.5, por defecto 0.05) y la precisión de lanzamiento
  (`dropAccuracy`, 0.3–1, por defecto 0.85). Nueva estadística `StatKeys.AirThreat`
  (`log.air.threat`, FUEGO ANTIAÉREO) y autorización `unl.airdrop` (LANZAMIENTO DE SUMINISTROS:
  `unl.fleet.air` y `log.air.sorties` ≥ 3).
- Desde 0.0.35 cada tipo de `vehicles.json` declara `serviceHours` (horas de foso de la
  revisión, obligatorias si el tipo tiene `serviceKm`), `repairHours` (horas para reparar el
  chasis entero, 0.5–1000) y `repairCost` (material del chasis entero, no vacío). Nuevas
  estadísticas `StatKeys.FleetRepairBays` (`fleet.repair.bays`, FOSOS DE REPARACIÓN) y
  `StatKeys.FleetRepairSpeed` (`fleet.repair.speed`, RITMO DEL TALLER DEL PARQUE) y obras
  `upg.fleet.repair` (FOSO DE REPARACIÓN ADICIONAL) y `upg.fleet.tools` (UTILLAJE DE TALLER),
  ambas con `unl.routes`.
- Desde 0.0.37 `routes.json` admite `secondary` (`RouteDefinition.Secondary`): vía secundaria
  que nace sin abrir; las comprobaciones de distancia y alcance desde Base Central usan solo la
  red principal (`GameCatalog.MainRoutes`). `roadworks.json` (`RoadWorkDefinition`, prefijo
  `rw.`, enum `RoadWorkKind`: `Open`, `Pave`, `Fortify`) define las obras de vías: ruta,
  material (`cost`), horas de reconocimiento (`reconHours`) y de obra (`buildHours`), factor de
  riesgo de los puestos de control (`riskFactor`, 0.3–0.95), obra previa (`requires`),
  autorización y orden. `RoadWorkValidator` exige una apertura por vía secundaria y solo sobre
  ellas, un afirmado (nunca sobre autovía) y unos puestos de control por ruta como mucho, obras
  previas conocidas y sin ciclos, la apertura en la cadena de toda obra sobre una vía
  secundaria, material y autorización conocida. `RoadClasses.Improved` da la clase siguiente
  de firme. Nueva estadística `StatKeys.RoadWorksSpeed` (`log.works.speed`, RITMO DE OBRAS DE
  VÍAS), autorización `unl.roadworks` (OBRAS DE VÍAS: `unl.routes` y `log.routes.cleared` ≥ 3)
  y obras `upg.roads.sappers` y `upg.roads.plant`.
- Desde 0.0.44 `infected.json` (`InfectedDefinition`, prefijo `inf.`, enum `InfectedKind`:
  `Walker`, `Runner`, `Mass`, `Armored`) define las clases de infectados: nombre, sustantivo del
  parte, tamaño, detección, evasión, blindaje, desgaste, letalidad y si forman grupos compactos.
  `threat.json` (`ThreatStageDefinition`, prefijo `thr.`) define las fases de la amenaza: día de
  inicio, multiplicador de contactos, composición (`ThreatMixEntry`), picos (`peakEvery`,
  `peakFactor`, `peakHours`) y hordas (`hordeEvery`, `hordeSize`, `hordeWaves`). `ThreatValidator`
  exige clases sin repetir con la de caminantes, una primera fase desde el día 0, días crecientes,
  contactos no decrecientes, composición no vacía sin clases repetidas, picos que no reduzcan los
  contactos, hordas con tamaño y oleadas que no desaparezcan en fases posteriores. Cada escuadra de
  `squads.json` lleva `armorFire`. `GameCatalog` añade `Infected`, `ThreatStages`, `StageForDay` e
  `InfectedOf`. Nueva estadística `combat.warning` (HORAS DE PREAVISO DE PICOS Y HORDAS) y mejora
  `upg.front.listening` (PUESTOS DE ESCUCHA AVANZADOS, dos niveles).
- Desde 0.0.45 cada escuadra de `squads.json` lleva el bloque `ammo`: dotación a mano (`load`),
  ráfaga (`burst`), fuego de posición por hora (`watch`), arma personal (`sidearm`, calibre, con
  `sideLoad` y `sideBurst`), fuego sin munición del arma principal (`dryFire`) y `heavyOnly` (solo
  contra masas y acorazados). `SquadDefinition` añade `AmmoLoad`, `Burst`, `WatchRounds`,
  `DryFire`, `HeavyOnly`, `Sidearm`, `SideLoad` y `SideBurst`. `SquadValidator` exige una dotación
  que alcance para una ráfaga (también la del arma personal), un arma personal de calibre distinto
  del principal, `dryFire` solo con arma personal y `heavyOnly` solo en el equipo contracarro.
- Desde 0.0.46 `integrity.json` (`IntegrityFactorDefinition`, prefijo `int.`, `IntegrityFactor`
  `Solidity`/`Positions`/`Manning`/`Ammunition`/`Supply`) da los cinco factores del índice de
  integridad con su peso y su referencia, y `sectorstatus.json` (`SectorStatusDefinition`, prefijo
  `sts.`, `SectorStatus` `Green`/`Amber`/`Red`/`Fallen`) los estados: suelo del índice, margen de
  vuelta, recuperación del control por hora, pérdida por infectado infiltrado y tope por infiltración,
  precedencia del parte y, en el estado CAÍDO, bajas del repliegue (`routLoss`), pérdida de control
  sin nadie en posición (`abandonPerHour`), presión sobre cada vecino (`pressure`) y peso de los
  accesos de flanco (`flank`). `SectorStatusValidator` exige los cinco factores sin repetir con pesos
  que sumen 1, los cuatro estados, suelos que bajen de verde a rojo con el rojo desde 0, márgenes en
  verde y ámbar que no solapen el suelo superior, recuperación y pérdida monótonas, un tope por
  infiltración por debajo de 100 y una caída de precedencia inmediata o flash. `GameCatalog` añade
  `IntegrityFactors`, `SectorStatuses` y `StatusOf`.
- Desde 0.0.47 el estado CAÍDO de `sectorstatus.json` lleva la ocupación (`infestStart`,
  `infestPerHour`, `infestCap`, por nivel de amenaza del sector) y `recovery.json`
  (`RecoveryPlanDefinition`, prefijo `rcv.`) los planes de recaptura: escuadras mínimas y máximas,
  horas de alistamiento y de asalto, infectados por punto de potencia (`power`), coste del plan,
  parte de la dotación que gasta el asalto (`ammoShare`), bajas con éxito y rechazado, dispersión de
  la fortuna del combate (`spread`), control con que vuelve el sector, consolidación (horas y puntos
  por hora), contención de las infiltraciones al consolidar (`shield`), acondicionamiento de las
  ruinas (`restore`), infestación batida al ser rechazado (`repulse`, `maxRepulse`) y autorización.
  `RecoveryValidator` exige la ocupación del estado caído con un tope no menor que la inicial, mínimas
  no mayores que las máximas, un rechazo más costoso que un éxito, control por debajo de 100,
  consolidación con horas y ritmo o ninguno, contención solo con consolidación, rechazo en (0, 1),
  autorizaciones conocidas y costes sin artículos repetidos. `GameCatalog` añade `RecoveryPlans`.
- Desde 0.0.48 `endurance.json` (`EnduranceLevelDefinition`, prefijo `trc.`) define los niveles del
  tiempo restante de combate: nivel (`Sustained`, `Tight`, `Low`, `Critical`, `Exhausted`), suelo en
  horas, margen de vuelta (`marginHours`), precedencia del parte al empeorar, orden y descripción.
  `EnduranceValidator` exige los cinco niveles sin repetir, el peor desde 0 h, suelos que bajen de
  nivel a nivel, márgenes en los niveles mejores que no lleven la vuelta por encima del suelo del
  nivel superior y precedencias que no bajen al empeorar. `GameCatalog` añade `EnduranceLevels`.
- Desde 0.0.50 `fatigue.json` (`FatigueLevelDefinition`, prefijo `fat.`) define los cinco niveles
  de fatiga de las escuadras (`FatigueLevel`: `Rested`, `Fit`, `Tired`, `Exhausted`, `Spent`):
  nombre, suelo en puntos, margen de vuelta al mejorar, factor de fuego, de consumo de munición y
  de riesgo de bajas en contacto, probabilidad por hora de caída por agotamiento (`collapse`),
  precedencia del parte al empeorar, orden y descripción. `FatigueValidator` exige los cinco niveles
  sin repetir, el mejor desde 0 y sin efectos, suelos crecientes con el peor por debajo de 100,
  margen positivo en los niveles peores que no lleve la vuelta por debajo del suelo del nivel
  anterior, efectos y caídas que no mejoren al empeorar y precedencias que no bajen.
  `GameCatalog` añade `FatigueLevels` y `FatigueOf(FatigueLevel)`.
- Desde 0.0.51 `holdgrades.json` (`HoldGradeDefinition`, prefijo `hld.`) define los tres grados de
  un sector sostenido (`HoldGrade`: `Initial`, `Established`, `Consolidated`) con las horas
  sostenido desde las que rigen, el factor de la bonificación, la precedencia del parte, orden y
  descripción; `exploitation.json` (`ExploitationDefinition`, prefijo `exp.`) los tres niveles de
  explotación (`ExploitationLevel`: `Restricted`, `Normal`, `Intensive`) con el factor de la
  bonificación, la atracción de infectados y el peor estado en que rige (`worstStatus`).
  `sectorstatus.json` añade `hold` (fracción de la bonificación en cada estado) y `sectors.json`
  añade `output` (producción por hora del sector sostenido a Base Central, `SectorDefinition.HeldOutput`).
- Desde 0.0.52 `threatbands.json` (`ThreatBandDefinition`, prefijo `thb.`) define los cinco escalones
  de amenaza del monitor del frente (`ThreatBand`: `Low`, `Moderate`, `High`, `Severe`, `Horde`) con
  los contactos por hora desde los que rigen (`perHour`), orden y descripción. `MonitorValidator`
  exige un escalón por clase, el más bajo desde 0 y umbrales estrictamente crecientes de BAJA a MUY
  ALTA (HORDA no tiene umbral: la marca la horda anunciada). `GameCatalog` añade `ThreatBands` y
  `BandOf(ThreatBand)`.
- Desde 0.0.57 `experience.json` (`ExperienceDefinition`, prefijo `exp.`) define la veteranía del
  personal de retaguardia: cuatro grados (`Grade`: días de oficio desde los que rigen, rendimiento
  por cabeza y riesgo de accidente al día, que baja dentro del grado hasta el del siguiente), la
  instrucción intensiva (`Instruction`: aprendizaje, coste para los instructores, factor de
  accidentes e instructores por cada tres bisoños), los accidentes de servicio (`Accidents`: horas
  de enfermería, parte de evacuados y efecto del hambre) y el servicio (`Service`: experiencia de la
  dotación inicial, de los titulares trasladados, su demora y cupo, y la parte que conserva un
  reconvertido). Cada oficio de `trades.json` añade su `proficiency`: factores que valen `atZero`
  con todos bisoños, 1 con todos titulares y `atMax` con todos decanos. `RearPersonnelValidator`
  exige cuatro grados con días y rendimientos que suben, el primero desde 0, el titular a 1 y sin
  accidentes, riesgos que no suben, horas de enfermería ordenadas, una dotación inicial y unos
  traslados dentro del grado de titular, y que la pericia pase por 1 sin repetir estadísticas de
  los efectos. `GameCatalog` expone `GradeOf`, `GradeFor`, `GradeEfficiency`, `AccidentRate`,
  `Instruction`, `Accidents` y `Service`.
- Desde 0.0.58 `morale.json` (`MoraleDefinition`, prefijo `mor.`) define la moral operativa: cinco
  niveles (`Level`: umbral, margen de histéresis y efectos en fuego, riesgo de bajas, rendimiento,
  accidentes y aprendizaje), la moral de las escuadras (`Front`: arranque, base, ritmos de subida y
  bajada, vida media de golpes y alivios, topes, golpes por muerto, herido y compañero, alivio por
  horda rechazada, puntos por nivel de fatiga y por estado de la munición, mando accidental o
  ausente y autonomía del puesto), la de la retaguardia (`Rear`: puntos por estado de ración y por
  orden de racionamiento, accidente, evacuado, muerto del frente, sector caído y recapturado,
  plantilla incompleta y su tope) y el rancho caliente al frente (`Mess`: ración por hombre, minuto
  del día, horas de efecto y puntos). `rationing.json` añade la cuarta orden, RACIÓN EXTRAORDINARIA
  (nivel 3, 125 % de la ración). `MoraleValidator` exige los cinco niveles con umbrales que suben,
  el peor desde 0, FIRME neutro, márgenes que no bajan del umbral anterior y efectos que no
  empeoran al mejorar; una entrada de cada clase con ritmos positivos, tantos puntos como niveles de
  fatiga, estados de munición, estados de ración y órdenes de racionamiento, castigos que no se
  suavizan al empeorar y rancho con ración, horas y puntos positivos. `GameCatalog` añade
  `HasMorale`, `MoraleOf(MoraleLevel)`, `MoraleLevelFor(valor, nivel actual)`, `FrontMorale`,
  `RearMorale`, `Mess` y `ExtraRationOrder`.
- Desde 0.0.60 `prestige.json` (`PrestigeDefinition`, prefijo `prs.`) define el repliegue
  estratégico (`Regroup`: ítem que gana la valoración y se conserva, jornadas y valoración mínimas,
  plazo de confirmación, minuto del parte, tope de expedientes que cuentan para la bonificación,
  campañas que guarda la hoja de servicios y efectos por expediente con su texto de parte) y los
  méritos de la valoración (`Merit`: contador de la campaña, unidad, curva `Linear` o `Root`, peso
  negativo para los deméritos, tope y leyenda). `PrestigeValidator` exige un solo repliegue con un
  ítem que tenga `persistsOnRegroup`, al menos una jornada y un expediente de mínimo, plazo de al
  menos 10 minutos, efectos, y méritos con contador propio, unidad positiva, peso no nulo y tope,
  alguno de peso positivo. `GameCatalog` expone `Prestige`, `Regroup`, `Merits` y `HasPrestige`.
  Desde 0.0.88 el repliegue lleva `culmination`: caída en expedientes bajo el máximo de la campaña que
  marca el punto culminante con el repliegue autorizado (1 en el catálogo; 0 lo desactiva).
- Desde 0.0.61 `doctrine.json` (`DoctrineDefinition`, prefijo `doc.`) define la Oficina de Doctrina
  (`Office`: oficiales, tope, horas por oficial y hora, minuto del parte y artículo que se ingresa al
  codificar), las ramas (`Branch`: nombre y abreviatura) y los expedientes (`Document`: rama,
  signatura, escalón, horas de redacción, expedientes de doctrina que ingresa, requisitos, pruebas de
  la campaña con contador, cifra y leyenda, normas como modificadores con su texto de parte y tesis).
  `DoctrineValidator` exige una sola oficina con al menos un oficial y un artículo que tenga
  `persistsOnRegroup`, ramas conocidas, signaturas únicas, horas positivas, normas, tesis y pruebas en
  todo expediente, y requisitos de la misma rama y de escalón inferior (ninguno en el primero).
  `GameCatalog` expone `Doctrine`, `DoctrineOffice`, `DoctrineBranches`, `DoctrineDocuments` y
  `HasDoctrine`. La pestaña se autoriza con `unl.tab.doctrine` (`unlocks.json`, dos jornadas cerradas).
- Desde 0.0.62 `tree.json` (`DoctrineTreeDefinition`, prefijo `tre.`) define el árbol permanente de
  doctrina: la junta (`Board`: artículo que se invierte), las ramas (`Branch`: nombre y abreviatura) y
  las normas (`Node`: rama, rangos, coste del primer rango y crecimiento por rango, requisitos
  `{node, rank}`, efectos por rango con su leyenda, acopio por rango que se entrega al abrir cada
  campaña y autorizaciones desde el primer minuto). `DoctrineTreeValidator` exige una sola junta con un
  artículo que tenga `persistsOnRegroup`, ramas conocidas, de 1 a 5 rangos, coste de al menos un
  artículo que no baje con el rango, algún efecto, acopio o autorización, leyenda si hay efectos, un
  solo rango si hay autorizaciones, artículos y autorizaciones conocidos y requisitos de la misma rama,
  anteriores en el árbol y con un rango que exista. `GameCatalog` expone `Tree`, `TreeBoard`,
  `TreeBranches`, `TreeNodes` y `HasTree`.
- Desde 0.0.63 `cadre.json` (`CadreDefinition`, prefijo `cad.`) define el cuadro de veteranos que pasa
  con el repliegue: un cuadro del frente (`Front`) y uno de retaguardia (`Rear`) con nombre y
  abreviatura, plazas, plazas por oficio (solo retaguardia), mínimo (experiencia o días en el oficio),
  parte de la experiencia que se conserva, instrucción que se suma y tope. `CadreValidator` exige un
  solo cuadro de cada clase, de 1 a 24 plazas, plazas por oficio entre 1 y las del cuadro, conservación
  mayor que 0 y hasta 1, mínimo e instrucción no negativos y tope no inferior al mínimo. `GameCatalog`
  expone `Cadres`, `CadreFront`, `CadreRear` y `HasCadre`.
- Desde 0.0.64 `honours.json` (`HonourDefinition`, prefijo `hon.`) define la Junta de Recompensas
  (`Board`: artículo del archivo, minuto de la junta, topes de moral por escuadra y retaguardia y asientos
  del libro de honor), las condecoraciones (`Medal`: abreviatura, a quién se conceden, hecho, umbral,
  cupo por campaña, moral y orden de precedencia; la de herido es por derecho y sin cupo) y los hitos
  (`Milestone`: contador, leyenda, alcance de servicio o de campaña, grados con su cifra y su ingreso,
  efectos por grado y, solo en los de campaña, una condición sobre otro contador con su máximo).
  `HonoursValidator` exige una sola junta con artículo conocido que se conserve en el repliegue,
  abreviaturas y hechos sin repetir, hecho acorde con quién lo recibe, cupo solo fuera de las de derecho,
  de 1 a 5 grados crecientes (uno en los de campaña) e ingresos y moral no negativos. `GameCatalog`
  expone `Honours`, `HonoursBoard`, `Medals`, `Milestones` y `HasHonours`.
- Desde 0.0.65 `executive.json` (`ExecutiveOrderDefinition`, prefijo `exo.`) define el Gabinete del Mando
  (`Cabinet`: plazas de orden simultánea) y las órdenes ejecutivas (`Order`: abreviatura, rama, grupo de
  exclusión, autorización del Alto Mando, vigencia de 30 min a 7 días, enfriamiento de hasta 14 días,
  secuela, coste, mantenimiento por hora, efectos, efectos de la secuela y sus leyendas).
  `ExecutiveValidator` exige un solo gabinete de 1 a 6 plazas, abreviaturas sin repetir, efectos y
  leyenda en cada orden, secuela con duración y efectos a la vez y no más larga que el enfriamiento,
  leyenda de la secuela, autorización conocida y grupos de 2 a 3 órdenes. `GameCatalog` expone
  `Executive`, `ExecutiveCabinet`, `ExecutiveOrders` y `HasExecutive`. `upgrades.json` añade la OFICINA
  DE ENLACE DEL GABINETE (`upg.command.cabinet`, dos niveles: plaza +1 y enfriamiento −10 % por nivel).
- Desde 0.0.66 `incidents.json` (`IncidentDefinition`, prefijo `inc.`) define el Centro de Operaciones
  Tácticas (`Board`: horas de calma, media de horas entre incidentes, separación mínima e incidentes
  abiertos a la vez) y las clases de incidente (`Incident`: abreviatura, rama, autorización, peso en el
  sorteo, horas de enfriamiento, plazo en minutos, condición de existencias `requireItem`/`requireAmount`,
  parte del puesto, opciones y la opción `default` que se aplica al vencer el plazo). Cada opción lleva
  rótulo, coste, probabilidad de éxito `chance` y sus consecuencias `success` y `failure`: texto del
  parte, material recuperado `gain`, partes perdidas `losses` ({item, share}), efectos con sus horas y su
  leyenda y hombres a enfermería con sus horas. `IncidentValidator` exige un solo centro de 1 a 4
  abiertos con la separación no mayor que la media, abreviaturas sin repetir, parte, de 2 a 3 opciones con
  rótulo propio, opción sin orden existente y sin coste, fracaso solo con probabilidad menor que 1 y al
  revés, efectos con horas y leyenda, enfermería con horas, partes perdidas entre 0 y 1 y autorización
  conocida. `GameCatalog` expone `Incidents`, `IncidentBoard`, `IncidentKinds` y `HasIncidents`.
- Desde 0.0.67 `recon.json` (`ReconDefinition`, prefijo `rcn.`) define la Sección de Reconocimiento
  (`Section`: equipos de plantilla, hombres por equipo, mínimo para salir, horas de herido y de relevo,
  horas de vigencia de la información, horas de preaviso de horda y mejora de vigilancia con la
  información al máximo, hora del parte diario y umbral del plan) y sus misiones (`Mission`: abreviatura,
  autorización, horas, coste, calidad, alcance `Sector`/`Wide`/`All` con la parte `spill` para los
  vecinos, riesgo de contacto por hora, bajas mínimas y máximas, letalidad, si lleva equipo, ventana de
  salida `Day`/`Night`/`Any`, si descubre hordas `detect`, observación continua y enfriamiento).
  `ReconValidator` exige una sola sección de 1 a 6 equipos con el mínimo entre 1 y los hombres,
  abreviaturas sin repetir, todo el frente sin equipo, `spill` solo y siempre en el alcance amplio,
  riesgo solo con equipo y con bajas posibles, enfriamiento en la misión sin equipo, observación continua
  de al menos 2 h y autorización conocida. `GameCatalog` expone `Recon`, `ReconSection`, `ReconMissions`
  y `HasRecon`. `upgrades.json` añade EQUIPOS DE RECONOCIMIENTO ADICIONALES (`upg.front.recon`, dos
  niveles, `combat.recon.teams` +1) y `StatKeys` las claves por sector `combat.warning.<sector>` y
  `combat.watch.<sector>`.
- Desde 0.0.68 `board.json` (`DoctrineBoardDefinition`, prefijo `dbd.`) define el cuadro de mando
  doctrinal: `Board` (hora del parte, días de serie, cambios que se guardan y umbral de cambio sobre el
  objetivo), `Area` (abreviatura y ramas de doctrina y del árbol que le sirven), `Origin` (prefijo de
  fuente de modificadores, abreviatura y nivel `Permanent`/`Campaign`/`Transient`) e `Indicator`
  (estadística, área, sentido `Higher`/`Lower`, escala `Factor`/`Additive` con su unidad, objetivo de
  ganancia, peso y orden). `DoctrineBoardValidator` exige un solo cuadro con al menos 2 días de serie,
  abreviaturas de área y origen sin repetir, ramas conocidas y que sirvan a una sola área, prefijos sin
  repetir y exactamente un origen de prefijo vacío, que además ha de ser transitorio; estadísticas sin
  repetir, área conocida, objetivo y peso positivos, unidad en los aditivos y ningún área sin
  indicadores. `GameCatalog` expone `Board`, `BoardDefinition`, `BoardAreas`, `BoardOrigins`,
  `BoardIndicators` y `HasBoard`.
- Desde 0.0.69 `contracts.json` (`ContractDefinition`, prefijo `hcc.`) define los contratos del Alto
  Mando: un `Office` (jornada de inicio, minuto del pliego, ofertas de base, plazas, crédito inicial,
  escalones de crédito, pivote, recompensa por punto de crédito y su tope) y los `Contract` (rama
  `Industry`/`Logistics`/`Front`/`Rear`, objetivo `Reach`/`Limit`/`Deliver` con su contador o su ítem,
  rótulo, cantidad, crecimiento por jornada con tope, horas de plazo, autorización, jornada mínima,
  peso del sorteo, recompensa en Base Central, crédito que suma y que resta, medidas al cumplir y al
  incumplir con sus horas y leyenda, y enfriamiento). `ContractValidator` exige un solo enlace con 1 a
  4 plazas, ofertas más escalones hasta 6, crédito inicial de 0 a 100, escalones crecientes y tope de
  recompensa no menor que 1; en cada contrato, abreviatura sin repetir y rótulo, ítem y sin contador en
  las entregas, contador y sin ítem en cifras y límites, cantidades positivas, límites sin crecimiento,
  recompensa o medidas, crédito y penalización positivos, horas y leyenda en las medidas y autorización
  conocida; y contratos bastantes para el pliego más lleno con las plazas ocupadas. `GameCatalog`
  expone `Contracts`, `ContractOffice`, `ContractList` y `HasContracts`. `prestige.json` suma los méritos
  `prs.merit.contracts` y `prs.merit.breaches`, y `board.json` el origen `hcc:`.
- Desde 0.0.70 `staff.json` (`StaffDefinition`, prefijo `stf.`) define la Jefatura de Estado Mayor: un
  `Office` (minuto del parte, minuto de revisión en la hora, horas de espera tras una denegación, margen
  de los contratos de cifra, razón de la asesoría de repliegue y días de la serie de valoración) y una
  `Delegation` por competencia (`Research`/`Doctrine`/`Contracts`/`Regroup`) con nombre, abreviatura,
  delegada de inicio, orden y descripción. `StaffValidator` exige una sola Jefatura con horas de espera
  positivas, margen no menor que 1, razón de 0 a 1, serie de al menos 2 días y la revisión fuera del
  minuto del parte; competencias sin repetir, con abreviatura sin repetir y descripción, y las cuatro
  presentes. `GameCatalog` expone `Staff`, `StaffOffice`, `StaffDelegations` y `HasStaff`.
- Desde 0.0.71 `settings.json` (`SettingDefinition`, prefijo `set.`) define los ajustes de mando de la
  consola: sección (`Audio`/`Display`/`Radio`/`Campaign`/`Keys`), clase (`Toggle`, `Range` con mínimo,
  máximo, paso y unidad, `Choice` con opciones valor/rótulo, `Key` con el nombre de tecla de Unity),
  nombre, descripción, orden y valor de reglamento. `SettingsValidator` exige descripción; en las
  cifras paso positivo, máximo sobre mínimo, reglamento dentro del intervalo y en un paso, y unidad; en
  las listas al menos 2 opciones sin repetir valor ni rótulo y reglamento entre ellas; los atajos solo
  en TECLADO, sin ESC, con tecla admitida y sin repetir; ninguna otra clase en TECLADO; las cinco
  secciones con ajustes y presentes los que aplica la consola. `GameCatalog` expone `Settings` y
  `HasSettings`.
  Desde 0.0.73 son 46: siete interruptores RED DE … (`set.radio.net.*`, redes visibles en la consola),
  RESALTAR COINCIDENCIAS (`set.radio.highlight`) y los atajos BUSCAR EN LA RADIO (B) y LIBRO DE GUARDIA (L).
- Desde 0.0.72 `audio.json` (`AudioDefinition`, prefijo `aud.`) define la red de audio táctica en cuatro
  clases. `Bus`: canal con ajuste de volumen, orden de rango, voces y atenuación que impone a los de menos
  rango. `Cue`: señal con canal, ganancia, banda (`Full`, `Radio`, `Low`), bucle y segmentos (onda `Sine`,
  `Square`, `Triangle`, `Saw` o `Noise`; frecuencia inicial y final, armónico, duración, ganancia, ataque y
  caída, repeticiones con su pausa e instante de inicio); las tres de alerta llevan su tono (`alertTone`).
  `Trigger`: señal que suena por un parte de radio, con redes, precedencia mínima y máxima, texto clave,
  espera y prioridad. `Ambient`: lecho en bucle con base y margen, constante o según los partes de una red
  en una ventana de minutos (`fullAt` partes para el nivel pleno). `AudioValidator` exige descripción en
  todo; canales con ajuste de AUDIO de 0 a 100 sin repetir, orden sin repetir, voces, atenuación en (0, 1]
  y recuperación positiva; señales con canal conocido, ganancia en (0, 1] y segmentos válidos (duración y
  ganancia positivas, ataque y caída dentro, frecuencia de 20 a 8000 Hz salvo ruido, armónico de 0 a 1),
  sueltas de hasta 3 s y bucles de hasta 12 s con los segmentos dentro; un tono de alerta por señal, los
  tres presentes, nunca en bucle y en el canal de más rango; disparadores con señal suelta que no sea de
  alerta, redes, precedencias en orden y espera positiva; lechos con señal en bucle, base y margen que
  sumen de 0 a 1 y ventana y nivel pleno si siguen a una red; al menos un canal, un disparador y un lecho.
  `GameCatalog` expone `AudioDefinitions`, `Audio` (`AudioCatalog`) y `HasAudio`. `settings.json` suma los
  volúmenes de RED DE RADIO, PUESTO DE MANDO y AMBIENTE (36 ajustes).
- Desde 0.0.74 `trends.json` (`TrendDefinition`, prefijo `trd.`) define el registrador de tendencias en dos
  clases. `Resolution`: intervalo en minutos (1 a 1440), muestras retenidas (2 a 2000) y muestras del ajuste
  lineal. `Series`: área (`Industry`, `Logistics`, `Front`, `Rear`, `Command`), indicador (`counter:<clave>`,
  `stock:<artículo>` o clave fija `módulo.magnitud`), modo (`Level` o `Rate` por `perHours` horas), unidad,
  decimales, escala, tope, si la escala arranca en cero y un umbral (`warnBelow` o `warnAbove`).
  `TrendValidator` exige descripción y abreviatura de hasta 6 caracteres sin repetir; resoluciones de 1 a 4,
  sin repetir intervalo, ajuste de 2 muestras a las retenidas y ventana de hasta 30 jornadas; series con
  indicador de familia conocida y argumento (artículo existente en `stock:`), clave fija bien formada, un
  solo umbral y no por encima del tope, y series en las cinco áreas. `GameCatalog` expone
  `TrendDefinitions`, `Trends` (`TrendCatalog`) y `HasTrends`. `settings.json` suma el atajo PESTAÑA
  TENDENCIAS (T): 47 ajustes.
- Desde 0.0.75 `glossary.json` (`GlossaryDefinition`, prefijo `glo.`) define la ayuda y el glosario en tres
  clases. `Section`: nombre, orden, descripción y pestañas (claves de `set.key.tab.*`). `Term`: sección,
  voz, título, alias, remisiones (`seeAlso`), lectura opcional (`gauge`, `reading`, `unit`, `decimals` de 0
  a 3, `scale`) y serie de TENDENCIAS (`trend`). `Source`: sección, tabla del catálogo (`table`), término
  principal (`parent`), calificativo y si el nombre se reconoce solo (`bare`). `GlossaryCatalog.Build`
  deriva las fichas (`glo.<tabla>.<id>`), reparte las formas por precedencia y anota las cedidas.
  `GlossaryValidator` exige secciones con descripción y pestañas con atajo, sin repetir y todas cubiertas;
  términos con definición de hasta 700 caracteres, voz de hasta 40, formas válidas y sin dueño doble,
  remisiones a términos sin repetir ni a sí mismos, indicador válido (`GaugeKeys`, la misma regla que
  `trends.json`, con `integrity:<sector>` y `endurance:<sector>`) y serie conocida; fuentes con tabla
  única, calificativo útil y término principal existente. `GameCatalog` expone `GlossaryDefinitions`,
  `Glossary` (`GlossaryCatalog`, perezoso) y `HasGlossary`. `settings.json` suma el atajo AYUDA Y
  GLOSARIO (H): 48 ajustes.
- Desde 0.0.76 `instruction.json` (`InstructionDefinition`, prefijo `ins.`) define la instrucción inicial:
  13 pasos con `name`, `order`, `description` (la orden), `purpose`, `tab` (clave de `set.key.tab.*`),
  `terms` (términos del glosario) y `goals`: `kind` `Gauge` (`gauge`, `mode` `AtLeast`/`Rise`, `target`,
  `unit`, `decimals`), `Unlock` (`unlock`) o `Console` (`fact` y, para `Tab` y `Cadence`, `argument` con
  alternativas separadas por `|`). `InstructionValidator` comprueba orden único, topes de texto (rótulo
  40, orden 420, motivo 300, objetivo 48), pestaña, términos, de 1 a 4 objetivos y lo que admite cada
  clase. `GameCatalog` expone `InstructionDefinitions`, `InitialInstruction` (`InstructionCatalog`) y
  `HasInitialInstruction`. `settings.json` suma INSTRUCCIÓN INICIAL (CAMPAÑA) y su atajo (I): 50 ajustes.
- Desde 0.0.77 `notices.json` (`NoticeDefinition`, prefijo `ntc.`) define la bandeja de avisos: 12 clases
  con `name`, `order` (precedencia en la bandeja), `source` (una de las de `NoticeSources`), `level`
  (`Routine`, `Priority`, `Immediate`), `tab`, `title` (con las marcas que admite su fuente),
  `description` (lo que se espera del mando), `coalesce` (minutos de agrupación de las novedades) y
  `lead` (horas de antelación del plazo de contrato). `NoticeValidator` comprueba orden y fuente únicos,
  topes (rótulo 24, titular 96, descripción 300), pestaña, que los avisos de estado no se agrupen, la
  antelación y las marcas del titular. `GameCatalog` expone `NoticeDefinitions`, `Notices`
  (`NoticeCatalog`) y `HasNotices`. `settings.json` suma el atajo BANDEJA DE AVISOS (N): 51 ajustes.
  Desde 0.0.89 `ntc.integrity` (INTEGRIDAD, orden 5, inmediato, pestaña MANDO) encabeza la bandeja: fuente
  `integrity.fault`, marcas `{when}`, `{n}` y `{detail}` (hora, faltas y primera constancia de la última
  inspección horaria de integridad). 13 clases.
- Desde 0.0.78 `palette.json` (`PaletteDefinition`, prefijo `pal.`) define la paleta de órdenes: 31
  entradas con `name`, `order`, `kind` (`Console` u `Order`), `section`, `keywords` y `description`. Las
  de consola llevan `action` (una de `PaletteActions`) y, la de pestaña, `tab`; su atajo se deduce
  (`set.key.tab.<tab>` o `set.key.<acción>`) y queda en `ShortcutId`. Las de partida llevan `family`
  (una de `PaletteFamilies`), `title` con las marcas de su familia y, la producción manual, `amount`
  (ciclos). `PaletteValidator` comprueba orden único, acción, pestaña y atajo existentes, familia y
  cantidad, marcas del rótulo, topes (rótulo 40, sección 20, plantilla 96, descripción 200) y palabras
  de búsqueda. `GameCatalog` expone `PaletteDefinitions`, `Palette` (`PaletteCatalog`) y `HasPalette`.
  `settings.json` suma el atajo PALETA DE ÓRDENES (O): 52 ajustes.
- Desde 0.0.79 `SettingSection.Performance` (RENDIMIENTO) agrupa en `settings.json` CADENCIA DE PANELES
  (`set.perf.refresh`: 2, 4 o 10 refrescos por segundo), PRESUPUESTO DE SIMULACIÓN (`set.perf.budget`:
  4, 8 o 16 ms por cuadro, o 0 SIN LÍMITE) y MEDICIÓN POR SUBSISTEMA (`set.perf.profile`, apagada):
  55 ajustes en seis secciones. `SettingsValidator` los exige.
- Desde 0.0.80 `records.json` (`RecordDefinition`, prefijo `rec.`) define el registro de campaña: 29 cifras
  con `name`, `abbr` (hasta 6, sin repetir), `order`, `group` (las cinco áreas de TENDENCIAS), `mode`
  (`Total` acumulado de contadores, `Peak` máximo y `Low` mínimo de un nivel, `Streak` jornadas seguidas sin
  que suba un contador, `Elapsed` tiempo sostenido), `gauges` (de 1 a 4 indicadores sumados, ninguno en el
  tiempo sostenido), `unit`, `scale`, `decimals`, `headline` (cabecera del registro y del parte), `adverse`
  (bajas y pérdidas: su marca es la peor jornada), `ledger` (columna del diario) y `description`.
  `RecordValidator` exige descripción, nombre y abreviatura únicos, acumulados y rachas solo de contadores
  (`counter:`), máximos y mínimos de un solo indicador de nivel, indicadores válidos (`GaugeKeys`), de 3 a 6
  cifras de cabecera sin rachas, como mucho 8 columnas de diario, un solo tiempo sostenido y cifras en las
  cinco áreas. `GameCatalog` expone `RecordDefinitions`, `Records` (`RecordCatalog`: `Headlines`,
  `LedgerColumns`) y `HasRecords`. Logística suma el contador `log.convoys.hit` (convoy que pierde carga en
  ruta por primera vez en su servicio) y Progresión el indicador `prog.campaign` (número de campaña).
- Desde 0.0.81 `weather.json` (`WeatherDefinition`, prefijo `wx.`) define los estados del tiempo: `name`
  (hasta 24), `abbr` (hasta 5, sin repetir), `order`, `severity` (0 a 3), `visual` (`Clear`, `Overcast`,
  `Rain`, `Fog`, `Storm`, `Frost`, `Wind`), `intensity` de la trama del plano, `hours` [mínima, máxima]
  (0,5 a 48), `initial`, `grounded`, `onset` (fases del día en que puede empezar; vacío, cualquiera),
  `summary` (hasta 60), `description` (hasta 240), `effects` (porcentajes de −60 % a +200 % sobre la lista
  cerrada del tiempo) y `next` (`to` y `weight`). `WeatherValidator` exige de 3 a 12 estados, un solo
  estado inicial sin gravedad ni fases de comienzo, despejado sin gravedad, vuelos suspendidos solo con
  gravedad 2 o más, algún efecto si hay gravedad, transiciones conocidas, sin repetir ni a sí mismo, con
  peso positivo, un siguiente posible en cada fase del día y que todo estado se alcance desde el inicial y
  vuelva a él. `GameCatalog` expone `WeatherDefinitions`, `Weather` (`WeatherCatalog`: `Initial`, `Get`) y
  `HasWeather`. Estadísticas nuevas: `log.speed.track`, `log.air.scatter`, `log.air.grounded` (aditiva) y
  `combat.fort.decay`. `settings.json` suma TRANSICIONES SUAVES (`set.display.motion`) y `glossary.json`
  las voces PARTE METEOROLÓGICO y SATURACIÓN DE RUTA.
- Desde 0.0.82 `settings.json` suma VIBRACIÓN DE LA RADIO (`set.display.shake`, sección de pantalla, activado):
  sacudida breve del panel de radio con el tráfico O y Z. PARPADEO DE ALERTAS rige también el destaque
  intermitente de los sectores en rojo.
- Desde 0.0.83 `glossary.json` suma CÓDIGO DE CAMPAÑA y CAMPAÑA APARTADA en ARCHIVO Y RECOMPENSAS (105 términos).
- Desde 0.0.86 `opening.json` (`OpeningDefinition`, prefijo `opn.`) define el PLAN DE APERTURA: el plan (`Plan`: la
  autorización que lo pone en vigor al concederse en campaña, `unl.routes`, y el aviso previo a cada fase, 60 min), las
  fases (`Stage`: minuto desde el enlace, apoyo como reducción porcentual de `log.upkeep` y `combat.threat` con su
  leyenda, condiciones opcionales con su requisito redactado y el parte de entrada) y los hitos de apertura
  (`Milestone`: condición y ventana de referencia en minutos desde el inicio, hasta 3 días). `OpeningValidator` exige un
  solo plan con enlace catalogado, al menos dos fases, la primera en el enlace y con apoyo, la última sin apoyo
  (responsabilidad plena), minutos crecientes, apoyo que no crece (entre −90 % y 0), requisito si hay condiciones,
  hitos con condición y ventana ordenada y rótulos cortos únicos. `OpeningCatalog.EffectOn(fase, magnitud)` da el
  apoyo de una fase.
- Desde 0.0.86 `unlocks.json`: CENTRO DE CONTROL DE RUTAS (`unl.routes`) se concede con 8 cajas y una línea automática
  construida, sin esperar a la paletización; hasta que se habilita el muelle los convoyes cargan cajas sueltas.
  `glossary.json` suma PLAN DE APERTURA en MANDO Y PROCEDIMIENTO (107 términos).
- Desde 0.0.85 `inspection.json` (`InspectionDefinition`, prefijo `ins.`) define la FICHA TÉCNICA: una hoja por
  clase de unidad (`Sheet`: línea, convoy o sector, con los partes del diario que muestra, 1-20, y el alcance de
  búsqueda hacia atrás, 100-20000 partes) y un umbral por magnitud (`Threshold`: 13 magnitudes de
  `InspectionMetrics`, con aviso y alarma entre 0 y su tope; la alarma va por encima del aviso si la magnitud empeora
  al subir, como el desgaste, y por debajo si empeora al bajar, como el combustible). `InspectionValidator` exige una
  ficha por clase, un umbral por magnitud de la clase que le corresponde, valores finitos en rango, orden según el
  sentido y rótulos cortos únicos. `InspectionCatalog.Level(magnitud, valor)` clasifica en normal, aviso o alarma.
- Desde 0.0.84 `display.json` (`DisplayDefinition`, prefijos `scr.` y `win.`) define pantallas y ventana:
  el marco (`Frame`: resolución de referencia 1920×1080, ventana mínima admitida 1024×640, suelo de
  legibilidad de 9 px de pantalla para el cuerpo menor de 10 px, escala máxima, histéresis, margen de
  mejora, altos de barra superior, banda y cabeceras, anchos de la columna de secciones completa y
  compacta, página mínima 960×400, lienzos de 300 a 560 y radio mínima de 6 líneas), las proporciones
  (`Aspect`: banda de ancho/alto, mezcla ancho-alto de la escala, radio inferior o lateral, parte del
  cuerpo y, en superpanorámica, ancho máximo de consola centrada) y los modos de ventana (`Window`:
  pantalla completa, fracción del escritorio o medida fija). `DisplayValidator` exige un solo marco con
  mínimo apaisado y no mayor que la referencia, suelo legible por debajo de la escala máxima y nunca
  mayor que 1,5, columna compacta más estrecha, lienzo mínimo dentro de la página mínima, de 3 a 10
  bandas contiguas de 0 a 10 o más con ancho de al menos dos histéresis, radio lateral solo en
  panorámicas (desde 1,9) y con su parte dentro de 0,15-0,40, de 1 a 6 ventanas con una sola pantalla
  completa, ventanas con medida o fracción (0,3-0,95) no menores que el mínimo, y que cada modo sea una
  opción de `set.display.window` y cada opción tenga su modo. `GameCatalog` expone `DisplayDefinitions`,
  `Display` (`DisplayCatalog`: `Frame`, `Aspects`, `Windows`, `AspectFor`, `Window`) y `HasDisplay`.
  `settings.json` suma MODO DE VENTANA (`set.display.window`: pantalla completa, ventana, ventana
  compacta) y su atajo (V): 59 ajustes. `palette.json` suma MODO DE VENTANA en VISTA (32 entradas).
- Corrección de semántica en 0.0.65: `combat.lethality` es la parte de nuestras bajas que muere (la
  rebaja el hospital de campaña); los efectos que querían más fuego propio (INF-02, NORMA DE CONTENCIÓN,
  la norma de puntería del árbol y el hito de contención) pasan a `combat.damage`, EFICACIA DEL FUEGO.
  `RecipeDefinition.Industrial` marca las recetas de línea (estadística `ind.*`), a las que se aplica
  también `ind.speed`.
- Desde 0.0.59 `research.json` (`ResearchDefinition`, prefijo `rsc.`) define la Sección Técnica de
  Investigación: la sección (`Office`: analistas, tope, horas por analista y hora, cola, parte del
  material que devuelve una anulación ya empezada y minuto del parte), las ramas (`Branch`: nombre y
  abreviatura de las signaturas) y los expedientes (`File`: rama, signatura, escalón, horas de
  estudio, material, requisitos, pruebas con contador, cifra y leyenda, efectos como modificadores,
  medidas en texto de parte, conclusiones y descripción). `ResearchValidator` exige una sola sección,
  signaturas únicas, primer escalón sin requisitos y los demás con requisitos de su rama y de un
  escalón inferior, y pruebas con cifra positiva. La mejora `upg.research.room` (SALA DE ANÁLISIS)
  añade un analista por nivel (`research.analysts`). `GameCatalog` expone `Research`,
  `ResearchOffice`, `ResearchBranches`, `ResearchFiles` y `HasResearch`.
- Desde 0.0.56 `trades.json` (`TradeDefinition`, prefijo `trd.`) define los cinco oficios de
  retaguardia (`RearTrade`: `Armorers`, `Engineers`, `Drivers`, `RadioOperators`, `Salvage`) con
  nombre, singular y abreviatura, plantilla inicial, plantilla (`establishment`) y tope, raciones
  diarias por cabeza, horas de llegada de una petición y de reconversión, y sus efectos
  (`TradeEffect`): `Factor` interpola el valor de la estadística entre `atZero` (nadie en servicio),
  1 (la plantilla justa) y `atMax` (el tope), y `Surplus` suma un puesto por cada `per` efectivos
  sobre la plantilla. `rationing.json` (`RationingDefinition`, prefijo `rat.`) define la intendencia
  (`Commissary`: cupo diario, minuto del cupo, peticiones por día, minutos de las comidas y horas sin
  ración antes de la retirada), las órdenes de racionamiento (`Order`: parte de la ración) y los
  estados de ración (`State`: fracción desde la que rigen, rendimiento y precedencia del parte).
  `RearPersonnelValidator` exige un oficio por clase, plantillas dentro del tope, estadísticas
  conocidas y sin repetir, factores que pasan por 1, una intendencia con comidas ordenadas y el ítem
  `res.rations`, tres órdenes de parte decreciente (la primera 1) y cuatro estados de umbral y
  rendimiento decrecientes, el último desde 0, con precedencia que no baja. `items.json` añade las
  raciones (`StorageClass.Provisions`), `storage.json` la CÁMARA DE VÍVERES y `upgrades.json` la
  COCINA CENTRAL Y HUERTO DE LA BASE (+8 al cupo diario y +20 % de cámara por nivel). `GameCatalog`
  añade `Trades`, `Rationing`, `Commissary`, `TradeOf`, `RationOrderOf`, `RationStateOf` y
  `RationStateFor(fracción)`.
- Desde 0.0.55 `assessment.json` (`FrontAssessmentDefinition`, prefijo `fas.`) define los escalones de
  la valoración del frente (`FrontAssessment`: `Stable`, `Tense`, `Critical`, `Overrun`) con el índice
  desde el que rigen (`from`, 0–100) y la precedencia de su parte; `tension.json`
  (`TensionFactorDefinition`, prefijo `ten.`) define los pesos de cada magnitud de la tensión de un
  sector (`TensionFactor`: `Status` 3 pasos, `Endurance` y `Threat` 5, `Manning` y `Fatigue` 4).
  `OperationsValidator` exige un escalón por clase, el primero desde 0, umbrales crecientes y
  precedencia que no baja; un factor por magnitud con un peso por paso, sin negativos, sin bajar, el
  primero en 0 y la suma de los peores sin pasar de 100. `GameCatalog` añade `FrontAssessments`,
  `TensionFactors`, `AssessmentOf`, `AssessmentFor(índice)` y `FactorOf`.
- Desde 0.0.54 `evacuation.json` (`EvacuationPlanDefinition`, prefijo `evp.`) define los planes de
  evacuación de un sector: si saca el depósito (`depot`) y a qué ritmo (`liftKgPerHour`), la
  reserva de munición que deja (`ammoReserve`), qué escuadras repliega (`EvacuationScope`: `None`,
  `Heavy`, `All`), cada cuántos minutos sale un escalón (`echelonMinutes`), la retaguardia de
  fusileros (`rearguard`), las bajas por hombre al salir en ROJO (`pressureLoss`, la mitad en ÁMBAR),
  si cede el sector (`cede`), el estado mínimo (`minStatus`), el material, orden y descripción.
  `EvacuationValidator` exige que el plan saque algo, ritmo con depósito, reserva por debajo de 1,
  escalones de al menos 5 minutos con escuadras, retaguardia y cesión solo con toda la guarnición,
  cesión con el depósito fuera y sin reserva, bajas entre 0 y 1 y un estado mínimo que no sea
  CAÍDO. `GameCatalog` añade `EvacuationPlans`.
- Desde 0.0.53 `alerts.json` (`AlertRuleDefinition`, prefijo `alr.`) define las reglas de alerta
  crítica del oficial de guardia: magnitud (`AlertKind`: `Endurance`, `Integrity`, `Threat`,
  `DrySquads`, `ExhaustedSquads`), umbral (nivel del TRC, estado, escalón de amenaza o número de
  escuadras), precedencia (`Precedence`, P, O o Z), minutos hasta la elevación sin acuse
  (`escalateMinutes`), repetición del parte sin acuse (`repeatMinutes`), permanencia antes de remitir
  o cerrar (`holdMinutes`), tono (`AlertTone`: `Single`, `Double`, `Triple`), orden y descripción.
  `AlertValidator` exige el umbral dentro del recorrido de su magnitud, precedencia P o superior,
  ninguna elevación en una Z, repetición de 0 o de al menos 5 minutos, umbrales sin repetir por
  magnitud y que la precedencia no baje al subir el umbral. `GameCatalog` añade `AlertRules`.
  `StrategicValidator` exige un grado por clase con el inicial desde 0 h, horas, factores y
  precedencias crecientes y el último al 100 %; la explotación ordinaria neutra y vigente en ROJO,
  la restringida por debajo y la intensiva por encima, ninguna en CAÍDO; y el `hold` de VERDE 1, de
  CAÍDO 0 y sin subir al empeorar. `GameCatalog` añade `HoldGrades`, `GradeOf`, `Exploitations` y
  `ExploitationOf`.
- Desde 0.0.49 `firesupport.json` (`FireMissionDefinition`, prefijo `fms.`) define las misiones de
  fuego de los morteros de sector: clase (`Harass`, `Barrage`, `FinalProtective`), nombre y forma
  corta, duración en minutos, granadas por pieza y hora (hostigamiento), salva por pieza y grupo
  (barrera y protección final), piezas que pide, supresión de contactos y atrición de grupos
  (hostigamiento), infectados batidos por granada (`kill`), reducción del desgaste de las posiciones
  (`wearCut`, protección final), reserva por pieza que respeta el plan automático, orden y
  descripción. `FireSupportValidator` exige una misión de cada clase sin repetir, al menos una pieza,
  al menos 30 min, reserva de 0 a 15, en el hostigamiento ritmo positivo y supresión o atrición en
  (0, 1), en las demás salva y eficacia positivas, y en la protección final `wearCut` en (0, 1).
  `GameCatalog` añade `FireMissions` y `MissionOf(FireMissionKind)`.
- Desde 0.0.43 `ranks.json` (`RankDefinition`, prefijo `rnk.`) define la escala de empleos de
  tropa y suboficiales: nombre, abreviatura, grado, experiencia para el ascenso y si da mando
  (SOLDADO, SOLDADO DE PRIMERA, CABO, CABO PRIMERO, SARGENTO, SARGENTO PRIMERO). `names.json`
  (`NamePoolDefinition`, prefijo `nms.`, `NamePoolKind` `Given`/`Surname`) da 73 nombres y 127
  apellidos. Cada plaza de `squads.json` lleva `rank`, el empleo de plantilla. `PersonnelValidator`
  exige una escala no vacía, grados sin repetir, experiencia no decreciente con el grado y nula en
  el empleo más bajo, algún empleo con mando, al menos 20 nombres y 20 apellidos en mayúsculas sin
  repetir, y empleo con mando en la plaza de jefe. `GameCatalog` añade `Ranks`, `GivenNames`,
  `Surnames`, `NextRank` y `FirstCommandRank`. Nuevas estadísticas `personnel.training`
  (EXPERIENCIA DE LOS REEMPLAZOS) y `personnel.ncos` (CABOS EN CADA REMESA DE REEMPLAZOS) y mejoras
  `upg.front.training` y `upg.front.ncos`.
- Desde 0.0.42 `squads.json` (`SquadDefinition`, prefijo `sqd.`, enum `SquadKind`: `Rifle`,
  `MachineGun`, `HeavyMachineGun`, `AntiTank`, `Mortar`) define las escuadras tipo: nombre,
  abreviatura, arma y calibre, plantilla por papel (`CrewRole`: jefe, fusilero, tirador selecto,
  tirador, cargador, proveedor; `CrewSlotDefinition`, aplanada en `Slots`), fuego, fuego contra
  masas, fuego indirecto, penalización por dotación incompleta, material y horas de formación.
  Cinco escuadras: fusileros (8), ametralladora media (4), ametralladora pesada (2), anticarro (3) y
  mortero de 81 mm (4). `perimeter.json` añade `garrison` por sector (`GarrisonPostDefinition`:
  escuadra y acceso; sin acceso para el fuego indirecto), 26 escuadras. `SquadValidator` exige
  de 1 a 16 hombres con un jefe como mucho, un tirador y un cargador en los equipos de arma y
  ninguno en los fusileros, fuego indirecto solo en morteros, calibre de la clase de arma,
  material de formación, guarniciones dentro de sus plazas, acceso en las directas y no en las
  indirectas y una escuadra directa por sector. Un documento que falla ya no arrastra errores en
  cascada: `CatalogReader.Omitted` marca los identificadores descartados y sus dependientes se
  omiten. Nuevas estadísticas `personnel.replacements` (REEMPLAZOS DIARIOS DEL ALTO MANDO),
  `personnel.reserve` (TOPE DE LA RESERVA DE REEMPLAZOS) y `combat.casualties` (BAJAS EN COMBATE)
  y mejoras `upg.front.replacements`, `upg.front.aidpost` y `upg.front.barracks`.
- Desde 0.0.41 `perimeter.json` (`PerimeterDefinition`, prefijo `per.`, uno por sector) define la
  estructura del perímetro: papel del sector (`SectorRole`), frente en metros, sectores de flanco
  izquierdo y derecho mirando hacia fuera (`left`, `right`), secciones de zapadores, plazas de
  guarnición (para 0.0.42), accesos (`ApproachDefinition`, prefijo `app.`: `ApproachKind`, ancho,
  cubierta para el enemigo, exposición y flanco −1/0/1) y posiciones de fortificación
  (`FieldPositionDefinition`, prefijo `pos.`: `FieldPositionKind` trinchera, sacos, búnker,
  alambrada, barricada, muro, torre o proyector, con su papel de fuego, obstáculo o vigilancia;
  acceso, integridad, valor táctico y, si empieza sin construir, material y horas). Seis
  perímetros, 20 accesos y 44 posiciones (32 construidas). `PerimeterValidator` exige un
  perímetro por sector, flancos distintos y un anillo consistente, al menos dos accesos con
  exposición que sume 1, alguna posición por acceso, una posición de tiro construida por sector,
  material y horas solo en las posiciones por construir y autorizaciones conocidas.
  `GameCatalog.PerimeterOf(sector)` y `FieldPositions`. Nuevas estadísticas `combat.watch`
  (VIGILANCIA DEL PERÍMETRO), `combat.engineers` (SECCIONES DE ZAPADORES POR SECTOR) y
  `sector.upkeep.<sector>` (intensidad de consumo del puesto). Autorización `unl.tab.front`
  (ENLACE CON LOS SECTORES: `unl.routes`) y mejoras de defensa `upg.front.tools`,
  `upg.front.optics` y `upg.front.engineers`.
- Desde 0.0.40 `unlocks.json` añade JEFATURA DE LOGÍSTICA (`unl.logstaff`: `unl.orders` y
  `log.convoys.completed` ≥ 25) y el consumo de combustible de los sectores (`sectors.json`) baja a
  la décima parte: PN 30, DF 36, HC 30, ZI 42, AD 60 y CE 48 L/día. Hasta GASÓLEO PROPIO
  (`unl.lines.diesel`) ese combustible corre a cargo del Alto Mando.
- Desde 0.0.39 `radio.json` (`RadioSiteDefinition`, prefijo `rad.`, enum `RadioSiteKind`:
  `Station`, `Relay`) define los emplazamientos de la red de tránsito: estaciones fijas en un nodo
  (`node`; posición del nodo) y repetidores de campaña en un punto (`x`, `y`) con alcance
  (`rangeKm`, 3–120), material (`cost`), horas de instalación y de reparación (0–200),
  autorización y orden. `RadioValidator` exige la estación directora de Base Central, una estación
  por nodo como mucho, estaciones sin material ni horas de instalación y repetidores fuera de los
  nodos con material, instalación y reparación. `routes.json` añade `radioShadow` (0–0.8, sombra
  de radio sobre la ruta). Nuevas estadísticas `log.radio.operators`, `log.radio.range`,
  `log.radio.crews` y `log.radio.warning`, autorización `unl.transit` (RED DE RADIO DE TRÁNSITO:
  `unl.routes` y `log.convoys.completed` ≥ 3) y obras `upg.radio.operators`, `upg.radio.sets` y
  `upg.radio.signals`. El resumen del catálogo termina en «N EMPLAZAMIENTOS DE RADIO».
- Desde 0.0.38 `salvage.json` (`SalvageKindDefinition`, prefijo `slv.`, enum `SalvageSource`:
  `Ambush`, `Wreck`, `Abandoned`, `Finding`) define una clase de restos en ruta por origen:
  contenido (`contents`, artículo, mínimo y máximo), fracción recuperable de la carga perdida
  (`cargoFraction`, 0–1, solo la carga dispersa de emboscada), probabilidad de trampa
  (`trapChance`, 0–0.6), vida (`lifetimeHours`, 6–336) y saqueo por hora (`lootPerHour`, 0–0.2).
  `SalvageValidator` exige una clase por origen, contenido coherente y sin artículos repetidos y
  la fracción de carga solo (y siempre) en la carga dispersa. `GameCatalog.SalvageKindOf`. Nuevas
  estadísticas `log.salvage.teams`, `log.salvage.capacity` y `log.salvage.eod`
  (`eco.salvage.yield` multiplica el contenido), autorización `unl.salvage` (SALVAMENTO EN RUTA:
  `unl.routes` y `log.convoys.ambushes` ≥ 2) y obras `upg.salvage.team`, `upg.salvage.crane` y
  `upg.salvage.eod`.
- `CatalogLoader` valida todo y devuelve **todos** los errores a la vez
  (`CatalogException.Errors`). Un catálogo inválido impide arrancar la partida.
- Sin referencias a otros módulos de juego: solo `Retaguardia.Core`.
