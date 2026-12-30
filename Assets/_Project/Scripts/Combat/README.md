# Módulo COMBATE

**Estado:** operativo desde 0.0.41 (estructura del perímetro); guarniciones y escuadras desde 0.0.42;
filiación desde 0.0.43; motor de amenaza, picos de actividad y hordas en oleadas desde 0.0.44;
munición por arma y ráfaga desde 0.0.45; integridad, estado y caída de sector desde 0.0.46;
ocupación del sector caído y operaciones de recaptura desde 0.0.47; tiempo restante de combate
por sector desde 0.0.48; apoyo de fuegos de las secciones de morteros, presión por sector y plan
de fuegos desde 0.0.49; fatiga de las escuadras, descanso, relevo y rotación automática desde 0.0.50;
bonificaciones estratégicas por sector sostenido, grados, explotación y producción desde 0.0.51;
contactos por hora previstos y escalón de amenaza de cada sector para el monitor del frente desde 0.0.52;
alertas críticas del oficial de guardia, acuse de recibo, elevación y repetición desde 0.0.53;
evacuación parcial o total de sectores, saca del depósito, repliegue por escalones y cesión desde 0.0.54;
Jefatura de Operaciones del frente, tensión por sector, valoración del frente, medidas delegadas,
propuestas al mando y parte diario de operaciones desde 0.0.55 (cierre de la fase 4); moral operativa
de las escuadras y de la retaguardia, golpes por bajas, rancho caliente al frente y parte diario de
moral desde 0.0.58; cuadro de veteranos que pasa con el repliegue estratégico, relevo en el sitio de la
dotación inicial y relación de caídos del cuadro entre campañas desde 0.0.63; Junta de Recompensas,
condecoraciones con cupo por campaña, moral de los condecorados y libro de hitos del mando desde 0.0.64.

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
| `CombatModule` | Registra `PerimeterState`, `GarrisonState`, `ThreatState`, `AmmunitionState` (también como `ISectorExpenditure`), `SectorIntegrityState`, `ThreatSystem`, `PerimeterSystem`, `AmmunitionSystem`, `GarrisonSystem` y `SectorIntegritySystem`. |
| `CombatCounters` | Contadores `cmb.*`: contactos, corta distancia, infectados, desgaste, reparado, construidas, inutilizadas, partes de situación; desde 0.0.42 muertos, heridos, evacuados, reemplazos recibidos y enviados y escuadras formadas; desde 0.0.43 ascensos y relevos en el mando; desde 0.0.44 picos (`cmb.peaks`), hordas (`cmb.hordes`) y oleadas (`cmb.waves`); desde 0.0.46 cambios de estado (`cmb.status.changes`), sectores caídos (`cmb.sector.falls`) y puntos de control perdidos (`cmb.control.lost`). |
| `Perimeter/PerimeterState` | Seis `FrontSector` con sus `FrontApproach` y `FieldPosition`, obras (`FortificationJob`), postura (`SectorPosture`), mantenimiento automático, debilidad con histéresis, contactos recientes y totales. Calcula por acceso fuego protegido, obstáculo, vigilancia de día y de noche, iluminación y solidez; por sector, solidez, integridad, acceso más débil, secciones de zapadores y flancos. Guardado `cmb.perimeter` y huella. |
| `Perimeter/PerimeterSystem` | MANDO DEL PERÍMETRO (Frontline, orden 10), cada minuto con el enlace (`unl.tab.front`): intemperie, obras de los zapadores (traslado del material, construcción, reparación), mantenimiento cada 30 min, debilidad y flancos, contactos en los accesos (flujo `cmb.perimeter`) y parte de situación a las 0600 y 1800. |
| `Garrison/Squad` | Escuadra (`Squad`: indicativo `AMP-1/PN`, puesto, estado `SquadStatus`, plantilla de `Soldier` por plaza) y soldado (`Soldier`: número de serie, estado `SoldierStatus`, escuadra y plaza, alta o llegada). `Evaluate` calcula presentes, ausentes, en camino, eficacia y fuego contra masas. |
| `Garrison/GarrisonState` | JEFATURA DE PERSONAL DEL PERÍMETRO: escuadras, soldados, reserva de reemplazos en Base Central, cobertura automática, prioridad, bajas (`Inflict`), asignación por criticidad (`Allocate`), llegada del Alto Mando (`Receive`), totales. Guardado `cmb.garrison` y huella. |
| `Garrison/GarrisonSystem` | Frontline, orden 20, cada minuto con el enlace: estadillo inicial, formación, marcha, posición y repliegue de escuadras, incorporación de reemplazos, altas del puesto de socorro, cobertura automática cada 15 min y reemplazos del Alto Mando a las 0600. Reevalúa el perímetro cuando cambia la guarnición. |
| `Garrison/GarrisonCommands` | `FormSquadCommand`, `RedeploySquadCommand`, `WithdrawSquadCommand`, `ReplaceCasualtiesCommand`, `SetAutoReplaceCommand` y `SetReplacementPriorityCommand`, con `GarrisonResult`. |
| `Threat/ThreatState` | Amenaza del perímetro (0.0.44): fase vigente, plan de alerta (`AlertPlan`), pico de actividad (`ActivityPeak`) y horda (`Horde`) en curso o anunciados, grupos de la oleada pendientes (`Assault`), registro de la Sección (`IntelReport`, 10), archivo de hordas (`HordeRecord`, 6), abatidos y contactos por clase, sectores elevados por el plan y totales. Reloj propio en minutos absolutos de campaña y día del enlace. Guardado `cmb.threat` y huella. |
| `Threat/ThreatSystem` | SECCIÓN DE INTELIGENCIA (Frontline, orden 5, antes del mando del perímetro), cada minuto con el enlace: fase por día, programación, preaviso, inicio y fin de los picos; decisión de la horda a las 1800, preaviso, oleadas y parte de horda rechazada; plan de alerta (flujo `cmb.threat`). |
| `Threat/ThreatCommands` | `SetAlertPlanCommand` (sin plan, alerta reforzada o máxima alerta). |
| `Ammunition/AmmunitionState` | Municionamiento de las guarniciones (0.0.45): un `AmmoCaliber` por calibre en uso (disparos por hora y sector en una ventana de 24 h, cajas retiradas del depósito, entregadas por el Alto Mando y desatendidas), gasto de cada contacto (`Engage`), fuego de posición (`Watch`), cambios de estado con su parte (`Settle`), gasto previsto y medido por sector (`ISectorExpenditure.PerDayOf`) y cláusula del parte de situación. Guardado `cmb.ammo` y huella. |
| `Ammunition/AmmunitionSystem` | MUNICIONAMIENTO (Frontline, orden 15, entre el mando del perímetro y la jefatura de personal), cada minuto con el enlace: fuego de posición de las escuadras en posición, ventana horaria y reposición cada 20 min por cajas enteras del depósito del puesto (`ISectorSupply.Draw`) o del Alto Mando sin sostenimiento de los puestos, con partes de depósito sin cajas y de recuperación. |
| `Integrity/SectorIntegrityState` | Integridad de los sectores (0.0.46): un `SectorIntegrity` por sector con los cinco factores medidos, el índice, el factor que más resta, el estado (`SectorStatus`), el control del interior, la última infiltración, el anillo de 24 h con el peor estado de cada hora, el riesgo de caída y el balance de la caída. `StatusFor` (con histéresis), `Breach` (pérdida de control por infiltración), cláusula del parte de situación y totales. Guardado `cmb.integrity` y huella; al cargar mide de nuevo el índice. |
| `Integrity/SectorIntegritySystem` | MANDO DEL PERÍMETRO (Frontline, orden 25, tras la jefatura de personal), cada minuto con el enlace: mide los factores, cambia el estado con su parte, lleva el control del interior (recuperación tras una hora sin infiltraciones, pérdida sin nadie en posición) y resuelve la caída: repliegue bajo presión (`GarrisonState.Rout`, flujo `cmb.integrity`), posiciones arrasadas (`PerimeterState.Overrun`), depósito del puesto perdido (`ISectorSupply.Abandon`) y presión sobre los vecinos (`EvaluateFlanks`). |
| `Recovery/RecoveryState` | Recuperación de sectores (0.0.47, servicio, guardado `cmb.recovery`): por sector un `SectorInfestation` (ocupación, infectados en el interior, máximo, tope, consolidación en curso, ganados y rechazos), las operaciones de recaptura (`RecaptureOperation`: plan, escuadras, fase `Staging`/`March`/`Assault`, minutos restantes, potencia, infectados empeñados, relación de fuerzas y probabilidad) y el historial (`RecaptureRecord`, 12 últimos). Calcula la infestación inicial, su tope y su ritmo (amenaza, fase y sector), la proyección al asalto, la potencia de una escuadra (presentes × veteranía × (fuego + fuego contra masas)), la relación de fuerzas, la probabilidad (fortuna del combate uniforme en 1 ± dispersión), su inversa (potencia para una probabilidad) y el factor de bajas; y la cláusula del parte de situación. |
| `Recovery/RecoverySystem` | RECUPERACIÓN DE SECTORES (Frontline, orden 30, tras el mando del perímetro), cada minuto con el enlace: ocupa el sector al caer (parte prioritario con la estimación de inteligencia) y hace crecer la infestación hasta su tope (salvo durante el asalto); lleva las fases de cada operación (alistamiento, marcha, asalto con gasto de munición) y la resuelve con una tirada del flujo `cmb.recovery`: recaptura (estado rojo con el control del plan, contención y consolidación, ruinas acondicionadas, guarnición, puesto reabierto, flancos, parte flash) o rechazo (bajas, infestación batida, repliegue, parte inmediato). |
| `Recovery/RecoveryCommands` | `OrderRecaptureCommand` (sector caído, plan autorizado, 2–6 escuadras de tiro directo dentro de las plazas, hombres de la reserva y material del plan y de las armas) y `CancelRecaptureCommand` (en alistamiento disuelve y devuelve todo; en marcha da la vuelta; en asalto no se puede). `RecoveryResult` y sus etiquetas. |
| `Endurance/EnduranceState` | Tiempo restante de combate (0.0.48, servicio, guardado `cmb.endurance`, implementa `ISectorEndurance`): por sector un `SectorEndurance` con una `EnduranceLine` por calibre (escuadras, munición a mano, depósito del puesto, lo que va en camino con el primer convoy o vuelo y su llegada, consumo medido en 18 tramos de 10 min, última hora, fuego de posición, consumo efectivo y horas en el sector, contando lo que llega y con el perfil de 24 h), el calibre que limita, el nivel con su histéresis, el historial de 24 h y los avisos. `Project` (consumo constante con lotes a su hora), la previsión hora a hora, `SquadMinutes`, `LevelFor`/`ImproveTo`, textos del detalle y la cláusula del parte. |
| `Endurance/EnduranceSystem` | MUNICIONAMIENTO, tiempo de combate (Frontline, orden 35, tras la recuperación), cada minuto con la munición en seguimiento: anota los disparos del minuto, mide cada sector, cambia el nivel (empeora al momento con parte de la precedencia del nivel; mejora tras 60 min por encima del margen, con parte solo al salir de BAJO o peor) y anota el historial cada hora. Primera hora de asentamiento sin partes y resumen del frente al terminarla. |
| `FireSupport/FireSupportState` | Apoyo de fuegos (0.0.49, servicio, guardado `cmb.fires`): por sector un `SectorFires` con su sección de morteros (`FireUnit`: piezas de 81 mm en posición, dotación, veteranía, granadas y dotación de carga, misión), la presión (probabilidad de contacto × 60 × grupo medio de la fase + horda anunciada entre 3 h), la presión con el fuego en curso, el nivel `PressureLevel` con su motivo, la supresión y la atrición del hostigamiento y lo batido; las misiones en curso (`FireMission`: número, definición, objetivo, sección, horas, plan o mando, granadas, batidos, grupos, contactos evitados, cobertura, fuego interrumpido) y el historial (`FireMissionRecord`, 12 últimas). Alcance (su sector y los vecinos, ninguno caído), eficacia (70 % sobre el vecino), rendimiento por clase de infectado, tiro por salvas con `AmmunitionState.Shoot` sin bajar de la reserva si la misión es del plan, `ContactFactor`, `Attrit` y `FinalFire` (ganchos del mando del perímetro), la cláusula del parte. |
| `FireSupport/FireSupportSystem` | CENTRAL DE FUEGOS (Frontline, orden 8, tras la amenaza y antes del mando del perímetro), cada minuto con la munición y el perímetro en servicio: parte de servicio al enlazar, recompone las secciones, mide la presión, cierra las misiones (sector caído, sección perdida o sin piezas, horda rechazada, fin del pico para el hostigamiento del plan, cumplida), abre las del plan automático, tira el hostigamiento a su ritmo, reparte su efecto, bate con la barrera cada grupo de la oleada pendiente antes de que llegue (parte por sector y oleada), avisa del fuego interrumpido y de su reanudación, anota los contactos evitados y los contadores `cmb.fires.*`. |
| `FireSupport/FireSupportCommands` | `OrderFireMissionCommand` (misión, sector objetivo y sector de la sección: alcance, piezas, granadas, sección libre, horda anunciada para la barrera, 12 misiones como máximo), `CancelFireMissionCommand` y `SetFirePlanCommand`. `FireResult` con sus etiquetas, `Check` y el texto de la orden. |
| `Fatigue/FatigueState` | Fatiga y rotación (0.0.50, servicio, guardado `cmb.fatigue`; la fatiga de cada escuadra se guarda con la guarnición): equilibrio por postura y noche, ritmo de cada escuadra (sube o baja hacia el equilibrio en su puesto, recupera en descanso, más lento con contacto reciente), carga de los contactos (`ContactLoad`, `SupportLoadFor`), nivel con histéresis (`LevelFor`), relevos en curso (`ReliefOperation`), rotación automática por sector (`SectorRotation`), historial, minutos-escuadra cansadas y agotadas, totales y cláusula del parte de situación. |
| `Fatigue/FatigueSystem` | ROTACIÓN Y FATIGA DE LA GUARNICIÓN (Frontline, orden 22, tras la guarnición y antes del mando del perímetro), cada minuto con el perímetro en servicio: parte de servicio al enlazar (escuadras al equilibrio de su postura), avanza la fatiga, cambia el nivel con parte (la precedencia la da el nivel; AGOTADA o peor solicita relevo con la escuadra disponible o sin ella), caídas por agotamiento de EXTENUADA (azar `cmb.fatigue`), termina los relevos y cada 10 min aplica la rotación automática de los sectores que la tienen. `IRestoreFinalizer`: tras cargar reaplica los efectos y recompone el fuego. |
| `Fatigue/FatigueCommands` | `RestSquadCommand`, `ReturnSquadCommand`, `RelieveSquadCommand` (relevo con la escuadra indicada o con la mejor en descanso del sector) y `SetRotationCommand` (un sector o todos). `RotationResult` con sus etiquetas. |
| `Morale/MoraleState` | Moral operativa (0.0.58, servicio, guardado `cmb.morale`; la moral de cada escuadra se guarda con la guarnición): moral, nivel, objetivo, golpe y alivio de la retaguardia; noticias ya contadas (muertos, caídas y recapturas, hordas, accidentes y evacuados de servicio); rancho por sector (`SectorMess`: ordenado, último servicio, hombres, raciones y parte servida); objetivos con sus factores (`FrontTarget`, `RearTargetNow`, `MoraleFactor`), paso hacia el objetivo y vida media; media y escuadra más baja por sector, recuento por nivel, partes (`MoraleReport`, 7) y cambios de nivel (`MoraleChange`, 16). |
| `Morale/MoraleSystem` | MORAL OPERATIVA (Frontline, orden 23, tras la fatiga y antes de la integridad), cada minuto: al arrancar toma las noticias ya ocurridas y da parte; a cada hora en punto desvanece golpes y alivios, cuenta las noticias nuevas y lleva escuadras y retaguardia hacia su objetivo, con parte (prioritario al caer a BAJA o peor) y efectos al cambiar de nivel; a la hora del rancho lo sirve a los sectores ordenados con raciones de la cámara de víveres (a prorrata si no alcanzan); a las 0600, parte de moral. |
| `Morale/MoraleCommands` | `SetHotMealCommand` (rancho caliente al frente en un sector o en todos los que no han caído) con `MoraleResult` y sus etiquetas. |
| `Strategic/StrategicState` | Sectores sostenidos (0.0.51, servicio, guardado `cmb.strategic`): por sector (`SectorHold`) si se sostiene, minutos sostenido sin caer, grado (`HoldGrade`), explotación ordenada y en vigor, factor (grado × estado × explotación), atracción de infectados, producción pendiente, entregada, del día y sin sitio por línea, pérdidas, recuperaciones, anillo de factor de 24 h; mide (`Measure`) y aplica (`Apply`: fuente de modificadores `cmb.strategic.<sector>` con la bonificación escalada y la atracción del `FrontSector`), historial, totales, vidas salvadas (`GarrisonState.TotalSaved`), textos del frente, de la entrega y del parte de situación. |
| `Strategic/StrategicSystem` | SECTORES SOSTENIDOS (Frontline, orden 27, tras la integridad y antes de la recuperación), cada minuto con el perímetro en servicio: al enlazar acredita 24 h a los sectores sostenidos; cuenta las horas sostenido (no en ROJO), asciende de grado con parte, pierde la bonificación con la caída y la recupera en grado inicial con la recaptura, suspende y reanuda la explotación intensiva por el estado, acumula y entrega cada hora la producción en Base Central y a las 0600 da el parte diario. `IRestoreFinalizer`: tras cargar reaplica las fuentes y la atracción. |
| `Strategic/StrategicCommands` | `SetExploitationCommand` (RESTRINGIDA, ORDINARIA, INTENSIVA por sector) con `ExploitationResult` y sus etiquetas. |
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
  `0.8 + 0.2 × resto presente / resto`. Sin jefe, ×0.85 (desde 0.0.43, según el mando y la
  veteranía: véase la filiación). Fuera de posición no tira.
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

