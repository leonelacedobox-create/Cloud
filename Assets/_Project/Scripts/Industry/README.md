# Módulo INDUSTRIA

**Estado:** puestos manuales operativos desde 0.0.7; cadena de transformación y planificador desde 0.0.9. Líneas automáticas en la fase 2 (0.0.11+).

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
  parte al cambiar lo que falta, no la cantidad); sin hueco para su salida principal queda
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

## Reglas
- C# puro (`Retaguardia.Industry`, sin motor). Depende de Core, Data y Economy; consulta
  autorizaciones mediante el contrato `IUnlockQuery` sin depender de Progresión.
