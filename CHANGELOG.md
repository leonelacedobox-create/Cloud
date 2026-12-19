# Registro de cambios

## 0.0.3: Sistema de datos y catálogos

- **Catálogo JSON como fuente única de verdad** en
  `Assets/_Project/Resources/Retaguardia/Catalog/`: `items`, `calibers`, `vehicles`,
  `sectors`, `upgrades` (esquema versionado). Se descarta la lista de recursos en código.
- **Cadena completa de artículos** (31): materias primas, refinados (latón, pólvora,
  explosivo, combustible, repuestos), subcomponentes (vainas y puntas por clase de
  calibre, fulminantes, ojivas AT, motores cohete, cuerpos de granada, cajas vacías),
  munición suelta y cajas de suministro.
- **Calibres**: 9MM, 5.56, 7.62, 12.7, COHETE AT 84MM y GRANADA DE MORTERO 81MM, con
  cartucho, caja, unidades por caja, daño, perforación y efecto de área.
- **Vehículos**: CAMIONETA 4X4, CAMIÓN 6X6, CAMIÓN BLINDADO, CISTERNA DE COMBUSTIBLE y
  HELICÓPTERO DE CARGA: carga útil, posiciones, velocidad, consumo, depósito, blindaje,
  tripulación, desgaste, restricción de carga, coste y horas de montaje.
- **Sectores**: PUENTE NORTE, DEPÓSITO FERROVIARIO, HOSPITAL CENTRAL, ZONA INDUSTRIAL,
  AERÓDROMO y CONTENCIÓN ESTE: indicativo, terreno, amenaza, fortificación, distancia y
  bonificación estratégica.
- **Mejoras** con niveles, coste geométrico, efectos por nivel y requisitos.
- **Cargador validador** (`CatalogLoader`): rangos, referencias, categorías, masa de caja
  frente a contenido, ciclos de requisitos, claves de estadística; informa todos los
  errores juntos.
- **JSON propio en el núcleo** (`Core.Json`): lector estricto con límites y escritor
  determinista, sin dependencias externas.
- **Registro de modificadores** (`ModifierRegistry`) en el contexto de simulación:
  suma, porcentaje y factor por fuente, con revisión para recálculo incremental.
- **Mejoras operativas** (nuevo ensamblado `Retaguardia.Progression`):
  `PurchaseUpgradeCommand` paga desde Base Central, aplica modificadores y la Intendencia
  recalcula capacidades de almacenamiento en el mismo ciclo. Partes de radio de obra
  completada/denegada con detalle de faltantes.
- Unity carga el catálogo con `ResourcesCatalogSource`; un catálogo inválido detiene el
  arranque con el listado de errores.
- Verificación: 159 pruebas; simulación sin cabeza 16/16 conformes (incluye escenario de
  catálogo y obras).

## 0.0.2: Sistema central de recursos y economía

- **Recursos estratégicos** definidos como datos (`ItemDefinition`): chatarra, químicos,
  latón, pólvora, combustible, repuestos y expedientes de doctrina, con unidad, masa,
  clase de almacenamiento, capacidad y dotación inicial.
- **Existencias por ubicación** (`Stockpile`): capacidad máxima por artículo, ingreso
  limitado por capacidad con contabilidad del excedente perdido, gasto atómico,
  transferencias, totales de vida (entrada, salida, desperdicio).
- **Tasas por segundo**: ventana móvil de 10 s de simulación (entrada, salida, neto).
- **Protección numérica** (`SafeNumber`): sin NaN, sin infinitos, saturación en 1E300.
- **Formato numérico** (`NumberFormatter`): prefijos SI (k, M, G, T, P, E), notación
  científica, entera; tasas con signo, porcentajes y duraciones.
- **Intendencia**: parte diario de existencias al amanecer; orden `GrantItemsCommand`
  para asignaciones con aviso de excedente perdido.
- **Registro de servicios** del núcleo para estados de módulo sin referencias cruzadas.
- Nuevos ensamblados `Retaguardia.Data` y `Retaguardia.Economy` (C# puro).
- Verificación: 128 pruebas; simulación sin cabeza 13/13 conformes.

## 0.0.1: Arquitectura base y motor de simulación

**Estado: completada.** Fase 1, versión 1 de 10.

### Sistemas operativos
- **Estructura del proyecto Unity** en `Assets/_Project/Scripts`: `Core`, `Simulation`,
  `Logistics`, `Combat`, `Data`, `UI`, `Audio`, `SaveSystem`, `Bootstrap`. Los módulos aún
  no implementados tienen su contrato de arquitectura documentado (README).
- **Ensamblados** con límites de dependencia explícitos (`.asmdef`); la simulación no
  referencia el motor.
- **GameManager** (C# puro): ciclo de vida Created/Running/Faulted/Shutdown, instalación de
  módulos, cola de órdenes, huella de estado, contención de fallas con parte FLASH.
- **TickEngine determinista**: paso fijo de 10 ciclos/s; cadencias pausa, x1, x2, x4;
  recorte de cuadros anómalos; presupuesto de ciclos por cuadro; avance directo `Step(n)`.
- **Calendario de campaña**: hora de campaña derivada del ciclo (1 s = 1 min), fases
  amanecer/día/crepúsculo/noche, cómputo de jornadas y noches resistidas.
- **Registro militar de radio**: redes, precedencias OTAN, sello temporal, normalización
  de redacción, consolidación de repeticiones, filtrado, estadísticas y destinos
  (consola de Unity, transcripción en disco, consola sin cabeza).
- **Determinismo**: xoshiro256** con flujos por subsistema, huella FNV-1a del estado.
- **Planificador de subsistemas**: fases ordenadas, orden estable, perfilado por subsistema.
- **Host de Unity**: autoarranque en cualquier escena, cadencia editable en el Inspector,
  telemetría en vivo, configuración por ScriptableObject.

### Verificación
- 95 pruebas NUnit (compartidas con el Test Runner de Unity) en verde.
- Simulación sin cabeza: 12/12 verificaciones conformes (cadencias exactas, pausa,
  recorte, 48 h y 72 h de campaña, determinismo tiempo real vs. avance directo).
- Capa de Unity compilada contra los ensamblados de referencia de UnityEngine.