## Reglas de la amenaza (0.0.44)
- Clases de infectados (`infected.json`): CAMINANTES (referencia), CORREDORES (detección ×0.6,
  evasión ×0.75, letalidad ×1.6), MASA (compactos, ×2.2 de tamaño, desgaste ×1.7) y ACORAZADOS
  (blindaje 0.85, desgaste ×2.6, letalidad ×1.8, grupos pequeños).
- Fases (`threat.json`) por días naturales desde el enlace: AMENAZA DISPERSA (día 0), GRUPOS EN
  APROXIMACIÓN (2), CONCENTRACIONES (5), PRESIÓN SOSTENIDA (9) y OFENSIVA GENERAL (14). Cada fase
  multiplica la frecuencia de contactos (×1.0 a ×1.7), fija la composición y la cadencia de picos y
  hordas. El cambio de fase es un parte prioritario de la Sección.
- Contacto ordinario: la clase sale de la composición de la fase; el tamaño se multiplica por el de
  la clase. Detección × la de la clase (2–97 %). Fuego efectivo: el de masas si el grupo es una
  masa o la clase es compacta; × evasión × (1 − blindaje) + fuego contra acorazados × blindaje.
  Desgaste × el de la clase; bajas × su letalidad. El parte nombra el grupo: «GRUPO DE 6
  CORREDORES», «MASA DE 30 INFECTADOS».
