# Módulo COMBATE

**Estado:** operativo desde 0.0.41 (estructura del perímetro); guarniciones y escuadras desde 0.0.42.

## Responsabilidad
Sectores del perímetro, guarniciones y escuadras, oleadas, consumo de munición por
arma, integridad de fortificaciones, caída y recaptura de sectores (0.0.41 – 0.0.55).

## Reglas de arquitectura
- Ensamblado `Retaguardia.Combat` en C# puro (`noEngineReferences: true`).
- Depende de `Retaguardia.Core`, `Retaguardia.Data` y `Retaguardia.Economy`. No depende de
  Logística: lee el abastecimiento de los sectores por el contrato `Economy.ISectorSupply` (que
  publica `OutpostState`) y le devuelve la postura de cada guarnición como intensidad de consumo
  (`StatKeys.SectorUpkeep(sector)`, fuente `cmb.posture.<sector>`).
- Subsistemas en las fases `SimulationPhase.Frontline` y `SimulationPhase.Resolution`.
- Composición de oleadas y bajas solo con flujos `SimulationContext.GetRandomStream("cmb.*")`.
- Partes en la red `LogChannel.Combat`; bajas con nombre y rango, tono seco y sin dramatismo.

## Piezas
| Archivo | Función |
|---|---|
| `CombatModule` | Registra `PerimeterState`, `GarrisonState`, `PerimeterSystem` y `GarrisonSystem`. |
| `CombatCounters` | Contadores `cmb.*`: contactos, corta distancia, infectados, desgaste, reparado, construidas, inutilizadas, partes de situación; desde 0.0.42 muertos, heridos, evacuados, reemplazos recibidos y enviados y escuadras formadas. |
| `Perimeter/PerimeterState` | Seis `FrontSector` con sus `FrontApproach` y `FieldPosition`, obras (`FortificationJob`), postura (`SectorPosture`), mantenimiento automático, debilidad con histéresis, contactos recientes y totales. Calcula por acceso fuego protegido, obstáculo, vigilancia de día y de noche, iluminación y solidez; por sector, solidez, integridad, acceso más débil, secciones de zapadores y flancos. Guardado `cmb.perimeter` y huella. |
| `Perimeter/PerimeterSystem` | MANDO DEL PERÍMETRO (Frontline, orden 10), cada minuto con el enlace (`unl.tab.front`): intemperie, obras de los zapadores (traslado del material, construcción, reparación), mantenimiento cada 30 min, debilidad y flancos, contactos en los accesos (flujo `cmb.perimeter`) y parte de situación a las 0600 y 1800. |
| `Garrison/Squad` | Escuadra (`Squad`: indicativo `AMP-1/PN`, puesto, estado `SquadStatus`, plantilla de `Soldier` por plaza) y soldado (`Soldier`: número de serie, estado `SoldierStatus`, escuadra y plaza, alta o llegada). `Evaluate` calcula presentes, ausentes, en camino, eficacia y fuego contra masas. |
| `Garrison/GarrisonState` | JEFATURA DE PERSONAL DEL PERÍMETRO: escuadras, soldados, reserva de reemplazos en Base Central, cobertura automática, prioridad, bajas (`Inflict`), asignación por criticidad (`Allocate`), llegada del Alto Mando (`Receive`), totales. Guardado `cmb.garrison` y huella. |
| `Garrison/GarrisonSystem` | Frontline, orden 20, cada minuto con el enlace: estadillo inicial, formación, marcha, posición y repliegue de escuadras, incorporación de reemplazos, altas del puesto de socorro, cobertura automática cada 15 min y reemplazos del Alto Mando a las 0600. Reevalúa el perímetro cuando cambia la guarnición. |
| `Garrison/GarrisonCommands` | `FormSquadCommand`, `RedeploySquadCommand`, `WithdrawSquadCommand`, `ReplaceCasualtiesCommand`, `SetAutoReplaceCommand` y `SetReplacementPriorityCommand`, con `GarrisonResult`. |
| `Perimeter/PerimeterCommands` | `SetSectorPostureCommand`, `OrderFortificationCommand` (construir con material de Base Central o priorizar una reparación), `CancelFortificationCommand` (devuelve el material si no ha llegado) y `SetAutoRepairCommand`. |

