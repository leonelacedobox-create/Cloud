# Módulo INDUSTRIA

**Estado:** puestos manuales operativos desde 0.0.7. Líneas automáticas en la fase 2 (0.0.11+).

## Responsabilidad
Transformar materiales en munición y suministros según las recetas del catálogo
(`Resources/Retaguardia/Catalog/recipes.json`).

## Puestos manuales (`Manual/`)
- Un puesto por receta con `"station": "Manual"`: recolección de chatarra, armado de cajas
  vacías, prensa manual 9 mm / 5.56 mm, empaquetado 9 mm / 5.56 mm.
- El jugador encola ciclos (`ManualOrderCommand`); la cola admite 10 ciclos por puesto
  (`manual.queue` la amplía). `ManualCancelCommand` anula lo pendiente.
- Al **empezar** un ciclo se retiran las entradas de Base Central; al **completarlo** se
  entregan las salidas × rendimiento (`yieldStat`). La cadencia (`speedStat`) acorta el ciclo.
- Sin material el puesto queda DETENIDO con el detalle de lo que falta y reanuda solo; con
  todas sus salidas sin hueco queda DETENIDO por almacén lleno (no consume).
- Partes de radio por lote (orden, detención, lote completado), no por ciclo.
- Eventos: `ProductionCompleted` (manual = true) y `ResourceWasted`. Contadores:
  `prod.cycles.manual`, `prod.rounds`, `prod.boxes`, `prod.scrap.collected`, `prod.wasted`.
- Estado guardado en `ind.manual` y en la huella de determinismo.

## Reglas
- C# puro (`Retaguardia.Industry`, sin motor). Depende de Core, Data y Economy; consulta
  autorizaciones mediante el contrato `IUnlockQuery` sin depender de Progresión.