- Fuego contra acorazados de cada acceso: el `armorFire` de sus escuadras (fusileros 0.03,
  ametralladora 0.08, pesada 0.38, contracarro 0.72, morteros 0.34) por manning y veteranía,
  protegido como el fuego ordinario.
- Picos de actividad: uno cada `peakEvery` días (×0.5–1.5) sobre un sector elegido por su
  amenaza, de `peakHours` horas, con contactos × `peakFactor` en el sector y × (1 + 0.25 ×
  (factor − 1)) en sus vecinos. Preaviso de 1 h.
- Hordas: en las fases con `hordeEvery`, la primera noche es la siguiente al cambio de fase; luego
  cada `hordeEvery` noches. A las 1800 la Sección decide el sector (amenaza × max(0.25, 1.4 −
  solidez) × 1.2 con un flanco expuesto) y el tamaño (`hordeSize` × amenaza del sector ×
  `combat.threat`); primer contacto entre las 2200 y la 0100, con 2 h de preaviso. Llega en
  `hordeWaves` oleadas (las últimas más nutridas, 20–45 min entre ellas) de grupos de 8–25 ×
  √tamaño de clase; en horda las clases compactas pesan el doble. Los grupos de una oleada se
  resuelven en el mismo minuto, cargan sobre los accesos más débiles (exposición × max(0.1, 1.6 −
  solidez)) y cada grupo que alcanza un acceso satura su fuego un 25 % para el siguiente. Al
  llegar el último grupo, parte de horda rechazada con abatidos por clase, bajas, infiltraciones y
  solidez del sector.
- Preaviso: +1 h por nivel de PUESTOS DE ESCUCHA AVANZADOS (`combat.warning`).
- Plan de alerta: con el preaviso, el sector amenazado pasa a la postura del plan si estaba por
  debajo; al cesar la amenaza vuelve a la anterior, salvo que el mando la haya cambiado.
- Sin amenaza (`combat.threat` = 0) no hay picos ni hordas; las fases avanzan igualmente.

## Reglas de la munición (0.0.45)
- Cada escuadra tipo lleva su dotación a mano (`ammo` en `squads.json`): fusileros 840 cartuchos de
  5.56 (ráfaga 12), ametralladora 1.200 de 7.62 (ráfaga 25), pesada 300 de 12.7 (ráfaga 10),
  contracarro 6 cohetes (de uno en uno) y morteros 16 granadas (salvas de 2). Las dotaciones de
  arma (ametralladora, pesada y contracarro) llevan además 9 mm de arma personal.
- Estado: NORMAL; ESCASA por debajo de la cuarta parte de la dotación (fuego racionado al 75 %);
  SIN MUNICIÓN sin cartuchos para una ráfaga. Sin munición del arma principal, la ametralladora
  sigue con sus armas cortas al 20 %, la pesada al 15 % y el contracarro, sin cohetes, conserva su
  fuego ordinario pero cae al 10 % contra masas y acorazados; los fusileros quedan sin fuego. Sin
  munición del arma personal, la dotación de arma queda sin fuego.
- Gasto por contacto, sobre las escuadras del acceso en posición: una ráfaga por infectado × la
  dotación presente, ×1.5 a corta distancia o con infiltración y × (1 + 2 × blindaje) de la clase;
  como mínimo una ráfaga. El contracarro solo tira cohetes contra masas y acorazados (uno por
  acorazado; uno por cada 15 de masa) y contra el resto tira con el arma personal. Los morteros del
  sector tiran una salva por cada 8 infectados en los contactos a distancia y en toda masa.
- Fuego de posición: `watch` cartuchos por hora (fusileros 24, ametralladora 80, pesada 24,
  morteros 0.5) × 1.5 de noche × el gasto de la postura × la dotación presente; a la mitad con
  munición escasa y nada sin munición.
- Reposición cada 20 min hasta la dotación, por cajas enteras, del depósito del puesto del sector.
  Lo que no hay queda desatendido (`log.outposts.unmet`) con un aviso por calibre y sector; al
  reponer, parte de recuperación con las escuadras que recobran el fuego. Sin sostenimiento de
  los puestos (`log.upkeep` = 0) repone el Alto Mando sin límite.