## Reglas de la estructura del perímetro (0.0.41)
- Solidez de un acceso: `0.6 × fuego + 0.4 × obstáculo`. Desde 0.0.42 el fuego lo aportan las
  escuadras (ver abajo); la protección de las posiciones de tiro, `1 − Π(1 − valor × estado)`, lo
  multiplica. El obstáculo es igual con alambradas, barricadas y muros. Solidez del
  sector: media de sus accesos ponderada por exposición.
- Vigilancia de día: `0.7 − 0.4 × cubierta + 0.35 × torres + postura`, por `combat.watch`; de
  noche, por `0.45 + 0.55 × iluminación de los proyectores`.
- Contacto por minuto: `0.12/60 × amenaza del sector × combat.threat × fase` (noche ×1.8, alba y
  anochecer ×1.3) × 1.15 con un flanco expuesto. El acceso se elige por exposición (×1.5 si da al
  flanco expuesto). Detectado a distancia desgasta poco; a corta distancia, seis veces más. Los
  obstáculos absorben parte del daño; un acceso sin posiciones en servicio es una infiltración que
  castiga las posiciones de tiro de todo el sector.
- Un sector débil (solidez < 20 %, se recupera al 24 %) expone el flanco derecho de su vecino
  izquierdo y el izquierdo de su vecino derecho.
- Postura: NORMAL, REFORZADA (consumo ×1.25, desgaste ×0.75, vigilancia +8, obras al 85 %) y
  MÁXIMA (×1.6, ×0.5, +16, obras al 50 %).
- Obras: una sección de zapadores por obra; reparación a 25 puntos/h por sección
  (`combat.fort.repair`, ×0.6 de noche), construcción en sus horas de trabajo tras el traslado del
  material desde Base Central a 30 km/h. Secciones = catálogo + `combat.engineers`.

## Reglas de las guarniciones (0.0.42)
- Cada sector tiene `garrisonSlots` plazas de escuadra. El perímetro empieza con 26 escuadras
  (152 hombres) y 12 hombres de reserva en Base Central; el parque de HC empieza sin guarnecer.
- Eficacia de una escuadra en posición: fusileros, presentes / plantilla; equipo de arma, el arma
  (1 con tirador y cargador, `crewPenalty` con uno, la mitad sin ninguno) × apoyo
  `0.8 + 0.2 × resto presente / resto`. Sin jefe, ×0.85. Fuera de posición no tira.
- Fuego de un acceso: `(1 − (1 − mortero) × Π(1 − eficacia × fuego de la escuadra)) × (0.5 + 0.5 ×
  protección)`; contra masas (grupos de 15 o más), con el fuego contra masas. Los morteros del
  sector apoyan todos sus accesos (×0.6). Sin hombres en posición o sin posiciones de tiro en
  servicio y sin obstáculo vivo, el contacto es una infiltración.
- Bajas por contacto: `tamaño × 0.03 × exposición × (1 − 0.6 × protección) × (1 − 0.5 × fuego) ×
  combat.casualties`; exposición 1 a corta distancia, 0.06 a distancia y 1.6 en una infiltración
  (víctimas de todo el sector). Desenlace: 25 % muerto (40 % en infiltración), 20 % herido grave
  evacuado y el resto herido leve, que conserva la plaza y vuelve con el alta a las 72 h
  (`personnel.recovery`) o, si su plaza ya se cubrió, pasa a la reserva.
- Reemplazos: la reserva cubre las plazas vacantes por criticidad (tirador, cargador, jefe, tirador
  selecto, fusilero, proveedor), primero el sector prioritario, cada 15 min con la cobertura
  automática o a demanda; llegan a 30 km/h. El Alto Mando envía 4 hombres a las 0600
  (`personnel.replacements`) hasta el tope de la reserva, 40 (`personnel.reserve`).
- Formar una escuadra cuesta hombres de la reserva y material, tarda sus horas de instrucción en
  Base Central y marcha al sector; ocupa una plaza en el acto. Cambiar de puesto tarda 20 min; el
  acceso de origen pierde el fuego al momento. Replegarla libera la plaza, devuelve el material al
  llegar a Base Central y los hombres a la reserva.
