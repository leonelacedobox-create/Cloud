# Arquitectura técnica

## 1. Capas y ensamblados

```
 Vista (Unity)           UI · Audio                        UI Toolkit construido en C#
        │
 Presentación (C# puro)  Presentation                      modelos de vista comprobables sin motor
        │
 Host (Unity)            Bootstrap                         GameManagerHost, archivo en disco
        │
 Composición (C# puro)   Composition                       único punto que conoce todos los módulos
        │
 Módulos de juego        Simulation · Economy · Progression · Industry · Logistics · Combat
        │
 Datos (C# puro + JSON)  Data                              catálogo validado, definiciones inmutables
        │
 Núcleo (C# puro)        Core                              GameManager · TickEngine · radio · JSON ·
                                                           azar determinista · modificadores
```

Tabla generada desde los `.asmdef` (`python3 Tools/docs_assemblies.py`):

<!-- ASSEMBLIES:BEGIN -->
| Ensamblado | Motor | Carpeta | Depende de |
|---|---|---|---|
| `Retaguardia.Composition` | no | `Scripts/Bootstrap/Composition` | Core, Data, Simulation, Economy, Progression, Industry, Logistics, Combat |
| `Retaguardia.Bootstrap` | sí | `Scripts/Bootstrap/Runtime` | Core, Simulation, Composition, Data, Economy, Progression, SaveSystem |
| `Retaguardia.Combat` | no | `Scripts/Combat` | Core, Data, Economy |
| `Retaguardia.Core` | no | `Scripts/Core` | — |
| `Retaguardia.Data` | no | `Scripts/Data` | Core |
| `Retaguardia.Economy` | no | `Scripts/Economy` | Core, Data |
| `Retaguardia.Industry` | no | `Scripts/Industry` | Core, Data, Economy |
| `Retaguardia.Logistics` | no | `Scripts/Logistics` | Core, Data, Economy |
| `Retaguardia.Presentation` | no | `Scripts/Presentation` | Core, Data, Economy, Progression, SaveSystem, Industry, Logistics, Combat, Simulation |
| `Retaguardia.Progression` | no | `Scripts/Progression` | Core, Data, Economy |
| `Retaguardia.SaveSystem` | no | `Scripts/SaveSystem` | Core, Data, Economy |
| `Retaguardia.Simulation` | no | `Scripts/Simulation` | Core, Data |
| `Retaguardia.UI` | sí | `Scripts/UI/Runtime` | Core, Data, Economy, Progression, SaveSystem, Presentation, Bootstrap, Industry, Logistics, Combat |
| `Retaguardia.Tests.EditMode` | Editor | `Tests/EditMode` | Core, Simulation, Composition, Data, Economy, Progression, SaveSystem, Presentation, Industry, Logistics, Combat |
<!-- ASSEMBLIES:END -->

Reglas:

- **Datos, simulación, estado y presentación separados.** La simulación es C# puro
  (netstandard2.1, C# 9). Los MonoBehaviour solo existen en `Bootstrap` y, desde 0.0.6, en `UI`/`Audio`.
  `Bootstrap` no conoce a `UI`: la interfaz depende del host, nunca al revés.
- Los módulos de juego no se referencian entre sí salvo por contratos explícitos; se
  comunican mediante el EventBus (0.0.5) y consultas de solo lectura vía
  `SimulationContext.GetSystem<T>()`.
- Cada `.asmdef` tiene un `.csproj` espejo en `Tools/Dotnet`: el mismo código se compila,
  prueba y ejecuta sin Unity. Si las dependencias de un `.csproj` y su `.asmdef` difieren,
  es un error.
  Como en Unity, las referencias **no son transitivas** (`DisableTransitiveProjectReferences`):
  un ensamblado que usa un tipo de otro necesita la referencia directa. Los ensamblados con
  motor (Bootstrap, UI) se compilan con `Tools/unity_layer.py` contra `UnityEngine.Modules`,
  con proyectos generados desde su `.asmdef` (paso 5 de `Tools/verify.sh`).

## 2. Datos de diseño (catálogo JSON)

- Fuente única de verdad: `Assets/_Project/Resources/Retaguardia/Catalog/*.json`
  (`items`, `calibers`, `vehicles`, `sectors`, `upgrades`, `unlocks`, `recipes`, `storage`, `lines`, `power`, `plants`, `motorpool`, `routenodes`, `routes`, `cargo`, `depots`, `roadworks`, `salvage`, `radio`, `perimeter`). Cada documento es
  `{"schema": 1, "entries": [...]}`. No hay listas paralelas en código: la lógica solo
  conoce claves estables (`ItemKeys`, `StatKeys`).
- `CatalogLoader` construye `GameCatalog` (inmutable) y **acumula todos los errores** de
  validación (rangos, referencias a artículos, categorías, masas de caja frente a su
  contenido, ciclos de requisitos, claves de estadística) en una `CatalogException`.
- Orígenes: `DirectoryCatalogSource` (pruebas, herramientas, sin cabeza),
  `ResourcesCatalogSource` (Unity, `Resources.Load<TextAsset>`), `InMemoryCatalogSource`
  (pruebas de validación y catálogos modificados).
- JSON propio en `Core.Json` (lector estricto con límites de profundidad/tamaño y
  escritor determinista): sin dependencias externas, reutilizado por las partidas guardadas.
- Recetas (`recipes.json`, 0.0.7): entradas y salidas exactas por ciclo, puesto, duración y
  estadísticas de cadencia/rendimiento. La carga rechaza recetas que crean masa y cajas de
  calibre que no llevan exactamente su dotación de cartuchos. Desde 0.0.9 forman la cadena
  materia prima → refinado → subcomponente → calibre → caja; `RecipeGraph` la deriva del
  catálogo y `ProductionPlanner` calcula listas de materiales en ciclos completos. La
  simulación sin cabeza audita 24 h de cadena: Δexistencias + merma = Σ ciclos × (salida −
  entrada) para cada artículo, con desviación < 1e-6.
- Depósitos (`storage.json`, 0.0.8): árbol ubicación → depósito → artículo. Cada depósito
  agrupa una clase de almacenamiento con capacidad compartida en kg, L o unidades
  (`storage.cap.<clase>` la modifica). La carga exige un depósito de Base Central por clase
  y medida coherente (un parque por volumen solo admite artículos en litros).
- Almacenes en ejecución (`Economy/Storage`): el hueco real de un artículo es el mínimo de
  su cubeta, su **límite de stock** y lo que su **prioridad de llenado** le permite en el
  depósito (BAJA hasta el 80 %, NORMAL hasta el 95 %, ALTA hasta el 100 %). La capacidad
  del depósito se deriva de `ModifierRegistry.Revision` (nunca se guarda ni entra en la
  huella: se recalcula tras cargar). `StorageMonitorSystem` (fase Reporting, 1/s) emite
  avisos con histéresis al 80 % (libera al 75 %) y al 100 % (libera al 97 %) por artículo y
  por depósito, y publica `StorageThresholdCrossed`.
  Desde 0.0.19 un depósito admite **secciones**: fracciones reservadas de su capacidad por
  artículo (pasos del 5 %, como mucho el 90 % en total). El resto es zona común, regida por
  las prioridades de llenado; lo que un artículo excede de su sección ocupa zona común. Sin
  secciones el hueco se calcula exactamente igual que antes. Las secciones se guardan y
  entran en la huella; la zona común tiene su propio aviso por depósito.
- Muelle de expedición (`Logistics/Dock`, 0.0.19): depósito medido en posiciones de palé y
  recetas de puesto `Dock` que solo operan los equipos de muelle (`DockSystem`, fase
  Logistics, orden 10). Saca cajas cerradas del polvorín y las entrega como palés de carga
  (`plt.*`, categoría `Cargo`); `DockManifest` traduce lo que hay en muelle a viajes por
  vehículo para los convoyes de la fase 3.
- Mapa táctico de rutas (`Logistics/Routes`, 0.0.26): nodos (Base Central, depósitos
  intermedios, puestos avanzados de sector) y rutas con km, clase de vía y riesgo base, del
  catálogo y validados contra las distancias de los sectores. `RouteNetworkState` guarda el
  estado de cada ruta (abierta, firme dañado, bloqueada; cerrada por el mando), la actividad
  hostil y el trabajo de zapadores; `RouteNetworkSystem` (fase Logistics, orden 5) genera
  incidencias con el flujo `log.routes`, despeja, repara, detecta puestos aislados y emite el
  parte de 6 h; `RoutePlanner` elige itinerario por tiempo y riesgo logarítmico aditivo
  (Dijkstra determinista) según el criterio del mando. Es la base de los convoyes (0.0.28).
- Parque móvil (`Logistics/Fleet`, 0.0.27): unidades con indicativo de tipo, cuentakilómetros,
  chasis y depósito; dotación inicial al constituirse el centro de control; altas pagadas al
  ordenarlas y montadas en naves de preparación; plazas, naves y surtidor como estadísticas;
  repostaje del Alto Mando hasta la refinería y del depósito propio después; bajas con
  desguace. `FleetState` expone la reserva y liberación de unidades que usarán los convoyes.
- Centro de convoyes (`Logistics/Convoys`, 0.0.28): depósito de puesto avanzado por sector
  registrado en `EconomyState`; `ConvoyPlanner` reparte palés (posiciones y masa) y gasóleo
  (cisternas) y compone las órdenes rápidas; `ConvoySystem` (fase Logistics, orden 6) carga en
  el muelle, avanza tramo a tramo por el itinerario del `RoutePlanner` con reitinerado y
  detención por corte, quema gasóleo por unidad según carga y firme, despaletiza en el puesto
  y regresa con los palés vacíos. Las unidades se reservan y liberan con la API de `FleetState`.
- Capacidad y peso de carga (0.0.29): embalajes de convoy en `cargo.json` (palé, cajas sueltas,
  repuestos, gasóleo a granel o en bidones); `ConvoyPlanner.Allocate` reparte cualquier carga
  mixta por vehículo respetando carga útil, posiciones (un artículo por posición) y tara, con el
  motivo exacto si no cabe; manifiesto de carga guardado en `ConvoyState` y orden de manifiesto
  que compone el menor convoy de la flota lista que lo lleva.
- Riesgo en ruta (0.0.30): `ConvoyHazards` (fórmulas puras) y `ConvoySystem.Hazards.cs` con
  flujo de azar propio `log.convoys.risk`. El riesgo por tránsito de cada tramo se reparte por
  kilómetro:
  - Emboscada: detención, daño de chasis según blindaje y actividad hostil en el tramo. Sin
    escolta (unidad blindada en el convoy), además, pérdida parcial de cada línea de la carga y
    posible corte de la vía por vehículos calcinados.
  - Averías según firme, chasis y carga, reparadas en ruta (a la mitad con repuestos a bordo);
    las graves dejan la unidad a remolque.
  - Totales, pérdidas por artículo y detenciones se guardan y entran en la huella.
- Escoltas armadas (0.0.31): perfil `escort` de catálogo (potencia de fuego y dotación de cajas
  de munición), rearme en el parque desde Base Central, disuasión del contacto y combate según
  potencia frente a la intensidad del ataque (rechazado sin pérdida, contenido con pérdida
  escalada); política de escolta automática guardada en `ConvoyState` que agrega escoltas a las
  órdenes rápidas y por manifiesto según el riesgo de ida y vuelta.
- Depósitos avanzados (0.0.32): `DepotState`/`DepotSystem` con ubicación económica propia por
  depósito, obra con plazo, surtidor y rearme de la guarnición destacada. Los convoyes van entre
  nudos (origen Base Central o depósito; destino puesto o depósito): tronco de transbordo que
  almacena la carga tal cual y recoge los palés vacíos, convoy corto con las existencias y la
  guarnición del depósito y traslado de unidades sin carga que cambia su parque.
- Sostenimiento y órdenes permanentes (0.0.33): `OutpostState`/`OutpostSystem` consumen cada
  minuto la dotación diaria de cada puesto (cajas, gasóleo, repuestos de `sectors.json`), con
  dotación inicial de 3 días, autonomía, demanda no atendida y avisos. `RouteOrderState`/
  `RouteOrderSystem` (orden 11, tras el muelle) evalúan hasta 12 órdenes por prioridad, por
  umbral de llenado o por intervalo, con condiciones de riesgo, convoyes en marcha, luz, escolta
  y reserva de gasóleo, y despachan con la orden rápida: palés solo de los calibres que consume
  el puesto en la proporción que le falta y repuestos para 7 días. Espera con motivo, reintento,
  escalado a las 6 h y servicio omitido si el destino está lleno.
- Puente aéreo (0.0.34): `AirliftState`/`AirliftSystem` (orden 12, tras las órdenes de ruta)
  vuelan helicópteros de carga desde Base Central en línea recta a los puestos, con fases de
  carga, ida, pasada y regreso, consumo y desgaste del parque. `AirPlanner` compone la carga por
  necesidad (artículo con menos días cubiertos, contando lo que va por tierra y por aire, hasta
  3 días) y calcula el fuego antiaéreo (puesto, riesgo general, modo, zona de toma y fase del
  día) y la precisión. ATERRIZAJE con zona de toma (descarga y palés vacíos de vuelta) o
  LANZAMIENTO con `unl.airdrop` (equipos de lanzamiento, dispersión). Impactos con daño,
  aterrizaje abortado o derribo; política automática para puestos aislados por tierra o en
  reserva crítica. `ConvoyPlanner.Allocate` separa la flota aérea de la terrestre: los convoyes
  nunca cargan helicópteros.
- Taller del parque móvil (0.0.35): `RepairState`/`RepairSystem` (orden 13, tras el puente
  aéreo) reparan el chasis y hacen la revisión periódica de las unidades EN TALLER, con fosos y
  ritmo por obras, material de catálogo pagado al pasar al foso, cola con prioridad, espera por
  falta de material y política automática por umbral de chasis y revisiones vencidas (sin
  retirar la última unidad lista de cada tipo). `FleetUnit` aplica el desgaste a la marcha, el
  consumo y la autonomía, y la revisión vencida multiplica desgaste y averías; el convoy marcha
  al paso de su vehículo más lento.
- Plano de operaciones (0.0.36): `MapGeometry` sitúa nodos, convoyes (sobre su tramo) y vuelos
  (sobre su recta) sin consumir azar; `MapIncidentLog` (`log.map`) anota cada suceso de la red,
  de los convoyes, del puente aéreo y del aislamiento de puestos con su punto, ruta o nodo,
  precedencia y 24 h de permanencia (64 como mucho), guardado y en la huella.
- Vías secundarias y obras de vías (0.0.37): `RouteEdgeState` lleva el estado efectivo de cada
  ruta (abierta, firme, factor de puestos de control) que leen convoyes, riesgo y planificador;
  las vías secundarias de catálogo nacen sin abrir y tiran sus incidencias con un generador
  propio. `RoadWorksState`/`RoadWorksSystem` (orden 14) ejecutan la cola de obras de catálogo
  (apertura, afirmado, puestos de control) con las secciones de zapadores libres de despeje,
  reconocimiento con hallazgos, ataques con retroceso y repliegue, ritmo por fase del día e
  informe de tiempos y puntos únicos de fallo. `RouteVariant` y `RouteRedundancy` evalúan el
  supuesto de una obra sin tocar el estado.
- Salvamento en ruta (0.0.38): `SalvageSites.Record` es el único punto de entrada de los restos;
  lo llaman las emboscadas (`ConvoySystem`, con la carga perdida), el despeje de cortes por restos
  o abandono (`RouteNetworkSystem`, en el punto guardado del corte), el reconocimiento de obras
  (`RoadWorksSystem`) y las patrullas (`SalvageSystem`, orden 15). Los equipos de recuperación
  marchan por tramos (`SalvageLeg`) planificados con `RoutePlanner`, cargan, sufren trampas y
  ataques y entregan en Base Central; todo el azar va por `log.salvage`.
- Red de radio de tránsito (0.0.39): `TransitRadioSystem` (orden 16, tras el salvamento) sigue a
  cada convoy y equipo en ruta y separa lo que ocurre de lo que el mando sabe: los partes pasan
  por la cobertura (`TransitRadio.Signal`, con sombra por ruta) y por una cola con operadores
  limitados; sin enlace quedan retenidos. Los avisos de amenaza vuelven a la simulación como un
  factor sobre la probabilidad de contacto (`TransitRadioState.ContactFactor`/`TeamFactor`,
  consultados por `ConvoySystem` y `SalvageSystem`). Los supuestos de cobertura con o sin un
  repetidor se calculan sin tocar el estado; todo el azar (caídas de repetidores) va por
  `log.radio`.
- Cadena de suministro y Jefatura (0.0.40): `SupplyChainSystem` (orden 24) solo lee contadores y
  existencias de los demás sistemas (fabricado, paletizado, entregado, consumido y no servido) y
  calcula caudales, coberturas, eslabón débil y estado logístico; no mueve material. La
  `LogisticsStaffSystem` (orden 25) actúa como el mando: ejecuta los mismos comandos públicos
  (`CreateRouteOrderCommand`, `ConfigureRouteOrderCommand`, políticas de escolta, puente aéreo,
  salvamento y taller, altas de vehículos) solo en lo delegado, sobre sus propias órdenes, y anota
  cada decisión; las bajas del mando quedan vetadas. El combustible de los puestos corre a cargo
  del Alto Mando hasta el gasóleo propio (`OutpostState.FuelCharged`).
- Estructura del perímetro (0.0.41, módulo Combate): `PerimeterSystem` (fase Frontline, orden
  10) mantiene los seis sectores con sus accesos y posiciones de fortificación: intemperie, obras
  de los zapadores, mantenimiento automático, debilidad con histéresis y flancos, contactos en los
  accesos (flujo `cmb.perimeter`) y partes de situación. Combate no conoce Logística: lee el
  abastecimiento de cada sector por `Economy.ISectorSupply` (lo publica `OutpostState` con
  `Services.Alias`) y publica la postura de cada guarnición como modificador sobre
  `sector.upkeep.<sector>`, que el puesto aplica a su consumo diario. Los valores derivados
  (solidez, vigilancia, flancos) se recalculan desde el estado guardado; la debilidad, que tiene
  histéresis, se guarda y solo la cambia el sistema, para que una carga no altere la evolución.
- Guarniciones (0.0.42, módulo Combate): `GarrisonState` (servicio, guardado `cmb.garrison`)
  lleva cada soldado por número de serie con su escuadra y plaza; `GarrisonSystem` (Frontline,
  orden 20) mueve escuadras, reemplazos y heridos y reevalúa el perímetro en el mismo minuto. El
  fuego de cada acceso sale de las escuadras que lo guarnecen, multiplicado por la protección de
  las posiciones; `PerimeterSystem` causa las bajas en cada contacto (flujo `cmb.perimeter`) y las
  anota en el contacto. Los valores derivados (eficacia, hombres en posición, fuego) se recalculan
  al cargar; las alertas de escuadra sin efectivos o sin dotación se guardan.
- Filiación (0.0.43): cada `Soldier` lleva nombre, empleo, experiencia y combates, sacados del
  flujo `cmb.personnel` (guardado). `GarrisonState` suma experiencia en cada contacto y a las
  0600, resuelve la sucesión en el mando, convoca la junta de ascensos de las 1800 y lleva la
  relación de bajas (`CasualtyRecord`, 500 asientos). `Squad.Evaluate` decide el mando (en
  propiedad, accidental o ninguno) y la media de veteranía que multiplica la eficacia. Las
  escuadras de cada acceso se ordenan por identificador, para que una partida cargada evolucione
  igual que la original.
- Amenaza (0.0.44): `ThreatState` (servicio, guardado `cmb.threat`) lleva la fase, el pico, la
  horda y el plan de alerta con su propio reloj absoluto; `ThreatSystem` (Frontline, orden 5)
  programa y anuncia picos y hordas (flujo `cmb.threat`) y encola los grupos de cada oleada, que
  `PerimeterSystem` (orden 10) resuelve en el mismo minuto con la clase de cada grupo, antes de los
  contactos ordinarios. El factor de contactos por sector (fase y pico) y la clase del contacto
  salen de `ThreatState`; el resultado de cada contacto vuelve a él (`Resolved`). El plan de
  alerta cambia la postura con `PerimeterState.ApplyPosture`, igual que la orden del mando.
- Munición (0.0.45): `AmmunitionState` (servicio, guardado `cmb.ammo`) lleva la munición a mano de
  cada escuadra (en `GarrisonState`), el gasto por calibre y sector en una ventana de 24 h y los
  totales; `PerimeterSystem` le pide el gasto de cada contacto (`Engage`) antes de resolver las
  bajas y reevalúa el perímetro si cambia el fuego. `AmmunitionSystem` (Frontline, orden 15)
  carga el fuego de posición y repone cada 20 min. Combat no referencia Logistics: el gasto sale
  hacia los puestos por `Economy.ISectorExpenditure` (que registra Combat) y las cajas entran por
  `Economy.ISectorSupply.Draw` (que implementa `OutpostState`). `Squad.Evaluate` aplica el factor
  de munición: fuego ordinario (con el contracarro, el de su arma personal) y fuego contra masas y
  acorazados por separado.
- Recuperación de sector (0.0.47): `RecoveryState` (servicio, guardado `cmb.recovery`) lleva la
  ocupación de cada sector caído, las operaciones de recaptura y su historial; `RecoverySystem`
  (Frontline, orden 30, tras la integridad) hace crecer la infestación, lleva las fases de cada
  operación y la resuelve con el flujo `cmb.recovery`. Las escuadras de la fuerza son escuadras de
  `GarrisonState` marcadas con la operación (`Squad.Operation`): la guarnición no las asigna ni las
  mueve, y al recuperar el sector quedan de guarnición. La recaptura usa piezas de cada dueño:
  `SectorIntegrityState.Recover` (rojo con el control y la contención del plan) y `Remeasure`,
  `PerimeterState.Restore` (ruinas acondicionadas) y `EvaluateFlanks`, `GarrisonState.Assault`
  (bajas con su asiento) y `BeginWithdrawal`, y, sin referenciar Logística,
  `Economy.ISectorSupply.Reopen` (puesto reabierto).
- Tiempo restante de combate (0.0.48): `EnduranceState` (servicio, guardado `cmb.endurance`) mide
  por sector y calibre las horas de fuego con la munición a mano, el depósito del puesto
  (`ISectorSupply`) y lo que va en camino (`Economy.ISectorInbound`, que implementa
  `Logistics.OutpostInbound` con convoyes y vuelos), al consumo de las últimas 3 h con el fuego de
  posición como suelo; `EnduranceSystem` (Frontline, orden 35, la última del frente) cambia el
  nivel con histéresis y da los partes. Publica `Economy.ISectorEndurance`, que lee la orden
  permanente de Logística con disparo por tiempo de combate: Combat no referencia Logística ni al
  revés.
- Apoyo de fuegos (0.0.49): `FireSupportState` (servicio, guardado `cmb.fires`) agrupa las piezas
  de mortero de `GarrisonState` en una sección por sector, mide la presión de cada sector con la
  amenaza de `ThreatState` y lleva las misiones y su historial; tira con `AmmunitionState.Shoot`
  (el gasto entra en la munición y en el tiempo restante de combate). `FireSupportSystem`
  (Frontline, orden 8: tras la amenaza, que ya ha anunciado y lanzado sus grupos, y antes del mando
  del perímetro, que los resuelve) abre las misiones del plan, tira y bate los grupos pendientes de
  la oleada antes de que lleguen. `PerimeterSystem` consulta tres ganchos del servicio: el factor de
  contacto (supresión del hostigamiento), la atrición de cada grupo corriente y el fuego de
  protección final en el contacto a corta distancia, que devuelve el factor de desgaste. La horda
  acredita lo batido (`ThreatState.Shelled`) y su parte de cierre lo cita.
- Fatiga y rotación (0.0.50): la fatiga vive en cada `Squad` (guardada con la guarnición) y sus
  efectos se aplican en `GarrisonState.ApplyFatigue`: el fuego efectivo de la escuadra (y el de
  la sección de morteros en `FireSupportState`), el consumo de munición en `AmmunitionState` y el
  riesgo de bajas en contacto. `FatigueState` (servicio, guardado `cmb.fatigue`) lleva relevos,
  rotación por sector, historial y totales. `FatigueSystem` (Frontline, orden 22: tras la
  guarnición y antes del mando de integridad) avanza la fatiga, da los partes de nivel, las caídas
  por agotamiento y la rotación automática; `PerimeterSystem` le pasa cada contacto resuelto
  (`FatigueState.Contact`) y su parte de situación añade la cláusula de fatiga. Una escuadra en
  descanso (`SquadStatus.Resting`) sigue en el sector pero no da fuego en su puesto.
- Sectores sostenidos (0.0.51): `StrategicState` (servicio, guardado `cmb.strategic`) lleva por
  sector las horas sostenido, el grado, la explotación y el factor de la bonificación (grado ×
  estado × explotación), y la aplica como fuente de modificadores `cmb.strategic.<sector>` con las
  bonificaciones del catálogo escaladas (las fuentes no se guardan: `StrategicSystem` las reaplica
  al cargar). `StrategicSystem` (Frontline, orden 27: tras la integridad, que fija el estado del
  minuto) cuenta las horas, asciende de grado, pierde y recupera la bonificación con la caída y la
  recaptura y entrega cada hora la producción del sector (la chatarra de ZI) en Base Central. La
  atracción de la explotación vive en `FrontSector.Attraction` y la leen `PerimeterSystem`
  (probabilidad de contacto) y `ThreatSystem` (peso en picos y hordas). El hospital rebaja la
  letalidad (`combat.lethality`): `GarrisonState.Split` reparte cada baja con la misma tirada y
  cuenta las vidas salvadas. `RouteNetworkSystem` lee `log.speed` y `log.risk` cada minuto, así
  que las bonificaciones de DF y PN rigen en la red al minuto siguiente. `EconomyState` solo
  cambia la capacidad de un artículo de Base Central cuando cambia su capacidad calculada: los
  modificadores ajenos al almacenamiento no la tocan.
- Monitor del frente (0.0.52): sin estado nuevo que guardar. `ThreatState.ContactsPerHour`
  calcula los contactos por hora previstos de un sector con la misma regla que el tirador de
  `PerimeterSystem` (`ContactChance` por `SectorFactor`, más el hostigamiento de la central de
  fuegos que pasa quien llama), y `ThreatState.BandOf` los traduce a un escalón del catálogo
  (`threatbands.json`): HORDA con una horda anunciada sobre el sector y un escalón más con un pico.
  El reabastecimiento urgente vive en Logística (`Convoys/UrgentResupply.cs`): `UrgentResupply.Plan`
  pide los palés enteros que faltan de cada caja de munición del puesto para 72 h de gasto,
  contando lo que va en camino y sin pasar del hueco del depósito; `UrgentResupplyCommand` lo
  despacha por carretera reutilizando `QuickConvoyCommand` con la cuota por regla y el tope de
  palés (`Pallets`), o por aire con `AirOps.Launch` (toma con zona de toma, lanzamiento sin ella),
  y deja el parte prioritario y el contador. Combate no sabe nada de la logística: el monitor
  (`FrontMonitorPanel`, en Presentación) cruza los dos módulos.
- Alertas críticas (0.0.53): `FrontAlertState` (`cmb.alerts`) guarda las alertas abiertas (regla,
  precedencia actual y máxima, alta, último parte, acuse, inicio de la remisión, valor, lectura,
  elevaciones y repeticiones), el historial de las 60 últimas cerradas, los totales, la cuenta del
  día y la última señal sonora (número de señales, precedencia, tono y alerta). `FrontAlertSystem`
  (Frontline, orden 36, tras el tiempo de combate) mide cada minuto cinco magnitudes por sector
  (nivel del TRC asentado, estado, escalón de amenaza, escuadras en posición sin munición, escuadras
  en la línea agotadas) y aplica las reglas de `alerts.json`: abre, agrava (con acuse nuevo), remite o
  cierra tras la permanencia de la regla (sin parpadeo), eleva un grado de precedencia la que sigue
  sin acuse cumplido su plazo y repite el parte de las que lo piden. Cada alta, agravamiento,
  elevación o repetición incrementa `Signals`: la presentación compara ese número y suena una vez,
  sin estado de audio en la partida. `AcknowledgeAlertCommand` (una o todas) detiene elevación y
  repetición y mide la espera. Sin servicios nuevos entre módulos: el oficial de guardia lee los
  estados de Combate que ya existen.
- Evacuación de sectores (0.0.54): `EvacuationState` (`cmb.evacuation`) guarda las operaciones en
  curso (plan, minuto de la orden, siguiente escalón, escalones, escuadras, armas pesadas, hombres,
  bajas al salir, carga del depósito al inicio y sacada, cajas, crédito de transporte, reserva de
  combate por artículo y fases: depósito fuera, bloqueado por falta de sitio, escuadras fuera,
  retaguardia fuera, cesión ordenada), las 30 últimas cerradas y los totales. `EvacuationSystem`
  (Frontline, orden 26, tras la integridad) saca cada minuto el depósito del puesto a Base Central
  al ritmo del plan (la munición primero, por cajas enteras, respetando la reserva de combate y el
  sitio de Base Central) y repliega las escuadras por escalones, las armas pesadas primero, con las
  bajas bajo presión del estado del sector en cada salida; en la evacuación total la retaguardia de
  fusileros espera a que salga el depósito y, con ella fuera, marca `CedePending` en la integridad,
  que tumba el sector en el minuto siguiente como cedido: sin repliegue bajo presión ni armas
  abandonadas y con las posiciones intactas para la recaptura (`PerimeterState.Cede`). Una caída a
  mitad cierra la operación como interrumpida con lo ya salido. Combate y Logística siguen sin
  conocerse: la saca pasa por `ISectorSupply.Evacuate`, y `ISectorEvacuation` (Economía) dice a
  `RouteOrderSystem` qué puestos tienen el depósito en evacuación para dejar sus órdenes
  permanentes en espera. El oficial de guardia calla el TRC de un sector con el depósito en
  evacuación y acusa de oficio la alerta de un sector cedido.
- Jefatura de Operaciones del frente (0.0.55, cierre de la fase 4): `FrontOperationsState`
  (`cmb.operations`) guarda por sector la tensión y su desglose, los pasos de cada magnitud, la
  postura que tomó la Jefatura, el veto del mando, la calma, el próximo repaso de cada medida y el
  libro de 24 h (minutos en cada estado, tensión media y máxima, bases de disparos, contactos e
  infectados, bajas y alertas); además la valoración con su permanencia, el anillo horario del índice,
  las competencias delegadas, las propuestas (40), el diario (40), los partes (14), las medidas por
  clase y los totales. `FrontOperationsSystem` (Frontline, orden 40, tras el oficial de guardia) mide
  cada minuto la tensión con `tension.json` y la valoración con `assessment.json`, repasa cada 30
  minutos las siete medidas por sector (cursa lo delegado con las órdenes del mando que ya existen,
  propone lo demás) y da el parte diario a las 0600. La doctrina limita la postura y los refuerzos por
  el TRC del sector. Sin servicios nuevos entre módulos: lee y ordena dentro de Combate.
- Personal de retaguardia y raciones (0.0.56, apertura de la fase 5): `RearPersonnelState`
  (`eco.rear`, en Economía) guarda la filiación de cada efectivo (número, nombre, oficio, origen,
  incorporación, antigüedad en el oficio e instrucción), las plantillas por oficio con las tres
  últimas comidas, el estado de ración, el rendimiento y el hambre, las peticiones al Alto Mando, la
  orden de racionamiento, la prioridad de cada oficio, el diario (80), los partes (7) y los totales.
  `RearPersonnelSystem` (Environment, orden 50) incorpora peticiones y fines de instrucción cada
  minuto, recibe el cupo de intendencia a las 0600 (con la retirada por 48 h sin ración y el parte
  diario) y sirve tres comidas (0700, 1300, 2000) de la cámara de víveres, primero a los oficios con
  prioridad y luego a prorrata. Cada oficio aporta modificadores por fuente (`per.<oficio>`):
  factores que pasan por 1 con la plantilla justa (cadencia manual, prensas, obras, reparación de
  posiciones, velocidad y averías de convoyes, alcance de radio, capacidad de salvamento) y puestos
  extra por excedente (zapadores de obra, puestos de radio, equipos de salvamento); con la plantilla
  justa y ración completa no aporta ninguno, de modo que la partida existente queda igual. Los
  modificadores no se guardan: se recalculan al cargar.
- Especialización y experiencia del personal de retaguardia (0.0.57): cada efectivo lleva su
  experiencia en el oficio (minutos de servicio) y su grado (BISOÑO, TITULAR, VETERANO, DECANO, de
  `experience.json`), y la fecha de alta si está en enfermería. `RearPersonnelSystem` suma cada hora
  la experiencia de quien está en su puesto (por el rendimiento de ración; con INSTRUCCIÓN INTENSIVA
  del oficio y un titular por cada tres bisoños, al doble), asciende de grado, tira los accidentes de
  servicio de los bisoños (riesgo que baja con los días, a la mitad con instrucción y mayor con
  hambre: enfermería de 24 a 72 h o evacuación) y da las altas. La fuerza efectiva del oficio suma el
  rendimiento por grado de quien está en su puesto (menos lo que cuesta instruir) y la pericia (su
  media) añade a la misma fuente factores de desperdicio, consumo y desgaste (prensa manual,
  recuperación, maquinaria, gasóleo de los grupos, combustible y desgaste de la flota, avisos de
  emboscada, salvamento): neutros con todos titulares, como abre la base (10 a 30 días de oficio).
  Las peticiones llegan bisoñas; los traslados de titulares tardan el doble y cuentan doble en el
  cupo; bajas, retiradas y reconversiones toman al de menos experiencia y el reconvertido conserva
  la cuarta parte. Una partida anterior deriva la experiencia del tiempo en el oficio.
- Raciones y moral operativa (0.0.58): `MoraleState` (Combate, guardado `cmb.morale`) lleva la moral
  de cada escuadra (guardada con la guarnición) y la de la retaguardia hacia un objetivo con sus
  factores (fatiga, munición, mando, autonomía del puesto, rancho caliente, golpes por bajas y alivio
  por hordas rechazadas; en la base, estado de ración, orden de racionamiento, plantillas incompletas,
  accidentes y noticias del frente). `MoraleSystem` (Frontline, orden 23) da el paso horario, sirve el
  rancho caliente al frente a las 1300 desde la cámara de víveres y emite el parte de las 0600. El
  nivel de la escuadra multiplica su fuego (`Squad.MoraleFire`, también en las secciones de morteros)
  y el riesgo de bajas en el contacto (`MoraleRisk`, con la fatiga); el de la retaguardia pasa por
  `IRearMorale` (Economía) a `RearPersonnelState`, que multiplica la fuerza efectiva de los oficios,
  el aprendizaje y los accidentes. Combate depende de Economía y no al revés. La RACIÓN
  EXTRAORDINARIA es la cuarta orden de racionamiento. FIRME es neutro: los efectos aparecen solo al
  cambiar de nivel.
- Investigación militar y expedientes (0.0.59): `ResearchState` (Progresión, guardado `prog.research`)
  lleva la Sección Técnica de Investigación: 16 expedientes en cuatro ramas (INF, BAL, TRA, SAN) por
  escalones, cada uno con horas de estudio, material de Base Central, requisitos de su rama y pruebas
  que da un contador de la campaña por su clave (`CampaignCounters`, sin depender de Combate ni de
  Logística). `ResearchSystem` (Environment, orden 60, tras el personal de retaguardia) dedica cada
  hora a la cola el ritmo de la sección (analistas, más uno por SALA DE ANÁLISIS hasta el tope, por
  `research.speed` y por el aprendizaje de la moral de la retaguardia), cierra el expediente
  completado con sus conclusiones por radio, pasa las horas sobrantes al siguiente, avisa una vez de
  cada expediente que reúne sus pruebas y da el parte de las 0700. Las medidas de cada expediente
  cerrado son la fuente `rsc:<id>` del registro de modificadores y se rehacen al cargar. Las órdenes
  ABRIR (cobra el material), PRIORIZAR (el que estaba en estudio conserva sus horas) y ANULAR
  (devuelve todo si no se empezó y la mitad si sí, hasta la capacidad de Base Central) van por la cola
  de la partida.
- Repliegue estratégico y prestigio (0.0.60): `PrestigeState` (Progresión, guardado `prog.prestige`)
  valora la campaña en curso con los méritos de `prestige.json` (un contador de la campaña cada uno,
  con curva lineal o raíz, peso y tope; los deméritos restan) y lleva la hoja de servicios de las
  campañas cerradas. `PrestigeSystem` (Environment, orden 70, tras la Sección Técnica) da parte de
  apertura de la campaña, aplica la bonificación de los EXPEDIENTES DE DOCTRINA en archivo como fuente
  `prs:archive` (por expediente, hasta el tope; se rehace al cargar), retira la solicitud que llega al
  final de su plazo, avisa una vez de que el Alto Mando autoriza el repliegue (jornadas y valoración
  mínimas) y da la valoración diaria de las 0710. La orden va en dos pasos: `RequestRegroupCommand`
  abre el plazo de confirmación por la cola de la partida; la confirmación la ejecuta
  `RegroupService` (Composición, fuera del ciclo), que cierra la campaña con su línea en la hoja de
  servicios (`PrestigeLegacy`), crea la siguiente con la fábrica del anfitrión y una semilla derivada
  del número de campaña (`SeedFor`), la arranca y le aplica el legado: hoja de servicios y artículos
  con `persistsOnRegroup` (los expedientes archivados más los ganados). El anfitrión de Unity
  (`GameManagerHost.Regroup`) retira la campaña cerrada pasando la transcripción a la nueva y la
  archiva en el mismo archivo (`SaveReason.Regroup`); la consola se rehace sobre el núcleo nuevo. Lo
  demás de la campaña no pasa: almacenes, líneas, red, sectores, personal e investigación.
- Expedientes de doctrina (0.0.61): `DoctrineState` (Progresión, guardado y legado `prog.doctrine`)
  lleva la Oficina de Doctrina de `doctrine.json`: oficiales y ritmo de redacción (`doctrine.officers`,
  `doctrine.speed`), un expediente a la vez en la mesa, el avance de cada uno en la campaña y la
  doctrina codificada con la campaña en que se codificó. `DoctrineSystem` (Environment, orden 75, tras
  el Alto Mando) se constituye con la autorización `unl.tab.doctrine` (dos jornadas cerradas) o desde
  el primer minuto si hay doctrina heredada; a cada hora en punto dedica la hora de redacción a la
  mesa, codifica el expediente completo (normas como fuente `doc:<id>`, expedientes de doctrina al
  archivo de Base Central, que el Alto Mando cuenta para su bonificación), anuncia una vez por campaña
  cada expediente con sus pruebas y da el parte diario de las 0720. `DraftDoctrineCommand` pone un
  expediente en la mesa (requisitos codificados y pruebas de la campaña; uno suspendido se reanuda
  con su avance) y `SuspendDoctrineCommand` lo retira. El repliegue pasa el legado de cada servicio
  con `ILegacyParticipant` (Núcleo): `RegroupService` lo recoge de la campaña cerrada en
  `PrestigeLegacy.Carry` y lo entrega a la nueva antes que la hoja de servicios; la doctrina
  codificada y los totales de la oficina pasan, el avance de redacción, las pruebas y los avisos no.
- Árbol permanente de doctrina (0.0.62): `DoctrineTreeState` (Progresión, guardado y legado `prog.tree`)
  lleva la Junta de Doctrina de `tree.json`: normas con uno o varios rangos, coste creciente por rango
  (`Cost × Growth^(r−1)`) en expedientes de doctrina del archivo de Base Central y requisitos de su
  rama. `AdoptDoctrineNodeCommand` adopta el siguiente rango con la pestaña DOCTRINA autorizada: el
  coste sale del archivo (deja de contar para la bonificación `prs:archive` y no viaja con el
  repliegue), los efectos rigen en el acto como fuente `tre:<id>` escalada al rango, el acopio del
  rango se entrega en Base Central y las autorizaciones se conceden en el acto. `DoctrineTreeSystem`
  (Environment, orden 74, antes de la Oficina de Doctrina) abre cada campaña con normas heredadas:
  autoriza la pestaña, concede las autorizaciones de las normas, entrega el acopio de todos sus
  rangos una sola vez (el indicador va en el guardado) y da parte; después da un parte de sesión por
  campaña. El legado pasa los rangos, la campaña de adopción y lo invertido. La norma CRITERIO DEL ALTO
  MANDO multiplica los méritos de la valoración de `PrestigeState` (`prestige.valuation`).
- Cuadro de mando doctrinal (0.0.68): `DoctrineBoardState` (Progresión, `Progression/Doctrine`,
  guardado y legado `prog.board`) lee `board.json`: cuatro áreas (INDUSTRIA DE GUERRA, SOSTENIMIENTO,
  FRENTE, MANDO Y RETAGUARDIA), cada una con sus ramas de doctrina y del árbol; 17 orígenes por prefijo
  de fuente de modificadores (`doc:`, `tre:`, `hon:`, `prs:` permanentes; `rsc:`, `upg:`, `plant:`,
  `per.` de campaña; el resto transitorios, con OTRAS FUENTES de prefijo vacío como último recurso) y
  19 indicadores con su estadística, sentido (`Higher`/`Lower`), escala (`Factor`/`Additive`), objetivo
  de ganancia y peso. El corte (`Cut`) recorre las fuentes en vigor sin asignar memoria
  (`ModifierRegistry.CopySourcesTo`), asigna cada una a su origen por el prefijo más largo, rehace la
  ganancia de cada indicador por origen y la total con `Factor`/`AdditiveOf` del registro, y la separa
  en parte permanente, de campaña y transitoria. La nota de un indicador es su ganancia total contra el
  objetivo (0 a 100); el área pondera sus indicadores y el índice doctrinal es la media de las áreas.
  Un cambio de la ganancia total de al menos el 5 % del objetivo queda anotado con sus dos orígenes que
  más se movieron como causa. La recomendación recorre las áreas de menor a mayor nota y elige la medida
  al alcance (expediente con pruebas o suspendido con la mesa libre, o siguiente rango pagable del
  árbol) que más sube el área, simulando sus efectos sobre el corte. `DoctrineBoardSystem` (Reporting,
  orden 30: al cierre del ciclo, con todas las fuentes del minuto ya puestas) entra en servicio al
  constituirse la Oficina de Doctrina, corta cada hora en punto y en el minuto en que cambia el número
  de medidas en vigor (expedientes codificados más rangos), y da el parte de las 0800 con el asiento
  de la serie de 7 días. `FollowBoardRecommendationCommand` recalcula y atiende la recomendación con
  `DraftDoctrineCommand` o `AdoptDoctrineNodeCommand`; con el identificador esperado rechaza una
  recomendación caducada. El legado pasa el índice de cierre de cada campaña (hasta 8).
- Contratos del Alto Mando (0.0.69): `ContractState` (Progresión, `Progression/Contracts`, guardado y
  legado `prog.contracts`) lee `contracts.json`: el ENLACE DEL ALTO MANDO (jornada y hora del pliego,
  ofertas de base, plazas, crédito inicial, escalones de crédito que suman una oferta, pivote y factor
  de recompensa por punto con su tope) y 13 contratos en cuatro ramas, de tres clases: cifra (`Reach`,
  la subida de un contador desde la aceptación), límite (`Limit`, que un contador no suba más de lo
  admitido en el plazo) y entrega (`Deliver`, un ítem retirado de Base Central con órdenes parciales).
  `ContractSystem` (Resolution, orden 10: tras los sistemas de juego, para que la subida de un contador
  cuente en su mismo minuto) entra en servicio en el primer minuto, cierra cada contrato en curso en el
  minuto en que se cumple, se rebasa o vence, retira las medidas vencidas y remite a la hora del pliego
  un sorteo ponderado sin repetición entre los contratos elegibles (jornada mínima, autorización, sin
  oferta ni contrato en curso, fuera de enfriamiento), con la cantidad de la jornada (crecimiento hasta
  su tope; los límites no crecen). Las ofertas no aceptadas se retiran en el pliego siguiente. Cumplir
  suma crédito, ingresa la recompensa con el factor del crédito fijado al aceptar y pone en vigor sus
  medidas (`hcc:<id>`); incumplir o rescindir resta crédito y aplica su penalización (`hcc:<id>:fail`).
  Las órdenes son `AcceptContractCommand`, `RefuseContractCommand` (sin coste de crédito; enfriamiento),
  `DeliverContractCommand` y `AbandonContractCommand`. Los contadores `prog.contracts.fulfilled` y
  `prog.contracts.failed` alimentan dos méritos del repliegue (CONTRATOS CUMPLIDOS, hasta 6; CONTRATOS
  INCUMPLIDOS, hasta −4) y el cuadro de mando doctrinal cuenta `hcc:` como origen transitorio. El
  legado pasa el crédito y los totales; ofertas, contratos en curso y medidas no.
- Jefatura de Estado Mayor (0.0.70, cierre de la Fase 5): `HqStaffState` (Progresión, `Progression/Staff`,
  guardado y legado `prog.staff`) lee `staff.json` (la JEFATURA con minuto del parte, minuto de revisión,
  horas de espera tras una denegación, margen de los contratos, razón de la asesoría de repliegue y días
  de serie; cuatro competencias delegables: ESTUDIOS, DOCTRINA, CONTRATOS y REPLIEGUE). `HqStaffSystem`
  (Resolution, orden 20: tras el enlace del Alto Mando, para estudiar el pliego en su mismo minuto) entra
  en servicio en el primer minuto con la primera foto de contadores, da el parte de Estado Mayor de las
  0730 (personal, estudios, doctrina, contratos, Alto Mando y la propia Jefatura, con la serie de
  valoración de 7 días) y revisa a los 20 minutos de cada hora cada competencia. Delegada, actúa con las
  órdenes reales del juego: abre el expediente disponible de menos horas hasta llenar la cola
  (`OpenResearchCommand`), atiende la recomendación del cuadro de mando doctrinal
  (`FollowBoardRecommendationCommand`), acepta en cada pliego los contratos que el ritmo medido desde el
  pliego anterior hace cumplibles (cifra con margen, límite sin rebasar, entrega con lo que hay en Base
  Central) y entrega cada hora (`AcceptContractCommand`, `DeliverContractCommand`), y solicita el
  repliegue (`RequestRegroupCommand`, una vez por jornada; la confirmación es del mando) cuando la
  valoración ganada en 24 h cae por debajo de la razón de la media diaria. Sin delegar, eleva una
  propuesta por competencia con su motivo, la mantiene mientras procede (con histéresis: una falta
  pasajera de material no la retira) y la retira si deja de proceder; las de entrega las sustituye un
  pliego nuevo. `ApproveHqProposalCommand` ejecuta la misma orden (APROBADA o SIN EFECTO con el motivo);
  `DeclineHqProposalCommand` la deniega y no se repite hasta pasadas las horas de espera;
  `SetHqDelegationCommand` delega o reasume (delegar retira la propuesta abierta). Las comprobaciones de
  la revisión no asignan memoria cuando nada cambia (`ResearchState.Openable`). El legado pasa las
  delegaciones y las actuaciones acumuladas; la campaña siguiente entra en servicio con ellas.
- Cuadro de veteranos (0.0.63): `CadreState` (Combate, `Combat/Cadre`, guardado y legado `cmb.cadre`)
  lleva los dos cuadros de `cadre.json`: VETERANOS DEL FRENTE (6 plazas, mínimo 15 de experiencia) y
  MAESTROS DE RETAGUARDIA (5 plazas, 1 por oficio, mínimo 20 días en el oficio); las mejoras cambian
  las plazas por `personnel.cadre.front` y `personnel.cadre.rear`. La propuesta se calcula al leerla:
  designados primero (`DesignateCadreCommand`, alterna), después experiencia, combates y número. Al
  repliegue el legado lleva nombre, empleo, experiencia conservada (`min(Tope, x × Retiene +
  Instrucción)`) y hoja de servicio; al abrir la campaña cada veterano RELEVA EN EL SITIO a un hombre de
  la dotación inicial (`GarrisonState.Relieve`, mismo número, plaza y situación, sin flujos aleatorios),
  primero en las plazas de jefe y después de tirador, y cada maestro al menos experimentado de su oficio
  (`RearPersonnelState.Relieve`, origen CUADRO), de modo que la plantilla, la filiación y la secuencia de
  números son las de una campaña sin cuadro. `CadreSystem` (Frontline, orden 28) da el parte de
  incorporación en el primer minuto, sigue la suerte de los incorporados en la relación de bajas (los
  caídos pasan a la relación de caídos del cuadro, que viaja con el repliegue) y avisa cuando el cuadro
  del frente queda cubierto. Una partida anterior a 0.0.63 abre como primera campaña sin cuadro heredado.
- Hitos y medallas (0.0.64): `HonoursState` (Combate, `Combat/Honours`, guardado y legado `cmb.honours`)
  lleva la Junta de Recompensas y el libro de hitos de `honours.json`. Cuatro condecoraciones: CMC por 15
  combates en línea (cupo 6 por campaña), CG al jefe de cada escuadra en posición cuando se rechaza una
  horda (cupo 3), MHC por derecho al herido que vuelve al servicio (sin cupo ni propuesta) y CMB por 30
  días en el oficio de retaguardia (cupo 3). `HonoursSystem` (Frontline, orden 29) propone a la hora en
  punto, cuenta las hordas rechazadas (`cmb.hordes.repelled`) y reúne la junta a las 1900, que concede
  por precedencia y mérito dentro del cupo salvo las reservadas; `HonourOrderCommand` concede en el
  acto, reserva o levanta la reserva, o desestima (no se vuelve a proponer en la campaña). Cada
  condecorado que sirve suma moral a su escuadra (tope 8) o a la retaguardia (tope 6) por
  `IMoraleHonours`, que `MoraleState` añade a sus objetivos. El libro de hitos lleva siete hitos de
  servicio con tres grados (la cifra del servicio es la suma de todas las campañas) y dos menciones de
  campaña con su condición; se abre con el primer repliegue: en la primera campaña solo se lleva la
  cuenta y al abrir la segunda se inscriben los grados alcanzados. Cada grado ingresa expedientes de
  doctrina en el archivo y deja su efecto en vigor como fuente `hon:<id>`. El legado lleva el libro de
  honor, los totales, los grados y la cifra de servicio, y las condecoraciones en servicio de los
  hombres del cuadro de veteranos, que se reasignan a sus nuevos números. El prestigio guarda desde
  0.0.64 la bonificación del archivo tal como regía y la rehace así al cargar.
- Órdenes ejecutivas con enfriamiento (0.0.65): `ExecutiveState` (Progresión, `Progression/Executive`,
  guardado `prog.executive`) lleva el Gabinete del Mando de `executive.json`: dos plazas de orden
  simultánea (más una por nivel de la Oficina de Enlace del Gabinete, `upg.command.cabinet`, que además
  acorta el enfriamiento un 10 % por nivel) y diez órdenes de industria, logística, frente, personal y
  estado mayor, cada una con su autorización del Alto Mando, vigencia, enfriamiento, coste, mantenimiento
  por hora, efectos y secuela al cesar. `ExecutiveOrderCommand` cursa (autorización, en vigor,
  enfriamiento, exclusión por grupo, plaza y coste, en ese orden) o revoca. `ExecutiveSystem`
  (Environment, orden 80) cesa cada orden a su hora, cobra el mantenimiento de la hora y la da por
  caducada si Base Central no lo cubre, aplica la secuela, avisa del fin de la secuela y de la vuelta a
  disponible y anuncia cada nueva autorización una sola vez. Las medidas rigen como fuente `exo:<id>` y
  la secuela como `exs:<id>`; al cargar se rehacen desde el estado. Con el gabinete entran en servicio
  tres estadísticas que no se consumían: `ind.speed` multiplica la cadencia de toda línea industrial,
  `combat.damage` (EFICACIA DEL FUEGO) multiplica el fuego del perímetro y `combat.ammo.use` el gasto de
  cada ráfaga; `personnel.morale.front` y `personnel.morale.rear` suman al término ÓRDENES DEL MANDO de
  la moral de las escuadras y de la retaguardia. `combat.lethality` queda como lo que mide el hospital de
  campaña: la parte de nuestras bajas que muere.
- Incidentes tácticos aleatorios (0.0.66): `IncidentState` (Progresión, `Progression/Incidents`,
  guardado `prog.incidents`) lleva el Centro de Operaciones Tácticas de `incidents.json`: 12 horas de
  calma desde la hora en que abre la campaña, media de 14 h entre incidentes, separación mínima de 6 h y
  hasta dos abiertos a la vez, y once clases de incidente de industria, logística, frente y personal,
  cada una con su autorización, peso en el sorteo, enfriamiento, plazo de respuesta, condición de
  existencias, parte del puesto y de dos a tres opciones con coste, probabilidad de éxito y
  consecuencias en éxito y en fracaso. `IncidentSystem` (Environment, orden 85, tras el Gabinete) tira a
  cada hora en punto la apertura (1/media, flujo `prog.incidents`) y sortea la clase por peso entre las
  posibles; avisa a 30 minutos del plazo y, si vence sin orden, aplica la opción prevista, que nunca
  tiene coste. `ResolveIncidentCommand` cobra el coste de la opción, tira su riesgo con el flujo
  `prog.incidents.outcome` y aplica en el acto las consecuencias: material para Base Central (lo que no
  cabe se pierde), una parte de las existencias perdida, hombres de retaguardia a enfermería con
  `RearPersonnelState.Hospitalize` (los elige el mismo flujo; el alta la da la jefatura de personal) y
  efectos temporales en el registro como fuente `inc:<número>`, que el sistema retira a su hora y que al
  cargar se rehacen desde el estado. `RaiseIncidentCommand` abre una clase concreta fuera del sorteo
  (guiones de campaña, pruebas). `GameConfig.RandomIncidents` (por defecto activado; casilla en
  `GameConfigAsset`) suspende los incidentes aleatorios; se fija al abrir la campaña y se guarda con ella.
  Las pruebas unitarias (`TestGames.Config`) y los escenarios calibrados sin cabeza (`Program.Config`) lo
  desactivan para medir cada sistema contra su CONTROL; `TestGames.WithIncidents` y el escenario de
  incidentes lo activan.
- Inteligencia y reconocimiento (0.0.67): `ReconState` (Combate, `Combat/Recon`, guardado `cmb.recon`)
  lleva la Sección de Reconocimiento de `recon.json`: equipos de cuatro hombres (dos de plantilla y uno
  más por nivel de `upg.front.recon`, estadística `combat.recon.teams`, tope 6) con sus aptos, heridos
  en el puesto de socorro (36 h) y vacantes que cubre la reserva (48 h); la información de cada sector
  (calidad, hora, quién la trajo, contactos previstos de noche con ruido según la calidad, composición
  y plan) y su valor, que cae en línea recta en 24 h; las misiones en curso y el diario. Con su valor
  aplicado (a la hora en punto, redondeado a centésimas y guardado) rige la fuente `rcn:<sector>` con
  `combat.warning.<sector>` (+3 h de preaviso de horda al máximo) y `combat.watch.<sector>` (+15 % de
  vigilancia de los accesos); `PerimeterState` multiplica la vigilancia de cada sector por su factor y
  `ThreatState.HordeWarningOn` suma el preaviso del sector al decidir la horda. Sin información ambas
  son neutras y el frente es idéntico al de 0.0.66. `ReconSystem` (Frontline, orden 4, antes de la
  amenaza) entra en servicio con el enlace del perímetro, repone equipos, da altas y relevos, tira los
  contactos de cada misión con su flujo `cmb.recon` (riesgo por hora por la amenaza del sector, doble
  con horda; las bajas obligan a replegarse con la parte de la información de lo recorrido), deja que
  la patrulla de escucha y el observatorio descubran tras una hora en posición la horda aún no
  anunciada (la Sección de Inteligencia la anuncia en el acto), da las novedades horarias del
  observatorio, cierra cada misión con su información (el sector, los vecinos de la motorizada con la
  mitad de la calidad o todo el frente en el vuelo), aplica el valor y saca el plan de cada sector a la
  hora en punto cuando baja del 30 %, y da el parte de inteligencia de las 1700 si ha tenido actividad. Al anunciarse cada
  horda cuenta el preaviso ganado frente al natural. `ReconMissionCommand`, `RecallReconCommand` y
  `ReconPlanCommand` ordenan, repliegan y planifican.
- Lecturas del último ciclo de la red eléctrica (0.0.51): `PowerGridState` guarda la capacidad,
  la demanda, lo servido, el consumo de gasóleo, las líneas racionadas, deslastradas y sin
  alimentación y la carga de cada grupo, y restituye la acometida restringida al cargar; el panel
  y la dirección de producción leen lo mismo antes y después de cargar.
- Estado de sector (0.0.46): `SectorIntegrityState` (servicio, guardado `cmb.integrity`) lleva por
  sector el índice de integridad, el estado con histéresis, el control del interior y el anillo de
  24 h; `SectorIntegritySystem` (Frontline, orden 25, tras munición y guarnición) mide los cinco
  factores sobre el estado ya resuelto del minuto. `PerimeterSystem` le comunica cada infiltración
  (`Breach`) y lleva el control al parte. La caída la resuelve el sistema de integridad con piezas
  de cada dueño: `GarrisonState.Rout` (repliegue con bajas y armas abandonadas),
  `PerimeterState.Overrun` (posiciones arrasadas) y `EvaluateFlanks` (presión de los vecinos y peso
  de los accesos de flanco), y, sin referenciar Logística, `Economy.ISectorSupply.Abandon` (depósito
  del puesto perdido), cuyo `IsAbandoned` consultan convoyes, órdenes de ruta y puente aéreo.
  `ThreatSystem` y `PerimeterSystem` excluyen al sector caído y desvían sus grupos pendientes al
  vecino en pie más débil. Al cargar, el índice se mide de nuevo con la guarnición, la munición y
  los puestos ya restaurados (Logística se restaura antes que Combate).
- Líneas automáticas (`lines.json`, 0.0.11): tipo de línea por puesto de receta (prensa,
  empaquetado; más adelante fundición, refinería, explosivos, taller) con coste de obra y de
  máquina creciente, máximos y tiempo de cambio de utillaje. Una línea ejecuta su receta en
  continuo con N máquinas en paralelo, limitada por material, hueco y tope de existencias;
  sus textos de estado se guardan en caché para no asignar memoria al alternar estados.
  Desde 0.0.12 los tipos con calor (fundición, refinería) arrancan al 25 % de cadencia y
  alcanzan régimen tras su tiempo de precalentamiento; el calor es estado guardado.
  Desde 0.0.13 un tipo puede tener tasa de rechazo (banco de pruebas del calibre pesado):
  rechazo en unidades enteras con arrastre fraccionario guardado, y cada línea cuenta
  entregado, rechazado y merma para que el lote cuadre exacto.
  Desde 0.0.14 un tipo puede tener riesgo de accidente (planta de explosivos): la tirada usa
  un flujo de `SimulationContext.GetRandomStream` (estado guardado en la instantánea), solo se
  consume en líneas con riesgo y el riesgo depende del llenado del polvorín; un accidente
  abre una parada de seguridad que es estado guardado.
  Desde 0.0.15 la red eléctrica (`Industry/Power`) es un sistema de orden 5 que se ejecuta
  antes de las líneas en el mismo ciclo: marca qué líneas quedan alimentadas (dato derivado,
  no guardado) y las líneas sin energía congelan su ciclo. Solo se guardan los hechos
  (grupos, energía y gasóleo acumulados, disyuntor, temporizadores, prioridades por línea);
  capacidad, demanda y deslastre se recalculan en el primer ciclo tras cargar.
  Desde 0.0.16 cada línea con desgaste lleva su estado de servicio (desgaste, política,
  orden, avería, mantenimiento en curso, repuestos consumidos) guardado; el riesgo de avería
  y el factor de cadencia son derivados del desgaste. Las averías tiran de su propio flujo
  aleatorio (`ind.lines.breakdowns`), solo en líneas con riesgo > 0, para no alterar las
  tiradas de accidentes de la planta de explosivos.
  Desde 0.0.17 la cola de fabricación de cada línea decide su utillaje entre ciclos dentro del
  mismo sistema de líneas (sin sistema propio): las órdenes y su avance se guardan; la
  situación de cada orden se recalcula en el despacho, así que una partida cargada despacha
  igual que la original.
  Desde 0.0.22 el combustible (`Industry/Fuel`) es un sistema de orden 6, tras la red (5):
  la red reparte la carga con el régimen vigente (racionando prioridades BAJA o NORMAL) y
  publica el consumo sin racionar; `FuelSystem` calcula con él la autonomía sobre la reserva de
  flota y, en AUTO, decide el régimen del ciclo siguiente con histéresis. Las salidas del parque
  móvil se despachan desde los sistemas que entregan su servicio (cupo de gasóleo en la red,
  remesas de vainas en el retorno de vainas) a través de `FuelState.Dispatch`.
  Desde 0.0.23 el servicio técnico (`Industry/Workshop`) es un sistema de orden 7, tras el
  combustible: suma horas de marcha a los grupos que entregaron potencia en el ciclo, avanza
  las revisiones en curso, declara revisiones vencidas y averías, programa las debidas (un
  grupo cada vez) y deja en cada grupo su estado (`OutOfService`, `FuelFactor`) para la red del
  ciclo siguiente; los kilómetros de los vehículos los anota `FuelState.Dispatch`, que cancela
  la salida de un vehículo averiado.
  Desde 0.0.24 el diagnóstico (`Industry/Diagnostics`) es un sistema de la fase Reporting
  (orden 21, tras la telemetría): muestrea en cada ciclo qué frena a cada línea (las líneas
  dejan su límite de carga en `TryStart`), pliega cada minuto una media móvil de una hora y
  analiza causa raíz y recomendación sin asignaciones. Las recomendaciones con orden directa se
  ejecutan con `ApplyRemedyCommand`, que reutiliza las órdenes de líneas, red e Intendencia
  dentro del mismo ciclo; el análisis se recalcula al cargar, así que no se guarda.
  Desde 0.0.25 la dirección de producción (`Industry/Directorate`) es el sistema de orden 22,
  tras el diagnóstico: con competencias delegadas por el mando ejecuta las órdenes sin obra del
  diagnóstico, ordena la obra del cuello de botella principal (con el grupo electrógeno delante
  si la red no la soporta y un acopio con plazo según el ritmo de suministro, paradas de los
  consumidores y cuadrillas manuales), levanta las líneas que el mando le encarga sin material
  (antes que sus obras propias) y fija topes de equilibrio por horas de consumo. El diagnóstico
  sigue la cadena del gasóleo cuando el racionamiento frena líneas (ampliar o construir la
  refinería de diésel, prioridad ALTA para la destilación y el bombeo). Las obras
  de almacén se piden a Progresión por la interfaz de Core `IUpgradeWorks`. Sigue en marcha
  fuera de línea. Con ella cierra la fase 2: el escenario sin cabeza `Phase2Campaign` juega 168 h
  con reinicios desde disco y una ausencia de 30 h gobernada por la dirección.
  Desde 0.0.21 las plantas (`Industry/Plants`) son un sistema de orden 8 (tras la red, antes
  de las líneas): suman horas-máquina por ciclo completado, anuncian los hitos 10/25/50/100 y
  avanzan las reformas que ordena el mando. Mientras dura una, las líneas de su tipo quedan en
  REFORMA con el ciclo congelado y sin carga eléctrica; al concluir, sus efectos entran como
  fuente de modificadores `plant:<línea>` sobre el prefijo de estadísticas de la línea y
  autorizan utillaje nuevo. Solo se guardan horas, nivel reformado, obra en curso e hito
  anunciado; nivel, fuentes de modificadores y factores de línea se reconstruyen al cargar.
  Desde 0.0.18 el reciclaje de vainas (`Industry/Recycling`) es un sistema de orden 3 (antes
  de la red y de las líneas): entrega las remesas del frente por `ProductionDelivery` como
  cualquier producción. El material recuperado (categoría `Salvage`) solo entra por remesas
  o por el banco de pruebas: el cargador rechaza recetas que lo produzcan.
- Contratos entre módulos sin dependencia directa: `IUnlockQuery` (Core) lo implementa el
  estado de autorizaciones y se publica con `ServiceRegistry.Alias<T>()` (no se duplica en
  guardado ni en la huella).
- `ModifierRegistry` (`SimulationContext.Modifiers`): modificadores por fuente
  (`upg:<id>`, `plant:<línea>`, `sec:<id>`, doctrina, órdenes). Valor = (base + Σadd) × (1 + Σpct) × Πmul.
  Los sistemas comparan `Revision` para recalcular solo cuando algo cambia.
  `CopySourcesTo` copia las fuentes en vigor, en orden ordinal, sin asignar memoria (cuadro de mando).

- Red de audio táctica (0.0.72): `audio.json` (`AudioDefinition`, prefijo `aud.`) define cuatro canales con su
  ajuste de volumen, voces y atenuación, doce señales sintetizables por segmentos (onda, frecuencia y barrido,
  armónico, envolvente, repeticiones, banda de radio o de graves, bucle), cinco disparadores por parte de radio
  (redes, intervalo de precedencia, texto, espera y prioridad) y tres lechos de ambiente (constante o según el
  tráfico de una red en la última hora). `AudioCatalog` lo resuelve por índices. En Presentación, `AudioSynth`
  sintetiza cada señal en muestras deterministas y `AudioDirector` decide en cada cuadro, sin asignaciones, qué
  suena: señal del tablero de alertas y su recordatorio, disparadores de los partes nuevos con espera,
  prioridad y voces, niveles de ambiente y atenuación por rango. `TacticalAudioPlayer` (UI) lo lleva a
  `AudioSource`. La red solo lee el registro, el tablero y los ajustes: la simulación no cambia.

- Ajustes de mando (0.0.71, inicio de la Fase 6): `settings.json` (`SettingDefinition`, prefijo `set.`)
  define 33 ajustes de la consola (36 desde 0.0.72, 46 desde 0.0.73, 47 desde 0.0.74, 48 desde 0.0.75, 50 desde 0.0.76, 51 desde 0.0.77, 52 desde 0.0.78, 55 desde 0.0.79) en seis secciones (AUDIO, PANTALLA, RADIO, CAMPAÑA, RENDIMIENTO, TECLADO) y cuatro
  clases: interruptor, cifra con intervalo, paso y unidad, lista de opciones y atajo de teclado.
  `CommandSettings` (`SaveSystem/Settings`, C# puro) guarda los valores en matrices indexadas (lecturas
  sin asignaciones por cuadro), los ajusta al paso y al intervalo, recorre las listas en círculo y
  reasigna atajos por intercambio: la acción que tenía la tecla pasa a la que deja la otra, de modo
  que nunca hay dos atajos en una tecla; ESC queda reservada para cerrar el panel. El archivo
  `ajustes.json` (`SettingsService`, en `persistentDataPath/Settings`, aparte de la campaña) guarda solo
  lo que se aparta del reglamento con su esquema; al cargar se reparan los valores inadmisibles con
  aviso (fuera de paso, opción o tecla desconocida, atajo repetido), un archivo ilegible se sustituye
  por su respaldo y se reescribe, y uno de esquema ajeno se aparta. Los ajustes no entran en la
  simulación: ni en la partida guardada ni en la huella.

- Gráficas de tendencia (0.0.74): `trends.json` (`TrendDefinition`, prefijo `trd.`) define las
  resoluciones del registrador (TÁCTICA: una muestra cada 10 min durante 24 h; OPERACIONAL: cada hora
  durante 7 jornadas, con las muestras del ajuste lineal) y 24 series en cinco áreas (INDUSTRIA,
  LOGÍSTICA, FRENTE, RETAGUARDIA, MANDO), cada una con su indicador, modo (nivel o ritmo por N horas),
  unidad, decimales, escala, tope y un umbral de reglamento por abajo o por arriba.
  - Indicadores (`Core.Trends.GaugeRegistry`, servicio del contexto `Gauges`): lecturas de solo
    lectura por clave. El núcleo aporta la familia `counter:<clave>` (contadores de campaña); Economía,
    `stock:<artículo>` (existencias de Base Central); Industria, `ind.power.load`; Logística,
    `log.convoys.active`; Combate, `cmb.integrity.mean`/`worst`, `cmb.endurance.worst`, `cmb.men` y
    `cmb.morale.rear`/`front`. Solo valen magnitudes que viajan con la partida o se derivan de ella:
    el tráfico de radio acumulado no se guarda y se descartó como indicador, porque tras cargar daría
    otro ritmo y rompería la huella de la gemela.
  - `Simulation.Trends.TrendModule` se instala el último (con todos los indicadores registrados) y,
    con catálogo, registra `TrendState` (servicio, guardado `sim.trends`) y `TrendSystem` (fase de
    informes, orden 900: el último del ciclo). Cada minuto de campaña mide las resoluciones cuyo
    intervalo lo divide, en anillos `float` por serie (sin asignaciones; unos 0,8 µs las 24 series).
    Los ritmos guardan la lectura anterior; un hueco (catálogo con otro intervalo) deja casillas en
    blanco y no da ritmo a través de él. Restaurar con una resolución retirada o con otro intervalo
    descarta su historia con aviso; con menos casillas se quedan las más recientes; series retiradas
    y muestras ilegibles, con aviso. La huella cuenta cada muestra con un solo NaN para los huecos.

- Registro de campaña (0.0.80): `records.json` (`RecordDefinition`, prefijo `rec.`) define 29 cifras en las
  cinco áreas de TENDENCIAS: acumulados de contadores de campaña (munición fabricada, carga entregada por
  convoyes y puentes aéreos, convoyes siniestrados, bajas propias…), máximos y mínimos de niveles (carga de
  la red, integridad mínima, moral mínima…), rachas de jornadas limpias (sin siniestros, sin perder sector)
  y el tiempo sostenido. Cinco cifras de cabecera; las adversas tienen peor jornada en vez de mejor.
  - `Simulation.Records.RecordModule` se instala tras el registrador de tendencias y, con catálogo, registra
    `RecordState` (servicio, guardado `sim.records`, huella y legado del repliegue) y `RecordSystem` (fase
    de informes, orden 910). Una pasada por minuto de campaña: lee cada cifra como suma escalada de sus
    indicadores (`GaugeRegistry`); cada 10 minutos, los niveles para máximos y mínimos con su hora; a las
    00:00 cierra la jornada: diario (anillo de 30 jornadas), medias, mejor o peor jornada, rachas, y emite
    el PARTE DE CAMPAÑA (cifras de la jornada, acumulado en campaña, marcas batidas con la anterior y si
    superan las de todas las campañas, rachas largas cada cinco jornadas).
  - El registro se abre en su primer ciclo, no al inicializar: una partida anterior a la 0.0.80 cargada
    lo abre con la lectura de ese momento y mide esa jornada en parte; lo acumulado antes no cuenta como
    jornada. Las lecturas no se guardan (se derivan de los contadores); sí la apertura de la jornada, las
    sumas, las marcas, los extremos, las rachas y el diario.
  - Legado (`ILegacyParticipant`): con el repliegue, la campaña pasa a la hoja histórica (12 campañas, la
    más reciente primero) con sus jornadas, horas y totales; los totales y las jornadas de todas las
    campañas y la mejor jornada de cada cifra con su campaña siguen aunque la campaña salga de la hoja. El
    número de campaña lo da el indicador `prog.campaign` del repliegue estratégico.
  - Logística suma el contador `log.convoys.hit`: un convoy siniestrado cuenta una vez, la primera vez que
    pierde carga en su servicio.

- Tiempo en el teatro y saturación de rutas (0.0.81): `weather.json` (`WeatherDefinition`, prefijo `wx.`)
  define siete estados (DESPEJADO, CUBIERTO, LLUVIA, NIEBLA, TEMPORAL, HELADA, VIENTO FUERTE) con gravedad
  0-3, duración mínima y máxima en horas, fases del día en que pueden empezar (la niebla al alba o de noche,
  la helada al ocaso o de noche), transiciones ponderadas y efectos en porcentaje sobre estadísticas que ya
  leen los sistemas: `log.speed`, `log.speed.track` (nueva, solo pistas de tierra), `log.risk`,
  `log.breakdown`, `log.fuel.use`, `log.air.threat`, `log.air.scatter` (nueva, dispersión de los
  lanzamientos), `log.radio.range`, `combat.watch` y `combat.fort.decay` (nueva, desgaste por intemperie).
  El temporal suspende los despegues (`log.air.grounded`, aditiva).
  - `Simulation.Weather.WeatherModule` registra `WeatherState` (servicio, guardado `sim.weather`, huella,
    indicadores `sim.weather.severity` y `sim.weather.hours`) y `WeatherSystem` (fase de entorno, orden
    20, red de mando, voz de CENTRO DE OPERACIONES). Una pasada por minuto: abre en su primer ciclo con el
    estado inicial; sortea la duración del estado (flujo `sim.weather`) y elige el siguiente entre los que
    pueden empezar en la fase de la hora del cambio, de modo que la previsión publicada siempre se cumple;
    avisa una hora antes de un estado serio; pone los efectos como fuente `sim.weather` de modificadores.
    Historial de 24 estados y minutos y veces por estado.
  - `GameConfig.DynamicWeather` (por defecto sí; `GameConfigAsset` lo expone): sin él rige despejado en
    silencio. Las configuraciones de prueba y del ejecutor sin cabeza lo fijan para que ningún escenario
    anterior cambie de resultado; el régimen viaja con la partida guardada.
  - Puente aéreo: `AirliftResult.Grounded` (VUELOS SUSPENDIDOS POR EL TIEMPO) en `AirOps.Launch`, el
    modelo y la política automática (que queda en espera con ese motivo); `AirPlanner.Accuracy` acepta el
    factor de dispersión. Perímetro: el desgaste por intemperie se multiplica por `combat.fort.decay`.
  - Saturación: cada firme admite convoyes en marcha sin estorbarse (`RoadClasses.Capacity`: autovía 8,
    carretera 5, pista 3); por encima la marcha cae a 1 / (1 + 0,5 × exceso relativo). `ConvoySystem`
    recuenta `RouteEdgeState.Traffic` al empezar el minuto (rige la congestión de todo el minuto) y al
    cerrarlo (lo que muestra el plano y se guarda); `RouteNetworkState.SpeedOn` aplica congestión y
    `TrackFactor`.
- Ayuda contextual y glosario (0.0.75): `glossary.json` (`GlossaryDefinition`, prefijo `glo.`) define
  tres clases de entrada. `Section`: nueve secciones con las pestañas de las que son ayuda (MAPA comparte
  la de LOGÍSTICA y HONORES la de ARCHIVO); toda pestaña con atajo tiene la suya. `Term`: 101 términos
  redactados con voz, título, alias, remisiones, lectura opcional de un indicador (`GaugeRegistry`) con
  unidad, decimales y escala, y serie de TENDENCIAS. `Source`: 21 tablas del catálogo de las que se derivan
  153 fichas (sectores, puestos, líneas, grupos electrógenos, artículos, instalaciones de almacenamiento,
  vehículos, escuadras, empleos, oficios, infectados, reconocimiento, estados, niveles de TRC, fatiga,
  moral, veteranía, bandas y fases de amenaza, explotación y grados de sostenimiento), cada una con su
  término principal y un calificativo para los niveles ambiguos ("TRC BAJO", "MORAL ALTA").
  - `GlossaryCatalog` (Data, C# puro) resuelve el glosario una vez: reparte las formas reconocibles por
    precedencia (primero los términos redactados por sección y orden, después las fuentes por orden) y
    anota cada forma cedida ("FORMA 'PN' DE … CEDIDA A …": el sector se queda la sigla de su puesto).
    Las fichas derivadas toman sigla, nombre y descripción del catálogo y remiten a su término, que las
    lista. `GaugeKeys` (Data) valida las claves de indicador de TENDENCIAS y del glosario con una sola
    regla; Combate suma las familias `integrity:<sector>` y `endurance:<sector>`.
  - `GlossaryValidator` exige descripción de sección y pestañas con atajo, sin repetir y todas cubiertas;
    definición de hasta 700 caracteres y voz de hasta 40; formas de dos caracteres con una letra como
    mínimo y sin dueño doble; remisiones a términos existentes, sin repetir y no a sí mismo; indicador
    válido para cada lectura y serie conocida; cada tabla derivada una sola vez y calificativo cuando el
    nombre no puede reconocerse solo.
  - `Core.Text.TextFold` pliega mayúsculas y acentos (lo comparten la búsqueda de la radio y el
    glosario). `Presentation.GlossaryMatcher` lee un texto por palabras (letras y cifras: "AMT-2/CE" son
    AMT, 2 y CE) con un diccionario por la huella de la primera palabra; en cada palabra gana la forma más
    larga ("TRC BAJO" antes que "TRC") y los tramos no se solapan. Sin asignaciones por texto
    (≈1 µs por parte de radio).

- Instrucción inicial (0.0.76): `instruction.json` (`InstructionDefinition`, prefijo `ins.`) define 13 pasos
  en orden, de LA RED DE RADIO a PRENSA DE FUSIL, cada uno con rótulo, orden, motivo, pestaña donde se
  cumple, términos del glosario que enseña y de uno a cuatro objetivos comprobables (18 en total) de tres
  clases: indicador (`GaugeRegistry`, "al menos" o "subida desde el inicio del paso", con cifra, unidad y
  decimales), autorización concedida y hecho de consola (parte elegido, pausa, cadencia con alternativas
  "X2|X4", pestaña abierta, ayuda abierta, remisión seguida, serie llevada a la gráfica, anotación en el
  libro de guardia, campaña guardada, ajustes abiertos, acuse de alertas).
  - `InstructionValidator` exige orden único, textos dentro de sus topes, pestaña conocida, términos
    redactados del glosario sin repetir, de 1 a 4 objetivos y, por clase, indicador válido (`GaugeKeys`)
    con cifra positiva, autorización existente o hecho con el argumento que admite.
  - `Presentation.InstructionModel` (C# puro) sigue el primer paso pendiente: toma la línea base de los
    indicadores al empezarlo (las subidas cuentan desde ahí), resuelve cada lectura una vez, fija los
    objetivos cumplidos (no se pierden si el indicador baja) y anota el paso con su hora de campaña;
    los pasos siguientes ya cumplidos se anotan en cascada. Los hechos de consola solo cuentan para el
    paso en curso. OMITIR PASO, TERMINAR INSTRUCCIÓN (pide confirmación) y REPETIR INSTRUCCIÓN.
    Evaluar el paso en curso cuesta ≈0,3 µs y no asigna memoria sin cambios.
  - `SaveSystem.Instruction.InstructionService`: el avance (`instruccion.json`, en la carpeta de los
    ajustes) se guarda aparte de la campaña, con respaldo y cuarentena como los ajustes: la instrucción
    es del mando, no de la partida, y no entra en la huella.

## 3. Presentación (Puesto de Mando)

```
 GameManager ──lee──▶ CommandCenterModel (C# puro, Retaguardia.Presentation) ──lee──▶ vistas UI Toolkit (Retaguardia.UI)
      ▲                                                                                    │
      └──────────────────────── ISimCommand por la cola de órdenes ◀──────────────────────┘
```

- **Modelos de vista en C# puro** (`Scripts/Presentation`): `TopBarModel` (indicadores con
  umbrales 80 %/100 %), `ClockModel`, `RadioConsoleModel` (reconstrucción solo con partes
  nuevos, filtros, alerta pendiente), `TabsModel` (pestañas habilitadas por autorizaciones),
  `CommandPanelModel`, `ArchiveModel`, `IndustryPanelModel`, `PlannerModel` (lista de materiales y
  órdenes de cadena), `LinesModel` (obras de línea, utillaje, máquinas, topes),
  `WarehouseModel` (árbol de depósitos con prioridad y límite), `RecyclingModel` (remesas, patio de acopio y vainas servidas), `DockModel` (muelle, equipos,
  reglas de paletizado y manifiesto por vehículo), `FactoryFlowModel` (0.0.20: plano de fábrica
  con un nodo por línea, puesto manual en uso, muelle y remesas; columnas por escalón de la
  cadena, flujos por material con semáforo verde/ámbar/rojo/gris, balance de materiales de la
  última hora, línea LIMITANTE, filtro de cadena por caja y ficha de inspección con órdenes;
  revisión estructural para que la vista solo rehaga el árbol cuando cambian nodos o flujos),
  `PlantsModel` (0.0.21: nivel y avance por planta, pista de hitos, efectos vigentes y bloque
  de reforma con estado de la orden), `FuelModel` (0.0.22: parque de combustibles con marca de
  reserva, balance de la última hora, autonomía, régimen, refinería, perímetro y servicios del
  parque móvil; firma de refresco para no rehacer textos sin cambios), `WorkshopModel` (0.0.23:
  existencias de repuestos, rodamientos y filtros, producción del taller frente a la demanda
  de las revisiones, programación y ficha por grupo y vehículo con uso, estado y material),
  `DiagnosticsModel` (0.0.24: utilización media, cuello de botella principal con su orden, parte
  vigente, recursos que frenan con su balance y fila por línea con el reparto de capacidad en
  cinco tramos, freno, causa raíz y recomendación; las fichas de línea, el plano de fábrica y el
  tablero reciben el mismo diagnóstico), `DirectorateModel` (0.0.25: competencias delegadas,
  cobertura, acopio en curso con su plazo y líneas paradas, encargo del mando, próxima obra, topes
  de equilibrio y diario), `RouteMapModel` (0.0.26: plano normalizado, rutas con banda de riesgo
  y estado, itinerario por sector con desvío, zapadores y firma de repintado), `FleetModel`
  (0.0.27: plazas, naves, surtidor, repostaje, capacidad lista, unidades, altas en cola con
  alta estimada y tipos con su motivo de bloqueo), `ConvoyModel` (0.0.28: puestos con itinerario,
  depósito y motivo de bloqueo del despacho, composición de la próxima orden rápida y convoyes con
  fase, llegada estimada y avance; 0.0.29: editor del manifiesto, encaje en la flota y reparto por
  vehículo; 0.0.30: riesgo de contacto de ida y vuelta por itinerario y fase, escolta lista,
  riesgo restante e incidencias por convoy y resumen de emboscadas, averías y pérdidas; 0.0.31:
  política de escolta, escoltas listas con su dotación, cobertura por puesto y balance de
  combates; `FleetModel` añade la dotación de munición por unidad), `DepotModel` (0.0.32: obra,
  existencias, guarnición y registro por depósito, abastecimiento, destacamento y repliegue con su
  motivo de bloqueo y convoyes cortos a los puestos servidos),
  `RouteOrderModel` (0.0.33: autonomía y consumo por puesto, órdenes permanentes con disparo,
  condiciones, llenado, espera y registro, y borrador de nueva orden con su motivo de bloqueo),
  `AirliftModel` (0.0.34: helicópteros con situación, depósito y chasis, política y equipos de
  lanzamiento, por puesto zona de toma, vuelo, situación por tierra, fuego antiaéreo, autonomía
  y carga del próximo vuelo con sus bloqueos, y vuelos en curso con fase y avance),
  `RepairModel` (0.0.35: fosos, ritmo y política del taller, trabajos con avance, espera y
  material, y unidades del parque con chasis, revisión, efectos del desgaste y presupuesto o
  bloqueo de AL TALLER),
  `LogisticsMapModel` (0.0.36: plano a escala con rutas, anillos de autonomía, convoyes, vuelos e
  incidencias por capas, situación, ficha de la selección con órdenes desde el plano y lista de
  incidencias recientes; 0.0.37: vías sin abrir, obras en curso y orden de obra en la ficha),
  `RoadWorksModel` (0.0.37: cola de obras, reparto de zapadores, puntos únicos de fallo y
  catálogo con efecto, coste, plazo, estado, avance e impacto calculado por supuesto),
  `SalvageModel` (0.0.38: equipos de recuperación, política de salida, restos con contenido,
  vida, itinerario y riesgo, y órdenes RECUPERAR, REPLEGAR y DAR DE BAJA; capa SALVAMENTO del
  plano con restos y equipos),
  `TransitRadioModel` (0.0.39: unidades en ruta con contacto y lo último que se sabe de ellas,
  tráfico de la red, cobertura y huecos, cadencia y repetidores con la cobertura que aportan;
  capa RADIO del plano con anillos de alcance y niebla de guerra),
  `SupplyChainModel` (0.0.40: estado logístico, artículos con caudales y cobertura por eslabón,
  partes logísticos y Jefatura con delegaciones, vetos y diario),
  `PerimeterModel` (0.0.41: pestaña FRENTE con tarjetas de sector, accesos y posiciones del sector
  seleccionado con sus órdenes, parte de situación y contactos recientes; desde 0.0.42 con
  `GarrisonPanel`: reserva, escuadras del sector con su plantilla y órdenes de formación; desde
  0.0.43 con la composición de la reserva, el mando y la veteranía de cada escuadra, el hombre de
  cada plaza con su ficha y la relación de bajas; desde 0.0.44 con `ThreatPanel`: fase,
  composición, picos, hordas, preaviso, plan de alerta, registro de la Sección y archivo de
  hordas, y la marca de inteligencia de cada sector; desde 0.0.45 con `AmmunitionPanel`: munición
  a mano, gasto de 24 h, depósito y días al gasto por calibre del sector seleccionado, y el estado
  de munición de cada escuadra y de cada sector; desde 0.0.46 con `SectorStatusPanel`: estado,
  índice con sus umbrales, factores con el limitante, control del interior, riesgo de caída,
  historial de 24 h y balance de la caída, y el estado de cada tarjeta; desde 0.0.47 con
  `RecoveryPanel`: infestación, planes, composición de la fuerza con la fuerza propuesta,
  estimación de la relación de fuerzas y la probabilidad, operación en curso, consolidación e
  historial; la elección de plan y fuerza vive en el modelo y la orden sale de él; desde 0.0.48
  con `EndurancePanel`: tiempo restante de combate del sector con su nivel, umbrales, calibre que
  limita, previsión, calibres, escuadras, historial de 24 h y frente, y la marca TRC de cada
  tarjeta; desde 0.0.49 con `FireSupportPanel`: presión del sector con su motivo y la mitigada por
  el fuego, secciones en alcance con la sugerida, elección de misión y sección con la previsión y el
  bloqueo de la orden, misiones en curso, plan automático, frente e historial; la orden sale del
  modelo, y la marca de fuego de cada tarjeta; desde 0.0.50 con `FatiguePanel`: peor escuadra,
  equilibrio de la postura, reserva de rotación, ficha por escuadra con nivel, ritmo, efectos y
  las órdenes de descanso, vuelta y relevo con su aviso, rotación automática, relevos en curso,
  frente, historial y totales, y la marca de fatiga de cada tarjeta; desde 0.0.51 con
  `StrategicPanel`: grado y progreso con sus marcas, factor desglosado, bonificaciones completas y en
  vigor, producción, efectos medidos, explotación con sus órdenes, factor por hora, frente,
  historial y totales; la orden sale del modelo, y la marca del grado de cada tarjeta; desde 0.0.52
  con `FrontMonitorPanel`: una tarjeta por sector con estado e integridad, escalón de amenaza con
  los contactos por hora previstos, tiempo restante de combate, una barra por calibre en uso con lo
  del sector, lo que va en camino y las marcas de nivel, escuadras con su estado, munición y
  fatiga, grado sostenido, plan del convoy urgente y del puente aéreo, lo que va en camino y la
  última orden; orden del anillo o por urgencia y el botón de convoyes urgentes a los sectores en
  alerta; las órdenes salen del modelo; desde 0.0.53 con la alerta sin acuse más grave de cada
  tarjeta),
  `AlertBoardModel` (0.0.53: banda con la alerta más grave sin acuse y parpadeo con O o Z, cola de
  alertas abiertas por acuse, precedencia y antigüedad con su plazo de elevación, repetición o
  remisión, estadística de acuses, señal sonora pendiente que se toma una vez, silencio del puesto y
  las órdenes de acuse; desde 0.0.72 los tres tonos son señales de `audio.json`; `RadioConsoleModel.QuietRoutine`
  atenúa la rutina con una O o Z sin acuse),
  `EvacuationPanel` (0.0.54, dentro de `PerimeterModel`: estado y riesgo de caída del sector,
  previsión de cada plan con el depósito, las escuadras y el estado de ahora, lo que exige y por qué
  no se puede ordenar; con la operación en curso, saca, escalones, siguiente en salir, bajas y
  SUSPENDER; registro y totales; el monitor marca EVACUANDO o CEDIDO en la tarjeta),
  `FrontOperationsPanel` (0.0.55, dentro de `PerimeterModel`: valoración e índice con tendencia,
  tensión de cada sector ordenada, competencias con DELEGAR o RETIRAR, propuestas con APROBAR y
  DESESTIMAR, último parte con el balance por sector, partes anteriores, diario, totales y tiempo por
  escalón; las órdenes van por la cola de la partida),
  `PersonnelModel` (0.0.56, pestaña PERSONAL: cámara de víveres con barra, balance diario, estado de
  ración y próxima comida; una fila por oficio con plantilla, barra con la marca de la plantilla,
  rendimiento, efectos vigentes y su horquilla, y PEDIR, BAJA, CEDER/RECIBIR y PRIORIDAD; peticiones
  con ANULAR, órdenes de racionamiento, último parte, filiación y diario; desde 0.0.57, veteranía por
  grado, pericia y sus efectos, próximo ascenso, instrucción, traslados de titulares, enfermería y
  accidentes; desde 0.0.58, `MoraleModel` con la moral de la retaguardia y de las escuadras, el rancho
  caliente por sector, las escuadras más bajas, el parte y los cambios de nivel; desde 0.0.63,
  `CadreModel` con el cuadro de veteranos: plazas con barra, reglas, propuesta con DESIGNAR o RETIRAR
  DESIGNACIÓN, incorporados con su suerte, relación de caídos, diario y totales entre campañas),
  `ResearchModel` (0.0.59, pestaña INVESTIGACIÓN: sección con analistas, ritmo y factores; expediente
  en estudio con barra y cierre previsto; cola con PRIORIZAR y ANULAR; ramas con sus expedientes por
  escalón, situación, pruebas con barra, horas, material, medidas, conclusiones y ABRIR; medidas en
  vigor, parte, diario y totales),
  `PrestigeModel` (0.0.60, pestaña ARCHIVO: campaña, valoración con barra y condiciones, méritos con
  su aportación y tope, archivo de doctrina con la bonificación en vigor y la que quedaría tras el
  repliegue, solicitud con su plazo, hoja de servicios y diario del Alto Mando),
  `DoctrineModel` (0.0.61, pestaña DOCTRINA: oficina con oficiales, ritmo y barra de doctrina
  codificada, campaña y legado; mesa de redacción con SUSPENDER; ramas con sus expedientes por
  escalón, situación, pruebas de la campaña con barra, horas, expedientes que ingresa, normas, tesis y
  REDACTAR o REANUDAR; doctrina en vigor, parte, diario y totales entre campañas),
  `DoctrineTreeModel` (0.0.62, árbol de la pestaña DOCTRINA: Junta con el archivo, rangos con barra y
  bonificación del archivo que se resiente; campaña, acopio entregado y legado; ramas con sus normas,
  rango, situación, lo que rige, siguiente rango con su coste y ADOPTAR; normas en vigor, diario y
  totales),
  `HonoursModel` (0.0.64, pestaña HONORES, F10: junta con la próxima reunión, cupo de cada condecoración
  con barra, moral de los condecorados, propuestas en el orden de la junta con CONCEDER, RESERVAR y
  DESESTIMAR, condecorados de la campaña con su suerte, libro de hitos con grados, barra, efecto y
  menciones con su condición, libro de honor, diario y totales),
  `ExecutiveModel` (0.0.65, panel del Gabinete en la pestaña MANDO: plazas en uso y enfriamiento,
  órdenes en vigor y secuelas, cada orden con su rama, situación con barra, medidas, secuela, condiciones
  y CURSAR o REVOCAR con la razón si no se puede; diario y totales),
  `IncidentModel` (0.0.66, panel del Centro de Operaciones Tácticas en la pestaña MANDO: incidentes
  abiertos con su parte, plazo con barra y aviso de los últimos 30 minutos, cada opción con su coste, su
  riesgo, sus consecuencias en éxito y fracaso, la marca de la que se aplica sin orden y la razón si Base
  Central no la cubre; efectos en vigor, cadencia, diario y totales),
  `ReconPanel` (0.0.67, Sección de Reconocimiento en la pestaña FRENTE: equipos con aptos, heridos y
  vacantes; información de cada sector con su barra, vigencia, efectos, misión en curso y plan; misiones
  del catálogo para el sector seleccionado con coste, calidad, riesgo, ventana y la razón si no salen,
  ORDENAR y PLAN; misiones en curso con avance y REPLEGAR; diario y totales),
  `DoctrineBoardModel` (0.0.68, modo CUADRO DE MANDO de la pestaña DOCTRINA: índice doctrinal con
  barra y variación en 24 h, serie, parte permanente, de campaña y transitoria, aviso de dependencia o
  de indicadores en pérdida; recomendación con su razón y REDACTAR, REANUDAR o ADOPTAR; cada área con su
  nota, serie y sus indicadores con ganancia total, desglose por nivel, tres orígenes principales y
  nota; orígenes del último corte, cambios con causa, parte y cierre de campañas anteriores),
  `ContractModel` (0.0.69, panel CONTRATOS DEL ALTO MANDO de la pestaña ARCHIVO: crédito con barra,
  ofertas por pliego y factor de recompensa, plazas y próximo pliego; ofertas con objetivo, recompensa,
  penalización y ACEPTAR o REHUSAR; contratos en curso con avance, plazo, ENTREGAR y RESCINDIR; medidas
  en vigor, libro, diario y totales),
  `HqStaffModel` (0.0.70, panel JEFATURA DE ESTADO MAYOR de la pestaña MANDO: competencias con DELEGAR o
  REASUMIR, propuestas al mando con APROBAR o DENEGAR, parte de Estado Mayor, serie de valoración,
  asesoría de repliegue, diario, legado y totales),
  `SettingsModel` (0.0.71, panel AJUSTES DE MANDO: secciones con su cuenta de cambios, una fila por
  ajuste con valor, barra, reglamento y descripción; reasignación de atajos con captura de tecla,
  restablecer ajuste, sección o todo con confirmación; estado del archivo), `ShortcutMap` (tecla →
  acción, rehecho solo al cambiar la revisión de los ajustes) y `SettingsBridge` (filtro y tope de
  líneas de la radio, silencio y parpadeo de las alertas); desde 0.0.72 la sección AUDIO muestra el
  estado de la red de audio (`SettingsModel.AudioNote`, resumen del director una vez por segundo),
  `AudioDirector` y `AudioSynth` (0.0.72, red de audio táctica en C# puro),
  `ProductionDashboardModel`. Todo texto, umbral y estado visual se decide aquí y se
  prueba sin Unity (`PresentationTests`, escenario sin cabeza del Puesto de Mando).
- **Vistas UI Toolkit construidas en C#** (`Scripts/UI/Runtime`), sin UXML: el árbol se
  crea una vez y luego solo se actualizan textos, clases y anchos (sin asignaciones por
  cuadro salvo texto que cambia). `CommandCenterHost` se crea solo tras cargar la escena,
  genera `PanelSettings` en tiempo de ejecución (escala con pantalla, referencia 1920×1080)
  y refresca reloj/radio cada cuadro y el resto a ≈10 Hz.
- **Estilo**: una hoja `Resources/Retaguardia/UI/CommandCenter.uss` (variables en `.cc-root`)
  importada por el tema `CommandCenterTheme.tss` junto al tema por defecto de Unity. La
  fábrica `Ui` quita las clases `unity-label`/`unity-button`/`unity-text-element` para que la
  hoja propia no compita en especificidad. Tema Core (0.0.97): azul marino sobre cuadrícula,
  tarjetas redondeadas, acento cian (`--c-accent`) para títulos, selección y progreso, lima
  (`--c-lime`) para la orden principal; ámbar, rojo y verde solo para avisos y estados. Fuentes
  en `Resources/Retaguardia/UI/Fonts` (OFL 1.1): IBM Plex Mono para el texto y Rajdhani para
  títulos, pestañas, reloj y cifras grandes (no tiene flechas ni símbolos geométricos, así que no
  se usa en textos que los lleven); respaldo: fuente integrada.
- **Órdenes**: la vista nunca muta estado. Comprar una obra encola `PurchaseUpgradeCommand`;
  cadencia y pausa pasan por `GameManager.SetSpeed/TogglePause`; guardar llama a
  `GameManagerHost.SaveNow()`.
- Pestaña TENDENCIAS (0.0.74, tecla T, `Presentation.TrendModel`): filas por área con último valor,
  variación sobre la ventana de ajuste, sentido (banda muerta del 2 %), alarma y traza corta; gráfica de
  la serie elegida en la ventana fija de la resolución con escala de marcas redondas (1, 2, 2,5, 5),
  umbral, franja de alarma, recta de mínimos cuadrados, cursor con lectura y comparación con otra serie a
  su propia escala; pronóstico de cruce de umbral (BAJO/SOBRE EL UMBRAL DESDE …, UMBRAL PREVISTO EN … o
  SIN RIESGO, con horizonte de 7 jornadas). Solo rehace cifras y textos con una muestra nueva o con otra
  selección: sin cambios no asigna memoria. La vista (`TrendsPageView`) dibuja con mallas propias
  (`Mesh2D`) y no cursa órdenes.
- ARCHIVO · REGISTRO DE CAMPAÑA (0.0.80, `Presentation.CampaignRecordModel`): segundo modo de la pestaña
  ARCHIVO. Cabecera con campaña, jornada, tiempo sostenido y jornadas cerradas; tarjetas de las cifras de
  cabecera con la jornada en curso y la mejor (o peor) jornada, señaladas si la jornada en curso ya la
  supera; secciones por área con campaña, jornada, media y marca de cada acumulado, máximo o mínimo con
  su hora y racha con la más larga; diario de las 7 últimas jornadas con la media; hoja histórica de
  campañas con el total de todas; y el último parte de campaña. Solo se recompone a la vista y con una
  revisión nueva del registro (≈16 KB por recomposición).
- MAPA · TIEMPO Y SATURACIÓN (0.0.81, `Presentation.LogisticsMapModel`, `Presentation.MapMotion`): color de
  ruta por RIESGO, SATURACIÓN (fluida bajo la mitad de su capacidad, densa, saturada por encima) o CLIMA
  (exposición de cada ruta al estado en curso: ámbar con un 5 % de marcha perdida o riesgo añadido, rojo
  con un 30 % o un 25 % de riesgo; las pistas suman su efecto propio); franja del tiempo con la previsión y
  panel PARTE METEOROLÓGICO Y TRÁFICO (estado, efectos, previsión, tráfico de la red e historial de 6
  estados); la hora del plano lleva el estado; la ficha de una ruta da su carga, su factor de congestión
  y su marcha con el tiempo. `MapMotion` (C# puro) desliza convoyes, vuelos y equipos hacia su posición
  (aproximación exponencial de 0,3 s; un salto mayor que el 18 % del plano se coloca sin deslizar), los
  hace aparecer y desvanecerse en 0,6 s y cambia los tonos de ruta y la trama del tiempo en 0,8 s; la vista
  da un paso por cuadro solo mientras algo se mueve. Trama fija del tiempo sobre el plano (velo, lluvia,
  niebla, temporal, escarcha, rachas). Ajuste TRANSICIONES SUAVES (`set.display.motion`).
- ESCENARIO Y DIFICULTAD SELECCIONABLE (0.0.95, `Data.ScenarioCatalog` desde `scenarios.json`; `ScenarioValidator`;
  `Progression.Scenario.ScenarioState` y `ScenarioSystem`, Reporting, orden -10; `SelectScenarioCommand`;
  `Composition.ScenarioService` y `CampaignService`; `Presentation.ScenarioModel`; `UI.ScenarioOverlayView`; escenario
  `Scenarios`): cada campaña se libra con un escenario del catálogo, fijado antes de su primer ciclo e inmutable
  después.
  - Tres escenarios de grado creciente: ESTÁNDAR (ESD, grado 1, por defecto, sin ajustes), DESGASTE SEVERO (DSV, grado
    2, existencias al 70 %) y CRISIS TOTAL (CRT, grado 3, existencias al 50 %). Cada uno ajusta 13 reglas del catálogo,
    agrupadas en los párrafos de la orden de operaciones (EJECUCIÓN, LOGÍSTICA, MANDO): presión enemiga, adelanto de las
    fases de la amenaza (1 y 2 jornadas), apoyo de la reserva del Alto Mando en el plan de apertura, bajas, relevos,
    consumo de los puestos, riesgo en ruta, gasóleo de convoy, desgaste de flota y maquinaria, averías de línea,
    salvamento y valoración de los méritos (+30 % y +45 %).
  - El validador exige un solo escenario de referencia, de menor grado, sin ajustes y con todas las existencias; grados
    y códigos únicos, con la lista ordenada por grado; existencias iniciales entre el 30 % y el 100 %; una regla por
    estadística conocida; ajustes porcentuales o aditivos enteros en el sentido que endurece su regla; y que todo
    escenario más duro que el de referencia lleve la compensación del Alto Mando.
  - `ScenarioState` guarda el escenario de la campaña y su estado (pendiente o fijado). `SelectScenarioCommand` solo se
    admite con el escenario pendiente y antes del primer ciclo: rehace las existencias iniciales de la Base Central con
    la fracción del escenario y aplica sus ajustes como fuente `sce:` de modificadores. Al primer ciclo el escenario
    queda fijado (el de referencia si el mando no eligió otro) y el Alto Mando transmite la ORDEN DE OPERACIONES una
    sola vez. Un archivo anterior a 0.0.95 se restaura con ESTÁNDAR fijado, sin ajustes y sin orden nueva.
  - `ThreatSystem` adelanta cada fase con `combat.threat.lead` y `OpeningState` escala el apoyo del plan de apertura con
    `command.opening.support`. `PrestigeState` anota el escenario en la hoja de servicios (clave `sc`) y la valoración
    lo compensa con `prestige.valuation`.
  - Elección en la consola: `GameManagerHost` mantiene la campaña en pausa mientras el escenario se puede elegir
    (`AwaitingScenario`) y `ScenarioService.Confirm` fija la elección en un ciclo propio. La capa de elección
    (`ScenarioOverlayView`) tiene cuatro modos: APERTURA (obligatoria, sin cierre), REPLIEGUE (el escenario de la
    campaña siguiente, que `RegroupService.Execute` recibe), CAMPAÑA NUEVA (`CampaignService`: semilla derivada, sin
    legado, con guardado de respaldo `BeforeNewCampaign`) y CONSULTA de la orden en vigor desde la pestaña ARCHIVO.
- RESERVA DE REPUESTOS DE LA DIRECCIÓN (0.0.95, `DirectorateOperations.SpareParts`; contador `ind.dir.crews`): con las
  órdenes delegadas, la dirección de producción mantiene en Base Central los repuestos que piden las revisiones en curso
  o vencidas y las líneas averiadas, y como mínimo los de la mayor reparación de la planta. Si faltan, manda cuadrillas
  al taller manual a fabricarlos (y a sus estaciones de insumos), hasta el cupo de la cola, y lo anota en el diario una
  vez cada 120 minutos.
  - Corrige el diagnóstico de 0.0.92: la planta desatendida no se atascaba por el techo del polvorín. Las líneas
    averiadas esperaban repuestos que nadie fabricaba, porque la línea de taller necesita una autorización que la
    campaña no concede. Con la reserva, una ausencia de 8 h fabrica 272 000 cartuchos frente a 119 200 en 1 h (antes, 59
    200 en ambos casos). El escenario `Absence` lo comprueba en su nueva verificación PLANTA DESATENDIDA.
- BALANCE DE LOS DEPÓSITOS DE LOS PUESTOS (0.0.95, `OutpostUpkeepLine.Lost` y `Evacuated`): cada línea de sostenimiento
  anota lo que su artículo perdió con el depósito al caer el sector y lo que sacaron las evacuaciones; se guardan con la
  línea (`lost`, `evacuated`) y entran en la huella. El escenario `Phase3Campaign` cuadra así, por artículo, lo
  entregado con lo consumido, lo perdido, lo evacuado y lo que queda, también cuando cae un sector.
- PRIMER PRESTIGIO REAJUSTADO (0.0.95, `prestige.json`, `tree.json`, escenario `LatePhase`): con la reserva de repuestos
  la campaña 1 sostiene la planta y culmina más tarde (jornada 8 con la semilla por defecto). Para que la campaña 2 siga
  alcanzando ese máximo media jornada antes:
  - cada expediente en archivo da +1.5 % de cadencia de las líneas y del taller manual (antes +1 %), +2 % de estudio y
    +0.25 % de eficacia de fuego (nuevo), hasta 50 expedientes; la norma CADENCIA DE LAS LÍNEAS del árbol da +15 % por
    grado (antes +10 %), así que cinco expedientes siguen rindiendo el doble en el árbol que en archivo;
  - la medición de cada campaña 2 y de su control se extiende hasta la jornada 9 (los cortes siguen en la jornada 7), y
    la campaña 1 se mide hasta la jornada 9 o hasta culminar. La semilla por defecto queda 28/28; las semillas 11 y 22
    quedan con 4 y 2 verificaciones de la campaña 2 sin cumplir, documentadas en el registro de cambios.
- NORMA DE REDACCIÓN Y CUADRO DE ABREVIATURAS (0.0.94, `Data.StyleCatalog` desde `style.json`; `StyleValidator`;
  `AbbreviationRules`; `Presentation.StyleGuide`, `TextCensus`; `GlossaryTable.Abbreviations` y sección general
  ABREVIATURAS Y CÓDIGOS; escenario `Wording`): la norma fija tono, ortografía, vocabulario, cifras y abreviaturas de la
  consola, del diario y de los catálogos como datos, no como listas en el código. Cada forma vetada lleva la forma que
  se usa en su lugar; cada patrón, su nombre y un ejemplo correcto; los homógrafos que difieren solo en la tilde se
  declaran. Las familias de códigos citan los campos del catálogo de los que se leen las abreviaturas (285), y el
  cargador rechaza el catálogo si un código no sale de las letras de su nombre, si un truncamiento pierde la tilde o
  abrevia una palabra de dos maneras, o si una abreviatura nombra dos conceptos sin respaldo del cuadro.
  - Regla de código: empieza por la inicial de una palabra significativa del nombre y sigue en orden (PSP en PRODUCCIÓN
    SIN PARADAS, PRN en LÍNEA DE PRENSA AUTOMÁTICA); las cifras no cuentan. Una entrada del cuadro sin desarrollos (KM,
    H) respalda cualquier magnitud; con desarrollos, solo los que nombra.
  - La guía de estilo aplica primero `ToneAudit` y después la norma; a un fragmento de código (literal unido en
    ejecución a cifras y nombres) solo le aplica las reglas que no dependen del texto completo.
  - El censo recorre catálogos campo a campo, literales de las fuentes de Scripts (cadenas normales, literales e
    interpoladas, sin comentarios ni caracteres; huecos de interpolación como X), modelos de la consola por reflexión
    (solo textos con mayúsculas: identificadores, ubicaciones y la consulta de la paleta quedan fuera) y el diario.
    Informa de faltas, de variantes de tilde sin homógrafo declarado y de códigos cortos del código sin cuadro.
  - La ayuda deriva del cuadro una ficha por entrada y por código de las familias marcadas que no tenga término o ficha
    propia; cada ficha reclama solo el código y lleva por definición lo que nombra su campo (`kinds` de la familia). Los
    significados siguen siendo prosa y no se reconocen como voces.
- AUDITORÍA DE PERSISTENCIA Y MIGRACIÓN (0.0.93, `Data.PersistenceCatalog` desde `persistence.json`;
  `SaveSystem.SaveAudit`, `SaveAuditReport`, `SaveCorpus`; `RestoreContext` con el desglose de la restauración;
  `GameVersion.Compare`; `JsonValue.AsLong` saturado; `Presentation.ArchiveModel.AuditRows`; panel PARTE DE MIGRACIÓN;
  corpus `Tests/SaveCorpus`; escenario `Persistence`): cada carga coteja, registro a registro y campo a campo, el
  archivo con la partida restaurada; el veredicto, el legado y la recarga de comprobación salen por radio y en ARCHIVO,
  y un corpus de partidas de diecisiete versiones publicadas queda como prueba de no regresión.
  - Catálogo: seis secciones (NÚCLEO Y REGISTROS, ECONOMÍA Y PERSONAL, INDUSTRIA, LOGÍSTICA, FRENTE, MANDO Y DOCTRINA),
    64 registros con su clave de participante, su nombre para el mando, la versión de alta y la marca de legado (los
    nueve que pasan a la campaña siguiente: los ocho `ILegacyParticipant` y `prog.prestige`), y los registros retirados
    con su versión de baja (`diag.probe`, la sonda del banco de pruebas). El validador exige claves bien formadas y
    únicas, alta no posterior a la versión en curso, secciones usadas, baja posterior al alta y ningún retirado con
    legado.
  - Restauración: `RestoreContext` separa restaurados, registros sin datos (estado inicial), descartados y conservados.
    Con `StartFromSnapshot(snapshot, retainOrphans)` los datos sin destinatario de un archivo de una versión posterior
    se conservan (`GameManager.RetainedParticipants`) y `GameSnapshot.Capture` los reescribe tal cual; en otro caso se
    descartan con aviso. El parte de restauración pasa de un parte PRIORITARIO por registro nuevo a un solo parte de
    rutina con la cuenta. `ComputeStateHashParts` da la huella por partes (ciclo, subsistema, azar, servicio,
    modificadores) para localizar una divergencia.
  - Auditoría: `SaveAudit.Inspect` clasifica cada clave (RESTAURADO, NUEVO si su alta es posterior al archivo, AUSENTE
    si el archivo ya debía llevarlo, DESCARTADO, CONSERVADO, RETIRADO, SIN CATALOGAR), vuelve a capturar la partida y
    compara cada registro con el del archivo: listas por la primera clave única (`id`, `key`, `n`, `k`, `sector`,
    `item`, `node`, `name`, `s`) o como multiconjunto, números con tolerancia relativa 1e-9; un campo que falta con
    valor por defecto es recorte, con valor es pérdida. Avisa de enteros entre 2^53 y 2^63 que no son potencia de dos
    (pérdida de precisión en coma flotante). Veredicto: PARTIDA CON DAÑOS (ausentes, perdidos, alterados, legado roto o
    recarga inestable), ÍNTEGRA CON RESERVAS (descartados, sin catalogar, riesgo de precisión) o PARTIDA ÍNTEGRA.
  - Recarga de comprobación: `VerifyReload` serializa la partida restaurada, arranca un gemelo desde ese texto con la
    fábrica del anfitrión (`SaveGameService.AuditFactory`, sin destinos de consola) y compara huella, huella por partes
    y la captura de legado. Por defecto solo para archivos de otra versión (`SaveOptions.ReloadCheck`).
  - Copia de origen: al cargar un archivo de otra versión, el texto original se guarda en la ranura `save-origen` antes
    de que el primer archivado lo reescriba en el formato en curso (`SaveOptions.PreserveOrigin`, `TryReadOrigin`). Una
    carga de la misma versión no la toca; la importación no la escribe.
  - Centinelas de 64 bits: `JsonValue.AsLong` satura en ±2^63. El plazo «sin cambio» del parte meteorológico
    (`long.MaxValue`) se escribe como 9.223372036854776E18 y volvía como `long.MinValue` en .NET 8: los archivos
    anteriores a 0.0.81 daban otra huella al recargarse. `GameVersion.Compare`, `IsNewer` e `IsOlder` ordenan versiones
    por componentes; una versión ilegible cuenta como anterior.
  - Consola: panel PARTE DE MIGRACIÓN en ARCHIVO con ORIGEN, REGISTROS, CAMPOS COTEJADOS, RECARGA, LEGADO DE CAMPAÑA
    (campaña, méritos, expedientes codificados, rangos del árbol, veteranos y condecoraciones), COPIA DE ORIGEN y
    VEREDICTO; debajo, los registros nuevos por versión de alta y los hallazgos, en rojo si hay daños. Por radio, el
    resumen de la auditoría sale PRIORITARIO para archivos de otra versión o con reservas, de rutina en otro caso.
    Glosario: PARTE DE MIGRACIÓN y COPIA DE ORIGEN.
  - Corpus: 38 partidas (1.1 MB, gzip) de 0.0.4 a 0.0.91, elegidas por versión entre 797 archivos generados con cada
    versión publicada: la más avanzada, la de más expedientes codificados y la de más repliegues, nodos del árbol y
    veteranos. `SaveCorpus.Load` las lee de `Assets/_Project/Tests/SaveCorpus`; cada versión nueva añade las suyas.
  - Escenario `Persistence` (10 verificaciones) y `SaveCorpusTests` (15): las 38 partidas cargan sin campos perdidos ni
    alterados ni registros ausentes, con el legado íntegro y la misma huella en la recarga; las 17 más avanzadas siguen
    6 h junto a su recarga idénticas y con la inspección de integridad limpia; el legado de las 19 con doctrina
    codificada entra entero en una campaña nueva; el catálogo coincide con las claves de cada versión; copia de origen,
    archivo de una versión posterior, seis archivos dañados (truncado, byte cambiado, esquema futuro, tipo cambiado, sin
    participantes, vacío) y el coste: unos 10 ms de auditoría y 16 ms de recarga por partida.
- PROGRESO FUERA DE LÍNEA (0.0.92, `Data.AbsenceCatalog` desde `absence.json`; `SaveSystem.OfflineCatchUp`,
  `OfflineLedger`, `OfflineReport`; `SaveDocument` con la velocidad del mando; `Presentation.AbsenceModel`,
  `UI.AbsenceOverlayView`; ajustes RÉGIMEN y LÍMITE DE AUSENCIA; escenario `Absence`): el tiempo real desde el último
  archivo se simula a x1 con el mismo motor por tramos alineados al minuto de campaña, con un libro de la ausencia que
  lee los indicadores del catálogo y una regla de alto opcional; el parte sale por radio y en un panel al volver.
  - Catálogo: secciones (PRODUCCIÓN, CONSUMO, LOGÍSTICA, FRENTE, ALERTAS), renglones y reglas de alto. Cada renglón cita
    un indicador del registro y un modo: diferencia (solo acumulados: `counter:`, `fired:` o un total), nivel o mínimo.
    Se abre por sector (`integrity:`, `endurance:`) o por calibre (`fired:`). Hasta ocho renglones con abreviatura única
    forman el resumen de radio. Una regla de alto vigila un acumulado `counter:` y lleva su texto. El validador exige
    además que el ajuste `set.campaign.absence` sea una elección con la opción «full» y opciones que sean «none» o
    reglas de alto.
  - Indicadores nuevos: `cmb.fired.total` y la familia `fired:<calibre>` (munición disparada por calibre),
    `cmb.alerts.open`, `cmb.alerts.unacked` y los acumulados `cmb.alerts.raised` y `cmb.alerts.flash` (alertas abiertas
    y las que llegan a FLASH al abrirse, empeorar o escalar).
  - Recuperación: `OfflineCatchUp` toma la ausencia hasta el límite y avanza a lo sumo los ciclos pedidos por llamada,
    en tramos que cierran minutos de campaña; tras cada minuto anota los mínimos y mira la regla de alto. Con alto se
    detiene al cierre de ese minuto, el parte sale INMEDIATO y la campaña queda en pausa. Durante el cómputo solo los
    partes INMEDIATO y FLASH llegan a los destinos; el libro conserva hasta 200 por escrito. `OfflineProgress.Run` la
    lleva de una vez; con `SaveOptions.DeferOfflineProgress` la carga la deja pendiente en `LoadOutcome.PendingOffline`.
  - Archivo: la cabecera lleva `speed`, la velocidad del mando al archivar, fuera de la suma de control. El anfitrión da
    la anterior a la PAUSA SIN FOCO. Una campaña archivada en pausa no computa ausencia (`OfflineRespectPause`); los
    archivos anteriores no llevan velocidad y computan como antes. VELOCIDAD AL ABRIR «LA DEL ARCHIVO» restaura la
    archivada.
  - Anfitrión: el régimen y el límite salen de los ajustes. La recuperación avanza en cada cuadro con 12 ms de
    presupuesto, seis minutos de campaña por llamada, sin `Game.Update` ni autoguardado; si el proceso se cierra a
    medias, el archivo sigue siendo el de antes. Al cerrar aplica la velocidad al abrir (salvo alto) y archiva.
  - Consola: panel a pantalla completa con la barra de avance y la hora de campaña alcanzada; no admite órdenes ni suena
    la red de audio. Después muestra cabecera, secciones con los cambios adversos en ámbar, existencias y partes
    escritos hasta ASUMIR EL MANDO (ENTER). ARCHIVO da el régimen y VER PARTE DE AUSENCIA.
  - Escenario `Absence`: una campaña de dos días con la retaguardia delegada se recupera tras 1, 8 y 24 h y se compara
    con un gemelo restaurado del mismo archivo y llevado minuto a minuto: huella, cada renglón y mínimo, disparos por
    calibre, partes por precedencia y existencias. Las dos reglas de alto paran en el minuto del suceso del gemelo; la
    pausa del mando y SIN CÓMPUTO no avanzan; 24 h se recuperan en unos 8 s.
- BALANCE DE ESCUADRAS PESADAS Y CALIBRES (0.0.91, `Economy.Costing.ProductionCost`;
  `Combat.Ammunition.ArmamentAppraisal`, `AmmunitionState.Bursts`; `FrontApproach.DirectFire`;
  `Presentation.AmmunitionPanel.Armament`; escenario `Calibers`): la munición se tasa por su receta hasta las materias
  primas y cada escuadra pesada por el fuego que añade a un acceso de fusileros y lo que cuesta; el gasto por contacto
  depende del área del calibre y el catálogo queda con un empleo para cada calibre, confirmado en ensayos de campo con
  el motor real.
  - Coste: la receta canónica de cada artículo (la primera automática que lo da como producto principal; si no, la
    manual) se descompone hasta las materias primas con corte de ciclos; da minutos de máquina y materias por unidad,
    por disparo y por caja. Servicio puro del módulo Economía, calculado una vez.
  - Tasación: contactos de referencia con la tirada de tamaño del motor (3 a 12 por el nivel de amenaza medio y el
    tamaño de la clase, ×1,5 de noche; pesos de día y de noche; vigilancia de referencia 0,6 y 0,35) y oleadas del
    tamaño medio de horda. Por escuadra y clase: fuego añadido con `PerimeterSystem.FireAgainst`, disparos con
    `AmmunitionState.Bursts`, minutos de máquina, rendimiento (fuego por infectado cada 100 min) y fuego por puesto (el
    mortero, todos los accesos; las de acceso, el más expuesto). Empleo R (mejor rendimiento con al menos un 15 % de
    fuego) y P (más fuego por puesto con al menos la mitad del mejor rendimiento); dominancia si otra es igual o mejor
    en todo.
  - Gasto: una ráfaga por infectado de un grupo disperso (×1,5 a corta, ×(1 + 2·blindaje) contra acorazados) y, contra
    una masa, una por cada tantos infectados como el área del calibre (12.7: 3, cohete: 5, granada: 12). El contracarro
    solo tira cohetes contra acorazados y masas; el mortero tira granada a granada y no sobre grupos dispersos en la
    alambrada: esos contactos se resuelven con el fuego directo del acceso.
  - Catálogo: 7.62 en ráfagas de 15 (R contra grupos y corredores); 12.7 de área 3 (R contra masas); contracarro con
    fuego 0,12 y contra masas 0,4, nueve cohetes de área 5 (R y P contra acorazados); mortero con fuego 0,16, contra
    masas 0,7 y contra acorazados 0,2 y granada más barata en explosivo y pólvora (P contra grupos y masas, R y P contra
    oleadas).
  - Presentación: panel RENDIMIENTO POR CALIBRE en la munición del FRENTE (coste, materias, fuego y minutos por clase
    con R/P, empleo y gasto del sector, rehecho solo al cambiar sector, escuadras o disparos) y empleo en las formas
    pesadas al formar escuadras.
  - Escenario `Calibers`: 60 partidas de 6 días en la Estación de Ferrocarril (4 clases × sin pesada y 4 pesadas × 3
    semillas), amenaza de una sola clase sin hordas y sin vigilancia; desgaste ahorrado en el acceso por contacto (el
    mortero, en el sector). Cada líder de la tasación es el mejor ensayo de su clase; 10 verificaciones.
  - Efectos laterales: el parte de CRÍTICO del Tiempo Restante de Combate da también la hora del perfil de 24 h cuando
    la adelanta en una hora o más; `StatKeys.StorageCapacity` con claves precalculadas y `ModifierRegistry.SetSource`
    sin copia si la fuente se repite (la contabilidad deja de asignar en cada revisión de modificadores). La 12.7 de
    área 3 sostiene el frente tardío: sin repliegue la campaña 1 se estanca bajo su máximo en lugar de caer, y el árbol
    fabrica menos que el archivo (87 % a la jornada 7 con la semilla por defecto); `LatePhase` mide la trampa del árbol
    por la valoración.
- PRUEBAS DE ESTRÉS DE SIMULACIÓN LARGA (0.0.90, `Core.Diagnostics.HeapWatch`, `HeapTrend`,
  `PerformanceMonitor.HeapProbe`, `FullCollectionProbe`, `Heap`; `Core.Text.TextCompose`; escenario `Stress`): diez
  horas de juego aceleradas x100 en una sola sesión, con repliegues, consola y guardados, miden la estabilidad de
  memoria, guardado y coste y la curva de dificultad; el juego vigila su memoria retenida y dos fuentes de asignación
  que crecían con la edad de la campaña quedan corregidas.
  - Prueba: 36 000 s de simulación (360 000 ciclos, 25 jornadas) a 60 cuadros virtuales por segundo, con incidentes y
    tiempo dinámico. Un mando automático (industria y logística de fase media, adopción del nodo más barato del árbol,
    repliegue tras el punto culminante o forzoso a las 12 jornadas) juega la sesión; refresco rápido de la consola en
    cada cuadro y lento cada 15 con rotación de pestañas; guardado por hora y carga con huella a las horas 5 y 10. Por
    hora: memoria retenida tras recolección completa, guardado y sus secciones, µs por ciclo, cuadro p99 y máximo, bytes
    por ciclo de la simulación y por subsistema, bytes por cuadro de la consola, diario, bandeja y dificultad
    (infectados, bajas, caídas, hordas, emboscadas, valoración). Verifica campañas cerradas liberadas (referencias
    débiles), memoria sin deriva, guardado acotado, coste estable con p99 bajo 16,7 ms y diente de sierra de la presión
    con al menos tres campañas. `IntegrityWatch.Release` inspecciona y suelta la partida que se retira.
  - Vigilancia: `HeapWatch` guarda el suelo (menor lectura) de cada tramo de `BucketSeconds` (60) en un anillo de 30,
    ajusta mínimos cuadrados y da `Measuring` hasta 5 tramos, `Stable` si la variación de la ventana no pasa de 512 KB
    ni del 5 % del suelo medio, o `Rising`/`Falling`; reloj propio (`Advance`) para compartirla entre núcleos.
    `PerformanceMonitor` lee `HeapProbe` solo al cerrar un cuadro tras una recolección completa (`FullCollectionProbe`,
    o cualquiera sin ella). El anfitrión pone `GC.GetTotalMemory(false)` y `GC.CollectionCount(GC.MaxGeneration)` y la
    misma vigilancia en cada núcleo. `PerformanceModel` añade a MEMORIA la retenida en MB y ESTABLE / CRECE / DESCIENDE
    N KB/MIN EN M MIN.
  - Asignaciones: el taller del parque (`RepairJob.HoldKey`, transitorio) recompone el motivo de espera y reintenta el
    aplazamiento de la revisión solo si cambia el puesto o la firma de lo que falta de cada material en unidades
    enteras. `AlertBoardModel` reutiliza orden, comparador, prosignos y `StringBuilder`, y con `TextCompose` (enteros,
    ceros y minutos cifra a cifra; `Commit` conserva la cadena si el texto es igual) solo crea cadenas que cambian. La
    caché de claves de serie de la bandeja se vacía a las 256.
- AUDITORÍA DE ECONOMÍAS Y EXPLOITS (0.0.89, `Core.Diagnostics.IntegrityInspection`, `IIntegrityParticipant`,
  `IntegrityLabel`; `Simulation.Integrity.IntegrityState`, `IntegritySystem`, `IntegrityModule`;
  `Logistics.Convoys.CargoCustody`, `ICargoCarrier`; `notices.json` `ntc.integrity`; escenario `Exploits` y vigilancia
  de integridad del banco): el estado de la campaña se comprueba contra sus invariantes cada hora, la carga en ruta
  lleva un libro de custodia que descuadra ante cualquier duplicación, y un generador de órdenes por reflexión somete
  todas las órdenes del juego a argumentos hostiles.
  - Inspección: contrato de Core `IIntegrityParticipant` (`IntegrityKey`, `Inspect`). `IntegrityInspection` ofrece las
    comprobaciones `Finite`, `NonNegative`, `Positive`, `Within`, `Balanced` (tolerancia relativa 1e-6) y `That`, y
    cuenta `Checks` y `Faults`. Guarda hasta 32 constancias "ámbito: rótulo detalle" (`IntegrityLabel`, estructura que
    solo compone el texto si hay falta). Un participante que lanza una excepción queda como INSPECCIÓN INTERRUMPIDA sin
    detener al resto. `IntegrityState` (transitorio: fuera del guardado y de la huella) inspecciona cada 60 minutos de
    campaña los servicios y el registro de modificadores con una sola inspección reutilizada, y lleva pasadas, faltas y
    la primera falta. `IntegritySystem` (fase de informes, orden 990) solo radia con faltas, como parte prioritario de
    sistema.
  - Participantes: existencias (`eco.stock`), contadores (`core.counters`), flota (`log.fleet`), guarniciones
    (`cbt.garrison`), sectores (`cbt.integrity`), modificadores (`core.modifiers`, factor agregado finito en 0–100) y
    convoyes y puente aéreo (`log.convoys`, `log.air`: carga a bordo, magnitudes, ninguna unidad o aparato en dos viajes
    y cuadre de custodia). Sin faltas, una inspección no asigna memoria: contadores y modificadores mantienen la lista
    de sus claves al dar de alta o retirar cada una, en lugar de recorrer el diccionario ordenado. La de modificadores
    va en orden ordinal y también la usan los agregados, con las sumas en el mismo orden y sin asignar al recalcular.
    La custodia recorre `List<T>` de `ICargoCarrier`.
  - Custodia: `CargoCustody` asienta por artículo apertura, cargado, recogido, entregado, devuelto, descartado,
    consumido y perdido. Los asientos los hacen los estados, órdenes y sistemas de convoyes y puente aéreo (mutadores
    internos al ensamblado). Se guarda ("custody"), entra en la huella, y una partida anterior al libro siembra la
    apertura con lo que va a bordo. `Inspect` exige que la entrada cuadre con la salida más lo que va a bordo.
  - Aviso `ntc.integrity` (INTEGRIDAD, inmediato, pestaña MANDO, orden 5, fuente `NoticeSources.IntegrityFault`, marcas
    `{when}`, `{n}` y `{detail}`): `NoticeTrayModel.ScanIntegrity` lo mantiene en curso mientras `IntegrityState.Last`
    tenga faltas y lo resuelve con la primera inspección limpia. 13 clases de aviso.
  - Exploits cerrados: `HqStaffState.IsArea` guarda delegación, definición y acciones de un área fuera del catálogo
    (antes lanzaba un índice fuera de rango). `CreateRouteOrderCommand` rechaza una `ConvoyKind` fuera del catálogo, que
    el cargador descartaba y cambiaba la huella tras cargar. `GrantItemsCommand` rechaza por radio un artículo fuera de
    `ItemCatalog.Contains` antes de tocar el almacén. Bucles `while` de la simulación auditados: todos avanzan o están
    acotados.
  - Medición: `CommandFuzzer` (banco) reúne por reflexión las 141 órdenes concretas (142 constructores). Las construye
    con valores verosímiles del catálogo y del estado vivo o, en un 30 %, hostiles (vacíos, nulos, negativos, NaN,
    infinitos, desbordes, enumerados fuera de rango), y es determinista con su semilla. `Exploits` (9 verificaciones)
    prepara 74 h con rutas, puente aéreo y dos helicópteros en política crítica; después lanza 12 h de órdenes generadas
    con salidas alternas de toma y lanzamiento y un guardado y carga en ruta cada 3 h. Resultado: 7009 órdenes sin
    falla, ciclo máximo por debajo de 4 ms, 87 inspecciones sin faltas, custodia con movimiento real, huellas iguales
    tras cargar y en la gemela. `IntegrityWatch` pone bajo vigilancia cada partida del banco: 373 partidas y 44 072
    inspecciones sin faltas.
- BALANCE DE FASE TARDÍA Y PRIMER PRESTIGIO (0.0.88, `prestige.json` `culmination`, `notices.json` `ntc.regroup`,
  `tree.json`; `Progression.Prestige.PrestigeState`, `PrestigeSystem`, `Core.Persistence.IRegroupDividend`,
  `Combat.Honours.HonoursState`, `Progression.Doctrine.DoctrineTreeSystem`; escenario `LatePhase`): la fase tardía de la
  primera campaña, de la jornada 5 (hora 2 real a x1) a la jornada 10, y el primer repliegue estratégico, para que sea
  justo (el mando sabe cuándo y cuánto gana), necesario (seguir cuesta expedientes) y gratificante (la campaña 2 rinde
  desde el primer minuto).
  - Punto culminante: `PrestigeState.Track` lleva el máximo de la valoración (`Peak`, `PeakAt`) con la medición horaria;
    con el repliegue autorizado y la valoración `culmination` expedientes bajo el máximo (1; 0 lo desactiva) fija
    `CulminatedAt` y cuenta `Culminations`. Un nuevo máximo rearma el aviso. Los cuatro campos se guardan (pk, pka, cul,
    culn), entran en la huella y vuelven a cero en la campaña siguiente. `PrestigeSystem` da el parte prioritario PUNTO
    CULMINANTE DE LA CAMPAÑA N REBASADO con la caída, los deméritos y el pronóstico; el parte diario añade el máximo y
    el estado.
  - Aviso `ntc.regroup` (PUNTO CULMINANTE, prioritario, pestaña ARCHIVO, fuente `NoticeSources.RegroupAdvised`, marcas
    `{n}` y `{detail}`): `NoticeTrayModel.ScanRegroup` lo mantiene en curso mientras la campaña está bajo su máximo con
    el repliegue autorizado y lo resuelve con un nuevo máximo o con el repliegue. `PrestigeModel` añade `PeakText` y
    `Culminated` (línea roja en `PrestigePanelView`) y mide la barra contra el máximo de la campaña o el mejor
    repliegue.
  - Pronóstico exacto: `IRegroupDividend` (Core) es lo que un servicio ingresa en el archivo al abrir la campaña
    siguiente, aparte de la valoración. `HonoursState` lo implementa con los grados de servicio que el total ya alcanza
    sin estar inscritos (todos en la primera campaña, con el libro cerrado). `PrestigeState.Dividend` suma los servicios
    registrados con su rótulo; el aviso de autorización, el del punto culminante y el panel dan el archivo tras el
    repliegue desglosado (11 DE LA VALORACIÓN, 8 DE HITOS DEL MANDO).
  - Junta de doctrina: en la campaña 2 y siguientes, con el árbol sin normas adoptadas, `DoctrineTreeSystem` abre la
    pestaña en el minuto 1 (en la primera campaña sigue abriendo tras dos jornadas). Árbol recalibrado contra la
    bonificación del archivo (+1 % de cadencia por expediente que deja de contar al invertirlo): CADENCIA NORMALIZADA
    pasa de +3 % a +10 % por rango de 5 EXD y CRITERIO DEL ALTO MANDO de +5 % a +15 % de los méritos.
  - Medición (`LatePhase`, 14 verificaciones): campaña 1 a x1 con el mando de la fase media hasta el punto culminante,
    donde se bifurca en dos campañas 2 (ARCHIVO, que lo guarda todo, y ÁRBOL, que invierte en el minuto 2), comparadas
    con una campaña 1 de otra semilla. Autorizado en D+5 00:00 con 11 expedientes; máximo 13.63 a las D+7 01:00; punto
    culminante a las D+7 05:00 con 11; sin repliegue, 11.77 y dos sectores perdidos a la jornada 10. El archivo de la
    campaña 2 abre con los 19 expedientes anunciados. El ARCHIVO fabrica el 121 % y el 144 % del CONTROL en las jornadas
    5 y 7 y el ÁRBOL el 113 % del ARCHIVO; ambos alcanzan el máximo de la campaña 1 antes (D+6 03:00 y D+5 18:00) y
    valen 15.22 y 15.48 a la jornada 7 frente a 11.78.
- BALANCE DE FASE MEDIA (0.0.87, `sectors.json`; `Logistics.Orders.RouteOrderSystem`, `Logistics.Outposts.OutpostState`,
  `Logistics.Convoys`; escenario `MidPhase`): de la hora 1 a la hora 3 reales a x1 (minutos 3600 a 10800), con la
  responsabilidad plena de los seis sectores, la maquinaria desgastándose y los primeros cuellos de pólvora y gasóleo.
  - Asignación de rutina recalibrada al fuego medido: el catálogo pedía de 16 a 72 cajas diarias por calibre (456 entre
    los seis puestos), varias veces lo que disparan las guarniciones (7.62 de PN: 48 cajas de catálogo frente a un fuego
    medido de hasta 13), y con la retirada del apoyo de apertura ningún mando sostenía más de dos sectores. Ahora PN
    7.62 8 y 9 mm 3; DF 7.62 8 y 5.56 4; HC 9 mm 5 y 5.56 6; ZI 5.56 6 y 12.7 4; AD 7.62 8 y 12.7 12; CE 7.62 10, 12.7 8
    y mortero 8: unas 90 cajas diarias. Gasóleo y repuestos sin cambio. `RateOf` sigue tomando el mayor entre la rutina
    y el fuego de combate, así que el consumo real lo marca el combate.
  - Órdenes permanentes por días de fuego: con `OutpostState.DailyRate`, el llenado UMBRAL de cada calibre de rutina es
    (existencias + en camino) / (gasto diario × 7 días) en lugar de la fracción del depósito (ocho veces la capacidad
    base de suministro): un puesto de poco gasto seguía pidiendo hasta llenar un depósito de semanas y los primeros
    puestos se llevaban la producción. La cuota pide palés completos hasta 7 días de gasto, sin pasar del hueco del
    depósito. La producción se reparte así entre los seis puestos.
  - Cajas sueltas también con muelle: todo convoy de palés (despacho rápido, órdenes permanentes, Jefatura de Logística
    y reabastecimiento urgente) carga cajas sueltas del polvorín cuando no hay palés formados de los calibres pedidos
    (antes solo sin muelle). Sin esto, las cajas que la paletización aún no había agrupado quedaban paradas en Base
    Central con un puesto en rojo. Textos: orden permanente en espera, SIN PALÉS NI CAJAS DE LOS CALIBRES QUE CONSUME EL
    PUESTO EN …; urgente rechazado, SIN PALÉS NI CAJAS DE … EN EL MUELLE DE BASE CENTRAL; urgente cumplido, (CAJAS
    SUELTAS: SIN PALÉS FORMADOS EN EL MUELLE).
  - Medición (`MidPhase`, 12 verificaciones, tres mandos con la Dirección de Producción delegada y la misma logística):
    COMPLETO (plan con prensa y encartonado de 5.56, mantenimiento por defecto) recibe la responsabilidad plena en el
    minuto 4415, abastece los seis puestos y a la hora 3 sostiene cinco sectores (uno en verde, tres en ámbar, uno en
    rojo) y pierde ZI; SIN 5.56 termina con tres caídas (gravedad 13 frente a 8); SIN MANTENIMIENTO (solo por orden)
    acumula 22 averías y un desgaste medio de 0.47 frente a 6 y 0.29. Primer cuello de pólvora en el minuto 2610,
    sostenido en 134 de 720 muestras de las horas 1 a 3; primer cuello de gasóleo o crudo en el minuto 5750 (275
    muestras). Gemela guardada y cargada a la hora 2 con la misma huella.
  - Bancos adaptados a la nueva rutina: TALLER y RED DE TRÁNSITO miden con un frente de alta intensidad (consumo de los
    puestos ×5, el tráfico para el que se diseñaron); ÓRDENES PERMANENTES exige el 60 % de la asignación de catálogo y
    16 despachos; PUENTE AÉREO, 6 vuelos, 3 aterrizajes y 3.5 t; el botón del MONITOR admite solo la negativa por parque
    comprometido (SIN VEHÍCULOS LISTOS); FASE 2 exige el 92 % de la producción del operador completo en la campaña
    (93.9–94.3 % medido; 103–113 % en la última jornada); OBRAS DE VÍAS mide la competencia en el propio gasóleo (lo
    desatendido de más, hasta el 5 % del gasóleo de rutina de la campaña; 3.8 % medido) y el resto de artículos con el
    margen del 10 %; COMBUSTIBLE mide el coste en 6 h (54.2 B por ciclo), como los de industria desde 0.0.86.
- BALANCE DE FASE TEMPRANA Y PLAN DE APERTURA (0.0.86, `Data.OpeningCatalog` desde `opening.json`;
  `Progression.Opening.OpeningState` y `OpeningSystem`, C# puro; `Presentation.OpeningModel`; `UI.OpeningPanelView`
  en MANDO): ritmo medido de los primeros 30 minutos reales (x1: 30 h de campaña) y primera tensión sin caída.
  - Arranque sin bloqueo: el centro de control de rutas (`unl.routes`) ya no espera a la paletización (100 cajas);
    se concede con la primera línea automática y 8 cajas. Sin muelle de expedición, todo convoy de palés que no
    encuentra palés carga cajas sueltas del polvorín (`ConvoyPlanner.ComposeLoose`, hasta 24 cajas por palé pedido):
    el despacho rápido del mando, las de los calibres que consume el destino; con cuota (órdenes permanentes,
    Jefatura de Logística, abastecimiento urgente), las de los calibres de la cuota, sin pasar de las cajas de sus
    palés. Sin esto la Jefatura no sacaba nada de Base Central, las líneas de empaquetado paraban con el polvorín
    lleno y el muelle no llegaba nunca. Textos propios de espera y rechazo con el muelle sin habilitar.
  - Sin palés y sin ninguna caja de los calibres de la cuota, el convoy no compone cajas sueltas: las órdenes
    permanentes reintentan sin asignar memoria (banco de obras de vías: 133.8 → 124.7 B por ciclo).
  - Bancos adaptados al enlace temprano: los de industria (líneas, pesado, colas, reciclaje, taller) reponen los
    puestos cada hora (el Alto Mando sostiene el frente que no abastecen) y miden el coste en 6 h, porque los partes
    periódicos de la cadena logística caen dentro de la medición. El de líneas mide ya con el frente en servicio
    (unos 20 µs por ciclo de combate, puestos y cadena; 44–46 µs en total) y su límite pasa de 50 a 60 µs, el de los
    demás bancos con frente. La campaña de fase 6 descarta del peor refresco de ficha los refrescos con una
    recolección de memoria en curso (pausa del proceso, no de la ficha) y exige que sean menos del 5 %. La campaña de fase 3 limita antes del muelle la remesa del Alto
    Mando a medio día de consumo en cajas sueltas (las líneas propias llegan así a las 100 cajas del muelle) y el
    mando sin Jefatura fija con sus órdenes la política del taller del parque (sin ella el parque quedaba fuera de
    servicio). El banco de colas usa niveles de cabezas de guerra, motores, cohetes y granadas por encima de la reserva
    de amortización de la orden que los consume (12, 12, 15 y 20): con los del plan general (9, 9, 12 y 16) la orden
    no vigente no reúne nunca su reserva y la cola queda en una sola orden. Se probó relajar la reserva en la propia
    cola y se descartó: la planta de explosivos pasa a repartir pólvora y explosivo con las prensas y la producción
    de cartuchos de las fábricas completas cae entre un 15 y un 30 %.
  - PLAN DE APERTURA: el Alto Mando lo pone en vigor cuando el centro de rutas se concede en campaña (evento
    `UnlockGranted`; la concesión directa de pruebas o doctrina no lo arranca). Cuatro fases a partir del enlace:
    RESERVA DEL ALTO MANDO (consumo de los puestos −60 %, presión enemiga −35 %), RELEVO PARCIAL a las 12 h (−40 %,
    −20 %), TRASPASO DE RESPONSABILIDAD a las 30 h si hay tres convoyes entregados (−20 %, −10 %) y RESPONSABILIDAD
    PLENA a las 50 h, que se cumple aunque el traspaso siga en espera. El apoyo es una fuente de modificadores
    (`opn.support`) que se reaplica al cargar. Aviso 60 minutos antes de cada fase y un parte de espera por fase.
  - Hitos de apertura (8: primer ciclo manual, primera caja, primera línea, enlace, primer convoy, primera entrega,
    primer contacto y primera noche) con su ventana de referencia en minutos desde el inicio. Se anotan desde el
    principio, con el plan o sin él; el panel los marca EN PLAZO, CON RETRASO o FUERA DE PLAZO.
  - `OpeningValidator`: un solo plan con un enlace catalogado, al menos dos fases, la primera con el enlace y con
    apoyo, la última sin apoyo, minutos crecientes, apoyo que nunca crece y solo como reducción porcentual
    (hasta −90 %), requisito redactado si hay condiciones, hitos con condición y ventana válida.
  - Medición (escenario EarlyPhase, tres ritmos de mando: cada 5, 15 y 30 s con lotes de 1, 2 y 3 ciclos manuales):
    enlace en 15 h 22 min a 16 h 05 min, primer convoy 10 a 15 minutos después y primera entrega antes de la noche;
    primer contacto y primera noche con bajas y autonomía mínima de los puestos entre 0,26 y 0,33, sin caída de
    sector. Sin plan, la autonomía de algún puesto llega a 0.
- FICHA TÉCNICA Y CIERRE DE FASE 6 (0.0.85, `Data.InspectionCatalog` desde `inspection.json`;
  `Presentation.InspectionModel` y `ToneAudit`, C# puro; `UI.InspectionOverlayView`): hoja detallada de una unidad y
  auditoría de toda la presentación.
  - FICHA en cada tarjeta de línea (INDUSTRIA), en cada convoy (LOGÍSTICA), en cada tarjeta del monitor del frente y
    en el convoy elegido en el MAPA; la tecla F (ajustable) y la paleta abren la de la pestaña en curso y la cierran.
    ESC cierra; las flechas y ANTERIOR / SIGUIENTE recorren las unidades de la misma clase dando la vuelta.
  - Apartados por clase: línea (identificación, estado, cadencia, calidad, mantenimiento, seguridad, energía), convoy
    (misión, marcha, vehículos uno a uno, carga, incidencias) y sector (estado, fortificación, amenaza, guarnición por
    escuadra, munición por calibre, evacuación). El sector reutiliza la tarjeta del monitor del frente.
  - Cada magnitud con umbral en `inspection.json` (13: desgaste, rechazo, riesgo de avería y de accidente; estado,
    combustible, detenciones, carga perdida y munición de escolta; integridad, plantilla, tiempo de fuego y presión) se
    clasifica en normal, aviso o alarma según su sentido; el resumen nombra las que pasan del aviso.
  - Historial: los últimos partes del diario que nombran la unidad por su indicativo como palabra entera ("CONVOY 1"
    no casa con "CONVOY 12"), con un alcance de búsqueda acotado y recalculado solo con partes nuevos.
  - Unidad dada de baja (convoy disuelto): la ficha conserva los últimos datos y lo dice (SIN DATOS EN VIVO). La
    revisión sube solo si cambia lo que se muestra; la vista reutiliza apartados y filas.
  - `ToneAudit`: regla única de tono para catálogos (rótulos en mayúsculas, prosa con mayúscula inicial y punto),
    diario y consola (sin exclamaciones, emoticonos, registro coloquial, NaN, infinito, marcadores sin resolver ni
    espacios dobles). Paleta revisada para 4.5:1 sobre todos los paneles y 7:1 en alto contraste; banda de alerta
    fija en rojo oscuro con texto claro.
- PANTALLAS Y VENTANA (0.0.84, `Data.DisplayCatalog` desde `display.json`; `Presentation.ScreenLayout`,
  `ScreenArrangement` y `WindowPlan`, C# puro; aplicado en `UI.CommandCenterHost`): la consola se dispone
  por cálculo, no por la escala de Unity.
  - Escala natural según la proporción (16:9 y 16:10 mezclan ancho y alto; 21:9 y 32:9 siguen al alto, 4:3
    y vertical al ancho) por la escala pedida en AJUSTES, con suelo de legibilidad (ningún texto por debajo
    de 9 px de pantalla: escala 0,90 sobre el cuerpo menor de 10 px de la hoja) y tope de 4.
  - Disposición por candidatos en orden fijo: radio lateral a toda altura en panorámica, secciones completas
    o compactas, radio inferior; si nada cabe, la escala baja en pasos de 5 % hasta el suelo. Caber es
    página de al menos 960×400, columna de secciones entera y radio de 6 líneas; mejorar exige margen.
  - Histéresis en las bandas de proporción y margen de mejora: arrastrar la ventana no hace oscilar la
    disposición. Superpanorámica: la consola se centra a 3200 px lógicos.
  - Por debajo de la ventana mínima admitida (1024×640) la escala se queda en el suelo, las páginas se
    desplazan y AJUSTES · PANTALLA lo avisa; nunca se encoge el texto.
  - `ScreenLayout.Update` no asigna memoria ni calcula si no cambian ancho, alto, escala ni secciones; la
    consola solo se reorganiza al cambiar la revisión.
  - MODO DE VENTANA (pantalla completa, ventana al 80 % del escritorio, ventana compacta 1024×640; atajo V
    y paleta): `WindowPlan` da medidas pares, dentro del escritorio y no menores que el mínimo, y el
    anfitrión llama a `Screen.SetResolution` (en el editor solo se anota).
- EXPORTACIÓN E IMPORTACIÓN DE PARTIDA (0.0.83, pestaña ARCHIVO; `SaveSystem.CampaignCode`, `CampaignTransfer`,
  `CampaignFileStore`; `Presentation.TransferModel`; `UI.TransferPanelView`): copia de seguridad fuera del juego.
  - COPIAR CÓDIGO deja en el portapapeles el código de campaña (`RTG1.` + Base64 URL de la partida comprimida,
    con CRC-32 y longitudes); EXPORTAR A ARCHIVO escribe la hoja `.rtg` (cabecera legible y código en líneas de
    76) en la carpeta de exportación, que ABRIR CARPETA muestra en el sistema.
  - PEGAR CÓDIGO y EXAMINAR (archivos `.rtg`, `.json` o `.txt` de la carpeta) examinan sin tocar nada: CRC, suma
    de control, formato y esquema; la ficha da origen, huella, versión, hora, ciclo, semilla, fecha y tamaño. Un
    carácter alterado, un código cortado, una partida editada o un esquema posterior se rechazan con su motivo.
  - IMPORTAR en dos pasos (confirmar en 10 s): la campaña en curso queda APARTADA en `save-previa` antes de
    nada; la importada arranca con su semilla y SIN cómputo de ausencia (no hay ganancia por exportar y esperar) y
    pasa a la ranura principal; la consola se rehace sobre ella. RECUPERAR APARTADA intercambia las dos.
  - La consola no toca el portapapeles ni el disco desde el modelo: el anfitrión de la UI copia, pega, lista y
    escribe, y `GameManagerHost.Import` retira la campaña anterior como en el repliegue.
- RESPUESTA DE EMERGENCIA (0.0.82, `Presentation.EmergencyFeedback`, C# puro; `UI.EmergencyCue`): una lectura
  por cuadro tras la radio y las alertas, solo de lo nuevo (partes por número de secuencia en las redes a la
  escucha, señales del oficial de guardia por contador, caídas por estado de sector), y un paso de tiempo real.
  - Sacudida de la radio con un parte o alerta O o Z, o una caída: 0,42 s de oscilación amortiguada a 9 Hz,
    1,5 px con O y 3 px con Z o caída, un tercio en vertical, y vuelta exacta a su sitio. Tras una sacudida, el
    tráfico de igual o menor precedencia espera 6 s y solo aviva el filo; uno mayor sacude enseguida. Filo de
    aviso en lo alto del panel (ámbar con O, rojo con Z) que se apaga en 1,2 s.
  - La primera lectura de una campaña (apertura, carga, repliegue) y la que sigue a un salto de más de 600
    ciclos (ausencia, puesta al día) solo toman referencia: lo pasado no sacude.
  - Destaque de sectores en ROJO: intermitente mientras tengan alguna alerta sin acuse, fijo (60 %) al
    acusarlas, sin destaque fuera de rojo; los caídos conservan su estilo. Un solo reloj para todo el pulso:
    coseno de 2 s (0,5 Hz) entre el 25 % y el 100 %, lejos del umbral de tres destellos por segundo; la banda de
    alertas late con el mismo pulso en lugar del parpadeo de medio segundo. Se ve como filo rojo sobre las
    tarjetas del FRENTE y del monitor y como anillo sobre el puesto del sector en el plano (`MapNodeMark.SectorId`).
  - Ajustes: VIBRACIÓN DE LA RADIO (`set.display.shake`) y PARPADEO DE ALERTAS (sin él, todo fijo). Ni la lectura
    ni el paso reservan memoria; las capas solo tocan el estilo al cambiar su nivel cuantizado (48 escalones).
- AYUDA Y GLOSARIO (0.0.75, tecla H o botón AYUDA, `Presentation.HelpModel`): abre sobre la sección de la
  pestaña a la vista y reconoce los términos del contexto (el parte seleccionado en la radio o, sin parte,
  la ayuda del elemento bajo el puntero); elige el primero. Búsqueda sin mayúsculas ni acentos por
  prioridad: la voz o forma exacta, el principio de una forma, cualquier forma y la definición (40
  resultados como mucho). Remisiones con historial (ATRÁS o RETROCESO, 16 pasos), lecturas en vivo de los
  indicadores, la última muestra de la serie de TENDENCIAS (VER EN TENDENCIAS la lleva a la gráfica) y las
  menciones en los partes retenidos (VER EL ÚLTIMO PARTE lo selecciona en la radio; solo se leen los
  partes nuevos). La barra de detalle de la radio muestra los términos del parte; cada uno abre su ficha.
  ESC borra la búsqueda y, sin búsqueda, cierra. La ayuda no cursa órdenes ni toca la simulación.
- INSTRUCCIÓN INICIAL (0.0.76, tecla I, `Presentation.InstructionModel`): ficha en la esquina de la zona
  de pestañas con el paso en curso, dónde se cumple (enlace a su pestaña, que la tira de pestañas
  recuadra), la orden y su motivo, los objetivos con cifra y barra, los términos que abren su ficha en
  AYUDA, el último paso anotado y las órdenes OMITIR, TERMINAR (con confirmación) y OCULTAR. El puesto de
  mando le pasa cada cuadro los hechos que cambiaron (`CommandCenterModel.ObserveConsole`) sin asignar
  memoria. Se abre sola mientras quede instrucción; el ajuste INSTRUCCIÓN INICIAL la apaga.

- Bandeja de avisos (0.0.77): `notices.json` (`NoticeDefinition`, prefijo `ntc.`) define 11 clases de
  aviso, una por fuente (`NoticeSources`), con rótulo, precedencia (RUTINA, PRIORITARIO, INMEDIATO),
  pestaña a la que lleva VER, titular con marcas (`{name}`, `{detail}`, `{n}`, `{amount}`, `{unit}`,
  `{when}`, `{left}`), lo que se espera del mando, ventana de agrupación y, el plazo de contrato, su
  antelación en horas.
  - `NoticeValidator` exige orden único, fuente conocida y una sola clase por fuente, topes de texto,
    pestaña conocida, sin agrupación en los avisos de estado, antelación solo (y de 1 a 72 h) en el plazo
    de contrato y, en el titular, llaves cerradas y solo las marcas de su fuente.
  - `Presentation.NoticeTrayModel` (C# puro) tiene dos fuentes. Novedades: AUTORIZACIÓN CONCEDIDA, OBRA
    TERMINADA y PÉRDIDAS se vacían de búferes de presentación del bus de eventos (`UnlockGranted`,
    `UpgradeCompleted`, `ResourceWasted`) y EXPEDIENTE CERRADO se lee de la Sección Técnica; las del mismo
    asunto se agrupan en su ventana (pérdidas por artículo y causa en 60 min, sumando la cantidad).
    Estado: a cada minuto nuevo de campaña barre siete sondas (incidente abierto, plazo de contrato a
    menos de 6 h sin cumplir, pliego del Alto Mando, propuesta de condecoración, almacén en su tope con la
    misma alerta e histéresis que la vigilancia de almacenes, Sección Técnica sin expediente en estudio
    con expedientes disponibles, obra ofrecida que las existencias de Base Central ya cubren); el aviso
    queda EN CURSO mientras dura la condición y RESUELTO al cesar, y si vuelve en menos de una hora
    reabre el mismo aviso. Sin leer, INMEDIATOS sin leer y EN CURSO; filtros TODOS / SIN LEER / EN CURSO;
    elegir da por leído, VER lleva a la pestaña (la de la autorización, si abre una), LEER TODOS y
    ARCHIVAR LEÍDOS; tope de 80 avisos (salen antes los leídos y resueltos). Leer sin minuto nuevo cuesta
    ≈0,06 µs y 0 B; el barrido, ≈15 µs por minuto de campaña.
  - La bandeja solo lee: no entra en la partida ni en la huella. Al recargar, las condiciones en curso
    vuelven por las sondas; las novedades ya vistas no se repiten.

- Paleta de órdenes (0.0.78, tecla O): `palette.json` (`PaletteDefinition`, prefijo `pal.`) define 24
  órdenes de consola (`kind: Console`), una por atajo de teclado salvo el de la propia paleta, con la
  acción del atajo (`PaletteActions`) y, la de pestaña, su clave; y 7 plantillas de órdenes de partida
  (`kind: Order`) en cinco familias (`PaletteFamilies`): obra (nivel siguiente de una obra ofrecida),
  producción manual (1, 5 y 10 ciclos por puesto autorizado), expediente disponible de la Sección
  Técnica, contrato del pliego y orden ejecutiva autorizada. Cada entrada lleva sección, palabras de
  búsqueda y descripción; las de partida, un rótulo con las marcas de su familia.
  - `PaletteValidator` exige orden único, acción conocida y no repetida, pestaña conocida (solo en la
    orden Tab), que el atajo de la orden exista en `settings.json`, familia conocida y no repetida para
    la misma cantidad, cantidad solo en la producción manual (1 a 100), rótulo con `{name}` y solo las
    marcas de su familia, topes de texto y palabras de búsqueda de 2 a 24 letras sin repetir.
  - `Presentation.CommandPaletteModel` (C# puro) pliega la búsqueda (sin acentos, mayúsculas, la misma
    `TextFold` de la radio y el glosario) en un búfer propio y casa cada palabra con el comienzo de una
    palabra de la fila (rótulo, sección, palabras de búsqueda); pesa más la palabra entera, la del rótulo
    y la primera, y suman las recientes (las 8 últimas cursadas encabezan la búsqueda vacía) y las
    disponibles. Los 40 primeros se ordenan por inserción acotada: la pulsación no asigna memoria
    (≈25 µs con un centenar de filas). Abierta, revisa a cada minuto de campaña las filas de partida y su
    disponibilidad con las mismas comprobaciones que sus paneles (`UpgradeState.Evaluate`, cola del
    puesto, `ResearchState.Openable`, `ContractState.CanAccept`, `ExecutiveState.CanIssue`), con el
    motivo cuando no se puede.
  - Cursar una orden de consola la devuelve a la consola (`PaletteOutcome`), que la ejecuta por la misma
    vía que su atajo (`CommandCenterHost.Perform`) y cierra la paleta. Cursar una orden de partida encola
    la misma orden que su panel (`PurchaseUpgradeCommand`, `ManualOrderCommand`, `OpenResearchCommand`,
    `AcceptContractCommand`, `ExecutiveOrderCommand`); la paleta queda abierta con el parte ORDEN
    CURSADA (EN COLA si el reloj está en pausa) y, aplicada en el ciclo siguiente, APLICADA o DENEGADA con
    su detalle. Una fila no disponible no se cursa: NO DISPONIBLE y su motivo.
  - Con la paleta abierta, ESC la cierra, ↑/↓ y RE PÁG/AV PÁG eligen, INTRO cursa y el resto de teclas
    son del campo de búsqueda; los atajos no se disparan.
- Rendimiento de la consola (0.0.79): el refresco lento de los paneles deja de ir a ≈10 Hz fijos por
  cuadro. `Presentation.RefreshCadence` lo ata al avance de la simulación: como mucho a la cadencia de
  CADENCIA DE PANELES (2, 4 o 10 por segundo; 4 de reglamento), solo si hay ciclos nuevos desde el
  último refresco (en pausa, un latido cada 2 s) y al momento cuando lo pide una orden, un cambio de
  pestaña o de ajustes (`Force`, que sustituye a la puesta a cero del plazo en `CommandCenterHost`). El
  reloj (`ClockModel`) solo recompone sus textos cuando cambia el segundo de campaña, la cadencia o el
  estado: consultado a cada cuadro sin cambios no asigna memoria. La interpolación de líneas e industria
  parte del ciclo del último refresco lento, de modo que las barras avanzan igual aunque el refresco
  lento se espacie. La guarnición del FRENTE compone una vez por fila los textos que solo dependen del
  tipo de escuadra o de la escuadra. Medido en el escenario sin cabeza `Performance`: 4 refrescos/s en
  vez de 10, ≈2.6 veces menos memoria por segundo en la consola y 0 B en el refresco rápido de los
  cuadros sin novedad.
  - `Presentation.PerformanceModel` compone, una vez por segundo como mucho, el parte de la sección
    RENDIMIENTO de AJUSTES DE MANDO: simulación (ms por cuadro, pico, ciclos/s, presupuesto, cuadros
    excedidos, ciclos aplazados y descartados, espera máxima), interfaz (ms por cuadro, refrescos/s de
    paneles frente a la cadencia, plazos omitidos sin ciclos nuevos), memoria (KB/s asignados, pico en
    un cuadro, recolecciones) y los tres subsistemas más costosos con el ciclo completo.
- Atajos: desde 0.0.71 todos reasignables en AJUSTES DE MANDO · TECLADO (reglamento: F1–F10 pestañas, T TENDENCIAS (0.0.74), H AYUDA (0.0.75), I INSTRUCCIÓN (0.0.76), N AVISOS (0.0.77), O PALETA DE ÓRDENES (0.0.78),
  ESPACIO pausa, 1/2/3 cadencia x1/x2/x4, P plano de fábrica en INDUSTRIA, INTRO acuse de alertas,
  F11 guardar, F12 ajustes; ESC cierra el panel). `GameManagerHost` carga los ajustes antes de la
  campaña (transcripción, autoguardado, velocidad al abrir), aplica en vivo autoguardado,
  transcripción y PAUSA SIN FOCO, y los archiva a los 0,75 s del último cambio y al salir;
  `CommandCenterHost` aplica escala del panel, contraste reforzado, retícula, línea de ayuda,
  volúmenes y la radio. En ejecución UI Toolkit no
  muestra `tooltip`: la descripción del elemento bajo el puntero aparece en la cabecera de la
  consola de radio.

## 4. Núcleo (`GameManager`)

Ciclo de vida: `Created` → `Running` → (`Faulted`) → `Shutdown`.

1. `GameComposition.CreateGame(config)` construye el núcleo e instala los módulos.
2. El host añade sus destinos de radio y llama a `Start()`: se inicializan los subsistemas,
   se emite la secuencia de arranque y el reloj arranca a la cadencia inicial.
3. Cada cuadro, el host llama a `Update(deltaReal)`. Las pruebas y la simulación sin
   cabeza usan `Step(n)`, que ejecuta exactamente `n` ciclos.
4. Una excepción en un subsistema u orden detiene el reloj, emite un parte **FLASH**,
   deja el núcleo en `Faulted` y no se vuelve a simular sobre ese estado.

## 5. Reloj y ciclos (`TickEngine`)

- Paso fijo: 10 ciclos por segundo de simulación (`GameConfig.TicksPerSecond`).
- Cadencias del jugador: pausa, x1, x2, x4. **La cadencia solo cambia cuántos ciclos se
  ejecutan por segundo real; nunca el resultado de un ciclo.**
- El tiempo de simulación y de campaña se derivan del contador entero de ciclos (sin
  deriva de coma flotante).
- Protecciones: cuadros mayores de 0,25 s reales se recortan (`ClampedRealSeconds`);
  más de 40 ciclos por cuadro se descartan (`DroppedTicks`) y se informa por radio.
  Las ausencias largas se recuperan con el progreso offline (0.0.4).
- Pausa limpia: la fracción de ciclo pendiente se descarta al pausar.
- Presupuesto por cuadro (0.0.79, `FrameBudgetMs`, PRESUPUESTO DE SIMULACIÓN: 4, 8 o 16 ms, o sin
  límite; 8 de reglamento, 0 en `GameConfig` y en las pruebas): ejecutado al menos un ciclo, si el
  tiempo del cuadro supera el presupuesto, los ciclos vencidos que faltan esperan al cuadro siguiente
  (`Backlog`, `BudgetCuts`, `DeferredTicks`, `MaxBacklog`) en vez de alargar ese cuadro; la espera no
  pasa de una llamada completa (`MaxTicksPerAdvance`) y lo que exceda se descarta como antes. La
  simulación no cambia: los mismos ciclos, en el mismo orden, repartidos entre cuadros (el escenario
  `Performance` lo comprueba contra una gemela que ejecuta los mismos ciclos con `Step`).
- Monitor de rendimiento (0.0.79, `Core.Diagnostics.PerformanceMonitor`, `GameManager.Performance`):
  ventana anular de 600 cuadros (`FrameSample`) con ciclos, ms de simulación y de interfaz, memoria
  asignada, recolecciones y espera; totales y picos de la sesión. Sondas opcionales: en Unity, el
  contador del perfilador `GC Allocated In Frame` (`ProfilerRecorder`) y `GC.CollectionCount(0)`; sin
  cabeza, `GC.GetAllocatedBytesForCurrentThread`. Una sonda que falla se retira. Registrar y resumir no
  asigna memoria.
- Medición por subsistema: además de la media y el máximo de tiempo y la memoria por ciclo, cada
  subsistema guarda desde 0.0.79 su pico de memoria en un ciclo, el ciclo en que ocurrió y cuántos
  ciclos asignaron (`SystemTiming.MaxAllocatedBytes`, `MaxAllocatedTick`, `AllocatingSamples`). En
  Unity se activa con MEDICIÓN POR SUBSISTEMA (apagada de reglamento).
- Sesiones largas (escenario `Performance`, 30 jornadas): la memoria retenida se estabiliza (≈40 KB en
  las 10 últimas jornadas), ≈33 B por ciclo de media y los picos de un ciclo, en los partes diarios, por
  debajo de 100 KB.

Orden dentro de un ciclo:

```
órdenes encoladas (FIFO) → Environment → Production → Logistics → Frontline → Resolution → Reporting
```

Dentro de cada fase, orden por `Order` y después por `Id` (ordinal): el orden de
ejecución no depende del orden de registro.

## 6. Calendario de campaña

- Escala por defecto: 1 s de simulación = 1 min de campaña (un día dura 24 min reales a x1).
- Inicio: D+0 06:00. Fases: AMANECER (06:00), DÍA (07:00–18:59), CREPÚSCULO (19:00),
  NOCHE (20:00–05:59).
- `CampaignCalendarSystem` emite los partes de transición y lleva el cómputo de jornadas
  y noches resistidas.

## 7. Determinismo

Misma semilla + mismas órdenes en los mismos ciclos ⇒ mismo estado, con independencia
de la cadencia y de la frecuencia de cuadros. Entre plataformas distintas (x64 frente a
ARM, Mono frente a IL2CPP) la igualdad bit a bit solo se garantiza si el estado evita
funciones trascendentes (`Math.Sin`, `Math.Exp`...); usar aritmética básica en `double`.

Normas obligatorias para todo subsistema:

1. El estado cambia solo dentro de `Tick` o de una `ISimCommand`.
2. El azar sale únicamente de `SimulationContext.GetRandomStream("<id>")` (xoshiro256**).
   Prohibidos `System.Random`, `UnityEngine.Random`, `DateTime`, `Time.*` y similares.
3. Cálculos con `TickContext.DeltaSeconds`, nunca con tiempo real.
4. Colecciones que alteran el estado se recorren en orden determinista (no iterar
   `Dictionary` para mutar estado sin ordenar las claves).
5. Todo estado que influya en ciclos futuros se vuelca en `IStateHashContributor.WriteStateHash`.

`GameManager.ComputeStateHash()` (FNV-1a 64) combina ciclo, semilla, estado de cada
subsistema y estado de cada flujo de azar. Las pruebas y la simulación sin cabeza
comparan la huella de una partida en tiempo real irregular contra la de un avance directo.

Estado derivado (telemetría de producción, capacidad de depósitos, planes) no se guarda ni
entra en la huella: se recalcula desde el estado guardado. Si un estado derivado depende de
varios participantes y otro sistema lo lee antes de recalcularse en el primer ciclo, su dueño
implementa `IRestoreFinalizer`: la instantánea lo invoca una vez restaurados todos (0.0.21:
`LineSystem` recalcula reforma, consumo y plazas de cada línea antes de que la red los lea).

**Coste y memoria por ciclo.** Con `GameConfig.ProfileSystems` el planificador mide la
duración de cada subsistema y, si la herramienta fija `SystemScheduler.AllocationProbe`
(la simulación sin cabeza usa `GC.GetAllocatedBytesForCurrentThread`), la memoria asignada.
Norma: un subsistema no asigna memoria en un ciclo sin cambios (claves de alerta
precalculadas, recorridos por índice en lugar de `foreach` sobre interfaces, textos solo al
cambiar de estado). Referencia de cierre de la fase 1: ≈2 µs y ≈0 B por ciclo. Desde 0.0.96, los
textos de estado que se recalculan cada pocos minutos (motivos de espera de las órdenes, estado
logístico) se componen con `Core.Text.TextComposer`. Este escribe en un búfer reutilizado los números
igual que `ToString` y devuelve la cadena que ya se tenía si el texto no cambia. Las revisiones
periódicas comprueban si algo es nuevo antes de componer su texto (méritos de la junta de
recompensas). La mesa de movimientos reutiliza la orden rápida que ejecuta en el acto
(`QuickConvoyCommand.Reset`), y la red de radio busca los seguimientos por unidad sin componer su
clave. El registro de modificadores suma sus fuentes por índice, en una lista que guarda el mismo orden
ordinal que su diccionario: enumerar el diccionario ordenado asigna su pila de recorrido.

## 8. Registro militar de radio (`MilitaryLog`)

- Memoria circular acotada (1024 partes por defecto) con estadísticas por red y precedencia.
- Redes: SISTEMA, MANDO, INDUSTRIA, LOGÍSTICA, COMBATE, INTELIGENCIA, DOCTRINA.
- Precedencias OTAN: RUTINA (R), PRIORITARIO (P), INMEDIATO (O), FLASH (Z).
- Sello automático con ciclo y hora de campaña del ciclo en ejecución.
- Normas de redacción aplicadas por el propio registro: una línea, mayúsculas, sin
  exclamaciones, punto final.
- Partes idénticos consecutivos dentro de la ventana (50 ciclos) se consolidan (`[x3]`).
- Destinos (`ILogSink`): consola de Unity, transcripción en disco, consola sin cabeza y,
  desde 0.0.6, la consola de radio de la interfaz. Un destino defectuoso no detiene la simulación.
- `TryFind(secuencia)` (0.0.73) localiza un parte retenido por búsqueda binaria.
- Libro de guardia (0.0.73, `Core.Logging.WatchBook`, servicio del contexto `core.watchbook`): hasta 24
  anotaciones de partes concretos, copiadas íntegras (secuencia, hora, red, precedencia, origen, texto,
  repeticiones y hora de anotación), de modo que sobreviven a la salida de su parte del registro circular.
  Solo cambia por órdenes (`NoteLogEntryCommand`, `StrikeWatchNoteCommand`, `ClearWatchBookCommand`):
  anotar un parte inexistente o ya anotado, o con el libro completo, se rechaza y lo informa el OFICIAL DE
  GUARDIA por la red de mando. Entra en la partida guardada y en la huella.
- Consola de radio avanzada (0.0.73, `Presentation.RadioConsoleModel`): redes visibles (máscara, nunca
  ninguna), búsqueda (`RadioSearch`: términos, frases entre comillas, exclusión con `-`, número de parte con
  `#N`; sin distinguir mayúsculas ni acentos, sin asignaciones al comparar), filtro por origen, selección
  con su detalle, cuenta de partes sin leer y modo LIBRO. Las alertas no dependen de los filtros. Un índice
  de los partes que pasan precedencia, búsqueda y origen se rehace solo al cambiar esos filtros; cada
  parte nuevo cuesta su propia línea (unos 0,03 ms) y el texto de pantalla con las coincidencias marcadas se
  reutiliza mientras no cambien el parte ni la búsqueda.

Formato de teletipo:

```
D+0 20:00 P PRIORITARIO MANDO        CENTRO DE OPERACIONES: NOCHE CERRADA. ACTIVIDAD HOSTIL ESPERADA AL ALZA.
```

## 9. Cómo añadir un módulo

1. Carpeta `Assets/_Project/Scripts/<Módulo>/` con `Retaguardia.<Módulo>.asmdef`
   (`noEngineReferences: true`, referencia a `Retaguardia.Core`).
2. Subsistemas derivados de `SimulationSystemBase` con `Id` estable, fase y orden.
3. Un `IGameModule` que los registre; añadirlo en `GameComposition.CreateDefaultModules()`.
4. `.csproj` espejo en `Tools/Dotnet/<Módulo>/`, añadido a `Retaguardia.sln` y referenciado
   desde `Composition` y `Tests` (y desde `Presentation` y `UnityLayer/UI` si tiene panel).
   Un módulo que necesite datos de otro lo hace por un contrato en un ensamblado común
   (p. ej. `Economy.ISectorSupply`), nunca con una referencia directa entre módulos.
5. `python3 Tools/unity_meta.py` para generar los `.meta`; `Tools/verify.sh` debe quedar en verde.

## 10. Versionado

- `GameVersion.Current` refleja la versión del roadmap (`0.0.X`).
- Cada versión deja el proyecto compilando, con pruebas en verde y la simulación sin
  cabeza conforme; se registra en `CHANGELOG.md`.