- Cuenta del puesto: las cajas que retiran las escuadras de un artículo con asignación diaria se
  descuentan de esa asignación (crédito de hasta medio día); el puesto gasta lo mayor entre la
  asignación y el fuego real. Los calibres de las armas de dotación sin asignación en el puesto
  tienen línea solo de combate: el Alto Mando entrega 3 días al gasto previsto al enlazar y la
  autonomía y la demanda de las órdenes de ruta y del puente aéreo siguen el mayor entre el gasto
  previsto y el medido en 24 h.
- El parte de situación de las 0600 y las 1800 añade el estado de la munición y el gasto de 24 h
  por calibre.

## Reglas del tiempo restante de combate (0.0.48)
- Por sector y calibre en uso por las escuadras en posición (arma principal y arma personal): stock =
  munición a mano + depósito del puesto (sin servicio de abastecimiento, ilimitado: repone el Alto
  Mando). Lo que va en camino al puesto (convoyes fuera de regreso y vuelos no abortados, en cajas)
  entra a su hora de llegada.
- Consumo actual: disparos de las últimas 3 h (18 tramos de 10 min; al menos 30 min de ventana)
  entre los minutos cubiertos, y como mínimo el fuego de posición del arma principal (disparos de
  guardia × noche ×1.5 × postura × dotación; racionado a la mitad con munición escasa o sin ella).
- Horas de fuego del calibre: hasta agotar el stock al consumo actual con los lotes a su hora; las
  del sector, las del calibre que antes se agota (el que limita). También se dan solo con lo que hay
  en el sector y con la previsión hora a hora hasta 72 h, que toma en cada hora el mayor entre el
  consumo actual y el de esa hora en las últimas 24 h (nunca es más optimista).
- Niveles (`endurance.json`): SOSTENIDO desde 48 h, AJUSTADO desde 24 h, BAJO desde 8 h, CRÍTICO desde
  2 h y AGOTÁNDOSE por debajo. Empeora al momento, con parte de la precedencia del nivel (rutina,
  rutina, prioritario, inmediato, flash) con el calibre que limita, su munición, el consumo y lo que
  va en camino; en crítico o peor, la hora prevista de agotamiento. Mejora tras 60 min por encima del
  suelo más el margen (12, 4, 2 y 1 h); las mejoras solo dan parte al salir de BAJO o peor.
- La primera hora tras el enlace es de asentamiento: los niveles siguen al tiempo sin parte y sin
  contar como el peor, y la logística no lee el tiempo hasta terminarla. Al final, resumen del frente.
- Minutos de fuego de una escuadra: su munición a mano entre su parte del consumo del calibre en el
  sector (por dotación).
- El parte de situación de las 0600 y las 1800 lleva el tiempo de cada sector con su nivel y el
  calibre que limita.
- Las órdenes permanentes de palés a un puesto pueden disparar por tiempo restante de combate del
  sector bajo un mínimo de horas (6–72, 24 por defecto); sin seguimiento disparan por existencias.

## Reglas de fatiga y rotación (0.0.50)
- Fatiga de 0 a 100 por escuadra. En su puesto tiende al equilibrio de la postura del sector: 30 en
  VIGILANCIA NORMAL, 48 en ALERTA REFORZADA y 66 en MÁXIMA ALERTA, +8 de noche; sube 2.5 por hora y
  baja 1.2 por hora hacia él. En marcha +2 por hora; en asalto +8 por hora. En descanso en la
  retaguardia del sector baja 9 por hora (7 de noche), a la mitad con un contacto en el sector en
  los últimos 30 min.
- Contactos: cada escuadra de tiro directo en posición en el acceso que recibe el contacto suma
  0.8 + 0.06 por infectado a distancia, 2.5 + 0.22 a corta distancia y 4 + 0.3 en una infiltración
  (a todo el sector), ×1.25 de noche y como mucho 14. Los morteros del sector suman 0.4 + 0.03 por
  infectado en los contactos a distancia y contra masas.
- Niveles (`fatigue.json`): DESCANSADA, OPERATIVA desde 25, CANSADA desde 50 (fuego −10 %, munición
  +12 %, bajas en contacto +10 %), AGOTADA desde 70 (−22 %, +30 %, +25 %) y EXTENUADA desde 85 (−38 %,
  +55 %, +50 % y 3 % por hora de que un hombre caiga por agotamiento: al puesto de socorro, alta en 8 h).
  Al mejorar, cada nivel se deja 5 puntos por debajo de su suelo. El fuego de la escuadra, el de su
  sección de morteros, su consumo de munición y su riesgo de bajas aplican el efecto del nivel.
- Órdenes: DESCANSO (la escuadra sale de su puesto; avisa si el acceso queda sin guarnecer o el
  sector sin mortero), VUELTA AL PUESTO (10 min) y RELEVO (15 min; la de relevo, en descanso, del
  mismo sector y de la misma clase de fuego, toma el puesto y la relevada pasa a descanso). Ante un
  contacto, una escuadra en descanso vuelve a su puesto vacío.
- Rotación automática por sector (apagada por defecto), cada 10 min: releva la CANSADA o peor con
  una escuadra en descanso OPERATIVA o mejor y al menos 25 puntos más fresca; sin contacto en 30 min
  da descanso a la CANSADA si su puesto queda guarnecido por otra escuadra, y a la AGOTADA o peor
  aunque no lo quede si el sector lleva 60 min tranquilo; devuelve las descansadas al quedar
  DESCANSADAS, o antes con el puesto vacío, y todas las que no estén AGOTADAS ante una alarma.
- El parte de situación lleva la fatiga de la guarnición por niveles, las escuadras en descanso,
  los relevos y descansos desde el enlace, las bajas por agotamiento y los sectores con rotación.

## Reglas de los sectores sostenidos (0.0.51)
- Cada sector en nuestras manos da su bonificación (`sectors.json`: `bonus` y, desde 0.0.51,
  `output`) escalada por un factor = grado × estado × explotación. Grados (`holdgrades.json`):
  INICIAL desde 0 h (40 %), ESTABLECIDO desde 12 h (75 %) y CONSOLIDADO desde 48 h (100 %) sostenido
  sin caer. Estado (`sectorstatus.json`, campo `hold`): VERDE 100 %, ÁMBAR 70 %, ROJO 30 %, CAÍDO 0.
  En ROJO las horas sostenido no cuentan.
- Al enlazar con el perímetro los sectores sostenidos reciben 24 h de crédito: entran ESTABLECIDOS.
- Bonificaciones: PN riesgo en rutas −10 %; DF velocidad de convoy +12 % y cadencia del muelle +15 %;
  HC recuperación de heridos +25 % y muertos en combate −35 % (los que salva pasan a heridos graves
  evacuados con la misma tirada: `GarrisonState.Split`); ZI 12 kg/h de chatarra a Base Central y
  rendimiento de salvamento +25 %; AD consumo del puente aéreo −15 %; CE presión enemiga −10 %. Las
  porcentuales se escalan por el factor y las multiplicativas se elevan a él.
- Explotación (`exploitation.json`) por sector: RESTRINGIDA (bonificación ×0.5, atracción de
  infectados ×0.85), ORDINARIA (neutra) e INTENSIVA (×1.5, atracción ×1.25, suspendida en ROJO). La
  atracción multiplica la probabilidad de contacto del sector y su peso en picos y hordas.
- La caída pierde la bonificación, la producción pendiente y las horas sostenido; la recaptura la
  devuelve en grado INICIAL. La producción se acumula cada minuto y se entrega cada hora en Base
  Central; lo que no cabe se registra sin sitio.
- Partes: servicio al enlazar, ascenso de grado, pérdida y recuperación, suspensión y reanudación
  de la explotación, orden de explotación y parte diario a las 0600 (grados, bonificación media,
  producción de 24 h y vidas salvadas). El parte de situación lleva los sectores sostenidos.

