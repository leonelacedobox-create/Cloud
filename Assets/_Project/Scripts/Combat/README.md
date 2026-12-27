# Módulo COMBATE

**Estado:** operativo desde 0.0.41 (estructura del perímetro).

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
| `CombatModule` | Registra `PerimeterState` y `PerimeterSystem`. |
| `CombatCounters` | Contadores `cmb.*`: contactos, corta distancia, infectados, desgaste, reparado, construidas, inutilizadas y partes de situación. |
| `Perimeter/PerimeterState` | Seis `FrontSector` con sus `FrontApproach` y `FieldPosition`, obras (`FortificationJob`), postura (`SectorPosture`), mantenimiento automático, debilidad con histéresis, contactos recientes y totales. Calcula por acceso fuego protegido, obstáculo, vigilancia de día y de noche, iluminación y solidez; por sector, solidez, integridad, acceso más débil, secciones de zapadores y flancos. Guardado `cmb.perimeter` y huella. |
| `Perimeter/PerimeterSystem` | MANDO DEL PERÍMETRO (Frontline, orden 10), cada minuto con el enlace (`unl.tab.front`): intemperie, obras de los zapadores (traslado del material, construcción, reparación), mantenimiento cada 30 min, debilidad y flancos, contactos en los accesos (flujo `cmb.perimeter`) y parte de situación a las 0600 y 1800. |
| `Perimeter/PerimeterCommands` | `SetSectorPostureCommand`, `OrderFortificationCommand` (construir con material de Base Central o priorizar una reparación), `CancelFortificationCommand` (devuelve el material si no ha llegado) y `SetAutoRepairCommand`. |

## Reglas de la estructura del perímetro (0.0.41)
- Solidez de un acceso: `0.6 × fuego + 0.4 × obstáculo`, donde fuego = `1 − Π(1 − valor × estado)`
  de sus posiciones de tiro y obstáculo igual con alambradas, barricadas y muros. Solidez del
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
