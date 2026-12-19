# Módulo LOGÍSTICA

**Estado:** muelle de expedición y paletización operativos desde 0.0.19. Red de rutas, flota
y convoyes en la fase 3 (0.0.26 – 0.0.40).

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
- Riesgo en ruta, emboscadas y averías solo con `SimulationContext.GetRandomStream("log.*")`.
- Comunica cambios por el EventBus (`ProductionCompleted` para cada palé) y emite partes en la
  red `LogChannel.Logistics`.
- Se instala mediante `LogisticsModule`, registrado en `GameComposition` tras la industria.