## Reglas del apoyo de fuegos (0.0.49)
- Secciones: las piezas de mortero de 81 mm en posición de cada sector (dotación > 0, fuera de una
  operación de recaptura) forman su sección; la que más granadas tiene tira primero. Una sección tira
  una sola misión a la vez sobre su sector (eficacia 100 %) o sobre un vecino (70 %), sin sectores
  caídos de por medio. Las granadas salen de la munición a mano de las piezas (el gasto cuenta en la
  munición, el tiempo restante de combate y el depósito del puesto, que repone cada 20 min).
- Presión de un sector: probabilidad de contacto por minuto × 60 × grupo medio (7.5 × nivel de
  amenaza del sector × noche ×1.5 × tamaño medio de la fase) + infectados de la horda anunciada sobre
  él entre 3 h. EMERGENCIA con horda anunciada o en curso o con un pico de actividad en curso;
  ELEVADA con un pico anunciado, horda o pico en un vecino o un vecino caído; NORMAL en otro caso.
- Misiones (`firesupport.json`): HOSTIGAMIENTO (2 h, 6 granadas por pieza y hora con una salva al
  abrir, hasta 2 piezas): el sector recibe contactos −35 % y cada grupo corriente que llega −25 %
  (al menos uno llega; los batidos cuentan como abatidos), por la cobertura (dotación sobre las piezas
  pedidas × eficacia). BARRERA (con horda anunciada sobre el sector, hasta el fin de la horda o 6 h,
  hasta 2 piezas): cada grupo de cada oleada recibe 4 granadas por pieza antes de alcanzar los
  accesos; cada granada bate 0.9 × rendimiento de la clase × eficacia × veteranía; un grupo batido
  entero no llega. PROTECCIÓN FINAL (1 h, 1 pieza): cada grupo que llega a corta distancia recibe 2
  granadas por pieza (1.2 por granada) y el desgaste de las posiciones baja un 35 % × cobertura.
- Rendimiento por clase: masas compactas ×1.6, corredores por su evasión (0.75), acorazados con su
  blindaje al 40 % (0.49).
- Plan de fuegos automático (apagado por defecto): en EMERGENCIA abre la barrera ante la horda
  anunciada, el hostigamiento en el pico en curso (hasta su fin) y la protección final al primer
  contacto a corta distancia, con la sección propia o la vecina con más granadas de sobra (la propia
  cuenta doble); no baja de la reserva por pieza de cada misión (6, 4 y 2 granadas). Las misiones
  ordenadas por el mando tiran hasta la última granada. Sin granadas por encima de la reserva o sin
  piezas, el fuego se interrumpe con parte prioritario y se reanuda con la reposición.
- La horda acredita los batidos en la aproximación como abatidos y el parte de cierre los cita. El
  parte de situación lleva las misiones en curso y lo tirado y batido desde el enlace.

## Reglas de la recuperación de sector (0.0.47)
- Ocupación: al caer, el sector se llena de infectados: 40 × nivel de amenaza del sector, más 2 por
  hora × nivel × amenaza global × fase del día (×1.8 de noche) × factor del sector, hasta 240 ×
  nivel (`sectorstatus.json`, estado CAÍDO). Durante el asalto no entra nadie. Parte al ocupar y al
  llegar al tope.
- Planes (`recovery.json`): ASALTO INMEDIATO (alistamiento 1 h, asalto 1 h 30 min, 10 infectados
  por punto de potencia, fortuna ±60 %, 2–6 escuadras, 120 L de combustible, vuelve con el 30 % de
  control, ruinas al 20 %, 8 h de consolidación a +4/h conteniendo el 60 % de cada infiltración) y
  ASALTO DELIBERADO (6 h, 3 h, 13 por punto, ±45 %, 3–6 escuadras, 160 L y 60 kg de explosivo,
  45 %, ruinas al 40 %, 12 h a +4/h conteniendo el 75 %). Las escuadras se forman con hombres de la
  reserva y su material; los morteros no asaltan; el total cabe en las plazas del sector.
- Potencia de una escuadra: presentes × veteranía × (fuego + fuego contra masas). Relación de
  fuerzas R = potencia × infectados por punto / infectados al asalto. La fortuna del combate es
  uniforme en 1 ± dispersión: éxito si R × fortuna ≥ 1, así que con R ≥ 1/(1 − d) el éxito es
  seguro y con R ≤ 1/(1 + d) imposible. El asalto gasta munición del arma principal y de la personal
  (50 % de la dotación en el inmediato, 35 % en el deliberado).
- Recaptura: la infestación se limpia, las escuadras quedan de guarnición en sus puestos, el sector
  vuelve en ROJO con el control del plan y se mide de nuevo; la fuerza acondiciona las ruinas
  (cada posición construida queda al menos con la integridad del plan, en servicio) y los zapadores
  siguen; el puesto se reabre con el depósito vacío y los convoyes se reanudan; los flancos de los
  vecinos vuelven a cubrirse. Durante la consolidación el control sube por hora y cada infiltración
  cuesta la parte de contención menos. Bajas: pérdida del plan (12 % / 7 % por hombre) por un factor
  1.5 / (0.5 + R) entre 0.5 y 2.
- Rechazo: bajas mayores (35 % / 25 %), la infestación baja min(máximo, rechazo × R) (30 %·R hasta el
  50 %; 35 %·R hasta el 60 %) y la fuerza se repliega a Base Central, donde se disuelve.
- Suspender: en alistamiento la fuerza se disuelve y vuelve todo el material; en marcha da la vuelta
  (el material del plan se da por consumido); en pleno asalto no se puede.
- El parte de situación lleva los sectores caídos con su infestación y operación, y los recuperados
  en consolidación.

## Reglas del estado de sector (0.0.46)
- Índice de integridad: suma ponderada de cinco factores (`integrity.json`), cada uno limitado a
  [0, 1] sobre su referencia: solidez del frente (35 %, sobre el 40 %), integridad de las posiciones
  (15 %), dotación en posición frente a la plantilla del catálogo (20 %), munición a mano del arma
  principal de las escuadras en posición (20 %; sin munición cuenta cero) y autonomía del puesto
  (10 %, sobre 3 días; sin servicio de abastecimiento cuenta completa). Limita el factor que más
  resta (peso × hueco).
- Estado (`sectorstatus.json`): VERDE desde el 70 %, ÁMBAR desde el 45 %, ROJO por debajo. Se baja
  al cruzar el suelo; se vuelve a un estado mejor al pasar su suelo más el margen (5 puntos). Un
  cambio a peor da parte con el factor limitante (ámbar prioritario, rojo inmediato); a mejor, de
  rutina. Al enlazar, el estado sale del índice sin histéresis.
- Control del interior, de 100: cada infectado que se infiltra resta 1 punto en verde, 1.5 en ámbar
  y 2.5 en rojo, con un tope por infiltración de 20, 25 y 35 (ninguna sola tumba un sector con el
  control completo). Tras una hora sin infiltraciones se recupera 6, 3 o 0.5 puntos por hora. Sin
  nadie en posición pierde 10 puntos por hora. El parte de infiltración lleva el control y el riesgo
  de caída al bajar del 40 %.
- Caída, con el control a cero (parte flash): la guarnición se repliega a Base Central bajo presión
  (15 % de bajas de los presentes, mitad muertos y mitad evacuados, con su asiento en la relación),
  abandona las armas de dotación y el material de formación; las escuadras en formación se disuelven
  y las que marchaban dan la vuelta. Las posiciones quedan arrasadas, las obras canceladas y el
  depósito del puesto perdido; el puesto deja de consumir.
- Sector caído: sin contactos propios ni picos u hordas sobre él; los grupos que tenía pendientes
  cargan sobre el vecino en pie más débil. Cada vecino recibe contactos ×1.5 y sus accesos de flanco
  que dan al caído pesan ×2 (×1.5 con un vecino solo débil). No admite guarnición, postura ni obras;
  los convoyes y vuelos al puesto vuelven con la carga y las órdenes de ruta quedan en espera.
- El parte de situación de las 0600 y las 1800 añade el estado de cada sector.

## Reglas de la filiación (0.0.43)
- Cada hombre tiene nombre y dos apellidos distintos (`names.json`), empleo (`ranks.json`),
  experiencia y combates. La filiación sale del flujo `cmb.personnel`, que se guarda y entra en la
  huella: la misma semilla da la misma guarnición.
- Empleo inicial: el mejor que permite su experiencia sin pasar del empleo de su plaza
  (`squads.json`, `rank` de cada plaza). Jefes y tiradores empiezan con experiencia 12–34; el
  resto, 2–26. La reserva inicial: un cabo y once soldados bisoños.
- Veteranía: NOVATO (< 4), FOGUEADO (4–15) y VETERANO (≥ 15). La eficacia de una escuadra se
  multiplica por la media de sus hombres aptos (×0.9, ×1.0 y ×1.1).
- Experiencia: +1 por combate a corta distancia o infiltración, +0.25 por contacto a distancia en
  su acceso, +0.25 a los morteros del sector por cada contacto y +0.5 por jornada en línea a las
  0600. Solo suman los aptos de las escuadras en posición.
- Mando: con un jefe apto con empleo de cabo o superior, la escuadra rinde al 100 %. Si cae o es
  evacuado, el hombre apto de más empleo que no sirve el arma pasa a la plaza de jefe (relevo en el
  mando, parte prioritario). Si no lo hay, manda con carácter accidental el de más empleo aunque
  sirva el arma: la escuadra rinde al 93 %. Sin ningún cabo en pie, al 85 %.
- Antigüedad: más empleo, luego más experiencia, luego menor número de serie.
- Reserva: a las plazas de jefe, de tirador y con empleo de mando va el hombre más antiguo; al
  resto, el de menos empleo.
- Junta de ascensos a las 1800: asciende un empleo a quien reúne la experiencia del siguiente, sin
  pasar del empleo de su plaza.
- Relación de bajas: cada baja queda asentada con filiación, plaza, escuadra, sector, lugar, grupo
  fecha-hora y desenlace; el herido leve se marca de alta al volver. Guarda los 500 últimos
  asientos (salen primero los leves más antiguos). A las 0600, relación de las últimas 24 h con los
  muertos y evacuados por su nombre (prioritaria si hay muertos).
- Reemplazos: los primeros `personnel.ncos` de cada remesa (1) son cabos; el resto, soldados. Su
  experiencia es `personnel.training` (0) + 0–2; la del cabo, la de su empleo + entrenamiento.

## Escalón de amenaza del monitor del frente (0.0.52)
- `ThreatState.ContactsPerHour(sector, fase, factor)` da los contactos por hora previstos con la
  misma regla que el tirador de contactos de `PerimeterSystem`: `ContactChance` (frecuencia del
  perímetro, amenaza del sector, presión enemiga global, fase del día, flanco expuesto, presión de
  los vecinos caídos y atracción de la explotación) por `SectorFactor` (fase de la amenaza y pico
  de actividad). El factor recoge lo que Amenaza no ve: el monitor pasa el hostigamiento de la
  central de fuegos (`FireSupportState.ContactFactor`). Un sector caído da 0.
- `ThreatState.BandOf(sector, contactos/h)` toma el escalón más alto de `threatbands.json` (BAJA,
  MODERADA, ALTA, MUY ALTA) cuyo umbral alcanza; un pico de actividad sobre el sector lo sube un
  escalón (sin pasar de MUY ALTA) y una horda anunciada o en curso lo deja en HORDA.
- En el escenario sin cabeza `FrontMonitor` la previsión acumulada sobre 5 días queda a un 3 % de
  los contactos reales sin horda.

## Alertas críticas y prioridad de radio (0.0.53)
- `FrontAlertSystem` (OFICIAL DE GUARDIA, Frontline, orden 36) entra en servicio con el enlace del
  perímetro y vigila cada minuto cinco magnitudes por sector: nivel del tiempo restante de combate
  (solo asentado, tras la primera hora), estado del sector, escalón de amenaza con el hostigamiento,
  escuadras en posición sin munición y escuadras agotadas en la línea (en posición, en marcha o en
  asalto; no la que se repliega ni la que descansa).
- Cada magnitud toma la regla de `alerts.json` de umbral más alto alcanzado. Sin alerta abierta la
  abre con su precedencia (P, O o Z), su tono y el parte "ALERTA N · SECTOR · REGLA: lectura. ACUSE
  DE RECIBO REQUERIDO."; si la magnitud sube de regla la agrava (precedencia nunca menor, acuse
  nuevo). Si baja, la alerta remite a la regla inferior o se cierra solo cuando la mejora dura la
  permanencia de la regla (`holdMinutes`): sin parpadeo. Un sector perdido conserva solo su alerta de
  estado (SECTOR PERDIDO, Z); las demás se cierran con él.
- Sin acuse, una alerta con `escalateMinutes` sube un grado de precedencia al cumplirlo ("ALERTA N
  SIN ACUSE DE RECIBO EN X · ... ELEVADA A FLASH.") y vuelve a contar; una con `repeatMinutes` repite
  el parte ("REPETICIÓN ALERTA N ... SIN ACUSE DESDE HACE X."). `AcknowledgeAlertCommand(n)` (0:
  todas las pendientes) da el parte del puesto de mando con la espera y detiene ambas.
- A las 0600 el parte diario de alertas: altas del día por precedencia, elevadas por falta de acuse,
  acuse medio y alertas abiertas. El parte de situación lleva la cláusula "ALERTAS: N ABIERTAS (Z a,
  O b, P c), N SIN ACUSE DE RECIBO".
- En el escenario sin cabeza `Alerts` (4 días, ZI en explotación intensiva sin munición repuesta):
  sin acuse, 25 alertas, 29 elevaciones y 116 repeticiones, y ZI llega a MUNICIÓN AGOTÁNDOSE; con un
  operador que acusa a los 6 minutos y pulsa los convoyes urgentes ante cada alerta de TRC, acuse
  medio 5,8 min, ninguna elevada ni repetida, 17 convoyes y ZI no pasa de BAJO.

## Evacuación de sectores (0.0.54)
- `OrderEvacuationCommand(sector, plan)` ordena uno de los planes de `evacuation.json` en un sector
  en pie: REPLIEGUE DEL DEPÓSITO (desde ÁMBAR), REPLIEGUE DE ARMAS PESADAS (desde ÁMBAR) o
  EVACUACIÓN TOTAL (desde ROJO). Exige el enlace, el estado mínimo del plan, ninguna otra evacuación
  ni fuerza de recaptura consolidando el sector, algo que evacuar y el combustible del plan en Base
  Central. Fija la reserva de combate del depósito (el 35 % de cada munición en los dos primeros
  planes) y, con toda la guarnición en el alcance, disuelve las escuadras que se formaban para el
  sector con su material de vuelta al parque. Da el parte con la previsión.
- `EvacuationSystem` (MANDO DEL PERÍMETRO, Frontline, orden 26) saca el depósito al ritmo del plan
  (1,5 o 2 T por hora): munición primero, por cajas enteras, sin pasar de la reserva ni del sitio de
  Base Central. Lo que no cabe se queda y lo dice el parte. Mientras sale, las órdenes permanentes
  al puesto quedan en espera y el oficial de guardia no da alertas de TRC del sector.
- Las escuadras salen por escalones cada 15 o 20 minutos, la primera cumplido el intervalo: morteros,
  contracarro, ametralladora pesada, ametralladora y fusileros, a igualdad por número. Una que venía
  de camino da la vuelta. En ÁMBAR cada hombre que sale corre la mitad de las bajas del plan; en ROJO,
  todas (`GarrisonState.Echelon`, lugar REPLIEGUE ESCALONADO en la relación de bajas).
- En la EVACUACIÓN TOTAL la retaguardia (una escuadra de fusileros) cubre la saca del depósito y sale
  la última; con ella fuera el sector se cede: "SECTOR CEDIDO TRAS SU EVACUACIÓN", sin repliegue bajo
  presión ni armas abandonadas, posiciones intactas para la recaptura, parte INMEDIATO y alerta de
  sector perdido acusada de oficio. Una caída a mitad interrumpe la operación conservando lo ya
  salido. `SuspendEvacuationCommand` la detiene salvo con la cesión ordenada.
- El parte de situación lleva "EVACUACIONES EN CURSO: ZI (TOTAL) DEPÓSITO 100 % 2 ESCALONES".
- En el escenario sin cabeza `Evacuation` (ZI sin munición repuesta): sin evacuar, ZI cae el día 10
  con 5 escuadras que abandonan su material, el depósito perdido y las 5 posiciones arrasadas; con el
  repliegue de armas pesadas en ÁMBAR salen el contracarro y la ametralladora y 129 kg del depósito;
  con la evacuación total en ROJO salen las 5 escuadras (la retaguardia la última) y el sector se cede
  con las 5 posiciones en pie.

## Jefatura de Operaciones del frente (0.0.55)
- `FrontOperationsState` (`cmb.operations`, JEFATURA DE OPERACIONES) entra en servicio con el enlace
  del perímetro. Cada minuto mide la tensión de cada sector (0–100) con los pesos de `tension.json`:
  estado (VERDE, ÁMBAR, ROJO), nivel del TRC, escalón de amenaza, hombres en posición frente a la
  plantilla (90, 75 y 50 %) y escuadras agotadas en la línea (hasta 3); un sector caído vale 100. El
  índice del frente es el 60 % del sector más tenso y el 40 % de la media, y la valoración de
  `assessment.json` (ESTABLE, TENSO, CRÍTICO, DESBORDADO) cambia cuando el nuevo escalón se mantiene
  30 minutos, con su parte (INMEDIATO al desbordarse, rutina al mejorar).
- Cada 30 minutos la Jefatura repasa siete medidas por sector: postura, rotación automática,
  reposición de bajas, escuadra de refuerzo, obras, saca del depósito y evacuación total. Con la
  competencia delegada (`SetFrontDelegationCommand`: DISPOSITIVO, FUERZAS, OBRAS, REPLIEGUE) cursa la
  orden del mando que corresponde y da el parte "MEDIDA DE LA JEFATURA"; sin ella abre una propuesta
  (hasta 12 pendientes) que el mando aprueba (`ApproveProposalCommand`, cursa la orden en el acto) o
  desestima (`DeclineProposalCommand`, no vuelve en 12 h en ese sector). La que deja de proceder
  queda SIN OBJETO. La evacuación total no es delegable: la Jefatura solo la propone.
- Doctrina de la postura: sube con la tensión (TENSO, amenaza ALTA o ÁMBAR: REFORZADA; CRÍTICO, HORDA
  o ROJO: MÁXIMA) y baja un grado tras 12 h de calma, sin pasar del techo del TRC: solo SOSTENIDO
  admite MÁXIMA, AJUSTADO REFORZADA y BAJO o peor NORMAL, porque la alerta multiplica el consumo del
  puesto (×1,25 y ×1,6). Con el TRC BAJO tampoco se forman refuerzos para el sector. Si el mando
  cambia una postura que decidió la Jefatura, cuenta como veto y la Jefatura no la toca en 24 h.
- La saca del depósito solo se propone en ROJO con riesgo de caída y con al menos 150 kg que sacar;
  las obras, solo autorizadas y con el material en Base Central.
- PARTE DIARIO DE OPERACIONES a las 0600 (o `RequestOperationsReportCommand`, PARTE INMEDIATO, sin
  cerrar el libro): valoración e índice con la tendencia de 24 h, consumo (disparos y cajas de los
  depósitos), contactos, infectados abatidos, bajas de la relación, alertas, sectores perdidos, tiempo
  de cada sector en ÁMBAR, ROJO y CAÍDO, el más comprometido y la actividad de la Jefatura; por sector
  guarda el balance de las 24 h. El parte de situación lleva "JEFATURA DE OPERACIONES: FRENTE TENSO
  (ÍNDICE 35), CE EL MÁS COMPROMETIDO (49), 4 PROPUESTAS PENDIENTES".
- Escenario sin cabeza `Phase4Campaign` (cierre de la fase 4), nueve días, ZI y CE sin reponer: con
  el mando pasivo caen CE, ZI y HC y hay 132 bajas (46 por agotamiento); con las cuatro competencias
  delegadas caen los mismos tres sectores (sin abastecimiento no hay doctrina que los sostenga) con 54
  bajas (1 por agotamiento), 36 medidas y ninguna evacuación total. Cada parte diario cuadra con la
  relación de bajas, el reloj de estados y las caídas, y las alertas de estado siguen al estado.

## Moral operativa (0.0.58)
- Cinco niveles (`morale.json`): QUEBRANTADA desde 0, BAJA desde 25, FIRME desde 45, ALTA desde 70 y
  EXCELENTE desde 85, con 3 puntos de histéresis para perder un nivel. FIRME es neutro. En las
  escuadras el nivel multiplica el fuego (0,85 a 1,08, junto a la fatiga) y el riesgo de bajas en
  los contactos (1,15 a 0,92); en la retaguardia, el rendimiento de los oficios (0,85 a 1,08), los
  accidentes de servicio (×1,5 a ×0,7) y el aprendizaje (×0,8 a ×1,2).
- Objetivo de una escuadra: 60 + doctrina y mejoras (`personnel.morale`) + fatiga (DESCANSADA +5 a
  EXTENUADA −28) + munición (ESCASA −8, SIN MUNICIÓN −20) + mando (accidental −4, sin mando −10)
  + puesto del sector (abastecimiento corto, menos de 1,5 días, −8; sin abastecimiento, menos de 0,5,
  −16) + rancho caliente (+12 × parte servida durante 24 h) − golpe + alivio. La moral sube hacia
  el objetivo 1,5 puntos por hora y baja 3.
- Golpes: un muerto quita 12 a su escuadra y 3 a cada escuadra de la sección, un herido 4 (tope 60).
  Una horda rechazada da 6 de alivio a las escuadras del sector (tope 20). Golpe y alivio pierden la
  mitad en 36 h.
- Retaguardia: 60 + doctrina + estado de ración de los oficios por cabeza (REDUCIDA −8, MEDIA −20,
  SIN RACIÓN −40) + orden de racionamiento (NORMAL 0, RACIONADA −4, ESTRICTA −10, EXTRAORDINARIA
  +12) + plantillas incompletas (−1,5 por efectivo, tope −12) − golpe + alivio. Golpes: accidente de
  servicio 5, evacuado 12, muerto del frente 1, sector caído 20; alivio: sector recapturado 12. Sube
  1 por hora y baja 2; vida media de 48 h.
- Rancho caliente al frente: a las 1300, un cuarto de ración por hombre en posición de los sectores
  ordenados, de la cámara de víveres (cuenta en el consumo del día de la retaguardia). Si no alcanza,
  se sirve a prorrata y el alivio es proporcional.
- Una partida anterior a 0.0.58 carga con las escuadras y la retaguardia en FIRME (60), sin rancho
  ordenado y sin contar como noticia las bajas ya ocurridas.

## Cuadro de veteranos (0.0.63)
- Dos cuadros (`cadre.json`): VETERANOS DEL FRENTE, 6 plazas, mínimo 15 de experiencia, conservan el
  90 % más 2 de instrucción con tope 40; MAESTROS DE RETAGUARDIA, 5 plazas y 1 por oficio, mínimo 20
  días en el oficio, conservan el 90 % más 10 días de curso con tope 150. Las mejoras suman plazas
  (`personnel.cadre.front`, `personnel.cadre.rear`, hasta 24).
- La propuesta no se guarda: se calcula al leerla entre los presentes, heridos y en tránsito incluidos,
  con designados primero y después experiencia, combates y número. El mando designa o retira con
  `DesignateCadreCommand`; se deniega por debajo del mínimo, con las plazas designadas o con el oficio ya
  cubierto. La designación cae sola si el hombre causa baja.
- Al repliegue el legado (`cmb.cadre`) lleva de cada uno nombre, empleo, experiencia conservada,
  combates, campañas y campaña de entrada, más la relación de caídos y los totales.
- Al abrir la campaña nueva, antes del primer ciclo, cada veterano releva en el sitio, de más a menos
  experiencia, al hombre menos experimentado de las plazas de jefe, después de tirador y después del
  resto, o al de la reserva; toma su número, su plaza y su situación con su propio nombre, el empleo que
  le da la experiencia (o el que traía si cabe en la plaza) y su experiencia. Cada maestro releva al menos
  experimentado de su oficio. No se consumen flujos aleatorios: la plantilla, la filiación y la
  secuencia de números son las mismas que sin cuadro.
- En el primer minuto, un parte prioritario de incorporación; después, cada baja de un incorporado en la
  relación de bajas da parte una vez (muerto en combate, prioritario, a la relación de caídos del cuadro;
  evacuado o baja, rutina). Cuando el cuadro del frente queda cubierto por primera vez, parte de rutina.
- Escenario sin cabeza `Cadre`: con la misma semilla, la campaña 2 abre con los jefes de escuadra en 30,5
  de experiencia media frente a 24,4 sin cuadro y los maestros en 39,7 días frente a 28,5; misma
  plantilla, filiación y secuencia; coste 0,1 B por ciclo.

## Junta de Recompensas (0.0.64)
- Cuatro condecoraciones (`honours.json`), por orden de precedencia: CRUZ AL MÉRITO EN COMBATE (CMC,
  15 combates en línea, cupo 6, moral +3 a su escuadra), CRUZ DE GUERRA (CG, jefe de escuadra en
  posición en el sector al rechazar una horda, cupo 3, +4), MEDALLA DE HERIDO EN COMBATE (MHC, por
  derecho al herido que vuelve al servicio, sin cupo, +1) y CRUZ AL MÉRITO MILITAR CON DISTINTIVO
  BLANCO (CMB, 30 días en su oficio de retaguardia, cupo 3, +2 a la retaguardia).
- A la hora en punto se proponen los hechos; una horda cuenta como rechazada si su sector no ha caído.
  Cada hombre recibe una sola propuesta y una sola condecoración de cada clase por campaña.
- La junta se reúne a las 1900 una vez por jornada y concede por precedencia, mérito (combates, días o
  infectados de la horda), antigüedad y número mientras quede cupo, salvo las propuestas reservadas.
  El mando concede en el acto (con cupo), reserva o levanta la reserva, o desestima con
  `HonourOrderCommand`; lo desestimado no se vuelve a proponer en la campaña. Si el titular ha caído, la
  concesión es a título póstumo.
- Moral: la suma de los condecorados que sirven en cada escuadra, con tope 8, y en la retaguardia, con
  tope 6. Quien muere, es evacuado o causa baja deja de sumar y su suerte queda en la condecoración.
- Libro de hitos del mando: siete hitos de servicio (jornadas, cartuchos, infectados abatidos, hordas
  rechazadas, convoyes completados, expedientes cerrados, sectores recuperados) con tres grados sobre la
  suma de todas las campañas, y dos menciones por campaña (PERÍMETRO ÍNTEGRO, 7 jornadas sin perder
  sector; BAJAS CONTENIDAS, 7 jornadas con 20 muertos o menos). El libro se abre con el primer repliegue:
  en la primera campaña solo se cuenta, y al abrir la segunda se inscriben los grados alcanzados. Cada
  grado ingresa expedientes de doctrina en el archivo y pone en vigor su efecto (`hon:<id>`) escalado
  al grado.
- Legado `cmb.honours`: campaña, libro de honor (24 asientos), totales, grados con su campaña, cifra de
  servicio y condecoraciones en servicio de los hombres del cuadro de veteranos, que se reasignan a sus
  nuevos números. El cupo, las propuestas y las desestimadas son de cada campaña.
- Escenario sin cabeza `Honours`: con la misma semilla, 16 condecoraciones en la campaña 1 (cupos de CG
  y CMB cubiertos y 10 MHC por derecho; desde 0.0.65, con la eficacia del fuego en servicio, la primera
  propuesta de CMC llega el D+7); las escuadras con condecorados tienen 55,0 de moral media frente a 53,6
  en CONTROL, donde se desestima toda propuesta; la campaña 2 abre con 3 grados inscritos;
  coste 7 µs y 29 B por ciclo con toda la campaña.

## Eficacia del fuego, consumo de munición y moral por órdenes (0.0.65)
- `combat.damage` (EFICACIA DEL FUEGO) multiplica el fuego de cada contacto del perímetro
  (`PerimeterSystem`, factor acotado a 0,25–2 y fuego a 1,25 como máximo). Lo mueven INF-02, la NORMA DE
  CONTENCIÓN, la norma de puntería del árbol, el hito de contención y las órdenes FLB y ECM.
- `combat.lethality` sigue siendo la parte de nuestras bajas que muere y solo la rebaja el hospital de
  campaña; ningún efecto que pretenda más fuego propio la sube.
- `combat.ammo.use` multiplica el gasto de cada ráfaga de pesadas, armas cortas, armas principales y
  morteros de sector (`AmmunitionState.AmmoUse`, acotado a 0,25–3).
- `personnel.morale.front` y `personnel.morale.rear` forman el término ÓRDENES DEL MANDO de la moral de
  las escuadras y de la retaguardia (`MoraleState.FrontOrders` y `RearOrders`), tras DOCTRINA Y MEJORAS.
- Escenario sin cabeza `Executive`: durante las 4 h de fuego libre el frente dispara 9.703 cartuchos
  frente a 8.175 en CONTROL con la misma semilla; la secuela de la jornada intensiva deja la moral de la
  retaguardia 4 puntos abajo con su término y no toca el frente.

## Inteligencia y reconocimiento (0.0.67)
- `Recon/`: `ReconState` (equipos, información por sector, misiones, plan, diario y totales; guardado
  `cmb.recon`), `ReconSystem` (Frontline, orden 4, antes de la amenaza) y las órdenes
  `ReconMissionCommand`, `RecallReconCommand` y `ReconPlanCommand`.
- La información aplicada de cada sector rige como fuente `rcn:<sector>`: `combat.warning.<sector>` suma
  horas al preaviso de horda sobre el sector (`ThreatState.HordeWarningOn`, al decidirla a las 1800) y
  `combat.watch.<sector>` multiplica la vigilancia de sus accesos (`PerimeterState`). Sin información
  ambas son neutras.
- La patrulla nocturna de escucha y el observatorio avanzado descubren, tras una hora en posición, la
  horda decidida y aún no anunciada sobre su sector; el anuncio se adelanta a ese minuto.
- Los contactos de las patrullas usan su propio flujo `cmb.recon`; sus bajas son de la sección (heridos
  al puesto de socorro 36 h, muertos como vacantes que la reserva cubre en 48 h) y no tocan las
  guarniciones.
- Escenario sin cabeza `Recon`: con plan de escucha sobre los seis sectores y cuatro equipos, tres de
  las cuatro hordas de trece días se descubren a las 1900 y el preaviso medio sube de 2 h a 4 h 32 min
  frente a CONTROL con la misma semilla; coste 6,5 µs y 57 B por ciclo.
