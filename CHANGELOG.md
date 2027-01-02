# Registro de cambios

## 0.0.97: Tema Core

El Puesto de Mando cambia de aspecto. Pasa del panel de radio oliva y ámbar a un tablero azul
marino oscuro, con tarjetas redondeadas de borde fino, acento cian y una orden principal en lima,
como en la referencia de diseño. No cambia nada de lo que muestra ni de la simulación: las huellas
de la suite sin cabeza son las de la 0.0.96.

- **Paleta** (`CommandCenter.uss`, variables de `.cc-root`): fondo, paneles, líneas y texto en
  azules fríos. El ámbar que hacía de acento (títulos, botones elegidos, barras de progreso,
  nombres destacados, búsquedas, ayuda, instrucción inicial, paleta de órdenes) pasa a cian
  (`--c-accent`). El ámbar, el rojo y el verde quedan solo para avisos y estados, con tonos más
  vivos para leerse sobre el azul. Las escalas que eran verde oliva (grados del personal, moral,
  doctrina) pasan a verdes azulados, y los neutros oliva sueltos (consola de radio, capas del
  plano, superposiciones, campos de texto, filas elegidas) a sus equivalentes azules.
- **Forma**: botones con esquinas de 6 px; paneles, tarjetas de línea, fichas de existencias,
  nodos y ventanas (ajustes, ayuda, avisos, paleta, instrucción) redondeados; barras finas con los
  extremos redondeados.
- **Orden principal** (`cc-button--primary`: GUARDAR AHORA y AUTORIZAR OBRA en cada obra del
  panel de mando): rellena de lima con tinta oscura, y más clara al pasar el puntero. Mientras no
  se puede pagar, se apaga como los demás botones, con el borde gris.
- **Pestañas**: sin caja, como una barra de navegación. La elegida va en cian sobre un tinte con
  una franja a la izquierda, y la que señala la instrucción inicial se enmarca en lima.
- **Tipografía**: títulos, pestañas, nombre del puesto, reloj, cifras de las existencias y
  nombres de los puestos y las líneas en Rajdhani (OFL 1.1, de Indian Type Foundry). El resto
  sigue en IBM Plex Mono, que tiene las flechas y los símbolos que usan los textos y conserva las
  columnas.
- **Dibujo**: la cuadrícula de fondo (`GridBackground`) y los colores de las mallas del plano, la
  red de rutas, el flujo de fábrica y las tendencias siguen la paleta nueva. Lo que trajo la 0.0.81
  al plano también: los tintes de nublado y niebla pasan de gris oliva a gris pizarra, y la franja
  del tiempo se redondea como las demás tarjetas. Lo que traen la 0.0.82 a la 0.0.86 (el pulso de
  emergencia, la pestaña ARCHIVO con la exportación de la partida, la disposición compacta por
  pantalla, la FICHA TÉCNICA y el PLAN DE APERTURA de MANDO) ya pinta con las variables de la
  paleta: el plan de apertura usa las clases del frente y la barra de progreso. La ficha técnica
  lleva además las esquinas del tema: 12 px la ventana y 8 px sus dos bloques.
- **Contraste**: la paleta nueva pasa la comprobación de la 0.0.85. Todo texto alcanza 4,5:1 sobre
  el fondo y los paneles (mínimo 4,93) y 3:1 sobre el panel más claro. En alto contraste supera
  7:1 sobre el fondo (mínimo 7,56). Las 58 reglas con color y fondo propios llegan al menos a 5,41,
  y los 314 pares de elemento sobre el fondo de su bloque, a 4,85. Los colores sueltos que la 0.0.85
  aclaró para leerse (nodos aislados y críticos, cifras de la banda de alerta, banda fija) se quedan
  como los dejó.

La hoja no se puede validar fuera del Editor de Unity. Se revisó con una maqueta que traduce la
hoja real a CSS y pinta la barra superior, las pestañas, un panel de líneas, autorizaciones y la
consola de radio. Al abrir el proyecto conviene mirar la consola por si Unity avisa de alguna
propiedad.

## 0.0.96: Simulación y paneles sin asignaciones de rutina

Versión de rendimiento: la simulación da exactamente los mismos resultados. Las huellas de las 623
partidas de la suite sin cabeza, comparadas al cierre de cada una, son idénticas a las de la 0.0.95,
y la salida solo cambia en los tiempos y bytes medidos. Los paneles del puesto de mando muestran lo
mismo que antes, pero ya no recomponen lo que no ha cambiado.

Se midió cada subsistema en toda la suite: cuánta memoria asigna, en qué parte de sus minutos, con
qué tamaños y si en ese ciclo publicó algún parte. Lo que asigna sin publicar nada es el primer
sospechoso. Así se separa el trabajo de rutina que asigna sin necesidad de los hechos reales (partes,
despachos, cambios de estado). Se corrigió el trabajo de rutina. Las cifras en MB de cada punto se
midieron sobre la suite de la 0.0.68, antes de fusionar las versiones 0.0.69 a 0.0.95; la tabla de
memoria por ciclo de más abajo compara ya con la 0.0.95.

- **Mesa de movimientos** (`log.orders`): una orden en espera o con el despacho rechazado ya no
  asigna memoria cada minuto ni en sus reintentos.
  - Los motivos (riesgo de contacto, escolta, sin palés, sin repuestos, gasóleo bajo la reserva,
    sin hueco) se componen en un búfer reutilizado. Solo se crea la cadena si el texto no es el que
    la orden ya tiene. Los porcentajes y litros salen con el mismo formato invariante que antes.
  - Los reintentos reutilizan una sola orden rápida (`QuickConvoyCommand.Reset`, interno), el cupo
    de palés (`Gauge.PalletQuota` con tabla reutilizable) y la carga suelta de repuestos.
    `QuickConvoyCommand` reutiliza sus listas de trabajo: la composición las vacía y el despacho
    copia su contenido.
  - Con el muelle sin palés, `ConvoyPlanner.ComposePallets` sale antes de crear sus listas (168 B
    por intento). Sin carga suelta, solo hay convoy si hay al menos un palé y una posición de carga.
- **Red de radio de tránsito** (`log.radio`):
  - `TransitRadioState.ConvoyTrack` y el nuevo `TeamTrack` buscan el seguimiento sin componer la
    clave ("C12", "R0"). Lo aprovechan también los convoyes en marcha (`log.convoys`) y los equipos
    de salvamento al consultar el aviso de amenaza de su tramo.
  - La cobertura, el barrido de unidades, las alarmas sin noticias y las caídas de repetidores
    recorren sus listas por índice.
  - "EN CARGA EN …" se compone una vez por nudo.
- **Cadena de suministro** (`log.chain`): el motivo del estado logístico ("PN CON 2.3 DÍAS DE
  AUTONOMÍA", "AUTONOMÍA MÍNIMA …; CADENA CUBIERTA") se recalcula cada 10 minutos. Ahora se compone
  en un búfer y solo se crea la cadena si cambia. Para ello hay versiones compuestas de
  `OutpostSystem.Days` (`AddDays`) y de `SupplyChainSystem.WeakText` (`AddWeakText`).
- **Junta de recompensas** (`cmb.honours`): la revisión horaria de méritos componía el puesto y la
  cita de cada hombre por encima del umbral y después la descartaba si ya estaba condecorado,
  propuesto o desestimado. Ahora comprueba antes si la propuesta cabe (`CanPropose`, la misma
  condición que aplica `Propose`). En los escenarios `Honours` y `Morale` la revisión pasa de 6,25 MB
  a 84 KB.
- **Registro de modificadores** (`Core.Modifiers.ModifierRegistry`), del que leen casi todos los
  sistemas:
  - Al cambiar un modificador se vacía la caché, y cada estadística que se pide después se suma de
    nuevo. La suma recorría el diccionario ordenado de fuentes, y cada recorrido asignaba su pila.
    Ahora el registro guarda junto al diccionario una lista de fuentes en el mismo orden ordinal, y
    la suma la recorre por índice. Es el mismo orden, así que los resultados en coma flotante son
    idénticos.
  - Volver a aplicar a una fuente los mismos modificadores ya no copia la lista antes de compararla.
  - `ClearSourcesWithPrefix` ya no crea una lista para las fuentes que borra.
  - `CopySourcesTo`, que el tablero de doctrina de la 0.0.68 usa en cada corte, copia las fuentes de
    esa misma lista: ya no recorre el diccionario, como prometía su descripción.
  - Lo que asignaban sin publicar nada los demás sistemas baja de 49,0 a 34,6 MB en toda la suite.
    Casi desaparece en los puestos avanzados, la jefatura estratégica, las operaciones manuales, la
    flota, la red eléctrica, la investigación, la doctrina y la amenaza.
- **Economía de Base Central** (`eco.ledger`): al cambiar los modificadores recalcula la capacidad de
  cada artículo del catálogo, y para cada uno componía la clave `storage.cap.<familia>` con tres
  cadenas. `StatKeys.StorageCapacity` compone ahora una sola vez la clave de cada familia. En toda la
  suite, `eco.ledger` pasa de 31,8 a 5,3 MB.
- **Taller del parque** (`log.repair`):
  - Cada 5 minutos la política automática componía el plan completo (material incluido) de cada
    unidad bajo el umbral. Lo hacía también con las que después descarta: daño por debajo del
    mínimo y revisión al día, o solo revisión sin material en Base Central.
  - Ahora `RepairOps.Needs` y `RepairOps.Covers` deciden lo mismo sin componer nada, con el mismo
    redondeo del material que el plan.
  - Lo mismo pasa con el aplazamiento de la revisión de un trabajo sin material, que se miraba cada
    minuto.
  - Los motivos de espera ("EN COLA, 2.º PARA FOSO", "SIN MATERIAL: FALTAN …") se componen en un
    búfer y solo crean la cadena si cambian. Lo que falta se compone con
    `BuildDepotCommand.AddMissing`, versión compuesta de `Missing`. Con la firma de la 0.0.90, que
    solo los rehace cuando cambian el puesto o lo que falta, el búfer compone esa recomposición sin
    concatenar el puesto ni crear aparte el texto de lo que falta.
  - En toda la suite, `log.repair` pasa de 14,4 a 1,1 MB.
- **Red de rutas** (`log.routes`): el aislamiento de los puestos se comprueba en cada cambio de la
  red, y las órdenes permanentes recalculan entonces su itinerario. Cada comprobación
  (`RoutePlanner.Connected`) creaba su tabla de visitados y su cola, y cada itinerario
  (`RoutePlanner.Plan`), sus tablas de coste, visitados y tramo de llegada. Ahora los dos recorren
  con búferes de la red, uno por nodo del catálogo: mismo recorrido, sin crearlos. Un itinerario
  sin ruta usa la tabla vacía común. En toda la suite, `log.routes` pasa de 42,9 a 31,8 MB. También
  bajan quienes piden itinerarios: la mesa de movimientos (de 19,6 a 18,1 MB), los convoyes (de 37,6
  a 36,2 MB), las obras de vías (de 1,3 MB a nada) y el salvamento (de 6,1 a 5,3 MB).
- **Líneas automáticas** (`ind.lines.ops`): el texto «FALTA …» de una línea sin material se
  recomponía cada vez que cambiaba lo que faltaba, al llegar unas entradas y agotarse otras, y tras
  cada invalidación de textos (tope, cola). Ahora se compone una vez por receta y por entradas que
  faltan, y queda guardado en la línea, ligado a la receta. En toda la suite, `ind.lines.ops` pasa
  de 32,9 a 30,2 MB; 0,7 MB de la bajada son del suscriptor del escenario `Fuel` (ver abajo).
- **Salvamento en ruta** (`log.salvage`): con un equipo libre, la salida automática compone cada
  10 minutos el itinerario completo de cada resto (dos itinerarios de la red, tramos y objetos)
  solo para puntuarlo, y casi siempre termina sin salida. Ahora `SalvageSites.Estimate` da las
  mismas horas y el mismo riesgo sin componer nada, con las mismas sumas en el mismo orden. Recorre
  los tramos que deja `RoutePlanner.Legs` en un búfer de la red. Solo se compone el itinerario del
  resto elegido, al salir. En toda la suite, `log.salvage` pasa de 6,1 a 3,8 MB.
- **Tiempo restante de combate** (`cmb.endurance`): al mejorar un sector entre sostenido y
  ajustado, el nivel cambia sin parte, pero antes se componía el comienzo del parte (584 B) y se
  tiraba. Ahora se mira antes. En toda la suite, `cmb.endurance` pasa de 25,3 a 23,6 MB, y lo que
  asignaba sin parte, de 1,72 MB a 20 KB.
- **Jefatura logística** (`log.staff`): en cada pasada de sostenimiento componía la clave
  «destino|clase» de cada servicio dos veces por orden permanente y una por puesto. También
  componía el motivo del ajuste («PN CON 2.3 DÍAS») de cada orden propia aunque no hubiera ajuste.
  Ahora la clave se compone una vez por destino y clase, y el motivo solo si hay ajuste. En toda la
  suite, `log.staff` pasa de 2,26 a 0,15 MB.
- **Puente aéreo automático** (`log.air`): mientras un puesto espera, cada evaluación componía el
  motivo del vuelo y el de la espera, iguales a los de la anterior. Ahora se componen en un búfer y
  solo crean la cadena si cambian. En toda la suite, `log.air` pasa de 1,44 a 0,71 MB.
- **Claves de líneas y grupos electrógenos**: `ProductionLine.Key` y `Generator.Key` se componían
  en cada lectura. Tipo y número no cambian, así que ahora se componen una vez. La dirección de
  producción guarda en cada ficha de diagnóstico la clave de enfriamiento de su orden, y solo la
  recompone si cambian el remedio, la línea a la que se aplica o el artículo.
- **Obras de la dirección de producción**: sin material y con el acopio en enfriamiento, cada
  evaluación componía el texto de la obra, con su grupo electrógeno previo («CONSTRUIR GRUPO
  ELECTRÓGENO 60 KW ANTES DE …»), y lo tiraba. Lo mismo pasaba con los encargos del mando. Ahora la
  obra guarda de qué se compone el texto, y el texto se compone al cursarla, acopiarla o aplazarla,
  antes de ninguna orden, porque cada orden rehace el análisis del que sale. Con lo anterior,
  `ind.directorate` pasa de 3,23 a 2,25 MB en toda la suite.
- **Repostaje del parque móvil** (`log.fleet` y `log.depots`): la cola de repostaje se ordenaba con
  `List.Sort(IComparer)`, y .NET envuelve el comparador en un delegado en cada llamada (64 B por
  minuto mientras algún vehículo reposta). Ahora la ordena `FleetState.SortForRefuel` por inserción
  con el mismo criterio. El número de unidad es único, así que el orden es total y sale el mismo.
  El aviso de falta de munición de las escoltas compone su texto solo al darse. Lo que `log.fleet`
  asignaba sin parte baja de 0,10 MB a 20 KB en toda la suite.
- **Parte del taller** (`log.repair`): cada 12 horas creaba la lista de unidades fuera de servicio
  (104 B) antes de saber si había parte, y casi nunca lo había. Ahora se crea con la primera unidad
  parada. Lo que `log.repair` asignaba sin parte baja de 0,37 a 0,16 MB en toda la suite.
- **Compositor común** `Core.Text.TextComposer`: compone en un búfer reutilizado, escribe los números
  como `ToString` (`int` como en la concatenación y `double` con formato e `InvariantCulture`) y
  devuelve la cadena que ya se tenía si el texto no cambia. Lo usan la mesa de movimientos, la
  cadena de suministro y el taller. Cada sistema conserva su aritmética: `Math.Round` y
  `ToString("0")` no redondean igual los medios.

**Paneles del puesto de mando.** La interfaz refresca la pestaña abierta diez veces por segundo, y
cada refresco recomponía todos sus textos aunque nada hubiera cambiado. Medido en la partida de la
fase 3 sin ciclos entre refrescos: 249 KB el frente, 136 KB el plano logístico, 134 KB las líneas,
108 KB el personal y 104 KB el panel de mando. Ahora cada panel lleva una puerta de refresco
(`Presentation.RefreshGate`, interna): una firma de todo lo que lee. Si coincide con la del refresco
anterior, el panel conserva lo que ya mostraba.
- La firma común cubre lo que cambia en el minuto (los sistemas de minuto corren cada 10 ciclos) y
  lo que cambia por una orden (las órdenes solo se ejecutan dentro de un ciclo y cada una cuenta).
  Lleva también el minuto de campaña, el estado de la partida y los modificadores. Medido en los
  escenarios de las fases 3, 4 y 5, en el frente y en las colas: entre minutos, sin orden, solo
  cambian las existencias de Base Central y los estados de industria (líneas, plantas, combustible y
  servicio). El panel que los lee los añade con su revisión.
- Cada panel firma también las revisiones de los estados que lee, por si alguien los cambia fuera
  de un ciclo (las pruebas y los escenarios lo hacen), y las elecciones del jugador.
- Con líneas o grupos electrógenos en marcha, las existencias de Base Central cambian en casi cada
  ciclo (los grupos queman gasóleo), y con ellas el contador del gasóleo quemado. A cadencia ×1 la
  interfaz refresca más o menos tan a menudo como corre la simulación. Por eso la firma no cuenta
  Base ni los contadores enteros, sino lo que cada panel leyó de ellos al componer (abajo, **Base
  Central por artículo**).
- Para comprobar las firmas, un arnés temporal refrescó cada panel en cada ciclo de los escenarios.
  Cada 7 ciclos tomó lo que dejó la puerta, olvidó la firma, recompuso en el mismo ciclo y comparó
  todas las propiedades públicas y la forma que leen las vistas.
- **Frente** (`PerimeterModel` y sus 13 subpaneles): un refresco sin cambios pasa de 249 KB a 0 B.
  Recompone en el minuto, con cada orden y cuando cambian las existencias de Base (el material de
  obras, formación, recuperación y evacuación) o el depósito de un sector. Las elecciones de
  recuperación (plan y fuerza) y de apoyo de fuegos (misión y sección) llevan un contador propio,
  y entran la selección y el orden del monitor. El monitor y la jefatura de operaciones guardan
  la forma que leen sus vistas hasta el siguiente refresco (el monitor, también hasta la siguiente
  ordenación). El arnés hizo 1.192.354 comparaciones en los 17 escenarios del frente y de las fases 3 a 5, sin
  ninguna diferencia.

  Dentro del frente, la jefatura de operaciones, la inteligencia y el reconocimiento llevan además su
  propia puerta (`RefreshGate.BeginPart`, que no firma el minuto ni los modificadores): cuando el
  frente recompone y ellos no muestran nada nuevo, conservan lo compuesto. Firman lo que muestran
  por su valor, y el minuto solo mientras lo muestran:
  - la jefatura: su revisión, la valoración, el índice y el de hace 24 h, la tensión y los factores
    de cada sector, la postura, los vetos en vigor, las delegaciones, las propuestas, los partes, el
    diario, los totales y el tiempo en cada valoración en porcentaje entero, como se escribe. El
    minuto, solo con una propuesta abierta, por su edad.
  - la inteligencia, que no lleva revisión: la fase, el día, los factores, el pico y la horda con sus
    cifras, la próxima horda, los preavisos, el plan, los sectores elevados, los totales, los
    abatidos por clase y los partes ya escritos. El minuto, solo mientras un pico o una horda
    anunciados cuentan hacia atrás.
  - el reconocimiento: su revisión, el sector elegido, la hora (las ventanas de las misiones), el
    valor en vigor de cada información, que se pone cada hora, las esperas, las autorizaciones, las
    caídas y lo que leyó de Base. El minuto, solo con información que aún vale o una misión en curso.

  Las demás partes muestran en el minuto algo que cambia sin revisión (las horas sostenido y su
  barra, la fatiga, el aguante, la guarnición, los depósitos) o leen demasiados estados para
  firmarlos aparte, y siguen con la firma del frente. Con un ciclo de por medio, el frente pasa de
  23,6 KB por refresco a 21,7 KB en la fase 3, de 23,0 KB a 18,3 KB en la fase 4 y de 21,2 KB a
  19,9 KB en la campaña 2. El arnés comparó el frente cada siete ciclos con el mismo panel
  recompuesto a la fuerza y con uno recién creado, en 17 escenarios (las fases 3, 4 y 5, y los del
  perímetro, la guarnición, la amenaza, la munición, el estado de los sectores, la recuperación, el
  aguante, los fuegos, la fatiga, el estado estratégico, el monitor, las alertas, la evacuación y el
  reconocimiento). Frente al recompuesto hizo 1.148.212 comparaciones sin ninguna diferencia. Frente
  al recién creado, 1.236.496, con solo 6.953 diferencias, todas en el escenario del estado
  estratégico y en la propuesta de fuerzas de la recuperación: el panel la calcula una vez al elegir
  el sector, y uno nuevo la vuelve a calcular con las fuerzas de ese momento.

  Cuando el frente recompone, sus partes componen sus textos en un búfer reutilizado y conservan
  la cadena que dice lo mismo (`TextComposer`, que suma enteros largos con y sin formato y
  sustituye un tramo ya escrito). Las cifras y frases de cada estado (perímetro, guarnición,
  munición, fatiga, aguante, integridad, estado estratégico, moral, recuperación, amenaza,
  jefatura de operaciones, reabastecimiento urgente y evacuación) tienen su versión `Add…` junto a
  la de siempre, y la hora de campaña la suya (`CampaignTime.AddTo`). Las convierten la
  guarnición, el monitor, la jefatura, la amenaza, el aguante, el perímetro, la fatiga, el estado
  estratégico, el estado de los sectores, la munición, los fuegos y la evacuación. El perímetro
  cuenta sus recomposiciones (`PerimeterModel.Compositions`), que es lo que ahora comprueban las
  pruebas que antes comparaban cadenas. En la fase 3, con un ciclo de por medio, cada
  recomposición del frente pasa de 216 KB a 11,4 KB, de modo que el refresco queda en 1,1 KB de
  media. Ya no asignan nada el detalle del sector, la amenaza, el estado, los fuegos, el estado
  estratégico, la evacuación, el reconocimiento ni la forma; lo que queda son sobre todo las
  listas de contactos y del combate.
- **Personal y moral al recomponer** (`PersonnelModel` y `MoraleModel`): reutilizan sus filas
  (órdenes de racionamiento, oficios, peticiones, filiación, sectores y escuadras) y componen sus
  textos, también el diario, el historial de partes, los cambios de moral y las formas, con la
  misma cadena en lo que dice lo mismo. El rango de efectos de cada oficio y el de su pericia solo
  dependen de la definición del oficio, así que se componen cuando la fila pasa a otra definición
  (otro oficio u otra partida). Sin veteranía en el catálogo, una fila reutilizada queda como una
  nueva. Las raciones, los días, las horas y las plantillas del personal, y los puntos con signo y
  los factores de la moral, tienen su versión `Add…` (`RearPersonnelState` y `MoraleState`). En la
  fase 3, con un ciclo de por medio, el personal con su moral pasa de 10,5 KB a 0,2 KB de media por
  refresco (recompone en 6 de cada 60), y el total del Puesto de Mando, de 92,4 a 82,1 KB; en la
  fase 4 y la campaña 2, de 9,9 y 8,7 KB a 0,2 KB.
- **Salvamento al recomponer** (`SalvageModel`): cada fila componía el itinerario completo de sus
  restos (dos itinerarios de la red, tramos y objetos) solo para escribir km, horas, acceso y riesgo.
  Ahora los toma de `SalvageSites.Estimate`, la estimación de la salida automática, que también da
  los km y el acceso con las mismas sumas en el mismo orden. Sus textos se componen en un búfer y
  conservan la cadena que dice lo mismo; el indicativo de cada equipo se compone una vez, y la pista
  de la política solo al cambiar de política. Las toneladas, los km, las horas y el riesgo de la red,
  la etiqueta de una ruta, el lugar y el título de los restos, su contenido y las cantidades de cada
  artículo tienen su versión `Add…`. En la fase 3, con un ciclo de por medio, el salvamento pasa de
  3,7 KB a 0,2 KB de media por refresco, el plano (que lo refresca dentro) de 15,3 a 11,7 KB, y el
  total del Puesto de Mando, de 82,1 a 74,9 KB. En la fase 4 y la campaña 2 el salvamento no está a
  la vista.
- **Convoyes al recomponer** (`ConvoyModel`): componía cada texto concatenando, creaba en cada
  refresco la lista de escoltas listas (ordenada con `List.Sort`) y, para el riesgo restante de cada
  convoy fuera de Base, un itinerario completo de la red. Ahora compone sus textos en un búfer y
  conserva la cadena que dice lo mismo. Las escoltas listas se escriben en una lista reutilizada con
  la misma ordenación (`ConvoyHazards.ReadyEscorts` con lista), y el riesgo de vuelta sale de los
  tramos que busca la red sin construir el itinerario (`ConvoyHazards.PlannedRisk`), con el mismo
  producto en el mismo orden. Las filas de vehículos del manifiesto se reutilizan. Los litros, las
  cuentas y las horas del parque, la política de escolta, las unidades, la carga y las incidencias
  de un convoy, el itinerario de un plan y el motivo por el que no cabe un manifiesto tienen su
  versión `Add…`. En la fase 3, con un ciclo de por medio, los convoyes pasan de 2,6 KB a 0,1 KB de
  media por refresco, el plano (que los refresca dentro) de 11,7 a 9,2 KB, y el total del Puesto de
  Mando, de 74,9 a 69,9 KB. En la fase 4 y la campaña 2 bajan de 1,1 KB a menos de 0,1 KB, y el
  plano, de 5,6 y 5,9 KB a 4,5 y 4,8 KB.
- **Panel MANDO al recomponer** (`CommandPanelModel`): componía la situación, el nivel, el coste,
  los efectos y las condiciones de cada autorización concatenando, y evaluaba cada obra con
  `UpgradeState.Evaluate`, que crea el coste escalado, la lista de lo que falta y el detalle. Ahora
  compone sus textos y conserva la cadena que dice lo mismo. El estado y el nivel de cada obra salen
  de `UpgradeState.Check`, que comprueba lo mismo y en el mismo orden sin crear nada; de las
  existencias mira si alcanza cada entrada del coste, como `Evaluate`, pero no lee cuánto falta, así
  que el panel ya no recompone por cada unidad que se gasta del material que le falta a una obra. El
  coste se escribe sin crear el lote escalado (`AddDescribeScaled`), y el detalle de una obra previa
  que falta, con `UpgradeState.AddRequirementText`. Los efectos de cada obra y las condiciones de
  cada autorización se escriben una vez por fila y en cada refresco se compone el avance. Con los
  textos conservados, la cadena ya no dice si el panel ha recompuesto: lo cuenta `Compositions`, como
  en el frente. En la fase 3, con un ciclo de por medio, el panel pasa de 8,8 KB a menos de 0,1 KB
  de media por refresco, y el total del Puesto de Mando, de 69,9 a 61,2 KB; en la fase 4, de 5,8 KB
  a menos de 0,1 (total de 47,2 a 41,4 KB), y en la campaña 2, de 6,4 KB a menos de 0,1 (total de
  52,7 a 46,3 KB).
- **Plano logístico y mapa de rutas al recomponer** (`LogisticsMapModel` y `RouteMapModel`):
  componían cada texto concatenando: el reloj, la carga de la red, la ayuda de cada ruta, nodo,
  convoy, estación de radio, vuelo, restos y equipo, el parte del tiempo y su historial, las
  incidencias, la situación y la ficha. El mapa de rutas construía además, para cada sector, un
  itinerario completo de la red (`RoutePlan`, con su texto) solo para leer sus tramos, km, horas y
  riesgo. Ahora componen sus textos en un búfer y conservan la cadena que dice lo mismo. Las
  líneas de la ficha y el historial del tiempo reutilizan sus filas, y el título de una incidencia
  se compone una vez para su marca y su fila. El itinerario de cada sector sale de
  `RoutePlanner.PlanInto`, que escribe los nodos y los tramos en listas reutilizadas y suma km,
  horas y riesgo en el mismo orden que `Plan`. La hora, el sello y la duración del tiempo, el
  porcentaje, la etiqueta y los efectos de un estado del tiempo, la hora y los km de la radio de
  tránsito y la situación de una ruta tienen su versión `Add…`. Con los textos conservados, la
  cadena ya no dice si el plano o el mapa de rutas han recompuesto: lo cuenta `Compositions`. Medido
  sobre la 0.0.86 fusionada, en la fase 3 con un ciclo de por medio, el plano pasa de 6,5 KB a
  1,0 KB de media por refresco, el mapa de rutas de 2,4 a 0,1 KB, y el total del Puesto de Mando,
  de 57,2 a 49,4 KB. En la fase 4 el plano pasa de 4,5 a 0,2 KB y el mapa de rutas de 2,2 KB a 0 B
  (total de 41,4 a 34,9 KB); en la campaña 2, de 4,8 a 0,2 KB y de 2,2 KB a 0 B (total de 46,3 a
  39,6 KB). Un volcado de todos los textos del plano, con cada selección posible, en cada refresco
  de 16 escenarios de logística, da byte a byte lo mismo que la 0.0.86. El plano firma además la
  revisión del tiempo: sin ella, un historial del tiempo cambiado fuera de un ciclo no lo
  recomponía. Lo encontró la prueba nueva; en la partida el tiempo solo cambia en el minuto, que ya
  firma.
- **Órdenes permanentes al recomponer** (`RouteOrderModel`): componía cada texto concatenando, y
  cada puesto creaba dos `StringBuilder` para sus líneas y su demanda desatendida, y otro para las
  órdenes que lo sirven. Ahora compone sus textos en un búfer y conserva la cadena que dice lo
  mismo. El disparo, las condiciones, el motivo de espera, el sujeto y las horas de una orden
  (`RouteOrders`), y el consumo diario y la cantidad de una línea de un puesto
  (`OutpostSystem`), tienen su versión `Add…`. Como la cadena ya no dice si ha recompuesto, lo
  cuenta `Compositions`. Medido sobre la 0.0.88 fusionada, con un ciclo de por medio, el panel pasa
  de 5,9 a 0,3 KB por refresco en la fase 3, y de 3,3 y 3,2 KB a 0 B en la fase 4 y la campaña 2; el
  Puesto de Mando entero, de 63,4 a 57,8 KB, de 35,0 a 31,6 KB y de 39,5 a 36,3 KB.
- **Honores y repliegue al recomponer** (`HonoursModel` y `PrestigeModel`): componían cada texto
  concatenando, creaban sus filas en cada refresco, el repliegue rellenaba una lista con los rótulos
  de lo que ingresan otros servicios y otra con la bonificación de cada expediente, y la relación de
  propuestas creaba un delegado de orden cada vez (`HonoursState.InOrder`, también en la junta).
  Ahora componen sus textos en un búfer, conservan la cadena que dice lo mismo y reutilizan sus
  filas. Las cifras, los números romanos y las fechas de los honores (`HonoursState`), el motivo por
  el que no se puede solicitar o confirmar el repliegue, la bonificación en vigor, los rótulos de
  los ingresos y la hora de campaña (`PrestigeState`) y la descripción de cada efecto
  (`PrestigeCommands`) tienen su versión `Add…`. El recuento de los que pasarían con el cuadro de
  veteranos (`CadreState.SelectedCount`), que el repliegue lee al recomponer, componía la propuesta
  entera con un candidato, el texto de su puesto y un delegado de orden por hombre; ahora los cuenta
  sin ella: cuántos toma la propuesta no depende del orden de mérito, solo de las plazas y, en la
  retaguardia, de las plazas de cada oficio. Como la cadena ya no dice si ha recompuesto, lo cuentan
  `Compositions`. Medido sobre la 0.0.88 fusionada, con un ciclo de por medio, los honores pasan de
  4,3, 3,7 y 2,8 KB por refresco a 0 B en la fase 3, la fase 4 y la campaña 2, y el repliegue, de
  4,3, 3,2 y 3,2 KB a 0 B; el Puesto de Mando entero, de 57,8 a 49,2 KB, de 31,6 a 24,8 KB y de 36,3
  a 30,3 KB.
- **Cuadro de veteranos al recomponer** (`CadreModel`): para cada sección componía la propuesta
  entera, con un candidato y el texto de su destino por hombre y un delegado de orden, concatenaba
  cada texto y creaba sus filas. Además, el nombre de cada hombre de retaguardia
  (`RearStaffMember.Name`) se concatenaba cada vez que se leía. Ahora la propuesta tiene una versión
  con reserva (`CadreState.Proposal` con `pool`): empareja cada candidato con su hombre por
  filiación, conserva la cadena de su destino si dice lo mismo y solo crea candidatos cuando no
  queda ninguno libre. El panel lleva una reserva por sección, compone sus textos en un búfer,
  conserva la cadena que dice lo mismo y reutiliza sus filas. El motivo por el que no se puede
  designar (`CadreState.CanDesignate`), el destino de un soldado, las cifras y las campañas de
  servicio tienen su versión compuesta. El nombre del personal de retaguardia se compone una vez, al
  darlo de alta, porque nombre y apellido no cambian. Como la cadena ya no dice si ha recompuesto, lo
  cuenta `Compositions`. Medido sobre la 0.0.89 fusionada, con un ciclo de por medio, el cuadro pasa
  de 3,6, 3,1 y 3,7 KB por refresco a 0,0 KB en la fase 3, la fase 4 y la campaña 2, y el personal,
  que también lee los nombres, de 0,2 KB a 0,0, 0,1 y 0,0 KB; el Puesto de Mando entero, de 49,2 a
  45,5 KB, de 24,8 a 21,5 KB y de 30,3 a 26,4 KB. En una partida de prueba, de 600 refrescos
  seguidos del cuadro, uno por minuto, solo asignan los 10 en que cambia lo que dice, cada hora.
- **Investigación al recomponer** (`ResearchModel`): concatenaba cada texto, con el título de cada
  expediente concatenado de nuevo cada vez que se leía, los efectos en un `StringBuilder`, el coste
  con `Describe` y el motivo por el que no se abre con su cadena, y creaba las filas de la cola en
  cada refresco. Ahora compone sus textos en un búfer, conserva la cadena que dice lo mismo, reutiliza
  las filas de la cola y cuenta lo que recompone en `Compositions`. `ResearchState` tiene versiones
  compuestas de `Number`, `Hours`, los requisitos sin cerrar y el motivo por el que no se abre un
  expediente (`CanOpen` con un `TextComposer`), y el título del expediente (`ResearchFile.Title`) se
  compone una vez, al crearlo, porque la signatura y el nombre no cambian. Dos arreglos más que solo
  se ven en la memoria: los nombres de las estadísticas de línea (`StatLabels`, como «RECHAZO EN
  BANCO DE CALIBRE PESADO») salen de una tabla compuesta una vez, sin crear subcadenas ni concatenar
  en cada llamada; y la creación de las filas de las ramas va aparte, porque la comparación de su
  orden captura el estado y su cierre se creaba al entrar en el método en cada recomposición, aunque
  solo se ordena al crearlas. Medido sobre la 0.0.89 fusionada, con un ciclo de por medio, la
  investigación pasa de 5,9, 2,9 y 3,7 KB por refresco a 0,0 KB en la fase 3, la fase 4 y la
  campaña 2, sin ningún refresco que asigne, y el Puesto de Mando entero, de 45,5 a 39,6 KB, de 21,5
  a 18,6 KB y de 26,4 a 22,7 KB.
- **Obras de vías al recomponer** (`RoadWorksModel`): concatenaba cada texto, la situación en dos
  `StringBuilder`, y en cada refresco recalculaba los puntos únicos de fallo de la red (con sus listas)
  y concatenaba la clave que decide si recalcular el impacto de las obras; el efecto de cada obra
  (`RoadWorkDefinition.EffectText`) y su pista se volvían a concatenar en cada lectura. Ahora compone
  sus textos en un búfer, conserva la cadena que dice lo mismo (también la del impacto al
  recalcularlo) y cuenta lo que recompone en `Compositions`. Los puntos únicos de fallo solo dependen
  de qué tramos son transitables, porque los tramos, los puestos y Base Central de una red no
  cambian: se recalculan cuando cambia alguno (`WeakComputations` los cuenta). El impacto se decide
  con las revisiones, la velocidad y la fase, sin componer la clave. La situación de una obra, el
  motivo por el que no se ordena y su efecto tienen versiones compuestas (`AddStateOf`, `AddBlockOf`
  y `AddEffect`), que usa también el plano al mostrar las obras de una ruta. Medido igual, las obras
  pasan de 5,7, 3,0 y 3,1 KB por refresco a 0,0 KB (5 de 60 refrescos asignan algo en la fase 3,
  ninguno en la fase 4 ni en la campaña 2), y el Puesto de Mando entero, de 39,6 a 33,9 KB, de 18,6
  a 15,5 KB y de 22,7 a 19,7 KB.
- **Líneas automáticas al recomponer** (`LinesModel`): es el único panel del Puesto de Mando que
  recompone en cada ciclo, porque sus líneas avanzan en cada uno, y concatenaba todos los textos de
  cada ficha (máquinas, consumo y producción, cadencia, tope, ampliación, calor, banco de pruebas,
  seguridad, red, desgaste, mantenimiento, situación, cola y diagnóstico), el resumen y la situación
  de cada línea por construir. Ahora los compone en un búfer, conserva la cadena que dice lo mismo y
  cuenta lo que recompone en `Compositions`. La situación, el calor, el banco de pruebas, la
  seguridad, la red y el desgaste de una línea tienen versiones compuestas (`AddStatusText`,
  `AddHeatText`, `AddQualityText`, `AddSafetyText`, `AddPowerText` y `AddWearText`), igual que los
  topes (`LineTargets.AddFormat`). La causa raíz y la recomendación del diagnóstico se componen
  también (`DiagnosisText.AddRoot` y `AddRemedy`), y las usan el diagnóstico de cada ficha y el
  panel de diagnóstico, en su titular, en el resumen del tablero y en sus filas. Medido igual, las
  líneas pasan de 4,7 KB por refresco, con los 60 refrescos asignando, a 0,7 KB (56 de 60 asignan
  algo, lo que de verdad cambia: lo entregado, los ciclos, los porcentajes), el tablero de mando, de
  2,2 a 2,0 KB, y el Puesto de Mando entero, de 33,9 a 29,8 KB en la fase 3. En la fase 4 y en la
  campaña 2 no hay líneas construidas.
- **Depósitos avanzados al recomponer** (`DepotModel`): concatenaba cada texto de cada depósito
  (situación, ficha, puestos servidos, ruta, coste, obra, existencias, guarnición, registro y
  alertas), los motivos de sus órdenes y de cada puesto que sirve, la situación, el abastecimiento y
  el resumen. Para los puestos servidos creaba su lista, y para la guarnición, una lista de clases.
  Ahora los compone en un búfer, conserva la cadena que dice lo mismo y cuenta lo que recompone en
  `Compositions`. La capacidad, las existencias y los puestos servidos de un depósito y la
  composición de su guarnición tienen versiones compuestas (`DepotSystem.AddCapacityText` y
  `AddStockSummary`, `DepotState.AddServedText` y `Garrisons.AddComposition`). Medido igual, los
  depósitos pasan de 4,5 KB por refresco a 0,3 KB en la fase 3 (14 de 60 refrescos asignan algo) y
  de 1,8 KB a 0,0 KB en la campaña 2 (ninguno asigna). En la fase 4 no recomponen. Lo que queda en
  la fase 3 son los itinerarios, que se recalculan cuando cambia la red, y la composición de prueba
  del convoy de palés que dice si sale uno (`ConvoyPlanner.ComposePallets`, que comparte con las
  órdenes). El Puesto de Mando entero pasa de 29,8 a 25,5 KB en la fase 3 y de 19,7 a 17,9 KB en la
  campaña 2.
- **Parque móvil al recomponer** (`FleetModel`): concatenaba la situación, el repostaje, la capacidad
  lista, los adscritos y el resumen del parque. De cada vehículo concatenaba su situación, su
  depósito, su registro, su dotación, su parque y lo que recupera el desguace; de cada tipo, su
  ficha, su coste, su cuenta y su bloqueo; y de cada alta, lo que devuelve y su nave. Para el
  desguace y la devolución creaba además el lote escalado. Ahora los compone en un búfer, conserva
  la cadena que dice lo mismo y cuenta lo que recompone en `Compositions`. La situación de un
  vehículo y la ficha de un tipo tienen versiones compuestas (`FleetModel.AddStatusOf` y
  `AddSpecOf`), y el desguace y la devolución se escriben con `ItemBundle.AddDescribeScaled`, sin
  crear el lote. Medido igual, el parque pasa de 3,0 KB por refresco a 0,0 KB en la fase 3 (9 de 60
  refrescos asignan algo, lo que de verdad cambia) y de 1,7 KB a 0,0 KB en la fase 4 y en la campaña
  2 (ninguno asigna). El Puesto de Mando entero pasa de 25,5 a 22,6 KB en la fase 3, de 15,5 a 13,9
  KB en la fase 4 y de 17,9 a 16,2 KB en la campaña 2.
- **Taller del parque al recomponer** (`RepairModel`): concatenaba la política, las revisiones, los
  fosos, la situación y el resumen del taller; de cada trabajo, su título, su trabajo, su estado y su
  material; y de cada vehículo, su título, su situación, su desgaste y su estimación. Para la
  estimación volvía a calcular el plan de cada vehículo (`RepairOps.Plan`, con sus listas y su lote)
  en cada recomposición. Ahora compone los textos en un búfer, conserva la cadena que dice lo mismo y
  cuenta lo que recompone en `Compositions`. El trabajo, la revisión y el material tienen versiones
  compuestas (`RepairOps.AddWorkText`, `AddServiceText` y `AddCostText`), como el desgaste
  (`RepairModel.AddWearText`) y la situación, que comparte con el parque (`FleetModel.AddStatusOf`).
  El plan se guarda por vehículo mientras no cambian su tipo, su chasis ni su revisión vencida, y
  solo se calcula para los vehículos en el parque sin destacar, los únicos para los que cuenta.
  Medido igual, el taller pasa de 1,6 KB por refresco a 0,1 KB en la fase 3 (6 de 60 refrescos
  asignan algo, lo que de verdad cambia) y de 1,2 KB a 0,0 KB en la fase 4 y en la campaña 2
  (ninguno asigna). El Puesto de Mando entero pasa de 22,6 a 21,0 KB en la fase 3, de 13,9 a 12,6
  KB en la fase 4 y de 16,2 a 15,0 KB en la campaña 2.

  Su prueba encontró un hueco en la firma de la logística: los kilómetros de un vehículo, que deciden
  si su revisión está vencida, cambian sin revisión (`FleetState.Drive`), y sin desgaste no cambiaba
  nada firmado. El taller seguía entonces sin recomponer y decía «REVISIÓN ANTICIPADA» de un vehículo
  con la revisión ya vencida. La firma lleva ahora también los kilómetros de cada vehículo.
- **Árbol de doctrina al recomponer** (`DoctrineTreeModel`): concatenaba el archivo, el resumen, la
  bonificación, la campaña, el acopio entregado y los totales; de cada rama, su texto; y de cada
  norma, su rango, lo que rige el rango en vigor y el siguiente (efectos, acopio y autorizaciones,
  cada uno en su cadena), sus requisitos con un `StringBuilder`, el motivo por el que no se adopta,
  el botón y su situación. Vaciaba y volvía a llenar las normas en vigor y el diario, y concatenaba
  la forma que leen las vistas. Ahora compone todo en un búfer, conserva la cadena que dice lo mismo
  y cuenta lo que recompone en `Compositions`. El título de una norma, lo que rige cada rango, los
  requisitos que faltan, el motivo para no adoptar y las cifras del archivo tienen versiones
  compuestas (`DoctrineTreeNode.AddTitle`, `DoctrineTreeState.AddMeasures`, `AddEffectText`,
  `AddStockText`, `AddUnlockText`, `AddMissingRequirements`, `CanAdopt` con un búfer y
  `AddNumber`). Medido igual, el árbol pasa de 2,8 KB por refresco a 0,0 KB en las fases 3 y 4 y de
  3,3 KB a 0,0 KB en la campaña 2 (ninguno de los 60 refrescos asigna). El Puesto de Mando entero
  pasa de 21,0 a 18,3 KB en la fase 3, de 12,6 a 9,8 KB en la fase 4 y de 15,0 a 11,7 KB en la
  campaña 2.
- **Cuadro de mando doctrinal al recomponer** (`DoctrineBoardModel`): concatenaba la cabecera, el
  índice y su variación, el reparto de la ganancia, el aviso, la serie con un `StringBuilder`, el
  título y el motivo de la recomendación, el parte, los cierres y los totales; de cada área, su
  índice y su serie (otro `StringBuilder`); de cada indicador, su ganancia, sus tres partes, su nota
  y sus orígenes de mayor peso (otro más); y de cada origen, su nombre y sus fuentes. Vaciaba y
  volvía a llenar los cambios, y concatenaba la forma que leen las vistas. El título de un
  expediente recomendado se concatenaba además en cada lectura (`DoctrineDocument.Title`). Ahora
  compone todo en un búfer, conserva la cadena que dice lo mismo y cuenta lo que recompone en
  `Compositions`. Los puntos, los porcentajes, las ganancias, el título y el motivo de la
  recomendación, y las cifras y horas de la doctrina tienen versiones compuestas
  (`DoctrineBoardState.AddPoints`, `AddPercent`, `AddGain`, `AddRecommendationTitle`,
  `AddRecommendationReason`, `DoctrineState.AddNumber` y `AddHours`). Medido igual, el cuadro pasa
  de 2,1 KB por refresco a 0,0 KB en la fase 3, de 2,5 KB a 0,0 KB en la fase 4 y de 2,7 KB a 0,0 KB
  en la campaña 2 (ninguno de los 60 refrescos asigna). El Puesto de Mando entero pasa de 18,3 a
  16,2 KB en la fase 3, de 9,8 a 7,4 KB en la fase 4 y de 11,7 a 9,1 KB en la campaña 2.
- **Doctrina al recomponer** (`DoctrineModel`): concatenaba la oficina, el ritmo, el resumen, la
  mesa de redacción, la campaña, el parte y los totales; de cada rama, su texto; y de cada
  expediente, su título, sus efectos con un `StringBuilder`, su coste, sus pruebas, el motivo por el
  que no se redacta (también con los requisitos que faltan, unidos con `string.Join`) y su
  situación. Vaciaba y volvía a llenar las normas en vigor y el diario, y concatenaba la forma que
  leen las vistas. Además, cada recomposición creaba el cierre de la comparación que ordena las filas
  aunque ya estuvieran hechas (como el de investigación en la 0.0.96). Ahora compone todo en un
  búfer, conserva la cadena que dice lo mismo, crea las ramas aparte y cuenta lo que recompone en
  `Compositions`. El título de un expediente, los requisitos que faltan y el motivo para no
  redactar tienen versiones compuestas (`DoctrineDocument.AddTitle`,
  `DoctrineState.AddMissingRequirements` y `CanDraft` con un búfer). Medido igual, la doctrina pasa
  de 1,8 KB por refresco a 0,0 KB en las fases 3 y 4 y en la campaña 2 (ninguno de los 60 refrescos
  asigna). El Puesto de Mando entero pasa de 16,2 a 14,4 KB en la fase 3, de 7,4 a 5,5 KB en la
  fase 4 y de 9,1 a 7,2 KB en la campaña 2.
- **Red de tránsito al recomponer** (`TransitRadioModel`): concatenaba el estado (con un
  `StringBuilder`), la red, la cobertura, la cadencia, el aviso y el resumen; de cada unidad en ruta,
  su enlace, su último parte, su posición conocida y su ETA; de cada línea de tráfico, su texto
  (otro `StringBuilder`), aunque solo hubiera bajado de fila; y de cada repetidor, su estado, su
  coste, su ganancia y lo que le falta. Además componía en cada recomposición una clave de la red
  para saber si recalcular la cobertura de los repetidores, y recalculaba con listas nuevas los
  huecos de cobertura (ordenados con un cierre) y las rutas que cubre cada repetidor, que solo
  dependen de esa misma red. Ahora compone todo en un búfer y conserva la cadena que dice lo mismo;
  una línea de tráfico que baja de fila conserva la suya; la red se compara sin cadena (el alcance y
  qué emplazamientos y rutas están en servicio); los huecos y el alcance de cada repetidor se
  recalculan solo cuando cambia, y conservan su cadena si dicen lo mismo; y la forma se compone y
  solo crea su cadena si cambia. El porcentaje y la línea de tráfico tienen versiones compuestas
  (`TransitRadio.AddPercent` y `TransitRadioModel.AddTrafficLine`). Medido igual, la red de tránsito
  pasa de 2,7 KB por refresco a 0,1 KB en la fase 3 (asignan los refrescos que traen tráfico nuevo)
  y de 1,2 KB a 0,0 KB en la campaña 2 (ninguno de los 60 refrescos asigna). El Puesto de Mando
  entero pasa de 14,4 a 11,7 KB en la fase 3 y de 7,2 a 6,1 KB en la campaña 2.
- **Contratos al recomponer** (`ContractModel`): vaciaba y volvía a crear en cada recomposición las
  filas de las ofertas, de los contratos en curso y de las medidas, y las líneas del libro y del
  diario; concatenaba el crédito, su detalle, las plazas, el próximo pliego, el legado, los totales y
  el título del pliego; de cada oferta, su título, su objetivo, su recompensa (con un
  `StringBuilder` y un lote de artículos nuevo), su penalización, su plazo y el motivo para no
  aceptarla; de cada contrato en curso, su título, su objetivo, su avance, su plazo, su recompensa,
  su penalización y lo que puede entregar; y de cada medida, cada cierre del libro y cada entrada del
  diario, su línea, aunque solo hubiera bajado de fila. Ahora compone todo en un búfer, conserva la
  cadena que dice lo mismo, reutiliza las filas, y la línea del libro o del diario que baja de fila
  conserva la suya; cuenta lo que recompone en `Compositions`. Las cifras, el objetivo, la
  recompensa, la penalización, el avance, el tiempo que queda y los motivos para no aceptar ni
  entregar tienen versiones compuestas (`ContractState.AddNumber`, `AddGoalText`, `AddRewardText`,
  `AddPenaltyText`, `AddProgressText`, `CanAccept` y `CanDeliver` con un búfer, y
  `ContractModel.AddSpan`). Medido igual, los contratos pasan de 1,4 KB por refresco a 0,0 KB en la
  fase 3 y de 1,3 KB a 0,0 KB en la fase 4 (ninguno de los 60 refrescos asigna), y de 2,0 KB a
  0,0 KB en la campaña 2 (los 6 refrescos que recomponen crean solo el tiempo que queda de los
  contratos en curso, que cambia cada minuto). El Puesto de Mando entero pasa de 11,7 a 10,3 KB en la
  fase 3, de 5,5 a 4,2 KB en la fase 4 y de 6,1 a 4,1 KB en la campaña 2.
- **Cadena de suministro al recomponer** (`SupplyChainModel`): concatenaba el estado logístico, el
  reparto de la campaña, el puesto más comprometido y el eslabón crítico; de cada artículo, su demanda,
  su caudal (con un `StringBuilder`), su eslabón débil y sus existencias; de cada parte, su título; de
  la Jefatura, su texto, sus totales y los vetos (con otro `StringBuilder` y dos subcadenas por veto);
  de cada anotación del diario, su línea, aunque solo hubiera bajado de fila; y la forma que leen las
  vistas. Ahora compone todo en un búfer y conserva la cadena que dice lo mismo; el parte y la
  anotación que bajan de fila conservan la suya; cada veto se compone la primera vez que se ve; la
  forma solo crea su cadena si cambia; y cuenta lo que recompone en `Compositions`. La cantidad, el
  porcentaje, los días de demanda y la edad de una anotación tienen versiones compuestas
  (`SupplyChainSystem.AddAmount` y `AddPercent`, `SupplyChainModel.AddDays` y `AddAge`). Medido
  igual, la cadena pasa de 1,9 KB por refresco a 0,0 KB en la fase 3, de 1,3 KB a 0,0 KB en la fase 4
  y de 1,4 KB a 0,0 KB en la campaña 2 (asigna solo el refresco que trae el análisis de la cadena, que
  la recalcula cada 10 minutos). El Puesto de Mando entero pasa de 10,3 a 8,4 KB en la fase 3, de 4,2
  a 2,9 KB en la fase 4 y de 4,1 a 2,8 KB en la campaña 2.
- **Gabinete del Mando al recomponer** (`ExecutiveModel`): concatenaba su cabecera (con el factor de
  enfriamiento en una cadena más), las órdenes en vigor y las secuelas (con dos `StringBuilder`) y los
  totales; de cada orden, su secuela, sus condiciones, el motivo por el que no se puede cursar y su
  situación; y cada línea del diario, aunque solo hubiera bajado de fila. Ahora compone todo en un
  búfer y conserva la cadena que dice lo mismo; la línea del diario que baja de fila conserva la suya;
  y cuenta lo que recompone en `Compositions`. La fecha, el lapso, la cifra, el coste, lo que falta en
  Base Central y el motivo de cursar tienen versiones compuestas en `ExecutiveState` (`AddWhen`,
  `AddSpan`, `AddNumber`, `AddDescribe`, `AddShortfall` y `CanIssue` con búfer). Medido igual, el
  gabinete pasa de 0,9 KB por refresco a 0,0 KB en la fase 3 y de 0,7 KB a 0,0 KB en la fase 4 y en la
  campaña 2, sin ningún refresco que asigne. El Puesto de Mando entero pasa de 8,4 a 7,6 KB en la
  fase 3, de 2,9 a 2,2 KB en la fase 4 y de 2,8 a 2,0 KB en la campaña 2.
- **Jefatura de Estado Mayor al recomponer** (`HqStaffModel`): creaba en cada minuto una fila por
  competencia y otra por propuesta abierta, y concatenaba su cabecera (con las competencias delegadas
  en un `StringBuilder`), el estado de cada competencia, el título de cada propuesta, el aviso sin
  propuestas, el título del parte, la serie de valoración y los totales (con otros dos
  `StringBuilder`), la asesoría de repliegue con su motivo, la herencia y cada línea del diario. Ahora
  reutiliza las filas, compone todo en un búfer y conserva la cadena que dice lo mismo; la propuesta
  y la línea del diario que cambian de fila conservan la suya; la línea del parte que dice lo mismo
  que la del parte anterior conserva la de antes; y cuenta lo que recompone en `Compositions`. Las
  competencias delegadas, el motivo del repliegue y la cifra de la valoración tienen versiones
  compuestas en `HqStaffState` (`AddDelegatedText`, `AddRegroupReason` y `AddFixed`). Medido igual,
  la Jefatura pasa de 0,7 KB por refresco a 0,0 KB en las tres campañas, con un solo refresco que
  asigna en cada una. El Puesto de Mando entero pasa de 7,6 a 6,9 KB en la fase 3, de 2,2 a 1,5 KB
  en la fase 4 y de 2,0 a 1,3 KB en la campaña 2.
- **Dirección de producción al recomponer** (`DirectorateModel`): el tablero la resume en una línea y
  la pestaña de industria la muestra entera. Concatenaba su resumen, la cobertura, el acopio en curso
  (con un `StringBuilder` para lo reunido y otro para las líneas paradas), el encargo del mando, la
  próxima obra, los tres textos de cada línea con tope de equilibrio, la edad de cada anotación del
  diario y la línea del tablero (con otro `StringBuilder` para las competencias delegadas). Ahora lo
  compone todo en un búfer y conserva la cadena que dice lo mismo; la edad que ya decía otra
  anotación conserva la suya; y cuenta lo que recompone en `Compositions`. La cantidad, las horas y
  la edad tienen versiones compuestas (`AddNumber`, `AddHours` y `AddAge`, con `Number`, `Hours` y
  `Age` ahora públicas), y el texto del encargo, la suya en `DirectorateState`
  (`AddCommissionText`). Medido igual, el tablero del Puesto de Mando pasa de 2,0 a 1,1 KB por
  refresco en la fase 3, y el Puesto de Mando entero, de 6,9 a 5,9 KB; en la fase 4 y en la campaña
  2 la dirección no recompone.
- **Plano de fábrica: resumen y ficha** (`FactoryFlowModel`): concatenaba el resumen y la línea
  corta del tablero, y la ficha de la unidad seleccionada entera en cada refresco: su título, el
  estado, las máquinas con la capacidad y lo entregado, la última hora, el coste de la máquina
  siguiente (rehecho dos veces), cada material que entra y que sale, y quién la abastece y a quién
  abastece (con un `StringBuilder` que se convertía en cadena en cada vecino para no repetirlo).
  Ahora lo compone todo en el búfer y conserva la cadena que dice lo mismo, también en el coste de
  ampliación al pasar de un nodo a otro; guarda el coste de la máquina siguiente con su firma
  (definición y máquinas), como el panel de líneas; y busca el vecino repetido en lo ya compuesto
  con `TextComposer.IndexOf`, nuevo, que busca lo último compuesto en un tramo de lo anterior como
  `IndexOf` ordinal. Con la ficha abierta, cada refresco reservaba 5,1 KB en una prensa, 4,2 en una
  empaquetadora, 4,3 en el muelle, 2,1 en un puesto manual y 1,4 en las remesas; ahora, 0 B cuando
  lo que dice no cambia. En la partida de la fase 3, donde no se abre la ficha, el resumen pasa de
  109 a 53 B por refresco y el tablero del Puesto de Mando, de 1,1 a 1,0 KB.
- **Taller y servicio técnico** (`WorkshopModel`): concatenaba en cada recomposición las
  existencias de repuestos, rodamientos y filtros, la fabricación del taller, la demanda de
  revisiones con su cobertura, el resumen y la programación, y el uso, el estado y el coste de cada
  grupo y cada vehículo, con el uso de cada uno rehecho dos y tres veces. Ahora lo compone todo en
  un búfer y conserva la cadena que dice lo mismo; el estado averiado y en servicio, que no lleva
  cifras, es el fijo de siempre sin componer nada; y cuenta lo que recompone en `Compositions`. El
  uso tiene versión compuesta en `ServiceState` (`AddUsage`, junto a `Usage`). Cada recomposición
  reservaba 6,4 KB con un grupo con la revisión vencida y 6,3 KB con él en taller; ahora, 0 B cuando
  lo que dice no cambia. En la partida de la fase 3, el taller del tablero pasa de 196 a 5 B por
  refresco; el tablero del Puesto de Mando, de 1,0 a 0,8 KB; y el Puesto de Mando entero, de 5,9 a
  5,7 KB.
- **Recaptura de sectores** (`RecoveryPanel`): concatenaba en cada recomposición la infestación
  del sector caído, la consolidación del recuperado, la línea de cada plan, la de cada escuadra
  tipo con su bloqueo, la fuerza, la relación, la guía, el material, el desenlace, la orden, la
  operación en curso (con las escuadras unidas en un `StringBuilder`), los seis últimos asientos
  (otro `StringBuilder` cada uno, con la lista vaciada y rehecha) y los totales; y en cada refresco
  rehacía el material de la fuerza y creaba dos listas de trabajo, y una tercera al proponer la
  fuerza. Ahora lo compone todo en un búfer y conserva la cadena que dice lo mismo; reutiliza las
  listas y el hueco de cada asiento; y guarda el material con su firma (el plan y cuántas escuadras
  de cada tipo). La relación de fuerzas tiene versión compuesta en `RecoveryState` (`AddRatio`,
  junto a `Ratio`). Cada recomposición reservaba 520 B con el sector en pie (solo los totales),
  8,0 KB planificando la recaptura, 2,2 KB en el alistamiento, 2,4 KB en el asalto y 2,5 KB en la
  consolidación; ahora, 0 B cuando lo que dice no cambia. En la partida de la fase 3 el frente se
  recompone 8 veces y la recaptura reservaba 520 B en 7 de ellas; ahora, nada. El frente pasa de
  7,7 a 7,2 KB por recomposición (1,3 a 1,2 KB por refresco) y el Puesto de Mando entero, de 5,7 a
  5,6 KB; en la fase 4, de 1,5 a 1,4, y en la campaña 2, de 1,3 a 1,2.
- **Inteligencia y amenaza** (`ThreatPanel`): concatenaba en cada recomposición la fase, la
  composición (con un `StringBuilder`), la siguiente fase, el pico, la horda, el preaviso (con sus
  horas en cadenas sueltas), el plan de alerta, los totales, los abatidos por clase (otro
  `StringBuilder`) y cada parte y cada horda archivada con su hora. Ahora lo compone todo en un
  búfer y conserva la cadena que dice lo mismo. Los partes y las hordas entran arriba, así que sus
  filas se recorren de abajo arriba y cada una toma la cadena de su fila o de una de encima, que
  todavía no se ha reescrito, si dice lo mismo: un parte nuevo no rehace los que bajan. La
  composición de una fase tiene versión compuesta en `ThreatState` (`AddMixText`, junto a
  `MixText`), y la estimación de una horda, en `ThreatSystem` (`AddEstimate`, junto a `Estimate`).
  Cada recomposición reservaba de 3,3 KB (la fase 1 con un parte) a 7,1 KB (un pico en curso con
  ocho partes y una horda archivada); ahora, 0 B cuando lo que dice no cambia. En la partida de la
  fase 3 la amenaza se recompone una vez y reservaba 1.226 B; ahora, 27. El frente pasa de 7,2 a
  7,1 KB por recomposición (1,2 a 1,1 KB por refresco) y el Puesto de Mando entero, de 5,6 a 5,5 KB;
  en la fase 4 y en la campaña 2 no cambian.
- **Composición de convoyes de palés y de cajas sueltas** (`ConvoyPlanner`): los depósitos y los
  convoyes (también el que lleva la ficha de sector del plano) componen en cada recomposición el
  convoy de palés que saldría de Base Central y de cada depósito avanzado. La composición creaba
  sus listas de candidatos, de vehículos y de carga suelta y sus vectores de existencias y de lo
  que toma de cada regla, y un plan de carga entero en cada prueba de si la carga cabe, que son
  muchas: quita vehículos uno a uno mientras quepa. Ahora trabaja con listas y vectores de trabajo
  de su hilo, que crecen una vez y se quedan, y mira si cabe sobre un plan de trabajo que reinicia
  (`LoadPlan.Reuse`) en vez de crear uno; lo que devuelve se copia a las listas de quien llama,
  como antes, y la carga suelta se añade línea a línea (`List.AddRange` puede pasar por un vector
  temporal). Los convoyes que despacha la simulación componen igual y salen con la misma carga y
  los mismos vehículos: las huellas no cambian. Componer 4 palés de Base Central en dos vehículos
  reservaba 7,6 KB, y 13,3 KB con un repuesto suelto; 12 palés de DIN en uno, 1,1 KB, y 48 cajas
  sueltas en dos, 3,4 KB; ahora, 0 B. En la partida de la fase 3, los convoyes pasan de 0,31 a 0,09
  KB por refresco, los depósitos de 0,28 a 0,05 y el plano de 1,12 a 0,90, lo que queda son sus
  textos nuevos, y el Puesto de Mando entero, de 5,5 a 4,8 KB; en la fase 4 y en la campaña 2 no
  componen convoyes y no cambian.
- **Centro de operaciones tácticas** (`IncidentModel`): concatenaba en cada recomposición la
  cabecera, la cadencia (con sus horas en una cadena suelta), los totales, cada efecto en vigor y
  cada asiento del diario con su hora, y en cada incidente abierto su código y su plazo y, en cada
  opción, la etiqueta, las condiciones (con el coste y el porcentaje en cadenas sueltas), las
  consecuencias de cada desenlace (con un `StringBuilder`) y el motivo de no poder ordenarla, que
  componía lo que falta en Base Central con otro. Ahora lo compone todo en un búfer y conserva la
  cadena que dice lo mismo. Los efectos entran al final y salen de cualquier sitio: se recorren de
  arriba abajo y cada uno toma la cadena de su fila o de una de debajo, que todavía no se ha
  reescrito, si dice lo mismo; los asientos del diario entran arriba y se recorren de abajo arriba.
  `IncidentState` tiene versiones compuestas del porcentaje, el código, el coste, la cantidad y lo
  que falta (`AddPercent`, `AddCode`, `AddDescribe`, `AddAmount` y `AddShortfall`, junto a las de
  siempre), y separa el veredicto de una orden (`Judge`) de su motivo (`AddDetail`). `CanChoose`, por
  el que pasan las órdenes del mando, se apoya en los dos y responde lo mismo: las huellas no
  cambian. Cada recomposición reservaba de 424 B (sin incidentes) a 22 KB (cinco abiertos cuyo coste
  no cubre Base Central); ahora, 0 B cuando lo que dice no cambia. En las partidas de la fase 3, de
  la fase 4 y de la campaña 2 el centro se recompone en cada minuto sin que cambie lo que dice: pasa
  de 0,04 KB por refresco a 0, y ningún refresco asigna.
- **Moral de las escuadras** (`MoraleModel` y `MoraleState`): el panel pide el objetivo de moral
  con sus partes para cada fila de escuadra y para la más baja de cada sector, y el objetivo
  concatenaba en cada llamada el nombre del factor de fatiga («FATIGA » y el nivel), que tiene hasta
  una escuadra descansada (+5). Ahora `MoraleState.FatigueTerm` compone ese nombre una vez por nivel
  y lo guarda. La simulación pide el objetivo sin partes y no pasaba por ahí: las huellas no cambian.
  Con 26 escuadras repartidas en los cinco niveles de fatiga, cada recomposición de la moral (12
  filas de escuadras y 6 sectores) reservaba 728 B; ahora, 0 B. En las partidas de la fase 3, de la
  fase 4 y de la campaña 2 el personal con su moral pasa de 0,04, 0,07 y 0,01 KB por refresco a 0, y
  ningún refresco asigna; el Puesto de Mando entero de la fase 4, de 1,4 a 1,3 KB.
- **Reloj** (`ClockModel`): en cada minuto nuevo escribía la hora con `CampaignTime.ToString`, que
  pasa por `string.Format` con tres enteros encajados. Ahora la compone en un búfer con
  `CampaignTime.AddTo`, que dice lo mismo, y solo asigna la cadena de la hora nueva: reservaba 112
  B por minuto y ahora 40, los de la hora de nueve caracteres. En las partidas de la fase 3, de la
  fase 4 y de la campaña 2 pasa de 0,01 KB por refresco a menos de 0,005 (los minutos nuevos
  siguen asignando su hora), y el Puesto de Mando entero de la fase 3, de 4,8 a 4,7 KB.
- **Plano de fábrica: disposición** (`FactoryFlowModel`): cuando cambiaba su estructura (una línea
  nueva o reequipada, un puesto manual que aparece o se va, el muelle o las remesas), el plano se
  redisponía con listas, un diccionario y comparaciones nuevas, y una arista nueva por flujo: con 9
  nodos y 15 flujos, 4.616 B cada vez (528 de las columnas y 4.088 de los flujos y sus puertos).
  Ahora reutiliza sus listas, guarda en cada nodo su baricentro, ordena con comparaciones guardadas
  y reutiliza las aristas de la disposición anterior, que la vista lee por su índice en cada pintado
  sin guardar ninguna: redisponer ya no reserva. En la fase 3, donde la estructura cambia, el
  tablero de mando (M.TABLERO, que lleva el plano) pasa de 0,85 KB por refresco, 0,25 fuera de los
  textos, a 0,62 y 0,03, y el Puesto de Mando entero, de 4,7 a 4,5 KB; en la fase 4 y en la
  campaña 2 el plano no se redispone y nada cambia.
- **Plantas: lo que falta para la reforma** (`PlantsModel`): el aviso «REQUIERE NIVEL 25 · FALTAN
  64.0 H-MÁQUINA» se concatenaba cada vez que faltaba una hora menos, con la cadena de las horas y la
  lista de la concatenación: unos 240 B cada vez, más de la mitad fuera del texto. Ahora se compone
  en el búfer y, de mil horas arriba, donde se escriben en miles, la hora que cambia sin cambiar el
  texto conserva su cadena. «RECURSOS INSUFICIENTES · FALTAN 1 KG LATÓN, 2 U REPUESTOS» se compone
  sin crear el lote de lo que falta, su lista ni su descripción. En la fase 3 el tablero de mando
  pasa de 0,62 KB por refresco, 0,03 fuera de los textos, a 0,60 y 0,01; lo que queda fuera de los
  textos son las filas nuevas del diagnóstico y de la dirección, y el búfer del diagnóstico al
  crecer una vez, cuando la fábrica crece.
- **Alertas y radio en el refresco rápido** (`AlertBoardModel`, `FrontAlert`, `RadioFormatter` y
  `CampaignTime`): el tablero de alertas, que el Puesto de Mando refresca en cada cuadro, se rehace
  con cada minuto nuevo, y a x100 eso es casi cada cuadro. Por cada alerta abierta componía su
  edad («HACE 12 MIN»), lo que sigue («ELEVA A Z EN 18 MIN») y la línea entera de la cola, aunque
  la vista solo pinta la edad y lo que sigue con la cola desplegada, y la línea, nunca; concatenaba
  además el título de la alerta («PN · SECTOR EN ROJO»), y al ordenar la cola `Enum.CompareTo`
  encajonaba las dos precedencias de cada comparación. Ahora la fila guarda los minutos y compone
  sus tres textos al leerlos, con lo que vio el tablero en su último refresco (una lectura tardía
  dice lo mismo que una inmediata, y la edad que no cambia conserva su cadena); la alerta compone
  su título una vez por regla, y la cola se ordena comparando las precedencias sin encajonarlas.
  Sin leer la cola, un minuto nuevo solo asigna las cadenas de la banda, la cabecera y el resumen
  que cambian. La radio escribía la hora de cada parte con `CampaignTime.ToString`, que pasa por
  `string.Format` y encajona sus tres cifras: 112 B por parte además de su línea. Ahora la escribe
  en el búfer de la línea (`CampaignTime.AppendTo`, nuevo, que dice lo mismo), igual que las
  repeticiones («[x3]»): cada parte asigna solo su línea. En dos horas del escenario de estrés
  (4.324 cuadros), el tablero de alertas pasa de 12,6 MB a 36 KB, en los 93 cuadros en que cambia
  lo que dice, y la radio, de 2,0 MB a 1,3: 1,16 son las líneas de sus 3.107 partes nuevos y el
  resto, el crecimiento de sus listas y tablas. El refresco rápido entero pasa de 14,8 MB a 1,5.
- **Bandeja de avisos** (`NoticeTrayModel`): barre sus sondas con cada minuto nuevo, y a x100 eso es
  cada refresco lento. Una obra que el almacén cubre un minuto y al siguiente no se resuelve y se
  reabre una y otra vez; cada vuelta concatenaba «RESUELTO » y la hora (la hora, en seis piezas),
  volvía a componer el titular reabierto, que dice lo mismo, con un `StringBuilder` nuevo y un
  `Substring` por cada marca del titular, y rehacía el rótulo y la cabecera de la bandeja:
  casi 2 KB por barrido. Ahora los titulares, el estado, el rótulo y la cabecera se componen en un
  búfer del modelo y conservan la cadena que dice lo mismo; las marcas se comparan en el propio
  titular y la hora se escribe sin concatenar (`AppendWhen`, nuevo). `Format` y `When` usan un búfer
  reutilizado y solo asignan la cadena que devuelven. En dos horas del escenario de estrés, la
  bandeja pasa de 526 KB a 226: lo que queda es lo que dice de nuevo (la fila, la hora y el titular
  de sus 340 avisos nuevos, el estado de los 385 que se resuelven, la cabecera cuando cambia y las
  novedades del bus).
- **Reconocimiento** (`ReconPanel`): la pestaña del FRENTE recompone con cada minuto mientras hay
  misiones en curso o información vigente. El reconocimiento, su parte que más asignaba, componía
  su cabecera, la regla, los equipos, los sectores, las opciones, las misiones, el diario y los
  totales concatenando o con un `StringBuilder` nuevo, y rehacía las filas de opciones y misiones.
  Ahora los compone en un búfer y conserva la cadena que dice lo mismo. Las opciones guardan el
  rótulo y las condiciones de su misión, y las filas de misión se reutilizan;
  `ReconState.AddUntilText` (nuevo) compone lo mismo que `UntilText`. Solo asigna ya los motivos que
  compone `ReconState.Check` cuando una misión no puede salir. En dos horas del escenario de estrés,
  el reconocimiento pasa de 217 KB a 8 en sus 24 recomposiciones, y esos 8 son los de la primera,
  que crea sus filas y sus textos.
- **Diarios del frente** (`TextLines`, nuevo): los diarios de la jefatura y del reconocimiento
  crecen por la cabeza. Con cada entrada nueva, la línea de cada posición pasaba a decir otra cosa
  y se componía y asignaba otra vez el diario entero, hasta 40 líneas. Ahora cada entrada conserva
  la línea que se compuso para ella, reconocida por su minuto y la cadena de su texto, aunque la
  desplacen otras, y solo se componen las nuevas. En dos horas del escenario de estrés, la
  jefatura pasa de 168 KB a 81 en sus 24 recomposiciones, y su diario de 138 KB a 51: las líneas de
  sus entradas nuevas.
- **Plan de apertura** (`OpeningModel`): el panel se recompone cada minuto mientras está a la
  vista, y componía concatenando la cabecera, el apoyo, la fase siguiente con su cuenta atrás, las
  fases, los hitos, el resumen y el diario. Ahora los compone en un búfer y conserva la cadena que
  dice lo mismo, y el diario usa `TextLines`; `OpeningModel.AddClock` y `AddElapsed` (nuevos)
  componen lo mismo que `Clock` y `Elapsed`. En dos horas del escenario de estrés, el panel pasa de
  262 KB a 16 en sus 31 recomposiciones: lo que queda es la cuenta atrás, que cambia cada minuto.
- **Resúmenes del tablero** (`ProductionDashboardModel`): para leer una línea de diagnóstico, de
  plantas y de dirección, el tablero refrescaba un panel entero de cada uno, con sus fichas de
  línea, sus tarjetas de planta y su diario, y un plano de fábrica entero para leer su línea corta.
  Ahora compone esas tres líneas desde el estado con `AddDashboardText` y `DashboardAlert`
  (nuevos), que cada panel usa también para la suya, y el plano del tablero
  (`FactoryFlowModel(true)`, nuevo) calcula los estados de nodos, flujos y materiales y los
  limitantes sin componer los textos de cada nodo y material, el diagnóstico, las cadenas ni la
  ficha. En dos horas del escenario de estrés, en sus 31 recomposiciones, el diagnóstico pasa de
  92 KB a 4, el plano de 79 KB a 36 (su disposición, cuando cambian las líneas), las plantas de
  37 KB a 0,7 y la dirección de 27 KB a 5, y el tablero entero de 261 KB a 72. En la fase 3,
  M.TABLERO pasa de 0,60 KB por refresco a 0,22, y asignan 19 de 60 refrescos en vez de 22; el
  Puesto de Mando entero, de 4,5 a 4,1 KB. El avance del acopio se calcula en un solo sitio, sin el
  tope en 1 de cada artículo, que sobraba.
- **Tendencias** (`TrendModel`): la pestaña se reconstruye con cada muestra del registrador, y
  concatenaba el valor y la variación de cada serie, los rótulos de las marcas de los ejes, la
  cabecera, el lapso, las estadísticas, el ritmo, el pronóstico y la lectura del cursor. Ahora los
  compone en un búfer y conserva la cadena que dice lo mismo, también el rótulo de cada marca en su
  posición; `TrendFormat.AddValue`, `AddSigned`, `AddInterval` y `AddHours` (nuevos) componen lo
  mismo que `Value`, `Signed`, `Interval` y `Hours`. En dos horas del escenario de estrés, la
  pestaña pasa de 206 KB a 35 en sus 24 reconstrucciones: lo que queda es lo que cambia con cada
  muestra, el último valor, la variación y la hora de la última.
- **Planificador** (`PlannerModel`): cuando cambian las existencias de lo que pide su plan, el panel
  rehace el plan, y cada plan creaba sus tablas de demanda, existencias y profundidad, sus pasos,
  sus listas, el conjunto de puestos, el contexto con sus cierres y la comparación del orden; y lo
  que falta se escribía creando el lote. Ahora el plan se recalcula en sus búferes (`PlanBuffers`,
  nuevo), con los mismos pasos reutilizados y el mismo plan, y el contexto lee por métodos de la
  planificación; `ItemBundle.AddDescribe` (nuevo, para una lista) escribe lo que falta sin crear
  el lote. Las órdenes de plan siguen creando su propio plan. En dos horas del escenario de estrés,
  el panel pasa de 153 KB a 18 en sus 32 recálculos, y lo que queda son los textos que cambian.
- **Panel MANDO: cada obra conserva su fila** (`CommandPanelModel`): las filas de las obras iban
  por posición. Cuando una autorización ofrecía una obra delante de otras, cada obra siguiente
  pasaba a la fila de la anterior y volvía a escribir sus efectos y su coste. Ahora cada obra tiene
  su fila, que conserva aunque se ofrezcan otras delante o deje de ofrecerse alguna. En dos horas
  del escenario de estrés, las obras del panel pasan de 98 KB a 49, y el panel entero, de 149 KB a
  99; lo que queda en las obras es la primera vez que se escribe cada una y los textos que cambian.
- **Munición del frente: el gasto de cada escuadra pesada** (`AmmunitionPanel`): el texto de gasto de
  la tabla de rendimiento por calibre de la 0.0.91, que se rehace cuando cambian los disparos o las
  escuadras del sector, se concatenaba con sus cifras; ahora se compone en el búfer del panel y
  conserva su cadena si dice lo mismo. En dos horas del escenario de estrés, el panel de munición
  pasa de 65 KB a 53 en sus 24 recomposiciones, y lo que queda fuera del búfer, de 35 KB a 12.
- **Archivo** (`ArchiveModel`): el panel de ARCHIVO rehacía sus filas en cada refresco con `ToString` y
  concatenaciones: semilla, ciclo, hora, ruta del archivo, archivos en sesión, autoguardado, límite de
  ausencia, último fallo y último arranque. Ahora cada valor se compone en el búfer del panel y conserva
  su cadena si dice lo mismo, y la ruta del archivo y la fecha del último solo se rehacen si cambian el
  almacén, la ranura o el archivo. La duración del autoguardado se compone con el mismo texto que
  `NumberFormatter.FormatDuration`. En dos horas del escenario de estrés, el panel pasa de 12,8 KB a 3,8
  en sus 24 refrescos; lo que queda es el ciclo, la hora y la fecha de cada archivo nuevo. En una
  partida cargada, el renglón LEGADO DE CAMPAÑA del parte de migración se relee una vez por minuto de
  campaña, y cada relectura rehacía el nombre del legado, el texto entero y su cadena: 736 B con el
  legado íntegro y 648 con daños. Ahora se compone también en el búfer del panel y no asigna mientras
  dice lo mismo.
- **Convoyes: cada artículo del manifiesto y cada convoy conservan su fila** (`ConvoyModel`): el
  manifiesto tiraba la fila de un artículo cuando bajaba de una unidad y la creaba de nuevo al volver,
  y al desplazarse, cada fila heredaba los textos del artículo que ocupaba antes su puesto y los
  recomponía. Con los convoyes pasaba lo mismo cuando terminaba uno de los de delante. Ahora cada
  artículo transportable tiene su fila, y cada convoy recupera la suya por su número; las de los que
  terminan quedan de reserva para los nuevos. En dos horas del escenario de estrés, el manifiesto de
  los dos modelos de convoyes (el del panel y el del plano) pasa de 13,5 KB a 8,5, y sus cadenas, de
  7,8 KB a 3,4; lo que queda es la primera vez que sale cada artículo y lo que hay en Base Central
  cuando cambia. El panel de convoyes baja de 71,1 KB a 67,6 en sus 24 recomposiciones.
- **Registro militar: el parte ya redactado no se copia** (`MilitaryLog`): al normalizar cada parte,
  el registro lo copiaba dos o tres veces (la línea sin blancos de más y, con tildes o `·`, otra vez al
  pasarlo a mayúsculas aunque ya lo estuviera), y el origen una. Ahora el texto que la normalización
  dejaría igual (una línea sin blancos en los extremos ni seguidos, sin `!` ni `¡`, en mayúsculas y
  sin pares sustitutos) se guarda tal cual, y solo se copia para añadirle el punto final si le falta;
  el resto sigue el camino de siempre. Los partes y sus orígenes son los mismos. En tres horas del
  escenario de estrés, lo que asignan los sistemas en los minutos en que dan parte baja de 7,85 MB a
  6,25 con los mismos partes: los convoyes, de 1,60 MB a 1,29; las órdenes, de 1,06 a 0,89; las
  líneas, de 602 KB a 458. La simulación del estrés baja un 19 % en cada hora, y la partida completa
  de la suite, de 46,6 a 37,7 B por ciclo.
- **Convoyes: cada parte se redacta en un búfer y se publica con una sola cadena** (`MilitaryLog`,
  `SimulationSystemBase` y `ConvoySystem`): los partes de los convoyes se escribían concatenando el
  indicativo, los nombres, las horas, los kilómetros y los litros, cada uno en su cadena; los de
  descarga, transbordo, traslado y regreso usaban además de uno a tres `StringBuilder` y una cadena
  por artículo de sus listas. Después, el registro copiaba el parte para ponerle el punto final.
  Ahora cada sistema tiene un búfer donde redactar sus partes (`Draft`), y el registro recibe el parte
  redactado (`Post` con un `TextComposer`): si ya está en estilo de radio, le pone ahí el punto y crea
  la única cadena del parte; si no, lo normaliza como siempre. Las listas de los partes de los
  convoyes se componen en dos búferes del sistema. Los partes de emboscada y de avería siguen como
  estaban. Los partes son los mismos, letra a letra: los 22.118 de diez horas del escenario de estrés,
  y, por origen, los de toda la suite sin cabeza y los de las pruebas. En tres horas del escenario de
  estrés, lo que asignan los convoyes en los minutos en que dan parte baja de 1,29 MB a 534 KB, con
  los mismos 963 partes, y lo de todos los sistemas, de 6,25 MB a 5,49. En la suite, las líneas de
  coste con convoyes bajan de 1 a 4 B por ciclo: con obras en curso y 12 órdenes permanentes, de 30,2
  a 26,4; con riesgo en ruta, de 22,9 a 20,6.
- **Dirección de producción: la reserva de repuestos de la 0.0.95 compone su nota solo cuando la
  anota** (`DirectorateOperations.SpareParts`): cada evaluación que mandaba cuadrillas componía la
  lista de puestos en un `StringBuilder` (con una cadena entera para buscar cada nombre), el lote de
  insumos de toda la cola, la clave de su plazo y la nota entera, aunque el plazo de 120 minutos la
  descartara. Ahora la lista y la nota se componen en dos búferes de la dirección, la clave se
  compone una vez, la falta de insumos de la cola se mira sin crear el lote y la nota solo se compone
  si se anota. En los 600 minutos medidos de la partida completa de la suite, con las mismas 20
  evaluaciones con cuadrillas y las mismas 4 notas, la reserva pasa de 25,3 KB a 2,2, y la dirección
  entera, de 35,9 KB a 12,7; la línea de coste de la partida completa pasa de 60,6 a 56,7 B
  por ciclo.
- **Red de tránsito: cada parte de radio se compone en un búfer y se crea con una sola cadena**
  (`TransitRadioSystem`): los partes de los convoyes y del equipo de salvamento (salida, paso,
  llegada, regreso, posición, retraso e incidencias), el de enlace restablecido, el aviso de amenaza
  y los del registro (repetidores instalados, caídos y reparados, sin noticias, contacto restablecido
  y el parte periódico de cada 6 h) se concatenaban por trozos, y cada trozo era una cadena; el
  periódico usaba además un `StringBuilder`. Ahora se componen en un búfer del sistema y cada parte
  crea una sola cadena. El barrido del equipo de salvamento ya no pide cada minuto el título de los
  restos (72 B): lo pide solo cuando da parte. Los textos son los mismos, letra a letra; entran en
  la huella, y las 623 huellas son las de la 0.0.95. En los 600 minutos medidos de la partida
  completa de la suite, con los mismos 77 partes, el barrido de la red pasa de 36,0 KB a 23,8 (de
  unos 467 B por parte a 308), el parte periódico de 1,5 KB a 320 B y la red entera de 37,7 KB a
  24,3; la línea de coste de la partida completa pasa de 56,7 a 54,5 B por ciclo. `TextComposer`
  escribe además un número sin formato como la concatenación (`Add(double)`).
- **Órdenes permanentes: cada salida se compone en un búfer y se publica con una sola cadena**
  (`RouteOrderSystem` y `DispatchConvoyCommand`): el parte de la orden que forma un convoy
  concatenaba su motivo (servicio, tiempo de combate, existencias o repuestos) y el indicativo de la
  orden, que se concatenaba de nuevo en cada lectura; el de formación del convoy concatenaba
  unidades, carga, salida, itinerario y escoltas, con un `StringBuilder` para cada lista, y el aviso
  de escolta se concatenaba antes de saber si el convoy salía. Los partes de espera, servicio
  omitido y orden vencida también se concatenaban. Ahora la orden compone su indicativo en un búfer
  (`StandingRouteOrder.AddLabel`), el sistema compone sus partes en el suyo y el centro de convoyes
  compone la formación y el aviso en uno propio (`ConvoySystem.AddEscortText` sustituye a
  `EscortText`); cada parte crea una sola cadena. Los textos son los mismos, letra a letra: no entran
  en la huella, y el registro entero de la suite sin cabeza (618.814 partes) y el de las pruebas
  (262.615) son los de antes, parte a parte. En los 600 minutos medidos de la partida completa de la
  suite, con las mismas 6 salidas y 327 negativas, el parte de formación de cada convoy, con su aviso
  de escolta, pasa de unos 2,5 KB a 447 B, el parte de la orden de 1.040 B a 211, y las órdenes
  enteras, de 43,5 KB a 20,0; la línea de coste de la partida completa pasa de 54,5 a 50,6 B por
  ciclo, y las de obras en curso, salvamento y red básica con 12 órdenes permanentes, de 25,3, 24,6 y
  25,1 a 22,4, 22,9 y 23,6.
- **Jefatura de Operaciones: propuestas, medidas, valoración y partes compuestos en un búfer**
  (`FrontOperationsSystem` y `FrontOperationsActions`): cada medida que la Jefatura estudiaba en la
  revisión concatenaba su texto y su motivo (la tensión con su desglose, el tiempo de combate, las
  plazas sin cubrir, el riesgo de caída y los kilos del depósito), y el parte de la propuesta o de la
  medida los concatenaba de nuevo; la valoración del frente, el parte diario o inmediato, con un
  `StringBuilder` para los sectores, el veto, la propuesta sin objeto y la anotación de cada parte
  también se concatenaban. Ahora la medida compone texto y motivo en dos búferes de la Jefatura
  (`FrontOperationsActions.Want` los recibe; al aprobar una propuesta solo se pregunta si procede y
  con qué argumento, sin componerlos), cada parte se compone en el del sistema y crea una sola
  cadena, que comparten el libro y el registro, y la lista de sectores del parte se escribe en el
  mismo búfer. Los textos son los mismos, letra a letra: no entran en la huella, y el registro entero
  de la suite sin cabeza (618.814 partes, 21.966 de la Jefatura) y el de las pruebas (263.596) son
  los de antes, parte a parte. En los 600 minutos medidos de la partida completa de la suite, la
  revisión con dos propuestas pasa de unos 3,7 KB a 2,7, la valoración de 1,4 KB a 648 B, la revisión
  sin partes de 272 a 176 B y la Jefatura entera, de 34,1 KB a 23,7; la línea de coste de la partida
  completa pasa de 50,6 a 48,9 B por ciclo, la de la evacuación total de 62,8 a 61,7 y la de la
  campaña con la Jefatura, de 27,6 a 27,1.
- **Red eléctrica: deslastre, sobrecarga, gasóleo y cupo compuestos en un búfer** (`PowerSystem`):
  el parte del deslastre automático concatenaba la demanda y la capacidad, y la lista de líneas
  desconectadas con un `StringBuilder`; el de la sobrecarga, con el apagón, el de la subestación
  saturada, el de los grupos parados en la reserva de la flota y el del cupo del Alto Mando, con el
  enlace y los litros perdidos, también se concatenaban, y los de rearme, gasóleo repuesto y grupos
  sin gasóleo, fijos, se copiaban al añadirles el punto final. Ahora cada parte se compone en el
  búfer del sistema y crea una sola cadena (`AddLiters` sustituye a `Liters`), y los fijos llevan su
  punto. Los textos son los mismos, letra a letra: no entran en la huella, y el registro entero de la
  suite sin cabeza (618.814 partes, 11.385 de la red) y el de las pruebas (263.605) son los de antes,
  parte a parte. En los 600 minutos medidos de la partida completa de la suite, con los mismos 22
  partes, el del deslastre con siete o diez líneas pasa de unos 2,2 KB a 824 B, el de la sobrecarga
  de 1.176 a 632 B, el de su fin de 328 a 192 B, el del cupo de 688 a 344 B y la red entera, de
  25,3 KB a 11,6; la línea de coste de la partida completa pasa de 48,9 a 46,6 B por ciclo.
- **Guarnición: incorporaciones, altas, reemplazos, bajas y ascensos compuestos en un búfer**
  (`GarrisonSystem` y `GarrisonState`): el parte de cada incorporación concatenaba cuántos
  reemplazos y heridos recuperados llegaban y escribía en un `StringBuilder` nuevo la lista de
  hombres con su plaza; los reemplazos en marcha, la relación de bajas y la junta de ascensos se
  escribían en un `StringBuilder` del sistema y se copiaban al publicarse, y el estadillo, la
  formación, la puesta en posición, el repliegue, las altas del puesto de socorro y la llegada de los
  reemplazos del Alto Mando se concatenaban, con la hora de llegada en su propia cadena
  (`Minutes`). Ahora cada parte se compone en el búfer del sistema y crea una sola cadena: la
  incorporación cuenta primero a los que llegan y después los incorpora nombrándolos, la junta de
  ascensos cuenta primero a los que ascienden (un ascenso no cambia que otro hombre pueda ascender)
  para escribir la cabecera antes de la lista, y `AddMinutes` y `AddPostText` sustituyen a `Minutes`
  y `PostText` en los partes. La orden de cubrir las bajas de un sector, que no corre cada minuto,
  compone el suyo en un `TextComposer` propio en lugar de un `StringBuilder`. Los textos son los
  mismos, letra a letra: no entran en la huella, y el registro entero de la suite sin cabeza
  (618.814 partes, 51.950 de la guarnición) y el de las pruebas (264.679, 7.347 de la guarnición)
  son los de antes, parte a parte. En los 600 minutos medidos de la partida completa de la suite,
  con los mismos 22 partes, el de cada incorporación pasa de 1,3–1,5 KB a 552–600 B, el del alta
  que pasa a la reserva de 912 a 584 B, el de los reemplazos en marcha de unos 624 a 392–400 B (con
  dos sectores, de 1.336 a 728 B) y la guarnición entera, de 22,8 KB a 12,0; la línea de coste de
  la partida completa pasa de 46,6 a 44,8 B por ciclo, la de la filiación con amenaza ×2 de 23,1 a
  19,9 y la de la guarnición gestionada de 28,5 a 25,6; las demás bajan hasta 2,3 B y ninguna sube.
- **Perímetro: contactos y partes compuestos en un búfer** (`PerimeterSystem`): cada contacto
  escribía sus daños en un `StringBuilder` nuevo y creaba su cadena, componía el texto de su grupo
  concatenando (`GroupText`) y, si tenía parte, lo concatenaba con el control del interior que dejaba
  la infiltración en su propia cadena; el enlace, las posiciones inutilizadas, a menos de la mitad,
  construidas y reparadas, el material recibido, la solidez perdida y recuperada y los avisos de la
  protección final y de las escuadras se concatenaban, y el parte de situación se escribía en un
  `StringBuilder` nuevo. Ahora los daños se escriben en un búfer del sistema y el contacto guarda su
  cadena (sin daños, la misma siempre), el texto del grupo se crea una vez por clase y tamaño (hasta
  127 infectados; `AddGroupText` lo compone) y los contactos del mismo grupo guardan la misma cadena,
  el control del interior se anota como cifras y cada parte se compone en el búfer del sistema y crea
  una sola cadena; `AddNumber` sustituye a `Number` en los partes, y `TextComposer.Add(StringBuilder)`
  copia los avisos sin crear cadenas. Los textos son los mismos, letra a letra: no entran en la
  huella, y el registro entero de la suite sin cabeza (618.814 partes, 66.230 del perímetro) y el de
  las pruebas (269.090) son los de antes, parte a parte. En los 600 minutos medidos de la partida
  completa de la suite, con los mismos 17 ciclos, el contacto sin parte pasa de 512–792 B a 144–288
  B, el que da parte de 1,6–2,6 KB a 736–1.256 B, el de una posición reparada de 648 a 376 B y el
  perímetro entero, de 19,7 KB a 8,8; la línea de coste de la partida completa pasa de 44,8 a 42,9 B
  por ciclo, la del perímetro fortificado con amenaza ×2 de 19,7 a 14,9 y la de la guarnición
  gestionada con amenaza ×2 de 25,6 a 18,3; las demás bajan hasta 0,2 B, dos quedan igual y ninguna
  sube.
- **Red de rutas: avistamientos, incidencias y partes compuestos en un búfer** (`RouteNetworkSystem`
  y `RouteIncidents`): cada avistamiento creaba el nombre de la ruta y lo concatenaba en su rótulo del
  plano; los bloqueos, los daños del firme y la alerta de actividad hostil concatenaban su parte y su
  rótulo, con el nombre de la ruta, las horas y el porcentaje en cadenas propias; los demás partes
  del centro de control se concatenaban, y el parte de rutas se escribía en dos `StringBuilder`
  nuevos y creaba el plan de cada puesto avanzado, con sus listas y su camino, para quedarse con el
  de mayor riesgo. Ahora el rótulo del avistamiento se compone una vez por ruta y lo comparten todos
  sus avistamientos; el parte y el rótulo de cada incidencia se componen en un búfer de la red (el
  rótulo es el principio del parte), los del centro de control en el suyo, y el parte de rutas
  calcula cada itinerario sin crear el plan (`PlanInto`, con las mismas sumas en el mismo orden) y
  copia el de mayor riesgo para decir su camino. Los textos son los mismos, letra a letra: las
  huellas no cambian, y el registro entero de la suite sin cabeza (618.814 partes, 19.252 del centro
  de control) y el de las pruebas (271.970) son los de antes, parte a parte. En los 600 minutos
  medidos de la partida completa, con los mismos 7 ciclos, el avistamiento pasa de 328–376 B a 80 (la
  incidencia del plano), el parte de rutas de 4,2 KB a 856–864 B y la red entera, de 14,7 KB a 6,5;
  la línea de coste de la partida completa pasa de 42,9 a 41,5 B por ciclo, la de la red de rutas de
  5,1 a 3,8 y la del escenario `LogisticsMap` de 14,7 a 13,4; las demás bajan hasta 0,1 B, dos quedan
  igual y ninguna sube.
- **Taller del parque: entradas, salidas, esperas y partes compuestos en un búfer** (`RepairSystem`
  y `RepairOps.Enter`): cada parte del taller se escribía en un `StringBuilder` nuevo o se
  concatenaba, con las horas, los porcentajes, los kilómetros, lo que falta y el material en cadenas
  propias; el motivo de una entrada automática era otra cadena, y el parte del taller, con alguna
  unidad fuera de servicio, hacía su lista en otro `StringBuilder`. Ahora cada parte se compone en
  el búfer del sistema y la entrada en uno del estado del taller, con el motivo automático como una
  clase y el umbral, compuesto en el mismo momento, con el chasis con que se decidió; lo que falta
  para una revisión aplazada se dice antes de dejar solo el coste del chasis, como antes, y las
  unidades fuera de servicio se escriben recorriendo el parque. Los textos son los mismos, letra a
  letra: las huellas no cambian, y el registro entero de la suite sin cabeza (1.249 partes del
  taller) y el de las pruebas (145) son los de antes, parte a parte. En los 600 minutos medidos de la
  partida completa, con los mismos 15 ciclos, la salida del taller pasa de 1.296 B a 400, el parte
  del taller de 3.176 a 1.104, la entrada con su aviso de espera de 7.712 a 4.048, el paso al foso de
  3.784 a 2.616 y el taller entero de 16,9 KB a 9,1; la línea de coste de la partida completa pasa de
  41,5 a 40,2 B por ciclo y las de los convoyes en marcha y los convoyes mixtos bajan 0,2 B; las demás
  quedan igual.
- **Personal, moral y cuadro de veteranos** (`PersonnelModel`, `MoraleModel` y `CadreModel`): sin
  cambios, el refresco del personal con su moral pasa de 108 KB a 0 B, y el del cuadro, de 34 KB a
  0 B. El personal y la moral recomponen también cuando cambian las raciones de Base Central. La
  moral firma además la retaguardia, el perímetro, la guarnición, la fatiga, los puestos avanzados y
  el depósito de cada sector, del que sale el factor de abastecimiento de las escuadras (el arnés lo
  encontró: un escenario cambiaba un depósito entre minutos). El cuadro firma la guarnición y el
  personal de retaguardia, de donde salen sus candidatos y destinos. Las formas que leen las
  vistas se guardan hasta que el panel recompone; la del cuadro, también hasta que cambia el aviso
  de la vista. El arnés hizo 966.777 comparaciones de cada panel en 9 escenarios (retaguardia, moral,
  cuadro, recompensas, investigación y las fases 4 y 5), sin ninguna diferencia.
- **Panel de mando y tablero de producción** (`CommandPanelModel` y `ProductionDashboardModel`): sin
  cambios, el refresco del panel de mando pasa de 104 KB a 0 B, y el del tablero, de 10 KB a 0 B. El
  panel de mando lee las existencias de Base Central y los contadores de campaña, de los que salen
  las condiciones de las autorizaciones. Los contadores llevan ahora una revisión
  (`CampaignCounters.Revision`) que cuenta cada escritura; no entra en la huella ni en el guardado.
  El panel firma también las autorizaciones concedidas y las obras compradas. El tablero resume la
  industria, que cambia en cada ciclo, así que firma el ciclo además de las existencias y los
  contadores: deja de recomponer solo entre ciclos (en pausa, o si la interfaz refresca más deprisa
  que la simulación). El Estado Mayor ya tenía su propia firma; el gabinete y los incidentes también,
  y ahora usan la puerta (abajo, **Base Central por artículo**). El
  arnés hizo 710.859 comparaciones del panel de mando en 14 escenarios (mando, obras, autorizaciones,
  almacenes, gabinete, incidentes, investigación, prestigio, contratos y las fases 1 a 5), sin
  ninguna diferencia. Con un ciclo de por medio el tablero seguía recomponiendo; ahora compone sus
  líneas en un `TextComposer` y conserva la cadena de cada una mientras dice lo mismo. Las de muelle,
  rutas, parque, convoyes, depósitos, órdenes, puente aéreo y taller salen del `AddDashboardText` de
  cada uno de esos paneles (su `DashboardText` lo envuelve); la del cuello de botella, de
  `ItemBundle.AddDescribeSingle`, que valida la cantidad como `Single`; la del combustible toma el
  primer tramo de cada texto sin `Split`, y la del parque usa `FleetSystem.AddPercent` y
  `AddComposition` (nuevas). Recorre sus listas por índice, y `ProductionPlanning.PerCycle` deja de
  crear su filtro en cada llamada. Con un ciclo de por medio pasa de 11,6 KB a 2,7 KB por refresco en
  la fase 3, y de 3,7 KB y 4,0 KB a 0,1 KB en la fase 4 y la campaña 2. El arnés lo comparó en cada
  ciclo con su versión anterior en 26 escenarios: 8.902.389 comparaciones, en las que lo mostrado
  cambió 672.010 veces, sin ninguna diferencia. Lo que quedaba en la fase 3 eran los resúmenes que
  el tablero toma de los paneles que refresca dentro, y ahora también se componen y conservan la
  cadena que dice lo mismo. El plano de fábrica compone el estado y la métrica de cada nodo, las
  cinco columnas de cada material y la ficha, cuyas filas reutiliza; guarda los títulos de escalón y
  la cuenta de reglas de su firma sin encajonarla de nuevo (`FactoryFlowModel.AddHours`). El
  combustible compone existencias, balance, autonomía, reserva, régimen, refinería, perímetro y
  salidas (`FuelSystem.AddHours`); el taller da su línea con `WorkshopModel.AddDashboardText`; el
  diagnóstico compone sus filas, sus recursos, sus tramos y sus resúmenes con los
  `DiagnosisText.Add…` nuevos (freno, freno con su parte, recurso, ritmo, cantidad, cuenta,
  porcentaje y líneas), y las plantas, su resumen y su progreso (`PlantsModel.AddHours`). El
  análisis de cuellos de botella ordena con un comparador fijo en vez de una lambda que cerraba
  sobre el grafo, y no ordena una lista de uno. La dirección ya solo componía en 1 refresco de 60.
  Con un ciclo de por medio el tablero pasa de 2,7 KB a 0,3 KB por refresco en la fase 3, y solo
  compone en 12 de 60; en la fase 4 y la campaña 2, de 0,1 KB a 0 B. Una prueba nueva encontró un
  fallo de la 0.0.24: el diagnóstico firmaba la decena de minutos del parte de radio vigente, pero
  escribe el minuto («HACE 27 MIN»), así que el texto podía ir hasta nueve minutos por detrás del de
  un panel recién creado. Ahora firma el minuto y recompone una vez por minuto mientras hay parte
  vigente; sus filas tienen firma propia y no recomponen por ello. El arnés frente a un panel recién
  creado encontró otro fallo, que ya estaba en la base: cada hito de una planta guardaba su nombre
  mientras no cambiara el nivel. Si al autorizar una línea anterior la tarjeta pasaba a otra planta
  con los mismos niveles de hito (10, 25, 50 y 100), seguía con los nombres de los hitos de la otra.
  Ahora el nombre es siempre el del hito. El arnés comparó en cada ciclo cada panel con su versión
  anterior en 26 escenarios: 8.902.389 comparaciones de cada uno, sin ninguna diferencia. Lo
  mostrado cambió 4.456.210 veces en el plano de fábrica, 672.010 en el tablero, 390.167 en el
  diagnóstico, 362.596 en las plantas, 290.232 en el combustible y 7.562 en el taller.

  Algunas firmas no anotaban la cifra tal como se escribe. `Math.Round` lleva los empates al par,
  y los formatos personalizados («0», «0.0», «#,0») redondean a 15 cifras significativas y luego
  alejándose del cero. Así, con 12,5 litros el texto pasaba a «13» y la firma seguía en 12, y el
  panel se quedaba con el texto de antes hasta que cambiaba otra cifra. Ahora la firma lee la
  cifra escrita (`TextComposer.Printed`, y `NumberFormatter.Printed` para los ritmos con prefijo).
  Lo corrige el combustible (litros, capacidad, crudo, depósito con su llenado, autonomía, consumo,
  sifonado y rendimiento del perímetro) y el taller, que firma además sus coberturas en días, el
  déficit y todos sus registros (antes la firma tenía tope). El diagnóstico firma con la cifra
  escrita las pérdidas y los ritmos, y además la cuenta de líneas críticas, la causa completa de
  cada fila y de cada recurso (raíz, hueco, artículo, prioridad, recomendación y gravedad), las
  líneas que nombra cada recurso y los tramos de la barra en su orden. Un tramo que baja del 2 %
  ya no sigue a la vista. Las plantas firmaban la décima de hora del progreso, que se escribe
  redondeada y quedaba atrás desde x,x5; ahora lo componen en cada refresco. La reforma en curso
  firmaba el minuto y escribe el porcentaje: ahora compone las dos cosas. El plano de fábrica
  compone el freno de cada material en vez de firmarlo redondeado, y firma el precalentamiento
  también en las líneas gastadas: un horno gastado que acababa de calentarse no decía su desgaste.
  El arnés encontró además tres fallos que ya estaban en la base. El taller anotaba el uso de cada
  activo sin el 1e-9 que suma el texto, y no anotaba ni el uso total ni si el activo ya tenía uso
  ni si alcanzaba el material: las horas podían ir una por detrás, sobre todo el total tras una
  revisión, y REVISAR no se habilitaba en el primer minuto de marcha. La clave de lo que falta para
  una reforma contaba como una unidad una falta tan pequeña que el texto no la escribe, así que la
  reforma podía no nombrar el kilo de latón que faltaba después. Y los huecos ocultos de la barra
  del diagnóstico conservaban el freno y el color del tramo que habían tenido. El arnés comparó cada
  siete ciclos los textos y estados de cada panel con los de uno recién creado, en 18 escenarios:
  785.002 comparaciones de cada uno. Antes de estos cambios, el diagnóstico difería en 428.041, las
  plantas en 107.372, el taller en 3.045, el combustible en 1.141 y el plano de fábrica en 97; ahora
  no difiere ninguno, como ya no difería el tablero.
- **Plano logístico** (`LogisticsMapModel`, con los paneles de rutas, convoyes, puente aéreo y
  salvamento que refresca dentro): sin cambios, el refresco pasa de 136 KB a 0 B. Recompone en el
  minuto, con cada orden y cuando cambian las existencias de Base Central (palés y material de
  obras) o las de un puesto o un depósito. Firma además las revisiones de la red, los convoyes, los
  vuelos, los puestos, los depósitos, las obras, el salvamento, la radio, el parque y las
  autorizaciones, y la reserva de gasóleo del parque. De cada incidencia firma si sigue a la vista
  (24 h) y sus minutos enteros, que es lo que escribe («HACE …», «SE RETIRA DEL PLANO EN …»). La
  edad continua de sus marcas y sus filas, que usa el dibujo, corre con cada ciclo y se pone al día
  sin recomponer. Las capas y la selección llevan un contador propio. El arnés hizo 807.142
  comparaciones en 16 escenarios (el plano, la red, el parque, los convoyes, las escoltas, los
  depósitos, las órdenes permanentes, el puente aéreo, el taller del parque, las obras, el
  salvamento, la radio y las fases 2 y 3), sin ninguna diferencia.
- **Panel de líneas** (`LinesModel`): en la fase 3, con 22 líneas, el refresco sin cambios pasa de
  134 KB a 0 B, y con un ciclo de por medio, de 136 KB a 2,4 KB. Las líneas cambian en cada ciclo,
  así que el panel firma el ciclo y las revisiones de lo que lee (líneas, existencias de Base
  Central, contadores, autorizaciones, plantas, diagnóstico y dirección de producción). Entre ciclos
  solo avanzan las barras. Cada texto de una ficha lleva además su propia firma (`TextKey`, nueva):
  los datos de los que sale. Solo se recompone cuando cambian, y el coste de la máquina siguiente se
  calcula una vez por número de máquinas. Lo mismo hacen las filas de la cola, las etiquetas de
  utillaje, las obras de línea y el resumen. Con un ciclo de por medio queda casi solo el
  diagnóstico de la última hora, que ya se componía una vez por análisis (cada minuto). Las firmas
  de texto no son puertas, así que olvidarlas no basta para comprobarlas: el arnés comparó el panel
  con uno recién creado y refrescado en el mismo ciclo. Hizo 814.459 comparaciones en 16 escenarios
  (líneas, fundición y refinería, calibre pesado, explosivos, red eléctrica, mantenimiento, colas,
  plantas, combustible, taller, diagnóstico, plan de fábrica, reciclaje de vainas, paletizado y las
  fases 2 y 3), sin ninguna diferencia. Con un dato quitado a propósito de una firma (lo entregado),
  la diferencia salió en el primer ciclo cerrado.
- **Órdenes permanentes, obras de vías y salvamento** (`RouteOrderModel`, `RoadWorksModel` y
  `SalvageModel`): en la fase 3, sin cambios, sus refrescos pasan de 57 KB, 30 KB y 38 KB a 0 B.
  Los paneles de la pestaña de logística comparten ahora una firma (`LogisticsSignature`, nueva):
  las revisiones de todos sus estados, las existencias de cada depósito de sector, puesto y depósito
  avanzado, las de Base Central, las autorizaciones y los contadores. Tres cosas cambian sin
  revisión por un método público y entran con su valor: el combustible, el chasis y los kilómetros
  de cada vehículo (la revisión del parque es estructural, y de ella depende la caché del manifiesto
  de convoyes) y la actividad enemiga de cada tramo (la revisión de la red rehace los planes de la simulación, y
  subirla cambiaría los resultados). Los sistemas de logística corren en el minuto; el muelle avanza en cada ciclo, así
  que no entra en esa firma y el panel que lo lea firmará el ciclo. Firmar de más solo hace
  recomponer antes. El plano usa también esta firma, y las órdenes añaden la orden en preparación
  (origen, destino, carga y disparo). El arnés hizo 807.142 comparaciones de cada uno de los tres
  paneles y del plano en los 16 escenarios de logística, sin ninguna diferencia.
- **Resto de la pestaña de logística** (`SupplyChainModel`, `RouteMapModel`, `FleetModel`,
  `ConvoyModel`, `DepotModel`, `AirliftModel`, `RepairModel` y `TransitRadioModel`): con la misma
  firma, en la fase 3 y sin cambios, sus refrescos pasan de 156 KB en total a 0 B (cadena 18 KB,
  red de rutas 24 KB, parque 20 KB, convoyes 20 KB, depósitos avanzados 18 KB, puente aéreo 13 KB,
  taller del parque 13 KB y radio de tránsito 28 KB). Del muelle solo leen las reglas de paletizado,
  que no cambian, y del combustible, la reserva del parque. El arnés hizo 807.142 comparaciones de
  cada uno de los ocho paneles en los 16 escenarios de logística, sin ninguna diferencia.
- **Recompensas, repliegue y contratos** (`HonoursModel`, `PrestigeModel` y `ContractModel`): en la
  fase 3 y sin cambios, sus refrescos pasan de 35 KB, 34 KB y 14 KB a 0 B. La junta de recompensas
  firma su estado, la guarnición, la retaguardia y los contadores de los hitos. La oficina de
  contratos firma su estado y Base Central, de donde salen las entregas. El estado del repliegue no
  lleva revisión, así que el panel firma los contadores de méritos y jornadas, los expedientes en
  archivo, el cuadro de veteranos y los datos de la solicitud, la hoja y el diario. El arnés
  comparó cada panel con uno recién creado 707.262 veces en 9 partidas (recompensas, repliegue,
  contratos, cuadro, moral, guarnición y las tres fases de campaña), sin ninguna diferencia.
- **Investigación y doctrina** (`ResearchModel`, `DoctrineModel`, `DoctrineTreeModel` y
  `DoctrineBoardModel`): comparten una firma (`Presentation.DoctrineSignature`, interna) con las
  revisiones de los cuatro estados, que se cruzan (el cuadro recomienda expedientes y normas, el
  árbol cuenta la bonificación del archivo). Firma también los contadores (las pruebas de cada
  expediente), Base Central (el archivo y el material), las autorizaciones, los expedientes que
  cuentan del archivo, el aprendizaje por la moral de la retaguardia y las salas de análisis. La
  forma que leen las vistas se guarda hasta que el panel recompone o se oculta. En la fase 3 y sin
  cambios, refresco y forma pasan de 30 KB, 18 KB, 28 KB y 22 KB a 0 B. El arnés comparó cada panel
  con uno recién creado 692.265 veces en 9 partidas (investigación, doctrina, árbol, cuadro,
  repliegue, cuadro de veteranos y las tres fases de campaña), sin ninguna diferencia.
- **Industria, red eléctrica, vainas, muelle y reloj** (`IndustryPanelModel`, `PlannerModel`,
  `WarehouseModel`, `PowerModel`, `RecyclingModel`, `DockModel` y `ClockModel`): estos paneles leen
  estados que avanzan en cada ciclo (los puestos manuales, la red, la recogida de vainas, los
  equipos del muelle, las existencias y sus flujos), así que firman también el ciclo. Cada uno añade
  lo que puede cambiar fuera de él: la industria, los contadores de su resumen; el planificador,
  Base Central, los contadores, las autorizaciones, las líneas, las plantas y la elección de
  producto y multiplicador; los almacenes, sus existencias y la notación; la red, su estado, Base,
  las líneas, las autorizaciones y el taller; la recogida de vainas, Base y los contadores; el
  muelle, la firma de logística, por el parque que nombra la expedición. Sin ciclo de por medio, en
  la fase 3, sus refrescos pasan de 13 KB (industria), 8 KB (planificador), 11 KB (almacenes), 5 KB
  (red), 3 KB (vainas) y 5 KB (muelle) a 0 B; con un ciclo de por medio siguen recomponiendo. Más
  tarde el planificador dejó de firmar el ciclo. Su plan solo lee, de los artículos que pide, lo
  proyectado: existencias, más lo que entregarán los ciclos en cola y los que esperan turno en el
  libro de cadenas, menos lo que retirarán los que aún no han empezado. Eso no se mueve cuando un
  puesto empieza o termina un ciclo. Al calcular un plan guarda lo proyectado de sus artículos, y
  firma si se movió, además del libro de cadenas, los modificadores, las autorizaciones y la
  elección; ya no firma Base entera, los contadores, las líneas ni las plantas, que el plan no lee.
  Compone sus textos en un `TextComposer`. Con un ciclo de por medio pasa de 8,4 KB a 0 B en la
  fase 3 y de 12,9 KB a 0 B en la fase 4 y la campaña 2: en esas medidas no recalcula ningún plan.
  El arnés lo comparó en cada ciclo con su versión anterior en 26 escenarios: 8.902.389
  comparaciones, en las que lo mostrado cambió 79.185 veces, sin ninguna diferencia. La red, las
  vainas y el muelle componen sus textos en un `TextComposer` y conservan la cadena si el texto no
  cambia. Las cifras salen de `NumberFormatter.AddFormat` y `AddPercent`, `PowerSystem.AddKw`,
  `CasingReturnSystem.AddCount`, `SetCasingReturnCommand.AddMinutes` y `DockManifest.AddTonnes`
  (nuevas), que escriben lo mismo que sus versiones con cadena, y el compositor escribe además un
  entero con formato y un texto en mayúsculas. El coste de cada obra de grupo lleva su `TextKey`.
  Con un ciclo de por medio, en la fase 3, pasan de 5,3 KB, 2,9 KB y 5,4 KB a menos de 0,1 KB: solo
  crean cadenas los refrescos en los que algún texto dice otra cosa (4, 6 y 6 de 60). El arnés
  comparó cada texto de los tres paneles con el que compone el código anterior, tras cada ciclo y
  antes de cada llamada al motor, en 27 escenarios: 9.229.981 veces por panel, sin ninguna
  diferencia. Los puestos y los almacenes componen igual sus textos: la salida de cada puesto, con
  `ItemBundle.AddDescribeScaled` (y `AddDescribe`), que escribe lo mismo que `Scale(f).Describe` sin
  crear el lote escalado, y deja fuera, como él, lo que no queda en positivo; la tasa de cada
  artículo, con `NumberFormatter.AddRate` y `TextComposer.UpperInvariant`, que pone en mayúsculas lo
  compuesto desde una posición; el aviso de depósito lleno, con `StorageLayout.AddFacilityBlockText`
  (nuevas). Recorren además sus listas por índice, sin el enumerador de la interfaz. Con un ciclo de
  por medio pasan de 12,7 KB y 11,2 KB a menos de 0,1 KB en la fase 3, de 12,6 KB y 5,3 KB en la
  fase 4 y de 13,9 KB y 5,2 KB en la campaña 2. El arnés comparó en cada ciclo los dos paneles con
  su versión anterior en 26 escenarios: 8.902.389 comparaciones de cada uno, en las que el texto
  cambió 3.469.744 veces en el de puestos y 2.492.999 en el de almacenes, sin ninguna diferencia. El
  reloj, que se refresca en cada fotograma, compone la hora solo al cambiar el minuto y el estado
  solo al cambiar la cadencia o la falla: dentro del minuto pasa de 200 B por fotograma a 0 B. La
  0.0.79 le dio una salida temprana con el segundo de campaña; el reloj la conserva, con su recuento
  de recomposiciones, pero firma el minuto, que es lo que muestra. Como estos paneles recomponen en
  cada ciclo, el arnés comparó también antes de cada llamada al motor, donde corre el código del
  escenario. Comparó cada panel con uno recién creado (o forzado, en los que llevan una revisión de
  estructura) 783.542 veces tras los ciclos y 471.111 antes de las llamadas, en 17 escenarios de
  industria y de las fases de campaña, sin ninguna diferencia. Con Base quitada a propósito de la
  firma de la red, la diferencia salió en el escenario de la red eléctrica, que vacía el gasóleo
  entre ciclos.
- **Base Central por artículo y contadores por clave** (`Stockpile.RevisionOf`, `StockReads` y
  `CounterReads`, nuevos): cada artículo de unas existencias guarda la revisión de su último cambio
  (cantidad, capacidad, límite o desperdicio). Una lectura abierta con `BeginReads` anota cada
  artículo que se consulta, por cualquier método (las instalaciones compartidas leen a sus vecinos
  con `Get`, así que el hueco de un artículo anota también los que comparten su depósito). Comprobar
  si hay una cantidad (`Has`, y con ella `CanAfford`) no anota el artículo, sino la comprobación: la
  mayor cantidad pedida que había y la menor que faltaba. Ese artículo solo cuenta como cambiado si
  alguna comprobación daría ahora otro resultado; si además se leyó su cantidad, cuenta cualquier
  cambio. Las tasas de flujo cambian al cerrar cada segundo de simulación, que es el minuto que ya
  firma la puerta. Las lecturas de contadores anotan cada clave con el valor que leyeron; quien los
  recorre todos (`Values` o `Count`) los lee todos. `ChangedSince` dice si cambió algo de lo leído.
  Las lecturas se anidan: lo que lee o comprueba un panel de dentro lo lee o comprueba también el de
  fuera, y si el de dentro no recompone, `Replay` pasa al de fuera lo que leyó la vez anterior, con
  las cotas de sus comprobaciones. Ni las revisiones de artículo ni las lecturas entran en la huella
  ni en el guardado, y la simulación no las consulta. La revisión de las existencias sube ahora
  también cuando se desperdicia algo sin que entre nada.
- **Vistas de existencias** (`StockView` y `Stockpile.View`, nuevos): una vista es lo único que un
  panel muestra de un artículo, en función de lo que hay de él y de dos parámetros. Hay tres
  comunes: los litros enteros (`Stockpile.Whole`), las unidades enteras que faltan de un coste
  (`BuildDepotCommand.Shortfall`, de la que sale «FALTAN …») y los litros enteros que cargaría una
  cisterna por encima de la reserva (`ConvoyPlanner.TankerLoad`). Los convoyes y el puente aéreo
  tienen además las suyas. Con cada una, el panel compone exactamente lo mismo que con la cuenta que
  sustituye. Una lectura abierta anota la vista con sus parámetros y lo que dio, no el artículo, y
  el artículo solo cuenta como cambiado si la vista daría ahora otro resultado, bit a bit. Las
  vistas se anidan y `Replay` las pasa con lo que dieron.
- Con ellas, las obras de vías, la radio de tránsito, los depósitos avanzados y el taller muestran
  «FALTAN …»; el parque, los litros enteros de gasóleo de Base Central, y los depósitos, si sale una
  cisterna. `UpgradeState.Evaluate` comprueba con `Has` si alcanza cada artículo de una obra y lee
  solo la cantidad de lo que falta: es la misma cuenta, y el panel de mando, que solo dice FALTA
  MATERIAL, no depende de cada litro. El panel de mando tampoco calcula el progreso de las
  autorizaciones ya concedidas, que muestra como CONCEDIDA, así que no lee sus contadores.
- Los convoyes leen así la carga de la próxima cisterna, los litros de «GASÓLEO PARA CISTERNAS» y,
  en el manifiesto, si sale cada fila, si falta y sus unidades enteras. Los litros salen de
  `TextComposer.PrintedWhole` (nuevo): el entero que escribe un número, leído sin crear la cadena.
  Solo la primera línea que falta lee lo que hay exacto, porque dice cuánto falta.
  `ManifestRow.Stock` guarda ahora las unidades enteras de «EN BASE», que son las que pone «TODO»
  (`ManifestAll`), y no la cantidad exacta, que ningún otro código leía. El puente aéreo lee de Base
  Central lo que lleva cada posición de bidones de gasóleo sin bajar la reserva, y no lo disponible.
- **Contadores con tope** (`CampaignCounters.UpTo`, nuevo): el contador, como mucho un tope. Una
  lectura abierta anota la clave, el tope y lo que dio, no el valor, y solo cuenta que dé otro
  resultado. Se anidan y `Replay` los pasa con lo que dieron. La investigación y la doctrina leen
  así sus pruebas, con tope en la cifra que pide cada expediente (`EvidenceUpTo`): lo que muestran,
  la barra y si alcanzan salen igual que con el contador entero, y con las pruebas reunidas no
  recomponen porque el contador siga subiendo. El parte de pruebas reunidas sigue con la cifra
  entera.
- La puerta declara Base y los contadores con `Watch`, y el panel compone dentro de `Record`. Así la
  firma cuenta solo lo leído. Los usan el frente, el personal y su moral, el panel de mando, el
  gabinete y los incidentes (que tenían su propia clave con la revisión de Base; el gabinete firma
  además las autorizaciones concedidas), las recompensas, el repliegue, los contratos, la firma de
  investigación y doctrina, y la de logística, con sus doce paneles (el muelle incluido) y el plano.
  Los paneles que firman el ciclo (industria, líneas, almacenes, red, vainas y tablero) recomponen
  en cada ciclo igualmente y siguen con las revisiones enteras. Si un panel
  recompusiera sin abrir la lectura, el refresco siguiente recompone.
- Medido en la fase 3 con un ciclo de por medio en cada uno de 60 refrescos, la suma de los paneles
  medidos pasa de 1.118 KB por refresco a 113 KB. El personal con su moral pasa de 105 KB a 10,5 KB,
  las órdenes permanentes de 56 KB a 5,6 KB, el salvamento de 37 KB a 3,7 KB, las recompensas de
  35 KB a 3,5 KB, el repliegue de 34 KB a 3,4 KB, los contratos de 14 KB a 1,4 KB, el frente de
  249 KB a 22 KB, el panel de mando de 102 KB a 8,8 KB, las obras de vías de 30 KB a 3,9 KB, la
  investigación de 30 KB a 3,0 KB, la radio de tránsito de 27 KB a 2,7 KB, el parque de 20 KB a
  2,7 KB, los convoyes de 20 KB a 2,6 KB, los depósitos avanzados de 18 KB a 2,4 KB y el puente
  aéreo de 13 KB a 1,3 KB: recomponen solo en el minuto, 6 u 8 veces de 60. Antes de las
  comprobaciones, las vistas y los topes recomponían en cada ciclo, porque los grupos electrógenos
  queman gasóleo: el frente solo comprueba si alcanza para fortificar y para salir de
  reconocimiento, el mando si alcanza para cada obra, la investigación cuenta el gasóleo quemado
  hasta lo que pide un expediente, el puente aéreo lee los bidones que caben y los demás muestran
  litros o unidades enteras. Lo que mide el panel de mando (mando, tablero de producción, gabinete,
  incidentes y Estado Mayor) pasa de 123 KB a 22 KB, la investigación y la doctrina de 98 KB a
  9,8 KB, la logística de 152 KB a 17 KB y el plano, que contiene los convoyes y el puente aéreo, de
  132 KB a 15 KB. El plano recompone 8 veces de 60: en el minuto y cuando una incidencia cumple un
  minuto más. Antes firmaba el ciclo mientras hubiera alguna incidencia reciente, porque su marca
  envejece, y recomponía en todos. El tablero de producción firma el ciclo, pero ya solo crea las
  cadenas que dicen otra cosa, también en los resúmenes de los paneles que refresca dentro: pasa
  de 11,6 KB a 0,3 KB; el planificador, que firma lo proyectado de
  lo que pide, de 8,4 KB a 0 B. En la fase 4 y en la
  campaña 2 Base no cambia en cada ciclo: las comprobaciones, las vistas y los topes apenas cambian
  sus cifras: el plano baja de 25 KB a 5,5 KB y de 29 KB a 5,8 KB, y la red, de 2,3 KB a 0 B en las
  dos, el frente separado baja de 23 KB a 18 KB y de 21 KB a 20 KB, y los puestos y los almacenes,
  de 18 KB a menos de 0,1 KB y de 19 KB a menos de 0,1 KB, el planificador, de 12,9 KB a 0 B en las
  dos, y el tablero, de 3,7 KB y 4,0 KB a 0 B, con lo que suman 76 KB y 82 KB.
- El arnés comparó, cada 7 ciclos y antes de cada llamada al motor, lo que dejó la puerta con lo que
  compone el mismo panel con la firma olvidada. Hizo, de cada panel, 1.060.271 comparaciones tras
  los ciclos y 656.330 antes de las llamadas en los 15 escenarios del frente y la moral; 1.372.816 y
  630.329 en los 20 de la retaguardia y el mando (retaguardia, moral, cuadro, veteranía, personal,
  recompensas, repliegue, contratos, mando, obras, autorizaciones, almacenes, Estado Mayor,
  gabinete, incidentes y las fases 1 a 5); 692.265 y 435.907 en los 9 de investigación y doctrina, y
  925.508 y 527.565 en los 18 de logística. Encontró una entrada que faltaba: el gabinete no firmaba
  las autorizaciones concedidas, de las que sale si una orden está autorizada. Su clave anterior
  tampoco las firmaba; la tapaba la revisión entera de Base, que en esos escenarios cambiaba a la
  vez. Ya está en la firma, y con ella no queda ninguna diferencia. Quitar a propósito una revisión
  de artículo, una anotación, la herencia de lo leído, un `Watch` o un `Record` hace fallar alguna
  prueba en 31 de 34 casos; los otros tres son defensas que ningún panel alcanza hoy. En las
  comprobaciones, quitar su anotación, una de sus dos cotas, su paso a las lecturas de fuera, su
  herencia en `Replay` o su limpieza al reabrir la lectura, o anotarlas como lectura del valor, hace
  fallar alguna prueba en 11 de 12 casos. El que queda es equivalente: saltarse la comprobación de
  un artículo que además se leyó por su valor no cambia nada, porque su revisión ya cuenta cualquier
  cambio. En las vistas, quitar su anotación, su recorrido, su comparación o sus parámetros, su paso
  a las lecturas de fuera o su herencia en `Replay`, su limpieza o su crecimiento, el margen de sus
  tres funciones o su uso en el parque, los depósitos, «FALTAN …», `Evaluate` y las autorizaciones
  concedidas hace fallar alguna prueba en 19 de 21 casos. Los otros dos son equivalentes: el mismo
  salto de lo leído por su valor, y la vista en `RepairOps.AddMissing`, que solo llama la
  simulación, sin ninguna lectura abierta. En los topes de contador, quitar su anotación, su paso a
  las lecturas de fuera, su recorrido o su comparación, su herencia en `Replay`, su limpieza o su
  crecimiento, anotarlos como lectura del valor, o leer el contador entero en la investigación o la
  doctrina, hace fallar alguna prueba en 14 de 16 casos. Los otros dos son el mismo salto de lo
  leído por su valor, que es equivalente, y el suelo de 1e-9 del tope, una defensa: ningún
  expediente pide menos. En los convoyes y el puente aéreo, leer por su valor la próxima cisterna,
  los litros escritos, las filas del manifiesto o los bidones, quitar de sus cuentas la reserva o lo
  ya cargado, leer los bidones disponibles en vez de los que se cargan, quitar a `PrintedWhole` el
  signo o la lectura de lo escrito, escribir la carga en vez de los litros, cambiar el margen de lo
  que falta o la fila de menos de una unidad, o leer entera la primera línea que falta, o mal las
  demás, hace fallar alguna prueba en los 17 casos. En el plano, quitar la puesta al día de la edad,
  firmar el ciclo en vez de los minutos enteros, no firmar los minutos enteros o si la incidencia
  sigue a la vista, redondear la edad de las marcas, o no poner al día las filas o las marcas hace
  fallar alguna prueba en 7 de 9 casos. Los otros dos no cambian nada: las incidencias retiradas son
  las más antiguas del registro y la puesta al día acaba antes de llegar a ellas, y la clave de
  pintado solo cambia con la edad cada dos horas, en un minuto entero, cuando el plano ya recompone.
  En la red, las vainas y el muelle, crear de nuevo la cadena de un texto en cada refresco, quitar
  la clave del coste o el aviso de sin gasóleo, o cambiar en las funciones nuevas un formato, el
  signo, el cambio de prefijo, el ajuste de la notación científica, los miles, el porcentaje
  inservible, los decimales, el margen de las cuentas o de los minutos, o las mayúsculas, hace fallar
  alguna prueba en los 29 casos.
  Repetido con las comprobaciones en los 62 escenarios, con las vistas en los 38 de la retaguardia,
  el mando y la logística, con los topes en los 9 de investigación y doctrina, con los convoyes y el
  puente aéreo en los 18 de logística, y con la edad de las incidencias del plano en esos mismos 18,
  el arnés hizo las mismas comparaciones y tampoco encontró ninguna diferencia.

**Revisados sin cambios**, porque solo asignan con hechos:
- el perímetro, con los partes de contacto y el parte de situación de dos veces al día. Lo que
  asigna sin dar parte son contactos a distancia sin bajas, que se anotan en su historial, y los
  trabajos de reparación que abren los zapadores;
- los avistamientos de la red de rutas, cada uno con su incidente en el plano, los cortes y el
  parte de cada 6 horas;
- la radio de tránsito, con sus partes de posición, paso, retraso y avisos;
- la jefatura de operaciones: lo que asigna sin parte son las propuestas que caducan, que se
  anotan en su diario;
- la integridad de sectores, que compone el texto de riesgo solo cuando cambia su clave;
- la guarnición (altas, llegadas y veteranía diaria), el diagnóstico de líneas (fichas de las
  líneas nuevas) y el reconocimiento (fija sus modificadores al cambiar el valor de la información);
- las líneas automáticas: los textos de estado pasan por su caché, y lo que se compone es la primera
  vez que cada línea ve un estado (lo que le falta, su tope, las máquinas cargadas);
- la mesa de movimientos, que rehace los planes de sus órdenes cuando la red cambia por un corte,
  una reparación, un avistamiento o una orden del mando;
- la cadena de suministro, cuyo motivo de estado solo crea la cadena al cambiar la autonomía, y la
  ocupación estratégica, que fija sus modificadores al cambiar el factor de un sector;
- el motivo de espera del taller por falta de material, que se rehace cuando cambian las
  existencias de Base (entra en la huella y en el guardado), y el vigía de almacenes, que solo
  asigna al cruzar un umbral de llenado;
- el apoyo de fuegos, la amenaza (picos y hordas), la moral (cada hora y cada día) y la telemetría;
- los contratos del Alto Mando y la jefatura de Estado Mayor de las versiones 0.0.69 y 0.0.70, que
  asignan con sus partes: los contratos nada sin parte, la jefatura 0,11 MB en toda la suite.

Lo que queda en las líneas de coste son hechos. En la hora medida de las colas (17 líneas), 47 de
los 60 minutos no asignan nada. Cada uno de los otros 13 tiene su hecho: un avistamiento con la
salida del parque, contactos del perímetro, una alerta, cambios de estado de líneas o una propuesta
de la jefatura de operaciones. Con el desgaste son 19 de 60. Fuera de los sistemas solo asignan las
órdenes que el operador del escenario da antes del minuto y el cronómetro de la propia medida.

**Memoria por ciclo** en las líneas de coste de la suite (B por ciclo, compilación Release), con un
cambio de al menos 5 B:

| Línea de coste | 0.0.95 | 0.0.96 |
|---|---|---|
| DE LA PARTIDA COMPLETA (INDUSTRIA, LOGÍSTICA, CADENA Y JEFATURA) | 182,9 | 40,2 |
| CON SALVAMENTO, 12 ÓRDENES PERMANENTES Y AMENAZA ×2 | 95,7 | 18,4 |
| CON OBRAS EN CURSO Y 12 ÓRDENES PERMANENTES | 92,9 | 18,0 |
| CON RED BÁSICA, 12 ÓRDENES PERMANENTES Y AMENAZA ×2 | 93,4 | 19,8 |
| CON TALLER AUTOMÁTICO Y 12 ÓRDENES PERMANENTES | 56,4 | 9,9 |
| CON LA SECCIÓN TÉCNICA | 50,6 | 8,8 |
| EN OFENSIVA GENERAL | 56,8 | 15,9 |
| CON MUNICIONAMIENTO | 53,5 | 16,0 |
| CON EL ESTADO DE LOS SECTORES | 53,6 | 17,5 |
| CON CONVOYES MIXTOS EN MARCHA | 62,6 | 27,0 |
| CON LA SECCIÓN DE RECONOCIMIENTO | 51,5 | 16,1 |
| CON RIESGO EN RUTA | 50,4 | 15,3 |
| CON LA GUARNICIÓN GESTIONADA Y AMENAZA ×2 | 51,9 | 17,2 |
| CON MORAL Y RANCHO | 41,3 | 7,7 |
| CON CONVOYES EN MARCHA | 45,7 | 12,9 |
| CON ESCOLTAS | 46,4 | 15,3 |
| CON SECTORES CAÍDOS Y RECAPTURAS | 45,7 | 15,9 |
| CON DEPÓSITO AVANZADO | 48,8 | 19,6 |
| CON EL CUADRO DE MANDO | 39,8 | 11,1 |
| DURANTE LA EVACUACIÓN TOTAL | 81,1 | 52,6 |
| CON EL ENLACE DEL ALTO MANDO | 42,7 | 16,1 |
| SIMULACIÓN DEL ESCENARIO `LogisticsMap` (24 H MEDIDAS) | 39,4 | 13,4 |
| CON LA FILIACIÓN Y AMENAZA ×2 | 40,1 | 14,5 |
| CON 11 LÍNEAS | 52,3 | 26,8 |
| CON MUELLE DE EXPEDICIÓN | 61,0 | 35,7 |
| CON LA JUNTA DE RECOMPENSAS | 35,0 | 9,9 |
| CON 17 LÍNEAS | 54,5 | 30,0 |
| CON EL MONITOR | 35,6 | 12,1 |
| CON 17 LÍNEAS CON DESGASTE | 55,4 | 32,0 |
| CON 17 LÍNEAS Y 3 COLAS | 50,8 | 27,8 |
| CON LA JEFATURA DE ESTADO MAYOR | 34,4 | 13,9 |
| CON 12 ÓRDENES PERMANENTES Y SEIS PUESTOS EN CONSUMO | 27,1 | 7,2 |
| CON EL PERÍMETRO FORTIFICADO Y AMENAZA ×2 | 32,8 | 13,5 |
| CON FATIGA Y ROTACIÓN AUTOMÁTICA | 24,0 | 5,5 |
| CON 18 LÍNEAS Y PROGRAMA DE RECICLAJE | 47,6 | 29,2 |
| CON EL GABINETE DEL MANDO | 30,6 | 13,0 |
| DE LA CAMPAÑA (JEFATURA) | 39,0 | 21,6 |
| CON RED DE RUTAS | 18,8 | 3,8 |
| CON EL TIEMPO DE COMBATE Y LA ORDEN POR TRC | 26,6 | 11,9 |
| CON SECTORES SOSTENIDOS | 24,5 | 9,9 |
| CON PARQUE MÓVIL | 24,6 | 10,6 |
| CON PUENTE AÉREO AUTOMÁTICO Y DOS PUESTOS AISLADOS | 20,9 | 7,0 |
| CON EL CENTRO DE OPERACIONES TÁCTICAS | 23,5 | 10,8 |
| CON LÍNEAS | 35,6 | 23,2 |
| CON LA CENTRAL DE FUEGOS Y EL PLAN AUTOMÁTICO | 23,7 | 12,8 |
| CON 17 LÍNEAS Y 3 FUENTES | 24,8 | 14,9 |
| CON EL CUADRO DE VETERANOS | 18,5 | 8,7 |
| CON ALERTAS ABIERTAS | 17,6 | 9,0 |
| `RearVeterancy` (ESTABLE) | 10,1 | 2,2 |
| CON 7 LÍNEAS | 21,6 | 15,6 |

Otras 4 líneas bajan entre 2,1 y 3,4 B; ninguna sube.

En el escenario de estrés de la 0.0.95 (diez horas de juego a x100, sin sondas), la simulación pasa
de 59–227 B por ciclo según la hora a 29–64, y la consola entera, de 6,7–18,3 KB por cuadro a
1,0–1,6; el refresco rápido (el reloj, la radio y las alertas) pasa de 1,0–8,0 KB a 0,3–0,5. El
parte de rendimiento del juego pasa de 1.188 a 251 KB/s asignados, y el pico de un cuadro, de 271 a
42 KB. La memoria retenida tras recolección sube algo, por los búferes, las filas y los planes que
guardan los paneles para no rehacerlos: el máximo de la segunda mitad pasa de 5.899 a 6.511 KB, sin
deriva (vigilancia estable).

En `RoadWorks`, medido por subsistema sobre la 0.0.58, la mesa de movimientos pasa de 25 a 8 B por
ciclo, la red de radio de 26 a 4 y los convoyes de 12 a 9.

**Ajustes de escenarios:**
- `RoadWorks` recupera su presupuesto de asignaciones de 96 B por ciclo (desde la 0.0.50 era de
  128 B).
- El escenario `Fuel` sigue con un suscriptor propio las entregas de cada línea, y ese suscriptor
  corre dentro del ciclo medido. Para buscar la línea de la refinería usaba una lambda sobre la
  receta, y C# creaba el cierre al entrar en el suscriptor, en cada entrega de cualquier línea
  (24 B). Ahora busca con un bucle (`LineWith`), que encuentra la misma línea. La línea de coste
  del escenario mide ya solo la simulación: pasa de 45,4 B por ciclo en la 0.0.95 a 21,7. No
  entra en la tabla de arriba porque no lleva nombre («COSTE: … CON 21 LÍNEAS»).

**Pruebas:** 1507/1507, de ellas 271 nuevas:
- el motivo de espera de una orden se conserva en los reintentos sin volver a componerse;
- el cupo de palés se escribe en una tabla reutilizada;
- la búsqueda de seguimiento sin clave coincide con la búsqueda por clave;
- el motivo del estado logístico conserva su cadena mientras no cambia, y su texto coincide con la
  concatenación de siempre;
- `AddDays` y `AddWeakText` dan el mismo texto que `Days` y `WeakText` (barrido de valores, límites
  de redondeo, infinitos y NaN);
- tres de `TextComposer`: números idénticos a `ToString`, misma cadena si no cambia, crecimiento del
  búfer;
- el registro de modificadores suma en el orden ordinal de las fuentes tras cada alta, sustitución
  y baja (valores en los que el orden cambia el resultado), y reaplicar lo mismo conserva la fuente
  guardada;
- las claves de capacidad de almacenamiento son la misma cadena en cada llamada y el texto de siempre;
- `Needs` y `Covers` deciden igual que el plan y `CanAfford` en un barrido de chasis, revisiones y
  existencias, y `AddMissing` da el mismo texto que `Missing`;
- los motivos de espera del taller conservan su cadena mientras no cambian;
- `Connected` y `Plan`, alternados para todo par de nodos y sin cada ruta, dan lo mismo que un
  recorrido independiente, con la red entera y con rutas cerradas;
- el texto «FALTA …» vuelve a ser la misma cadena al repetirse lo que falta y tras invalidar los
  textos, y al cambiar de receta nombra las entradas de la nueva;
- `Estimate` da exactamente las horas, el riesgo, los km y el acceso de `Plan` para restos en cada
  ruta y posición, con la red entera, con cortes, firme dañado y otra marcha, y con desvíos por
  riesgo en los que el camino más rápido y el más seguro se separan;
- la clave de una línea es la misma cadena en cada lectura, con su forma de siempre;
- la cola de repostaje queda en el mismo orden que con `List.Sort`, con tres vehículos empatados
  exactamente al 62,5 % de depósito (solo desempata el número de unidad) y sin empates;
- el parte periódico del taller nombra las unidades fuera de servicio, y no se da sin nada que contar;
- el frente conserva sus textos (la misma cadena) sin ciclo ni orden de por medio, y recompone con la
  selección, las existencias de Base, una orden ejecutada entre minutos y el minuto;
- el frente sigue el depósito de un sector cambiado fuera del minuto;
- el personal y la moral conservan sus textos y sus formas sin ciclo ni orden de por medio, rehacen la
  forma al recomponer y siguen las raciones de Base y una orden ejecutada entre minutos;
- el cuadro de veteranos conserva sus textos, su forma sigue el aviso de la vista y recompone con una
  orden;
- el panel de mando conserva sus textos sin ciclo ni orden de por medio, y sigue un contador de
  campaña, las existencias de Base y el minuto;
- los contadores de campaña cuentan cada escritura, salvo un récord que no se bate;
- el tablero de producción conserva sus textos entre ciclos y sigue las existencias de Base;
- el plano conserva sus textos sin ciclo ni orden de por medio, y entre minutos también la hora y el
  título de una incidencia, cuya edad corre; recompone con las capas, la selección y las existencias
  de Base;
- el panel de líneas conserva sus textos sin ciclo de por medio. Con un ciclo, el texto cuyos datos
  no cambiaron sigue siendo la misma cadena. Sigue las existencias de Base, una máquina más, lo
  entregado al cerrar un ciclo y un contador escrito fuera de un ciclo;
- las órdenes permanentes conservan sus textos sin ciclo ni orden de por medio, y siguen las
  existencias de un puesto, un contador escrito fuera del minuto y cada elección de la orden en
  preparación por separado;
- las obras de vías conservan sus textos y siguen el material de Base Central;
- el salvamento conserva sus textos entre minutos y sigue el minuto;
- el parque conserva sus textos, y sigue el combustible de un vehículo gastado sin revisión y el
  material de Base Central;
- los convoyes conservan sus textos y siguen los palés en muelle;
- el taller del parque conserva sus textos y sigue el desgaste de un chasis sin revisión;
- la red de rutas conserva sus textos y sigue la actividad enemiga de un tramo sin revisión;
- la cadena logística conserva sus textos y despliega la jefatura al autorizarla fuera del minuto;
- la junta de recompensas conserva sus textos y sigue el contador de un hito;
- el panel del repliegue conserva sus textos y sigue los expedientes en archivo, y, restaurados
  fuera de un ciclo, el punto culminante, el máximo de la campaña, su hora y lo que la junta de
  recompensas ingresará al repliegue;
- la oficina de contratos conserva sus textos y sigue el combustible de Base Central en una entrega;
- la sección de investigación conserva sus textos y su forma, sigue las pruebas y el material, y
  rehace la forma al abrir un expediente;
- la oficina de doctrina se abre con la autorización concedida fuera del minuto, conserva sus
  textos y su forma, sigue las pruebas y rehace la forma al codificar;
- la Junta del árbol conserva sus textos y su forma, sigue el archivo y rehace la forma al adoptar
  una norma;
- el cuadro de indicadores conserva sus textos y su forma entre minutos, recompone con el minuto y
  rehace la forma al anotar un cambio;
- la industria, el planificador y los almacenes conservan sus textos sin ciclo ni elección de por
  medio, y siguen un contador, las existencias de Base, la notación, el producto y el multiplicador
  del plan, y el avance de un puesto dentro del minuto;
- el reloj conserva la hora y el estado dentro del minuto y cambia de hora con el minuto;
- el reloj anuncia una falla que llega con la partida en pausa, aunque la cadencia no cambie;
- cada artículo guarda la revisión de su último cambio: salida, capacidad, límite, cantidad fijada y
  desperdicio (también si no entra nada), sin tocar la de los demás; fijar lo mismo no cuenta, y
  restaurar cambia todos;
- una lectura de existencias anota cada artículo consultado por cualquiera de los quince métodos que
  leen un valor, y solo cuenta lo leído y en las mismas existencias; `Has` y `CanAfford` anotan la
  comprobación;
- una comprobación anota la mayor cantidad que había y la menor que faltaba, y solo cuenta cuando su
  respuesta cambia (no la capacidad ni una cantidad que no la cambia); si además se lee la cantidad,
  cuenta cualquier cambio; un coste deja de comprobar tras lo primero que falta, y una cantidad que no
  es un número cuenta como leída;
- las comprobaciones se anidan, y `Replay` las pasa al de fuera con sus cotas;
- una vista anota el artículo, su función y sus parámetros con lo que dio, una sola vez, y solo
  cuenta cuando da otro resultado (no la capacidad, ni volver a dar lo mismo); si además se lee la
  cantidad, cuenta cualquier cambio; se anidan, y `Replay` las pasa con lo que dieron;
- una lectura con tope anota la clave, el tope y lo que dio, una vez por tope, y solo cuenta cuando
  da otro resultado (no por encima del tope); si además se lee el valor, cuenta cualquier cambio; se
  anidan, y `Replay` pasa los topes con lo que dieron;
- la investigación y la doctrina muestran con el tope lo mismo que con el contador entero en un
  barrido alrededor de la cifra de cada expediente, y no recomponen por pruebas que pasan de lo
  pedido;
- «FALTAN …» da lo mismo que la cuenta de antes en un barrido con los límites del margen, y la carga
  de una cisterna compuesta con su vista, lo mismo que con lo disponible sobre la reserva;
- las lecturas anidadas anotan en las dos, se cierran en orden inverso, y `Replay` pasa al de fuera
  lo que leyó el de dentro;
- el hueco de un artículo en un depósito compartido anota a sus vecinos, y un vecino que cambia cuenta;
- una lectura de contadores anota cada clave con su valor (también una que no existe) y solo cuenta
  un valor distinto; recorrerlos todos cuenta cualquier escritura;
- las lecturas de contadores se anidan y `Replay` pasa sus claves al de fuera;
- el personal y la moral no recomponen con el gasóleo ni con su contador, ni el frente mientras el
  gasóleo alcance para sus costes; cuando deja de alcanzar, el frente muestra lo que falta y desde
  entonces cuenta cada litro; no recompone con el latón, y las raciones siguen contando;
- el parque muestra los litros enteros de Base y no recompone mientras son los mismos, los depósitos
  no recomponen por el gasóleo que sobra por encima de una cisterna, y el panel de mando no recompone
  por el material que sigue alcanzando para una obra ni por los contadores de una autorización
  concedida;
- el entero que escribe un número (`PrintedWhole`) se escribe igual que el número y es, bit a bit,
  el que se lee de su texto, en un barrido con medios, negativos, infinitos y NaN;
- los convoyes no recomponen mientras no cambian los litros escritos sobre la reserva ni las
  unidades enteras de «EN BASE», y en un barrido muestran lo mismo que con la cuenta exacta;
- el manifiesto no muestra, como antes, una fila con menos de una unidad, muestra unidades enteras,
  «TODO» pone las mismas, una línea falta con el margen de siempre, y la primera que falta dice
  cuánto con lo que hay exacto;
- el puente aéreo no recompone mientras caben los mismos bidones sobre la reserva, y en un barrido
  carga y muestra lo mismo que con lo disponible;
- el plano pone al día en cada ciclo la edad de sus marcas y sus filas, la misma que la de uno
  recién compuesto, y recompone solo con el minuto o cuando una incidencia cumple un minuto más: 6
  veces en tres minutos. Con una incidencia seleccionada dice lo mismo que uno recién compuesto, y
  retira la incidencia que pasa de 24 h a mitad de minuto, en el mismo ciclo;
- las cifras compuestas de la red, las vainas y el muelle (`AddFormat`, `AddPercent`, `AddKw`,
  `AddCount`, `AddMinutes`, `AddTonnes`, el entero con formato y las mayúsculas) dicen lo mismo que
  sus versiones con cadena (barrido de valores, límites de redondeo y de prefijo, negativos,
  infinitos y NaN);
- la red, las vainas y el muelle dicen en cada ciclo lo mismo que un panel recién creado y que la
  concatenación de siempre, y el texto que no cambia sigue siendo la misma cadena, también el de un
  grupo en el taller;
- la pestaña PERSONAL con su moral dice minuto a minuto lo mismo que una recién creada y que la
  concatenación de siempre durante cuatro días con instrucción, peticiones, traslados, bajas,
  reconversiones, una petición cancelada, la cámara sin raciones, un sector con la moral tocada que
  se queda sin escuadras y un repliegue general, y sigue igual al pasar a otras
  partidas (con otros efectos de un oficio, sin veteranía y de vuelta a la primera); lo que no
  cambia sigue siendo la misma cadena. Las raciones, los días, las
  horas, las plantillas, los puntos con signo y los factores compuestos dicen lo mismo que sus
  versiones con cadena (barrido de valores y de minutos, pesos iguales y más factores de los que
  caben);
- el salvamento dice minuto a minuto lo mismo que uno recién creado y que la concatenación de
  siempre, con el itinerario compuesto, durante doce horas con tres equipos: salidas, una trampa
  localizada y otra que estalla, cortes con un equipo en camino y en la ruta de los restos, ataques,
  saqueo, restos sin origen o sin nada aprovechable, las tres políticas, un repliegue y bajas de
  restos; se reconstruye justo cuando cambian los restos o los equipos, y lo que no cambia sigue
  siendo la misma cadena. Las toneladas, los km, las horas, el riesgo, las etiquetas de ruta y las
  cantidades de cada artículo compuestas dicen lo mismo que sus versiones con cadena (barrido de
  valores, también con una unidad que es el principio del nombre sin el espacio);
- los convoyes dicen minuto a minuto lo mismo que un panel recién creado y que la concatenación de
  siempre durante más de 1000 refrescos: se forma el parque, se construyen la escolta, dos cisternas
  y el depósito norte, manifiestos que caben, con faltas y que no caben (con una cisterna sin
  carga), las tres políticas de escolta, emboscadas hasta dejar la escolta sin munición, averías con
  repuestos y a remolque, un tramo cortado, un convoy retenido sin ruta, un transbordo al depósito,
  el traslado y el repliegue de un camión, un convoy desde el depósito y la flota de carga agotada;
  lo que no cambia sigue siendo la misma cadena (más de veinte textos conservados por cada uno que
  cambia). La marcha y el riesgo de los puestos solo se comparan con la
  concatenación de siempre, porque el panel guarda sus itinerarios mientras no cambia la red;
- los litros, las cuentas, las horas, la política de escolta y el motivo por el que no cabe un
  manifiesto compuestos dicen lo mismo que sus versiones con cadena (barrido de valores, límites de
  redondeo, NaN, infinitos y negativos; cada artículo del catálogo en cantidades que no caben por
  peso, por posiciones, por no ser carga de convoy o por no ser enteras). El itinerario compuesto y
  el riesgo de vuelta dicen lo mismo que el plan entre cada par de nodos, con los tres criterios y
  con la mitad de las rutas cerradas;
- las escoltas listas en una lista reutilizada son las mismas y en el mismo orden que con
  `List.Sort`, con distintos alcances, factores y destinos, también cuando una escolta vuelve con
  menos munición y pasa detrás de la de número mayor; el panel las nombra en ese orden;
- el panel MANDO dice en 842 refrescos lo mismo que la concatenación de siempre y que un panel
  recién creado, también dentro del minuto: se conceden una a una las autorizaciones, las
  existencias rondan el coste de cada obra (también dentro del margen de redondeo), se compran 43
  obras y una llega al máximo; lo que no cambia sigue siendo la misma cadena (86 textos conservados
  por cada uno que cambia). Llevado a otra partida, de un catálogo con otros nombres y umbrales,
  dice lo mismo que uno recién creado;
- `UpgradeState.Check` da el estado y el nivel de `Evaluate`, y el detalle y el coste compuestos
  dicen lo mismo que los suyos, sin y con autorizaciones, cada obra en varios niveles, sus obras
  previas por debajo y a su nivel, y cada entrada del coste por debajo, dentro del margen, justo y
  por encima. Las pruebas del panel que miraban si recomponía por la cadena miran ahora
  `Compositions`, y una más comprueba que una obra que sigue sin alcanzar no recompone con menos
  material aún;
- `PlanInto` da el itinerario de `Plan` y sus km, horas y riesgo bit a bit, entre cada par de nodos
  y con los tres criterios, con cortes, firme dañado, avistamientos y rutas cerradas, en las listas
  que se le dan;
- el mapa de rutas dice lo mismo que las concatenaciones de la 0.0.86 con la red abierta, cortada,
  dañada y cerrada, con zapadores trabajando, en cola y con prioridad, de día y de noche, con una
  sola vía secundaria sin abrir y con todas abiertas (y sus atajos), y marca las mismas rutas en el
  itinerario de algún sector, en 45 recomposiciones; lo que no cambia conserva su cadena (9 textos
  conservados por cada uno que cambia);
- la hora, el sello, la duración, el porcentaje, la etiqueta y los efectos del tiempo, y la hora y
  los km de la radio de tránsito compuestos dicen lo mismo que sus versiones con cadena (barrido de
  valores, límites de redondeo, negativos, minutos muy grandes, cada estadística del catálogo y
  alguna desconocida), también detrás de otro texto;
- el plano dice lo mismo que las concatenaciones de la 0.0.86 en 2.592 comprobaciones durante dos
  días de sostenimiento (cajas, palés y gasóleo para cada sector, vuelos, dos obras de vías, el depósito norte en obra y
  operativo, un corte, un daño, lluvia con previsión de tormenta y la tormenta, y PN aislado por el
  mando), con la red, los puestos, el tiempo y su historial, los convoyes sin enlace, la radio, las
  incidencias, la situación y la ficha de cada nodo, ruta e incidencia. También con lo que esos dos
  días no traen: una ruta saturada y otra densa a la vez, un convoy sin enlace de una partida que no
  guardaba desde cuándo, un historial del tiempo más corto, un depósito con más convoyes recibidos
  que despachados y puestos sin consumo (autonomía infinita);
- el plano dice, con cada selección posible (3.907 en esos dos días), lo mismo que uno recién creado
  y que uno que recompone en cada refresco; lo que dice lo mismo sigue siendo la misma cadena, también
  con la capa de amenaza apagada un rato (1.208 cadenas conservadas por cada una que se renueva), y
  lo que se renueva es solo lo que toma de otros paneles. Las pruebas
  del plano y del mapa de rutas que miraban si recomponía por la cadena miran ahora `Compositions`,
  y la de la edad de las incidencias comprueba además que, con la capa de amenaza apagada, la fila
  conserva su título al recomponer;
- el panel de órdenes permanentes dice lo mismo que las concatenaciones de la 0.0.88 durante dos
  días con doce órdenes: palés por existencias con límite de riesgo, solo de día y dos convoyes en
  marcha, gasóleo por intervalo con una cisterna, gasóleo desde el depósito norte con escolta, palés
  al depósito suspendidos y palés por tiempo de combate; con el consumo al 50 %, a cero y de vuelta,
  PN sin cajas de 7.62MM, AD sin existencias y con consumo desatendido, el tope de órdenes y cada
  orden en preparación posible cada pocas horas. Dice en cada comprobación lo mismo que un panel recién
  creado, lo que dice lo mismo sigue siendo la misma cadena y, sin ciclo de por medio, no recompone;
  sin autorizar, la cuenta de servicios cumplidos no pasa del requisito;
- en 24 estados restaurados de cinco órdenes (cada motivo de espera, convoyes en camino, último
  convoy, disparos, mínimos, riesgos, servicios, tiempo de combate sin seguimiento o sin límite, un
  despacho en el minuto 0 y una sola orden activa), el disparo, las condiciones, el motivo de espera
  y el sujeto compuestos dicen lo mismo que sus versiones con cadena, también detrás de otro texto, y
  el panel, lo mismo que la concatenación de siempre; las horas, los porcentajes, el consumo diario
  de cada puesto con varios factores y las cantidades de cada línea en los límites del redondeo, lo
  mismo que con cadena;
- el panel de honores dice lo mismo que las concatenaciones de la 0.0.88 sin campaña empezada, con
  nueve propuestas y un maestro de retaguardia, propuestas reservadas, dos concesiones en el acto, un
  grado de hito cumplido a la espera del repliegue y otro justo en su cifra, la junta, la reserva
  levantada sin cupo, y en la campaña 2 con un grado ganado en ella y más jornadas que las que pide
  la mención; y en 20 estados restaurados con cada destino de los condecorados (en servicio, muerto
  en combate, evacuado y baja, también en el minuto 0), condecorados que ya no figuran en la
  guarnición y uno de la reserva, sin escuadra, el libro y el diario, grados y menciones de los hitos
  en cada punto y catorce propuestas de más, entre ellas de retaguardia de quien no está en la
  guarnición. Dice en cada comprobación lo mismo que un panel recién creado, lo que dice lo mismo
  sigue siendo la misma cadena, lo que cambia lo cuenta al recomponer y, sin ciclo de por medio, no
  recompone. Las cifras, los números romanos y las fechas compuestos dicen lo mismo que con cadena;
- el panel del repliegue dice lo mismo que las concatenaciones de la 0.0.88 sin empezar, con una
  solicitud restaurada antes de cerrar ninguna jornada, con una jornada y un infectado que puntúa
  «+0», con un expediente, con la valoración bajo el mínimo, en su primer máximo, autorizado, con un
  criterio del Alto Mando con decimales y un pelo menos de tres expedientes en archivo, con lo que
  ingresan los hitos, con un solo veterano del frente y un solo maestro en condiciones de pasar, con
  la solicitud cursada, sin la valoración, con una hora justa y con menos de una hora de plazo y con
  el plazo vencido; y en 16 estados restaurados con el punto culminante rebasado o no, campañas
  cerradas con y sin mérito principal (también uno que el catálogo ya no tiene, uno a cero y dos
  empatados), solicitudes y diarios de varias longitudes. En cada comprobación, el motivo compuesto
  por el que no se puede solicitar o confirmar, en seis minutos distintos, los rótulos de los
  ingresos y la bonificación de varios expedientes dicen lo mismo que con cadena, y el panel, lo
  mismo que uno recién creado, y lo que cambia lo cuenta al recomponer. La hora de campaña, las
  cifras, los rótulos de lo que ingresan otros servicios (ninguno, uno o varios) y la descripción de
  cada efecto (cada clase, cinco cifras y once valores) compuestos dicen lo mismo que con cadena;
- el recuento de los que pasarían con el cuadro de veteranos da lo mismo que los seleccionados de la
  propuesta en 48 estados restaurados, con experiencias justo en el mínimo, un pelo por debajo dentro
  de la tolerancia y por debajo, plazas de más y de menos, oficios repetidos, designados y un solo
  maestro dentro de la tolerancia. En esos estados, la propuesta con reserva da los mismos candidatos
  que la de siempre, con el nombre y el destino de siempre, y sin cambios reutiliza los mismos
  candidatos y sus cadenas; el motivo compuesto por el que no se puede designar dice lo mismo que con cadena, detrás de
  otro texto, para cada hombre de la guarnición y de la plantilla y para uno que no figura, con cada
  negativa;
- cuando un hombre deja de alcanzar el mínimo, vuelve a alcanzarlo o entra otro, los demás conservan
  en la propuesta con reserva su candidato y la cadena de su destino, y solo se crea un candidato
  cuando no queda ninguno libre;
- el panel del cuadro de veteranos dice lo mismo que las concatenaciones de la 0.0.88 sin empezar, en
  el primer minuto, con un designado fuera de plaza, con las plazas del frente designadas, con un
  maestro designado y su oficio cubierto, y en la campaña 2; y en 20 estados restaurados con cada
  suerte de los del cuadro (en servicio, caído con y sin lugar, evacuado y baja), hombres del cuadro
  que ya no figuran en la guarnición ni en la plantilla, heridos con su escuadra y en la reserva,
  personal lesionado y en instrucción, experiencias en el medio de una décima, más candidatos que
  filas, relevos, incorporados en singular y en plural, caídos con y sin lugar y más partes que el
  diario, y un minuto después del último. Dice en cada comprobación lo mismo que un panel recién
  creado, lo que dice lo mismo sigue siendo la misma cadena, también cuando cambia cuántas filas hay,
  lo que cambia lo cuenta al recomponer y, sin ciclo de por medio, no recompone;
- al recomponer minuto a minuto, en la primera campaña y en la segunda, el panel del cuadro no asigna
  memoria en ninguno de los refrescos en que no cambia nada de lo que dice;
- con dos plazas por oficio en la retaguardia (catálogo de prueba), la regla, la propuesta y el
  motivo compuesto de un oficio ya cubierto dicen lo mismo que siempre;
- el panel de investigación dice lo mismo que las concatenaciones de siempre y que un panel recién
  creado, conserva la cadena de lo que no cambia, cuenta lo que recompone y no recompone sin ciclo
  de por medio. Pasa por cada situación de un expediente y cada motivo por el que no se abre: antes
  de constituirse la sección, con uno y con varios expedientes disponibles (también con pruebas que
  suben sin cambiar lo disponible), en estudio, en cola y priorizados, sin ritmo, a días de cerrar,
  con un solo analista, cerrados con sus medidas, anulados, sin material, con la cola llena y con el
  parte diario; y en 20 estados restaurados con expedientes cerrados, abiertos con y sin avance
  (también avances que por cien quedan un pelo por debajo del entero) y anunciados, colas en otro
  orden y con más expedientes que plazas, partes y diarios, totales con decimales, pruebas a medias,
  exactas y de sobra, y sin material;
- al recomponer sin que cambie lo que dice, con pruebas que suben sin cambiar su cifra y minuto a
  minuto con expedientes en estudio y en cola, el panel de investigación no asigna memoria;
- el ritmo del panel de investigación dice lo mismo que siempre con una moral de la retaguardia que
  enseña con dos decimales (catálogo de prueba), con salas de análisis y con velocidades de estudio
  con decimales, que el texto redondea al entero (al par en el medio justo); y un expediente sin
  material lo dice en su coste;
- las versiones compuestas de `Number`, `Hours`, los requisitos sin cerrar y el motivo por el que no
  se abre un expediente dicen lo mismo que con cadena, también detrás de otro texto y con más
  expedientes abiertos que plazas en la cola, y el título del expediente es siempre la misma cadena;
- los nombres de las estadísticas de línea dicen lo mismo que la concatenación de siempre para cada
  familia y cada clase, son siempre la misma cadena y no asignan memoria; lo que no es una
  estadística de línea sigue cayendo en su nombre en mayúsculas;
- el panel de obras de vías dice en cada paso lo mismo que las concatenaciones de siempre, conserva
  la cadena de lo que no cambia y recalcula los puntos únicos de fallo solo cuando cambia algún tramo
  transitable. Pasa por cada situación de una obra: sin autorizar, sin material, disponible,
  pendiente de otra, sin autorización propia, con la cola llena, priorizada, en reconocimiento y en
  obra, esperando sección, con la ruta cortada, en repliegue tras un ataque, terminada, cancelada y un
  afirmado que cambia el firme de su ruta. Pasa también por la red sin puntos únicos de fallo, con
  uno, con dos y de nuevo sin ellos, con un puesto sin ruta que una obra reconectaría y con obras que
  acortan varios itinerarios; por el impacto que los cubre y el de los puestos de control, también en
  el itinerario de dos puestos; por un
  ritmo de obra con decimales; y por una marcha de la red que cambia sin revisión de la red ni de las
  obras, con la que el impacto se recalcula igual;
- sin que cambie lo que dice, el panel de obras de vías no asigna memoria, ni al recomponer con
  material de Base Central que sube y baja sin cambiar lo que falta ni en los minutos sin obras en
  marcha;
- las versiones compuestas de la situación de una obra, del motivo por el que no se ordena y de su
  efecto dicen lo mismo que con cadena, también detrás de otro texto, en cada situación de la campaña
  y para cada clase de obra;
- el panel de líneas dice en cada refresco de las pruebas de líneas, colas, mantenimiento, calibre
  pesado, explosivos, plantas, red eléctrica, diagnóstico y dirección de producción lo mismo que las
  concatenaciones de siempre, y la causa raíz y la recomendación compuestas de cada diagnóstico que
  aparece en ellas (y en cada paso de las de diagnóstico) dicen lo mismo que con cadena, también
  detrás de otro texto. Una prueba más lleva ocho líneas por 91 situaciones en 1.973 pasos: línea
  por construir sin autorizar, sin material, posible y con la nave completa; a plena carga,
  esperando material (faltan uno o varios artículos, o ninguno), con la salida llena, en su tope y
  en el permanente, precalentando, sin energía con el ciclo congelado, parada con el ciclo en pausa,
  en mantenimiento ordenado, automático y por orden, aplazado por falta de repuestos, averiada y en
  reparación, en cambio de utillaje, en reforma de su planta (con minutos a medias) y detenida por
  seguridad con uno y con varios accidentes; con rechazos en el banco, merma, cadencia reducida por
  desgaste, cada prioridad eléctrica, una cola con lote, existencias y continua (montando, en curso,
  bloqueada, lista, con uno y con varios cambios y un lote cumplido), un régimen permanente con
  etiqueta propia o recortada, y diagnósticos con y sin freno, cuello de botella y cada causa y
  remedio que se dan. En 284.372 comprobaciones, lo que no cambia sigue siendo la misma cadena (37
  conservadas por cada una que se renueva);
- la causa raíz y la recomendación compuestas dicen lo mismo que con cadena con una línea retenida
  por su tope (elevarlo), con un utillaje pendiente de autorización y con un material que solo llega
  por entregas (montar otro), y cuando ni la ampliación, ni otra línea, ni la obra del depósito caben
  en almacén;
- con cinco líneas en marcha y una cola, el panel de líneas recompone en cada ciclo y no asigna
  memoria en ninguno en que no cambie lo que dice (459 de 600);
- el panel de depósitos avanzados dice en cada comprobación lo mismo que un panel recién creado y que
  la concatenación de siempre, en 1.413 comprobaciones por 73 situaciones de tres depósitos: sin
  autorizar, sin material, con la obra posible, en obra y operativos; con ruta desde Base Central y
  sin ella, y puestos sin ruta; riesgo bajo y alto, con la escolta del depósito por política y sin
  ella; guarnición con uno y con varios listos, en traslado, completa, con dos del mismo tipo, sin
  gasóleo, sin munición y con las dos alertas; uno y varios convoyes recibidos y expedidos, una y
  varias cajas a las escoltas, repuestos en un puesto, uno y dos depósitos operativos; y cada motivo
  del tronco de palés, de la cisterna, de destacar y replegar cada clase y de los palés y el gasóleo
  a cada puesto, con doce convoyes en marcha. Lo que no cambia sigue siendo la misma cadena (24
  conservadas por cada una que se renueva). La prueba del panel de depósitos compara también cada
  paso con uno recién creado y con la concatenación de siempre;
- el panel de depósitos recompone 200 veces seguidas sin asignar memoria cuando lo que dice no
  cambia;
- el panel del parque móvil dice en cada comprobación lo mismo que un panel recién creado y que la
  concatenación de siempre, en 2.162 comprobaciones por 34 situaciones: oculto, con el gasóleo del
  Alto Mando y con el propio, sin gasóleo, sin adscritos y con varios, con una nave y con dos; cada
  bloqueo de un tipo (sin autorizar, sin material, parque y cola completos) y el alta posible; altas
  en preparación, en la primera y la segunda nave y en espera de nave; vehículos en servicio, en el
  taller, con el chasis fuera de servicio, listos, repostando, remunicionando y las dos cosas, con y
  sin estar listos; una escolta con su dotación; y una y dos salidas, altas y bajas. Lo que no cambia
  sigue siendo la misma cadena (28 conservadas por cada una que se renueva). La prueba del panel de
  depósitos lo compara también en cada paso, con vehículos destacados listos, repostando,
  remunicionando, las dos cosas y en reserva;
- el panel del parque móvil recompone 200 veces seguidas sin asignar memoria cuando lo que dice no
  cambia;
- una escolta de dotación sin consumo no escribe su autonomía, y con cajas a medias (restaurada de una
  partida) escribe las enteras, hacia abajo, como antes; con menos de la mitad de su única caja no
  está lista ni remuniciona, y el panel la deja en base;
- el panel del taller del parque dice en cada comprobación lo mismo que un panel recién creado y que
  la concatenación de siempre, en 269 comprobaciones por 45 situaciones: oculto; las cuatro políticas
  y las revisiones automáticas y por orden; uno y dos fosos, al ritmo normal y a otro; vehículos
  desgastados, fuera de revisión y fuera de servicio, con la marcha y el consumo penalizados, un
  desgaste tan leve que no se escribe y el desgaste de la revisión vencida; trabajos en cola, en espera sin material, en el foso reparando y
  revisando, con el material consumido, automáticos y de reparación, revisión, revisión anticipada y
  las dos cosas; estimaciones con faltas y sin ellas, y la de un vehículo fuera del parque; y el
  resumen sin trabajos, con uno y con varios, con entradas automáticas, material consumido y
  retiradas. Lo que no cambia sigue siendo la misma cadena (casi 4 conservadas por cada una que se
  renueva);
- el panel del taller recompone 200 veces seguidas sin asignar memoria cuando lo que dice no cambia,
  con un trabajo en el foso, estimaciones con faltas y un vehículo fuera del parque cuyo chasis cambia
  un pelo en cada ciclo, sin calcular su plan; y, con un vehículo destacado en un depósito, escribe que
  no está disponible y tampoco calcula el suyo;
- el panel del taller no conserva el plan de otro vehículo con el mismo número de serie (una partida
  que le cambia el tipo);
- un tipo sin revisión periódica y trabajos restaurados sin material (el suyo salió del catálogo) se
  escriben como antes, y los textos compuestos del taller (el trabajo en todas sus combinaciones, la
  revisión, los kilómetros y el material) dicen lo mismo que con cadena, también detrás de otro texto,
  y rechazan un búfer nulo;
- el panel del árbol de doctrina dice en cada comprobación lo mismo que un panel recién creado y que
  la concatenación de siempre, en 31 comprobaciones por 43 situaciones a lo largo de tres campañas:
  oculto; la oficina cerrada y abierta; el archivo con decimales, entero y un pelo por debajo del
  entero (lo que falta se redondea como la cifra del archivo), con su bonificación; sin
  rangos heredados, con uno y con varios; ninguna, una y varias normas adoptadas en la campaña, con
  el acopio entregado y sin él; cada situación de una norma (adoptable, con la oficina cerrada, con
  el archivo insuficiente, bloqueada y completa) y cada motivo para no adoptarla; uno y dos
  requisitos que faltan, y normas con uno, con dos y sin requisitos; normas sin adoptar, en vigor y
  heredadas; efectos que suman, en porcentaje, que multiplican y negativos; acopio de uno y de varios
  artículos y con decimales; autorizaciones y las tres cosas en un mismo rango; una y varias normas
  en vigor, con el diario; y una partida anterior cargada con una sola norma en vigor donde había
  más de diez. Lo que no cambia sigue siendo la misma cadena;
- las versiones compuestas del árbol (el título, lo que rige cada rango en todos sus rangos y fuera
  de ellos, los requisitos que faltan, cada motivo para no adoptar, también sin norma y con el archivo
  un pelo por debajo del coste, y las cifras del archivo en los límites del redondeo) dicen lo mismo
  que con cadena, también detrás de otro texto, y rechazan un búfer nulo; una norma con dos efectos,
  el segundo un factor de 1, escribe los dos, el segundo «+0 %»;
- el panel del árbol recompone 200 veces seguidas sin asignar memoria cuando lo que dice no cambia,
  con un pelo más de archivo en cada una, con la oficina sin constituir (normas adoptables que no se
  pueden adoptar) y constituida;
- el panel del cuadro de mando doctrinal dice en cada comprobación lo mismo que un panel recién
  creado y que la concatenación de siempre, también en su forma, en 40 comprobaciones a lo largo de
  tres campañas: oculto; la oficina sin constituir y constituida; cada recomendación (ninguna, sin
  medida al alcance, redactar, reanudar un expediente suspendido y adoptar una norma); ganancias en
  porcentaje y en puntos, enteras, con decimales y negativas; indicadores sin modificadores, con un
  origen y con más de tres; el aviso de dependencia, de una pérdida, de varias y de las dos cosas;
  la serie vacía, de un día y de varios, con variación positiva, negativa y nula; el parte; y el
  cierre de una y de dos campañas. Lo que no cambia sigue siendo la misma cadena;
- las versiones compuestas del cuadro (puntos, porcentajes y ganancias en los límites del redondeo,
  del signo y del entero, cifras y horas de la doctrina, y el título y el motivo de cada
  recomendación, también de una norma de segundo rango y de un guardado sin medida que conserva un
  área) dicen lo mismo que con cadena, también detrás de otro texto, y rechazan un búfer nulo;
- el panel del cuadro recompone 200 veces seguidas sin asignar memoria cuando lo que dice no cambia,
  con una revisión más del cuadro en cada una: con la oficina sin constituir, con el primer corte y
  un expediente al alcance, con serie, parte, cambios, pérdidas y dependencia, y con una norma al
  alcance;
- el panel de doctrina dice en cada comprobación lo mismo que un panel recién creado y que la
  concatenación de siempre, también en su forma, a lo largo de tres campañas: oculto; la oficina sin
  constituir y constituida; uno y varios oficiales, y un ritmo y una velocidad con decimales; la
  mesa libre sin pruebas, con uno y con varios expedientes con pruebas, y un expediente en
  redacción, con un avance con decimales y suspendido, también con un avance guardado de 13,92 de
  24 h (0,58 por 100 da 57,999…, y el panel dice el 58 %); cada situación de un expediente y cada
  motivo para no redactarlo, con uno y con dos requisitos que faltan; pruebas enteras y con decimales;
  expedientes con varios efectos; el parte y el diario; ninguna, una y dos normas en vigor, sin
  doctrina heredada, con un expediente heredado y con dos; y una partida anterior cargada en el
  mismo panel, con una norma en vigor donde había dos. Lo que no cambia sigue siendo la misma
  cadena;
- las versiones compuestas de la doctrina (el título de cada expediente, los requisitos que faltan,
  ninguno, uno y dos, y cada motivo para no redactar, también sin expediente y con un expediente
  suspendido cuyo contador vuelve a quedar por debajo de lo pedido) dicen lo mismo que con cadena,
  también detrás de otro texto, y rechazan un búfer nulo;
- el panel de doctrina recompone 200 veces seguidas sin asignar memoria cuando lo que dice no
  cambia, con una revisión más del cuadro (que la firma común también lee) en cada una: con la
  oficina sin constituir, constituida con pruebas a medias, con un expediente en redacción,
  suspendido y codificado, con parte y diario;
- el panel de la red de tránsito dice en cada comprobación lo mismo que un panel recién creado y que
  la concatenación de siempre, también en su forma, en más de 250 comprobaciones: oculto, sin
  autorización y sin unidades; repetidores sin instalar, sin material y con él, en instalación, en
  cola, en servicio, caídos, en reparación y con caídas; más y menos alcance; la cadencia; dos
  convoyes en contacto, sin contacto con uno y con varios partes retenidos, con alarmas sin
  noticias, avisados de amenaza, con retraso y con una petición de posición; el tráfico, entrante y
  saliente, ordinario, prioritario, inmediato y diferido; un alcance que cambia una
  diezmillonésima; los atajos que se abren; y otra partida cargada con los mismos números de parte y
  otro texto. Lo que no cambia sigue siendo la misma cadena, y una línea de tráfico que baja de fila
  conserva la suya;
- las versiones compuestas de la red de tránsito (el porcentaje en sus límites y fuera de [0, 1], y
  cada línea de tráfico, cursada y en cola, entrante y saliente, de cada precedencia y diferida)
  dicen lo mismo que con cadena, también detrás de otro texto, y rechazan un búfer nulo;
- el panel de la red de tránsito recompone 200 veces seguidas sin asignar memoria cuando lo que dice
  no cambia, con una actividad enemiga ínfima en cada una: sin unidades, con repetidores en
  instalación, con convoyes y tráfico, y con un repetidor en servicio, más alcance y material que
  falta;
- el panel de contratos dice en cada comprobación lo mismo que un panel recién creado y que la
  concatenación de siempre, en más de 100 comprobaciones: oculto y sin pliego; ofertas, una sin
  plaza y ninguna; contratos de cifra, de entrega y de límite; una entrega sin existencias y con
  decimales, un avance con decimales y cifras con millares; el plazo que se acerca, a menos de 12 h
  y en minutos; cumplido con lo recibido, incumplido al vencer y rescindido; una medida y una
  penalización en vigor; un límite con margen; el libro y el diario que pasan de su tope; el legado
  tras el repliegue con el mismo panel, que vuelve a empezar el libro y el diario; y el crédito tope,
  sin escalón siguiente. Lo que no cambia sigue siendo la misma cadena, las filas se reutilizan, y
  una línea del libro o del diario que baja de fila conserva la suya. De paso, aceptar y entregar con
  el motivo compuesto responden lo mismo que con cadena, con cada motivo;
- las versiones compuestas de los contratos (la cifra en un barrido de valores, negativos, con
  decimales, millares, enormes, infinitos y NaN; el tiempo que queda; y el objetivo, la recompensa a
  varios factores y la penalización de cada contrato, también sin artículos en la recompensa) dicen
  lo mismo que con cadena, también detrás de otro texto, y rechazan un búfer nulo;
- el panel de contratos recompone 200 veces seguidas sin asignar memoria cuando lo que dice no
  cambia, con una revisión más de la oficina en cada una: sin pliego, con tres ofertas, con
  contratos en curso y una oferta sin plaza, y con una medida, el libro y el diario;
- el panel de la cadena de suministro dice en cada comprobación lo mismo que un panel recién creado y
  que la concatenación de siempre, también en su forma, en más de 150 comprobaciones: oculto y en
  servicio sin reparto; verde y en rojo con un puesto sin cajas, consumo desatendido y eslabón
  débil y crítico; artículos a cargo del Alto Mando, con muelle y sin él, por unidades y en litros
  con el gasóleo propio; el parte inmediato en redacción y cursado, y cinco partes diarios; la
  Jefatura sin autorizar, sin delegar, con el sostenimiento y la protección delegados, sin vetos,
  con uno y con el del gasóleo; y su diario, ahora, en minutos y en horas. Lo que no cambia sigue
  siendo la misma cadena, las filas se reutilizan, y el parte y la anotación que bajan de fila
  conservan la suya;
- las versiones compuestas de la cadena (la cantidad de cada artículo, el porcentaje y los días de
  demanda en un barrido de valores, negativos, infinitos y NaN, y la edad de una anotación) dicen lo
  mismo que con cadena, también detrás de otro texto, y rechazan un búfer nulo;
- el panel de la cadena de suministro recompone 200 veces seguidas sin asignar memoria cuando lo que
  dice no cambia, con una actividad enemiga ínfima en cada una: en servicio, tras el primer
  análisis, con la Jefatura, un veto y su diario, y en rojo con el gasóleo propio y partes;
- el gabinete del mando dice en cada comprobación lo mismo que un panel recién creado y que la
  concatenación de siempre, en más de 80 comprobaciones: oculto y constituido; sin existencias y con
  ellas; órdenes sin autorizar, autorizadas, en vigor con mantenimiento y sin él, excluyentes, sin
  plaza, con una plaza más y el enfriamiento a la mitad, revocadas, caducadas por falta de
  combustible, cumplidas con secuela, y cursadas una y varias veces; el diario lleno; y una partida
  de antes del gabinete, que lo vacía. Cursar con el motivo compuesto responde lo mismo que con
  cadena, y también la orden que no está en el catálogo. Lo que no cambia sigue siendo la misma
  cadena, las filas se reutilizan y la línea del diario que baja de fila conserva la suya;
- las versiones compuestas del gabinete (la fecha y el lapso en un barrido de minutos con negativos
  y extremos, la cifra con decimales, infinitos y NaN, el coste de cada orden y un paquete de cinco
  artículos, uno sin unidad, y lo que falta en Base Central con existencias que cubren, no cubren o
  casi cubren) dicen lo mismo que con cadena, también detrás de otro texto; un gabinete sin catálogo
  y otro con más órdenes en vigor que plazas responden igual al cursar; y rechazan un búfer nulo;
- el gabinete del mando recompone 200 veces seguidas sin asignar memoria cuando lo que dice no
  cambia, con unas raciones que faltan y cambian sin que cambie lo que falta en cada una: recién
  constituido, con una orden en vigor y su mantenimiento, y con secuela, enfriamientos y el diario
  lleno;
- la Jefatura de Estado Mayor dice en cada comprobación lo mismo que un panel recién creado y que la
  concatenación de siempre, en más de 60 comprobaciones a lo largo de cuatro jornadas y de la
  campaña siguiente: sin entrar en servicio, oculta y en servicio; sin parte, con parte y con la
  serie; ninguna competencia delegada, una, varias, sin actuaciones, con una y con varias; sin
  propuestas, con una y con varias, aprobadas, denegadas y decaídas; la asesoría sin serie, para
  continuar con el repliegue autorizado y sin autorizar, aconsejándolo y con la solicitud en curso; la
  herencia del repliegue; el diario lleno, con anotaciones propias y ajenas; y un guardado cuyo parte
  tiene menos líneas, otro sin partes y otro con el diario más corto, que el mismo panel dice sin lo
  que sobra. Lo que no cambia sigue siendo la misma cadena, las filas se reutilizan, y la propuesta y
  la línea del diario que cambian de fila conservan la suya;
- las versiones compuestas de la Jefatura (la cifra en un barrido con negativos, infinitos y NaN, las
  dieciséis combinaciones de competencias delegadas y el motivo del repliegue sin partes, con uno,
  con la valoración en curso, al tope y estancada) dicen lo mismo que con cadena y rechazan un búfer
  nulo;
- la Jefatura de Estado Mayor recompone en cada minuto sin novedad sin asignar memoria: en servicio
  sin parte, con una propuesta abierta y la doctrina delegada, y con el parte, la serie y la
  asesoría;
- la dirección de producción dice en cada comprobación lo mismo que un panel recién creado y que la
  concatenación de siempre, en más de 150 comprobaciones a lo largo de seis partidas: oculta; sin
  competencias, con una, con varias y con las tres; el acopio con lo reunido, con líneas paradas y
  sin ellas, y un guardado cuya primera línea parada ya no existe, que el panel salta; el encargo
  del mando en acopio, a la espera del acopio en curso, con material, sin él y levantado; las obras
  en el mando, durante el acopio, detrás del encargo, sin cuello de botella, ante uno que no se
  resuelve con obra, y la próxima obra con el cuello de botella por sostener y el intervalo entre
  obras, también a un minuto y a cuatro de acabar; una obra aplazada; los topes de equilibrio con
  consumo, con la cobertura elevada, sin unidad y con las existencias a un octavo y a cinco octavos
  del tope, cuyo medio punto se redondea al par; y el diario lleno, con su edad ahora, en minutos y
  en horas. Lo que no cambia sigue siendo la misma cadena, un segundo refresco sin ciclo de por
  medio no recompone, las filas se reutilizan, y la edad que ya decía otra anotación conserva la
  suya;
- las versiones compuestas de la dirección (la cantidad y las horas en un barrido con negativos,
  límites de redondeo, millares, infinitos y NaN; la edad desde el mínimo hasta el máximo de un
  entero largo; y el encargo de cada tipo de línea, sin receta y con cada una) dicen lo mismo que con
  cadena, también detrás de otro texto, y rechazan un búfer nulo;
- la dirección de producción recompone 200 veces seguidas sin asignar memoria cuando lo que dice no
  cambia, con el latón reunido que cambia por encima de lo que pide el acopio: en un acopio sin
  encargos, y con un encargo a la espera y el equilibrio delegado;
- el plano de fábrica dice en cada comprobación lo mismo que uno recién creado con la misma
  selección y que la concatenación de siempre, en más de 70 comprobaciones con la ficha de cada
  nodo, una tras otra, y sin ella: sin unidades; una prensa recién construida, con dos muestras de
  telemetría y con más; prensa y empaquetadora en marcha; otra prensa parada por orden, con la que
  el resumen cambia y la línea corta no; tres puestos manuales, dos que dan latón y uno que solo lo
  consume, de modo que su vecino repetido es el primero; el muelle y las remesas recién concedidos,
  con el paletizado en marcha y suspendido; la prensa sin hueco para su salida y la empaquetadora
  sin material; la prensa ampliada con su ficha abierta, cuya máquina siguiente cuesta más, y al
  máximo de máquinas; y dos cadenas limitadas a la vez. Lo que no cambia sigue siendo la misma
  cadena, y un segundo refresco sin ciclo de por medio devuelve las mismas;
- el plano de fábrica recompone 200 veces seguidas sin asignar memoria cuando lo que dice no cambia,
  con la ficha de una prensa, de una empaquetadora, del muelle, de las remesas y de un puesto
  manual, y sin ficha;
- el taller dice en cada comprobación lo mismo que uno recién creado y que la concatenación de
  siempre, en más de 50 comprobaciones: sin taller (oculto, también con la red en marcha); un taller
  de fabricación de un guardado sin la autorización del servicio, con una máquina y con dos; el
  servicio autorizado sin taller de fabricación, con él y con dos, la programación automática y un
  grupo que entra en revisión y sale revisado; la programación suspendida con la revisión próxima,
  vencida y el grupo averiado, reparado por orden; la camioneta averiada entre salidas dos veces y
  reparada; sin rodamientos ni filtros con el déficit; y la programación reanudada. Pasa por cada
  estado de cada activo, en singular y en plural, con cobertura y sin ella; lo que no cambia sigue
  siendo la misma cadena, y un segundo refresco sin ciclo de por medio devuelve las mismas;
- el taller recompone 200 veces seguidas sin asignar memoria cuando lo que dice no cambia, con un
  grupo con la revisión vencida y con él en taller, y conserva sus filas;
- el taller dice lo mismo que la concatenación de siempre también con lo que el catálogo no trae,
  retocado por reflexión o por el guardado: una revisión a mitad de minuto, activos que piden solo
  rodamientos o solo filtros (con la cobertura de la otra sin demanda), grupos con medio minuto, uno
  y minuto y medio en taller, y un único activo;
- el uso compuesto dice lo mismo que con cadena, en grupos y en vehículos, con negativos, límites
  de redondeo y millones, también detrás de otro texto, y rechaza un búfer nulo;
- el panel de recaptura dice en cada comprobación lo mismo que uno recién creado con las mismas
  elecciones y que la concatenación de siempre, y propone la misma fuerza que la propuesta de
  siempre, en 30 comprobaciones: sin enlace y con el sector en pie (oculto, solo los totales);
  caído con la fuerza propuesta, sin fuerza, con una escuadra, con el plan deliberado y luego con
  el inmediato y las mismas dos, con demasiadas escuadras y con la propuesta otra vez; sin
  combustible y con la simulación detenida; una recaptura entera por el alistamiento (también a
  mitad de minuto), la marcha, el asalto y la consolidación, con puntos de control contenidos; otra
  caída, con la infestación creciendo y en su tope, un asalto rechazado y una operación suspendida;
  y una partida guardada con cada total en singular, ocho asientos y dos asaltos rechazados, y luego
  con dos asientos. Lo que no cambia sigue siendo la misma cadena, y un segundo refresco sin ciclo
  de por medio devuelve las mismas;
- el panel de recaptura dice lo mismo que la concatenación de siempre también con planes y
  escuadras que el catálogo no trae: un plan sin autorizar, sin material, para una sola escuadra y
  sin consolidación ni ruinas en servicio, que bate medio infectado por punto y pide potencias de
  tres cifras; otro que consolida sin contener infiltraciones; una
  escuadra tipo sin autorizar y otra, menos potente, la primera del catálogo; un sector con ocho
  plazas, para llegar al tope del plan; una reserva que no alcanza para una escuadra más ni para la
  fuerza; y el sector que cae otra vez en plena consolidación, con la fuerza aún en él;
- el panel de recaptura recompone 200 veces seguidas sin asignar memoria cuando lo que dice no
  cambia, con el sector en pie, caído con la fuerza propuesta, en el alistamiento, en el asalto y
  en la consolidación con un asiento, y conserva sus cadenas;
- la relación compuesta dice lo mismo que con cadena, con negativos, límites de redondeo, millones,
  infinito y NaN, también detrás de otro texto, y rechaza un búfer nulo;
- el panel de inteligencia dice en cada comprobación lo mismo que uno recién creado y que la
  concatenación de siempre, en 54 comprobaciones: sin enlace (oculto); la fase dispersa el primer y
  el segundo día; con el plan reforzado; con la amenaza doble y con la general justa en uno; con
  media hora y con un minuto más de preaviso, y sin él; la fase de grupos con la horda dentro de
  tres días, mañana y esta noche; la horda anunciada (también pequeña y de una sola oleada), en
  curso, con un muerto y una infiltración, con varios, con heridos y sin muertos, y rechazada; un
  registro archivado con un muerto y otro con infiltraciones, y otra horda archivada, con la que
  baja de fila conservando su cadena; el plan suspendido; un pico anunciado, en curso, con un solo
  contacto, con varios sectores elevados y terminado; un parte más y diez más, con cada parte que
  baja de fila conservando su cadena; una carga con menos partes y sin hordas; cada total en uno y
  en dos; y la fase final (también sin noche de horda programada, como tras cargar), la dispersa
  en otro día, ninguna y una fase sin picos, que el catálogo no trae. Lo que no cambia sigue
  siendo la misma cadena, y un segundo refresco sin ciclo de por medio devuelve las mismas;
- el panel de inteligencia recompone 200 veces seguidas sin asignar memoria cuando lo que dice no
  cambia, en la fase 1, con el plan reforzado, la víspera de una horda, con ella anunciada y en
  curso, y con un pico anunciado y en curso, y conserva sus cadenas;
- la composición de una fase y la estimación de una horda compuestas dicen lo mismo que con
  cadena, en cada fase del catálogo y sin fase, con totales negativos, por debajo y por encima de
  20, en la media decena y en los límites del entero, también detrás de otro texto, y rechazan un
  búfer nulo;
- el plan de trabajo con el que la composición mira si la carga cabe, reiniciado 800 veces para
  repartos de todos los tamaños (de ninguno a todos los vehículos, con la cisterna, y de ninguna a
  cuatro líneas de palés, cajas, repuestos, combustible y chatarra, por tierra y por aire), dice lo
  mismo que un plan recién creado en cada vehículo y cada línea, aunque lo que queda de cada línea
  traiga lo de otro reparto: cuando cabe y cuando no, por cada motivo (sin embalaje de convoy,
  cantidad no entera, sin vehículo adecuado, peso y posiciones), y con combustible a granel;
- la composición de palés y la de cajas sueltas dan el mismo número, los mismos vehículos y la
  misma carga que la de antes, copiada tal cual en la prueba, en 500 situaciones seguidas sobre las
  mismas listas: existencias de palés, cajas y repuestos en Base Central y en DIN, el parque de una
  y del otro, vehículos en misión o en el taller, cupos por regla, carga suelta, topes por
  artículo, listas de artículos más largas que los vectores de trabajo y de cero a doce palés o de
  cero a cien cajas pedidos; con convoyes de palés, solo de carga suelta y vacíos;
- componer 200 veces un convoy de palés de Base Central con un repuesto, otro de DIN y dos de cajas
  sueltas (uno con más artículos que los vectores de trabajo) no asigna memoria una vez creadas
  sus listas, y el panel de depósitos con palés que expedir recompone 200 veces sin asignar y
  conserva sus cadenas;
- el centro de operaciones dice en cada recomposición lo mismo que uno recién creado y que la
  concatenación de antes, copiada tal cual en la prueba: sin partida, sin incidentes, con los
  aleatorios suspendidos, sin datos de cadencia, en calma (con medias enteras y con decimales), con
  la media y el último abierto, de uno a once incidentes abiertos con el coste cubierto y sin
  cubrir, con un solo hombre a enfermería, con el plazo que corre hasta su última media hora y
  vence, con efectos en vigor que cesan del medio, del principio y del final, con el diario que
  crece por encima de sus seis filas y en otra partida de diario más corto; lo que no cambia es la
  misma cadena, y los efectos que suben de fila y los asientos que bajan conservan la suya;
- el centro de operaciones recompone 200 veces sin asignar memoria cuando lo que dice no cambia:
  sin incidentes, en calma, con la media y el último abierto, suspendido, con cinco incidentes
  abiertos cuyo coste no cubre Base Central y con efectos en vigor y el diario lleno;
- el porcentaje, el código, el coste, la cantidad (con unidad y sin ella), lo que falta (de uno o
  de varios artículos), el veredicto y el motivo de no poder ordenar (cubierto, sin cubrir, opción
  no prevista y cerrado, frente a `CanChoose` de antes, copiado tal cual) y las consecuencias de
  cada desenlace del catálogo compuestos dicen lo mismo que con cadena, también detrás de otro
  texto, y rechazan un búfer nulo;
- el factor de fatiga de cada nivel dice lo mismo que la concatenación de siempre y es la misma
  cadena en cada llamada, y fuera de los niveles dice lo mismo; el objetivo de cada escuadra, en
  cada nivel de fatiga, da el mismo número con partes que sin ellas y nombra la fatiga igual que
  antes, con su valor del catálogo y con la misma cadena en todas las escuadras del nivel, salvo en
  el nivel que no mueve la moral, que no la nombra;
- la moral, con escuadras en cada nivel de fatiga, recompone 200 veces sin asignar memoria y
  conserva sus cadenas, con la fatiga nombrada en las filas de escuadras y en la más baja de un
  sector;
- la hora compuesta dice lo mismo que `CampaignTime.ToString` en cada hora y minuto de un día, en
  días de una a siete cifras y con segundos sueltos, también detrás de otro texto y con otras
  culturas activas; y el reloj, ciclo a ciclo durante dos horas, muestra la hora de la partida,
  solo asigna la cadena de cada hora nueva y dentro del minuto, también al cambiar la cadencia,
  conserva la suya;
- el plano de fábrica se redispone como lo hacía el código de antes y como uno recién creado en
  veinte cambios de su estructura, al crecer y al menguar, con productores que comparten salida,
  empates de baricentro entre recetas distintas y entre la misma, retornos, el muelle, las remesas,
  un puesto manual que aparece y se va y un filtro de cadena; y con trece nodos, 200
  redisposiciones seguidas no asignan memoria y lo dejan como estaba, con las mismas aristas;
- el aviso de las horas que faltan para el hito dice lo que decía la concatenación en las cuatro
  reformas, en décimas, centenas y miles y en cuatro culturas, conserva su cadena cuando la hora
  cambia y el texto no, y un refresco en que solo avanzan las horas asigna solo las cadenas de los
  textos que cambian; lo que falta para pagar la reforma dice lo que decía el lote de lo que falta
  con ninguna, una o varias faltas, de menos de una unidad, de una, de varias y por debajo del
  margen, y un refresco asigna solo las cadenas de los textos que cambian;
- las filas de la cola de alertas dicen lo que componía el tablero en su último refresco durante
  siete horas con dos alertas que elevan, se acusan, se repiten, callan, remiten, pasan de la hora
  y cambian de regla al caer el sector, leídas al momento o minutos después sin refrescar y en
  cualquier orden; la edad que no cambia conserva su cadena, y la cola va sin acuse primero, luego
  por precedencia y por número; y refrescado cada minuto sin leer la cola, el tablero solo asigna
  las cadenas de la banda, la cabecera y el resumen que cambian;
- la línea de teletipo dice lo que decía con la hora de `string.Format` en días de una a cinco
  cifras, a cualquier hora y minuto y con repeticiones de una a cinco cifras, en cuatro culturas;
  la hora escrita en el búfer dice lo mismo que `CampaignTime.ToString`; escribir la línea en un
  búfer con sitio no asigna, y `RadioFormatter.Format` asigna solo la línea;
- los titulares y la hora de la bandeja de avisos dicen lo que decían con marcas repetidas, vacías,
  sin cerrar, dobles, en mayúsculas, con espacios o casi iguales a una marca, y con horas de minutos
  negativos a años, en cuatro culturas, y solo asignan la cadena que devuelven; y una obra que se
  puede pagar un minuto y al siguiente no, durante cincuenta minutos, reabre el mismo aviso sin
  rehacer su titular, con el estado, el rótulo y la cabecera de siempre, y cada barrido solo asigna
  las cadenas de los textos que cambian;
- el reconocimiento dice lo que decía la concatenación de antes durante tres días con patrullas
  que tienen contacto, con el sector seleccionado, otro y ninguno: equipos en base, en misión, con
  heridos, vacantes y sin hombres; la información en cada escalón, con su efecto y su plan; cada
  motivo por el que una misión no sale, también con la campaña cerrada; misiones con y sin equipo,
  con contactos y del plan; el diario y los totales. Lo que dice lo mismo conserva su cadena, y
  recompuesto sin que cambie nada solo asigna lo que asignan las comprobaciones de sus misiones;
- las líneas de un diario se componen una vez por entrada y se conservan mientras la entrada siga,
  aunque entren otras por delante, el diario llegue a su tope, se muestren solo las primeras o dos
  entradas digan lo mismo a la misma hora; lo olvidado se vuelve a componer, y recomponer sin
  entradas nuevas no asigna. En el frente, durante casi dos días, las 118 entradas de la jefatura
  y las 14 del reconocimiento conservan su línea al desplazarse, y cada línea dice lo que dice en
  un frente recién creado;
- el plan de apertura dice lo que decía la concatenación de antes y lo que dice un panel recién
  creado: pendiente del enlace, en cada fase con su cuenta atrás en horas y minutos, con el
  traspaso vencido a la espera de sus convoyes, y concluido; con hitos pendientes, en plazo, tarde
  y fuera de plazo, y con el diario. Lo que dice lo mismo conserva su cadena, y cada minuto solo
  asigna la cuenta atrás y lo que asigna la comprobación del requisito de la fase siguiente;
- las líneas de diagnóstico, plantas y dirección del tablero dicen en cada paso lo que dicen un
  panel recién creado y el tablero, con su alerta, y conservan su cadena sin asignar cuando dicen lo
  mismo: el diagnóstico sin observar, despejado y con cuellos de botella; las plantas sin
  autorizar, con horas, niveles, una reforma en obra, dos concluidas en la misma planta y otra
  planta; la dirección sin autorizar, sin competencias, con obras, un acopio minuto a minuto hasta
  su obra, las tres competencias y al retirarlas. El plano del tablero da en cada paso del plano de
  fábrica los mismos estados, limitantes, recuentos, resumen y línea corta que el plano entero, sin
  sus textos, y refrescado sin cambios no asigna;
- los formatos de las tendencias componen lo que decían sus cadenas con 0 a 7 decimales, con y sin
  unidad y con 8.000 valores, también en blanco, infinitos, con prefijo, a punto de redondear a
  cero (±) y en los puntos medios de la décima; y la pestaña dice lo que decía la concatenación de
  antes y lo que dice una recién creada durante diez días de muestras en cuatro resoluciones: con
  comparación, cursor, marcas de hora y de día, alarmas, series con huecos y toda la ventana en
  blanco, y el pronóstico sin umbral, con muestras insuficientes, sin riesgo, aproximándose y
  rebasado, antes de la ventana y sin ajuste. Lo que dice lo mismo conserva su cadena, y
  reconstruirla sin muestras nuevas no asigna;
- el plan del planificador recalculado en sus búferes dice lo mismo, paso a paso, que uno recién
  creado y que el contexto de cierres de antes, para cada artículo y diez cantidades (cero,
  negativas, NaN, infinitas, fraccionarias y enormes), al empezar, con la base vacía y llena, con
  rendimientos y velocidades cambiados, con los puestos parados, con todo autorizado y con la
  cadena en espera de turno; lo recalcula sin asignar, y el panel, con el mismo plan y los mismos
  textos. Una lista de cantidades se escribe como el lote que haría, con repetidos, ceros y en
  cualquier orden, en las tres notaciones;
- al conceder las autorizaciones de una en una, las obras que ya se ofrecían conservan su fila y
  sus textos, y el panel MANDO dice lo mismo que uno recién creado; la prueba del panel que conserva
  lo que dice compara ya cada obra consigo misma, no con la que ocupa su posición;
- el gasto de cada escuadra pesada dice lo mismo que la concatenación de la base en cada sector,
  mientras se dispara contra masas de distintos tamaños, con ninguna, una y dos escuadras del mismo
  tipo y con miles de disparos; lo que dice lo mismo es la misma cadena, y formar una escuadra sin
  disparos de por medio cambia el texto;
- las filas de ARCHIVO dicen lo mismo que las de la 0.0.92 sin servicio de archivo, al archivar, tras un
  fallo, con otra ranura, con autoguardado de segundos, minutos, horas, más de 99 horas o desactivado, y
  con cada clase de arranque: campaña nueva, sin archivo previo, restaurada, desde el respaldo, archivo
  ilegible e importada. Lo que dice lo mismo es la misma cadena, también la fecha de otro archivo en el
  mismo segundo, y sin nada de por medio el panel no asigna. La semilla sale con sus 16 cifras
  hexadecimales, y la duración compuesta dice lo mismo que `FormatDuration` en decenas de miles de valores;
- el renglón LEGADO DE CAMPAÑA de una partida cargada dice minuto a minuto lo mismo que `LegacyLine`,
  con el legado íntegro (una partida de la 0.0.64) y con daños (una de la 0.0.91 sin su doctrina),
  sigue siendo la misma cadena mientras no cambia y releerlo no asigna; con otra partida, dice el
  legado de esa;
- un artículo que sale del manifiesto y vuelve recupera su fila con lo que tenía, el que se desplaza
  conserva la suya, ni salir ni volver asigna, y el panel dice lo mismo que uno recién creado con el
  artículo dentro y fuera. En el recorrido del panel de convoyes hay tantas filas de convoy como
  convoyes a la vez y una por artículo del manifiesto, y la prueba del panel que conserva lo que dice
  compara ya cada artículo y cada convoy consigo mismo, no con el que ocupa su posición;
- el registro normaliza como siempre decenas de miles de partes y orígenes al azar, con blancos,
  saltos y controles, `!` y `¡`, minúsculas con y sin tilde, pares sustitutos y textos que quedan
  vacíos; el ya redactado es la misma cadena (o esa cadena con el punto final), y emitirlo, también
  repetido, no asigna;
- un parte redactado en un búfer es el mismo que con su texto como cadena en 20.000 textos al azar
  de la misma clase, con su signo final (`?` o `:`) y sin él, y se publica con una sola cadena, la
  suya, sin la copia que le ponía el punto final;
- los partes de los convoyes dicen letra a letra, con su precedencia, lo que decían concatenados: la
  salida, la llegada, la descarga con el puesto lleno, el regreso con lo que no cabe en Base Central,
  la vía cortada y el despeje, la unidad sin gasóleo que sigue a remolque, el cambio de itinerario, el
  transbordo que no almacena nada, el traslado y el repliegue de dos unidades juntas, y el convoy
  reparado al llegar a un nudo, que reanuda la marcha desde su indicativo;
- el búfer busca lo último compuesto en un tramo de lo anterior igual que `IndexOf` ordinal sobre la
  cadena de antes, en listas vacías, con una parte, con varias, con mayúsculas y acentos, y con
  trozos que solo encajan a medias; y rechaza cada argumento fuera de rango con su nombre;
- el panel de la cadena de suministro dice también los totales de la Jefatura de Logística con su
  cifra cada uno y en singular: una orden propia, un alta de orden, un ajuste, una política, un alta
  de vehículo y una negativa; y nombra cada veto con el catálogo de su partida: el mismo panel, en
  otra partida cuyo catálogo da otro indicativo al puesto vetado, dice el nuevo;
- los topes compuestos dicen lo mismo que con cadena (enteros, decimales, millones y más), también
  detrás de otro texto, y las versiones compuestas de la ficha rechazan un búfer nulo;
- la jefatura de operaciones, la inteligencia y el reconocimiento dicen en cada ciclo lo mismo que un
  frente recién creado, también con un sector débil, propuestas abiertas y una patrulla en curso, y
  conservan sus textos cuando el frente recompone sin que ellos muestren nada nuevo;
- la inteligencia dice minuto a minuto lo mismo que un frente recién creado durante el preaviso, la
  horda y sus oleadas, y el pico, y fuera de las cuentas atrás conserva sus textos;
- la tasa, las mayúsculas desde una posición y los lotes de artículos compuestos dicen lo mismo que
  sus versiones con cadena (barrido de valores y notaciones, todos los artículos del catálogo, lotes
  de uno y de tres, factores que dejan la cantidad en cero, negativos, enormes o NaN);
- los puestos y los almacenes dicen en cada ciclo lo mismo que un panel recién creado y que la
  concatenación de siempre, con puestos en curso y detenidos, ritmo y rendimiento por encima de 1,
  un límite de existencias, depósitos llenos, secciones y las tres notaciones, y el texto que no
  cambia sigue siendo la misma cadena. El bloqueo de cada artículo compuesto dice lo mismo que
  `FacilityBlockText`, también con sección, y al quitar la última sección el depósito vacía su
  texto de secciones;
- los trozos y recortes del compositor, el porcentaje y la composición del parque y el lote de un
  artículo compuestos dicen lo mismo que sus versiones con cadena (todos los artículos con cantidades
  nulas, mínimas, enormes y las tres notaciones), y el lote valida como `Single`;
- el tablero dice en cada ciclo lo mismo que uno recién creado y que el texto de cada panel de
  logística, mientras se constituye la red, se obra y entra en servicio un depósito avanzado y se le
  destaca un camión, y lo que no cambia sigue siendo la misma cadena;
- el planificador dice en cada ciclo lo mismo que uno recién creado y que la concatenación de
  siempre; en reposo no recalcula el plan, ni por un artículo que el plan no pide, y lo recalcula
  por uno que pide, también fuera de un ciclo, por los turnos de una cadena, un rendimiento y una
  autorización; sin pólvora ni chatarra nombra lo que falta;
- el diagnóstico, el plano de fábrica y el tablero dicen minuto a minuto lo mismo que unos recién
  creados y que las concatenaciones de siempre, mientras se acaban y vuelven los fulminantes, entra
  una prensa nueva, se llena el depósito de su munición, se para el proveedor de latón y se acaban
  a la vez el latón y los fulminantes: se ven frenos por material, por hueco y por orden, una línea
  a la que le faltan dos entradas y otra a la que le llega la carga entre dos ciclos, el parte
  vigente con su minuto, y lo que no cambia sigue siendo la misma cadena. Freno, freno
  con su parte, recurso, recurso por clave y líneas compuestos dicen lo mismo que sus versiones
  con cadena, en todos los frenos con artículos del catálogo, ninguno y uno de fuera, y con el
  catálogo o sin él; porcentaje, ritmo, cantidad y cuenta, en valores límite;
- el panel de combustible y el tablero dicen minuto a minuto lo mismo que unos recién creados y
  que las concatenaciones de siempre, mientras baja el gasóleo, se cambia el régimen por orden, se
  sube la reserva, se reconvierte la refinería con crudo y vuelve el gasóleo; cambian las
  existencias, el balance, la autonomía, el régimen, la reserva, la refinería y las salidas, y lo
  que no cambia sigue siendo la misma cadena. La línea del taller compuesta dice lo mismo que la de
  siempre;
- las horas del plano de fábrica, del combustible y de las plantas compuestas dicen lo mismo que
  sus versiones con cadena (NaN, infinitos, negativos, cero negativo y los límites de cada
  redondeo);
- la tarjeta de una planta que pasa a otra al autorizar una línea anterior da los nombres de los
  hitos de la planta que muestra, y el panel dice lo mismo que uno recién creado.
- la cifra que lee la firma cambia exactamente cuando cambia su texto, en todos los formatos de
  número del juego y en los ritmos con prefijo (barrido de valores con empates, límites y signos);
- el combustible, el taller, las plantas y el plano de fábrica dicen lo mismo que unos recién
  creados entre dos cifras enteras: litros que cruzan un empate, existencias y coberturas entre
  piezas enteras, el progreso y la reforma en cada décima, y un horno gastado que termina de
  calentarse;
- el taller dice minuto a minuto lo mismo que uno recién creado, y habilita la revisión y ve si
  alcanza el material igual que él, antes y después de revisar el grupo y con el material agotado
  y repuesto; la reforma nombra cada artículo que falta mientras el latón baja desde una falta
  ínfima hasta varios kilos; y los tramos de la barra del diagnóstico son los del panel recién
  creado en cada minuto;
- la línea del perímetro dice lo de siempre y lo mismo que una recién creada en cada escalón del
  rendimiento, hasta «VEHÍCULOS AGOTÁNDOSE» y «PERÍMETRO AGOTADO»; sin la autorización, las salidas
  dicen que van con gasóleo del alto mando; la línea del taller en el tablero escribe las
  existencias fraccionarias por debajo; la ficha del plano reutiliza sus filas al soltar la línea y
  volver a elegirla; con dos cuellos de botella, el que para más puestos va primero aunque se
  encuentre después y, a igualdad de puestos, el de escalón más bajo aunque vaya detrás en el
  catálogo; una línea en su tope nombra la salida que cubre; el avance de una planta cuenta hacia
  el nivel siguiente; y el planificador escribe con prefijo desde el millón justo, como antes;
- las cifras de cada estado del frente compuestas dicen lo mismo que sus versiones con cadena,
  en barridos con los límites de cada redondeo, NaN, infinitos y negativos; y sus frases
  (munición, aguante, evacuación, fatiga, guarnición, fortificación, integridad, efectos y plan de
  reabastecimiento urgente), minuto a minuto mientras el frente combate y con valores de fuera de
  la partida;
- un código de campaña alterado se rechaza o da la partida intacta, carácter a carácter: 3000
  alteraciones de una partida jugada y el barrido completo de un código corto y repetitivo, donde
  el caso aparece;
- la reserva de repuestos anota sus cuadrillas palabra por palabra como antes de componer la nota en
  un búfer, con una y con dos líneas averiadas y con la recolección que da los insumos de la cola
  entera aunque haya para un ciclo; dentro del plazo cuenta las cuadrillas sin anotarlas, el plazo
  se guarda con la misma clave y, pasados 120 minutos, vuelve a anotar. Las dos pruebas pasan también
  con el código anterior.
- un número sin formato en `TextComposer` se escribe como en la concatenación: -0, NaN, infinitos,
  extremos, el menor positivo, potencias de diez grandes y un barrido de minutos redondeados, en cinco
  culturas;
- los partes de la red de tránsito dicen palabra por palabra lo que decía la concatenación de
  siempre: los de tres convoyes (salida, paso, llegada, regreso, posición, retraso, enlace
  restablecido, aviso de amenaza y las incidencias de avería, contacto y reanudación, forzadas); los
  del equipo de salvamento de ida, en los restos y de vuelta, también tras un ataque y tras una
  trampa que lo hace replegarse sin carga y con bajas; los de un convoy que la red encuentra en plena
  descarga y de otro retenido sin ruta a mitad de camino; y los del registro (el periódico, también
  con un repetidor caído, sin noticias en sus dos niveles con su incidencia en el plano, contacto
  restablecido, vía cortada y un repetidor instalado, caído y reparado), con unos noventa convoyes
  más a un hospital mientras la actividad hostil tumba el repetidor. Las cuatro pruebas pasan también
  con el código anterior;
- un minuto sin partes no le cuesta memoria a la red, con el equipo de salvamento fuera y un convoy en
  ruta (220 minutos sin partes en cuatro horas). Con el código anterior falla: el título de los restos,
  72 B por minuto;
- las salidas de las órdenes permanentes dan palabra por palabra los partes de antes: una orden para
  un depósito avanzado, con la espera, el aviso de vencida a las 6 h y dos salidas con la formación de
  sus convoyes (la primera con las cajas sueltas de Base Central, la segunda con palés), y dos
  convoyes con escolta, con su formación y su aviso: uno con la suya elegida y ninguna más lista, que
  avisa de escolta incompleta y no de salida sin escolta, y otro al que se suman dos; y un camión
  blindado, que lleva carga y sale sin munición, no figura como escolta hasta que tiene la suya. Las
  tres pruebas pasan también con el código anterior;
- los partes y el libro de la Jefatura de Operaciones dicen palabra por palabra lo de antes: su
  puesta en servicio, dos competencias delegadas, medidas del dispositivo y del repliegue, diez
  propuestas de cinco clases (refuerzo, obra, rotación, repliegue del depósito y evacuación), el veto
  del mando, tres propuestas sin objeto, dos valoraciones (una con un sector caído), el parte diario
  con un sector en ámbar y otro perdido, con su tiempo en cada estado, y un parte inmediato; cada
  medida, propuesta y valoración del libro es el parte que se dio. Una medida delegada que no se
  puede cursar (el refuerzo sin su material en Base Central) queda en el libro con la razón de la
  orden, y con bajas sin cubrir la Jefatura propone cubrirlas con la reserva, con las plazas y los
  hombres en posición, y los partes de los dos días siguientes, con la amenaza multiplicada por 12,
  nombran sus sectores como la concatenación de antes. Las tres pruebas pasan también con el código
  anterior;
- los partes de la guarnición dicen palabra por palabra lo que decía su concatenación: en cuatro días
  con la amenaza multiplicada por 12 y después por 3, el estadillo, una ametralladora media formada,
  en posición y replegada, la cobertura de un sector por orden y dieciocho de la automática con uno a
  tres sectores (con la llegada en minutos y en horas), treinta y una incorporaciones de uno o dos
  reemplazos, con y sin la plantilla completa, cuatro juntas de ascensos (dos con más de doce), cuatro
  relaciones de bajas (dos con muertos, evacuados y leves, una solo con leves y otra sin bajas),
  cuatro llegadas de los reemplazos del Alto Mando con su cabo y las altas que pasan a la reserva;
  una pieza de mortero formada dice su marcha y su asentamiento; tres escuadras a las que llegan en
  el mismo minuto reemplazos y heridos recuperados (de una partida guardada con esos hombres en
  camino) dicen «1 REEMPLAZO Y 2 HERIDOS RECUPERADOS», «2 REEMPLAZOS Y 1 HERIDO RECUPERADO» y «2
  HERIDOS RECUPERADOS», y dos hombres de la reserva con la misma alta, «2 HERIDOS RECUPERADOS
  PASAN»; una escuadra que se repliega con un solo hombre dice «1 HOMBRE PASA», y los reemplazos del
  Alto Mando con dos cabos, «(2 CABOS)»; dos relaciones de bajas de una partida guardada con esas
  bajas dicen «1 MUERTO», «2 HERIDOS GRAVES EVACUADOS» y «1 HERIDO LEVE», y, sin muertos, «1 HERIDO
  GRAVE EVACUADO» y «2 HERIDOS LEVES», con el punto entre clases. Las seis pruebas pasan también con
  el código anterior, y una séptima comprueba que `AddMinutes` y `AddPostText` dan el mismo texto
  que `Minutes` y `PostText`, en un barrido de minutos con los límites de cada forma (también en la
  media hora que el redondeo y el formato resolverían distinto) y en todas las escuadras del
  perímetro, la pieza de mortero incluida;
- los partes del perímetro dicen palabra por palabra lo que decía su concatenación: en casi cuatro
  días con la trinchera y los proyectores del parque construidos, la amenaza multiplicada por 6
  durante 16 h, un día de calma, otro por 3 y otro de calma, el enlace, el material recibido, las dos
  clases de posición construida, reparaciones, posiciones a menos de la mitad e inutilizadas, la
  solidez perdida y recuperada, contactos a corta distancia con bajas y sin ellas, uno a distancia
  con bajas, infiltraciones, oleadas de horda, los avisos de las escuadras y los partes de situación,
  el último con HC en postura reforzada y CE en máxima (los tres primeros de cada clase, el primero y
  el último de situación, y cuántos hay de cada una); con la amenaza por 4 hasta la primera
  infiltración y después por 12 durante 36 h, la primera infiltración con bajas y sin ellas que deja
  el control sin aviso, en riesgo de caída y perdido; las siete oleadas de la primera horda; la
  infiltración que la fuerza de recaptura contiene mientras consolida PN («CONTENIDA EN PARTE POR LA
  FUERZA DE RECAPTURA»), y la protección final de CE con una salva de 13 de las 16 granadas de la
  pieza, renovada al terminar cada misión, que la deja escasa, silenciada y otra vez escasa tras la
  reposición; la alambrada de la ribera oeste de PN dice cuánto sube la solidez de su acceso y la del
  sector; con el mantenimiento automático de CE suspendido y la amenaza por 6, la posición de tiro y
  el obstáculo inutilizados con los zapadores en marcha y con el mantenimiento suspendido, un
  contacto que deja una posición fuera de servicio, otro sin daños, la infiltración por un acceso sin
  posiciones en servicio y el parte de situación con una sola plaza sin cubrir, y, con el búnker del
  estribo de PN inutilizado en una partida guardada y la amenaza por 0,1, los partes de situación
  con «1 INUTILIZADA» y «1 CONTACTO». Las ocho pruebas pasan también con el código anterior; una
  novena comprueba que los contactos recientes del mismo grupo guardan la misma cadena (con el
  código anterior, cada uno la suya), y una décima, que `AddGroupText`, `AddNumber` y `TextComposer.Add(StringBuilder)` dan el
  mismo texto que `GroupText`, `Number` y la cadena del `StringBuilder`, con cada clase de infectado y
  sin clase en tamaños de −1 a 300, con cifras con medios y negativas, y con un búfer vacío, nulo, de
  varios trozos y recortado;
- los partes del centro de control de rutas y los rótulos que deja en el plano dicen palabra por
  palabra lo que decía su concatenación: en tres días de red, con dos bloqueos en cola de los
  zapadores y el segundo priorizado por el mando, las tres rutas de PN y las dos de AD cerradas hasta
  aislarlos, un bloqueo despejado en una ruta que sigue cerrada, la reapertura del puente de PN y
  avistamientos en la carretera de contención hasta la alerta de actividad hostil, los tres primeros
  de cada clase (el parte de rutas con rutas cerradas y puestos sin ruta terrestre, «PN, AD»,
  aparte) y cuántos hay de cada una; con el riesgo logístico a cero, todos los puestos empatan a
  0 % y el parte da como mayor riesgo el primero, PN, con su camino, también con AD aislado. Las dos
  pruebas pasan también con el código anterior, y una tercera comprueba que los avistamientos de una
  misma ruta comparten su rótulo (con el código anterior, cada uno el suyo);
- los partes del taller del parque dicen palabra por palabra lo que decía su concatenación: una
  reparación y una revisión pedidas a mano, la segunda en cola hasta que queda libre el foso; una
  reparación sin repuestos, en espera hasta que llegan; una reparación con revisión sin rodamientos
  ni filtros, que aplaza la revisión; dos unidades paradas y tres con la revisión vencida en el
  parte; la política automática con una unidad fuera de servicio, otra bajo el umbral y otra con la
  revisión vencida, y la que entra por la revisión con el chasis al 80 % y lo repara de paso; dos
  reparaciones a la vez en dos fosos, que recuperan más de un chasis entero en el parte («100 %+»), y
  un parte con una unidad fuera de servicio en el parque y otra en el taller, que no cuenta; los tres
  primeros de cada clase y cuántos hay de cada una. La prueba pasa también con el código anterior.

En las cuatro de investigación y doctrina, la forma vuelve a decir que el panel está oculto al refrescar sin partida.

Además, cuarenta y una pruebas existentes comprueban algo más: los paneles de industria dicen con la otra
notación lo mismo que uno recién creado y conservan la cadena tras un ciclo si no cambia; el tablero
conserva tras un ciclo el resumen de puestos que no cambia y recompone con una orden; sus líneas de
la red y del reciclaje dicen ciclo a ciclo lo mismo que la concatenación de siempre, con sobrecarga,
apagón, gasóleo y remesas suspendidas y reanudadas, y la de la red también con líneas deslastradas
(que es además sobrecarga) y con un grupo que quema gasóleo; la de almacenes, con dos depósitos en
alerta; la de depósitos avanzados no abre la lista sin ninguno operativo, y la del puente aéreo no
nombra aislados sin ninguno; la clave de un grupo electrógeno es la
misma cadena en cada lectura, el motivo de espera del puente aéreo automático conserva su cadena en
las evaluaciones siguientes, el ajuste de la jefatura logística sigue diciendo su motivo, la forma
del monitor del frente se guarda y sigue al orden de las tarjetas, y los paneles de depósitos
avanzados, puente aéreo y radio de tránsito conservan su texto al repetir el refresco. Los de la red
eléctrica, la recogida de vainas y el muelle conservan el suyo y siguen el gasóleo, las vainas del
patio y los palés en muelle cambiados fuera del ciclo. Las recompensas, la investigación, los
contratos, las obras de vías, el gabinete y los incidentes no recomponen con un artículo o un
contador que no leen (los incidentes siguen el combustible de su coste, el gabinete habilita una
orden autorizada fuera de un ciclo, y las obras no recomponen mientras faltan las mismas unidades
enteras), y el plano sigue los palés que lee su panel de convoyes después de recomponer por una capa
sin él. Siete de órdenes permanentes, tiempo de combate y escoltas comparan el parte entero de la
orden (por existencias, por servicio, por repuestos, por gasóleo, por tiempo de combate y vencida),
el de formación de su convoy y los avisos de escolta, donde antes comparaban un trozo. El parte
diario de la Jefatura de Operaciones nombra sus sectores como la concatenación de antes, también en
un día sin nada que contar («TODOS EN VERDE»). Cinco de la red eléctrica y dos del gasóleo comparan
el parte entero de la sobrecarga, el rearme, el deslastre y su fin, la subestación saturada, los
grupos parados sin gasóleo o en la reserva de la flota, el gasóleo repuesto y el cupo del Alto Mando
(con el enlace y con litros perdidos), los de la red con su precedencia y el cupo con su canal,
donde antes buscaban un trozo; la del deslastre desconecta además dos líneas, que el parte nombra en
el orden en que se construyeron. Tres de la guarnición comparan el parte entero del alta que devuelve
un herido a su escuadra, el de su incorporación y el del alta que pasa a la reserva, el de la llegada
de los reemplazos del Alto Mando con los desviados y el de la cobertura de un sector por orden, donde
antes buscaban un trozo.

En la suite sin cabeza, las fases 3, 4 y 5 (campaña 2) comprueban que refrescar sin cambios un panel ya
compuesto no asigna memoria ni altera la partida, el reloj incluido. Los de líneas, salvamento,
depósitos avanzados, puente aéreo, radio de tránsito, red eléctrica, recogida de vainas y muelle
pueden estar ocultos si la partida aún no los tiene autorizados.

La comprobación del parte de rendimiento de la 0.0.79 (escenario `Performance`) pedía que el parte
nombrara las recolecciones en plural. Con exactamente una recolección en la ventana de 10 s el parte
escribe «1 RECOLECCIÓN», y la comprobación fallaba, también en la base. Ahora acepta las dos formas.

La comprobación de memoria de la respuesta de emergencia de la 0.0.82 (escenario `Emergency`) medía
también la primera llamada de `EmergencyFeedback.Step`. Esa llamada puede preparar en el hilo medido
lo que usa (4160 B en una suite completa con la máquina cargada, 0 B en otras), según el momento del
compilador en segundo plano, y la comprobación fallaba a veces sin que cambiara nada. El escenario ya
llamaba una vez a `Observe` antes de medir; ahora llama también a `Step` con 0 s, que no cambia nada.

La comprobación del coste de los ajustes de la 0.0.71 (escenario `CommandSettings`) medía una sola tanda
de 200.000 lecturas, que debían quedar por debajo de 200 ns cada una. Con el mismo código y la máquina
en reposo, una tanda daba 120-170 ns o 210-350 ns según la ejecución, también en la base: la tanda
puede correr antes de que el compilador optimice lo que lee. Ahora mide cinco tandas y se queda con la
mejor, y cuenta la asignación de las cinco, que sigue en 0 B. En ocho ejecuciones seguidas da 130-145 ns.

La comprobación de integridad del código de campaña de la 0.0.83 (escenario `Transfer`) pedía que se
rechazara cada uno de 240 caracteres cambiados al azar. Pero DEFLATE admite a veces otro código para
el mismo documento: el carácter cambiado lleva una referencia hacia atrás a otra copia de los mismos
bytes, y la partida sale intacta, con su CRC. Con el número de versión de esta rama dentro de la
partida, uno de los 240 cae en ese caso y la comprobación fallaba sin que la partida cambiara. Ahora
un carácter alterado pasa solo si el código se rechaza o si da el documento original carácter a
carácter, y la línea del escenario cuenta aparte los que dan la misma partida.

La comprobación del coste de la recuperación de la 0.0.92 (escenario `Absence`) pide que ningún
cuadro de la recuperación pase de 60 ms, y deja fuera los cuadros con una recolección completa del
montón. Tras la suite entera, el montón guarda la basura de los escenarios anteriores (unos 160-210 MB,
con 2,3 MB vivos en la base y en esta versión), y la pausa de una recolección parcial llevaba un
cuadro a 60-69 ms, también en la base sola: 68,6 ms en la 0.0.92, con una recolección de la
generación 1 en ese cuadro, 60,4 ms en la 0.0.93 y 62,4 ms en la 0.0.94. Ejecutado solo, el
escenario no pasa de 27 ms en la base ni en esta versión. Ahora descuenta también la pausa de las
recolecciones parciales, y su línea dice la mayor.

Dos pruebas de esta versión siguen los cambios de la 0.0.86: sin muelle, la orden de palés espera
«SIN CAJAS DE LOS CALIBRES…» con el polvorín vacío, y el mapa de rutas se abre con la autorización
del centro de rutas, que ya no sigue al muelle.

Con las 0.0.87 y 0.0.88 de la base: la prueba de los motivos de espera de las órdenes deja PN con 2
cajas de 9MM para que la orden venza con el llenado por días de consumo, y la puerta del repliegue
firma también el máximo de la campaña, su hora, su punto culminante y lo que otros servicios
ingresarán al repliegue, que el panel lee desde la 0.0.88. La prueba del panel del repliegue lo
comprueba con cada uno restaurado fuera de un ciclo.

Con la 0.0.89 de la base, que también recorre sin asignar el registro de modificadores y los
contadores de campaña para su inspección horaria: el registro conserva su lista ordenada de
fuentes con sus efectos, que recorren las sumas y ahora también la inspección, y sigue sin copiar
los efectos de una fuente que vuelve a aplicarse sin cambios; los contadores llevan la lista de
claves en orden de alta de la base junto a su revisión y sus lecturas.

Con la 0.0.91 de la base, que también deja de copiar los efectos de una fuente que vuelve a
aplicarse sin cambios y precalcula las claves de capacidad de cada familia de almacenamiento: se
conserva lo de este trabajo, que ya hace las dos cosas. El panel de munición compone sus textos
como aquí y suma la tabla de rendimiento por calibre de la base; su forma cuenta también las
escuadras pesadas, como la de la base. La prueba de la base que mira el gasto del sector después
de un disparo fuera de un ciclo lo mira al pasar el minuto, porque el frente recompone en el minuto
o por una orden. Las 11 pruebas nuevas de la base pasan; solo esa cambia.

Con la 0.0.92 de la base (progreso fuera de línea): la pestaña ARCHIVO compone sus filas como aquí
y suma la fila RÉGIMEN DE AUSENCIA de la base; su parte de ausencia dice, como en la base, si el
cómputo sigue en curso y si hay parte que volver a abrir. La prueba de ARCHIVO compara ya con las
filas de la 0.0.92. Las 9 pruebas nuevas de la base pasan, y la base no mueve las líneas de coste de
la tabla (como mucho 0,3 B) ni el escenario de estrés.

Con la 0.0.93 de la base (auditoría de persistencia y migración): el parte de migración de la pestaña
ARCHIVO escribe sus renglones como en la base, con la ayuda `Row`, que este trabajo había quitado al
componer las filas. Las 15 pruebas nuevas de la base pasan, y la base tampoco mueve las líneas de
coste (como mucho 0,1 B) ni el escenario de estrés.

Con la 0.0.94 de la base (pulido final de textos militares): los textos compuestos de este trabajo
dicen lo que dice ahora la base. Los millares van con espacio en la munición, los honores, el plano
estratégico, los contratos y la notación completa del formateador; el signo de porcentaje va separado
en el formateador (también «--- %»), los modificadores, MANDO, la dirección de producción, el muelle,
las estaciones manuales, el tablero y los depósitos; y salen «MÁX.» y «−MÁX.», «N.º», «LLEGADA» en
vez de ETA, «MÍN.» y «MÁX.» en las tendencias, «EXISTENCIAS» en vez de STOCK, el calibre «7.62MM» y
la marca «■» de las fases hechas del plan de apertura. Las pruebas que rehacen el texto de la base lo
rehacen como la 0.0.94, y las de este trabajo siguen a la base en la orden AMX (antes AMP) y en los
códigos que salen de las letras de su nombre. La línea de diagnóstico del tablero ya pasa de los 128
caracteres con que empieza el búfer de un panel, que crece una vez: su prueba empieza con búfer de
sobra. La base tampoco mueve las líneas de coste (como mucho 0,1 B) ni el escenario de estrés.

Con la 0.0.95 de la base (escenario y dificultad seleccionable): el panel del repliegue compone como
aquí el escenario de la campaña siguiente y la etiqueta de escenario de cada expediente; la amenaza,
la fase siguiente con el adelanto del escenario; y el plan de apertura, la leyenda del apoyo recortada
por el escenario, con el mismo texto que la ayuda `Legend` de la base. Las puertas del repliegue y de
la amenaza vigilan también el escenario y su adelanto. Las 16 pruebas nuevas de la base pasan sin
cambios. La base sube la línea de la partida completa: de 123,4 a 182,9 B por ciclo en la base, y de
37,9 a 60,6 con este trabajo; la reserva de repuestos sin asignar de más (arriba) la deja en 56,7,
los partes de la red de tránsito en un búfer (arriba), en 54,5, y las salidas de las órdenes
permanentes en un búfer (arriba), en 50,6; el resto de la subida sigue a la trayectoria nueva de la partida, con más salidas de convoy y órdenes en
el tramo medido. Las demás líneas se mueven como mucho 2,1 B.

Suite sin cabeza: 875/875 conformes.

## 0.0.95: Escenario y dificultad seleccionable

- **Escenarios de campaña** (`scenarios.json`, `Data.ScenarioCatalog`, `ScenarioValidator`):
  - Tres escenarios de grado creciente:
    - ESTÁNDAR (ESD, grado 1): la campaña de referencia, sin ajustes.
    - DESGASTE SEVERO (DSV, grado 2): existencias iniciales al 70 %; la amenaza se adelanta una jornada.
    - CRISIS TOTAL (CRT, grado 3): la mitad de las existencias y del apoyo del Alto Mando; la amenaza se adelanta dos jornadas.
  - 13 reglas, repartidas en los párrafos EJECUCIÓN, LOGÍSTICA y MANDO de la orden de operaciones:
    - presión enemiga, adelanto de las fases, apoyo de la reserva del Alto Mando y bajas;
    - relevos, consumo de los puestos, riesgo en ruta y gasóleo de convoy;
    - desgaste de flota y de maquinaria, averías de línea y rendimiento del salvamento;
    - valoración de los méritos: +30 % en DSV y +45 % en CRT, como compensación del Alto Mando.
  - El validador exige:
    - un solo escenario de referencia, sin ajustes y con todas las existencias;
    - grados y códigos únicos;
    - existencias entre el 30 % y el 100 %;
    - ajustes en el sentido que endurece su regla;
    - la compensación en todo escenario más duro que el de referencia.
- **Elección y orden de operaciones** (`ScenarioState`, `ScenarioSystem`, `SelectScenarioCommand`, `ScenarioService`):
  - La consola abre cada campaña en pausa, con la capa de elección del escenario. El escenario solo se elige antes del primer ciclo.
  - Al confirmar:
    - se rehacen las existencias iniciales de la Base Central;
    - rigen los ajustes desde el primer ciclo;
    - el Alto Mando transmite una sola vez la ORDEN DE OPERACIONES: situación, misión y cada regla con su valor.
  - Sin elección, el primer ciclo fija ESTÁNDAR. Después el escenario ya no cambia, y una segunda orden se deniega con su motivo.
  - La amenaza adelanta sus fases y el plan de apertura escala su apoyo según el escenario.
- **Repliegue y campaña nueva** (`RegroupService`, `CampaignService`):
  - Al replegarse, el mando elige el escenario de la campaña siguiente. La hoja de servicios anota el de la campaña cerrada (DSV, CRT).
  - La orden CAMPAÑA NUEVA abre una campaña con el escenario elegido, semilla nueva y sin legado. Antes deja un guardado de respaldo.
  - La pestaña ARCHIVO consulta la orden de operaciones en vigor.
- **Persistencia**:
  - El escenario se guarda con la campaña y se restaura con sus ajustes, sin reescalar las existencias.
  - Un archivo anterior a 0.0.95 sigue con ESTÁNDAR fijado y sin orden nueva.
- **Reserva de repuestos de la dirección** (`DirectorateOperations.SpareParts`, contador `ind.dir.crews`):
  - Con las órdenes delegadas, la dirección mantiene en Base Central los repuestos que piden:
    - las revisiones en curso o vencidas;
    - las líneas averiadas;
    - como mínimo, la mayor reparación de la planta.
  - Si faltan, manda cuadrillas al taller manual a fabricarlos y lo anota en el diario: «ORDEN: RESERVA DE REPUESTOS: 3 DE 4. CUADRILLAS A FABRICACIÓN DE REPUESTOS, RECOLECCIÓN DE CHATARRA».
  - Corrige el diagnóstico de 0.0.92: la planta desatendida no se atascaba por el techo del polvorín.
    - Las líneas averiadas esperaban repuestos que nadie fabricaba.
    - La línea de taller necesita una autorización que la campaña no concede.
  - Ahora una ausencia de 8 h fabrica 272 000 cartuchos, frente a 119 200 en 1 h. Antes fabricaba 59 200 en los dos casos.
- **Balance de los depósitos de los puestos** (`OutpostUpkeepLine`):
  - Cada línea de sostenimiento anota lo perdido con el depósito al caer el sector y lo sacado por las evacuaciones. Se guarda con la línea y entra en la huella.
  - La campaña de fase 3 cuadra, por artículo, lo entregado con lo consumido, lo perdido, lo evacuado y lo que queda. Con la reserva de repuestos cae un sector en esa campaña, y antes la comprobación no descontaba lo perdido.
- **Primer prestigio reajustado** (`prestige.json`, `tree.json`):
  - Con la reserva, la campaña 1 sostiene la planta y culmina en la jornada 8 con la semilla por defecto.
  - Cada expediente en archivo da ahora, hasta 50:
    - +1.5 % de cadencia de las líneas y del taller manual (antes +1 %);
    - +2 % de estudio;
    - +0.25 % de eficacia de fuego (nuevo).
  - La norma CADENCIA DE LAS LÍNEAS da +15 % por grado (antes +10 %). Cinco expedientes rinden el doble en el árbol que en archivo.
  - A la jornada 7, con las semillas 11 y 22, el árbol fabrica el 90 % y el 86 % de lo que fabrica el archivo. En 0.0.91 fabricaba el 66 % y el 94 %.
- **Verificación**:
  - Escenario sin cabeza `Scenarios` (31 verificaciones), con tres semillas a la jornada 7:
    - contactos y bajas crecen con el grado (573 / 727 / 873 y 107 / 152 / 195);
    - sectores caídos: 0 / 3 / 6;
    - DSV y CRT fabrican el 81 % y el 87 % de ESD;
    - CRT sigue en marcha con sectores en pie;
    - sostener DSV vale más expedientes que ESD (49.15 frente a 45.53);
    - guardado, archivo anterior, repliegue y campaña nueva.
  - `Absence`: nueva verificación PLANTA DESATENDIDA, 26/26.
    - La medición del coste compacta el montón antes de cada recuperación.
    - En la batería completa, lo que dejaban los escenarios anteriores alargaba una recolección menor hasta 80-100 ms.
    - Ahora el cuadro más largo es de 18 ms.
  - `LatePhase`: la medición de cada campaña 2 llega a la jornada 9.
    - Semilla por defecto: 28/28.
    - Semilla 11: 4 verificaciones de la campaña 2 sin cumplir.
      - Archiva 13 expedientes en vez de 15.
      - No alcanza el máximo media jornada antes.
      - No gana 2 expedientes de valoración.
      - Sin repliegue, la campaña 1 recupera su máximo.
    - Semilla 22: 2 sin cumplir. No alcanza el máximo media jornada antes y no gana 2 expedientes de valoración, aunque el archivo vale 1.65 expedientes más que el control y el árbol 2.05.
  - 1236 pruebas unitarias: nuevas `ScenarioTests`, la prueba de la reserva de repuestos en `DirectorateTests` y la del balance del depósito de un puesto evacuado y caído en `EvacuationTests`.

## 0.0.94: Pulido final de textos militares

- **Norma de redacción** (`style.json`, `Data.StyleCatalog`, `StyleValidator`):
  - Cinco secciones: TONO, ORTOGRAFÍA, VOCABULARIO, CIFRAS Y UNIDADES, y ABREVIATURAS Y CÓDIGOS.
  - 70 formas vetadas, cada una con la forma que se usa en su lugar:
    - anglicismos y jerga de videojuego: STOCK, ITEM, SLOT, TICK, BONUS, UPGRADE, COOLDOWN, WAVE, LOOT, SPAWN, ETA y otros;
    - palabras escritas sin su tilde: LOGISTICA, VEHICULO, MUNICION, LINEA, DEBIL y otras.
  - Diez patrones:
    - -CIÓN sin tilde;
    - millares con coma;
    - calibre separado de la cifra;
    - % pegado a la cifra;
    - HRS;
    - MÍN. y MÁX. sin punto;
    - Nº;
    - espacio antes de la puntuación;
    - tres puntos.
  - 16 homógrafos que difieren solo en la tilde y son correctos los dos: PERDIDA y PÉRDIDA, CAMBIO y CAMBIÓ, MIN y MÍN, entre otros.
  - Literales exentos: el identificador del formato de archivo y los archivos que enumeran las propias formas vetadas.
  - El validador rechaza:
    - una expresión que no compila;
    - un homógrafo que difiere en algo más que la tilde;
    - una forma vetada y admitida a la vez;
    - una familia sobre un campo que no existe;
    - secciones sin reglas.
- **Cuadro de abreviaturas**:
  - Once familias leen 285 abreviaturas de los documentos que citan: material, indicativos, unidades, niveles, órdenes, áreas, renglones del registro, series de tendencia, resumen de ausencia, ficha técnica y empleos.
  - Regla de los códigos: empiezan por la inicial de una palabra significativa del nombre, y el resto de sus letras siguen en orden (CMB en COMBUSTIBLE, PSP en PRODUCCIÓN SIN PARADAS).
  - Regla de los truncamientos: la palabra se corta y se conserva su tilde (MÁQ., INTEG.). Cada palabra se abrevia de una sola manera.
  - La misma abreviatura no nombra dos conceptos, salvo que el cuadro lo respalde.
  - 32 entradas de cuadro para unidades, redes de radio, eslabones de la cadena, teclas y siglas compartidas.
- **Renombrados en el catálogo** (cada código antiguo incumplía la regla o chocaba con otro):
  - Cajas: B09/B55/B76/B12/BAT/BMO pasan a CJ09/CJ55/CJ76/CJ12/CJAT/CJMO.
  - Cámara de víveres VIV, patio de acopio PAC y polvorín PVN: dejan de chocar con los palés AT y la pólvora.
  - Conato de incendio CNI; PRODUCCIÓN SIN PARADAS PSP; vigilancia VRC; patrulla motorizada PTM.
  - Archivo del Alto Mando AAM, contratos CAM y reconocimiento RCN en el cuadro de mando.
  - Helada HLD, ALERTA MÁXIMA AMX, repliegue RPL, CRUZ AL MÉRITO MILITAR CMM.
  - Diecisiete abreviaturas del Registro y otras tantas de TENDENCIAS pasan a truncamientos con punto: MUN., MÁQ., INTEG., M.RET., etc.
  - Renglones de ausencia CAÍDOS, y COMB., DETENC., PERD. e INTEG. en la ficha técnica.
- **Textos corregidos en toda la consola**:
  - Tanto por ciento separado de la cifra en 25 formatos de código y en cuatro catálogos («76 %»).
  - Millares con espacio en todos los formatos (1 200, 52 800), antes con punto en cinco estados y con coma en la notación completa.
  - LÍMITE DE STOCK pasa a LÍMITE DE EXISTENCIAS. ETA pasa a LLEGADA en la red de tránsito.
  - Calibre unido a la cifra (9MM, 81MM, 7.62MM).
  - N.º, MÍN. y MÁX. con punto; infinito como MÁX.
  - × en lugar de ✕ y ■ en lugar de ✓.
  - Pestañas compactas como truncamientos: IND., LOG., PERS., INV., DOCT., ARCH., HON., TEND.
  - Red de combate CBT y eslabón FAB en la cadena de suministro.
  - La ranura de origen se nombra RANURA DE ORIGEN, no SAVE-ORIGEN.
  - Fuentes del glosario con nombre en castellano: SECTORES, EMPLEOS, ARTÍCULOS y las demás.
- **Ayuda: ABREVIATURAS Y CÓDIGOS**:
  - Sección general del glosario, sin pestaña.
  - Términos NORMA DE REDACCIÓN y CUADRO DE ABREVIATURAS.
  - 135 fichas derivadas del cuadro. Cada una da el significado y qué nombra: «Orden ejecutiva del mando.», «Columna del Registro de campaña.».
  - Solo reclaman el código: el significado sigue siendo prosa.
  - Cada ficha cuelga del término CUADRO DE ABREVIATURAS, y la sección remite a FICHA TÉCNICA y TRC: el glosario sigue siendo un solo grupo de 401 fichas.
  - Un código con término o ficha propia (TRC, indicativos de sector) no se repite.
- **Censo de textos** (`Presentation.StyleGuide`, `TextCensus`):
  - La guía aplica el tono y la norma a un texto completo o a un fragmento de código.
  - El censo recorre:
    - los catálogos, campo a campo;
    - los literales de las 580 fuentes de Scripts, con cadenas literales e interpoladas y sin comentarios;
    - los modelos de la consola, por reflexión;
    - el diario.
  - Informa de faltas, de parejas de formas que difieren en la tilde sin declarar y de códigos cortos sin cuadro.
- **Pruebas**:
  - `StyleTests`: norma y cuadro cargados, cada falta con su regla y su corrección, textos militares que pasan, fragmentos y extractor de literales, reglas de códigos y truncamientos, validador con siete mutaciones, y censo de catálogos y fuentes sin faltas.
  - Glosario: diez secciones, 113 términos y 288 fichas.
  - Las pruebas existentes, ajustadas a los nuevos textos y códigos.
- **Escenario `Wording`**:
  - Censo estático: 2 990 textos de catálogo y 8 008 literales, con cero faltas, cero variantes y cero códigos sin cuadro. Ninguna falta en las abreviaturas.
  - 145 códigos explicados en la ayuda.
  - Campaña de tres jornadas con 72 recorridos de la consola por las 11 pestañas, 1 644 fichas de ayuda, la paleta y 36 fichas técnicas. Se censan 12 961 textos de consola y diario, sin una falta.

## 0.0.93: Auditoría completa de persistencia y migración

- **Catálogo de persistencia** (`persistence.json`, `Data.PersistenceCatalog`, `PersistenceValidator`):
  - Seis secciones: NÚCLEO Y REGISTROS, ECONOMÍA Y PERSONAL, INDUSTRIA, LOGÍSTICA, FRENTE, y MANDO Y DOCTRINA.
  - 64 registros de partida, cada uno con su clave, su nombre para el mando y la versión en que entró en el archivo.
  - Nueve llevan la marca de legado: los que pasan a la campaña siguiente (doctrina, árbol, cuadro de veteranos, condecoraciones, registros, contratos, Jefatura, cuadro de mando y prestigio).
  - Un registro retirado: la sonda del banco de pruebas.
  - El validador rechaza:
    - claves mal formadas o repetidas;
    - una versión de alta posterior a la versión en curso;
    - secciones sin registros;
    - un retirado con legado, o con la baja anterior al alta.
- **Auditoría de carga** (`SaveSystem.SaveAudit`):
  - Cada carga coteja el archivo con la partida restaurada, registro a registro y campo a campo.
  - Cada registro queda clasificado: restaurado, nuevo (entró después del archivo), ausente (el archivo ya debía llevarlo), descartado, conservado, retirado o sin catalogar.
  - Un campo que falta con valor por defecto es un recorte; con valor, una pérdida.
  - Avisa de enteros de 64 bits que la coma flotante no guarda exactos.
  - Veredicto: PARTIDA ÍNTEGRA, ÍNTEGRA CON RESERVAS o PARTIDA CON DAÑOS.
- **Recarga de comprobación**:
  - Para archivos de otra versión, la partida restaurada se vuelve a archivar y se arranca un gemelo desde ese texto.
  - Se comparan la huella, la huella por partes y el legado de campaña.
  - `GameManager.ComputeStateHashParts` da la huella por subsistema, azar y servicio para localizar una divergencia.
- **Copia de origen**:
  - Al cargar un archivo de otra versión, el original se guarda tal cual en la ranura SAVE-ORIGEN antes de la primera reescritura.
  - Una carga posterior de la misma versión no la toca. La importación no la escribe.
- **Archivos de una versión posterior**:
  - Los registros que esta versión no sabe leer se conservan sin lectura y el archivo siguiente los reescribe tal cual.
  - `GameVersion.Compare`, `IsNewer` e `IsOlder` ordenan versiones por componentes (0.0.9 antes que 0.0.10).
- **Corrección: centinelas de 64 bits**:
  - El plazo «sin cambio» del parte meteorológico se guarda como 2^63 y volvía como el entero más negativo.
  - Los archivos anteriores a 0.0.81 daban otra huella al recargarse. La lectura de enteros ahora satura en ±2^63.
- **Parte de restauración**:
  - Un solo parte de rutina con la cuenta de subsistemas sin datos en el archivo, en lugar de un parte PRIORITARIO por cada uno.
  - El resumen de la auditoría sale PRIORITARIO para archivos de otra versión o con reservas, con sus hallazgos; de rutina en otro caso.
- **Consola: panel PARTE DE MIGRACIÓN** en ARCHIVO:
  - Filas: ORIGEN, REGISTROS, CAMPOS COTEJADOS, RECARGA, LEGADO DE CAMPAÑA, COPIA DE ORIGEN y VEREDICTO.
  - El legado da la campaña, los méritos, los expedientes codificados, los rangos del árbol, los veteranos y las condecoraciones.
  - Debajo, los registros nuevos por versión de alta y los hallazgos, en rojo si hay daños.
  - Glosario: PARTE DE MIGRACIÓN y COPIA DE ORIGEN.
- **Corpus de partidas** (`Tests/SaveCorpus`):
  - 38 partidas de 17 versiones publicadas, de 0.0.4 a 0.0.91 (1.1 MB).
  - Se eligieron entre 797 archivos generados con cada versión: la más avanzada, la de más expedientes codificados y la de más repliegues, nodos del árbol y veteranos.
  - Cada versión nueva añade las suyas.
- **Escenario sin cabeza `Persistence`** (10 verificaciones):
  - Las 38 partidas cargan con 359 827 campos cotejados: 0 perdidos, 0 alterados y 0 registros ausentes.
  - Legado íntegro en todas y el mismo en su recarga.
  - En las 19 con doctrina codificada, doctrina, árbol y cuadro de veteranos entran enteros en una campaña nueva.
  - Las 17 más avanzadas siguen 6 h junto a su recarga con la misma huella y la inspección de integridad limpia.
  - Las 23 anteriores a 0.0.81 recargan el plazo meteorológico intacto.
  - Copia de origen byte a byte; archivo de 0.2.0 con su registro desconocido conservado y reescrito.
  - Seis archivos dañados (truncado, byte cambiado, esquema futuro, tipo cambiado, sin participantes, vacío): con respaldo se carga la partida buena; sin él, el archivo se aparta. Ninguna excepción escapa.
  - Coste: unos 10 ms de auditoría y 16 ms de recarga por partida.
- **Pruebas** (`SaveCorpusTests`, 15):
  - corpus y catálogo frente a las claves de cada versión;
  - carga sin pérdida y recarga estable de cada partida;
  - paso del legado y continuación junto a la recarga;
  - centinelas de 64 bits y orden de versiones;
  - copia de origen, versión posterior, descartados y retirados;
  - registro ausente, pérdida, alteración y recorte;
  - archivos dañados;
  - parte por radio y panel de ARCHIVO.

## 0.0.92: Pruebas de progreso offline

- **Catálogo del parte de ausencia** (`absence.json`, `Data.AbsenceCatalog`, `AbsenceValidator`):
  - Cinco secciones: PRODUCCIÓN, CONSUMO, LOGÍSTICA, FRENTE y ALERTAS.
  - Cada renglón cita un indicador del registro y un modo: diferencia, nivel o mínimo con su hora.
  - Se abre por sector (integridad) o por calibre (munición disparada).
  - Ocho renglones con abreviatura forman el resumen de radio: FAB., DISP., ENTR., PERD., INTEG., BAJAS, CAÍDAS y FLASH.
  - Dos reglas de alto: CAÍDA DE SECTOR y ALERTA FLASH.
  - El validador rechaza:
    - una diferencia sobre un indicador que no es acumulado, o un acumulado leído como nivel;
    - una sección sin renglones;
    - abreviaturas de resumen repetidas;
    - una regla de alto que no vigila un acumulado;
    - opciones del régimen sin regla de alto.
- **Indicadores nuevos del frente**:
  - munición disparada total (`cmb.fired.total`) y por calibre (`fired:<calibre>`);
  - alertas abiertas y sin acuse;
  - los acumulados de alertas abiertas y de alertas que llegan a FLASH al abrirse, empeorar o escalar.
- **Recuperación por tramos** (`SaveSystem.OfflineCatchUp`):
  - El tiempo real desde el último archivo se simula a x1 con el mismo motor, hasta el límite.
  - Avanza en tramos que cierran minutos de campaña. Tras cada minuto anota los mínimos del parte y mira la regla de alto.
  - Con alto, se detiene al cierre del minuto del suceso, da el parte INMEDIATO y deja la campaña en pausa a la espera del mando.
  - Durante el cómputo solo los partes INMEDIATO y FLASH llegan a los destinos. El parte conserva por escrito los 200 primeros; el resto queda en el historial de radio.
  - `OfflineProgress.Run` la lleva de una vez. La carga puede dejarla pendiente para el anfitrión.
- **Libro de la ausencia** (`OfflineLedger`, `OfflineReport`):
  - Lecturas al salir y al volver, mínimos con su hora, y partes por precedencia.
  - Disparos por calibre, balance de existencias y resumen de radio.
- **Archivo**:
  - La cabecera lleva la velocidad del mando. La PAUSA SIN FOCO no cuenta como orden: se archiva la velocidad anterior.
  - Una campaña archivada en pausa no computa ausencia.
  - VELOCIDAD AL ABRIR «LA DEL ARCHIVO» restaura la velocidad archivada; hasta ahora no hacía nada.
  - Los archivos anteriores no llevan velocidad y computan como antes.
- **Ajustes de CAMPAÑA**:
  - RÉGIMEN DE AUSENCIA: CÓMPUTO COMPLETO, ALTO EN CAÍDA DE SECTOR (por defecto), ALTO EN ALERTA FLASH o SIN CÓMPUTO.
  - LÍMITE DE AUSENCIA: 1, 4, 8 o 24 h.
- **Anfitrión**:
  - La recuperación avanza en cada cuadro con 12 ms de presupuesto, seis minutos de campaña por llamada.
  - Mientras dura, la campaña no corre por tiempo real y no se archiva. Si el proceso se cierra a medias, el archivo sigue siendo el de antes y la próxima carga la recomputa.
  - Al terminar aplica la velocidad al abrir (salvo alto) y archiva.
- **Consola: PARTE DE AUSENCIA** (`Presentation.AbsenceModel`, `UI.AbsenceOverlayView`):
  - Panel a pantalla completa con la barra de avance y la hora de campaña alcanzada. No admite órdenes y no suena la red de audio.
  - Al cerrar el cómputo:
    - cabecera: tiempo fuera de línea, régimen, tramo de campaña, tiempo computado y no computado, alto y partes en red;
    - secciones del parte, con los cambios adversos en ámbar;
    - existencias en base;
    - partes INMEDIATO y FLASH recibidos.
  - ASUMIR EL MANDO (o ENTER) lo retira. La pestaña ARCHIVO muestra el régimen y VER PARTE DE AUSENCIA lo reabre.
  - Glosario: PARTE DE AUSENCIA y RÉGIMEN DE AUSENCIA.
- **Escenario sin cabeza `Absence`** (11 verificaciones):
  - Una campaña de dos días, con la dirección de producción, el Estado Mayor y 12 órdenes permanentes delegados, se archiva con reloj inyectado.
  - Se recupera por tramos tras 1 h, 8 h y 24 h reales (60 horas, 20 días y 60 días de campaña).
  - Cada recuperación se compara con un gemelo restaurado del mismo archivo y llevado minuto a minuto:
    - huella idéntica;
    - cada renglón (antes, después y mínimo);
    - disparos por calibre contra el total;
    - carga entregada, alertas, alertas FLASH y caídas;
    - partes FLASH, INMEDIATO, PRIORITARIO y RUTINA;
    - existencias artículo a artículo.
  - Tras 24 h: la integridad cae del 86 % al 0 % y caen los 6 sectores.
  - ALTO EN ALERTA FLASH para a las D+2 11:36 y ALTO EN CAÍDA DE SECTOR a las D+5 03:31, en el mismo minuto y con la misma huella que el gemelo.
  - La campaña archivada en pausa y el régimen SIN CÓMPUTO no avanzan ni un ciclo tras 8 h.
  - 24 h se recuperan en unos 8 s. El cuadro más largo es de unos 25 ms; solo las recolecciones completas del montón de .NET pasan de ahí.
- **Pruebas** (`AbsenceTests`, 9):
  - catálogo y validador;
  - tramos frente a una vez frente a juego continuo;
  - libro frente a contadores y partes;
  - alto en la primera caída;
  - pausa archivada y régimen SIN CÓMPUTO;
  - velocidad en la cabecera y archivos antiguos;
  - modelo del parte y pestaña ARCHIVO.
- **Pendiente para 0.0.95**: con la campaña desatendida, la planta se atasca porque el techo del polvorín frena las prensas mientras el empaque espera lotes completos. El parte lo muestra: la producción apenas varía entre 1 h y 8 h de ausencia.

## 0.0.91: Balance de escuadras pesadas y calibres

- **Coste de fabricación por artículo** (`Economy.Costing.ProductionCost`, servicio del módulo Economía):
  - Descompone cada artículo por su receta canónica hasta las materias primas. La receta canónica es la primera receta automática que lo da como producto principal (sin puestos manuales, muelle ni reciclaje); si no hay ninguna, la primera manual.
  - Da por unidad los minutos de máquina de toda la cadena y las materias primas consumidas. Un ciclo de recetas se corta tratando el artículo repetido como materia prima.
  - Por calibre da el coste de un disparo y el de la caja. El disparo cuesta más cuanto mayor es el calibre: 7.62, 0,27 min (caja de 400 en 109 min); 12.7, 1,32 min (caja de 100 en 132 min); granada de 81 mm, 38,1 min (caja de 4 en 153 min); cohete AT, 51,0 min (caja de 3 en 153 min).
- **Tasación de armamento** (`Combat.Ammunition.ArmamentAppraisal`, servicio del módulo Combate):
  - Referencia: un acceso guarnecido por una escuadra de fusileros. Para cada escuadra pesada calcula:
    - el fuego que añade frente a cinco clases de contacto: grupos, corredores, masas, oleadas y acorazados;
    - los disparos que gasta en cada contacto, con la misma regla del motor;
    - los minutos de máquina de esa munición;
    - el rendimiento: fuego añadido por infectado por cada 100 minutos de máquina;
    - el fuego por puesto: el mortero cubre todos los accesos y las armas de acceso solo el suyo, ponderado por la exposición del acceso más expuesto.
  - Contactos de referencia: la tirada de tamaño del motor de amenaza. Son grupos de 3 a 12 por el nivel de amenaza medio de los sectores y el tamaño de la clase, ×1,5 de noche, con los pesos de día (14,6) y de noche (18) y la vigilancia de cada uno (0,6 de día, 0,35 de noche). Los grupos nocturnos grandes llegan a masa. Las oleadas toman el tamaño medio de una oleada de horda.
  - Empleo de cada escuadra:
    - mejor rendimiento (R): la que más rinde entre las que añaden al menos un 15 % de fuego;
    - más fuego por puesto (P): la de mayor fuego por puesto entre las que rinden al menos la mitad que la mejor.
  - Una escuadra queda superada si otra es igual o mejor en todo (formación, fuego, fuego por puesto y coste en cada clase) y mejor en algo. Sin ningún empleo, su texto es «SIN EMPLEO PREFERENTE».
- **Gasto por contacto según el calibre** (`AmmunitionState.Bursts`, `Area`, `Groups`):
  - Contra un grupo disperso, las armas directas gastan una ráfaga por infectado: ×1,5 a corta distancia y ×(1 + 2·blindaje) contra acorazados.
  - Contra una masa, una ráfaga por cada tantos infectados como el área del calibre:
    - 12.7: 3, antes 1,5;
    - cohete: 5, antes 4;
    - granada: 12.
  - El contracarro reserva los cohetes para acorazados y masas: contra grupos dispersos tira solo con el arma personal, media escuadra.
  - El mortero tira granada a granada (ráfaga 1, antes 2), una por cada doce infectados, contra grupos a distancia y contra masas. No tira sobre un grupo disperso que ya está en la alambrada.
  - Cada acceso guarda su fuego directo (`FrontApproach.DirectFire`, `DirectArmorFire`): los contactos dispersos a corta distancia se resuelven sin el apoyo indirecto (`PerimeterSystem.FireAgainst` con distancia).
- **Balance del catálogo**:
  - Ametralladora media (7.62): ráfaga de 15 (antes 25). Queda como el arma económica contra grupos y corredores.
  - Ametralladora pesada (12.7): área 3 contra masas. Queda como el arma más rentable contra masas y oleadas.
  - Equipo contracarro:
    - fuego contra grupos 0,12 (antes 0,22) y contra masas 0,4 (antes 0,68);
    - dotación de 9 cohetes (antes 6);
    - área del cohete 5.
    - Deja de ser la respuesta barata a las masas y queda como el arma de los acorazados.
  - Mortero de 81 mm:
    - fuego contra grupos 0,16 (antes 0,24), contra masas 0,7 (antes 0,5) y contra acorazados 0,2 (antes 0,34);
    - granada con menos explosivo (0,8, antes 0,9) y pólvora (0,5, antes 0,8);
    - cuerpo con más chatarra (2,8, antes 2,4; 2,9 kg), de modo que la receta conserva la masa.
    - Queda como el arma que más fuego da por puesto contra grupos a distancia, masas y oleadas.
  - Resultado de la tasación: cada escuadra pesada tiene empleo y ninguna queda superada.
    - 7.62: R contra grupos y corredores, P contra corredores.
    - 12.7: R contra masas.
    - Cohetes: R y P contra acorazados.
    - Mortero: R y P contra oleadas, P contra grupos y masas.
- **Panel RENDIMIENTO POR CALIBRE** en la munición del FRENTE (`AmmunitionPanel.Armament`, `ArmamentLine`):
  - Contactos de referencia.
  - Por escuadra pesada:
    - minutos de máquina por disparo, por caja y del material de formación;
    - materias primas por caja;
    - fuego añadido y minutos por contacto en cada clase, con las marcas (R) y (P);
    - el empleo, con aviso si queda superada en todo por otra;
    - el gasto del sector seleccionado desde el enlace: escuadras, disparos y minutos de máquina.
  - Se compone una vez por tasación. La línea de gasto se rehace solo si cambian el sector, las escuadras o los disparos.
  - Al formar escuadras, cada forma pesada muestra su empleo. El mortero y el contracarro tiran «GRANADA A GRANADA» en lugar de «DISPARO A DISPARO».
- **Escenario sin cabeza `Calibers`** (10 verificaciones):
  - Imprime la tasación.
  - Ensayos de campo en la Estación de Ferrocarril con el motor real:
    - 60 partidas de 6 días: 4 clases de infectado × (sin pesada y 4 escuadras pesadas) × 3 semillas;
    - un pelotón de fusileros por acceso y la pesada en el acceso cortado (el mortero, en el asentamiento);
    - nivel de amenaza medio del frente, sin hordas, puestos abastecidos y vigilancia anulada;
    - las masas, a la mitad de contactos para que el sector sin pesadas no caiga.
  - Mide el desgaste que ahorra cada arma frente al ensayo sin ella: las de acceso, en su acceso y por contacto; el mortero, en todo el sector.
  - Resultados con la semilla por defecto (desgaste ahorrado y rendimiento por cada 100 minutos de máquina):
    - grupos: 7.62, 345 (13,8); 12.7, 440 (7,8); cohetes, 197 (8,0); mortero, 456 (13,3);
    - corredores: 7.62, 160 (6,5); 12.7, 191 (2,9); cohetes, 66 (4,6); mortero, 73 (5,5);
    - masas: 7.62, 557 (19,6); 12.7, 788 (25,1); cohetes, 491 (8,4); mortero, 1011 (21,7);
    - acorazados: 7.62, 110 (4,0); 12.7, 363 (4,1); cohetes, 602 (6,5); mortero, 17 (1,1).
  - Cada líder de la tasación es el mejor ensayo de su clase, en rendimiento y en fuego por puesto.
  - Verifica:
    - el coste por calibre;
    - que ninguna escuadra sobra;
    - el empleo de cada calibre;
    - el empleo tasado en el campo, con un margen del 10 %;
    - que cada arma ahorra desgaste donde tiene empleo;
    - que los cohetes no sirven contra masas y son los mejores contra acorazados;
    - que el mortero es el mejor contra masas y no aporta contra acorazados;
    - que la 12.7 supera a la 7.62 contra masas y la 7.62 a la 12.7 contra grupos y corredores;
    - puesto, munición y sector sostenidos;
    - el panel del FRENTE.
- **Tiempo Restante de Combate**: el parte de CRÍTICO da también la hora del perfil de fuego de 24 h cuando la adelanta en una hora o más («AGOTAMIENTO PREVISTO HACIA LAS 0722; CON EL PERFIL DE FUEGO DE 24 H, HACIA LAS 0300»).
  - Con ráfagas de 15, ZI entra en CRÍTICO a las 23:23 con la noche empezando: el consumo actual daba la hora con 2,7 h de retraso. La hora del perfil llegó con 1,7 h de margen.
  - El escenario `Endurance` mide el desvío frente a esa hora prudente y comprueba que el parte la da.
- **Asignaciones por ciclo**:
  - `StatKeys.StorageCapacity` devuelve claves precalculadas: la contabilidad ya no compone 46 cadenas cada vez que cambian los modificadores.
  - `ModifierRegistry.SetSource` no copia cuando la fuente repite sus modificadores.
- **Escenarios sin cabeza ajustados**:
  - `ExplosivesPlant` y `Palletizing` miden el coste en seis horas, no en una: un contacto del frente dentro de la hora medida (cohetes de ZI contra una masa, alerta del depósito y caída de moral) decidía el coste por ciclo.
  - `Garrison` anota los partes de formación durante la partida: el diario circular los había desplazado al cierre.
  - `FleetRepair` compara el riesgo de avería del parque al cierre (26,8 % sin taller frente a 13,7 % con taller). La media de campaña incluye los primeros días con los dos parques nuevos.
  - `LatePhase`: la 12.7 con área 3 gasta la mitad contra masas y el frente tardío aguanta más. Es el único cambio del catálogo que mueve la fase tardía: con el área 1,5, el escenario sale igual que en 0.0.90.
    - Sin repliegue, la campaña 1 queda a la jornada 10 en 13,89 frente a un máximo de 14,14, con 2 sectores perdidos. En 0.0.90 caía a 11,77. La comprobación pide ahora que no recupere el máximo y pierda sectores; ya no exige que caiga un expediente. Con tres semillas (por defecto, 11 y 22) se cumple en las tres; con el catálogo de 0.0.90, en una.
    - La campaña con árbol fabrica a la jornada 7 el 87 % de lo que fabrica la del archivo (antes, 113 %) y vale el 96 % de su valoración. La comprobación mide la valoración (al menos el 90 %) y deja para la fabricación un mínimo del 80 %.
    - Con las semillas 11 y 22 el árbol fabrica el 66 % y el 94 % del archivo; con el catálogo de 0.0.90, el 102 % y el 101 %. Queda anotado para el balance de dificultad de 0.0.95.
- **Pruebas**: `ArmamentTests` (11), con el ajuste de `AmmunitionTests` y `FireSupportTests` a la nueva regla de gasto.

## 0.0.90: Pruebas de estrés de simulación larga

- **Prueba de estrés de diez horas de juego** (escenario sin cabeza `Stress`, 9 verificaciones; opción `--stress-hours N` para otra duración):
  - Diez horas de juego a x1, es decir 36 000 s de simulación, 360 000 ciclos y 25 jornadas de campaña, en una sola sesión acelerada x100 a 60 cuadros virtuales por segundo (21 600 cuadros).
  - Usa la configuración real del juego, con incidentes tácticos aleatorios y tiempo dinámico.
  - Mando automático:
    - industria y logística del mando de fase media;
    - invierte el archivo en el nodo más barato disponible del Árbol Permanente;
    - solicita y confirma el repliegue al pasar el punto culminante (forzoso a las 12 jornadas si no llega).
  - La consola entera se refresca como en el juego: refresco rápido en cada cuadro, lento cada 15 cuadros, con rotación de pestañas.
  - Guardado automático cada hora de juego; a las horas 5 y 10 se carga y se compara la huella.
  - Cada hora de juego mide:
    - la memoria retenida tras una recolección completa;
    - el guardado y sus cuatro secciones más grandes;
    - el coste por ciclo y los cuadros p99 y máximo;
    - lo que asignan la simulación (por ciclo y por subsistema) y la consola (por cuadro, con la parte del refresco rápido);
    - el diario y la bandeja;
    - la dificultad de la hora: infectados, caídos, heridos, caídas de sector, hordas, emboscadas, sectores caídos y valoración.
- **Resultados con la semilla por defecto** (escenario solo; entre paréntesis, dentro de la batería completa, con el compilador ya caliente):
  - 4 campañas y 3 repliegues, todos tras el punto culminante:
    - campaña 1: repliegue a las D+7 05:01 (hora de juego 2,8), 10 EXD;
    - campaña 2: repliegue a las D+5 00:01 (hora 4,7), 8 EXD;
    - campaña 3: repliegue a las D+11 03:01 (hora 9,0), 17 EXD;
    - el mando adopta 4, 3 y 3 nodos del árbol en las campañas 2, 3 y 4.
  - Las tres campañas cerradas se liberan: ninguna sigue retenida por la consola, el guardado ni el núcleo.
  - Memoria retenida entre 4,7 y 5,7 MB (5,1 y 6,2 MB) durante las diez horas: sube con la edad de la campaña y vuelve a bajar en cada repliegue. La recta de las diez lecturas da +9 KB por hora de juego (estable).
  - Guardado:
    - entre 143 y 382 KB, según la edad de la campaña;
    - al abrir cada campaña, 88, 90 y 93 KB (el legado crece unos 2,5 KB por campaña y tiene tope);
    - sin repliegue, la campaña de 25 jornadas se estabiliza en 410–424 KB.
  - Coste: 44 µs por ciclo de media en la primera mitad y 21 en la segunda (16 y 19); el cuadro p99 no pasa de 3,6 ms (1,1 ms) tras la primera hora, frente a 16,7 ms de presupuesto a 60 Hz.
    - El cuadro más largo, 93 ms, es el primero, por la compilación (10,6 ms).
    - Los cuadros del repliegue duran 34, 21 y 5 ms (4,1 ms cada uno).
  - El diario se mantiene en su capacidad (1024) y la bandeja en su tope (80).
  - Curva de dificultad en diente de sierra:
    - dentro de cada campaña los infectados por hora crecen: 368 → 1589; 0 → 726; 0 → 766 → 1364 → 1493 → 1607;
    - cada repliegue la reinicia;
    - sin repliegue, los seis sectores caen antes de la jornada 18 y el frente se queda quieto.
  - Guardado y carga a las horas 5 y 10 con la misma huella; inspecciones de integridad sin faltas.
- **Vigilancia de la memoria retenida en el juego** (`Core.Diagnostics.HeapWatch`, `PerformanceMonitor.HeapProbe`, `FullCollectionProbe` y `Heap`):
  - La memoria ocupada leída justo después de una recolección completa se acerca a la que la partida retiene.
    - El monitor solo la lee al cerrar un cuadro en que hubo una recolección completa; sin esa sonda, tras cualquier recolección.
    - En un recolector por generaciones, tras una parcial queda la basura de las generaciones viejas; en un recolector sin generaciones toda recolección es completa.
  - `HeapWatch` (C# puro, sin asignaciones):
    - guarda el suelo de cada tramo de un minuto (la menor lectura) en un anillo de 30 tramos;
    - ajusta una recta de mínimos cuadrados;
    - da veredicto desde 5 tramos: estable si la variación en la ventana no supera 512 KB ni el 5 % del suelo medio; si no, crece o desciende.
    - Un diente de sierra de campañas que se liberan no se lee como deriva.
  - El anfitrión da a cada núcleo que abre (repliegue, carga, importación) la misma vigilancia, y su reloj sigue a lo largo de toda la sesión.
    - Sondas: `GC.GetTotalMemory(false)` y `GC.CollectionCount(GC.MaxGeneration)`.
  - AJUSTES DE MANDO · RENDIMIENTO, línea MEMORIA:
    - añade · RETENIDA 5.7 MB TRAS RECOLECCIÓN · ESTABLE EN 4 MIN, o CRECE / DESCIENDE N KB/MIN EN M MIN;
    - mientras tanto, TENDENCIA EN MEDICIÓN (n/5 TRAMOS), o RETENIDA SIN LECTURA TRAS RECOLECCIÓN.
  - En la prueba de estrés el parte del juego coincide con la medición forzada: 5,7 MB, estable.
- **Asignaciones que crecían con la edad de la campaña, corregidas**:
  - Taller del parque móvil (`log.repair`):
    - antes, cada minuto de simulación recomponía el motivo de espera de cada trabajo en cola (EN COLA, n.º PARA FOSO; SIN MATERIAL: FALTAN …) y volvía a planificar el aplazamiento de la revisión;
    - su asignación subía de 90 a 320 B por ciclo según se alargaba la cola;
    - ahora cada trabajo lleva una firma, sin guardar, del puesto o de lo que falta de cada material en unidades enteras (como dice el parte); el texto y el aplazamiento solo se recalculan si la firma cambia;
    - 79 B por ciclo en la misma hora, con la campaña idéntica (mismos infectados, memoria y huella).
  - Tablero de alertas de la consola (`AlertBoardModel`):
    - se recompone cada minuto de simulación;
    - ahora reutiliza la lista de orden, el comparador, los prosignos y un único `StringBuilder`, y cada texto (edad, siguiente paso, línea, banda, cabecera y estadística) solo crea cadena si cambió;
    - el refresco rápido de la consola baja de 9,7 a 5,7 KB por cuadro a x100 en la hora más cargada.
  - `Core.Text.TextCompose`: enteros, ceros a la izquierda y minutos ("1 H 05 MIN") cifra a cifra sin asignar en .NET ni en Mono; `Commit` deja la cadena anterior si el texto es el mismo.
  - La caché de claves de serie de la bandeja de avisos sobrevive a repliegues y cargas, y ahora se vacía al llegar a 256 entradas.
- **Lo que queda medido y sin cambio**:
  - La simulación asigna 60–300 B por ciclo según la carga de la campaña: radio, convoyes, órdenes permanentes y taller, en partes y eventos.
  - Con la consola entera refrescándose a x100, entre 6,6 y 17,6 KB por cuadro, casi todo en el refresco lento de los paneles.
  - A x1–x4 el tablero de alertas y los paneles se recomponen entre 15 y 100 veces menos.
- **Pruebas**:
  - `MemoryWatchTests` (8):
    - veredicto solo desde 5 tramos;
    - suelo por tramo y anillo de 30;
    - crecimiento, descenso y diente de sierra;
    - nuevo tramo al cambiar su duración;
    - el monitor lee solo tras una recolección completa, y la vigilancia compartida sigue su reloj;
    - sonda que falla, retirada;
    - parte de rendimiento con la retenida y su tendencia;
    - números y minutos iguales a los partes, sin asignar.
  - `RepairTests`: el motivo de espera conserva la misma cadena mientras no cambian el puesto ni la falta, y la recompone cuando llega material.
  - Escenario sin cabeza `Stress` registrado al final de la batería. `IntegrityWatch.Release` hace la inspección final de una partida que se retira antes de cerrar y deja de retenerla.

## 0.0.89: Auditoría de economías y exploits

- **Inspección de integridad del estado** (`Core.Diagnostics.IntegrityInspection`, `IIntegrityParticipant`, `IntegrityLabel`; `Simulation.Integrity.IntegrityState`, `IntegritySystem`, `IntegrityModule`):
  - Nuevo contrato de Core: cada servicio participante comprueba sus propias invariantes sobre una inspección común. Las comprobaciones son: valor finito, no negativo, positivo, dentro de rango, cuadre con tolerancia relativa (1e-6) y condición cumplida.
  - Cada falta queda como constancia legible (`eco.stock: BASE plt.762 NEGATIVO (-3)`), hasta 32 por inspección. Si un participante lanza una excepción, la inspección continúa y la falta se registra como INSPECCIÓN INTERRUMPIDA.
  - El módulo VIGILANCIA DE INTEGRIDAD (tras el Registro de campaña) inspecciona cada hora de campaña todos los servicios y el registro de modificadores.
    - Sin faltas no da ningún parte.
    - Con faltas da un parte prioritario en el canal de sistema: INSPECCIÓN DE INTEGRIDAD: N FALTAS EN M COMPROBACIONES, con las tres primeras.
  - La inspección no entra en el guardado ni en la huella, y sin faltas no asigna memoria. En la campaña de 30 días cuesta de media 0.009 ms por ciclo.
- **Ocho participantes**:
  - Existencias (`eco.stock`): cada ubicación y artículo entre cero y su capacidad; capacidad, techo y acumulados de entrada, salida y desperdicio finitos y no negativos.
  - Contadores de campaña (`core.counters`): todo acumulado finito y no negativo.
  - Flota (`log.fleet`): depósito entre cero y el tanque, estado entre 0 y 1, cuentakilómetros y munición de escolta dentro de dotación, números de serie únicos.
  - Guarniciones (`cbt.garrison`): munición de dotación y de reserva, fatiga, moral, plazos y experiencia en su escala; ningún hombre en dos escuadras.
  - Sectores (`cbt.integrity`): índice y control en su escala, escudo y pérdidas no negativos.
  - Modificadores (`core.modifiers`): cada valor es utilizable, y el factor agregado de cada estadística es finito, no negativo y no mayor que ×100.
  - Convoyes (`log.convoys`) y puente aéreo (`log.air`): carga a bordo y perdida, magnitudes de cada viaje y cuadre de custodia. Ninguna unidad ni aparato puede estar en dos viajes a la vez.
- **Libro de custodia de la carga en ruta** (`Logistics.Convoys.CargoCustody`):
  - Cada movimiento de carga se asienta por artículo, y el libro cuadra cuando apertura + cargado + recogido = entregado + devuelto + descartado + consumido + perdido + a bordo.
    - Convoyes: carga, transbordo, recogida de vacíos, emboscadas, averías y salvamento.
    - Puente aéreo: toma, lanzamiento, descarte y pérdida.
  - Se guarda con su estado y entra en la huella. En una partida anterior al libro, la carga que ya viaja abre como asiento de apertura.
  - Si un guardado alterado o una doble carga duplica o hace desaparecer carga en ruta, el libro descuadra y la inspección siguiente lo señala: LOG.CONVOYS: CONVOYES CUSTODIA PLT.762 NO CUADRA (9 FRENTE A 6).
- **Aviso INTEGRIDAD en la bandeja** (`notices.json` `ntc.integrity`, fuente `integrity.fault`):
  - Inmediato, con pestaña MANDO, y encabeza la bandeja (orden 5). Titular: INSPECCIÓN DE INTEGRIDAD DE LAS D+n HH:MM CON FALTAS (N), seguido de la primera constancia.
  - Sigue en curso mientras la última inspección tenga faltas y se resuelve con la primera inspección sin faltas.
  - `NoticeValidator` admite `{when}`, `{n}` y `{detail}` en la nueva fuente. La bandeja pasa a 13 clases de aviso.
- **Tres exploits cerrados**, hallados con el generador de órdenes:
  - Delegación del Estado Mayor con un área fuera del catálogo (999, −1):
    - antes: la orden lanzaba un índice fuera de rango y la partida quedaba en falla;
    - ahora: `HqStaffState.IsArea` la rechaza sin tocar la partida.
  - Orden permanente de ruta con una clase de convoy fuera del catálogo:
    - antes: se aceptaba, pero al cargar el guardado se descartaba (ORDEN PERMANENTE DE RUTA NO VÁLIDA DESCARTADA), y la partida cargada ya no era la guardada;
    - ahora: se rechaza como no válida y nunca llega al guardado.
  - Entrega de artículos con un artículo fuera del catálogo:
    - antes: rompía la simulación en el techo del almacén;
    - ahora: `ItemCatalog.Contains` detecta el artículo ajeno y la orden se rechaza por radio (… RECHAZADA: ARTÍCULO FUERA DE CATÁLOGO) sin tocar las existencias.
- **Bucles, valores negativos y divisiones por cero**:
  - Revisé todos los bucles `while` de la simulación y ninguno necesitó cambio: cada uno avanza o tiene tope. Cubre amenaza, fatiga, fuegos, telemetría de producción, diagnóstico, planificación de convoyes y de rutas, ingenieros, composición y lanzamiento del puente aéreo, salvamento (también con velocidad cero), reconocimiento, y el motor de ciclos con su tope por avance.
  - El generador inyecta negativos, NaN, infinitos y desbordes en todas las órdenes. Ningún valor no finito ni negativo, como el que dejaría una división por cero, llega al estado inspeccionado.
- **Inspección sin asignaciones**:
  - Recorrer un diccionario ordenado asigna su pila en cada pasada. `CampaignCounters` y `ModifierRegistry` mantienen ahora la lista de sus claves al dar de alta o retirar cada una, y la recorren sin asignar.
  - El registro de modificadores guarda esa lista en orden ordinal, el mismo del diccionario, así que las sumas de cada agregado se hacen en el mismo orden que antes. Como consecuencia, recalcular un factor tras un cambio de modificadores ya no asigna memoria en ningún sistema.
  - La custodia recorre los portadores de carga (`ICargoCarrier`: convoy y vuelo) sin iterador.
- **Medición** (escenario sin cabeza `Exploits`, 9 verificaciones, y vigilancia de integridad en todo el banco):
  - Generador de órdenes por reflexión (`CommandFuzzer`):
    - reúne las 141 órdenes del juego (142 constructores);
    - un 30 % de los argumentos son hostiles (vacíos, nulos, negativos, NaN, infinitos, desbordes, enumerados fuera de rango) y el resto verosímiles, tomados del catálogo y del estado vivo;
    - es determinista con su semilla.
  - Campaña:
    - 74 h de preparación con la red de rutas y el puente aéreo autorizados, dos helicópteros, política aérea crítica y reabastecimiento de palés;
    - después, 12 h bajo órdenes generadas, con salidas aéreas que alternan toma y lanzamiento, y un guardado y carga con carga en ruta cada 3 h.
  - Resultados con la semilla por defecto:
    - 7009 órdenes sin una falla crítica; el ciclo más largo se queda por debajo de 4 ms (de 2.1 a 3.4 ms según la pasada, con tope de 1000 ms);
    - 87 inspecciones con 532 605 comprobaciones, sin faltas;
    - la custodia registra 599 palés cargados en convoyes y 2006 en el puente aéreo (13 salidas) y cuadra;
    - los 4 guardados y cargados con carga en ruta conservan la huella, y la partida gemela termina con la misma huella.
  - Barrido de 24 semillas tras las correcciones: todas conformes.
  - Banco completo bajo vigilancia: 373 partidas, 44 072 inspecciones y 263 868 497 comprobaciones, sin una falta.
- **Pruebas**:
  - `IntegrityTests` (12):
    - recuento de comprobaciones y faltas, con el tope de constancias;
    - orden de los participantes y participante que lanza una excepción;
    - rótulos;
    - la inspección horaria sin faltas no da parte;
    - custodia alterada detectada y radiada;
    - el aviso de la bandeja sigue en curso hasta la inspección limpia;
    - la inspección limpia no asigna memoria;
    - custodia de un viaje completo con guardado y carga;
    - partida anterior al libro;
    - los tres exploits, rechazados.
  - `AirliftTests`: la custodia cuadra en la toma y en el lanzamiento, con la pérdida.
  - `NoticeTests`: 13 clases, y la integridad encabeza la bandeja.
  - Escenario sin cabeza `Exploits` registrado en la batería tras `LatePhase`; la verificación de vigilancia de integridad se hace al cierre de la batería.
  - `Performance`: la verificación del parte de rendimiento admite el singular (1 RECOLECCIÓN EN 10 S). Antes fallaba cuando el recolector pasaba una sola vez en la ventana.

## 0.0.88: Balance de fase tardía y primer prestigio

- **Punto culminante de la campaña** (`prestige.json` `culmination`, `PrestigeState`, `PrestigeSystem`):
  - La valoración del repliegue no se medía contra nada. Los méritos solo suben, pero con la fase tardía los deméritos (sectores perdidos −2 por caída, bajas propias −1 por cada 10) la hacen retroceder, y el mando no tenía forma de saber cuándo dejaba de compensar seguir.
  - El estado lleva el máximo de la campaña (`Peak`, `PeakAt`) con la medición horaria. Con el repliegue autorizado, cuando la valoración cae al menos `culmination` expedientes (1 en el catálogo; 0 lo desactiva) bajo ese máximo, la campaña rebasa su punto culminante (`CulminatedAt`, `Culminations`).
  - Un nuevo máximo rearma el aviso. Máximo, minuto del máximo y punto culminante se guardan, entran en la huella y vuelven a cero en la campaña siguiente.
  - Parte prioritario: PUNTO CULMINANTE DE LA CAMPAÑA N REBASADO: LA VALORACIÓN CAE A X EXPEDIENTES DESDE EL MÁXIMO DE Y (hora). DEMÉRITOS: … EL ALTO MANDO RECOMIENDA EL REPLIEGUE ESTRATÉGICO, con el pronóstico del archivo tras el repliegue.
  - El parte diario del repliegue añade el máximo de la campaña cuando la valoración está por debajo y, si se ha rebasado, PUNTO CULMINANTE REBASADO: REPLIEGUE RECOMENDADO.
- **Aviso PUNTO CULMINANTE en la bandeja** (`notices.json` `ntc.regroup`, fuente `regroup.advised`):
  - Prioritario y con pestaña ARCHIVO: PUNTO CULMINANTE REBASADO: VALORACIÓN N EXPEDIENTES (MÁXIMO M A LAS hora) · REPLIEGUE RECOMENDADO.
  - Sigue en curso mientras la campaña está bajo su máximo con el repliegue autorizado, y se resuelve solo con un nuevo máximo o con el repliegue.
  - `NoticeValidator` admite `{n}` y `{detail}` en la nueva fuente. La bandeja pasa a 12 clases de aviso.
- **Panel del repliegue**:
  - Nueva línea del máximo: MÁXIMO DE LA CAMPAÑA: N EXPEDIENTES A LAS hora · VALORACIÓN EN ASCENSO / EN RETROCESO.
  - Rebasado el punto culminante, la línea pasa a rojo: PUNTO CULMINANTE REBASADO hora: MÁXIMO DE N EXPEDIENTES A LAS hora · CADA DEMÉRITO RESTA DE LA VALORACIÓN. EL ALTO MANDO RECOMIENDA EL REPLIEGUE.
  - La barra de valoración se mide contra el máximo de la campaña (o el mejor repliegue anterior), así que una caída se ve en la barra.
- **Pronóstico exacto del archivo tras el repliegue** (`Core.Persistence.IRegroupDividend`, `HonoursState`, `PrestigeState.Dividend`):
  - Los grados de servicio de los hitos del mando se cuentan en la primera campaña y se inscriben e ingresan al abrir la segunda. El pronóstico solo sumaba la valoración: en la campaña medida anunciaba 11 expedientes y la campaña 2 abría con 19.
  - Nuevo contrato de Core para lo que un servicio ingresa al abrir la campaña siguiente. El libro de hitos lo implementa con los grados que el total del servicio ya alcanza y aún no se han inscrito; con el libro abierto, los grados se inscriben al alcanzarse y el pendiente queda en cero.
  - El aviso de autorización, el del punto culminante y el panel desglosan el pronóstico: TRAS EL REPLIEGUE: 19 EXPEDIENTES EN ARCHIVO (11 DE LA VALORACIÓN, 8 DE HITOS DEL MANDO), EN VIGOR CADENCIA DE LAS LÍNEAS +19 % · TALLER MANUAL +19 % · ESTUDIO +38 %.
- **La junta de doctrina desde el primer minuto tras un repliegue** (`DoctrineTreeSystem`, `unlocks.json`):
  - En la primera campaña la oficina sigue abriendo tras dos jornadas cerradas. Tras un repliegue, con el árbol aún sin normas adoptadas, la pestaña abre en el minuto 1.
  - Antes la primera adopción de la campaña 2 llegaba en el minuto 2530: los expedientes del repliegue pasaban casi dos jornadas sin invertir.
- **Árbol de doctrina recalibrado contra el archivo**:
  - Cada expediente en archivo da +1 % a la cadencia de las líneas (con +1 % al taller manual y +2 % al estudio). Invertirlo en el árbol lo saca del archivo y le quita esa bonificación.
  - CADENCIA NORMALIZADA (5 EXD por rango) daba +3 % por rango, el 0.6 % por expediente: invertir era peor que no hacer nada, y en la sonda el brazo del árbol fabricaba el 84 % del brazo que lo guardaba todo. Ahora +10 % por rango (2 % por expediente).
  - CRITERIO DEL ALTO MANDO (8 EXD) pasa de +5 % a +15 % de los méritos de la valoración: con unos 13 expedientes por campaña, recupera lo invertido en menos de cuatro repliegues.
- **Medición de la fase tardía** (escenario sin cabeza `LatePhase`, 14 verificaciones):
  - Campaña 1 a x1 con el mando de la fase media hasta el punto culminante. En ese minuto se bifurca el repliegue en dos campañas 2:
    - ARCHIVO, que lo guarda todo;
    - ÁRBOL, que invierte en acopio inicial, cadencia normalizada, reserva de combustible e instrucción de centinelas.
  - Ambas se comparan, jornada a jornada, con una campaña 1 de otra semilla (CONTROL).
  - JUSTO:
    - repliegue autorizado al cerrar la jornada 5 (D+5 00:00) con 11 expedientes;
    - ningún mérito pasa del 50 % (producción de munición, 40.67 %);
    - el aviso llega con 2 expedientes perdidos sobre el máximo (13 → 11);
    - el primer repliegue archiva 19 expedientes, y el pronóstico del aviso coincide con el archivo de la campaña 2.
  - NECESARIO:
    - la valoración culmina en 13.63 a las D+7 01:00 y rebasa el punto culminante a las D+7 05:00, con un solo aviso;
    - sin repliegue, a la jornada 10 sigue en 11.77 con dos sectores perdidos y no recupera el máximo.
  - GRATIFICANTE:
    - la junta se reúne en el primer minuto de la campaña 2 y la primera adopción llega en el minuto 2, con 200 de chatarra en el minuto 30 frente a 50;
    - el ARCHIVO fabrica el 121 % del CONTROL a la jornada 5 y el 144 % a la jornada 7;
    - el máximo de la campaña 1 se alcanza antes: ARCHIVO D+6 03:00 y ÁRBOL D+5 18:00, frente a D+7 01:00;
    - a la jornada 7, valoración 15.22 (ARCHIVO) y 15.48 (ÁRBOL), frente a 11.78 del CONTROL, sin sectores perdidos;
    - el ÁRBOL fabrica el 113 % del ARCHIVO a la jornada 7: invertir ya no es una trampa.
- **Pruebas**:
  - `PrestigeTests`:
    - la campaña culmina bajo su máximo y un nuevo máximo rearma el aviso;
    - máximo y punto culminante sobreviven al guardado y vuelven a empezar en la campaña siguiente;
    - panel con la línea del máximo, la barra contra el máximo y el rojo del punto culminante;
    - pronóstico con el desglose de hitos.
  - `NoticeTests`: el punto culminante sigue en curso bajo el máximo y se resuelve con uno nuevo; la bandeja tiene 12 clases.
  - `DoctrineTreeTests`: tras un repliegue, la junta abre y la oficina se constituye en el minuto 1, el acopio llega en el acto y las fuentes de cadencia valen +10 % (árbol) y +1 % por expediente (archivo). Criterio a +15 %.
  - `HonoursTests`: los grados a la espera del repliegue se pronostican (3 expedientes con 110 000 cartuchos) y la campaña 2 abre exactamente con ellos; con el libro abierto, el pendiente queda en cero.
  - Escenario sin cabeza `LatePhase` registrado en la batería tras `MidPhase`.

## 0.0.87: Balance de fase media

- **Asignación de rutina recalibrada al fuego medido** (`sectors.json`):
  - El catálogo pedía de 16 a 72 cajas diarias por calibre (456 entre los seis puestos), varias veces lo que disparan las guarniciones (7.62 de PN: 48 cajas de catálogo frente a un fuego medido de hasta 13). Con la retirada del apoyo de apertura ningún mando sostenía más de dos sectores.
  - Ahora, en cajas diarias:
    - PN: 7.62 8, 9 mm 3;
    - DF: 7.62 8, 5.56 4;
    - HC: 9 mm 5, 5.56 6;
    - ZI: 5.56 6, 12.7 4;
    - AD: 7.62 8, 12.7 12;
    - CE: 7.62 10, 12.7 8, mortero 8.
  - Unas 90 cajas diarias en total. Gasóleo y repuestos sin cambio.
  - El consumo de cada calibre sigue siendo el mayor entre la rutina y el fuego de combate.
  - 12.7 y mortero de CE y 12.7 de AD con una rutina a la altura de su fuego de las primeras horas (de 8 a 13 cajas diarias): su dotación de 3 días cubre la fase temprana sin autonomía a cero.
- **Órdenes permanentes por días de fuego** (`RouteOrderSystem`, `OutpostState.DailyRate`):
  - El llenado UMBRAL de cada calibre de rutina se mide en días: existencias más lo que va en camino, sobre 7 días de su gasto vigente.
  - Antes se medía como fracción del depósito (ocho veces la capacidad base): un puesto de poco gasto seguía pidiendo hasta llenar un depósito de semanas, y los primeros puestos se llevaban la producción.
  - La cuota pide palés completos hasta 7 días de gasto, sin pasar del hueco del depósito. La producción se reparte entre los seis puestos.
- **Cajas sueltas también con muelle**:
  - Todo convoy de palés (despacho rápido, órdenes permanentes, Jefatura de Logística y reabastecimiento urgente) carga palés enteros si los hay y, si no, cajas sueltas del polvorín. Las cajas que aún no completan un palé ya no quedan paradas en Base Central con un puesto en rojo.
  - Textos con el muelle habilitado:
    - orden permanente en espera: SIN PALÉS NI CAJAS DE LOS CALIBRES QUE CONSUME EL PUESTO EN BC;
    - reabastecimiento urgente rechazado: SIN PALÉS NI CAJAS DE … EN EL MUELLE DE BASE CENTRAL;
    - reabastecimiento urgente cumplido: (CAJAS SUELTAS: SIN PALÉS FORMADOS EN EL MUELLE).
- **Medición de la fase media** (escenario sin cabeza `MidPhase`, 12 verificaciones):
  - Horas 1 a 3 a x1. Tres mandos con la misma logística y la Dirección de Producción delegada.
  - COMPLETO (plan con prensa y encartonado de 5.56, mantenimiento por defecto):
    - responsabilidad plena en el minuto 4415;
    - convoyes a los seis puestos;
    - a la hora 3 sostiene cinco sectores (uno en verde, tres en ámbar y uno en rojo) y pierde ZI.
  - SIN 5.56: tres caídas, gravedad 13 frente a 8.
  - SIN MANTENIMIENTO (solo por orden): 22 averías y desgaste medio 0.47, frente a 6 y 0.29.
  - Mantenimientos desde la hora 1 (18 en la ventana) y primera avería en el minuto 5440.
  - Primer cuello de pólvora en el minuto 2610, sostenido en 134 de 720 muestras.
  - Primer cuello de gasóleo o crudo en el minuto 5750 (275 muestras).
  - Gemela guardada y cargada a la hora 2 con la misma huella.
- **Bancos de pruebas adaptados a la nueva rutina**:
  - TALLER y RED DE TRÁNSITO: frente de alta intensidad (consumo de los puestos ×5), el tráfico de convoyes para el que se diseñaron.
  - ÓRDENES PERMANENTES: al menos el 60 % de la asignación de catálogo consumida y 16 despachos con 11 órdenes servidas.
  - PUENTE AÉREO: al menos 6 vuelos, 3 aterrizajes y 3.5 t.
  - MONITOR: el botón admite solo la negativa por parque comprometido (SIN VEHÍCULOS LISTOS).
  - FASE 2: la dirección debe alcanzar el 92 % de la producción del operador completo en la campaña (93.9–94.3 % medido) y el 90 % en la última jornada (103–113 % medido).
  - OBRAS DE VÍAS:
    - la competencia por el gasóleo se mide en el propio gasóleo: lo desatendido de más, hasta el 5 % del gasóleo de rutina de la campaña (3.8 % medido);
    - el resto de artículos, con el margen del 10 %;
    - nuevo desglose de lo desatendido por puesto y artículo.
  - COMBUSTIBLE: coste medido en 6 h, como los bancos de industria (54.2 B por ciclo). En una sola hora, un despacho con sus partes de radio movía la cifra varios bytes.
- **Pruebas**:
  - Actualizadas `RouteOrderTests`, `AmmunitionTests`, `AirliftTests`, `FrontMonitorTests` y `OpeningTests` a la nueva rutina, al llenado por días y a las cajas sueltas con muelle.
  - Urgente con muelle y sin palés: carga cajas sueltas, o se rechaza si tampoco hay cajas.
  - Despacho rápido con muelle: carga cajas sueltas, o no carga nada si no hay ninguna caja.
  - Escenario sin cabeza `MidPhase` registrado en la batería tras `EarlyPhase`.

## 0.0.86: Balance de fase temprana y plan de apertura

- **Arranque sin bloqueo**:
  - El centro de control de rutas (`unl.routes`) ya no espera a la paletización (100 cajas): se concede con la primera línea automática y 8 cajas.
  - Sin muelle de expedición, todo convoy de palés que no encuentra palés carga cajas sueltas del polvorín (`ConvoyPlanner.ComposeLoose`, hasta 24 cajas por palé pedido):
    - despacho rápido del mando: los calibres que consume el puesto de destino (`LooseDemand`);
    - órdenes permanentes, Jefatura de Logística y reabastecimiento urgente: los calibres de la cuota, sin pasar de las cajas de sus palés.
  - Antes, con el centro de rutas abierto antes que el muelle, la Jefatura no sacaba nada de Base Central, el polvorín se llenaba, las líneas de empaquetado paraban y las cajas que habilitan el muelle no llegaban nunca.
  - Textos con el muelle sin habilitar:
    - orden permanente en espera: SIN CAJAS DE LOS CALIBRES QUE CONSUME EL PUESTO EN BC;
    - reabastecimiento urgente rechazado: SIN CAJAS EN EL POLVORÍN DE BASE CENTRAL PARA … (MUELLE DE EXPEDICIÓN SIN HABILITAR);
    - reabastecimiento urgente cumplido: (CAJAS SUELTAS: MUELLE DE EXPEDICIÓN SIN HABILITAR).
- **Plan de apertura** (`opening.json`, `OpeningCatalog`, `OpeningValidator`, `Progression.Opening`):
  - El Alto Mando lo pone en vigor cuando el centro de rutas se concede en campaña. La concesión directa de pruebas o doctrina no lo arranca.
  - Cuatro fases desde el enlace:
    - RESERVA DEL ALTO MANDO: consumo de los puestos −60 %, presión enemiga −35 %;
    - RELEVO PARCIAL a las 12 h: −40 % y −20 %;
    - TRASPASO DE RESPONSABILIDAD a las 30 h con tres convoyes entregados: −20 % y −10 %;
    - RESPONSABILIDAD PLENA a las 50 h, aunque el traspaso siga en espera.
  - El apoyo es una fuente de modificadores (`opn.support`) que se reaplica al cargar. Aviso 60 minutos antes de cada fase y un parte de espera por fase.
  - 8 hitos de apertura con ventana de referencia: primer ciclo manual, primera caja, primera línea, enlace, primer convoy, primera entrega, primer contacto y primera noche. Se anotan con el plan o sin él.
  - El validador rechaza: más de un plan, enlace sin catalogar, menos de dos fases, primera fase sin enlace o sin apoyo, última con apoyo, minutos no crecientes, apoyo que crece o no es una reducción porcentual (hasta −90 %), requisito sin redactar, hitos sin condición o con ventana inválida.
- **Consola**:
  - Panel PLAN DE APERTURA en MANDO (`OpeningModel`, `OpeningPanelView`): fase en vigor y apoyo, próxima fase con su plazo y requisito, barra de avance e hitos EN PLAZO, CON RETRASO o FUERA DE PLAZO.
  - Término PLAN DE APERTURA en el glosario de AYUDA (107 términos).
- **Coste**: sin palés y sin ninguna caja de los calibres de la cuota, el convoy no compone cajas sueltas. Las órdenes permanentes reintentan sin asignar memoria (banco de obras de vías: de 133.8 a 124.7 B por ciclo).
- **Bancos de pruebas adaptados al enlace temprano**:
  - Industria (LÍNEAS, PESADO, COLAS, RECICLAJE, TALLER): el Alto Mando repone los puestos cada hora (`SupplyFront`) y el coste se mide en 6 h con el frente activo: los partes periódicos de la cadena logística caen dentro de la medición.
  - LÍNEAS mide ya con el frente en servicio (unos 20 µs por ciclo de combate, puestos y cadena; 44–46 µs en total): límite de 60 µs, el de los demás bancos con frente.
  - CAMPAÑA de fase 6: el peor refresco de ficha descarta los refrescos con una recolección de memoria en curso (pausa del proceso entero) y exige que sean menos del 5 %.
  - COLAS: niveles de cabezas de guerra, motores, cohetes y granadas (12, 12, 15 y 20) por encima de la reserva de amortización de la orden que los consume. Con los del plan general (9, 9, 12 y 16) la orden no vigente no reúne nunca su reserva y la cola queda en una sola orden.
  - Se probó relajar esa reserva en la propia cola y se descartó: la planta de explosivos reparte entonces pólvora y explosivo con las prensas y los cartuchos de las fábricas completas caen entre un 15 y un 30 %.
  - Campaña de Fase 3: la remesa del Alto Mando antes del muelle cubre medio día de consumo en cajas sueltas, para que las líneas propias lleguen a las cajas que habilitan el muelle; el mando sin Jefatura fija la política del taller del parque con sus órdenes.
  - Rutas, flota, convoyes y carga mixta conceden el centro de rutas sin campaña junto con el muelle.
- **Pruebas**:
  - `OpeningTests` (11 pruebas): catálogo y 8 catálogos rotos rechazados, concesión directa sin plan, enlace natural con reserva y parte, fases en plazo con el traspaso en espera de convoyes, responsabilidad plena sin requisito, guardado y carga, hitos, modelo pendiente y con hitos en retraso, convoy rápido de cajas sueltas.
  - Actualizadas `RouteNetworkTests`, `RouteOrderTests`, `FrontMonitorTests` y `GlossaryTests`.
  - Escenario sin cabeza `EarlyPhase` (36 verificaciones), tres ritmos de mando (cada 5, 15 y 30 s con lotes de 1, 2 y 3 ciclos manuales):
    - enlace entre 15 h 22 min y 16 h 05 min de campaña, primer convoy 10 a 15 minutos después y primera entrega antes de la noche;
    - primer contacto y primera noche con bajas y autonomía mínima de los puestos de 0,26 a 0,33, sin caída de sector;
    - sin plan, la autonomía de algún puesto llega a 0;
    - plan completo: 8 de 8 hitos y las cuatro fases en su plazo.

## 0.0.85: Cierre de Fase 6: ficha técnica y auditoría de presentación

- **Catálogo de inspección** (`inspection.json`, `InspectionDefinition`, `InspectionCatalog`, `InspectionValidator`):
  - Una ficha por clase de unidad: línea, convoy y sector, con 8 partes del diario y su alcance de búsqueda.
  - 13 umbrales de aviso y alarma:
    - línea: desgaste, rechazo en banco, riesgo de avería, riesgo de accidente;
    - convoy: estado de vehículos, combustible, detenciones, carga perdida, munición de escolta;
    - sector: integridad, plantilla en posición, tiempo de fuego, presión enemiga.
  - Cada magnitud tiene su sentido: el desgaste empeora al subir y el combustible al bajar. `Level` clasifica en normal, aviso o alarma.
  - El validador rechaza:
    - fichas repetidas o que faltan;
    - partes o alcance fuera de rango;
    - un umbral de otra clase, repetido o que falta;
    - valores fuera de 0 y su tope;
    - una alarma en el lado equivocado del aviso.
- **Ficha técnica** (`Presentation.InspectionModel`, C# puro):
  - Línea: identificación, estado, cadencia, calidad, mantenimiento, seguridad y energía.
  - Convoy: misión, marcha, cada vehículo con estado, gasóleo, kilometraje y escolta, carga e incidencias.
  - Sector: estado, fortificación, amenaza, guarnición por escuadra, munición por calibre y evacuación. Reutiliza la tarjeta del monitor del frente.
  - Resumen con las magnitudes que pasan del aviso.
  - Historial: los últimos partes del diario que nombran la unidad por su indicativo como palabra entera ("CONVOY 1" no casa con "CONVOY 12"). Solo se recalcula si hay partes nuevos.
  - ANTERIOR y SIGUIENTE recorren la clase y dan la vuelta.
  - Una unidad dada de baja conserva sus últimos datos con la marca SIN DATOS EN VIVO.
  - La revisión solo sube cuando cambia lo que se muestra.
- **Consola**:
  - Botón FICHA en las tarjetas de línea, en los convoyes de LOGÍSTICA y en las tarjetas del monitor del frente.
  - FICHA TÉCNICA en el convoy elegido en el MAPA.
  - Tecla F (`set.key.inspect`) y entrada FICHA TÉCNICA de la paleta: abren la ficha de la pestaña en curso o la cierran. Ahora hay 60 ajustes, 27 atajos y 33 entradas.
  - ESC cierra y las flechas pasan de unidad.
  - `InspectionOverlayView` reutiliza apartados, filas y partes.
  - Término FICHA TÉCNICA en el glosario de AYUDA.
- **Auditoría de tono** (`Presentation.ToneAudit`): una sola regla para catálogos, diario y consola.
  - No admite exclamaciones, emoticonos, registro coloquial, NaN, infinito, marcadores sin resolver ni espacios dobles o en los extremos.
  - Rótulos en mayúsculas, salvo las unidades del sistema internacional.
  - Prosa con mayúscula inicial y punto final.
  - Corregidos los diarios de PERSONAL y del repliegue: separaban la hora con doble espacio y ahora usan el separador de la consola.
- **Contraste**:
  - El texto atenuado pasa a #909A7C y el rojo a #EC6455: 4.5:1 o más sobre fondo y paneles.
  - En alto contraste, el rojo pasa a #FF7466: más de 7:1 sobre el fondo.
  - La banda de alerta fija pasa a rojo oscuro con borde y texto claro: el contraste del título y las cifras sube de 1.2-3.5:1 a 6.2-9.2:1.
  - Nodos aislados y críticos del mapa en rosa claro sobre el destello.
- **Pruebas**:
  - `InspectionTests` (8 pruebas):
    - catálogo y sentido de cada umbral, y 10 catálogos rotos rechazados;
    - ficha de línea con historial y revisión estable;
    - ficha de convoy en marcha y tras su disolución;
    - ficha de sector con recorrido circular;
    - atajo por pestaña;
    - indicativos como palabra entera.
  - `ToneAuditTests` (23 casos): cada falta con su nombre, textos militares válidos y auditoría de todos los textos de los catálogos.
  - Actualizadas `CommandSettingsTests`, `PaletteTests` y `GlossaryTests`.
  - Escenario sin cabeza `PhaseSix` (7 verificaciones):
    - contraste: paleta de los dos temas, 54 pares de reglas con color y fondo, y 314 pares de elemento sobre su bloque;
    - campaña integral de 3 jornadas con la consola recorriendo las pestañas: 960 partes del diario y más de 185 000 textos de consola, sin faltas de tono;
    - más de 600 fichas de línea, convoy y sector, abiertas también desde la paleta, con umbrales en aviso y sin valores sin resolver;
    - ficha fijada en un convoy hasta su disolución;
    - refresco medio de 0.12 ms;
    - huella igual a la de una gemela sin consola.

## 0.0.84: Verificación de resoluciones y proporciones

- **Catálogo de pantallas** (`display.json`, `DisplayDefinition`, `DisplayCatalog`, `DisplayValidator`): las medidas de la consola salen de datos.
  - Marco:
    - referencia 1920×1080 y ventana mínima admitida 1024×640;
    - suelo de legibilidad: ningún texto por debajo de 9 px de pantalla sobre el cuerpo menor de 10 px;
    - escala máxima 4, histéresis 3 % y margen de mejora 24 px;
    - columna de secciones de 170 px, o de 104 px compacta;
    - página mínima 960×400, lienzos de mapa y tendencias de 300 a 560 px y radio mínima de 6 líneas.
  - Seis bandas de proporción, cada una con su escala y su radio:
    - vertical y 4:3 siguen al ancho;
    - 16:10 y 16:9 mezclan ancho y alto;
    - 21:9 y 32:9 siguen al alto, con radio lateral a toda altura;
    - en 32:9 la consola se centra a 3200 px lógicos.
  - Tres modos de ventana: PANTALLA COMPLETA, VENTANA (80 % del escritorio) y VENTANA COMPACTA (1024×640).
  - El validador rechaza, entre otros:
    - un mínimo no apaisado o mayor que la referencia;
    - un suelo ilegible;
    - bandas que no se tocan o más estrechas que la histéresis;
    - radio lateral fuera de panorámica;
    - ventanas sin medida o por debajo del mínimo;
    - modos que no coinciden con las opciones del ajuste.
- **Disposición calculada** (`Presentation.ScreenLayout`, `ScreenArrangement`, C# puro):
  - La escala natural de la banda se multiplica por la escala pedida y queda entre el suelo legible y el tope.
  - Candidatos en orden fijo: radio lateral (en panorámica), secciones completas o compactas, radio inferior. Si no basta, la escala baja de 5 % en 5 % hasta el suelo.
  - Caber es tener la página mínima, la columna de secciones entera y 6 líneas de radio. Pasar a una disposición mejor exige margen, y las bandas tienen histéresis: arrastrar la ventana no la hace oscilar.
  - Por debajo de la ventana mínima la escala se queda en el suelo, las páginas se desplazan y se avisa.
  - Sin cambios de ancho, alto, escala o secciones, no calcula ni asigna memoria.
- **Consola** (`CommandCenterHost`):
  - El panel pasa a píxel constante con la escala calculada.
  - `cc-main` reúne cuerpo y radio. Con radio lateral se vuelve fila y la radio una columna (`radio--side`) con cabecera y herramientas en varias líneas.
  - Columna de secciones compacta con nombre corto (`TabInfo.Short`) y título SECC.
  - El alto del plano de fábrica sigue a la página. En superpanorámica la consola se centra.
  - `cc-root--below` estrecha el relleno de página por debajo del mínimo.
  - AJUSTES · PANTALLA muestra pantalla, banda, escala, lienzo, radio, secciones, texto mínimo, página y ventana en vigor.
- **Modo de ventana**:
  - `set.display.window`, con atajo V y entrada MODO DE VENTANA en la paleta: 59 ajustes, 26 atajos y 32 entradas.
  - `WindowPlan` da medidas pares, dentro del escritorio y no menores que el mínimo; el anfitrión llama a `Screen.SetResolution` (en el editor solo lo anota).
- **Hoja de estilo**:
  - 16 cuerpos de 8 y 9 px suben a 10 px.
  - Mapa y tendencias bajan su alto mínimo a 300 px para caber en la ventana mínima.
  - Reglas nuevas: `.cc-main`, `.tab-strip--compact`, `.radio--side` y `.cc-root--below`.
- **Pruebas**:
  - `ScreenLayoutTests` (12 pruebas, 23 casos):
    - catálogo, bandas de 12 pantallas comunes y 8 catálogos rotos rechazados;
    - disposición de referencia, pantallas pequeñas y escalas bajas legibles, panorámicas con radio lateral y su degradación;
    - ventana mínima y por debajo;
    - matriz de pantallas y escalas;
    - arrastre sin oscilación y sin coste con la ventana quieta;
    - modos de ventana sobre escritorios y ciclo del atajo.
  - Actualizadas `CommandSettingsTests` (59 ajustes, 26 atajos) y `PaletteTests` (32 entradas, 25 de consola).
  - Escenario sin cabeza `Viewports` (9 verificaciones):
    - 266 disposiciones (38 pantallas de 4:3 a 32:9, 4K, 8K y vertical, a escalas del 80 al 140 %) caben, con texto de 9 px o más;
    - cada banda con su radio y su escala;
    - la ventana mínima cabe con secciones compactas (mínimo real 983×637); por debajo, aviso y desplazamiento;
    - 26 barridos de arrastre a paso de 2 px sin oscilaciones;
    - auditoría de la hoja: 464 cuerpos, el menor de 10 px, y 215 medidas fijas dentro del lienzo mínimo;
    - 30 planes de ventana sobre 10 escritorios;
    - ajuste, atajo, paleta y nota de AJUSTES;
    - campaña de 2 jornadas a 30 cuadros por segundo con cambios de ventana, arrastre, panorámica, superpanorámica y escala: 0 B en cuadros quietos y huella igual a la de una gemela sin consola.

## 0.0.83: Exportación e importación de partida

- **Código de campaña** (`SaveSystem.CampaignCode`): la campaña entera en una sola línea de texto para guardarla fuera del juego.
  - Formato: marca `RTG1.` y Base64 URL sin relleno de la cabecera y la partida comprimida (DEFLATE).
    - La cabecera lleva la longitud del archivo, su CRC-32 y la longitud comprimida.
    - Ocupa el 28 % del archivo de partida: unos 50-70 KB a las cuatro jornadas.
    - Se codifica en unos 20 ms y se decodifica en 4 ms.
  - Pegado tolerante:
    - salta espacios, saltos de línea, relleno y marcas de cita de correo;
    - acepta el alfabeto Base64 normal e ignora el texto que lo rodee;
    - acepta también el archivo de partida en JSON tal cual.
  - Integridad: la CRC cubre el texto y la suma de control del archivo, la campaña. Se rechazan con su motivo:
    - cualquier carácter alterado;
    - un código cortado;
    - una partida editada;
    - una longitud declarada desmesurada;
    - un esquema posterior.
  - Nunca descomprime más de lo declarado ni más de 32 MB.
  - Huella corta (`XXXX-XXXX`) para cotejar a ojo el código copiado con el pegado.
- **Archivo externo** (`CampaignFileStore`): carpeta de exportación junto a las partidas.
  - Hoja `.rtg`: cabecera legible (versión, hora, ciclo, semilla, fecha, tamaño y huella) y el código en líneas de 76 caracteres.
  - Se escribe en un temporal y se renombra; nunca sobrescribe.
  - Lee hojas `.rtg`, partidas `.json` y textos `.txt` por nombre sencillo dentro de la carpeta, con tope de 64 MB.
- **Importación segura** (`SaveGameService.ExportCode` e `Import`, `CampaignTransfer.Inspect`):
  - Examen previo sin tocar nada: ficha con origen, huella, versión, hora de campaña, ciclo, semilla, fecha, tamaño y migraciones pendientes.
  - Antes de sustituirla, la campaña en curso queda **apartada** en la ranura `save-previa`. Si no se puede apartar, no se importa.
  - La importada arranca con su semilla y **sin cómputo de ausencia**, así que no se gana nada exportando y esperando. Después pasa a la ranura principal.
  - RECUPERAR APARTADA es otra importación: intercambia las dos campañas.
  - Partes por la red de sistema:
    - CAMPAÑA EXPORTADA, con caracteres, tamaño y huella;
    - CAMPAÑA IMPORTADA DESDE ..., con hora, ciclo, versión, huella y campaña apartada.
  - El último arranque lo indica en ARCHIVO.
- **Pestaña ARCHIVO**: panel EXPORTACIÓN E IMPORTACIÓN (`TransferModel`, `TransferPanelView`).
  - Muestra la última exportación, la carpeta y la campaña apartada.
  - Órdenes: COPIAR CÓDIGO, EXPORTAR A ARCHIVO, ABRIR CARPETA, PEGAR CÓDIGO y RECUPERAR APARTADA.
  - Lista de archivos de la carpeta con EXAMINAR.
  - La ficha de la partida examinada advierte lo que se hará con la campaña en curso.
  - IMPORTAR va en dos pasos: CONFIRMAR IMPORTACIÓN, con su cuenta atrás de 10 s, y CANCELAR.
  - El anfitrión de la consola usa el portapapeles del sistema y la carpeta. `GameManagerHost.Import` retira la campaña anterior y la consola se rehace sobre la importada.
- **Glosario**: CÓDIGO DE CAMPAÑA y CAMPAÑA APARTADA (105 términos).
- **Pruebas**:
  - `CampaignTransferTests` (8 pruebas):
    - ida y vuelta exacta y compresión;
    - pegado envuelto, citado, con alfabeto normal, en hoja con texto alrededor y en JSON;
    - rechazo de códigos vacíos, ajenos, cortados, alterados carácter a carácter y desmesurados;
    - examen con esquema posterior y partida editada;
    - importación con campaña apartada, mismo estado y mismo porvenir, y recuperación intacta;
    - importación rechazada sin efectos;
    - carpeta de exportación con nombres sencillos;
    - panel en dos pasos con vencimiento del plazo.
  - Actualizada `GlossaryTests` (105 términos).
  - Escenario sin cabeza `Transfer` (8 verificaciones, 4 jornadas con exportación cada 6 h):
    - 16 códigos idénticos al archivo;
    - 16 hojas escritas, leídas y conformes;
    - 16 códigos envueltos como correo y legibles;
    - 4 gemelas importadas con la misma huella e iguales tras 4 h a la par;
    - 240 de 240 alteraciones y 12 de 12 cortes rechazados;
    - importación sobre la campaña en curso con 9 días de ausencia sin computar, apartada y recuperada con huella idéntica;
    - rechazo sin efectos sobre ranuras ni campaña;
    - coste por debajo de un cuarto de segundo.

## 0.0.82: Pulido de feedback de emergencia

- **Respuesta de emergencia** (`Presentation.EmergencyFeedback`, C# puro): cada cuadro lee solo lo nuevo del núcleo y avanza con el tiempo real.
  - Lo que lee:
    - partes por número de secuencia, solo de las redes a la escucha en la consola;
    - señales de alerta del oficial de guardia, por contador;
    - caídas de sector, por estado.
  - La primera lectura de una campaña (apertura, carga o repliegue) solo toma referencia, y lo mismo la que sigue a un salto de más de 600 ciclos (ausencia, puesta al día). Lo que ya estaba en la radio no sacude.
  - Ni la lectura ni el paso de tiempo reservan memoria.
- **Vibración sutil del panel de radio**:
  - Un parte o alerta O o Z, o la caída de un sector, sacude el panel 0,42 s con una oscilación amortiguada de 9 Hz: 1,5 px con O y 3 px con Z o caída, un tercio en vertical. Al acabar vuelve exactamente a su sitio.
  - Espera de 6 s: tras una sacudida, el tráfico de igual o menor precedencia no vuelve a sacudir y solo aviva el filo; uno de precedencia mayor sacude enseguida.
  - Filo de aviso en lo alto de la radio, ámbar con O y rojo con Z, que se apaga en 1,2 s.
  - Ajuste nuevo VIBRACIÓN DE LA RADIO (`set.display.shake`). Desactivado, solo se enciende el filo.
- **Destaque intermitente sobrio de los sectores en rojo**:
  - Un sector en ROJO late mientras tenga alguna alerta sin acuse. Al acusarlas queda en rojo fijo (60 %), para no insistir. Fuera de rojo no lleva destaque, y los caídos conservan su estilo.
  - Un solo reloj para todo el pulso: coseno de 2 s (0,5 Hz) entre el 25 % y el 100 %. Todos los sectores laten en fase, muy lejos del umbral de tres destellos por segundo.
  - Se muestra como filo rojo sobre las tarjetas de sector del FRENTE y del monitor del frente, y como anillo sobre el puesto del sector en el plano (`MapNodeMark.SectorId`).
  - La banda de alertas late con el mismo pulso; sustituye al parpadeo duro de medio segundo.
  - PARPADEO DE ALERTAS rige también este destaque: desactivado, todo queda fijo.
- **Consola** (`UI.EmergencyCue`):
  - Las capas de destaque no reciben el puntero y solo tocan el estilo cuando cambia su nivel (48 escalones).
  - El anfitrión aplica cada cuadro la radio y la banda, y las tarjetas o el plano solo en la pestaña a la vista.
- **Ajustes**: 57 en el catálogo.
- **Pruebas**:
  - `EmergencyFeedbackTests` (9 pruebas):
    - referencia sin sacudida por lo atrasado;
    - amplitud, duración y vuelta exacta;
    - tráfico de rutina, prioritario o de redes silenciadas;
    - espera y precedencia mayor;
    - vibración desactivada;
    - puesta al día y otra campaña;
    - pulso de 0,5 Hz y pasos imposibles;
    - sector en rojo latiendo con su alerta sin acuse y fijo tras el acuse, con su puesto en el plano;
    - cero reservas de memoria en 20 000 cuadros.
  - Actualizada `CommandSettingsTests` (57 ajustes).
  - Escenario sin cabeza `Emergency` (8 verificaciones, 3 jornadas a x1 y 30 cuadros por segundo, contrastado con una referencia independiente de la regla):
    - sacudidas y esperas idénticas a la referencia;
    - amplitud y duración dentro de reglamento;
    - destaque de cada sector en cada minuto, con PN y luego DF y HC sin guarnición, caída y acuses del operador;
    - pulso de 0,500 Hz;
    - consola con vibración y parpadeo apagados;
    - carga de la partida y ausencia de 12 horas sin sacudir por lo pasado;
    - tarjeta y puesto de cada sector destacado;
    - cero bytes reservados en 129 600 cuadros.

## 0.0.81: Pulido visual del mapa logístico

- **Catálogo `weather.json`** (`WeatherDefinition`, prefijo `wx.`): siete estados del tiempo en el teatro.
  - DESPEJADO (inicial), CUBIERTO, LLUVIA, NIEBLA, TEMPORAL, HELADA y VIENTO FUERTE.
  - Cada estado lleva gravedad de 0 a 3, duración mínima y máxima en horas, las fases del día en que puede empezar (la niebla al alba o de noche, la helada al ocaso o de noche), transiciones ponderadas y efectos en porcentaje.
  - Los efectos actúan sobre estadísticas que ya leen los sistemas: marcha, riesgo de ruta, averías, consumo de combustible, amenaza aérea, alcance de radio y vigilancia.
  - Estadísticas nuevas:
    - `log.speed.track`: marcha solo en pistas de tierra;
    - `log.air.scatter`: dispersión de los lanzamientos;
    - `log.air.grounded`: suspensión de despegues, aditiva;
    - `combat.fort.decay`: desgaste de las posiciones por intemperie.
  - `WeatherValidator` comprueba:
    - un solo estado inicial, sin gravedad ni fases de comienzo;
    - despejado sin gravedad y vuelos suspendidos solo con gravedad seria o grave;
    - efectos dentro de reglamento (de −60 % a +200 %), sin repetir y solo sobre la lista cerrada del tiempo;
    - transiciones conocidas, sin repetir ni volver a sí mismas, con peso positivo;
    - un estado siguiente posible en cada fase del día;
    - que todo estado se alcance desde el inicial y vuelva a él.
  - `GameCatalog.Weather` y `HasWeather`.
- **Sección meteorológica** (`Simulation.Weather`): `WeatherModule`, `WeatherState` (guardado `sim.weather`, huella, indicadores `sim.weather.severity` y `sim.weather.hours`) y `WeatherSystem` (fase de entorno, orden 20, voz de CENTRO DE OPERACIONES por la red de mando).
  - Abre en su primer ciclo con el estado inicial y su PARTE METEOROLÓGICO.
  - Sortea la duración de cada estado y elige el siguiente entre los que pueden empezar en la fase de la hora del cambio. La previsión publicada siempre se cumple.
  - Emite un AVISO METEOROLÓGICO una hora antes de un estado serio.
  - Aplica los efectos como fuente `sim.weather` de modificadores y los retira con despejado.
  - Guarda un historial de 24 estados, con minutos y veces por estado.
  - `GameConfig.DynamicWeather`, activo por defecto y expuesto en `GameConfigAsset`. Sin él rige despejado en silencio. El régimen viaja con la partida guardada.
  - Una partida anterior a la 0.0.81 carga con un único aviso de estado inicial y abre el tiempo en su primer ciclo.
  - Un estado retirado del catálogo se reanuda con el inicial y se avisa al cargar.
- **Efectos en operaciones**:
  - Puente aéreo: con temporal, los despegues se suspenden (resultado VUELOS SUSPENDIDOS POR EL TIEMPO) en la orden, el modelo y la política automática.
  - La precisión de los lanzamientos se multiplica por la dispersión del tiempo.
  - Perímetro: el desgaste por intemperie se multiplica por `combat.fort.decay`.
- **Saturación de rutas**:
  - Capacidad por firme: autovía 8 convoyes, carretera 5 y pista 3.
  - Por encima de la capacidad, la marcha cae a 1 / (1 + 0,5 × exceso relativo).
  - `ConvoySystem` recuenta el tráfico por ruta al empezar el minuto, que rige la congestión de todo el minuto, y al cerrarlo, que es lo que muestra el plano y lo que se guarda.
  - `RouteNetworkState.SpeedOn` aplica la congestión y el efecto del tiempo sobre las pistas. Tráfico, congestión y factor de pista entran en el guardado y la huella.
- **Pestaña MAPA**:
  - Fila COLOR DE RUTA:
    - RIESGO;
    - SATURACIÓN: FLUIDA bajo la mitad de la capacidad, DENSA, SATURADA por encima;
    - CLIMA: exposición de cada ruta al estado en curso, ámbar con un 5 % de marcha perdida o riesgo añadido y rojo con un 30 % de marcha o un 25 % de riesgo.
  - Franja del tiempo con la previsión. El filo es ámbar o rojo según la gravedad, y el fondo pasa a aviso antes de un estado serio.
  - Panel PARTE METEOROLÓGICO Y TRÁFICO: estado, efectos, previsión, tráfico de la red e historial de seis estados.
  - La hora del plano lleva el estado del tiempo. La ficha de una ruta da su carga, su factor de congestión y su marcha con el tiempo.
  - La leyenda suma SATURACIÓN y CLIMA (11 líneas).
  - Trama fija del tiempo sobre el plano: velo, lluvia, niebla, temporal, escarcha y rachas.
- **Transiciones suaves** (`Presentation.MapMotion`, C# puro):
  - Convoyes, vuelos y equipos se deslizan hacia su posición con una aproximación de 0,3 s. Un salto mayor que el 18 % del plano se coloca sin deslizar.
  - Las marcas aparecen y se desvanecen en 0,6 s; las que desaparecen quedan como sombra hasta apagarse.
  - Los tonos de ruta y la trama del tiempo cambian en 0,8 s.
  - La vista da un paso por cuadro solo mientras algo se mueve.
  - Ajuste TRANSICIONES SUAVES (`set.display.motion`); apagado, todo se coloca al instante.
- **Glosario**: voces PARTE METEOROLÓGICO y SATURACIÓN DE RUTA (103 términos).
- **Pruebas**:
  - `WeatherTests` (11 pruebas): catálogo, validador, sorteo y fases, apertura, previsión, cambios y avisos en diez jornadas, efectos, tiempo fijo, guardado y partidas dañadas o anteriores, tráfico y congestión, color del plano y `MapMotion`.
  - `AirliftTests`: el tiempo suspende el puente aéreo y abre la dispersión.
  - Actualizadas `MapTests` (leyenda), `CommandSettingsTests` (56 ajustes) y `GlossaryTests` (103 términos).
  - Escenario sin cabeza `MapWeather` (24 verificaciones en siete jornadas con convoyes cada 40 minutos):
    - previsión cumplida en cada cambio, duraciones y fases de comienzo;
    - aviso antes de cada estado serio;
    - efectos en el minuto y despegues suspendidos exactamente durante el temporal;
    - recuento de tráfico y ley de congestión;
    - color por clima del plano cada hora;
    - gemela guardada y cargada con tiempo fijo que conserva el tiempo cambiante;
    - tiempo fijo silencioso y partida sin sección meteorológica.
  - Las configuraciones de prueba y del ejecutor sin cabeza fijan el tiempo: ningún escenario anterior cambia de resultado.

## 0.0.80: Registro de campaña

- **Catálogo `records.json`** (`RecordDefinition`, prefijo `rec.`): 29 cifras en las cinco áreas.
  - Modos:
    - `Total`: acumulado de contadores de campaña.
    - `Peak` y `Low`: máximo y mínimo de un nivel.
    - `Streak`: jornadas cerradas seguidas sin que suba un contador.
    - `Elapsed`: tiempo sostenido.
  - Cifras de cabecera: MUNICIÓN FABRICADA, CARGA ENTREGADA (convoyes y puentes aéreos, en toneladas), CONVOYES SINIESTRADOS, BAJAS PROPIAS (muertos, heridos y evacuados) y TIEMPO SOSTENIDO.
  - Las cifras adversas (bajas, pérdidas, averías, sectores caídos) llevan peor jornada en vez de mejor.
  - Ocho columnas para el diario de jornadas.
  - `RecordValidator` comprueba:
    - acumulados y rachas solo de contadores; máximos y mínimos de un solo nivel;
    - claves de indicador válidas (`GaugeKeys`);
    - de 3 a 6 cifras de cabecera y ninguna racha en ella;
    - descripción, nombre y abreviatura únicos;
    - cifras en las cinco áreas.
  - `GameCatalog.Records` y `HasRecords`.
- **Simulación** (`Simulation.Records`): `RecordModule`, instalado tras el registrador de tendencias; `RecordState`, guardado como `sim.records`, con huella y legado; `RecordSystem`, en la fase de informes con orden 910.
  - Cada minuto de campaña lee las cifras como suma escalada de sus indicadores. Cada 10 minutos lee los niveles para máximos y mínimos, con su hora.
  - A las 00:00 cierra la jornada:
    - diario con las últimas 30 jornadas;
    - media por jornada y mejor (o peor) jornada;
    - racha en curso y la más larga.
  - Emite el **PARTE DE CAMPAÑA DE LA JORNADA D+n**:
    - cifras de la jornada y acumulado de la campaña;
    - marcas batidas, con la marca anterior y su jornada, y si superan las de todas las campañas;
    - las rachas largas.
  - El registro se abre en su primer ciclo. En una partida anterior a la 0.0.80, la jornada de la carga se mide en parte y lo acumulado antes de abrirse no cuenta como jornada.
  - Las lecturas no se guardan, porque se derivan de los contadores.
- **Legado del repliegue**:
  - La campaña pasa a una hoja histórica (12 campañas) con sus jornadas, horas y totales.
  - Los totales y las jornadas de todas las campañas, y la mejor jornada de cada cifra, se conservan aunque la campaña salga de la hoja.
  - El número de campaña lo da el nuevo indicador `prog.campaign`.
- **Contador `log.convoys.hit`**: cuenta un convoy como siniestrado una sola vez, la primera vez que pierde carga en su servicio.
- **ARCHIVO · REGISTRO DE CAMPAÑA**: segundo modo de la pestaña ARCHIVO, junto a MANDO Y ARCHIVO (`CampaignRecordModel`, `CampaignRecordView`).
  - Cabecera: campaña, jornada, tiempo sostenido y jornadas cerradas.
  - Tarjetas de cabecera, con recuadro ámbar si la jornada en curso ya supera la marca.
  - Secciones por área con:
    - la cifra de la campaña, la de la jornada, la media y la marca;
    - el máximo o el mínimo con su hora;
    - la racha en curso y la más larga.
  - Diario de las 7 últimas jornadas, con la media.
  - Hoja histórica de campañas, con el total de todas.
  - Último parte de campaña.
  - Solo se recompone a la vista y con una revisión nueva del registro.
- **Paleta de órdenes**: ARCHIVO responde también a "registro", "estadísticas", "marcas" y "rachas".
- **Pruebas**:
  - `RecordTests`: 12 pruebas sobre el catálogo y su validador, el cierre de jornada y las marcas, las rachas y los extremos, la apertura a mitad de jornada, el guardado con datos dañados, el legado entre campañas, la partida compuesta con carga y el repliegue real.
  - Escenario sin cabeza `CampaignRecord`, sobre siete jornadas reales con una referencia independiente:
    - acumulados contra contadores en 3528 lecturas;
    - diario contra la referencia de medianoches en 203 celdas;
    - marcas, medias, rachas, extremos con su hora y tiempo sostenido;
    - un parte por jornada a las 00:00;
    - modo de ARCHIVO;
    - gemela guardada a mitad de campaña;
    - partida anterior sin registro;
    - repliegue con 22 totales y 15 marcas heredadas.

## 0.0.79: Rendimiento de simulación

- **Presupuesto de simulación por cuadro** (`TickEngine.FrameBudgetMs`):
  - Ejecutado al menos un ciclo, si el cuadro supera el presupuesto, los ciclos vencidos que faltan pasan al cuadro
    siguiente en vez de alargar ese cuadro: `Backlog`, `BudgetCuts`, `DeferredTicks`, `MaxBacklog`, `LastAdvanceMs`.
  - La espera no pasa de una llamada completa (`MaxTicksPerAdvance`); lo que exceda se descarta como antes.
  - La simulación no cambia: los mismos ciclos, en el mismo orden, repartidos entre cuadros.
  - `GameConfig.FrameBudgetMs` (0 a 1000; 0 sin límite, el valor de las pruebas) y `GameManager.SetFrameBudget`.
- **Monitor de rendimiento** (`Core.Diagnostics.PerformanceMonitor`, `GameManager.Performance`):
  - Ventana anular de 600 cuadros con ciclos, ms de simulación y de interfaz, memoria asignada, recolecciones y
    espera; totales y picos de la sesión; cuadros sobre el presupuesto.
  - Sondas opcionales de memoria y recolecciones. En Unity, el contador del perfilador `GC Allocated In Frame`
    (`ProfilerRecorder`) y `GC.CollectionCount(0)`; sin cabeza, la memoria asignada por el hilo. Una sonda que falla
    se retira.
  - Registrar y resumir no asigna memoria.
- **Picos por subsistema** (`SystemTiming`): además de la media y el máximo de tiempo y la memoria por ciclo, cada
  subsistema guarda su pico de memoria en un ciclo, el ciclo en que ocurrió y cuántos ciclos asignaron.
- **Consola desacoplada de los cuadros**:
  - `Presentation.RefreshCadence` sustituye el refresco lento fijo de ≈10 Hz:
    - como mucho a la CADENCIA DE PANELES (2, 4 o 10 por segundo; 4 de reglamento);
    - solo si hay ciclos nuevos desde el último refresco; en pausa, un latido cada 2 s;
    - al momento tras una orden, un cambio de pestaña o de ajustes (`Force`).
  - El reloj solo recompone sus textos cuando cambia el segundo de campaña, la cadencia o el estado.
  - Líneas e industria interpolan desde el ciclo del último refresco lento: las barras avanzan igual aunque el
    refresco lento se espacie.
  - La guarnición del FRENTE compone una vez por fila los textos que solo dependen del tipo de escuadra o de la
    escuadra.
  - `CommandCenterHost` mide su propio tiempo por cuadro y lo anota en el monitor.
- **Ajustes de mando · RENDIMIENTO** (sección nueva, 55 ajustes en seis secciones):
  - CADENCIA DE PANELES: 2, 4 o 10 refrescos por segundo.
  - PRESUPUESTO DE SIMULACIÓN: 4, 8 o 16 ms por cuadro, o SIN LÍMITE; 8 de reglamento.
  - MEDICIÓN POR SUBSISTEMA: apagada de reglamento.
  - La sección muestra el parte de rendimiento (`Presentation.PerformanceModel`), rehecho como mucho una vez por
    segundo:
    - simulación: ms por cuadro, pico, ciclos/s, presupuesto, cuadros excedidos, aplazados, descartados y espera
      máxima;
    - interfaz: ms por cuadro, refrescos/s de paneles frente a la cadencia y plazos omitidos sin ciclos nuevos;
    - memoria: KB/s asignados, pico en un cuadro y recolecciones;
    - los tres subsistemas más costosos y el ciclo completo.
  - `PerformanceSettings.Apply` (SaveSystem) fija presupuesto y medición en el núcleo; `GameManagerHost` lo aplica al
    cambiar los ajustes o la partida.

**Escenario sin cabeza** `Performance`, 25 verificaciones:
- Tres jornadas en tiempo real emulado: 60 cuadros/s a x4, un cuadro anómalo de 0.25 s cada 30 s, presupuesto de 2 ms
  y reloj de máquina lenta.
  - 70 cortes y 304 ciclos aplazados, espera máxima 6, ningún descarte.
  - 43 200 ciclos ejecutados de 43 200 vencidos.
  - Misma huella que una gemela que ejecuta los mismos ciclos y órdenes con `Step`.
- Consola completa recorriendo las once pestañas:
  - 3.77 refrescos lentos por segundo frente a 10;
  - ≈2.6 veces menos memoria por segundo;
  - 0 B en el refresco rápido de 21 401 cuadros sin novedad.
- Medio minuto en pausa: 15 refrescos (latido) frente a 300, refresco rápido sin asignar memoria.
- Parte de RENDIMIENTO con lo medido.
- Treinta jornadas con medición por subsistema:
  - memoria retenida estable, 41 KB en las 10 últimas jornadas;
  - 32.9 B por ciclo de media, pico de un ciclo 89 KB;
  - picos por subsistema con su ciclo (`cmb.perimeter` 31.8 KB en un parte diario).

**Pruebas**: `PerformanceTests`, 10 pruebas:
- presupuesto con reloj simulado: reparto sin pérdidas;
- al menos un ciclo por cuadro;
- descarte más allá de una llamada completa;
- la campaña con presupuesto es la de paso directo;
- ventana, picos y totales del monitor;
- sonda que falla y monitor sin asignaciones;
- picos de memoria por subsistema;
- cadencia (plazo, omisión sin ciclos, latido, orden, límites);
- reloj sin recomposición ni memoria en cuadros sin cambios;
- ajustes de RENDIMIENTO en el núcleo, la consola y el panel.
- `CommandSettingsTests` cuenta 55 ajustes, 25 atajos y seis secciones.

## 0.0.78: Paleta de órdenes

- **Catálogo** `palette.json` (`PaletteDefinition`, prefijo `pal.`), 31 entradas:
  - 24 órdenes de consola, una por atajo de teclado salvo el de la propia paleta: 11 pestañas, reloj (pausa, x1, x2,
    x4), vistas (plano de fábrica, libro de guardia, buscar en la radio, avisos, ayuda, instrucción) y mando (acuse de
    alertas, guardar, ajustes). Cada una lleva la acción de su atajo, sección, palabras de búsqueda y descripción.
  - 7 plantillas de órdenes de partida en cinco familias:
    - obra: nivel siguiente de una obra ofrecida;
    - producción manual: 1, 5 y 10 ciclos por puesto autorizado;
    - expediente disponible de la Sección Técnica;
    - contrato del pliego en vigor;
    - orden ejecutiva autorizada.
  - `PaletteValidator` rechaza:
    - órdenes repetidas, acciones desconocidas o repetidas y pestañas desconocidas o fuera de la orden de pestaña;
    - órdenes sin atajo en `settings.json`;
    - familias desconocidas, la misma familia con la misma cantidad, y cantidades fuera de la producción manual o
      fuera de 1 a 100;
    - plantillas sin `{name}`, con llaves sin cerrar o con marcas que no son de su familia;
    - textos fuera de sus topes y palabras de búsqueda cortas, largas o repetidas.
- **Paleta** (`Presentation.CommandPaletteModel`, C# puro):
  - Búsqueda sin acentos y por comienzo de palabra (`TextFold`, la misma de la radio y el glosario) sobre rótulo,
    sección y palabras de búsqueda. Pesa más la palabra entera, la del rótulo y la primera; suman las recientes y las
    disponibles. Las 8 últimas órdenes cursadas encabezan la búsqueda vacía.
  - Los 40 primeros se ordenan por inserción acotada: una pulsación no asigna memoria.
  - Abierta, revisa a cada minuto de campaña las filas de partida y su disponibilidad con las mismas comprobaciones
    que sus paneles, y da el motivo cuando no se puede (FALTA MATERIAL, COLA COMPLETA, SIN PLAZA, EN ENFRIAMIENTO...).
  - Una orden de consola vuelve a la consola, que la ejecuta por la misma vía que su atajo, y cierra la paleta.
  - Una orden de partida encola la misma orden que su panel. El parte dice ORDEN CURSADA, o EN COLA con el reloj en
    pausa; aplicada en el ciclo siguiente, APLICADA o DENEGADA con su detalle. La paleta queda abierta.
  - Una fila no disponible no se cursa: NO DISPONIBLE y su motivo.
- **Consola**:
  - `CommandPaletteView` sobre la consola: campo ORDEN, filas con sección, rótulo y tecla vigente o disponibilidad,
    detalle de la fila señalada y parte de la última orden.
  - Con la paleta abierta, ESC la cierra, ↑/↓ y RE PÁG/AV PÁG eligen, INTRO cursa y el resto de teclas son del campo;
    los atajos no se disparan. Un clic cursa la fila.
  - Las órdenes de consola pasan por `CommandCenterHost.Perform`, común a los atajos y a la paleta.
  - Al abrirse cierra ajustes, ayuda y bandeja de avisos.
  - Nuevo atajo PALETA DE ÓRDENES (O), reasignable en AJUSTES DE MANDO · TECLADO: 52 ajustes, 25 atajos.

**Escenario** `Palette`: tres jornadas de campaña operadas por la red de industria, con una gemela que recibe las
mismas órdenes directamente.
- El catálogo da una orden de consola por cada uno de los 24 atajos, con su misma acción y pestaña, y plantillas para
  las cinco familias.
- Cada orden de consola sale la primera por su rótulo (24/24) y por su rótulo en minúsculas sin acentos (24/24), y
  entre las tres primeras abreviada a tres letras por palabra (24/24). Cursada, devuelve la misma acción que su atajo
  (24/24).
- Cada veinte minutos el mando cursa desde la paleta una orden de partida, por turno de familia y buscada por su
  rótulo: 216 órdenes (54 obras, 150 de producción manual, 2 expedientes, 4 contratos, 6 órdenes ejecutivas).
  - Las 216 salen las primeras por su rótulo y las 216 se aplican, sin ninguna denegada.
  - La gemela obtiene el mismo resultado orden a orden (216/216) y las dos partidas terminan con la misma huella.
- Las filas no disponibles no llegan al núcleo: 18 intentos, 18 rechazados sin encolar nada.
- Coste:
  - pulsación, ≈25 µs con hasta 101 filas y 0 B en 1113 pulsaciones;
  - revisión por minuto con la paleta abierta, ≈59 µs.

**Pruebas**: `PaletteTests`, 10 pruebas:
  - catálogo contra los atajos y las familias;
  - rechazos del validador;
  - búsqueda plegada por comienzo de palabra;
  - tecla vigente de cada orden de consola y reasignación;
  - orden de consola devuelta a la consola y reciente;
  - producción manual por la misma orden que su panel, con su parte;
  - cola llena: fila no disponible y orden no cursada;
  - reloj en pausa: la orden espera al ciclo siguiente;
  - selección que da la vuelta y se conserva en la revisión por minuto;
  - pulsaciones y paleta cerrada sin asignar memoria.
- `CommandSettingsTests` cuenta 52 ajustes y 25 atajos.

## 0.0.77: Bandeja de avisos

- **Catálogo** `notices.json` (`NoticeDefinition`, prefijo `ntc.`):
  - 11 clases de aviso, una por fuente, en orden de precedencia: INCIDENTE y PLAZO DE CONTRATO (INMEDIATO);
    PROPUESTA, PLIEGO, ALMACÉN, PÉRDIDAS e INVESTIGACIÓN (PRIORITARIO); OBRA, AUTORIZACIÓN, OBRA TERMINADA y
    EXPEDIENTE (RUTINA).
  - Cada clase lleva la pestaña a la que lleva VER, un titular con las marcas de su fuente (`{name}`, `{detail}`,
    `{n}`, `{amount}`, `{unit}`, `{when}`, `{left}`) y lo que se espera del mando.
  - Las novedades se agrupan por asunto: PÉRDIDAS en 60 minutos y OBRA TERMINADA en 10. El plazo de contrato avisa
    6 horas antes del vencimiento.
  - `NoticeValidator` rechaza:
    - órdenes repetidas, fuentes desconocidas y dos clases para la misma fuente;
    - textos fuera de sus topes y pestañas desconocidas;
    - agrupación en un aviso de estado;
    - antelación fuera del plazo de contrato o fuera de 1 a 72 horas;
    - llaves sin cerrar y marcas que no son de la fuente.
- **Bandeja** (`Presentation.NoticeTrayModel`, C# puro), con dos fuentes:
  - Novedades:
    - AUTORIZACIÓN CONCEDIDA, OBRA TERMINADA y PÉRDIDAS salen de búferes de presentación del bus de eventos;
    - EXPEDIENTE CERRADO se lee de la Sección Técnica;
    - las pérdidas suman la cantidad por artículo y causa.
  - Sondas de estado, barridas a cada minuto nuevo de campaña:
    - incidente abierto, con su plazo de decisión;
    - plazo de contrato sin cumplir a menos de 6 horas, con horas restantes y porcentaje cumplido;
    - pliego del Alto Mando, con cantidad y validez;
    - propuesta de condecoración pendiente;
    - almacén en su tope, por artículo y por depósito, con la misma alerta e histéresis que la vigilancia de almacenes;
    - Sección Técnica sin expediente en estudio con expedientes disponibles;
    - obra ofrecida que las existencias de Base Central ya cubren (comprobación sin asignar memoria).
  - Un aviso de estado queda EN CURSO mientras dura su condición y RESUELTO, con hora, al cesar. Si la condición vuelve
    en menos de una hora reabre el mismo aviso.
  - Recuentos de sin leer, inmediatos sin leer y en curso. Filtros TODOS / SIN LEER / EN CURSO.
  - Elegir un aviso lo da por leído. VER lleva a su pestaña: en una autorización, la pestaña que abre.
  - LEER TODOS y ARCHIVAR LEÍDOS. Tope de 80 avisos: salen antes los leídos y resueltos.
  - La bandeja solo lee. No entra en la partida ni en la huella; al recargar, las condiciones en curso vuelven por las
    sondas.
- **Consola**:
  - Botón AVISOS en la barra superior con los avisos sin leer: ámbar con avisos sin leer, rojo con inmediatos sin
    leer.
  - `NoticeTrayView`, desplegada bajo la barra superior:
    - filas con precedencia (R/P/O y filete de color), hora, clase, titular y estado;
    - detalle con lo que se espera del mando y VER, que cierra la bandeja.
  - Al abrirse cierra la ayuda y los ajustes. Reutiliza sus filas y solo rehace textos al subir la revisión.
  - Nuevo atajo BANDEJA DE AVISOS (N), reasignable en AJUSTES DE MANDO · TECLADO: 51 ajustes, 24 atajos.

**Escenario** `Notices`: tres jornadas de campaña con incidentes tácticos, operadas por la red de industria, con una
gemela sin bandeja.
- Las 11 clases cubren las 11 fuentes, con pestaña existente y sin agrupar los avisos de estado.
- Cada minuto, los avisos EN CURSO coinciden exactamente con la partida leída a mano: incidentes, pliegos, plazos,
  propuestas, almacenes llenos, obras asequibles y sección ociosa. Hubo 0 desajustes en 4320 minutos.
  - 191 avisos levantados y 283 resueltos.
  - 137 reaperturas de la misma condición.
  - Como máximo 35 avisos en la bandeja y 25 en curso.
- Las novedades cuadran una a una con el bus de eventos: 14 de 14 autorizaciones, 5 de 5 obras terminadas y 1 de 1
  pérdidas, con la misma cantidad.
- El mando lee y archiva cada cuatro horas. La bandeja no pasa de su tope y lo archivado no vuelve.
- Al recargar en D+2 16:00 vuelven las mismas condiciones en curso en las 7 fuentes de estado, sin avisos de carga.
- La partida con bandeja termina con la misma huella que su gemela.
- Coste:
  - leer sin minuto nuevo, 0,06 µs y 0 B;
  - barrido de las sondas, ≈16 µs por minuto de campaña;
  - los barridos sin cambios, menos de 1 B de media. El único resto, 88 B en tres jornadas, es la caché de
    modificadores de la partida al cambiar una fuente.

**Pruebas**: `NoticeTests`, 11 pruebas:
  - catálogo y precedencia;
  - rechazos del validador;
  - titulares con sus marcas;
  - autorización que lleva a su pestaña;
  - pérdidas agrupadas en su ventana;
  - incidente en curso hasta decidirse;
  - obra asequible contra la comprobación directa;
  - reapertura de una condición que vuelve dentro de la hora;
  - lectura, archivo y tope;
  - lectura sin asignar memoria;
  - atajo N.
- `CommandSettingsTests` cuenta 51 ajustes y 24 atajos.

## 0.0.76: Instrucción inicial

- **Catálogo** `instruction.json` (`InstructionDefinition`, prefijo `ins.`):
  - 13 pasos en orden, de LA RED DE RADIO a PRENSA DE FUSIL. Cada paso lleva rótulo, la orden, su motivo, la pestaña
    donde se cumple y los términos del glosario que enseña.
  - 18 objetivos comprobables, de uno a cuatro por paso, de tres clases:
    - indicador (`GaugeRegistry`): "al menos" o "subida desde el inicio del paso", con cifra, unidad y decimales;
    - autorización concedida (PATIO DE ACOPIO pide la obra de almacén y PRENSA DE FUSIL su prensa);
    - hecho de consola: parte elegido, pausa, cadencia (alternativas "X2|X4"), pestaña abierta, ayuda abierta,
      remisión seguida, serie llevada a la gráfica, anotación en el libro de guardia, campaña guardada, ajustes
      abiertos y acuse de alertas.
  - `InstructionValidator` rechaza:
    - órdenes repetidas y textos fuera de sus topes;
    - pestañas desconocidas;
    - términos que no son del glosario o repetidos;
    - pasos sin objetivos o con más de cuatro;
    - indicadores inválidos o cifras no positivas, autorizaciones inexistentes y hechos con un argumento que no
      admiten.
- **Seguimiento** (`Presentation.InstructionModel`, C# puro):
  - Sigue el primer paso pendiente. Toma la línea base de los indicadores al empezarlo: lo hecho antes no cuenta en
    los objetivos de subida.
  - Resuelve cada lectura una vez. Un objetivo cumplido queda fijado aunque el indicador baje.
  - Anota cada paso con su hora de campaña. Los pasos siguientes que ya estén cumplidos se anotan en cascada.
  - Los hechos de consola solo cuentan para el paso en curso.
  - OMITIR PASO, TERMINAR INSTRUCCIÓN (pide confirmación) y REPETIR INSTRUCCIÓN.
  - Evaluar el paso en curso cuesta 0,31 µs y no asigna memoria sin cambios.
- **Avance archivado** (`SaveSystem.Instruction`):
  - `instruccion.json` va junto a `ajustes.json`, fuera de la campaña: la instrucción es del mando, no de la partida,
    y no entra en la huella.
  - Respaldo, reparación con aviso y cuarentena, como los ajustes. Descarta con aviso los pasos retirados del
    catálogo, los estados desconocidos y las anotaciones repetidas o ilegibles.
  - `GameManagerHost` lo carga al arrancar; la consola lo archiva en cuanto se anota un paso y al salir.
- **Panel INSTRUCCIÓN INICIAL** (`InstructionPanelView`, tecla I):
  - Ficha en la esquina de la zona de pestañas con PASO n DE 13, barra de avance, rótulo, la orden y su motivo.
  - Enlace a la pestaña del paso, que la tira de pestañas recuadra en ámbar.
  - OBJETIVOS con marca, cifra y barra; los cumplidos pasan a verde.
  - Términos del paso, que abren su ficha en AYUDA, y el último paso anotado.
  - Cumplida o terminada, el resumen y REPETIR INSTRUCCIÓN.
  - Se abre sola mientras quede instrucción. El puesto de mando le pasa en cada cuadro los hechos que cambiaron
    (`CommandCenterModel.ObserveConsole`), sin asignar memoria.
- **Ajustes**: INSTRUCCIÓN INICIAL (CAMPAÑA) y su atajo (I), para 50 en total.

**Escenario** `Instruction`: un alumno que actúa un minuto después de empezar cada paso, con una gemela que recibe las
mismas órdenes sin instrucción.
- Los 13 pasos y sus 18 objetivos resuelven indicador, autorización, pestaña y términos en la partida compuesta.
- 13 de 13 pasos cumplidos en orden en 202 minutos de campaña (D+0 03:22); PATIO DE ACOPIO se anota en cascada con
  RECOLECCIÓN DE CHATARRA.
  - Ningún paso se cumple antes de que actúe el alumno.
  - Los 13 se comprueban a mano con la lectura directa del minuto en que se anotan, sin fallos.
  - Las 27 cifras del panel comparadas coinciden con el registro de indicadores.
- A mitad, el avance se guarda y se relee en un modelo nuevo en el mismo paso («PASO 7 DE 13 · 6 CUMPLIDOS»). Con el
  archivo ilegible se lee el respaldo.
- La partida instruida termina con la misma huella que su gemela.
- Omitir cada paso da la instrucción por cumplida sin objetivos. REPETIR vuelve al primero y TERMINAR pide
  confirmación y oculta el panel.

**Pruebas**:
- 12 pruebas nuevas en `InstructionTests`:
  - catálogo: pasos, objetivos por clase, pestañas y términos;
  - rechazos del validador;
  - alternativas de los hechos y cifras con su unidad;
  - recorrido de los primeros pasos con subidas desde el inicio de cada paso y objetivos fijados;
  - pasos en cascada y fin de la instrucción;
  - OMITIR, TERMINAR con confirmación y REPETIR;
  - avance cumplido que arranca oculto y avance a medias que retoma su paso;
  - registro: ida y vuelta y avisos;
  - servicio: respaldo y cuarentena;
  - hechos de la consola solo al ocurrir y recuadro de la pestaña;
  - atajo I y ajuste INSTRUCCIÓN INICIAL;
  - el paso de chatarra cumplido con órdenes manuales en una partida real.
- `CommandSettingsTests` cuenta 50 ajustes y 23 atajos.

## 0.0.75: Ayuda contextual y glosario

- **Catálogo** `glossary.json` (`GlossaryDefinition`, prefijo `glo.`):
  - Nueve secciones con las pestañas de las que son ayuda. MAPA comparte la de LOGÍSTICA y HONORES la de ARCHIVO;
    toda pestaña con atajo tiene la suya.
  - 101 términos redactados, cada uno con voz, título, alias y remisiones. Algunos llevan también la lectura de un
    indicador (unidad, decimales y escala) y la serie de TENDENCIAS que lo sigue. Entre ellos están MASA (el grupo que
    llega compacto, frente al tipo de infectado del mismo nombre) y ALMACÉN.
  - 21 tablas del catálogo derivan 153 fichas. Cada ficha toma la sigla, el nombre y la descripción de su tabla y
    remite a su término principal. Las tablas son:
    - sectores, puestos, líneas, grupos electrógenos, artículos e instalaciones de almacenamiento;
    - vehículos, escuadras, empleos, oficios, infectados y reconocimiento;
    - estados, niveles de TRC, fatiga, moral y veteranía;
    - bandas y fases de amenaza, explotación y grados de sostenimiento.
  - Los niveles con nombres ambiguos llevan un calificativo: "TRC BAJO", "MORAL ALTA".
  - `GlossaryCatalog` reparte 442 formas reconocibles por precedencia: primero los términos redactados, después las
    fuentes. Anota las 11 formas cedidas; por ejemplo, el sector se queda la sigla de su puesto avanzado.
  - `GlossaryValidator` rechaza:
    - pestañas sin sección o repetidas;
    - definiciones de más de 700 caracteres y formas inválidas o con dos dueños;
    - remisiones rotas, repetidas o a sí mismas;
    - indicadores o series desconocidos;
    - tablas derivadas dos veces o sin un calificativo útil.
  - `GaugeKeys` (Data) aplica una sola regla a las claves de indicador de TENDENCIAS y del glosario. Combate suma las
    familias `integrity:<sector>` y `endurance:<sector>`.
- **Lector de términos** (`Presentation.GlossaryMatcher`):
  - Lee por palabras sin mayúsculas ni acentos, con `Core.Text.TextFold`, que comparte con la búsqueda de la radio.
  - En cada palabra gana la forma más larga ("TRC BAJO" antes que "TRC") y los tramos no se solapan.
  - Unos 1,0 µs por parte de radio, sin asignar memoria. La comprobación de menciones descarta primero los partes que
    no contienen ninguna primera palabra de la ficha.
- **Panel AYUDA Y GLOSARIO** (`HelpModel`, tecla H o botón AYUDA de la barra superior):
  - Abre sobre la sección de la pestaña a la vista. Reconoce los términos del parte seleccionado en la radio o, sin
    parte, de la ayuda del elemento bajo el puntero, y elige el primero.
  - Búsqueda por prioridad: voz o forma exacta, principio de una forma, cualquier forma y, por último, la definición.
    Da 40 resultados como mucho; en igualdad, los términos redactados van antes que las fichas del catálogo.
  - Remisiones con historial de 16 pasos (ATRÁS o RETROCESO), con la ficha principal primero, después VÉASE y después
    las fichas que dependen de ella.
  - Lecturas en vivo de los indicadores con su unidad, y compactas por encima de 10 000. La última muestra de la serie
    de TENDENCIAS, con VER EN TENDENCIAS para ir a la gráfica.
  - Menciones en los partes que retiene la radio, con VER EL ÚLTIMO PARTE. Solo se leen los partes nuevos y los
    expulsados se descuentan.
  - ESC borra la búsqueda y, sin búsqueda, cierra el panel.
  - La ayuda no cursa órdenes ni toca la simulación. Solo rehace textos cuando sube su revisión.
- **Radio**: la barra de detalle lista los términos del parte seleccionado (GLOSARIO). Cada uno abre su ficha.
- **Ajustes**: atajo AYUDA Y GLOSARIO (H), para 48 en total.

**Escenario** `Glossary`: cuatro jornadas de campaña con su gemela.
- Las 65 lecturas del glosario resuelven su indicador en la partida compuesta y los 13 enlaces a TENDENCIAS, su serie.
- Cada seis horas se abre la ayuda sobre una pestaña distinta con el último parte prioritario como contexto: 16
  aperturas.
  - Sección y términos son los esperados.
  - Las 26 lecturas coinciden con el indicador leído a mano.
  - La serie coincide con el registrador y las menciones, con el recuento directo del registro.
- 1691 partes de tráfico real, leídos además por un lector de referencia de fuerza bruta: los mismos tramos y 0
  diferencias.
  - El 96,9 % de los partes nombra algún término, con los seis sectores y ocho de las nueve secciones.
- 489 remisiones seguidas y deshechas con ATRÁS, sin fallos. Las 254 fichas forman un solo grupo por remisiones y toda
  voz se encuentra con prioridad exacta.
- La partida consultada termina con la misma huella que su gemela, que no abrió la ayuda.
- Coste:
  - lector: 1,0 µs por parte y 0 B;
  - apertura: 0,76 ms;
  - búsqueda: 0,8 ms;
  - refresco en vivo sin cambios: 0,04 µs y 0 B.

**Pruebas**:
- 11 pruebas nuevas en `GlossaryTests`:
  - catálogo: secciones por pestaña, términos, fichas derivadas y formas cedidas;
  - rechazos del validador;
  - lector: forma más larga, sin solapes, sin mayúsculas ni acentos;
  - el lector frente a la referencia de fuerza bruta en el tráfico de una campaña;
  - lectura sin asignar memoria;
  - orden de la búsqueda;
  - apertura sobre la sección de la pestaña con los términos del parte;
  - remisiones con historial y ATRÁS;
  - lecturas, series y menciones en la partida compuesta;
  - formato de lecturas con unidad y cifras compactas;
  - atajo H, y ESC que borra la búsqueda antes de cerrar.
- `CommandSettingsTests` cuenta 48 ajustes y 22 atajos.

## 0.0.74: Gráficas de tendencia

- **Catálogo** `trends.json` (`TrendDefinition`, prefijo `trd.`):
  - Dos resoluciones: TÁCTICA, una muestra cada 10 min durante 24 h; OPERACIONAL, una por hora durante 7 jornadas.
    Cada una fija las muestras del ajuste lineal.
  - 24 series en cinco áreas: INDUSTRIA, LOGÍSTICA, FRENTE, RETAGUARDIA y MANDO. Cada serie lleva su indicador, modo
    (nivel o ritmo por N horas), unidad, decimales, escala, tope y un umbral de reglamento por abajo o por arriba.
  - `TrendValidator` rechaza indicadores de familia desconocida o artículos inexistentes, claves mal formadas, dos
    umbrales o un umbral sobre el tope, intervalos repetidos, ajustes imposibles, ventanas de más de 30 jornadas y
    áreas sin series.
- **Indicadores** (`Core.Trends.GaugeRegistry`, servicio del contexto):
  - Lecturas por clave. Familias `counter:` (contadores de campaña) y `stock:` (existencias de Base Central).
  - Claves fijas que aporta cada módulo: carga de la red eléctrica, convoyes en curso, integridad media y del sector
    más débil, autonomía del sector más justo, hombres en línea, y moral de retaguardia y de escuadras.
  - Solo valen magnitudes que viajan con la partida. El tráfico de radio acumulado se descartó como indicador: no se
    guarda, y tras cargar daba otro ritmo.
- **Registrador** (`Simulation.Trends`, servicio y guardado `sim.trends`):
  - Se instala el último y mide al final de cada ciclo de minuto las resoluciones que tocan, en anillos sin
    asignaciones: 0,8 µs las 24 series.
  - Los ritmos guardan la lectura anterior. Un hueco deja casillas en blanco y no da ritmo a través de él.
  - Viaja con la campaña (unos 40 KB) y entra en la huella. Al cargar con otro catálogo avisa de resoluciones retiradas
    o con otro intervalo, de series retiradas y de muestras ilegibles; con menos casillas conserva las más recientes.
- **Pestaña TENDENCIAS** (`TrendModel`, tecla T):
  - Filas por área: último valor, variación, sentido (ALZA, BAJA, ESTABLE), alarma y traza corta. Rojo en alarma,
    ámbar si al ritmo actual cruza su umbral.
  - Gráfica de la serie elegida: escala de marcas redondas, umbral con franja de alarma, recta de mínimos cuadrados,
    cursor con su lectura y comparación con otra serie a su propia escala.
  - Pronóstico de umbral: BAJO o SOBRE EL UMBRAL DESDE la hora del cruce, UMBRAL PREVISTO EN horas con fecha, o SIN
    RIESGO AL RITMO ACTUAL, con horizonte de siete jornadas. Mínimo, máximo, media y ritmo por hora de la ventana.
  - Solo rehace cifras y textos con una muestra nueva o con otra selección; sin cambios no asigna memoria. Una
    selección hecha antes de enlazar se recuerda.
- **Vista** (`TrendsPageView`):
  - Filas con su traza; un clic lleva la serie a la gráfica y el botón derecho o Mayús la superpone para comparar.
  - Mandos de resolución (24 H y 7 D) y de comparación.
  - Lienzo dibujado con mallas propias (`TrendCanvas`, `Mesh2D`), rótulos de escala y de tiempo, y lectura al pasar
    el puntero.
- **Ajustes**: atajo PESTAÑA TENDENCIAS (T), para 47 en total.

**Escenario** `Trends`: campaña real de ocho jornadas con Base Central en producción, el frente en explotación
intensiva y el operador de alertas.
- Un registro de referencia aparte, con lecturas directas de los indicadores en cada minuto medido, coincide muestra a
  muestra con las dos ventanas del registrador: 7536 lecturas comparadas, 0 diferencias. La táctica da varias vueltas
  al anillo y la operacional, más de una.
- Las 24 series tienen indicador y dejan datos en la ventana operacional.
- Cada seis horas, la pestaña cuadra con el registrador en 32 comprobaciones: filas, alarmas, gráfica, escala y
  pronóstico de una serie distinta cada vez, alternando la resolución. El pronóstico de RACIONES prevé el umbral de 100
  en 3,1 jornadas.
- La gemela se guarda y se carga a mitad de campaña sin avisos y termina con la misma huella y la misma historia.
- Coste: muestra de 24 series en 0,8 µs y 0 B, pestaña rehecha en 0,03 ms y 8 KB, y 0 B en 20 000 refrescos sin
  cambios.

**Pruebas**:
- 11 pruebas nuevas en `TrendTests`:
  - catálogo: resoluciones, series, áreas, umbrales y ritmos;
  - rechazos del validador;
  - registro de indicadores: familias, claves repetidas y lectura en el momento;
  - niveles con escala y tope, y ritmos por su hora;
  - muestreo por resolución, ventana circular y huecos;
  - guardado, restauración y avisos por cambios de catálogo;
  - partida compuesta: cada indicador registrado, guardado y carga con la misma evolución;
  - escala de marcas redondas, ajuste lineal y sentido;
  - pronóstico de umbral y fecha del cruce, cursor, comparación y cambio de resolución;
  - reconstrucción solo por muestra o selección, sin asignaciones, y selección previa al enlace;
  - pestaña y atajo T.
- `CommandSettingsTests` cuenta 47 ajustes y 21 atajos; `PresentationTests`, 11 pestañas.

## 0.0.73: Consola de radio avanzada

- **Libro de guardia** (`Core.Logging.WatchBook`, servicio del contexto `core.watchbook`):
  - Hasta 24 anotaciones de partes concretos. Cada una copia el parte íntegro (secuencia, hora, red, precedencia,
    origen, texto y repeticiones) y la hora de anotación, así que sobrevive a la salida de su parte del registro circular.
  - Solo cambia por órdenes: ANOTAR, RETIRAR y CERRAR LIBRO. Anotar un parte inexistente o ya anotado, o con el libro
    completo, se rechaza y el OFICIAL DE GUARDIA lo informa por la red de mando; al cerrar el libro informa cuántas
    anotaciones retira y a qué hora.
  - Viaja con la campaña y entra en la huella. Al cargar descarta con aviso las anotaciones ilegibles o repetidas y
    nunca pasa de 24.
  - `MilitaryLog.TryFind` localiza un parte retenido por su número.
- **Búsqueda en la radio** (`RadioSearch`, C# puro):
  - Términos sueltos, frases entre comillas, exclusión con `-` y número de parte con `#N`; hasta 8 términos.
  - No distingue mayúsculas ni acentos (LOGÍSTICA = logistica) y busca en el origen y en el texto, sin asignar memoria
    al comparar.
  - Las coincidencias se resaltan en pantalla; la transcripción queda limpia.
- **Consola de radio** (`RadioConsoleModel`):
  - Redes visibles: siete conmutadores con la cuenta de cada red, SOLO ESTA RED y TODAS; la última red visible no se
    oculta.
  - Filtro por origen desde el parte seleccionado; resumen de filtros en la cabecera.
  - Selección de un parte con su detalle: número, hora, red, precedencia, origen, repeticiones, hora de anotación y si
    ya salió del registro.
  - Cuenta de partes nuevos sin leer cuando el operador revisa atrás, con salto a lo último.
  - Modo LIBRO: el libro de guardia en la consola, con los mismos filtros.
  - Las alertas sonoras y la banda no dependen de los filtros: un FLASH alerta aunque la consola muestre solo industria.
  - Coste: un índice de los partes que pasan precedencia, búsqueda y origen se rehace solo al cambiar esos filtros.
    Cada parte nuevo cuesta su propia línea y el texto resaltado se reutiliza mientras no cambien el parte ni la
    búsqueda.
- **Vista** (`RadioConsoleView`):
  - Fila de herramientas con los conmutadores de red, TODAS, el campo BUSCAR, BORRAR y la ficha de origen.
  - Franja con las tres últimas anotaciones del libro; un clic selecciona el parte.
  - Barra de detalle con ANOTAR EN LIBRO, RETIRAR DEL LIBRO, SOLO ESTE ORIGEN, SOLO ESTA RED, CERRAR LIBRO y CERRAR.
  - Las líneas anotadas y la seleccionada se distinguen; mientras se escribe en BUSCAR, los atajos no actúan.
- **Ajustes**: 10 nuevos, para 46 en total.
  - Siete interruptores RED DE … que guardan las redes visibles.
  - RESALTAR COINCIDENCIAS.
  - Atajos BUSCAR EN LA RADIO (B) y LIBRO DE GUARDIA (L).

**Escenario** `RadioConsole`: campaña real de cuatro jornadas con Base Central en producción, el frente en explotación
intensiva y el operador de alertas.
- Un oficial de guardia anota cada parte PRIORITARIO o superior: 434 anotaciones y 410 retiradas, sin rechazos. Con el
  libro lleno retira antes los prioritarios y conserva los INMEDIATO y FLASH.
- 1703 partes radiados y 679 salidos del registro; 11 anotaciones son de partes que ya no están en él y se consultan con
  su detalle.
- Cada seis horas, siete búsquedas con y sin filtro de precedencia, el filtro de cada red, el de origen y el número de
  parte cuadran con un recuento directo del registro. Una consola con filtros fijos, actualizada solo por partes nuevos,
  cuadra con una recién abierta.
- Guardado y carga sin avisos, con el libro íntegro y la misma huella; la gemela con las mismas órdenes tiene la misma
  huella.
- Coste: búsqueda nueva sobre 1024 partes en 0,43 ms, parte nuevo en 0,03 ms y 1,1 KB, y 0 B en 10 000 refrescos sin
  cambios.

**Pruebas**:
- 10 pruebas nuevas en `RadioConsoleTests`:
  - búsqueda: acentos, frases, exclusión, número y resaltado;
  - filtros por búsqueda, red y origen, con la cuenta de cada red;
  - alertas y partes sin leer con filtros;
  - selección, detalle y filtro de origen;
  - consola incremental frente a una nueva mientras los partes salen del registro;
  - órdenes del libro: anotar, repetido, inexistente, completo, retirar y cerrar;
  - anotaciones que sobreviven al registro y viajan con la campaña;
  - órdenes desde la selección;
  - ajustes de redes y atajos;
  - reutilización de líneas y coste.
- `CommandSettingsTests` cuenta 46 ajustes y 20 atajos.

## 0.0.72: Red de audio táctica

- **Red de audio** (`audio.json`): todo sonido del puesto sale de datos y se sintetiza al arrancar, sin archivos de audio.
  - 4 canales por rango: SEÑALES DE ALERTA, RED DE RADIO, PUESTO DE MANDO y AMBIENTE. Cada uno tiene su volumen en
    AJUSTES DE MANDO, sus voces simultáneas y la atenuación que impone a los de menos rango mientras suena.
  - 12 señales por segmentos: onda, frecuencia y barrido, armónico, envolvente, repeticiones, banda de radio
    (300–3400 Hz) o de graves, y bucle.
    - Tonos de alerta P, O y Z.
    - Silenciador, portadora, irrupción y contacto.
    - Teletipo y pulsación de mando.
    - Lechos de estática, maquinaria de Base Central y fuego del frente.
  - 5 disparadores por parte de radio, cada uno con redes, intervalo de precedencia, espera y prioridad: irrupción
    para INMEDIATO o FLASH, portadora para PRIORIDAD, contacto para el combate, teletipo para industria y doctrina,
    y silenciador para la rutina.
  - 3 lechos de ambiente: la estática es constante; la maquinaria sigue los partes de industria de la última hora y el
    fuego sigue los de combate.
- **Validación** (`AudioValidator`):
  - Canales con un ajuste de AUDIO de 0 a 100 y un orden sin repetir.
  - Señales con segmentos válidos; las sueltas duran hasta 3 s y los bucles hasta 12 s, con los segmentos dentro.
  - Un tono de alerta por señal y los tres presentes, nunca en bucle y en el canal de más rango.
  - Disparadores sin lechos ni tonos de alerta, con las precedencias en orden.
  - Lechos con una señal en bucle y niveles de 0 a 1.
- **Síntesis** (`AudioSynth`, C# puro):
  - Muestras deterministas: el ruido se siembra con la clave de la señal.
  - El pico de cada señal queda en su ganancia de catálogo.
  - Los filtros de banda se aplican en círculo, así que los bucles enlazan sin salto.
  - Las 12 señales se sintetizan en unos 25 ms.
- **Director** (`AudioDirector`, C# puro, 0 B por cuadro):
  - Toma la señal pendiente del tablero de alertas. Con una Z sin acuse y el puesto sin silenciar, repite la señal
    triple cada 8 s.
  - Oye solo los partes nuevos: nunca el historial al enlazar, tampoco tras el repliegue.
  - En cada canal suena un disparo por cuadro, el de más prioridad, sin pasar de sus voces; cada disparador respeta
    su espera.
  - Mide el tráfico por red una vez por minuto de campaña y suaviza los niveles de ambiente y la atenuación.
- **Reproductor** (`TacticalAudioPlayer`): sustituye al reproductor de tonos de 0.0.53.
  - Una fuente por canal y una en bucle por lecho; cada clip se sintetiza la primera vez que suena.
  - Los mandos de la consola suenan con la pulsación de mando.
  - El tablero de alertas ya no sintetiza tonos propios.
- **Ajustes**: 3 volúmenes nuevos, RED DE RADIO (70 %), PUESTO DE MANDO (60 %) y AMBIENTE (45 %), para 36 ajustes en
  total. La sección AUDIO muestra el estado de la red de audio una vez por segundo.

**Escenario** `AudioNetwork`: campaña real de tres jornadas con Base Central en producción, el frente en explotación
intensiva y un operador de alertas, a 20 cuadros por segundo real (la última jornada a x4).
- Los partes previos al enlace no suenan.
- Cada disparador cumple su espera y cada canal sus voces.
- La maquinaria sube sobre su base con la industria, de media 0,71, y el fuego llega al pleno con el combate.
- Las alertas atenúan la radio al 30 %.
- La huella de la partida es idéntica a la de la gemela sin audio, y un director gemelo suena igual señal por señal.
- Coste del director: 0 B por cuadro.

**Pruebas**:
- 10 pruebas nuevas en `AudioNetworkTests`:
  - catálogo;
  - 15 rechazos del validador;
  - síntesis determinista, con su pico y su banda;
  - bucles sin salto;
  - historial, espera y prioridad;
  - voces y petición;
  - atenuación por alerta;
  - ambiente por tráfico;
  - volumen por ajustes;
  - simulación intacta.
- La prueba de tonos de alerta pasa a las señales del catálogo.

## 0.0.71: Ajustes de mando

- **Ajustes de mando** (`settings.json`): 33 ajustes de la consola en cinco secciones. Cada uno tiene su valor de
  reglamento y su descripción.
  - AUDIO: volumen general (80 %), volumen de las señales de alerta (100 %), señales silenciadas y sonido sin foco.
  - PANTALLA: escala de la consola (80–140 %), contraste reforzado, parpadeo de alertas, retícula de fondo y línea de
    ayuda.
  - RADIO: partes en consola (TODOS, PRIORIDAD Y SUPERIOR o INMEDIATO Y FLASH), líneas en consola (80, 160 o 320) y
    transcripción en disco.
  - CAMPAÑA: velocidad al abrir la campaña (la del archivo, pausa, x1, x2 o x4), pausa sin foco y autoguardado
    (30 s a 10 min).
  - TECLADO: 18 atajos (diez pestañas, pausa, tres cadencias, plano de fábrica, acuse de alertas, guardar y
    ajustes).
- **Valores** (`CommandSettings`, C# puro):
  - Cada cifra se ajusta a su paso y a su intervalo, y cada lista se recorre en círculo.
  - Las lecturas no asignan memoria; la consola los lee en cada cuadro.
  - Reasignar un atajo intercambia teclas: la acción que tenía la tecla pasa a la que deja la otra. Nunca hay dos
    atajos en la misma tecla.
  - ESC queda reservada para cerrar el panel o cancelar una reasignación.
- **Archivo de ajustes** `ajustes.json` (`SettingsService`), aparte de la campaña: guarda solo lo que se aparta del
  reglamento.
  - Sin archivo rige el reglamento.
  - Los valores inadmisibles se reparan con aviso: fuera de paso, opción o tecla desconocida, atajo repetido o ajuste
    retirado.
  - Un archivo ilegible se sustituye por su respaldo y se reescribe al momento.
  - Uno sin respaldo o de esquema ajeno se aparta sin destruirse, y rige el reglamento.
  - El parte de carga sale por radio al abrir la consola, por ejemplo "AJUSTES DE MANDO CARGADOS: 3 FUERA DE
    REGLAMENTO."
- **Panel AJUSTES DE MANDO**, sobre toda la consola, desde el botón AJUSTES de la barra superior o con F12. La
  simulación sigue en curso.
  - Cinco secciones, cada una con su cuenta de cambios.
  - Una fila por ajuste: valor, −/+ o ◂/▸, barra en las cifras, REGLAMENTO y descripción.
  - REASIGNAR captura la tecla siguiente e informa del intercambio, por ejemplo "PAUSA: F5. PESTAÑA FRENTE PASA A
    ESPACIO."
  - RESTABLECER SECCIÓN, y RESTABLECER TODO con confirmación.
  - Pie con la respuesta a la última orden y el estado del archivo.
- **Aplicación en la consola**:
  - escala del panel, contraste reforzado y retícula;
  - línea de ayuda; las ayudas citan la tecla vigente de cada atajo;
  - filtro y tope de líneas de la radio: los botones de filtro de la consola fijan el ajuste;
  - silencio de las señales y banda de alerta fija sin parpadeo;
  - volumen general y de señales, con silencio sin foco si así se ajusta.
  - El silencio de la preferencia antigua de `PlayerPrefs` se recoge una vez en el ajuste.
- **Atajos reasignables**: `ShortcutMap` traduce la tecla a su acción y solo se rehace al cambiar los ajustes. Nuevos:
  - INTRO: acuse de todas las alertas;
  - F11: guardar ahora;
  - F12: ajustes.
- **Anfitrión** (`GameManagerHost`):
  - Carga los ajustes antes que la campaña: transcripción, autoguardado y velocidad al abrir.
  - Aplica en vivo el autoguardado, la transcripción (abre o cierra el archivo de radio) y la pausa sin foco. La
    pausa sin foco restituye la velocidad anterior al recuperar el foco, salvo que el mando la haya cambiado.
  - Archiva los ajustes a los 0,75 s del último cambio y al salir.

**Escenario `CommandSettings`**, 6 comprobaciones:
- Archivo: sin archivo rige el reglamento. Ocho cambios se archivan una sola vez y la segunda carga es idéntica.
- Respaldo: un archivo roto se recupera del respaldo y se reescribe. Uno de esquema 7 se aparta.
- Archivo reparado con cuatro avisos: escala 93 % ajustada a 90 %, opción no válida, ajuste desconocido descartado y
  F1 ya asignada a PESTAÑA MANDO.
- Atajos: 2000 reasignaciones al azar, 1891 efectivas y 84 con ESC rechazadas, sin un solo choque. El mapa y el archivo
  siguen al teclado.
- Consola: dos jornadas de campaña con 207 cambios de ajustes. El filtro y el tope de líneas de la radio se cumplen en
  cada minuto.
- La huella de la partida es idéntica a la de otra sin tocar.
- Coste: 96 ns por lectura de cuadro y 0 B en 200 000 lecturas. El panel TECLADO se rehace en 0,008 ms.

**Pruebas**: 10 pruebas nuevas en `CommandSettingsTests`:
- catálogo y validador;
- valores, paso, intervalo y listas;
- intercambio de atajos;
- archivo y reparación;
- carga, respaldo y apartado;
- traslado a la radio y a las alertas;
- mapa de atajos;
- panel;
- simulación intacta.

## 0.0.70: Cierre de Fase 5: Jefatura de Estado Mayor

- **Jefatura de Estado Mayor** (`staff.json`): órgano de mando en Base Central que estudia la situación y propone o
  actúa en cuatro competencias: ESTUDIOS, DOCTRINA, CONTRATOS y REPLIEGUE.
  - Entra en servicio en el primer minuto de la campaña con las competencias delegadas (ninguna en la primera campaña).
  - Revisión a los 20 minutos de cada hora. Parte de Estado Mayor a las 07:30.
  - Una propuesta denegada no se repite en 12 h.
  - Margen de los contratos de cifra 1,05. Asesoría de repliegue a 0,6 de la media diaria. Serie de valoración de 7 días.
- **Competencias delegadas**: la Jefatura actúa con las órdenes del juego, las mismas que daría el mando.
  - ESTUDIOS: abre el expediente disponible de menos horas, con su material, hasta llenar la cola de estudio.
  - DOCTRINA: atiende la recomendación del cuadro de mando doctrinal (redactar, reanudar o adoptar).
  - CONTRATOS: en cada pliego acepta los contratos cumplibles con el ritmo medido desde el pliego anterior:
    - cifra con el margen;
    - límite sin rebasar;
    - entrega con lo que hay en Base Central.

    Después entrega cada hora.
  - REPLIEGUE: solicita el repliegue estratégico, como mucho una vez por jornada, cuando lo ganado en 24 h cae por
    debajo de 0,6 de la media diaria. La confirmación es siempre del mando.
  - Cada actuación sale por radio con su motivo, por ejemplo "ESTUDIOS POR DELEGACIÓN: EXPEDIENTE BAL-01 TOLERANCIAS DE
    RECARGA ABIERTO. COLA DE ESTUDIO 0/5; 24 H DE ESTUDIO, MATERIAL 40 KG CHATARRA."
- **Competencias en el mando**: la Jefatura eleva una propuesta por competencia, con su motivo, y espera APROBAR o
  DENEGAR.
  - La propuesta se mantiene mientras procede. Una falta pasajera de material no la retira. Si falta material al
    aprobarla, la aprobación queda SIN EFECTO con su causa.
  - Decae si deja de proceder, por ejemplo si el expediente se abre por otra vía o la recomendación cambia.
  - Las propuestas de entrega las sustituye el pliego siguiente.
  - Delegar la competencia retira la propuesta abierta.
- **Parte de Estado Mayor** de las 07:30, en seis líneas:
  - personal de retaguardia en servicio;
  - estudios;
  - índice y recomendación del cuadro doctrinal;
  - crédito y contratos;
  - valoración del Alto Mando con lo ganado en 24 h, jornada y repliegue;
  - la propia Jefatura: delegadas, actuaciones y propuestas.
- **Órdenes**:
  - `SetHqDelegationCommand` delega o reasume una competencia.
  - `ApproveHqProposalCommand` ejecuta la orden propuesta.
  - `DeclineHqProposalCommand` la deniega.
- **Repliegue**: las delegaciones y las actuaciones acumuladas pasan a la campaña siguiente. La Jefatura entra en
  servicio con ellas: "COMPETENCIAS DELEGADAS: EST, DOC, CTR, REP (HEREDADAS DE 1 CAMPAÑA, 25 ACTUACIONES)".
- **Panel JEFATURA DE ESTADO MAYOR** en la pestaña MANDO, columna izquierda:
  - Competencias con su situación y DELEGAR o REASUMIR.
  - Propuestas al mando con su motivo y APROBAR o DENEGAR.
  - Parte de Estado Mayor y serie de valoración.
  - Asesoría de repliegue, en ámbar si aconseja replegar.
  - Diario, legado y totales.
- **Arquitectura**:
  - Datos en `staff.json`, validados por `StaffValidator`.
  - Simulación en `Progression/Staff`: `HqStaffState`, `HqStaffSystem` (Resolution, orden 20, tras el enlace del Alto
    Mando) y las órdenes, sin MonoBehaviour.
  - Presentación en `HqStaffModel` y vista en `HqStaffPanelView`.
  - Guardado y legado bajo `prog.staff`.
  - La revisión horaria no asigna memoria cuando nada cambia. Para ello `ResearchState.Openable` comprueba un
    expediente sin componer el motivo.
  - Una partida de la 0.0.69 pone la Jefatura en servicio al cargar, sin competencias delegadas.

**Escenario `Phase5Campaign`**, campaña integral de cierre de la Fase 5 (12/12 conformes):
- Tres partidas con la misma semilla y la conducción del escenario de investigación. La actividad de industria y
  convoyes cesa en la jornada 6, cuando el frente se estabiliza.
  - JEFATURA delega las cuatro competencias en el minuto 2.
  - MANDO PASIVO no delega ni resuelve nada.
  - La gemela de JEFATURA se guarda y se carga a las 12:10 del día 3.
- La Jefatura de JEFATURA solicita el repliegue por delegación a las 08:20 del día 5: +1,15 en 24 h frente a una media
  de 2,04.
- 25 actuaciones en la campaña 1, ninguna sin efecto:
  - 8 de estudios;
  - 7 de doctrina;
  - 9 de contratos;
  - 1 de repliegue.
- MANDO PASIVO eleva 6 propuestas: 4 siguen abiertas y 2 decaen. Como mucho hay una abierta por competencia, y ninguna
  sigue abierta sin proceder.
- Comparación al cierre de la campaña 1:

  | | JEFATURA | MANDO PASIVO |
  |---|---|---|
  | Valoración del Alto Mando | 10,22 | 5,72 |
  | Expedientes | 10 | 5 |
  | Estudios cerrados | 3 | 0 |
  | Índice del cuadro doctrinal | 12,4 | 0,0 |
  | Crédito ante el Alto Mando | 66 | 50 |
  | Contratos cumplidos / incumplidos | 4 / 1 | 0 / 0 |

- Una revisión por hora y un parte por jornada en las dos líneas.
- La gemela es idéntica al cargarla y al cierre de la campaña.
- El mando confirma el repliegue. La campaña 2 entra en servicio con las cuatro delegaciones heredadas y las 25
  actuaciones anteriores.
  - Se conservan los 4 expedientes codificados.
  - El crédito de contratos pasa de 66 a 84.
  - En 3 jornadas suma 11 actuaciones sin elevar ninguna propuesta.
- El panel refresca sin alterar la partida.
- Coste: 11,2 µs y 37,7 B por ciclo con todo delegado. El refresco del panel tarda 0,01 ms.
- Escenario `ProductionQueues`: la histéresis de las propuestas de estudio deja el coste en 63,7 B por ciclo. Antes, la
  propuesta de BAL-01 decaía y se elevaba 13 veces en cuatro jornadas, al oscilar la chatarra en torno a los 40 kg.

**Pruebas**: 15 pruebas nuevas en `HqStaffTests`:
- catálogo y validador;
- entrada en servicio y parte;
- propuesta aprobada y denegada, con su espera;
- decaimiento;
- histéresis ante la falta de material;
- cada competencia por delegación;
- asesoría de repliegue;
- guardado;
- legado por el repliegue;
- panel en MANDO.

## 0.0.69: Contratos del Alto Mando

- **Enlace del Alto Mando** (`contracts.json`): oficial de enlace del Estado Mayor en Base Central. Entra en servicio en
  el primer minuto de la campaña y remite cada mañana, a las 06:00 desde D+1, el pliego de contratos: encargos
  concretos con cantidad, plazo, recompensa y penalización.
  - Crédito ante el Alto Mando de 0 a 100, que empieza en 50. Se gana cumpliendo y se pierde incumpliendo o
    rescindiendo; rehusar una oferta no cuesta crédito.
  - 2 ofertas por pliego, una más con crédito 60 y otra con 80. Por encima de 50, cada punto mejora la recompensa un
    1 %, hasta ×1,50. El factor queda fijado al aceptar.
  - 2 plazas de contrato en curso.
- **13 contratos en cuatro ramas**, de tres clases:

  | Clase | Se cumple | Se incumple | Ejemplos |
  |---|---|---|---|
  | Cifra | cuando el contador sube lo pedido desde la aceptación | al vencer el plazo | PEDIDO DE MUNICIÓN DEL EJÉRCITO (4.000 cartuchos en 48 h, +10 % por jornada hasta ×3), CAMPAÑA DE ABASTECIMIENTO, RECORRIDO DE LA RED, LIMPIEZA DEL PERÍMETRO, INFORME TÉCNICO URGENTE, CODIFICACIÓN DE DOCTRINA |
  | Límite | al vencer el plazo sin rebasar lo admitido | en el minuto en que se rebasa | PRODUCCIÓN SIN PARADAS, RUTAS SIN PÉRDIDAS, NI UN PASO ATRÁS (ningún sector perdido en 72 h), CONSERVACIÓN DE EFECTIVOS |
  | Entrega | cuando lo entregado llega a lo pedido | al vencer el plazo | REQUISA DE CAJAS DE 7.62MM, ENTREGA DE COMBUSTIBLE, ENTREGA DE RACIONES |

  - Cada contrato tiene jornada mínima y, si procede, la autorización que lo habilita.
  - Recompensas en Base Central: expedientes de doctrina, repuestos, combustible, munición o raciones.
  - Algunos ponen en vigor medidas al cumplirse, por ejemplo cadencia de las líneas +5 % durante 24 h, riesgo en ruta −10 % o redacción
    doctrinal +10 % durante 48 h. NI UN PASO ATRÁS cumplido sube la moral 3 puntos durante 24 h; incumplido, la baja 3.
  - Tras cerrarse, o al rehusarse, un contrato no vuelve al pliego en 24 h.
- **Pliego** (`ContractSystem`, Resolution, orden 10): corre tras los sistemas de juego, para que la subida de un
  contador cuente en su mismo minuto.
  - Sorteo ponderado sin repetición entre los contratos elegibles, con la cantidad de su jornada.
  - Las ofertas no aceptadas se retiran en el pliego siguiente.
  - Partes de radio de aceptación, entrega, cumplimiento, incumplimiento y fin de medidas. Ejemplo: "CONTRATO 1 PMU
    PEDIDO DE MUNICIÓN DEL EJÉRCITO CUMPLIDO: 4.000 DE 4.000 CARTUCHOS FABRICADOS. RECIBIDO EN BASE CENTRAL: 4 U
    REPUESTOS, 1 U EXPEDIENTES DE DOCTRINA. CRÉDITO ANTE EL ALTO MANDO 50 → 56."
- **Órdenes**: `AcceptContractCommand`, `RefuseContractCommand`, `DeliverContractCommand` (retira de Base Central lo
  que falta o lo que haya; admite entregas parciales) y `AbandonContractCommand` (rescindir cuenta como incumplido).
  Cada denegación lleva su causa, por ejemplo "SIN PLAZA: 2 CONTRATOS EN CURSO DE 2".
- **Repliegue y prestigio**:
  - Dos méritos nuevos: CONTRATOS CUMPLIDOS (+1 expediente cada uno, hasta 6) y CONTRATOS INCUMPLIDOS (−1 cada uno,
    hasta −4). El repliegue pasa a tener 10 méritos.
  - El crédito y los totales pasan con el repliegue; ofertas, contratos en curso y medidas no.
  - El cuadro de mando doctrinal cuenta las medidas de contratos como origen transitorio CONTRATOS DEL ALTO MANDO
    (`hcc:`), y pasa a 17 orígenes.
- **Panel CONTRATOS DEL ALTO MANDO** en la pestaña ARCHIVO, bajo el repliegue:
  - Crédito con su barra, ofertas por pliego, escalón siguiente, factor de recompensa, plazas y próximo pliego.
  - Ofertas del pliego en vigor con objetivo, recompensa, penalización y vigencia, con ACEPTAR y REHUSAR.
  - Contratos en curso con barra de avance (ámbar en los límites, roja con menos de 12 h), plazo, ENTREGAR y
    RESCINDIR.
  - Medidas en vigor, libro de contratos, diario del enlace y totales.
- **Arquitectura**:
  - Datos en `contracts.json`, validados por `ContractValidator`.
  - Simulación en `Progression/Contracts`: `ContractState`, `ContractSystem` y las órdenes, sin MonoBehaviour.
  - Presentación en `ContractModel` y vista en `ContractPanelView`.
  - Guardado bajo `prog.contracts` con pliego, contratos en curso, medidas, enfriamientos, libro y diario.
  - Una partida de la 0.0.68 abre el enlace al cargar, con crédito 50.

**Escenario `Contracts`** (9/9 conformes):
- Dos líneas con la misma semilla y la conducción del escenario de investigación, durante 10 días.
  - CONTRATOS acepta en cada pliego lo que su plana mayor estima cumplible con el ritmo de las últimas 24 h y
    entrega cada hora.
  - CONTROL no acepta nada.
  - La gemela sigue a CONTRATOS y se guarda y carga a las 06:30 del día 5.
- 10 pliegos por línea, a las 06:00 de cada jornada, con 0 fallos de elegibilidad, orden o cantidad.
- CONTRATOS acepta 9 de 28 ofertas y los cumple todos (2 entregas): ERA, PMU, LPE, ERA, RRE, LPE, CAB, NPA y RSP.
  9 cierres comprobados contra su regla, el crédito cierre a cierre y la recompensa en Base Central, con 0 fallos.
  1.200 comprobaciones de medidas en el registro, con 0 fallos.

  | Día | CONTRATOS: crédito | Cumplidos | Expedientes | CONTROL: crédito |
  |---|---|---|---|---|
  | D+1 | 50 | 0 | 0 | 50 |
  | D+3 | 60 | 2 | 2 | 50 |
  | D+5 | 74 | 5 | 4 | 50 |
  | D+7 | 86 | 7 | 6 | 50 |
  | D+10 | 100 | 9 | 10 | 50 |

- Al cierre:
  - CONTRATOS: crédito 100/100, 4 ofertas por pliego, recompensa ×1,50, 10 expedientes de doctrina, mérito +6 y
    valoración del Alto Mando 21,98.
  - CONTROL: crédito 50, 0 expedientes y valoración 16,08.
- La gemela es idéntica hasta el final y el panel solo lee.
- Coste: unos 12 µs y 44 B por ciclo; el panel se refresca en 0,02 ms.

**Pruebas:** 913/913, de ellas 13 nuevas de los contratos.

## 0.0.68: Dashboard de Doctrina

- **Cuadro de mando doctrinal** (`board.json`): entra en servicio en la Oficina de Doctrina en el minuto en que se
  constituye. Lee todos los modificadores en vigor y responde a tres preguntas: qué gana cada área, de dónde sale esa
  ganancia y cuánto de ella sobrevive al repliegue.
  - Cuatro áreas, cada una con sus ramas de doctrina y del árbol permanente:

    | Área | Abreviatura | Ramas | Indicadores |
    |---|---|---|---|
    | INDUSTRIA DE GUERRA | IND | industria (doctrina y árbol) | cadencia de líneas, producción manual, desgaste y averías de maquinaria |
    | SOSTENIMIENTO | LOG | logística (doctrina y árbol) | riesgo en ruta, combustible, desgaste de la flota, averías en ruta, velocidad de convoyes |
    | FRENTE | FRE | frente (doctrina y árbol) | vigilancia, daño infligido, bajas propias, gasto de munición, preaviso de amenaza |
    | MANDO Y RETAGUARDIA | RET | retaguardia y mando | investigación, redacción, oficiales de Estado Mayor, moral operativa, cupo de raciones |

  - 19 indicadores, cada uno con su sentido (más es mejor, o menos es mejor), su escala (factor o suma con unidad), su
    objetivo de ganancia y su peso. La nota de un indicador es su ganancia total contra el objetivo (0 a 100). El área
    pondera sus indicadores y el índice doctrinal es la media de las cuatro áreas.
  - 16 orígenes por prefijo de fuente, en tres niveles:
    - Permanentes, que pasan el repliegue: expedientes de doctrina, árbol permanente, condecoraciones y archivo del
      Alto Mando.
    - De campaña: investigación, mejoras, plantas y personal de retaguardia.
    - Transitorios: sectores sostenidos, posturas, órdenes ejecutivas y sus secuelas, incidentes, reconocimiento,
      combustible y OTRAS FUENTES, que recoge lo que no tiene origen catalogado.
- **Corte** (`DoctrineBoardSystem`, Reporting, orden 30): se hace al cierre del ciclo, con todas las fuentes del
  minuto ya puestas. Hay corte cada hora en punto y también en el minuto en que entra en vigor una medida doctrinal
  (un expediente codificado o un rango adoptado).
  - Cada fuente se asigna a su origen por el prefijo más largo. La ganancia de cada indicador se rehace por origen y
    se separa en parte permanente, de campaña y transitoria. La total sale del registro de modificadores.
  - Un cambio de al menos el 5 % del objetivo queda anotado con sus dos orígenes principales como causa, por ejemplo
    "VIGILANCIA +3.0 % → +6.0 %: ÁRBOL PERMANENTE +3.0 %". Se guardan los 12 últimos.
  - El corte no asigna memoria al recorrer las fuentes (`ModifierRegistry.CopySourcesTo`).
- **Recomendación**:
  - Recorre las áreas de menor a mayor nota. En cada una elige la medida al alcance que más la sube, simulando sus
    efectos sobre el corte.
  - Son medidas al alcance los expedientes con pruebas reunidas o suspendidos, si la mesa de redacción está libre, y
    el siguiente rango del árbol, si es pagable y cumple sus requisitos.
  - Ejemplo: "REDACTAR DOC-FRE-1 INSTRUCCIÓN DE DEFENSA NOCTURNA", con la razón "FRENTE 0 → 8 (+8), ÍNDICE DOCTRINAL
    +2.1. VIGILANCIA +4 %; CODIFICACIÓN EN …". Para una norma: "ADOPTAR INSTRUCCIÓN DE CENTINELAS R2 POR 6 EXD".
  - `FollowBoardRecommendationCommand` la recalcula y la atiende con la orden de redacción o de adopción. Con el
    identificador esperado rechaza una recomendación caducada. Sin oficina responde "OFICINA DE DOCTRINA SIN
    CONSTITUIR".
- **Parte doctrinal de las 0800**: índice y su variación en 24 h, nota de cada área, parte permanente, de campaña y
  transitoria, indicadores en pérdida, cambios del día, área más débil y recomendación. Cada parte añade un asiento a
  la serie de 7 días.
- **Modo CUADRO DE MANDO en la pestaña DOCTRINA**, tercer conmutador junto a EXPEDIENTES y ÁRBOL PERMANENTE:
  - Índice con barra y serie en columnas.
  - Barra en tres tramos: permanente, de campaña y transitorio.
  - Aviso en ámbar si la ganancia depende de lo transitorio o hay indicadores en pérdida.
  - Recomendación con su botón REDACTAR, REANUDAR o ADOPTAR.
  - Cada área con su nota, su serie y sus indicadores: ganancia total, desglose por nivel, tres orígenes principales y
    nota con barra. El área más débil y la recomendada van marcadas.
  - Orígenes del último corte, cambios con causa, parte y cierre de las campañas anteriores.
- **Arquitectura**:
  - Datos en `board.json`, validados por `DoctrineBoardValidator`.
  - Simulación en `Progression/Doctrine`: `DoctrineBoardState`, `DoctrineBoardSystem` y la orden, sin MonoBehaviour.
  - Presentación en `DoctrineBoardModel` y vista en `DoctrineBoardView`.
  - Guardado bajo `prog.board` con el corte, la serie, los cambios y la recomendación.
  - El legado pasa el índice de cierre de cada campaña, hasta 8. Una partida de la 0.0.67 abre el cuadro de nuevo con
    la oficina.

**Escenario `DoctrineBoard`** (9/9 conformes):
- Dos líneas con la misma semilla, la conducción del escenario de investigación y 24 expedientes de doctrina en el
  archivo, durante 10 días.
  - CUADRO atiende cada hora la recomendación del cuadro.
  - CATÁLOGO redacta por orden del catálogo y adopta la primera norma pagable.
  - La gemela sigue a CUADRO y se guarda y carga a las 0500 del día 5.
- El cuadro entra en servicio a las 00:01 del día 2, el mismo minuto que la oficina, con un solo parte de entrada.
- 396 cortes comprobados contra el registro, con 0 fallos de fuentes, de ganancia total o de parte permanente
  rehecha fuente a fuente.
- 28 medidas comprobadas: cada expediente codificado y cada norma adoptada deja su cambio en ese minuto con su origen
  como causa.
- CUADRO atiende 16 recomendaciones (9 redacciones y 7 normas), siempre desde el área más débil que tiene medida al
  alcance.

  | Día | CUADRO: índice | CATÁLOGO: índice |
  |---|---|---|
  | D+2 | 13,0 | 11,6 |
  | D+5 | 22,6 | 24,6 |
  | D+7 | 36,0 | 31,0 |
  | D+9 | 36,0 | 31,0 |

- Al cierre:
  - CUADRO: índice 36 (IND 31, LOG 20, FRE 40, RET 53).
  - CATÁLOGO: índice 31 (IND 22, LOG 20, FRE 23, RET 59).
  - Sostenimiento queda en 20 en las dos líneas: no hay medida al alcance que lo mejore.
- La gemela es idéntica hasta el final y la pestaña solo lee.
- Coste: unos 7,6 µs y 43 B por ciclo; cada corte, 5 µs y 136 B; el modo se refresca en 0,06 ms.

**Pruebas:** 900/900, de ellas 12 nuevas del cuadro de mando. Escenarios sin cabeza: 613/613.

## 0.0.67: Inteligencia y Reconocimiento

- **Sección de Reconocimiento** (`recon.json`): entra en servicio con el enlace del perímetro con dos equipos de cuatro
  hombres; salen con tres aptos como mínimo.
  - Heridos al puesto de socorro durante 36 h; los muertos dejan vacantes que la reserva cubre en 48 h.
  - EQUIPOS DE RECONOCIMIENTO ADICIONALES (`upg.front.recon`, dos niveles) suma un equipo por nivel, hasta seis.
- **Información por sector**: calidad, hora, misión que la trajo, contactos previstos de noche (con ruido según la
  calidad) y composición. Su valor cae en línea recta y se anula a las 24 h: AL DÍA, RECIENTE, ANTIGUA, SIN DATOS.
  - Con el valor al máximo adelanta 3 h el preaviso de horda sobre el sector y mejora un 15 % la vigilancia de sus
    accesos. Rige como fuente `rcn:<sector>` con `combat.warning.<sector>` y `combat.watch.<sector>`.
  - El valor se aplica a cada hora en punto y al regresar cada misión. Sin información el frente es idéntico al de
    la 0.0.66.

  | Misión | Autorización | Duración | Coste | Calidad | Alcance | Riesgo por hora | Ventana |
  |---|---|---|---|---|---|---|---|
  | PAP PATRULLA A PIE | frente | 3 h | 6 raciones | 60 % | sector | 4 % | 0600–1700 |
  | PMO PATRULLA MOTORIZADA | rutas | 2 h | 20 L | 70 % | sector y vecinos al 35 % | 3 % | 0600–1700 |
  | PNE PATRULLA NOCTURNA DE ESCUCHA | guardia nocturna | 4 h | 6 raciones | 90 % | sector; descubre hordas | 2 % | 1800–0400 |
  | OBA OBSERVATORIO AVANZADO | frente | 12 h | 12 raciones y 5 L | 80 % | sector; descubre hordas; novedades cada hora | 1 % | todo el día |
  | VRA VUELO DE RECONOCIMIENTO | helicóptero de carga | 1 h | 60 L y 1 repuesto | 50 % | todo el frente, sin equipo | — | 0600–1700, una cada 12 h |

- **Contactos** (`ReconSystem`, Frontline, orden 4, antes de la amenaza):
  - El riesgo por hora se escala con la amenaza del sector (×0,25 a ×4) y se dobla con una horda sobre él.
  - Las bajas se reparten entre muertos y heridos con la letalidad del catálogo por la del frente.
  - Con bajas, la patrulla rompe el contacto y se repliega con la parte de la información de lo recorrido.
  - Si el sector cae, la misión se pierde.
- **Hordas en formación**: la patrulla de escucha y el observatorio, tras una hora en posición, descubren la horda
  decidida y aún no anunciada sobre su sector. La Sección de Inteligencia la anuncia en el acto. Al anunciarse cada
  horda la sección cuenta el preaviso ganado frente al natural.
- **Órdenes**:
  - `ReconMissionCommand` comprueba, por este orden: autorización, sector, sector caído, sector cubierto, ventana,
    enfriamiento, equipo libre y coste ("BASE CENTRAL NO CUBRE EL COSTE: 2 DE 6 U DE RACIONES").
  - `RecallReconCommand` repliega una misión con la parte de su información.
  - `ReconPlanCommand` pone un plan por sector: la misión sale sola a la hora en punto cuando la información baja del
    30 % y hay equipo, ventana y coste.
- **Parte de inteligencia de las 1700**: información de cada sector, misiones en curso, equipos, heridos y vacantes.
  Solo se da cuando la sección ha tenido actividad: sin misiones no hay nada que comunicar.
- **Panel SECCIÓN DE RECONOCIMIENTO en FRENTE**, tras el apoyo de fuegos:
  - Equipos con aptos, heridos y vacantes.
  - Cada sector con su barra (ámbar si la información es antigua), su vigencia, sus efectos, la misión en curso y el
    plan.
  - Misiones para el sector seleccionado y las de todo el frente, con coste, calidad, riesgo, ventana y la razón si
    no salen; ORDENAR y PLAN / RETIRAR PLAN.
  - Misiones en curso con avance y REPLEGAR; diario y totales.
- **Arquitectura**:
  - Datos en `recon.json`, validados por `ReconValidator`.
  - Simulación en `Combat/Recon`: `ReconState`, `ReconSystem` y las tres órdenes, sin MonoBehaviour.
  - `PerimeterState` y `ThreatState` leen las estadísticas por sector, neutras sin fuente.
  - Presentación en `ReconPanel` y vista en `ReconPanelView`.
  - Guardado bajo `cmb.recon` con el valor aplicado, para que la partida cargada rehaga exactamente las mismas
    fuentes. Flujo de azar propio `cmb.recon`. Una partida de la 0.0.66 abre la sección de nuevo con el enlace.

**Escenario `Recon`** (9/9 conformes):
- Tres líneas con la misma semilla, la misma amenaza, las mismas autorizaciones y el mismo abasto diario durante trece
  días.
  - RECONOCIMIENTO compra los dos equipos adicionales, pone plan de escucha nocturna sobre los seis sectores y ordena
    cada día a las 1300 una patrulla motorizada sobre el sector peor conocido.
  - CONTROL no da órdenes.
  - La gemela sigue a RECONOCIMIENTO y se guarda y carga a las 1800 del día 6 con tres patrullas fuera.

| Horda | Primer contacto | CONTROL: anunciada | RECONOCIMIENTO: anunciada | Preaviso con reconocimiento |
|---|---|---|---|---|
| Día 3 sobre CE | 2326 | 2126 | 1900, descubierta por la patrulla | 4 h 26 min |
| Día 7 sobre PN | 2317 | 2117 | 1927, información al 61 % a las 1800 | 3 h 50 min |
| Día 10 sobre HC | 0044 | 2244 | 1900, descubierta por la patrulla | 5 h 44 min |
| Día 12 sobre CE | 2308 | 2108 | 1900, descubierta por la patrulla | 4 h 8 min |

- Preaviso medio antes del primer contacto: 4 h 32 min con reconocimiento frente a 2 h en CONTROL.
- 82 misiones (69 por plan, 13 motorizadas): 72 cumplidas y 10 replegadas tras 12 contactos, con 3 muertos y 13
  heridos.
- Cada salida por plan es a la hora en punto, en su ventana, con la información por debajo del 30 % y sin otra misión
  sobre el sector.
- Cada minuto la fuente de cada sector es su información aplicada, y ninguna otra. CONTROL anuncia cada horda a su
  hora natural, sin ninguna fuente.
- La gemela es idéntica hasta el final y la pestaña solo lee.
- Coste: unos 6,5 µs y 57 B por ciclo; la pestaña FRENTE se refresca en 0,25 ms.

**Pruebas:** 888/888, de ellas 15 nuevas de reconocimiento. Escenarios sin cabeza: 604/604.

## 0.0.66: Eventos Tácticos Aleatorios Serios

- **Centro de Operaciones Tácticas** (`incidents.json`): 12 h de calma al abrir la campaña, una media de 14 h entre
  incidentes, separación mínima de 6 h y como mucho dos abiertos a la vez. A cada hora en punto se tira la apertura
  (1/14) y la clase se sortea por peso entre las autorizadas, sin abrir, fuera de su enfriamiento y con su condición
  de existencias. El parte llega con prioridad inmediata, con el plazo y las opciones.

  | Incidente | Rama | Plazo | Opciones (la última o la marcada se aplica sin orden) |
  |---|---|---|---|
  | CIV COLUMNA DE CIVILES EN EL CONTROL NORTE | personal | 2 h | admitir con cuarentena (60 raciones, 85 %) / desviar con escolta (30 L) / **cerrar el control** |
  | FUE CONATO DE INCENDIO EN EL PARQUE DE COMBUSTIBLE | industria | 45 min | extinción (2 repuestos, 80 %) / **aislar y dejar que se consuma**: −30 % del combustible |
  | SUB AVERÍA EN LA SUBESTACIÓN DE LA NAVE | industria | 90 min | reparación de urgencia (3 repuestos, 85 %) / **acometida de reserva**: cadencia −20 % 12 h |
  | LOT LOTE DE MUNICIÓN 9 MM DEFECTUOSO | industria | 3 h | retirar el lote / revisión en el taller / **mantener en servicio**: eficacia −8 %, consumo +10 % 24 h |
  | PTE PUENTE DE LA RUTA SUR DAÑADO | logística | 3 h | ingenieros (120 kg de chatarra, 90 %) / **desvío**: convoyes −25 %, riesgo +20 % 36 h |
  | DEP DEPÓSITO CIVIL INTACTO EN EL POLÍGONO | logística | 4 h | salvamento con escolta (40 L, 75 %): chatarra, repuestos y raciones / **no intervenir** |
  | ENL PÉRDIDA DE ENLACE CON UN PUESTO AVANZADO | logística | 2 h | patrulla de enlace (20 L, 85 %) / **esperar**: riesgo en ruta +15 % 12 h |
  | MOV MOVIMIENTO DE INFECTADOS AL NORDESTE | frente | 2 h | fuego de mortero (2 cajas): presión −15 % / vigilancia (20 L) / **sin medidas**: presión +20 % 12 h |
  | BRE BRECHA EN LA ALAMBRADA DEL PERÍMETRO | frente | 90 min | zapadores (50 kg de chatarra, 90 %) / **dejarla para el relevo**: bajas +15 %, presión +10 % 12 h |
  | FIE FIEBRE EN EL ACUARTELAMIENTO | personal | 3 h | aislar y hervir el agua (25 L, 85 %): 3 a enfermería / **mantener el servicio**: 8 a enfermería 48 h |
  | VIV FALTA DE EXISTENCIAS EN LA CÁMARA DE VÍVERES | personal | 4 h | investigación y guardia: −5 % de raciones / **sin investigación**: −15 % |

  - Las opciones con riesgo tienen su fracaso en el catálogo: por ejemplo, la extinción fallida pierde el 20 % del
    combustible y deja dos hombres con quemaduras.
  - La opción sin orden nunca tiene coste.
- **Orden del mando** (`ResolveIncidentCommand`):
  - Exige el incidente abierto y el coste de la opción cubierto en Base Central ("BASE CENTRAL NO CUBRE EL COSTE: 1 DE
    2 CAJAS MORTERO 81MM").
  - Cobra el coste, tira el riesgo una sola vez y aplica las consecuencias en el acto:
    - material para Base Central; lo que no cabe se pierde con su parte;
    - una parte de las existencias perdida;
    - hombres de retaguardia en servicio a enfermería;
    - efectos temporales como fuente `inc:<número>`.
- **Plazo** (`IncidentSystem`, Environment, orden 85):
  - Aviso prioritario a 30 minutos del plazo.
  - Al vencer, se aplica la opción prevista con parte prioritario.
  - Los efectos se retiran a su hora con su parte.
- **Enfermería**: nuevo `RearPersonnelState.Hospitalize`. Elige con el flujo de consecuencias a los hombres en
  servicio, asienta cada baja en el diario de personal y recalcula presentes y rendimientos. El alta la da la jefatura
  de personal.
- **Incidentes por guion**: `RaiseIncidentCommand` abre una clase concreta fuera del sorteo, para guiones de campaña,
  pruebas y escenarios.
- **Opción de campaña**: `GameConfig.RandomIncidents` (casilla en `GameConfigAsset`, activada por defecto) suspende los
  incidentes aleatorios. Se fija al abrir la campaña y se guarda con ella.
  - Las pruebas unitarias y los escenarios calibrados la desactivan, para medir cada sistema contra su CONTROL.
  - `TestGames.WithIncidents` y el escenario de incidentes la activan.
- **Panel del Centro de Operaciones Tácticas en MANDO**, sobre el gabinete:
  - Incidentes abiertos con su parte y su plazo con barra, en rojo los últimos 30 minutos.
  - Un botón por opción con su coste, su riesgo y sus consecuencias en éxito y fracaso, la marca de la que se aplica
    sin orden y la razón si no se puede.
  - Efectos en vigor, cadencia, diario y totales.
- **Arquitectura**:
  - Datos en `incidents.json`, validados por `IncidentValidator`.
  - Simulación en `Progression/Incidents`: `IncidentState`, `IncidentSystem`, `ResolveIncidentCommand` y
    `RaiseIncidentCommand`, sin MonoBehaviour.
  - Presentación en `IncidentModel` y vista en `IncidentPanelView`.
  - Guardado bajo `prog.incidents`, con flujos de azar propios para la apertura y las consecuencias; al cargar se
    rehacen las fuentes desde el estado. Una partida de la 0.0.65 abre con el centro sin incidentes.

**Escenario `Incidents`** (11/11 conformes):
- Dos líneas con el sorteo real durante seis días, misma semilla y mismo abasto diario. MANDO ordena la primera opción
  que Base Central cubre en el minuto siguiente a cada parte. SIN ÓRDENES deja vencer cada plazo.
- Dos líneas con los incidentes aleatorios suspendidos abren las once clases por guion cada 5 h. BATERÍA ordena la
  primera opción y BATERÍA SIN ÓRDENES deja vencer el plazo.

| Medida | MANDO | SIN ÓRDENES | BATERÍA | BATERÍA SIN ÓRDENES |
|---|---|---|---|---|
| Incidentes (por orden / sin orden) | 7 (7 / 0) | 7 (0 / 7) | 11 (11 / 0) | 11 (0 / 11) |
| Opciones con riesgo (éxito / fracaso) | 6 (5 / 1) | — | 8 (8 / 0) | — |
| Hombres a enfermería | 5 | 8 | 3 | 8 |
| Combustible perdido | 15 L | 90 L | 15 L | 90 L |
| Minutos con la cadencia de las líneas mermada | 119 | 2.160 | 119 | 2.160 |
| Minutos con los convoyes frenados | 0 | 0 | 479 | 2.160 |
| Minutos con más presión sobre el perímetro | 0 | 1.440 | 0 | 1.440 |

- Las aperturas de las dos líneas con sorteo coinciden: D+1 14:00, D+2 03:00, D+2 12:00, D+3 06:00, D+3 16:00, D+3
  22:00 y D+4 12:00. Todas son a la hora en punto, tras la calma, con 6 h de separación y fuera del enfriamiento de su
  clase.
- Cada cierre se comprueba en Base Central, en enfermería y en el registro:
  - coste exacto;
  - material recuperado, incluida la carga sin cabida que se pierde;
  - parte perdida;
  - hombres a enfermería;
  - efecto con su hora.
- Cada minuto rigen la fuente de cada efecto en vigor y ninguna otra, y cada efecto cesa en su minuto.
- Sin orden, cada incidente se cierra en su minuto con la opción prevista, tras el aviso de los últimos 30 minutos.
- Las dos gemelas son idénticas hasta el final: una guardada con el sorteo en curso y otra con LOT-4 abierto y dos
  efectos en vigor. El panel solo lee.
- Coste: unos 7 µs y 27 B por ciclo; el panel se refresca en 0,01 ms.

**Pruebas:** 873/873, de ellas 13 nuevas de incidentes. Escenarios sin cabeza: 595/595.

## 0.0.65: Órdenes Ejecutivas con enfriamiento

- **Gabinete del Mando** (`executive.json`): dos plazas de orden simultánea y diez órdenes ejecutivas. Cada orden tiene
  su autorización del Alto Mando, vigencia, enfriamiento, coste, mantenimiento por hora, medidas y, en cinco de ellas,
  una secuela al cesar.

  | Orden | Autorización | Vigencia / enfriamiento | Coste y mantenimiento | Medidas | Secuela al cesar |
  |---|---|---|---|---|---|
  | JIL JORNADA INTENSIVA EN LAS LÍNEAS | líneas de prensa | 8 h / 24 h | 30 raciones | cadencia de las líneas +20 %, desgaste +30 % | moral de retaguardia −4 durante 12 h |
  | REC RECONEXIÓN ESCALONADA DE LA RED | red eléctrica | 12 h / 12 h | — | gasóleo de los grupos −25 %, cadencia −10 % | — |
  | PVC PRIORIDAD DE VÍA PARA CONVOYES | rutas | 12 h / 24 h | 60 L de combustible y 8 L por hora | velocidad de convoyes +20 %, riesgo en ruta −15 % | — |
  | AMP ALERTA MÁXIMA EN EL PERÍMETRO | frente | 6 h / 18 h | 5 L de combustible por hora | vigilancia +25 %, aviso de amenaza +1 | moral del frente −3 durante 6 h |
  | FLB FUEGO LIBRE | frente | 4 h / 12 h | — | eficacia del fuego +15 %, consumo de munición +40 % | — |
  | ECM ECONOMÍA DE MUNICIÓN | frente | 12 h / 12 h | — | consumo de munición −30 %, eficacia del fuego −10 % | — |
  | TFU TRABAJOS DE FORTIFICACIÓN URGENTES | frente | 8 h / 24 h | 60 kg de chatarra | reparación de posiciones +60 % | moral del frente −2 durante 8 h |
  | LER LEVA DE RESERVISTAS | frente | 24 h / 3 días | 40 raciones | reemplazos +60 %, instrucción −2 | moral de retaguardia −2 durante 24 h |
  | REX RANCHO EXTRAORDINARIO | — | 12 h / 2 días | 80 raciones | moral +5 | — |
  | PET PRIORIDAD DE ESTUDIO TÉCNICO | — | 12 h / 24 h | 2 repuestos | estudio +30 %, redacción de doctrina +30 % | — |

  - JIL y REC son excluyentes entre sí (grupo industria), igual que FLB y ECM (grupo fuego).
  - La OFICINA DE ENLACE DEL GABINETE (`upg.command.cabinet`, dos niveles, 200 kg de chatarra y 6 repuestos) da una
    plaza más y un 10 % menos de enfriamiento por nivel.
- **Cursar** (`ExecutiveOrderCommand`), con las comprobaciones en este orden: autorización, en vigor, enfriamiento,
  exclusión por grupo, plaza y coste. Cada denegación da su motivo, por ejemplo "SIN PLAZA EN EL GABINETE: 2 DE 2
  ÓRDENES EN VIGOR" o "BASE CENTRAL NO CUBRE EL COSTE: 10 DE 80 U DE RACIONES". La orden cursada da parte con la
  vigencia, las medidas, el coste, el mantenimiento, la secuela, el enfriamiento y las plazas en uso.
- **Ciclo de una orden** (`ExecutiveSystem`, Environment, orden 80):
  - CUMPLIDA a su hora. CESAN LAS MEDIDAS, entra la secuela si la tiene y empieza el enfriamiento.
  - REVOCADA POR EL MANDO cuando se ordena, con la secuela y el enfriamiento completo desde la revocación.
  - CADUCADA, con parte prioritario, si Base Central no cubre el mantenimiento de la hora.
  - Da parte cuando cesa la secuela y cuando la orden queda DISPONIBLE DE NUEVO. Cada nueva autorización del Alto Mando
    se anuncia una sola vez.
  - Las medidas rigen como fuente `exo:<id>` y la secuela como `exs:<id>`.
- **Moral por órdenes**: término nuevo ÓRDENES DEL MANDO en la moral de las escuadras (`personnel.morale.front`) y de
  la retaguardia (`personnel.morale.rear`).
- **Panel del Gabinete en MANDO**:
  - Plazas en uso y enfriamiento, órdenes en vigor y secuelas.
  - Cada orden con su rama, situación con barra, medidas, secuela, condiciones y CURSAR o REVOCAR, con la razón si no
    se puede.
  - Diario del gabinete y totales.
- **Correcciones**:
  - `ind.speed` (cadencia de las líneas) no se aplicaba a ninguna línea, así que el prestigio, la doctrina, el árbol y
    el hito de producción de munición no tenían efecto en la nave. Ahora multiplica la cadencia de toda línea con
    receta industrial.
  - `combat.lethality` es la parte de nuestras bajas que muere, como la usa el hospital de campaña. INF-02, la NORMA
    DE CONTENCIÓN, la norma de puntería del árbol y el hito de contención la usaban como fuego propio, de modo que
    subían nuestros muertos. Pasan a `combat.damage`, EFICACIA DEL FUEGO, que ahora multiplica el fuego del perímetro.
  - `combat.ammo.use` multiplica ahora el gasto de cada ráfaga. Antes no lo leía nadie.
  - Escenario `Honours` recalibrado: con la eficacia del fuego en servicio las escuadras abaten antes y suman menos
    combates en línea. La primera propuesta de CMC llega el D+7, y la comprobación de hechos acepta la propuesta
    pendiente.
- **Arquitectura**:
  - Datos en `executive.json`, validados por `ExecutiveValidator`.
  - Simulación en `Progression/Executive`: `ExecutiveState`, `ExecutiveSystem` y `ExecutiveOrderCommand`, sin
    MonoBehaviour.
  - Presentación en `ExecutiveModel` y vista en `ExecutivePanelView`.
  - Guardado bajo `prog.executive`; al cargar se rehacen las fuentes desde el estado. Una partida de la 0.0.64 abre
    con el gabinete sin órdenes.

**Escenario `Executive`** (16/16 conformes). Cinco días con la conducción del escenario de investigación y una cebadora
automática real; una línea CONTROL con la misma semilla no cursa órdenes. El mando:
- cursa REX y PET en el primer minuto, y AMP se queda sin plaza;
- al cumplirse, cursa JIL y FLB, y REC queda excluida;
- compra la oficina de enlace y cursa PVC, LER y TFU, y AMP vuelve a quedarse sin plaza, ahora con 3 de 3;
- revoca LER a las 6 h;
- vuelve a cursar REX al terminar su enfriamiento;
- deja caducar AMP sin combustible para la segunda hora.

| Medida | Gabinete | CONTROL |
|---|---|---|
| Ciclos de la cebadora en las 8 h de JIL | 92 (desgaste +0,36) | 78 (desgaste +0,23) |
| Cartuchos disparados en las 4 h de FLB | 9.703 | 8.175 |
| Moral de retaguardia por la secuela de JIL | −4 con su término | 0 |
| Órdenes cursadas | 9: 7 cumplidas, 1 revocada, 1 caducada | 0 |

- Cada minuto la prensa marcha a ×1,20 de CONTROL mientras rige JIL.
- Cada minuto rigen la fuente de cada orden en vigor y la de cada secuela, y ninguna otra. Nunca hay más órdenes que
  plazas ni dos del mismo grupo.
- Los 37 intentos de volver a cursar en enfriamiento se deniegan.
- Cada orden cursada descuenta exactamente su coste.
- La gemela, guardada con tres órdenes en vigor, una secuela y tres enfriamientos, es idéntica hasta el final. El panel
  solo lee.
- Coste: unos 9 µs y 29 B por ciclo; el panel se refresca en 0,01 ms.

**Pruebas:** 860/860, de ellas 12 nuevas del gabinete. Escenarios sin cabeza: 584/584.

## 0.0.64: Hitos y Medallas

- **Junta de Recompensas** (`honours.json`): cuatro condecoraciones por orden de precedencia, cada una con cupo por
  campaña y la moral que da su titular mientras sirve.

  | Condecoración | Se propone por | Cupo | Moral |
  |---|---|---|---|
  | CRUZ AL MÉRITO EN COMBATE (CMC) | 15 combates en línea | 6 | +3 a su escuadra |
  | CRUZ DE GUERRA (CG) | jefe de escuadra en posición en el sector al rechazar una horda | 3 | +4 a su escuadra |
  | MEDALLA DE HERIDO EN COMBATE (MHC) | herido que vuelve al servicio, por derecho | sin cupo | +1 a su escuadra |
  | CRUZ AL MÉRITO MILITAR CON DISTINTIVO BLANCO (CMB) | 30 días en su oficio de retaguardia | 3 | +2 a la retaguardia |

- **Propuestas**:
  - Los jefes proponen a la hora en punto.
  - Una horda cuenta como rechazada si su sector no ha caído; el nuevo contador es `cmb.hordes.repelled`.
  - Cada hombre recibe una sola propuesta y una sola condecoración de cada clase por campaña.
- **La junta** se reúne a las 1900 una vez por jornada.
  - Concede por precedencia, mérito (combates, días o infectados de la horda), antigüedad y número, mientras quede cupo.
  - No resuelve las propuestas reservadas.
  - Si el titular ha caído, la concesión es a título póstumo.
- **Órdenes del mando** (`HonourOrderCommand`):
  - CONCEDER en el acto, solo con cupo. Sin cupo se deniega con el motivo, por ejemplo "SIN CUPO DE CMC EN LA CAMPAÑA:
    6 DE 6 CONCEDIDAS".
  - RESERVAR o LEVANTAR RESERVA.
  - DESESTIMAR: la propuesta no se vuelve a hacer en la campaña.
- **Moral de los condecorados**: dos términos nuevos en el objetivo de moral.
  - CONDECORADOS EN LA ESCUADRA, con tope 8.
  - CONDECORADOS DE RETAGUARDIA, con tope 6.
  - Quien muere, es evacuado o causa baja deja de sumar. Su suerte queda en la condecoración y da parte.
- **Libro de hitos del mando**:
  - Siete hitos de servicio con tres grados cada uno. Su cifra es la suma de todas las campañas.

    | Hito | Grados | Efecto por grado |
    |---|---|---|
    | Jornadas de servicio | 7 / 30 / 90 | moral +1 |
    | Cartuchos fabricados | 25.000 / 100.000 / 400.000 | cadencia de las líneas +1 % |
    | Infectados abatidos | 5.000 / 25.000 / 100.000 | letalidad +1 % |
    | Hordas rechazadas | 1 / 5 / 20 | vigilancia +1 % |
    | Convoyes completados | 30 / 120 / 500 | riesgo en ruta −2 % |
    | Expedientes de investigación cerrados | 10 / 30 / 80 | estudio +2 % |
    | Sectores recuperados | 1 / 5 / 15 | — |

  - Dos menciones del Alto Mando que se ganan una vez en cada campaña que las cumple:
    - PERÍMETRO ÍNTEGRO: 7 jornadas sin perder ningún sector.
    - BAJAS CONTENIDAS: 7 jornadas con 20 muertos en combate o menos.
  - Cada grado y cada mención ingresa expedientes de doctrina en el archivo. Cada grado pone en vigor su efecto como
    fuente `hon:<id>`.
  - El libro se abre con el primer repliegue. En la primera campaña solo se lleva la cuenta, y al abrir la segunda se
    inscriben los grados alcanzados.
- **Legado** `cmb.honours`:
  - Pasan con el repliegue el libro de honor (24 asientos), los totales, los grados con su campaña y la cifra de
    servicio.
  - Las condecoraciones en servicio de los hombres del cuadro de veteranos pasan con ellos y se reasignan a sus nuevos
    números.
  - El cupo, las propuestas y las desestimadas son de cada campaña.
- **Pestaña HONORES (F10)**, sin desbloqueo:
  - Junta con la próxima reunión, el cupo de cada condecoración con su barra y la moral de los condecorados.
  - Propuestas en el orden en que las resolvería la junta, con CONCEDER, RESERVAR y DESESTIMAR.
  - Condecorados de la campaña con su suerte.
  - Libro de hitos con el grado, la barra hasta el siguiente, el efecto en vigor y las menciones con su condición.
  - Libro de honor, diario y totales.
- **Correcciones**:
  - El cuadro de veteranos guardaba el momento de la baja de un incorporado en segundos y lo mostraba como minutos.
    Ahora lo guarda en minutos.
  - El prestigio guarda la bonificación del archivo tal como regía y la rehace así al cargar. Antes la recalculaba con
    lo que había en el archivo al cargar, y la partida cargada divergía si el archivo había cambiado después del cálculo
    del último ciclo.
- **Arquitectura**:
  - Datos en `honours.json`, validados por `HonoursValidator`.
  - Simulación en `Combat/Honours`: `HonoursState`, `HonoursSystem` (Frontline, orden 29) y `HonourOrderCommand`, sin
    MonoBehaviour.
  - Moral por la interfaz `IMoraleHonours`.
  - Guardado y legado bajo `cmb.honours`. Una partida de la 0.0.63 abre con el libro en blanco.

**Escenario `Honours`** (14/14 conformes). Dos campañas encadenadas de 7 días con la conducción del escenario de
doctrina; el frente combate solo. Una línea CONTROL con la misma semilla desestima cada propuesta. La campaña 2 tiene
además una gemela archivada tras el repliegue y guardada de nuevo el día 3.

| Medida | Junta | CONTROL |
|---|---|---|
| Campaña 1, concedidas | 21: CMC 6/6, CG 3/3, CMB 3/3, MHC 9 | 9 MHC por derecho; 28 propuestas desestimadas |
| Moral media de las escuadras con condecorados | 56,5 | 54,3 (las mismas escuadras), en 394 horas-escuadra |
| Campaña 2, al abrir | 3 grados de la campaña 1 inscritos con 3 expedientes; 3 condecoraciones heredadas con el cuadro | — |
| Campaña 2, al cierre | 28 concedidas, 49 en total; 2 menciones; 6 grados en vigor | — |

- Una sola junta por jornada, siempre a las 1900. Ninguna condecoración pasa de su cupo.
- El término de moral de cada escuadra y de la retaguardia coincide cada hora con el recalculado.
- En la primera campaña no hay grados, efectos ni expedientes de hitos.
- La gemela es idéntica hasta el final. La pestaña solo lee.
- Coste: unos 7 µs y 29 B por ciclo; la pestaña se refresca en 0,03 ms.

**Pruebas:** 848/848, de ellas 13 nuevas de recompensas. Escenarios sin cabeza: 568/568.

## 0.0.63: Cuadro de Veteranos

- **Cuadro de veteranos entre campañas** (`cadre.json`): una parte de la tropa y de la retaguardia pasa con el
  repliegue estratégico con su nombre, su empleo, su experiencia y su hoja de servicio.

  | Cuadro | Plazas | Mínimo | Conserva | Instrucción | Tope |
  |---|---|---|---|---|---|
  | VETERANOS DEL FRENTE (CVF) | 6 | 15 de experiencia | 90 % | +2 | 40 |
  | MAESTROS DE RETAGUARDIA (MAE) | 5, 1 por oficio | 20 días en el oficio | 90 % | +10 días de curso | 150 días |

  Las mejoras suman plazas con dos claves nuevas: `personnel.cadre.front` y `personnel.cadre.rear` (hasta 24).
- **Propuesta**: se calcula al leerla entre todos los hombres de la guarnición y de la plantilla que alcanzan el mínimo,
  heridos y en tránsito incluidos.
  - Orden: designados primero, después experiencia, combates y número.
  - En retaguardia, un maestro por oficio.
- **Designación** (`DesignateCadreCommand`): el mando pone a un hombre por delante de la experiencia, o le retira la
  designación.
  - Se deniega por debajo del mínimo, con todas las plazas designadas o con el oficio ya cubierto, y el parte da el
    motivo.
  - La designación cae sola si el hombre causa baja.
- **Relevo en el sitio al abrir la campaña**, antes del primer ciclo:
  - Cada veterano, de más a menos experiencia, releva al hombre menos experimentado de las plazas de jefe, después al de
    las de tirador, después al del resto, y por último al de la reserva.
  - El veterano toma el número, la plaza y la situación del relevado con su propio nombre. Su empleo es el que le da la
    experiencia, o el que traía si cabe en la plaza.
  - Cada maestro releva al menos experimentado de su oficio, con origen MAESTRO DEL CUADRO DE VETERANOS.
  - No se consume ningún flujo aleatorio: la plantilla, la filiación y la secuencia de números son las de una campaña
    sin cuadro.
- **Partes de la SECCIÓN DE PERSONAL**:
  - En el primer minuto, un parte prioritario de incorporación con los veteranos y maestros que abren la campaña.
  - Cada baja de un incorporado da parte una sola vez. Un muerto en combate, con su plaza, su hoja de servicio y el
    lugar, da parte prioritario y entra en la RELACIÓN DE CAÍDOS DEL CUADRO, que pasa de campaña en campaña. Un
    evacuado o cualquier otra baja da parte de rutina.
  - Parte de rutina cuando el cuadro del frente queda cubierto por primera vez.
- **Pestaña PERSONAL**: en la columna derecha, nuevo panel CUADRO DE VETERANOS, antes de FILIACIÓN DE RETAGUARDIA.
  - Campaña, incorporados al abrir con los que siguen y las bajas.
  - Veteranos del frente y maestros de retaguardia, cada uno con:
    - Barra de plazas cubiertas y sus reglas.
    - Propuesta con experiencia actual y con la que abriría.
    - Situación (PASA CON EL REPLIEGUE, FUERA DE PLAZA, HERIDO, DESIGNADO).
    - DESIGNAR o RETIRAR DESIGNACIÓN, con el motivo si no se puede.
  - Incorporados en esta campaña, con hoja de servicio, a quién relevó y su suerte.
  - Relación de caídos del cuadro, diario y totales.
- **Repliegue**: la vista previa de la pestaña ARCHIVO dice cuántos veteranos y maestros pasan con el cuadro.
- **Arquitectura**:
  - Datos en `cadre.json`, validados por `CadreValidator`.
  - Simulación en `Combat/Cadre`: `CadreState`, `CadreSystem` (Frontline, orden 28) y `DesignateCadreCommand`, sin
    MonoBehaviour.
  - Relevo en el sitio con `GarrisonState.Relieve` y `RearPersonnelState.Relieve`, sin flujos aleatorios.
  - Guardado y legado bajo `cmb.cadre`. Una partida de la 0.0.62 abre como primera campaña sin cuadro heredado.

**Escenario `Cadre`** (12/12 conformes). Tres campañas encadenadas de 7 días con la conducción del escenario de
doctrina; el frente combate solo. En la campaña 1 el mando designa el día 5 al hombre con más combates que queda fuera
de las plazas. Una línea SIN CUADRO con la misma semilla deja las plazas a cero antes de cada repliegue. La campaña 2
tiene además una gemela archivada tras el repliegue y guardada de nuevo el día 3.

| Medida | Con cuadro | Sin cuadro |
|---|---|---|
| Campaña 1 | cuadro del frente cubierto D+0 07:00; designado CBO. 1.º MÁRQUEZ HERRERA, D. (38 → abre con 36,2); pasan 6 veteranos y 5 maestros | idéntica salvo la designación |
| Campaña 2, jefes de escuadra (experiencia media) | 30,5 | 24,4 |
| Campaña 2, plazas de jefe y tirador | 24,7 | 21,8 |
| Campaña 2, veteranos en la guarnición | 87 | 84 |
| Campaña 2, días de oficio del más antiguo de cada oficio | 39,7 | 28,5 |
| Campaña 2, al cierre | 2 bajas en el cuadro (2 evacuados); repiten 2 veteranos y 5 maestros | — |
| Campaña 3 | 7 hombres en su tercera campaña; 22 pasos con el repliegue en total; archivada y cargada conforme | — |

- Los 6 veteranos relevan en el sitio a 6 hombres de la dotación inicial: misma plantilla, filiación y secuencia de
  números que la línea sin cuadro.
- Cada hora en punto, la propuesta cubre las plazas con hombres sobre el mínimo, los designados delante y un maestro por
  oficio.
- Un solo parte de incorporación por campaña con cuadro, y ninguno sin él.
- La gemela es idéntica hasta el final. La pestaña solo lee.
- Coste: unos 6 µs y 17 B por ciclo; el cuadro se refresca en 0,04 ms.

**Pruebas:** 835/835, de ellas 11 nuevas del cuadro. Escenarios sin cabeza: 554/554.

## 0.0.62: Árbol Permanente de Doctrina

- **Junta de Doctrina** (`tree.json`): invierte expedientes de doctrina del archivo de Base Central en normas
  permanentes. Lo adoptado rige desde ese minuto y en todas las campañas siguientes, y no se revoca.
  - Lo invertido sale del archivo: deja de contar para la bonificación del Alto Mando y no viaja con el repliegue.
  - El mando elige entre la bonificación temporal del archivo y una norma fija.
- **Catorce normas en cuatro ramas, 34 rangos en total.** El coste de cada rango crece sobre el anterior (coste ×
  crecimiento^(rango−1)). Llevar el árbol entero al tope cuesta 303 EXD.

  | Rama | Normas (rangos · coste por rango) | Efecto |
  |---|---|---|
  | MANDO Y ESTADO MAYOR | OFICIALES DE ESTADO MAYOR (2 · 6/12) | +1 oficial en la Oficina de Doctrina |
  | | MÉTODO DE REDACCIÓN (3 · 4/6/9) | redacción de doctrina +10 % |
  | | CRITERIO DEL ALTO MANDO (3 · 8/12/18) | méritos de la valoración +5 % |
  | | SALA DE ANÁLISIS PERMANENTE (2 · 10/20) | +1 analista en la Sección Técnica |
  | INDUSTRIA DE GUERRA | ACOPIO INICIAL (3 · 3/5/7) | 150 chatarra y 10 repuestos al abrir cada campaña |
  | | CADENCIA NORMALIZADA (3 · 5/8/13) | cadencia de las líneas +3 % |
  | | PRENSAS PREAUTORIZADAS (1 · 8) | prensa de fusil, prensas y empaquetadoras automáticas desde el primer minuto |
  | | MANTENIMIENTO PROGRAMADO (2 · 8/16) | desgaste de línea −5 % |
  | SOSTENIMIENTO | RESERVA DE COMBUSTIBLE (3 · 3/5/7) | 100 de combustible al abrir cada campaña |
  | | ALMACENES PREAUTORIZADOS (1 · 6) | obras de almacenamiento y sección de almacenes desde el primer minuto |
  | | PROCEDIMIENTO DE CONVOY (3 · 5/8/13) | riesgo en ruta −5 % |
  | DEFENSA DEL PERÍMETRO | INSTRUCCIÓN DE CENTINELAS (3 · 4/6/9) | vigilancia +3 % |
  | | TIRO DE PRECISIÓN (3 · 6/9/14) | letalidad +3 % |
  | | EVACUACIÓN SANITARIA (2 · 10/20) | bajas propias −5 % |

  Los efectos se acumulan por rango. Las normas de segundo nivel exigen una norma previa de su rama con el rango
  indicado.
- **Adopción**:
  - ADOPTAR exige la pestaña DOCTRINA autorizada, los requisitos de rama y el coste en el archivo.
  - El rango rige en el acto, su acopio se entrega en el acto y sus autorizaciones se conceden en el acto.
  - Parte de prioridad con lo que rige y lo que queda en el archivo.
  - Si la orden se deniega, el parte da el motivo: requisitos, archivo insuficiente o rangos completos.
- **Apertura de campaña con normas heredadas**: la pestaña DOCTRINA queda autorizada y la Oficina de Doctrina se
  constituye en el primer minuto. Además se conceden las autorizaciones de las normas y se entrega el acopio de todos
  sus rangos, una sola vez (la carga de partida no lo repite). Parte con lo que rige.
- **Sesión de la Junta**: un parte por campaña en cuanto admite órdenes, con los expedientes en el archivo y las normas
  al alcance.
- **Valoración**: CRITERIO DEL ALTO MANDO multiplica los méritos de la valoración de la campaña; los deméritos no se
  multiplican. La pestaña ARCHIVO lo indica junto a la valoración.
- **Legado del repliegue**: pasan los rangos con la campaña en que se adoptaron y el total invertido.
- **Pestaña DOCTRINA**:
  - En la columna izquierda, nuevo panel JUNTA DE DOCTRINA:
    - Archivo y rangos con barra.
    - Bonificación del archivo que se resiente al invertir.
    - Campaña con lo heredado y el acopio entregado.
    - Normas en vigor, diario y totales.
  - La columna derecha alterna entre EXPEDIENTES y ÁRBOL PERMANENTE. En el árbol, una ficha por rama con sus normas:
    - Rango con barra y situación coloreada.
    - Lo que rige y el siguiente rango con su coste.
    - Requisitos.
    - ADOPTAR, con el motivo si no se puede.
- **Arquitectura**:
  - Datos en `tree.json`, validados por `DoctrineTreeValidator`.
  - Simulación en `Progression/Doctrine`: `DoctrineTreeState`, `DoctrineTreeSystem` (Environment, orden 74) y
    `AdoptDoctrineNodeCommand`, sin MonoBehaviour.
  - Los efectos son fuentes `tre:<id>` escaladas al rango y se rehacen al cargar.
  - Clave de estadística nueva: `prestige.valuation`.
  - Guardado y legado bajo `prog.tree`. Una partida de la 0.0.61 carga sin normas permanentes.

**Escenario `DoctrineTree`** (12/12 conformes). Tres campañas encadenadas de 7 días con la conducción del escenario de
doctrina. El mando adopta los rangos de su plan en cuanto el archivo los cubre, siempre a la media hora. Una línea SIN
ÁRBOL con la misma semilla redacta igual pero no invierte. La campaña 2 tiene además una gemela archivada tras el
repliegue y guardada de nuevo el día 3.

| Campaña | Con árbol | Sin árbol |
|---|---|---|
| 1 | Junta en sesión D+2 00:01; adopta OFICIALES DE ESTADO MAYOR R1 (6), ACOPIO INICIAL R1 (3) y PRENSAS PREAUTORIZADAS (8): 17 EXD; quedan 0 en el archivo | 12 EXD en el archivo |
| 2, al abrir | 3 rangos en vigor antes del primer ciclo; 3 oficiales; 190 de chatarra en el minuto 1; prensa de fusil autorizada D+0 06:01 | 2 oficiales; 40 de chatarra; prensa sin autorizar en toda la campaña |
| 2, bonificación del archivo | cuentan 12 EXD | cuentan 24 EXD |
| 2, en la campaña | adopta OFICIALES DE ESTADO MAYOR R2 (12) | — |
| 3 | 4 de 34 rangos en 3 normas; 29 EXD invertidos en total; archivada y cargada conforme | — |

- Cada adopción sube un rango, descuenta exactamente su coste del archivo y suma al contador. Lo invertido deja de
  contar para la bonificación del archivo al minuto siguiente.
- Cada hora en punto, cada norma con efectos adoptada tiene una fuente escalada a su rango, y no hay ninguna fuente
  más.
- La Junta da un solo parte de sesión por campaña. El acopio se entrega una sola vez al abrir.
- La gemela es idéntica hasta el final y no repite el acopio.
- La pestaña solo lee.
- Coste: unos 4 µs y 0 B por ciclo; el árbol se refresca en 0,03 ms.

**Pruebas:** 824/824, de ellas 11 nuevas del árbol. Escenarios sin cabeza: 542/542.

## 0.0.61: Expedientes de Doctrina

- **Oficina de Doctrina** (`doctrine.json`): oficiales de Estado Mayor que redactan la experiencia de la campaña como
  doctrina escrita. Lo codificado no se pierde nunca: sus normas rigen en todas las campañas y su redacción ingresa
  EXPEDIENTES DE DOCTRINA en el archivo de Base Central, que el Alto Mando cuenta para la bonificación del archivo.
- **Constitución**:
  - La oficina abre con la autorización OFICINA DE DOCTRINA cuando la campaña cierra dos jornadas. Entonces da
    parte de sus oficiales, su ritmo y los expedientes que ya tienen pruebas.
  - Si hay doctrina heredada, abre desde el primer minuto de la campaña con parte de las normas en vigor.
- **Cuatro ramas y doce expedientes en tres escalones**: industrial, logística, de frente y de retaguardia. Cada
  rama tiene un expediente por escalón y cada expediente pide pruebas reunidas en la campaña en curso; desde el
  segundo escalón, además, el previo de su rama codificado.

  | Escalón | Redacción | Ingresa | Ejemplo |
  |---|---|---|---|
  | 1 | 24 h | 2 EXD | DOC-FRE-1 INSTRUCCIÓN DE DEFENSA NOCTURNA: 3 noches resistidas → vigilancia +4 % |
  | 2 | 48 h | 3 EXD | DOC-LOG-2 NORMA DE ESCOLTA Y RUTA: 15 convoyes completados → riesgo en ruta −6 % |
  | 3 | 96 h | 5 EXD | DOC-RET-3 MANUAL DE INVESTIGACIÓN APLICADA: 14 expedientes de investigación → estudio +8 %, cupo de raciones +1 |

- **Mesa de redacción**:
  - Dos oficiales a 1 h/h cada uno: 2 h de redacción por hora, con un expediente a la vez en la mesa.
  - REDACTAR exige los requisitos codificados y las pruebas de la campaña. Si ya había otro en la mesa, ese queda
    suspendido con su avance.
  - Un expediente suspendido se reanuda con su avance sin volver a pedir pruebas. SUSPENDER REDACCIÓN libera la mesa.
  - Con la mesa libre, las horas se pierden y quedan anotadas.
- **Codificación**: a la hora en punto en que se completa la redacción, con parte de prioridad que da la tesis, las
  normas en vigor y los expedientes ingresados.
- **Radio**:
  - Aviso único por campaña de cada expediente que reúne sus pruebas, con sus horas y sus normas.
  - Parte diario a las 0720, de prioridad si la mesa está libre habiendo expedientes con pruebas.
- **Legado del repliegue**:
  - Pasan a la campaña nueva lo codificado, con la campaña en que se codificó, y los totales de horas y de
    expedientes ingresados.
  - Se pierden con la campaña el avance de redacción, las pruebas y los avisos.
  - El contrato `ILegacyParticipant` (Núcleo) queda disponible para el árbol de doctrina y los veteranos de las
    versiones siguientes.
- **Pestaña DOCTRINA (F8)**:
  - A la izquierda:
    - La oficina, con su campaña y lo que pasa al repliegue.
    - La mesa de redacción con su barra, la codificación prevista y SUSPENDER REDACCIÓN.
    - La doctrina en vigor, con la campaña de cada expediente.
    - El parte, el diario y los totales de la campaña y de todas las campañas.
  - A la derecha, una ficha por rama con sus expedientes por escalón: situación, avance, pruebas con su barra, horas,
    expedientes que ingresa, normas, tesis y REDACTAR o REANUDAR.
- **Arquitectura**:
  - Datos en `doctrine.json`, validados por `DoctrineValidator`.
  - Simulación en `Progression/Doctrine` (`DoctrineState`, `DoctrineSystem` en Environment, orden 75), sin
    MonoBehaviour. Las normas son fuentes `doc:<id>` y se rehacen al cargar.
  - Órdenes nuevas: `DraftDoctrineCommand` y `SuspendDoctrineCommand`.
  - Claves de estadística nuevas `doctrine.officers` y `doctrine.speed` para el árbol de la 0.0.62.
  - `RegroupService` recoge y entrega el legado de cada participante.
  - Guardado y legado bajo `prog.doctrine`. Una partida de la 0.0.60 carga sin doctrina codificada y abre la oficina
    con su autorización.

**Escenario `Doctrine`** (12/12 conformes): tres campañas encadenadas de 7 días con la conducción del escenario de
investigación. El mando pone en la mesa el suspendido o el primer expediente con pruebas. Se compara con una campaña de
CONTROL que tiene la semilla de la segunda pero no su legado, y con una gemela de la primera que se guarda y se carga
el día 4.

| Campaña | Oficina | Codificados en la campaña | Redacción | Mesa libre | Ingresos |
|---|---|---|---|---|---|
| 1 | D+2 00:01 | DOC-LOG-1, DOC-IND-1, DOC-FRE-1, DOC-FRE-2, DOC-IND-2 | 194 h | 58 h | +12 EXD |
| 2 | D+0 06:01 (5 heredados) | DOC-RET-1, DOC-LOG-2, DOC-RET-2 | 120 h | 216 h | +8 EXD |
| CONTROL | D+2 00:01 | 5, el primero a D+3 17:00 | 194 h | — | — |
| 3 | 8 de 12 en vigor | — | 314 h en total | — | +20 EXD en total |

- En la campaña 1 se suspende DOC-IND-1 con 2 h para redactar DOC-LOG-1. Después se reanuda con su avance y se
  codifica.
- Cada hora en punto con la oficina constituida dedica exactamente 2 h a la mesa o las pierde. Las horas de cada
  campaña cuadran con su contador y con lo redactado.
- Cada expediente se anuncia una sola vez por campaña. Las normas rigen solo si el expediente está codificado.
- El archivo recibe exactamente lo que ingresa cada codificación.
- Hay un parte diario a las 0720 desde la constitución de la oficina.
- La campaña 2 abre con sus 5 expedientes heredados en vigor desde el primer minuto. CONTROL no tiene doctrina.
- Al cierre de la campaña 2, el tercer escalón queda pendiente de pruebas:

  | Expediente | Pruebas reunidas |
  |---|---|
  | DOC-IND-3 | 17 500 de 30 000 cartuchos |
  | DOC-LOG-3 | 28 de 40 convoyes despachados |
  | DOC-FRE-3 | 3 699 de 6 000 infectados |
  | DOC-RET-3 | 13 de 14 expedientes de investigación |

- La campaña 3 recibe los 8 codificados, cada uno con su campaña. Archivada tras el repliegue y cargada, conserva su
  huella.
- La gemela de la campaña 1, guardada y cargada a mitad de una redacción, es idéntica hasta el final y produce la misma
  campaña 2.
- La pestaña DOCTRINA solo lee.
- Coste: unos 4 µs y 0 B por ciclo; la pestaña se refresca en 0,02 ms.

**Pruebas:** 813/813, de ellas 12 nuevas de doctrina. Escenarios sin cabeza: 531/531.

## 0.0.60: Prestigio

- **Repliegue estratégico** (`prestige.json`): el mando cierra la campaña y la retaguardia se
  repliega a la línea de partida. El Alto Mando valora la campaña cerrada por sus méritos y archiva
  la experiencia como EXPEDIENTES DE DOCTRINA, que se conservan en cada repliegue. Todo lo demás se
  pierde: almacenes, líneas, red, sectores, personal e investigación.
- **Valoración del Alto Mando**: ocho méritos, cada uno sobre un contador de la campaña, con su
  curva, su peso y su tope. Los deméritos restan. La valoración se redondea a la baja y nunca es
  negativa.

  | Mérito | Contador | Curva | Aportación |
  |---|---|---|---|
  | JORNADAS DE CAMPAÑA | jornadas cerradas | lineal | 1 por cada 2, hasta 10 |
  | PRODUCCIÓN DE MUNICIÓN | cartuchos fabricados | raíz | √(cartuchos / 5 000), hasta 10 |
  | CONTENCIÓN DEL PERÍMETRO | infectados abatidos | raíz | √(abatidos / 1 000), hasta 10 |
  | SOSTENIMIENTO LOGÍSTICO | convoyes completados | raíz | √(convoyes / 10), hasta 6 |
  | INVESTIGACIÓN MILITAR | expedientes de investigación cerrados | lineal | 1 por cada 2, hasta 8 |
  | SECTORES RECUPERADOS | recapturas ganadas | lineal | 1 por sector, hasta 4 |
  | SECTORES PERDIDOS | sectores caídos | lineal | −2 por sector, hasta −8 |
  | BAJAS PROPIAS | muertos en combate | lineal | −1 por cada 10, hasta −6 |

- **Autorización**: el Alto Mando exige 5 jornadas cerradas y una valoración de al menos 1
  expediente. La primera vez que la campaña lo cumple, la radio lo comunica con prioridad a la hora en
  punto.
- **Orden en dos pasos**:
  - SOLICITAR REPLIEGUE cursa la solicitud y abre un plazo de 120 minutos de campaña. Si faltan
    jornadas o valoración, la radio dice qué falta.
  - CONFIRMAR REPLIEGUE, dentro del plazo, cierra la campaña con parte FLASH y abre la siguiente.
  - RETIRAR SOLICITUD la anula. Si el plazo vence sin confirmar, la solicitud caduca, se anota y la
    campaña sigue.
- **Campaña nueva**:
  - Se abre con una semilla derivada de la anterior y de su número de campaña.
  - Recibe la hoja de servicios y los expedientes: los que ya estaban archivados más los ganados.
  - Abre con un parte que da la hoja de servicios, los expedientes recibidos y la bonificación en
    vigor.
- **Archivo de doctrina**: cada expediente en archivo da +1 % a la cadencia de las líneas, +1 % al
  taller manual y +2 % al estudio de la Sección Técnica. Cuentan hasta 50 expedientes. La bonificación
  sigue al número de expedientes en archivo, así que en la 0.0.62 bajará al invertirlos en el árbol de
  doctrina.
- **Hoja de servicios**: guarda las últimas 12 campañas, de la más reciente a la más antigua, con sus
  jornadas, los expedientes ganados y la aportación de cada mérito. Lleva además los totales de
  repliegues, expedientes ganados, mejor campaña y jornadas.
- **Parte de valoración**: cada día a las 0710, con la valoración, la variación en 24 h, los méritos
  principales y si el repliegue está autorizado.
- **Pestaña ARCHIVO**:
  - A la izquierda, el repliegue estratégico: campaña, valoración con barra y condiciones, una línea
    por mérito con su aportación y su barra sobre el tope (roja en los deméritos), el archivo de
    doctrina con la bonificación en vigor y la que quedaría tras el repliegue, y la orden en dos
    pasos.
  - A la derecha: archivo de campaña con GUARDAR AHORA, hoja de servicios, diario del Alto Mando,
    último arranque y parte de ausencia.
  - Tras confirmar, la consola se rehace sobre la campaña nueva.
- **Arquitectura**:
  - Datos en `prestige.json`, validados por `PrestigeValidator`. El ítem que se archiva debe tener
    `persistsOnRegroup`.
  - Simulación en `Progression/Prestige` (`PrestigeState`, `PrestigeSystem` en Environment, orden
    70), sin MonoBehaviour. Los méritos se leen de los contadores de la campaña por su clave.
  - Órdenes nuevas: `RequestRegroupCommand` y `WithdrawRegroupCommand`.
  - `RegroupService` (Composición, C# puro) confirma la solicitud fuera del ciclo de simulación. Cierra
    la campaña (`PrestigeLegacy`), crea la siguiente con la fábrica del anfitrión, la arranca y le
    aplica el legado.
  - El anfitrión de Unity (`GameManagerHost.Regroup`) retira la campaña cerrada, pasa la
    transcripción de radio a la nueva y la archiva con `SaveReason.Regroup`.
  - La bonificación es la fuente `prs:archive` y se rehace al cargar.
  - Guardado `prog.prestige`. Una partida de la 0.0.59 carga como primera campaña con la hoja de
    servicios en blanco.

**Escenario `Prestige`** (12/12 conformes): tres campañas encadenadas de 7 días, conducidas como el
escenario de investigación (frente enlazado, puestos abastecidos, suministro y actividad diarios, la
Sección Técnica abriendo lo disponible). Se compara con una campaña de CONTROL que tiene la semilla de
la segunda pero no su legado, y con una gemela de la segunda que recibe el mismo legado.

| Campaña | Valoración | Expedientes | Principales méritos | En archivo al abrir |
|---|---|---|---|---|
| 1 | 12,4 | 12 | investigación 5,5 · jornadas 3,5 · munición 1,9 · perímetro 1,8 · bajas −1,7 | 0 |
| 2 | 13,7 | 13 | — | 12 |
| 3 | — | — | hoja de servicios: C2 13 EXD · C1 12 EXD | 25 |

- La solicitud del día 2 se deniega por jornadas insuficientes. El Alto Mando autoriza a D+5 00:00 en
  las dos campañas, una sola vez.
- La aportación de cada mérito, recalculada aparte sobre los contadores de la campaña cerrada,
  coincide con la hoja de servicios.
- Hay un parte de valoración cada día a las 0710.
- La campaña 2 abre con 12 expedientes en vigor: líneas y taller +12 %, estudio ×1,24 frente a
  CONTROL. Estudia 735 h frente a 600 y cierra 12 expedientes frente a 11.
- La solicitud del día 6 caduca a los 120 minutos y la campaña sigue.
- Semillas: 5245544147554152 → F956F87FA871631E → E4D481EB4F2D2901.
- La campaña 3, archivada tras el repliegue y cargada, conserva su semilla, su hoja de servicios y su
  huella.
- La pestaña ARCHIVO solo lee.
- La gemela de la campaña 2 tiene la misma huella al abrir. Guardada y cargada el día 3, es idéntica
  hasta su repliegue y produce la misma campaña 3.
- Coste: unos 5 µs y 0 B por ciclo; el panel se refresca en 0,01 ms y el repliegue completo tarda
  1 ms.

**Pruebas:** 801/801, de ellas 12 nuevas de prestigio. Escenarios sin cabeza: 519/519.

## 0.0.59: Investigación militar y expedientes

- **Sección Técnica de Investigación** (`research.json`): 2 analistas al empezar, hasta 8. Cada
  analista da 1 hora de estudio por hora. La cola admite 4 expedientes más el que está en estudio.
  El ritmo es analistas × velocidad de estudio × aprendizaje por la moral de la retaguardia, así que
  una base en BAJA estudia al 90 % y una en ALTA al 110 %.
- **16 expedientes en cuatro ramas**, por escalones. El primero no tiene requisitos; los demás piden
  cerrados los anteriores de su rama. Cada expediente pide pruebas reunidas en la campaña, que salen
  de un contador.

  | Rama | Expedientes | Pruebas (ejemplos) | Medidas (ejemplos) |
  |---|---|---|---|
  | INF · ESTUDIO DEL INFECTADO | INF-01 a INF-04 | 60 contactos, 250 y 900 infectados abatidos, 2 picos | vigilancia +6 %, letalidad +5 %, anuncio de picos +1 h, bajas −8 % y moral +3 |
  | BAL · BALÍSTICA Y PROCESOS | BAL-01 a BAL-04 | ciclos de prensa manual y de línea, combustible de generador, 20 000 cartuchos | prensa manual +4 %, desgaste −10 %, combustible eléctrico −6 %, rechazo de pesada −15 % |
  | TRA · TRANSPORTE Y ENLACES | TRA-01 a TRA-04 | km de convoy, avistamientos, convoyes completados y despachados | combustible −5 %, riesgo en ruta −8 %, desgaste y averías −10 %, alcance de radio +10 % |
  | SAN · SANIDAD E INTENDENCIA | SAN-01 a SAN-04 | heridos, reemplazos, relevos por fatiga, evacuados | recuperación +15 %, cupo de raciones +3, moral +4, bajas −5 % |

  Los expedientes cuestan de 24 a 144 horas de estudio y algo de material de Base Central:
  repuestos, químicos o chatarra.
- **Órdenes**:
  - ABRIR retira el material y pone el expediente al final de la cola. Exige requisitos, pruebas,
    sitio en la cola y material; si falta algo, la radio dice qué.
  - PRIORIZAR pasa a estudio un expediente en cola. El que estaba en estudio queda el siguiente y
    conserva sus horas.
  - ANULAR saca el expediente de la cola y pierde sus horas. Devuelve todo el material si no se había
    empezado y la mitad si ya tenía horas. Lo que no cabe en Base Central se pierde y la radio lo
    dice.
- **Cierre**: cada hora la sección dedica su ritmo al expediente en estudio. Al completarlo, la radio
  da sus conclusiones y medidas, que quedan en vigor el resto de la campaña. Las horas sobrantes pasan
  al siguiente de la cola.
- **Avisos y parte**: un aviso por expediente cuando reúne pruebas y requisitos. Parte diario a las
  0700 con analistas, ritmo, horas de las últimas 24 h, cierres, expediente en estudio, cola y
  cuentas. El parte va con prioridad si la sección está parada con expedientes disponibles.
- **SALA DE ANÁLISIS** (mejora de MANDO, con la Dirección de Producción): un analista más por nivel,
  hasta 4 niveles.
- **Pestaña INVESTIGACIÓN** (F7). DOCTRINA pasa a F8 y ARCHIVO a F9.
  - A la izquierda: la sección con su ritmo y sus factores, el expediente en estudio con barra y
    cierre previsto, la cola con PRIORIZAR y ANULAR, las medidas en vigor, el parte y el diario.
  - A la derecha: una ficha por rama con sus expedientes por escalón. Cada uno muestra situación,
    barra de avance, pruebas con su barra, horas, material, medidas, conclusiones al cerrar y ABRIR,
    con el motivo si no se puede.
- **Arquitectura**:
  - Datos en `research.json`, validados por `ResearchValidator`, y la mejora en `upgrades.json`.
  - Simulación en `Progression/Research` (`ResearchState`, `ResearchSystem` en Environment, orden
    60), sin MonoBehaviour. Las pruebas se leen de los contadores de la campaña por su clave, así que
    Progresión no depende de Combate, Industria ni Logística.
  - Órdenes nuevas: `OpenResearchCommand`, `CancelResearchCommand` y `PrioritizeResearchCommand`.
  - Las medidas son fuentes `rsc:<id>` del registro de modificadores y se rehacen al cargar.
  - Guardado `prog.research`. Una partida de la 0.0.58 carga con la sección sin constituir y sin
    expedientes abiertos.

**Escenario `Research`** (13/13 conformes): dos campañas de 14 días con la misma semilla, el frente
enlazado, rotación automática, puestos abastecidos cada 6 h, el mismo suministro diario de material
y la misma actividad simulada de industria y convoyes.

| Campaña | Abiertos | Cerrados | Horas de estudio | Horas sin expediente | Analistas |
|---|---|---|---|---|---|
| CONTROL (sin órdenes) | 0 | 0 | 0 | 655 | 2 |
| ESTUDIO (abre lo disponible) | 17 | 16 | 1122 | 467 | 5 |

- Sin órdenes, el primer escalón de las cuatro ramas queda disponible y el resto bloqueado.
- En ESTUDIO se compran tres salas de análisis y los 16 expedientes se cierran entre D+3 (INF-01) y
  D+12 (TRA-04).
- Cada hora de las dos campañas, la sección dedica a la cola su ritmo exacto, y solo los
  expedientes cerrados tienen medidas en vigor.
- Frente a CONTROL, ESTUDIO tiene 7 puntos más de moral (INF-04 y SAN-03), 3 raciones más de cupo
  (SAN-02) y vigilancia ×1,06.
- La prioridad conserva las horas del expediente que espera. La anulación sin empezar devolvió el
  material hasta la capacidad de Base Central: 24 de chatarra no cabían y se informó.
- La cola nunca pasa de 5. Hay un parte al día. La pestaña solo lee.
- La gemela de ESTUDIO, guardada el día 5, es idéntica hasta el final.
- Coste: unos 7 µs y 22 B por ciclo; la pestaña se refresca en 0,07 ms.

**Pruebas:** 789/789, de ellas 13 nuevas de investigación. La de pestañas cuenta ahora F1 a F9 y
comprueba que la lista sigue el orden del enumerado. Escenarios sin cabeza: 507/507.

## 0.0.58: Raciones y moral operativa

- **Moral operativa por escuadra y de la retaguardia** (`morale.json`): cinco niveles con histéresis
  de 3 puntos. FIRME es neutro, así que los efectos solo aparecen al cambiar de nivel.

  | Nivel | Desde | Fuego de la escuadra | Riesgo de bajas | Rendimiento de los oficios | Accidentes | Aprendizaje |
  |---|---|---|---|---|---|---|
  | QUEBRANTADA | 0 | ×0,85 | ×1,15 | 85 % | ×1,5 | ×0,8 |
  | BAJA | 25 | ×0,94 | ×1,06 | 93 % | ×1,2 | ×0,9 |
  | FIRME | 45 | — | — | — | — | — |
  | ALTA | 70 | ×1,04 | ×0,96 | 104 % | ×0,85 | ×1,1 |
  | EXCELENTE | 85 | ×1,08 | ×0,92 | 108 % | ×0,7 | ×1,2 |

- **Moral de las escuadras**: cada hora se acerca a un objetivo. Sube 1,5 puntos por hora y baja 3.
  El objetivo parte de 60 y suma estos factores:
  - fatiga, de DESCANSADA +5 a EXTENUADA −28;
  - munición: ESCASA −8, SIN MUNICIÓN −20;
  - mando: accidental −4, sin mando −10;
  - puesto del sector con menos de 1,5 días de abastecimiento −8, con menos de 0,5 días −16;
  - rancho caliente +12;
  - golpes por bajas: un muerto quita 12 a su escuadra y 3 a cada escuadra de la sección, un herido
    quita 4;
  - alivio de 6 por cada horda rechazada en el sector.

  Golpes y alivios pierden la mitad en 36 h. El nivel multiplica el fuego de la escuadra (también el
  de las secciones de morteros) y el riesgo de bajas en cada contacto, junto con la fatiga.
- **Moral de la retaguardia**: sube 1 punto por hora y baja 2; golpes y alivios pierden la mitad en
  48 h. El objetivo parte de 60 y suma:
  - estado de ración de los oficios: REDUCIDA −8, MEDIA −20, SIN RACIÓN −40;
  - orden de racionamiento: RACIONADA −4, ESTRICTA −10, RACIÓN EXTRAORDINARIA +12;
  - plantillas incompletas, −1,5 por efectivo, hasta −12;
  - golpes: accidente de servicio 5, evacuado 12, muerto del frente 1, sector caído 20;
  - alivio: sector recapturado 12.

  El nivel multiplica la fuerza efectiva de los oficios, sus accidentes de servicio y su
  aprendizaje.
- **RACIÓN EXTRAORDINARIA**: cuarta orden de racionamiento, con el 125 % de la ración y +12 de moral
  en la retaguardia. Cuesta un cuarto más de víveres.
- **Rancho caliente al frente**, por sector o en todos: a las 1300 se sirve un cuarto de ración por
  hombre en posición, sacado de la CÁMARA DE VÍVERES. Da +12 de moral a sus escuadras durante 24 h.
  Si las existencias no alcanzan, se sirve a prorrata y el efecto es proporcional; con la cámara
  vacía no se sirve y se da parte prioritario. Lo servido cuenta en el consumo diario de la base.
- **Parte de moral** a las 0600, con la retaguardia y su objetivo, las escuadras por nivel, la más
  baja, cada sector y las raciones del rancho. Cada cambio de nivel va a la radio, con prioridad al
  caer a BAJA o peor.
- **Pestaña PERSONAL**: panel nuevo MORAL OPERATIVA, con:
  - la moral de la retaguardia: barra, objetivo, factores y efectos en los oficios;
  - las escuadras por nivel;
  - el rancho caliente por sector, con ORDENAR EN TODOS y SUSPENDER EN TODOS;
  - las doce escuadras más bajas con sus factores;
  - el último parte, los cambios de nivel y los totales.

  La orden de racionamiento tiene un cuarto botón, RACIÓN EXTRAORDINARIA.
- **Monitor del frente**: cada tarjeta muestra la moral media del sector, la escuadra más baja y si
  tiene rancho. Cada escuadra que no está FIRME lleva su nivel en el detalle.
- **Arquitectura**:
  - Datos en `morale.json` y en la cuarta orden de `rationing.json`, validados por
    `MoraleValidator`.
  - Simulación en `Combat/Morale` (`MoraleState`, `MoraleSystem` en el orden 23, tras la fatiga),
    sin MonoBehaviour. La retaguardia recibe su nivel por `IRearMorale`, de modo que Combate depende
    de Economía y no al revés.
  - Orden nueva: `SetHotMealCommand`.
  - Guardado `cmb.morale`. La moral de cada escuadra se guarda con la guarnición. Una partida de la
    0.0.57 carga con todo en FIRME (60) y sin rancho ordenado.

**Escenario `Morale`** (24/24 conformes): cuatro campañas de 12 días con la misma
semilla, amenaza natural y puestos abastecidos cada 6 h.

| Columna | Escuadras (media) | HC y CE (media) | Retaguardia (media) | Horas-escuadra en BAJA | Muertos |
|---|---|---|---|---|---|
| BASE | 54,0 | 52,9 | 55,4 (FIRME) | 415 | 26 |
| RANCHO EN HC Y CE | 57,7 | 64,6 | 55,6 | 267 | 24 |
| RACIÓN EXTRAORDINARIA | 54,0 | 52,9 | 67,2 (83 h en ALTA) | 415 | 26 |
| RACIONAMIENTO ESTRICTO | 53,9 | 52,4 | 26,0 (279 h en BAJA) | 460 | 28 |

- El rancho se sirvió los 12 días, completo, con 144,5 raciones sacadas de la cámara. Esa cantidad
  coincide con el consumo del frente que registra la retaguardia.
- El rancho sube 11,7 puntos la moral de HC y CE y reduce a la mitad las caídas de nivel (19 frente
  a 32).
- Las bajas golpean la moral de su escuadra y de la sección, y la retaguardia cuenta cada muerto del
  frente.
- En cada hora de las cuatro campañas, fuego, riesgo de bajas, rendimiento, accidentes y aprendizaje
  coinciden con el nivel.
- Hay un parte de moral al día.
- Las pestañas PERSONAL y FRENTE solo leen.
- La gemela de RANCHO, guardada el día 4, es idéntica hasta el final.
- Coste: unos 6 µs y 16 B por ciclo.

**Ajustes de otros escenarios**, por los efectos de la moral:
- `TransitRadio` agrupa los avisos de emboscada por red. La comprobación anterior mezclaba las dos
  partidas y el mismo convoy daba el mismo aviso a la misma hora en ambas.
- `Phase3Campaign`: el margen de la Jefatura pasa a 6 puntos, porque la moral baja en los puestos
  sin abastecimiento (93,4 frente a 98,4).
- `Threat`: la saturación se suma entre la campaña abierta y la de alerta.
- `Ammunition` toma los partes de munición agotada en su ventana, antes de que rote el diario.
- `Garrison` y `Personnel` incluyen el fuego por moral en la fórmula de la fuerza efectiva.

**Pruebas:** 776/776, de ellas 9 nuevas de moral. Tres de personal de retaguardia se ajustan:
- la de raciones multiplica por el rendimiento por moral;
- la de accidentes espera 9 días en vez de 7;
- la de la pestaña cuenta cuatro órdenes de racionamiento.

Suite sin cabeza: 494/494 conformes.

## 0.0.57: Especialización y experiencia del personal de retaguardia

- **Veteranía por efectivo** (`experience.json`): cada efectivo de retaguardia gana experiencia en su
  oficio con cada hora en su puesto. La ración también cuenta: quien come poco aprende más despacio.

  | Grado | Desde | Rendimiento por cabeza | Riesgo de accidente |
  |---|---|---|---|
  | BISOÑO | 0 días | 75 % | 6 % al día, que baja hasta 0 a los 7 días |
  | TITULAR | 7 días | 100 % | — |
  | VETERANO | 45 días | 110 % | — |
  | DECANO | 120 días | 120 % | — |

  La base abre con su dotación entre 10 y 30 días de oficio, toda titular. Los efectos de arranque
  siguen neutros y la partida existente queda igual hasta que aparecen los primeros veteranos, a
  partir del día 15.
- **Fuerza efectiva por grado**: cada efectivo en su puesto suma a los efectos del oficio su
  rendimiento por grado. Dos bisoños valen 1,5 titulares, y seis veteranos, 6,6.
- **Pericia del oficio** (rendimiento medio por grado). Añade factores de desperdicio, consumo y
  desgaste. Los valores van de todos bisoños a todos decanos y son neutros con todos titulares:

  | Oficio | Efectos de la pericia |
  |---|---|
  | ARMEROS | rendimiento de prensa manual ×0,9 → ×1,05; recuperación ×0,92 → ×1,04; desgaste de maquinaria ×1,25 → ×0,85 |
  | INGENIEROS | gasóleo de los grupos electrógenos ×1,12 → ×0,92 |
  | CONDUCTORES | consumo de la flota ×1,12 → ×0,92; desgaste de la flota ×1,2 → ×0,88 |
  | OPERADORES DE RADIO | avisos de emboscada de la red de tránsito ×0,8 → ×1,15 |
  | EQUIPOS DE SALVAMENTO | rendimiento de salvamento ×0,85 → ×1,1; detección de artefactos ×0,8 → ×1,15 |

- **Accidentes de servicio**: solo los sufren los bisoños en su puesto. El hambre multiplica el
  riesgo, hasta casi el doble sin ración.
  - El herido pasa de 24 a 72 h en ENFERMERÍA y no rinde mientras tanto.
  - Uno de cada diez queda herido de gravedad, se evacúa fuera de la base y causa baja.
  - Al cumplir el plazo recibe el ALTA DE ENFERMERÍA y vuelve a su puesto.
- **INSTRUCCIÓN INTENSIVA** por oficio: los titulares instruyen a los bisoños, a razón de un
  instructor por cada tres.
  - Los bisoños aprenden al doble de ritmo y tienen la mitad de accidentes.
  - Cada instructor rinde un 20 % menos mientras quedan bisoños en su puesto.
  - Cuando ya no hay bisoños, los instructores vuelven solos a jornada completa.
- **Altas y bajas de personal**:
  - Las peticiones al Alto Mando llegan ahora como reemplazos SIN EXPERIENCIA, es decir, bisoños.
  - PEDIR TITULAR solicita el traslado de un titular de otra unidad, con 10 días de oficio. Tarda el
    doble y cuenta doble en el cupo diario de incorporaciones.
  - BAJA, la retirada por hambre y la reconversión toman al efectivo con menos experiencia.
  - El reconvertido conserva la cuarta parte de su experiencia en el nuevo oficio.
- **Parte de personal**: se añade la línea VETERANÍA, con efectivos por grado, pericia media,
  accidentes del día, efectivos en enfermería y ascensos. Los ascensos (PASA A VETERANO, PASA A
  DECANO) y los accidentes van a la radio y al diario.
- **Pestaña PERSONAL**:
  - Panel nuevo VETERANÍA Y PERICIA: resumen por grado, banda de grados, accidentes, enfermería y
    ascensos.
  - Por oficio: grados y pericia, efectos de pericia y su horquilla, próximo ascenso, INSTRUCCIÓN
    INTENSIVA con su cobertura y PEDIR TITULAR con plazo y cupo.
  - La filiación se ordena de más a menos experiencia y muestra grado, días de oficio, días que
    faltan para el grado siguiente y enfermería.
- **Arquitectura**:
  - Datos en `experience.json` y en la pericia (`proficiency`) de `trades.json`, validados por
    `RearPersonnelValidator`.
  - Simulación en Economía, sin MonoBehaviour: paso horario de experiencia, ascensos, accidentes y
    altas.
  - Órdenes nuevas: `SetTradeInstructionCommand` y la petición de traslado.
  - Guardado `eco.rear` y huella ampliados. Las partidas de la 0.0.56 derivan la experiencia del
    tiempo en el oficio.

**Escenario `RearVeterancy`** (10/10 conformes):

- **Planteamiento**: en cada oficio la mitad de la plantilla se releva por bisoños, lo que da 15
  bisoños y 15 titulares. Con eso la pericia baja al 87,5 %, la prensa manual a ×0,95 y el desgaste
  de maquinaria sube a ×1,125.
- **Comparación**: cuatro semillas, con y sin instrucción, durante 12 días:

  | Columna | Sin bisoños a las (media) | Accidentes (4 semillas) | Evacuados | Pericia media 12 días | Fuerza de armeros el día 1 |
  |---|---|---|---|---|---|
  | INSTRUIDA | 106 h (84 h sin heridos) | 2 | 0 | 96,4 % | 5,05 |
  | SIN INSTRUIR | 212 h | 9 | 2 | 92,7 % | 5,25 |

- **Enfermería**: nadie pasa en ella más de 72 h; la estancia más larga fue de 56 h. Solo los
  evacuados causan baja.
- **Dotación estable** (50 días): el primer ascenso llega el día 15 y el día 35 los 30 efectivos son
  ya veteranos. La pericia sube al 110 % y los factores quedan así:
  - desgaste de maquinaria ×0,925;
  - consumo de la flota ×0,96;
  - desgaste de la flota ×0,94;
  - avisos de emboscada ×1,075;
  - prensa manual ×1,025;
  - cadencia manual ×1,015.
- La gemela de la columna instruida, guardada con 15 bisoños, es idéntica hasta el final.
- La pestaña solo lee.
- Coste: unos 4,4 µs y 1,1 B por ciclo.

**Escenario `RearStaff`**: tras el corte, la columna gestionada pide dos operadores de radio
titulares por traslado, que ocupan todo el cupo del día. Llegan a las 48 h y abren el segundo puesto
de radio sin riesgo de accidentes. 22/22 conformes.

**Pruebas:** 767/767, de ellas 11 nuevas de veteranía. Las de personal de retaguardia se ajustan a
los reemplazos bisoños.

## 0.0.56: Personal de retaguardia y raciones (apertura de la fase 5)

- **Cinco oficios de retaguardia** (`trades.json`), cada uno con su filiación nominal (número, nombre,
  origen, incorporación, días en el oficio):

  | Oficio | Plantilla / tope | Raciones por cabeza | Llegada / reconversión | Efectos (sin nadie → tope) |
  |---|---|---|---|---|
  | ARMEROS | 6 / 12 | 1 | 24 h / 36 h | cadencia manual ×0,6 → ×1,15; prensas y línea pesada ×0,7 → ×1,1 |
  | INGENIEROS | 6 / 12 | 1,25 | 36 h / 48 h | obras de vías ×0,5 → ×1,2; reparación de posiciones ×0,5 → ×1,25; +1 zapador de obra por cada 3 sobre la plantilla |
  | CONDUCTORES | 8 / 16 | 1 | 12 h / 24 h | velocidad de convoyes ×0,75 → ×1,06; averías ×1,6 → ×0,85; taller ×0,8 → ×1,1 |
  | OPERADORES DE RADIO | 4 / 8 | 1 | 24 h / 72 h | alcance de radio ×0,7 → ×1,1; +1 puesto de radio por cada 2 sobre la plantilla |
  | EQUIPOS DE SALVAMENTO | 6 / 12 | 1,5 | 24 h / 36 h | capacidad de salvamento ×0,5 → ×1,2; +1 equipo por cada 3 sobre la plantilla |

  Cada efecto pasa por 1 con la plantilla justa. La base abre con 30 efectivos en plantilla y ración
  completa: no hay ningún modificador y la partida existente queda igual.
- **Raciones y CÁMARA DE VÍVERES**: ítem nuevo RACIONES con su propio almacén (1200 de capacidad,
  120 al empezar), para que no compita con las cajas.
  - Cupo del Alto Mando: 40 raciones a las 0600. El consumo inicial es de 34,5 al día.
  - Tres comidas (0700, 1300, 2000). Cada una sirve primero a los oficios con PRIORIDAD y después
    reparte el resto a prorrata.
  - El estado de ración de un oficio se calcula con la media de sus tres últimas comidas:

    | Estado | Desde | Rendimiento |
    |---|---|---|
    | RACIÓN COMPLETA | 95 % | 100 % |
    | RACIÓN REDUCIDA | 70 % | 92 % |
    | MEDIA RACIÓN | 45 % | 80 % (parte PRIORITARIO) |
    | SIN RACIÓN | 0 | 55 % (parte PRIORITARIO) |

    El rendimiento multiplica los efectivos en servicio de cada efecto.
  - Tras 48 h SIN RACIÓN, el Alto Mando retira cada mañana a un efectivo de cada oficio afectado.
  - Aviso PRIORITARIO cuando quedan raciones para menos de 24 h.
- **Órdenes del mando**:
  - Racionamiento: NORMAL, REDUCIDA (75 %) o MÍNIMA (50 %).
  - PEDIR efectivos al Alto Mando: 4 cabezas al día como máximo, llegan con el plazo de su oficio y
    se pueden ANULAR mientras están en camino.
  - BAJA del efectivo más moderno del oficio.
  - Reconversión de un efectivo a otro oficio: no rinde mientras dura la instrucción.
  - PRIORIDAD de ración por oficio.
- **Parte de personal de retaguardia** a las 0600: efectivos, en instrucción y en camino; raciones
  consumidas y las que faltaron; cupo; existencias y días de reserva; estado de ración y plantillas.
  Se guardan los 7 últimos.
- **Obra COCINA CENTRAL Y HUERTO DE LA BASE** (5 niveles, tras la prensa): +8 raciones al cupo diario
  y +20 % de cámara por nivel.
- **Pestaña PERSONAL** (F6; DOCTRINA pasa a F7 y ARCHIVO a F8):
  - Cámara de víveres con barra, balance diario, estado y próxima comida, y los tres botones de
    racionamiento.
  - Una fila por oficio con plantilla y tope, barra con la marca de la plantilla, rendimiento, efectos
    vigentes y su horquilla, y PEDIR 1, BAJA, CEDER UNO o RECIBIR y PRIORIDAD.
  - Peticiones con ANULAR.
  - Último parte y partes anteriores.
  - Filiación de retaguardia y diario de personal con los totales.
- **Arquitectura**: datos en `trades.json` y `rationing.json` con `RearPersonnelValidator`; simulación
  en Economía (`RearPersonnelState` y `RearPersonnelSystem`, sin MonoBehaviour); seis órdenes nuevas
  por la cola de la partida. Los efectos llegan al resto de módulos solo como modificadores, por
  fuente y oficio, y se recalculan al cargar. Guardado `eco.rear` y huella completos.
- **Archivo de campaña en JSON compacto**: el guardado se escribe sin sangría. Tras 72 h de la campaña de
  la fase 1 ocupa 104,8 KB, frente a 266,8 KB con sangría, y cada autoguardado escribe menos. Las
  partidas con sangría de versiones anteriores se leen igual. Los topes de tamaño de las campañas
  bajan en consecuencia: fase 1 de 256 a 160 KB, fase 2 de 512 a 256 KB.
- El balance exacto de la cadena de recetas cuenta ahora las raciones que entran por el cupo y salen
  por las comidas. El puesto de mando muestra 8 indicadores (raciones) y la vista LOGÍSTICA 8
  depósitos (cámara de víveres).

**Escenario `RearStaff`** (nueve días; el Alto Mando suspende el cupo hasta la mañana del día 7;
22/22 conformes):

| Columna | Comidas cortas | Peor estado | Cadencia manual mínima | Retirados | Efectivos al final |
|---|---|---|---|---|---|
| PASIVA (no toca nada) | 11 de 27 | SIN RACIÓN | ×0,78 | 5, uno por oficio | 25 |
| GESTIONADA (racionamiento ajustado cada mañana, una baja en salvamento, peticiones tras el corte) | 0 | MEDIA RACIÓN | ×0,92 | 0 | 32 |

- La cámara de la columna pasiva se vacía a las 79 h del corte. La gestionada no llega a vaciarla.
- Cada parte diario cuadra con las existencias: anteriores − consumidas + cupo.
- Levantado el corte, las dos columnas vuelven a la ración completa a las 26 h, tras las tres comidas
  del primer cupo.
- Los dos operadores de radio pedidos llegan a las 24 h y, con ración completa, abren un segundo
  puesto en la red de tránsito.
- La pestaña solo lee.
- La gemela, guardada a mitad del corte, es idéntica hasta el final.
- Coste: unos 8–11 µs y 5 B por ciclo.

**Pruebas:** 756/756, de ellas 13 nuevas de personal de retaguardia.

## 0.0.55: Jefatura de Operaciones del Frente (cierre de la fase 4)

- **Tensión por sector** (0–100), medida cada minuto con los pesos de `tension.json`:

  | Magnitud | Pasos | Pesos |
  |---|---|---|
  | ESTADO | VERDE, ÁMBAR, ROJO | 0, 25, 50 |
  | TIEMPO DE COMBATE | SOSTENIDO … AGOTÁNDOSE | 0, 4, 10, 16, 22 |
  | AMENAZA | BAJA … HORDA | 0, 2, 6, 10, 14 |
  | PLANTILLAS | ≥ 90 %, ≥ 75 %, ≥ 50 %, menos | 0, 3, 6, 8 |
  | FATIGA | escuadras agotadas en la línea (0–3) | 0, 2, 4, 6 |

  Un sector caído vale 100. El validador exige un peso por paso, sin negativos, sin bajar, el primero
  en 0 y la suma de los peores sin pasar de 100.
- **Valoración del frente** (`assessment.json`): índice = 60 % del sector más tenso + 40 % de la media.
  ESTABLE desde 0, TENSO desde 25, CRÍTICO desde 45 (parte PRIORITARIO), DESBORDADO desde 65 (parte
  INMEDIATO). Cambia cuando el nuevo escalón se mantiene 30 minutos; al mejorar, parte de rutina.
- **Competencias delegables**, cada una con DELEGAR o RETIRAR:
  - DISPOSITIVO: postura de los sectores.
  - FUERZAS: rotación automática, reposición de bajas y escuadra de refuerzo.
  - OBRAS: posiciones sin construir, solo autorizadas y con el material en Base Central.
  - REPLIEGUE: saca del depósito en ROJO con riesgo de caída y al menos 150 kg que sacar.

  Cada 30 minutos la Jefatura repasa las siete medidas de cada sector. Lo delegado lo cursa ella con
  las mismas órdenes del mando y da el parte "MEDIDA DE LA JEFATURA". Lo demás lo propone (hasta 12
  propuestas pendientes):
  - APROBAR cursa la orden en el acto.
  - DESESTIMAR la aparta 12 h en ese sector.
  - La propuesta que deja de proceder queda SIN OBJETO.

  La evacuación total no es delegable: la Jefatura solo la propone.
- **Doctrina de la postura**: sube con la tensión, la amenaza o el estado y baja un grado tras 12 h de
  calma, sin pasar del techo del tiempo restante de combate:
  - SOSTENIDO admite MÁXIMA.
  - AJUSTADO admite REFORZADA.
  - BAJO o peor, NORMAL: la alerta multiplica el consumo del puesto (×1,25 y ×1,6) y un sector sin
    munición cae antes por mucha alerta que tenga. La Jefatura rebaja la alerta para ahorrar
    munición.

  Con el TRC BAJO tampoco forma refuerzos para el sector. Si el mando cambia una postura que decidió
  la Jefatura, cuenta como veto y no la toca en 24 h.
- **Parte diario de operaciones** a las 0600, o PARTE INMEDIATO a petición sin cerrar el libro:
  - Valoración e índice, con su tendencia de 24 h.
  - Consumo: disparos y cajas de los depósitos.
  - Contactos, infectados abatidos y bajas de la relación.
  - Alertas y sectores perdidos.
  - Tiempo de cada sector en ÁMBAR, ROJO y CAÍDO.
  - El sector más comprometido y la actividad de la Jefatura.

  Guarda el balance de 24 h de cada sector. El parte de situación lleva "JEFATURA DE OPERACIONES:
  FRENTE TENSO (ÍNDICE 35), CE EL MÁS COMPROMETIDO (49), 4 PROPUESTAS PENDIENTES".
- **Modo JEFATURA DE OPERACIONES** de la pestaña FRENTE (junto a MONITOR DEL FRENTE y DETALLE DEL
  SECTOR); el botón se marca en ámbar con una propuesta de saca o de evacuación pendiente o con el
  frente CRÍTICO o peor:
  - Valoración con la barra del índice y el tiempo en cada escalón.
  - Tensión de cada sector, del más al menos comprometido, con su desglose y su postura.
  - Las cuatro competencias.
  - Propuestas con su motivo, APROBAR y DESESTIMAR.
  - Último parte con el balance por sector y PARTE INMEDIATO.
  - Partes anteriores, diario de la Jefatura y totales.
- **Arquitectura**: sin servicios nuevos entre módulos; la Jefatura lee los estados de Combate y
  ordena con los comandos que ya existen. Guardado `cmb.operations` y huella completos. El repaso de
  cada 30 minutos no asigna memoria: los textos solo se componen al cursar o proponer una medida.

**Campaña integral de la fase 4 `Phase4Campaign`** (nueve días, puestos repuestos cada 6 h salvo ZI y
CE, 23/23 conformes):

| Columna | Sectores perdidos | Bajas (muertos, heridos, agotamiento) | Jefatura |
|---|---|---|---|
| MANDO PASIVO (sin delegar ni atender propuestas) | CE, ZI, HC | 132 (46 por agotamiento) | 43 propuestas, 37 sin objeto |
| JEFATURA (las cuatro competencias delegadas) | CE, ZI, HC | 54 (1 por agotamiento) | 36 medidas, ninguna evacuación total |

- Sin abastecimiento, ZI y CE caen con cualquier mando: es un problema logístico que ninguna doctrina
  sostiene.
- Cada uno de los 9 partes diarios de cada columna cuadra con la relación de bajas, el reloj de
  estados y las caídas de sus 24 h.
- Ninguna incoherencia entre el estado de los sectores y sus alertas en 12 960 comprobaciones.
- La gemela, guardada el día 5, es idéntica hasta el final.
- Coste: unos 25 µs y 34 B por ciclo con todo el frente en marcha.

**Pruebas:** 743/743, de ellas 11 nuevas de la Jefatura de Operaciones.

## 0.0.54: Operación de Evacuación Parcial

- **Planes de evacuación** (`evacuation.json`, tres planes), que se ordenan en un sector en pie desde
  el panel EVACUACIÓN DEL SECTOR de la pestaña FRENTE:

  | Plan | Desde | Depósito | Guarnición | Sector | Coste |
  |---|---|---|---|---|---|
  | REPLIEGUE DEL DEPÓSITO | ÁMBAR | 1,5 T/h, deja el 35 % de la munición | sigue en posición | sigue en manos propias | 60 L de gasóleo |
  | REPLIEGUE DE ARMAS PESADAS | ÁMBAR | 1,5 T/h, deja el 35 % de la munición | armas pesadas por escalones cada 20 min | sigue con los fusileros | 90 L |
  | EVACUACIÓN TOTAL | ROJO | 2 T/h, entero | toda, cada 15 min, retaguardia de fusileros al final | se cede | 150 L |

  El validador exige que el plan saque algo, escalones de al menos 5 minutos, retaguardia y cesión
  solo con toda la guarnición, cesión sin reserva de munición, bajas entre 0 y 1 por hombre y un
  estado mínimo que no sea CAÍDO.
- **Orden**: exige el enlace, el estado mínimo del plan, ninguna otra evacuación ni fuerza de
  recaptura en el sector, algo que evacuar y el combustible en Base Central. Fija la reserva de
  combate del depósito y, con toda la guarnición en el alcance, disuelve las escuadras que se
  formaban para el sector y devuelve su material al parque. Parte con la previsión completa.
- **Saca del depósito**: cada minuto, al ritmo del plan, la munición primero y por cajas enteras, sin
  pasar de la reserva ni del sitio de Base Central. Lo que no cabe se queda en el puesto y el parte lo
  dice. Mientras sale, las órdenes permanentes al puesto esperan ("SECTOR ZI EN EVACUACIÓN: EL
  DEPÓSITO DEL PUESTO SE SACA A BASE CENTRAL") y el oficial de guardia no da alertas de TRC del
  sector.
- **Repliegue por escalones**: una escuadra por escalón, cumplido el intervalo: morteros, contracarro,
  ametralladora pesada, ametralladora y fusileros. La que venía de camino da la vuelta. En ÁMBAR cada
  hombre que sale corre la mitad de las bajas del plan; en ROJO, todas. Las bajas van a la relación
  con el lugar REPLIEGUE ESCALONADO.
- **Cesión**: en la evacuación total la retaguardia cubre la saca del depósito y sale la última. Con
  ella fuera, el sector cae como CEDIDO:
  - sin repliegue bajo presión ni armas abandonadas;
  - posiciones intactas para la recaptura;
  - parte INMEDIATO "SECTOR CEDIDO TRAS SU EVACUACIÓN";
  - alerta de sector perdido acusada de oficio por el puesto de mando, sin contar en la estadística
    de acuses.
- **Caída a mitad y suspensión**: si el sector cae antes de terminar, la operación queda
  INTERRUMPIDA y se conserva lo que ya había salido. SUSPENDER detiene escalones y saca (lo que va en
  marcha llega a Base Central), salvo con la cesión ya ordenada.
- **Parte de situación**: cláusula "EVACUACIONES EN CURSO: ZI (TOTAL) DEPÓSITO 100 % 2 ESCALONES".
- **Panel EVACUACIÓN DEL SECTOR**:
  - Estado e índice del sector con su riesgo de caída.
  - Cada plan con su previsión, calculada con el depósito, las escuadras y el estado de ahora: carga y
    tiempo de la saca, escuadras y hombres, bajas por hombre al salir, duración y cesión.
  - Lo que exige cada plan, por qué no se puede ordenar y ORDENAR; el plan que cede va en rojo.
  - En curso: barra de la saca, escalones y hombres en marcha, siguiente en salir, bajas y
    SUSPENDER.
  - Registro de las 30 últimas evacuaciones y totales.
  - En el monitor del frente la tarjeta marca EVACUANDO o CEDIDO.
- **Arquitectura**: Combate y Logística siguen sin referenciarse. La saca pasa por
  `ISectorSupply.Evacuate` y el nuevo contrato `ISectorEvacuation` (Economía) avisa a las órdenes
  permanentes.

**Escenario sin cabeza `Evacuation`** (ZI sin munición repuesta, 21/21 conformes):

| Columna | Resultado |
|---|---|
| SIN EVACUAR | ZI cae el día 10: 5 escuadras abandonan su material, el depósito se pierde y las 5 posiciones quedan arrasadas. |
| PARCIAL (en ÁMBAR) | Salen el contracarro y la ametralladora sin bajas y 129 kg del depósito; los fusileros sostienen ZI hasta el día 9. |
| TOTAL (en ROJO) | Salen las 5 escuadras, la retaguardia la última, con 1 muerto; ZI se cede con las 5 posiciones en pie. |

La gemela, guardada en plena evacuación, es idéntica hasta el final. Coste durante la operación:
unos 25 µs y 71 B por ciclo.

**Pruebas:** 732/732, de ellas 12 nuevas de evacuación.

## 0.0.53: Alertas Críticas y Prioridad de Radio

- **OFICIAL DE GUARDIA**: entra en servicio con el enlace del perímetro y vigila cada minuto, en cada
  sector, cinco magnitudes:
  - Tiempo restante de combate (TRC). Solo cuenta asentado: durante la primera hora no da alertas.
  - Estado del sector.
  - Nivel de amenaza, con el hostigamiento de la central de fuegos.
  - Escuadras en posición sin munición.
  - Escuadras agotadas en la línea. No cuentan la que se repliega ni la que descansa.
- **Reglas de alerta** (`alerts.json`, diez reglas):

  | Magnitud | Regla | Precedencia |
  |---|---|---|
  | TRC | TRC BAJO | P |
  | TRC | TRC CRÍTICO | O |
  | TRC | MUNICIÓN AGOTÁNDOSE | Z, se repite cada 15 min sin acuse |
  | Estado | SECTOR EN ÁMBAR | P |
  | Estado | SECTOR EN ROJO | O |
  | Estado | SECTOR PERDIDO | Z, se repite cada 30 min |
  | Amenaza | AMENAZA MUY ALTA | P |
  | Amenaza | HORDA SOBRE EL SECTOR | O |
  | Escuadras | ESCUADRA SIN MUNICIÓN | O |
  | Escuadras | ESCUADRA AGOTADA | P |

  Cada regla fija su plazo de elevación, su repetición, su permanencia antes de cerrar y su tono. El
  validador exige umbrales dentro del recorrido de cada magnitud, ninguna elevación en una Z y una
  precedencia que no baje al subir el umbral.
- **Ciclo de una alerta**:
  - **Alta**: sale con su precedencia y el parte "ALERTA N · SECTOR · REGLA: lectura. ACUSE DE RECIBO
    REQUERIDO."
  - **Agravamiento**: si la magnitud sube de regla, la alerta se agrava y exige un acuse nuevo.
  - **Remisión y cierre**: si la magnitud baja, la alerta remite a la regla inferior o se cierra solo
    cuando la mejora ha durado la permanencia de la regla, para que no parpadee. El cierre da el
    parte "ALERTA N CERRADA" con el tiempo que estuvo abierta.
  - **Sector perdido**: conserva solo su alerta de estado; las demás alertas del sector se cierran
    con él.
- **Sin acuse de recibo**:
  - Cumplido su plazo, la alerta sube un grado de precedencia (P → O → Z) con el parte "ALERTA N SIN
    ACUSE DE RECIBO EN X ... ELEVADA A FLASH."
  - Las alertas que lo piden repiten el parte: "REPETICIÓN ALERTA N ... SIN ACUSE DESDE HACE X."
    Cada repetición llega al doble de plazo que la anterior y hay tres como mucho; después la
    alerta sigue en la banda y en la señal sonora, sin más tráfico de radio.
- **ACUSE DE RECIBO** de una alerta o de todas: detiene la elevación y la repetición, no cierra la
  alerta y mide la espera. Da el parte del puesto de mando "ACUSE DE RECIBO DE LA ALERTA N (...) A
  LOS X MIN."
- **Partes**:
  - Parte diario de alertas a las 0600: altas del día por precedencia, elevadas por falta de acuse,
    acuse medio y alertas abiertas.
  - El parte de situación lleva la cláusula "ALERTAS: N ABIERTAS (Z, O, P), N SIN ACUSE DE RECIBO".
- **Banda de alertas** bajo la barra superior:
  - Muestra la alerta más grave sin acuse, con su prosigno, sobre fondo ámbar (P), rojo (O) o rojo
    vivo (Z), y parpadea mientras quede una O o una Z sin acuse. Sin alertas pendientes queda una
    línea apagada con los contactos.
  - Botones ACUSAR, ACUSAR TODO (N) y SONIDO.
  - COLA desplegable, ordenada por acuse, precedencia y antigüedad. Cada fila lleva el sector (abre
    su detalle en FRENTE), la lectura, la antigüedad, el plazo de elevación, repetición o remisión y
    su botón ACUSAR. Arriba, la estadística de acuses.
- **Señales sonoras** sintetizadas, sin archivos de audio:
  - Un pulso seco de 880 Hz para P, dos de 988 Hz para O y tres de 1319 Hz para Z.
  - Cada alta, agravamiento, elevación o repetición suena una vez.
  - Con una Z sin acuse, la señal triple se repite cada 8 s.
  - El silencio es preferencia del puesto: las alertas siguen entrando.
- **Prioridad de radio**: con una O o una Z sin acuse, la consola atenúa el tráfico de rutina y deja
  a la vista P, O y Z. Las tarjetas del monitor del frente llevan la alerta sin acuse más grave del
  sector y un borde rojo con una O o una Z.
- **Guardado**: alertas abiertas, historial de las 60 últimas cerradas, totales, cuenta del día y
  última señal (`cmb.alerts`).
- **Correcciones**:
  - El control perdido por un sector sin nadie en posición, sin infiltraciones, no se guardaba. La
    partida cargada divergía de la original; ahora se guarda aparte.
  - Recorrer una tabla del catálogo con `foreach` ya no asigna memoria. El escalón de amenaza que
    mide el oficial de guardia a cada minuto lo hacía, y también los demás recorridos por minuto.
  - Sin servicio ni historia, el estado de las alertas no ocupa sitio en el archivo de guardado.
- **Verificado en flujo real** (escenario ALERTAS): tres campañas de 4 días con la misma semilla, ZI
  en explotación intensiva y sin munición repuesta salvo la que se pide.
  - SIN ACUSE: 25 alertas, 29 elevadas por falta de acuse y 3 repeticiones. ZI llega a MUNICIÓN
    AGOTÁNDOSE (Z), con 2.354 min-escuadra sin munición.
  - OPERADOR: acusa a los 6 minutos de ver la banda y pulsa los convoyes urgentes ante cada alerta de
    TRC. 22 alertas, todas acusadas (media 5,8 min, peor 6 min), ninguna elevada ni repetida; 17
    convoyes urgentes. ZI no pasa de BAJO y ninguna escuadra se queda sin munición.
  - Ninguna alerta se reabre dentro de su permanencia con operador; una sin acuse.
  - La banda muestra siempre la alerta más grave sin acuse. Cada minuto con señal nueva da una sola
    señal sonora, sin perder ninguna. El tablero solo lee.
  - Gemela guardada con una alerta abierta: idéntica hasta el final.
  - Coste: 19.1 µs y 31.4 B por ciclo con alertas abiertas; refresco del tablero en 0.005 ms.
- **Pruebas**: 720 en verde (13 nuevas de las alertas, el acuse, la banda y los tonos).

## 0.0.52: Monitor del Frente

- **La pestaña FRENTE se abre con el MONITOR DEL FRENTE**: una tarjeta por sector en una rejilla, con
  todo lo que el mando necesita para decidir a dónde va la próxima carga. La barra de modos cambia
  entre MONITOR DEL FRENTE y DETALLE DEL SECTOR; el título de cada tarjeta abre su detalle. Con
  sectores en alerta, MONITOR DEL FRENTE se marca en ámbar desde el detalle.
- **Cada tarjeta lleva**:
  - Indicativo y nombre, chip de estado (VERDE, ÁMBAR, ROJO o CAÍDO), sostenimiento y barra de
    integridad.
  - **Nivel de amenaza** con su color: BAJA, MODERADA, ALTA, MUY ALTA u HORDA, con los contactos por
    hora previstos, la fase del día, el pico o la horda y la presión de la central de fuegos.
  - Tiempo restante de combate (TRC) con su nivel.
  - **Una barra de reserva por calibre en uso**: relleno con lo que hay en el sector (escuadras y
    depósito del puesto) sobre 72 h de fuego, un segmento con lo que va en camino, marcas de
    SOSTENIDO, AJUSTADO, BAJO y CRÍTICO, horas y existencias. El calibre que limita va en ámbar.
  - **Estado de las escuadras** en chips: indicativo, hombres presentes, situación (en marcha,
    relevándose, en descanso), munición escasa o agotada, fatiga y alerta.
  - **Botones rápidos de reabastecimiento**:
    - CONVOY URGENTE, con el plan (palés por calibre y los que hay en el muelle) o CUBIERTO si lo
      que va en camino ya basta.
    - PUENTE AÉREO, con TOMA en los sectores con zona de toma y LANZAMIENTO en los demás.
    - Lo que va en camino y la última orden cursada con su resultado.
- **Cabecera del monitor**: sectores sostenidos y caídos, sectores en alerta, menor TRC y amenaza
  máxima. Orden por ANILLO o por URGENCIA (estado, amenaza, TRC y escuadras en alerta). Botón
  CONVOYES URGENTES A LOS SECTORES EN ALERTA (N): un convoy a cada sector con TRC en BAJO o peor y
  palés que pedir, del más urgente al menos.
- **Escalones de amenaza** (`threatbands.json`): BAJA desde 0, MODERADA desde 0.15, ALTA desde 0.3 y
  MUY ALTA desde 0.6 contactos por hora. Un pico de actividad sube un escalón; una horda anunciada
  o en curso marca HORDA. La previsión usa la misma regla que el tirador de contactos del
  perímetro, con el hostigamiento de la central de fuegos.
- **Reabastecimiento urgente** (Logística):
  - El plan pide, por cada calibre que consume el puesto, los palés enteros que faltan para 72 h de
    gasto, contando lo que ya va en camino y sin pasar del hueco del depósito.
  - Por carretera sale un convoy real de palés con esa cuota y ese tope de palés. El convoy rápido
    admite ahora un tope de palés propio, sin tocar la carga del centro de convoyes.
  - Por aire, un vuelo con toma o lanzamiento según el sector.
  - Rechazos con su motivo: sector perdido, servicio sin autorizar, cubierto con lo que va en
    camino, sin palés en el muelle, sin vehículos o sin helicóptero.
  - Cada orden da el parte prioritario `REABASTECIMIENTO URGENTE A XX` en el canal de logística y
    cuenta en `log.urgent.convoys` o `log.urgent.flights`.
- **Sin estado nuevo que guardar**: el monitor solo lee; la orden urgente es un convoy o un vuelo
  corriente, que ya se guardan.
- **Verificado en flujo real** (escenario MONITOR DEL FRENTE): tres campañas de 5 días con la misma
  semilla, ZI en explotación intensiva y sin reposición de munición a ZI salvo la del monitor.
  - SIN MONITOR: ZI llega a AGOTÁNDOSE, con 8.114 min-escuadra sin munición.
  - MONITOR: un operador mira el monitor cada hora y pulsa el botón de convoyes urgentes. 13
    convoyes con 43 palés, los 13 entregados; ZI no pasa de BAJO y ninguna escuadra se queda sin
    munición.
  - Previsión de contactos: 163.8 previstos frente a 169 reales sin horda (162.7 frente a 167 en la
    otra campaña). La horda se marca HORDA todas las horas que dura.
  - Con ZI agotada, el orden por urgencia la pone en cabeza.
  - PUENTE AÉREO con ZI sin munición: lanzamiento de 6 cargas; el TRC de ZI pasa de 0 a 69 h.
  - Gemela guardada con el primer convoy urgente en formación: idéntica hasta el final.
  - Coste: 19.0 µs y 24.1 B por ciclo; refresco de la pestaña con el monitor en 0.47 ms.
- **Pruebas**: 707 en verde (12 nuevas del monitor, los escalones y el reabastecimiento urgente).

## 0.0.51: Bonificaciones Estratégicas por Sector Sostenido

- **Cada sector en nuestras manos da su bonificación a la retaguardia.** Antes de esta versión solo
  se mostraba. Ahora se aplica como fuente de modificadores y se escala por un factor:
  grado × estado × explotación.
  - Bonificaciones:
    - **HC**: recuperación de heridos +25 % y muertos en combate −35 %. Los que salva pasan a heridos
      graves evacuados, con la misma tirada.
    - **ZI**: 12 kg/h de chatarra entregados cada hora en Base Central y rendimiento de salvamento
      +25 %.
    - **DF**: velocidad de convoy +12 % y cadencia del muelle +15 %.
    - **PN**: riesgo en rutas −10 %.
    - **AD**: consumo del puente aéreo −15 %.
    - **CE**: presión enemiga global −10 %.
  - Grados (`holdgrades.json`), según las horas sostenido sin caer:
    - INICIAL desde 0 h, al 40 %.
    - ESTABLECIDO desde 12 h, al 75 %.
    - CONSOLIDADO desde 48 h, al 100 %.
  - Al enlazar con el perímetro, los sectores sostenidos reciben 24 h de crédito y entran
    ESTABLECIDOS.
  - Estado del sector (`hold` en `sectorstatus.json`): VERDE 100 %, ÁMBAR 70 %, ROJO 30 %, CAÍDO 0.
    En ROJO las horas sostenido no cuentan.
- **Explotación por sector** (`exploitation.json`), a elegir según el riesgo:
  - RESTRINGIDA: bonificación ×0.5 y atracción de infectados ×0.85.
  - ORDINARIA: sin cambios.
  - INTENSIVA: bonificación ×1.5 y atracción ×1.25. Se suspende en ROJO y se reanuda al salir.
  - La atracción multiplica la probabilidad de contacto del sector y su peso en picos y hordas.
- **Caída y recaptura**:
  - La caída pierde la bonificación, la producción pendiente y las horas sostenido.
  - La recaptura devuelve la bonificación en grado INICIAL.
- **Partes**:
  - Servicio al enlazar, ascensos de grado, pérdida y recuperación, suspensión y reanudación de la
    explotación, y órdenes de explotación.
  - Parte diario a las 0600: grados, bonificación media, producción de 24 h y vidas salvadas.
  - El parte de situación lleva los sectores sostenidos.
- **Pestaña FRENTE**:
  - Marca del grado y de la bonificación en vigor en cada tarjeta.
  - Panel SECTOR SOSTENIDO:
    - Grado y progreso, con las marcas de ESTABLECIDO y CONSOLIDADO.
    - Factor desglosado.
    - Bonificaciones completas y en vigor.
    - Producción hacia Base Central y efectos medidos (vidas salvadas).
    - Órdenes RESTRINGIDA, ORDINARIA e INTENSIVA.
    - Factor de las últimas 24 h, frente, historial y totales.
- **Guardado**: horas, grado, explotación, producción pendiente, entregas, historial y totales. Las
  fuentes de modificadores y la atracción se reaplican al cargar.
- **Corrección de la red eléctrica al cargar una partida**:
  - Antes, hasta el primer ciclo tras la carga:
    - La acometida civil restringida volvía a su capacidad completa.
    - Las lecturas de capacidad, demanda, servicio y consumo quedaban a cero.
    - Por eso la gemela del escenario TALLER divergía de su original.
  - Ahora `PowerGridState` guarda esas lecturas y la carga de cada grupo, y restituye la restricción
    al cargar. Una prueba nueva comprueba que, sin ningún ciclo tras la carga, la red y el panel
    leen lo mismo que al guardar.
- **Capacidades de Base Central**: `EconomyState` solo cambia la capacidad de un artículo cuando
  cambia la capacidad calculada. Así los modificadores ajenos al almacenamiento no la tocan.
- **Verificado en flujo real** (escenario SECTORES SOSTENIDOS):
  - Cinco campañas de 5 días con la misma semilla:
    - ORDINARIA: bonificación media 95 %, red ×1.11 en velocidad y ×0.91 en riesgo, y 1.367 kg de
      chatarra de ZI sin pérdidas por falta de sitio.
    - INTENSIVA en ZI y DF: 111 %, ×1.17 y 2.051 kg, a cambio de 35 contactos en ZI frente a 29.
    - RESTRINGIDA en los seis sectores: 48 %, ×1.06 y 684 kg.
    - ABANDONO DE PN: PN cae en el minuto 2039 y el riesgo en rutas vuelve a ×0.98.
    - GEMELA de la intensiva: guardada con chatarra pendiente, idéntica hasta el final.
  - Coste: 18.4 µs y 13.7 B por ciclo; refresco de la pestaña en 0.29 ms.
- **Escenarios anteriores ajustados a las bonificaciones**:
  - Con la Fase 2 y la Fase 3 el frente se enlaza solo, así que las bonificaciones ya actúan en esos
    escenarios.
  - Los que medían el combate tal como era antes de la 0.0.51 pierden contactos con CE sostenido.
    Por eso usan la explotación intensiva, en todas sus columnas, sobre el sector que someten a
    prueba: ZI en MUNICIÓN, ESTADO DE SECTOR y TRC, y HC en FATIGA.
  - Con esa medida: MUNICIÓN deja ZI 10.477 min-escuadra sin munición en el corte, frente a 12; TRC
    se desvía +31.4 h desde BAJO y +20.0 h desde CRÍTICO. En FATIGA, sin rotación hay 179
    h-escuadra AGOTADAS o peor; con rotación automática, 26; a orden del mando, 25.
  - MUNICIÓN: el pico de gasto en horda se mide con todas las armas de tiro directo, porque la horda
    puede caer sobre un sector armado sobre todo con 7.62 o 12.7 (×1.76 sobre la noche).
  - RECUPERACIÓN: la presión que devuelve la recaptura se mide por el flanco de ZI. Otro sector
    puede caer en la campaña sin que eso cuente contra la recaptura.
  - GESTIONADA: el alta acelerada suma la del hospital sostenido.
  - PLANTAS: con la chatarra de ZI el control deja de estar limitado por material. La reforma se mide
    a la par del control (≥ 98 %).
  - FASE 2: la dirección acopia y construye antes que el operador completo. Su última jornada, una
    sola muestra de unas 120 cajas, se exige al 90 %; la campaña sigue al 95 %.
  - OBRAS: con DF y PN sostenidos la columna sin obras atiende mejor sus puestos. El margen de
    demanda desatendida con obras pasa al 10 %.
  - Comparaciones de una sola semilla en la industria. La chatarra de ZI relaja el límite de material
    de la columna de control y cambia cuál de las dos columnas va por delante:
    - COLAS: cajas al 95 % y cartuchos al 97 %.
    - RECICLAJE: cartuchos a la par (≥ 97 %), con un 20 % menos de latón fundido; la inversión, con
      un margen del 8 % de las cajas.
    - PALETIZADO: cajas expedidas a la par (≥ 95 %). Sigue exigiendo el polvorín más vacío y menos
      empaquetado topado.
    - COMBUSTIBLE: cartuchos al 95 % y cajas al 97 %.
  - SECCIONES: el ejercicio de almacenamiento reequipa a 7.62 una empaquetadora si la copia de las
    120 h no tiene ninguna con ese utillaje (su cola puede estar en otro calibre), y le da material
    para las 6 h.
  - JEFATURA FRENTE AL MANDO: el servicio de una sola semilla oscila varios puntos entre columnas.
    Sin la chatarra de ZI da 99 % frente a 96 %; con ella, 94 % frente a 98 %. El margen pasa a 5
    puntos.
- **Pruebas**: 695 en verde (11 nuevas de sectores sostenidos y 1 de la red eléctrica tras la carga).

## 0.0.50: Rotación y Fatiga

- **Fatiga por escuadra** (0 a 100), medida cada minuto:
  - En su puesto tiende al equilibrio de la postura del sector: 30 en VIGILANCIA NORMAL, 48 en ALERTA
    REFORZADA y 66 en MÁXIMA ALERTA, +8 de noche. Sube 2.5 por hora y baja 1.2 por hora hacia él.
  - Cada contacto carga a las escuadras del acceso que lo recibe: más a corta distancia que a
    distancia, a todo el sector en una infiltración y ×1.25 de noche. Los morteros cargan con los
    contactos a distancia y contra masas que apoyan.
  - En descanso en la retaguardia del sector baja 9 por hora (7 de noche), a la mitad con contacto
    reciente.
- **Niveles** (`fatigue.json`, validado), con histéresis de 5 puntos al mejorar:
  - DESCANSADA y OPERATIVA (desde 25): sin efecto.
  - CANSADA (desde 50): fuego −10 %, consumo de munición +12 %, bajas en contacto +10 %.
  - AGOTADA (desde 70): fuego −22 %, munición +30 %, bajas +25 %. El parte solicita relevo con la
    escuadra disponible en el sector, o avisa de que no la hay.
  - EXTENUADA (desde 85): fuego −38 %, munición +55 %, bajas +50 % y riesgo de que un hombre caiga
    por agotamiento (al puesto de socorro, alta en 8 h), con parte prioritario de relevo urgente.
  - El efecto alcanza al fuego de la escuadra y al de su sección de morteros, a su consumo de munición
    y a su riesgo de bajas.
- **Órdenes**:
  - DESCANSO: la escuadra sale de su puesto, con aviso si el acceso queda sin guarnecer o el sector
    sin mortero.
  - VUELTA AL PUESTO (10 min).
  - RELEVO (15 min): una escuadra en descanso del mismo sector y la misma clase de fuego toma el
    puesto, y la relevada pasa a descanso.
  - Ante un contacto, una escuadra en descanso vuelve a su puesto si está vacío.
- **Rotación automática** por sector (apagada por defecto), cada 10 min:
  - Releva a la CANSADA o peor con una escuadra en descanso al menos 25 puntos más fresca.
  - Sin contacto en 30 min, da descanso a la CANSADA si su puesto queda guarnecido. A la AGOTADA se lo
    da aunque no lo quede, si el sector lleva una hora tranquilo.
  - Devuelve las escuadras al puesto al quedar DESCANSADAS, antes si su puesto está vacío, y todas
    ante una alarma.
- **Pestaña FRENTE**:
  - Resumen FATIGA en la cabecera, marca de la peor fatiga en cada tarjeta y línea de fatiga en cada
    ficha de escuadra.
  - Panel FATIGA Y ROTACIÓN:
    - Peor escuadra y media del sector, equilibrio de la postura y reserva de rotación.
    - Ficha por escuadra con barra y marcas de 50, 70 y 85, situación, ritmo, efectos y botones
      DESCANSO, VOLVER AL PUESTO y RELEVAR.
    - ROTACIÓN AUTOMÁTICA, relevos en curso, frente, historial y totales.
- **Partes**: servicio, cambios de nivel, solicitud de relevo, descansos, relevos, vueltas y caídas
  por agotamiento. El parte de situación lleva la fatiga de la guarnición y la rotación.
- **Guardado**: fatiga, nivel y tiempo en posición de cada escuadra; relevos en curso, rotación,
  historial y totales.
- **Verificado en flujo real** (tres campañas de 8 días con amenaza natural y la misma semilla; el
  mando forma una ametralladora media más en HC y otra en ZI):
  - SIN ROTACIÓN: 483 h-escuadra CANSADAS o peor y 90 AGOTADAS o peor. AMT-2/HC llega a AGOTADA el
    D+4 tras 119 h en posición y 22 contactos, y termina en 100. Hay 3 caídas por agotamiento.
  - ROTACIÓN AUTOMÁTICA: 370 h-escuadra CANSADAS o peor y solo 6 AGOTADAS, con pico de 85. Hace 5
    relevos, 10 descansos y 9 vueltas, sin ninguna caída por agotamiento.
  - A ORDEN DEL MANDO, desde el panel cada 30 min: 24 órdenes, todas cursadas; 33 h-escuadra
    AGOTADAS y ninguna caída.
  - Gemela de la rotación guardada con una escuadra en descanso, idéntica hasta el final.
  - Coste: 21.5 µs y 13 B por ciclo; refresco de la pestaña en 0.44 ms.
- **Escenarios anteriores ajustados a la fatiga**:
  - La eficacia esperada de cada escuadra incluye el factor de fatiga (guarnición y filiación).
  - Munición: el parte del depósito vacío se anota al darse, porque en campaña larga el registro
    rota. El crédito de la asignación tiene en cuenta lo retirado a cuenta el día anterior. La
    comprobación de peticiones desatendidas con convoyes se ciñe a ZI, que es el sector que mide.
  - Taller: el sostenimiento se mide por la demanda desatendida; las entregas, solo como margen del
    95 %.
  - Obras: presupuesto de asignaciones de 128 B por ciclo, el mismo de los escenarios con el frente
    enlazado, por el mayor tráfico de órdenes y convoyes.
- **Pruebas**: 683 en verde (12 nuevas de fatiga y rotación).

## 0.0.49: Apoyo de Fuegos

- **Central de fuegos y secciones de morteros**:
  - Las piezas de mortero de 81 mm en posición en cada sector forman su sección. La central entra
    en servicio con el enlace; al inicio solo CE tiene sección, y cada pieza que se forma después
    entra en la de su sector.
  - Cada sección tira una sola misión a la vez sobre su sector (eficacia 100 %) o sobre un vecino
    (70 %), sin sectores caídos de por medio. Las granadas salen de la munición a mano de las piezas:
    el gasto cuenta en la munición, en el tiempo restante de combate y en el depósito del puesto.
- **Presión por sector**, medida cada minuto:
  - Infectados por hora previstos: contactos y grupo medio según amenaza, noche y fase, más la horda
    anunciada sobre el sector repartida en 3 h. También se calcula lo que queda con el fuego en curso.
  - Niveles: EMERGENCIA con horda anunciada o en curso, o con un pico en curso; ELEVADA con un pico
    anunciado, con horda o pico en un vecino, o con un vecino caído; NORMAL en otro caso.
- **Misiones de fuego** (`firesupport.json`, validado):
  - HOSTIGAMIENTO (2 h, 6 granadas por pieza y hora, con una salva al romper el fuego): contactos
    −35 % y cada grupo que llega −25 %, según la cobertura.
  - BARRERA (requiere horda anunciada sobre el sector): 4 granadas por pieza sobre cada grupo de cada
    oleada antes de que alcance los accesos. Un grupo batido entero no llega. La horda acredita lo
    batido y su parte de cierre lo cita.
  - PROTECCIÓN FINAL (1 h): 2 granadas por pieza sobre cada grupo a corta distancia; el desgaste de
    las posiciones baja un 35 %.
  - Rendimiento por clase de infectado: masas compactas ×1.6, corredores ×0.75 y acorazados ×0.49.
- **Plan de fuegos automático** (apagado por defecto):
  - Solo en sectores en EMERGENCIA: barrera ante la horda anunciada, hostigamiento durante el pico
    en curso y protección final al primer contacto a corta distancia.
  - Usa la sección propia o la vecina con más granadas de sobra y no baja de la reserva por pieza
    (6, 4 y 2 granadas). Las misiones ordenadas por el mando tiran hasta la última granada.
  - Sin granadas o sin piezas, el fuego se interrumpe con parte prioritario y se reanuda con la
    reposición.
- **Pestaña FRENTE**:
  - Resumen APOYO DE FUEGOS en la cabecera y chip de presión y misión en cada tarjeta.
  - Panel APOYO DE FUEGOS:
    - Presión con su motivo y barra con lo que queda con el fuego en curso.
    - Secciones en alcance con piezas, granadas, depósito, eficacia y misión (ELEGIR).
    - Elección de misión con previsión de consumo y efecto; ORDENAR MISIÓN o el motivo del bloqueo.
    - Misiones en curso con avance y SUSPENDER.
    - PLAN DE FUEGOS AUTOMÁTICO, frente, historial y totales.
- **Partes**: orden y cierre de cada misión, barrera por oleada, fuego interrumpido y reanudado, y
  cláusula del apoyo de fuegos en el parte de situación.
- **Guardado**: secciones, misiones en curso, efectos e historial.
- **Verificado en flujo real** (tres campañas de 8 días con amenaza natural y la misma semilla; la
  segunda pieza se forma en AD):
  - La primera horda (126 infectados en 3 oleadas) cae sobre CE el D+3. SIN APOYO llegan los 126,
    con 3 bajas y 501 de integridad perdida.
  - PLAN AUTOMÁTICO: barrera de 28 granadas (8, 12 y 8 por oleada) que bate 36 infectados en la
    aproximación. Llegan 90, sin bajas y con 271 de integridad perdida. El plan se detiene dos veces
    en la reserva. En el pico sobre AD hostiga hasta su fin con 44 granadas.
  - A ORDEN DEL MANDO, desde el panel: la misma barrera y un hostigamiento cumplido en AD. Se tira
    hasta la última granada.
  - Gemela guardada entre dos oleadas con la barrera en curso, idéntica hasta el final.
  - Coste: 22.4 µs y 12 B por ciclo; refresco de la pestaña en 0.39 ms.

## 0.0.48: Tiempo Restante de Combate

- **Tiempo restante de combate (TRC) por sector**, calculado cada minuto con el enlace:
  - Por cada calibre que usan las escuadras en posición (arma principal y personal), las existencias
    son la munición a mano más el depósito del puesto. Lo que va en camino, en convoyes y vuelos del
    puente aéreo, se suma a la hora prevista de llegada.
  - El consumo actual son los disparos de las últimas 3 h, medidos en tramos de 10 min. Nunca baja
    del fuego de posición del arma principal: guardia, noche, postura y dotación, racionado a la
    mitad con munición escasa.
  - Las horas de fuego del sector son las del calibre que antes se agota, el que limita. También se
    calculan solo con lo que hay en el sector y con una previsión hora a hora a 72 h según el perfil
    de fuego de 24 h, que nunca es más optimista que el consumo actual.
  - Minutos de fuego de cada escuadra con lo que lleva encima.
- **Niveles** (`endurance.json`, validado):
  - SOSTENIDO desde 48 h, AJUSTADO desde 24 h, BAJO desde 8 h, CRÍTICO desde 2 h y AGOTÁNDOSE por
    debajo.
  - Al empeorar, el parte sale en el acto con la precedencia del nivel (rutina, prioritario,
    inmediato o flash). Incluye el calibre que limita, la munición a mano y en depósito, el consumo y
    lo que va en camino; en crítico o peor, también la hora prevista de agotamiento.
  - La mejora exige 60 min por encima del suelo más un margen de 12, 4, 2 o 1 h. Solo se da parte al
    salir de BAJO o peor.
  - La primera hora tras el enlace sirve de asentamiento: no hay partes ni la lee la logística. Al
    terminar, resumen del frente.
  - El parte de situación de las 0600 y las 1800 da el tiempo de cada sector.
- **Órdenes permanentes por tiempo de combate**:
  - Las órdenes de palés a un puesto tienen un tercer disparo, TIEMPO DE COMBATE. El convoy sale
    cuando el TRC del sector, contando lo que ya va en camino, baja del mínimo (24 h por defecto,
    de 6 a 72 h en pasos de 6 h).
  - El parte del despacho da el motivo: "TIEMPO RESTANTE DE COMBATE DE ZI 23 H (LIMITA 7.62), MÍNIMO
    24 H". Sin seguimiento del frente, la orden dispara por existencias.
- **Pestaña FRENTE**:
  - Resumen del TRC del perímetro en la cabecera.
  - Chip TRC en cada tarjeta: ámbar en ajustado, rojo en bajo o peor.
  - Panel TIEMPO RESTANTE DE COMBATE:
    - Nivel con su antigüedad y la hora de agotamiento; barra sobre 72 h con las marcas de los
      umbrales.
    - Calibre que limita y previsiones.
    - Calibres con lo que va en camino, fuego a mano de las escuadras y franja de 24 h.
    - Historial de avisos y tiempo de todo el frente.
- **Guardado**: niveles, historial, ventana de consumo y avisos de cada sector.
- **Verificado en flujo real** (tres campañas de 7 días con amenaza natural y la misma semilla):
  - SIN REPOSICIÓN (ZI sin munición nueva): AJUSTADO a las 09:16 del D+0 con 40 h (rutina) y BAJO a
    las 02:31 del D+1 con 23 h (prioritario). El D+3 a las 00:48, con el depósito vacío, un contacto
    gasta 770 disparos de 7.62, el consumo sube a 373/h y ZI pasa directamente a AGOTÁNDOSE (flash,
    agotamiento previsto hacia las 0230).
  - La previsión es prudente: el agotamiento real nunca llega antes de lo previsto, porque la
    ametralladora raciona con munición escasa. En 9.416 medidas, el perfil de 24 h nunca fue más
    optimista que el consumo actual.
  - ORDEN POR TRC: la orden BC a ZI despacha 3 convoyes, todos por tiempo de combate y con 23 h como
    máximo. Lo que va en camino lleva ZI de 24 a 103 h. ZI no pasa de BAJO, con 13 min-escuadra sin
    munición frente a 18.416 sin reposición.
  - Gemela guardada con un convoy en camino a ZI, idéntica hasta el final.
  - Coste: 20.9 µs y 16 B por ciclo; refresco de la pestaña en 0.37 ms.

## 0.0.47: Recuperación de Sector

- **Ocupación del sector caído** (`sectorstatus.json`, estado CAÍDO, validado):
  - Al caer, el sector se llena de infectados: 40 por nivel de amenaza del sector (54 en ZI).
  - Entran más cada hora según la amenaza, la fase del día (×1.8 de noche) y el sector, hasta un tope
    de 240 por nivel (324 en ZI). Durante un asalto no entra nadie.
  - Parte prioritario al ocupar, con la estimación de inteligencia, y parte al llegar al tope.
- **Planes de recaptura** (`recovery.json`, validado):
  - ASALTO INMEDIATO: alistamiento de 1 h, asalto de 1 h 30 min, 10 infectados por punto de potencia,
    fortuna del combate ±60 %, 2–6 escuadras y 120 L de combustible. El sector vuelve con el 30 % de
    control y las ruinas al 20 %; consolida 8 h a +4 puntos por hora y contiene el 60 % de cada
    infiltración.
  - ASALTO DELIBERADO: alistamiento de 6 h con reconocimiento y cargas de demolición (160 L y 60 kg de
    explosivo), asalto de 3 h, 13 infectados por punto, ±45 %, 3–6 escuadras. Vuelve con el 45 % de
    control y las ruinas al 40 %; consolida 12 h a +4 por hora y contiene el 75 %.
- **Orden de recaptura**:
  - La fuerza se forma con hombres de la reserva y el material de sus armas. Solo escuadras de tiro
    directo (el mortero no asalta) y dentro de las plazas del sector.
  - La operación se alista en Base Central, marcha a la base de partida y asalta, gastando munición.
  - La guarnición no asigna ni mueve las escuadras en operación.
- **Resolución por relación de fuerzas**:
  - Potencia de una escuadra: presentes × veteranía × (fuego + fuego contra masas).
  - La relación de fuerzas enfrenta la potencia del plan con los infectados al asalto. La fortuna del
    combate da el éxito seguro con una relación alta y el rechazo con una baja.
  - Bajas en función del plan y de la relación de fuerzas, asentadas por su nombre.
- **Recaptura** (parte flash):
  - El sector vuelve en rojo con el control del plan y la fuerza queda de guarnición.
  - La fuerza acondiciona las ruinas: las posiciones vuelven al servicio con parte de su integridad y
    los zapadores siguen.
  - El puesto se reabre con el depósito vacío; convoyes y vuelos se reanudan.
  - Los flancos de los vecinos vuelven a quedar cubiertos.
  - Durante la consolidación, el control sube cada hora y cada infiltración cuesta menos control.
- **Rechazo** (parte inmediato): bajas mayores; la infestación baja en lo batido y la fuerza se
  repliega a Base Central.
- **Suspender**: en alistamiento, la fuerza se disuelve y todo el material vuelve al parque; en
  marcha, da la vuelta. En pleno asalto no se puede.
- **Pestaña FRENTE**, panel RECAPTURA DEL SECTOR:
  - Infestación con barra, ritmo y tope.
  - Planes con sus tiempos y efectos.
  - Fuerza por escuadra tipo con −/+ y FUERZA PROPUESTA: la menor que alcanza el 85 % con la
    infestación prevista al asalto.
  - Relación de fuerzas, barra de probabilidad, potencia necesaria para el 50 %, el 90 % y el éxito
    seguro, material y reserva, consecuencias y ORDENAR RECAPTURA con su bloqueo.
  - Operación en curso con fase, barra de avance y SUSPENDER.
  - Tras la recaptura: consolidación con la contención, balance y asientos de las operaciones.
  - Las tarjetas y el panel de estado muestran la infestación, la operación y la consolidación.
  - El parte de situación incluye los sectores caídos y los recuperados en consolidación.
- **Guardado**: infestación, operaciones con sus escuadras, historial, contención y recapturas de
  cada sector, y puestos reabiertos.
- **Verificado en flujo real** (tres campañas con amenaza natural, la misma semilla y ZI sin convoyes
  hasta recuperarlo):
  - ZI cae el día 9 a las 20:31 y queda ocupado con 54 infectados.
  - PRONTA retiene la reserva y compara los dos planes en el panel. El inmediato daba el 83 % con 22
    hombres; ordena el deliberado a las 22:00 con 4 escuadras y el 100 %. Recupera ZI el día 10 a las
    08:21 contra 113 infectados, con 1 herido leve.
  - ZI consolida hasta el 100 % de control, forma 2 escuadras más y termina en VERDE (89 %) con 6
    escuadras.
  - TARDÍA espera a que dos escuadras de fusileros no tengan ninguna opción y las manda igualmente.
    El asalto se rechaza contra 165 infectados con 2 muertos y 5 heridos, y bate 30. Después, un
    asalto deliberado con el 53 % recupera ZI.
  - Gemela guardada con la fuerza en marcha, idéntica hasta el final.
  - Coste: 13.9 µs y 28.3 B por ciclo; refresco de la pestaña en 0.23 ms.

## 0.0.46: Estado de Sector

- **Índice de integridad** de cada sector (`integrity.json`, validado), medido cada minuto sobre cinco
  factores con su peso:
  - Solidez del frente: 35 %, sobre una referencia del 40 %.
  - Integridad de las posiciones: 15 %.
  - Dotación en posición frente a la plantilla: 20 %.
  - Munición a mano del arma principal: 20 %. Una escuadra sin munición cuenta cero.
  - Autonomía del puesto: 10 %, sobre 3 días.
  - El factor que más resta se da como limitante en los partes y en el panel.
- **Estado del sector** (`sectorstatus.json`, validado):
  - VERDE desde el 70 % del índice, ÁMBAR desde el 45 %, ROJO por debajo.
  - Para volver a un estado mejor hace falta su suelo más 5 puntos de margen.
  - Al empeorar, parte con el factor limitante: ámbar prioritario, rojo inmediato.
- **Control del interior**, de 100 puntos:
  - Cada infectado infiltrado resta 1 punto en verde, 1.5 en ámbar y 2.5 en rojo, con un tope de
    20, 25 y 35 por infiltración. Ninguna infiltración sola tumba un sector con el control completo.
  - Tras una hora sin infiltraciones se recupera 6, 3 o 0.5 puntos por hora según el estado.
  - Sin nadie en posición se pierden 10 puntos por hora.
  - El parte de infiltración lleva el control que queda y avisa del riesgo de caída por debajo del
    40 %.
- **Caída del sector**, con el control a cero (parte flash):
  - La guarnición se repliega a Base Central bajo presión con el 15 % de bajas, asentadas por su
    nombre, y abandona las armas de dotación.
  - Las posiciones quedan arrasadas, las obras canceladas y el depósito del puesto perdido.
  - El sector caído no tiene contactos propios. Sus grupos pendientes cargan sobre el vecino en pie
    más débil.
  - Cada vecino recibe contactos ×1.5 y sus accesos de flanco que dan al caído pesan ×2.
  - No admite guarnición, postura ni obras. Convoyes y vuelos al puesto se rechazan; los que van en
    camino vuelven con la carga y las órdenes permanentes quedan en espera.
- **Pestaña FRENTE**:
  - Bajo el estado del perímetro, ESTADO DE LOS SECTORES: cuántos en cada estado y el peor.
  - Cada tarjeta lleva el chip de estado con su integridad y control. La del sector caído, apagada y
    con la fecha de la caída.
  - Panel ESTADO DEL SECTOR:
    - Estado con su antigüedad y el factor limitante; barra del índice con las marcas de los suelos.
    - Factores del índice con lo que aporta cada uno.
    - Control del interior con barra, recuperación, coste de cada infiltración y riesgo de caída.
    - Franja de las últimas 24 h con el peor estado de cada hora.
    - Consecuencias de una caída o, si cayó, su balance.
  - El parte de situación incluye el estado de cada sector.
- **Corrección**: las escuadras en repliegue conservan su puesto al cargar la partida. Antes la
  gemela divergía cuando una escuadra se replegaba durante el guardado.
- **Guardado**: estado, control, última infiltración, anillo de 24 h y balance de la caída de cada
  sector, y los puestos abandonados. Al cargar, el índice se mide de nuevo con la guarnición, la
  munición y los puestos ya restaurados.
- **Verificado en flujo real** (tres campañas de once días con amenaza natural, la misma semilla y
  convoyes cada 6 h):
  - Con los convoyes, ZI no baja del ámbar y conserva el control completo.
  - Sin convoyes a ZI desde el día 3: ámbar el día 6 (limita la autonomía del puesto), rojo el día 8
    (limita la solidez del frente) y caída el día 10 tras 6 infiltraciones con 125 infectados.
  - En la caída, 5 escuadras se repliegan con 1 muerto y 1 evacuado, 5 armas de dotación
    abandonadas, 5 posiciones arrasadas y 126 L de combustible perdidos con el depósito.
  - Contactos en los vecinos de ZI desde la caída: 70 frente a 46 con ZI en pie (×1.52).
  - El sector caído rechaza convoyes y guarnición.
  - HC, el sector más débil y sin obras de fortificación, cae el día 12 en ambas campañas.
  - Gemela guardada con ZI caído, idéntica hasta el final.
  - Coste: 15.8 µs y 21.6 B por ciclo; refresco de la pestaña en 0.3 ms.

## 0.0.45: Munición por Arma

- **Dotación por arma** (`squads.json`, bloque `ammo`, validado):
  - Fusileros: 840 cartuchos de 5.56 en ráfagas de 12.
  - Ametralladora: 1.200 de 7.62 en ráfagas de 25, más 90 de 9 mm de arma personal.
  - Pesada: 300 de 12.7 en ráfagas de 10, más 60 de 9 mm.
  - Contracarro: 6 cohetes, más 90 de 9 mm. Solo dispara cohetes contra masas y acorazados.
  - Morteros: 16 granadas en salvas de 2.
- **Estado de la munición** de cada escuadra:
  - NORMAL.
  - ESCASA, por debajo de la cuarta parte de la dotación: fuego racionado al 75 %.
  - SIN MUNICIÓN, sin cartuchos para una ráfaga:
    - La ametralladora sigue con las armas cortas al 20 % y la pesada al 15 %.
    - El contracarro sin cohetes conserva su fuego ordinario, pero cae al 10 % contra masas y
      acorazados: las amenazas pesadas rompen la línea.
    - Los fusileros quedan sin fuego.
- **Gasto**:
  - En cada contacto, una ráfaga por infectado: ×1.5 a corta distancia y más contra acorazados.
    Los morteros tiran una salva por cada 8 infectados a distancia y contra toda masa.
  - Fuego de posición por hora: ×1.5 de noche y según la postura.
- **MUNICIONAMIENTO**, en servicio con el enlace:
  - Cada 20 min, cada escuadra repone su dotación por cajas enteras del depósito del puesto de su
    sector.
  - Si el depósito no tiene cajas, da parte y anota el consumo desatendido.
  - Al reponer, parte de recuperación con las escuadras que recobran el fuego.
  - Sin sostenimiento de los puestos, repone el Alto Mando.
- **Cuenta de los puestos**:
  - Lo que retiran las escuadras va a cuenta de la asignación diaria del puesto. El puesto gasta lo
    mayor entre la asignación y el fuego real.
  - Los calibres de las armas de dotación sin asignación tienen línea propia al gasto medido.
  - El Alto Mando entrega 3 días al enlazar. La autonomía y los avisos siguen ese gasto.
  - Una falta se anota como desatendida una sola vez, aunque la escuadra repita la petición cada
    20 min.
- **Órdenes de ruta y puente aéreo**:
  - El medidor de las órdenes de palés incluye las líneas de combate con gasto: llenado sobre 7 días
    de fuego.
  - Los palés de esas líneas se piden hasta 7 días de gasto. Ningún puesto recibe calibres que no
    dispara.
  - El puente aéreo carga las líneas reales del puesto a su tasa. Un calibre de poco gasto conserva al
    menos una caja, con palé entero si Base Central no tiene cajas sueltas.
- **Pestaña FRENTE**:
  - Cada escuadra muestra su munición a mano con barra, el efecto en el fuego y el arma personal.
  - Las tarjetas de sector marcan las escuadras con munición escasa o sin munición.
  - FORMAR ESCUADRA muestra la dotación, la ráfaga y el fuego sin munición.
  - Panel MUNICIÓN DEL SECTOR:
    - Estado de las escuadras y origen de la reposición.
    - Por calibre: munición a mano frente a la dotación, gasto de 24 h frente al previsto, cajas en
      el depósito y días al gasto.
    - Totales del municionamiento.
  - El parte de situación incluye el estado de la munición y el gasto de 24 h por calibre.
- **Guardado**:
  - Munición a mano de cada escuadra, gasto por hora y sector de las últimas 24 h, crédito y cajas de
    combate de cada puesto, y totales. Todo entra en la huella.
  - Formato compacto: series en texto, campos de escuadra solo si se apartan de la dotación y líneas
    de puesto solo con movimiento. El archivo de la campaña de Fase 1 queda en 243 KB.
- **Verificado en flujo real** (tres campañas de trece días con amenaza natural, la misma semilla y
  convoyes cada 6 h):
  - Gasto de 5.56 por hora: 412 de día, 808 de noche y 1.420 en horda.
  - Los puestos gastan su asignación; las líneas de combate siguen el fuego (CE: 15 cajas de
    mortero frente a una asignación de 8).
  - Con convoyes, ZI estuvo 26 minutos-escuadra sin munición en seis días, en plena horda.
  - Sin munición en ZI del día 4 al 10:
    - 10.976 minutos-escuadra sin munición y 216 cajas desatendidas.
    - Desgaste de 2.620 a 3.636 puntos; solidez mínima del 25 % al 9 %.
    - Al volver los convoyes, munición repuesta y fuego recuperado.
  - Gemela guardada con ZI sin munición, idéntica hasta el final.
  - Órdenes permanentes sin demanda desatendida. Con puente aéreo, los dos puestos aislados acumulan
    72 cajas desatendidas frente a 549 sin él.
  - Coste: 16.4 µs y 19 B por ciclo; refresco de la pestaña en 0.2 ms.

## 0.0.44: Amenaza y Oleadas

- **Clases de infectados** (`infected.json`, validado):
  - CAMINANTES: la referencia.
  - CORREDORES: se detectan peor, esquivan el fuego y son más letales.
  - MASA: grupos compactos que se baten con fuego contra masas y desgastan los obstáculos.
  - ACORAZADOS: pocos y resistentes; el fusil apenas los detiene, sí las armas pesadas y
    contracarro.
- **Fases de la amenaza** (`threat.json`, validado), por días desde el enlace:
  - AMENAZA DISPERSA, GRUPOS EN APROXIMACIÓN (día 2), CONCENTRACIONES (5), PRESIÓN SOSTENIDA (9) y
    OFENSIVA GENERAL (14).
  - Cada fase multiplica los contactos (×1.0 a ×1.7), cambia la composición y fija la cadencia de
    picos y hordas. El cambio de fase es un parte prioritario.
- **Sección de Inteligencia** (INTELIGENCIA), en servicio con el enlace:
  - Picos de actividad sobre un sector, con 1 h de preaviso: contactos ×2.2 a ×3.0 durante 6 a
    10 h, y en menor medida en los sectores vecinos.
  - Hordas nocturnas: decididas a las 1800 sobre el sector más amenazado y débil, anunciadas con 2 h
    de preaviso, con primer contacto entre las 2200 y la 0100.
  - Cada horda llega en 3 a 6 oleadas de grupos, cada vez más nutridas, y carga sobre los accesos
    más débiles. Cada grupo que alcanza un acceso satura su fuego un 25 % para el siguiente.
  - Parte de horda rechazada con los abatidos por clase, las bajas propias, las infiltraciones y
    la solidez del sector.
- **Fuego contra acorazados** por escuadra: fusileros 0.03, ametralladora 0.08, pesada 0.38,
  contracarro 0.72 y morteros 0.34. Cada contacto aplica la detección, la evasión, el blindaje, el
  desgaste y la letalidad de su clase.
- **Plan de alerta** (sin plan, alerta reforzada o máxima alerta): con cada preaviso, el sector
  amenazado sube a la postura del plan. Al cesar la amenaza vuelve a la anterior, salvo que el mando
  la haya cambiado.
- **Mejora PUESTOS DE ESCUCHA AVANZADOS** (FRENTE, dos niveles): +1 h de preaviso de picos y hordas
  por nivel.
- **Pestaña FRENTE**:
  - Panel INTELIGENCIA Y AMENAZA:
    - Fase con su composición y la siguiente; pico y horda en curso o anunciados.
    - Preaviso, PLAN DE ALERTA, totales y abatidos por clase.
    - Registro de la Sección y hordas rechazadas.
  - Las tarjetas de sector muestran el pico (ámbar), la horda (rojo) y la elevación del plan.
  - Los accesos muestran su fuego contra acorazados.
  - Los contactos recientes muestran la clase y la oleada.
  - El parte de situación incluye la cláusula de amenaza.
- **Guardado**: fase, pico, horda con su oleada en curso, plan, registro, archivo y totales, con
  reloj propio. Todo entra en la huella.
- **Contadores nuevos**: picos, hordas y oleadas.
- **Verificado en flujo real** (tres campañas de dieciséis días con amenaza natural y la misma
  semilla):
  - Fases en los días 2, 5, 9 y 14, como fija el catálogo.
  - Caminantes del 85 % en la amenaza dispersa al 31 % en la ofensiva general. Acorazados desde
    las concentraciones, 7 % en la ofensiva.
  - Hordas en las noches 3, 7, 10, 12 y 14 (5 hordas, 23 oleadas, 832 infectados), todas entre las
    2300 y la 0045.
  - 7 picos, con 3.5 veces más contactos por hora en el sector del pico que la media.
  - Bajas por contacto: 0.41 en horda frente a 0.25 en contactos ordinarios.
  - Con el plan y dos puestos de escucha:
    - Preaviso de 3 h para los picos y de 4 h para las hordas.
    - 13 elevaciones del plan, todas restituidas.
    - Infiltraciones en horda de 14 a 7, muertos de 69 a 59.
  - Gemela guardada a mitad de una horda (oleada 1 de 4, 90 infectados por llegar), idéntica
    hasta el final.
  - Coste en ofensiva general: 9.5 µs y 23 B por ciclo; refresco de la pestaña en 0.1 ms.

## 0.0.43: Nombres y Empleos

- **Filiación individual**: cada hombre del perímetro tiene nombre y dos apellidos, número de
  serie, empleo, experiencia y combates ("SGTO. MARTÍN LÓPEZ, A."). La filiación sale de la semilla
  de la campaña: la misma semilla da la misma guarnición.
- **Escala de empleos** (`ranks.json`, validado): SOLDADO, SOLDADO DE PRIMERA, CABO, CABO PRIMERO,
  SARGENTO y SARGENTO PRIMERO, con la experiencia de cada ascenso y el mando desde cabo.
  - Cada plaza de las escuadras tipo tiene su empleo de plantilla: sargento al frente de los
    fusileros, cabo primero en el jefe de equipo, cabo en el tirador selecto, cabos en las armas.
  - Listas de nombres y apellidos (`names.json`, validadas: 73 y 127, en mayúsculas, sin repetir).
- **Experiencia y veteranía**:
  - +1 por combate a corta distancia, +0.25 por contacto a distancia, +0.25 a los morteros que
    apoyan y +0.5 por jornada en línea a las 0600.
  - NOVATO (< 4), FOGUEADO y VETERANO (≥ 15): la eficacia de cada escuadra se multiplica por la
    media de sus hombres (×0.9 a ×1.1).
- **Mando**:
  - Si cae el jefe, el hombre de más empleo que no sirve el arma ocupa su plaza: relevo en el
    mando, con parte prioritario.
  - Si no lo hay, manda con carácter accidental el de más empleo aunque sirva el arma (rinde al
    93 %). Sin ningún cabo en pie, la escuadra queda sin mando (85 %).
  - La reserva envía su hombre más antiguo a las plazas de jefe, de tirador y de cabo.
- **Junta de ascensos a las 1800**: un empleo por junta a quien reúne la experiencia, sin pasar
  del empleo de su plaza. Parte con cada ascenso por su nombre.
- **Relación de bajas**:
  - Cada baja queda asentada con filiación, plaza, escuadra, sector, lugar, grupo fecha-hora y
    desenlace. El herido leve se marca de alta al volver.
  - Los partes de contacto nombran a cada baja: "SDO. 1.º FLORES GALLARDO, E. (FUSILERO DE
    FUS-5/CE) MUERTO".
  - A las 0600, relación de las últimas 24 h con los muertos y evacuados por su nombre
    (prioritaria si hay muertos).
- **Reemplazos**: cada remesa del Alto Mando trae un cabo y soldados bisoños. El estadillo y el
  parte de llegada dan los cabos y la veteranía.
- **Mejoras de instrucción** (FRENTE):
  - CAMPO DE TIRO DE INSTRUCCIÓN: +3 de experiencia a los reemplazos por nivel (dos niveles).
  - CURSO DE CABOS: +1 cabo por remesa por nivel (dos niveles).
- **Pestaña FRENTE**:
  - Reserva desglosada por empleo y veteranía, con la instrucción de los reemplazos.
  - Cada escuadra muestra quién la manda (ámbar con mando accidental o sin mando) y su veteranía
    con el rendimiento.
  - Cada plaza muestra el empleo y apellido de su hombre; su ficha completa (filiación, número,
    veteranía, experiencia, combates) en la línea de ayuda.
  - Panel RELACIÓN DE BAJAS con totales, ascensos, relevos y los 14 últimos asientos (rojo
    muerto, ámbar evacuado, en negrita los del sector seleccionado).
- **Corrección**: las escuadras de cada acceso se ordenan por identificador, para que una partida
  cargada tras cambios de puesto evolucione igual que la original.
- **Guardado**: nombre, empleo, experiencia y combates de cada hombre, relación de bajas, ascensos,
  relevos y el flujo de filiación. Todo entra en la huella.
- **Contadores nuevos**: ascensos en campaña y relevos en el mando.
- **Verificado en flujo real** (tres campañas de seis días con amenaza ×2 y la misma semilla):
  - Enlace: 164 hombres con 164 filiaciones distintas, 57 cabos y suboficiales, 79 veteranos y 29
    novatos; experiencia media en posición 15.9.
  - BRUTA: 23 muertos, todos asentados y nombrados en su parte. 70 ascensos en 6 juntas.
    Experiencia media en posición 29.6 al cierre; rendimiento medio por veteranía ×1.071.
    Remesas con 1 cabo y soldados con experiencia media de 0.4 a 1.
  - INSTRUIDA (campo de tiro y curso de cabos al máximo): remesas con 3 cabos y soldados con
    experiencia media de 6.1 a 7.6, que llegan fogueados. Ningún novato en posición al cierre;
    rendimiento ×1.075.
  - Relevos en el mando, mando accidental en equipos de arma y escuadras sin mando, con su parte.
  - Gemela guardada a mitad de campaña con 31 asientos y 40 ascensos, idéntica hasta el final.
  - Coste: 9 µs y 16 B por ciclo; refresco de la pestaña en 0.2 ms.

## 0.0.42: Guarniciones y Escuadras

- **Escuadras tipo** (`squads.json`, validado), cada una con arma, calibre, plantilla por papel,
  fuego, fuego contra masas y material y horas de formación:
  - ESCUADRA DE FUSILEROS (FUS, 8 hombres, 5.56): jefe, seis fusileros y tirador selecto.
  - EQUIPO DE AMETRALLADORA MEDIA (AMT, 4, 7.62): jefe, tirador, cargador y proveedor.
  - PIEZA DE AMETRALLADORA PESADA (AMP, 2, 12.7): tirador y cargador.
  - EQUIPO ANTICARRO (ACC, 3): jefe, tirador y cargador; castiga sobre todo a las masas.
  - PIEZA DE MORTERO DE 81 MM (MRT, 4): fuego indirecto en apoyo de todos los accesos del sector.
- **Guarnición del perímetro** (`garrison` en `perimeter.json`):
  - 26 escuadras y 152 hombres en posición al establecer el enlace, cada uno con número de serie,
    escuadra y plaza.
  - 12 hombres de reserva en Base Central. El parque del pabellón este de HC empieza sin guarnecer.
  - Estadillo de la Jefatura de Personal del Perímetro por radio en el enlace.
- **El fuego de cada acceso lo dan sus escuadras**:
  - Eficacia de una escuadra según los hombres en posición. Un equipo de arma sin tirador o sin
    cargador tira con penalización; sin ninguno de los dos, a fuego discontinuo. Sin jefe, ×0.85.
  - Las posiciones de tiro ya no tiran solas: protegen a la escuadra y multiplican su fuego.
  - Contra grupos de 15 o más cuenta el fuego contra masas.
  - Un acceso sin hombres en posición queda SIN GUARNECER: el contacto es una infiltración.
- **Bajas en combate** en cada contacto (flujo `cmb.perimeter`):
  - Muchas a corta distancia, pocas a distancia y más en una infiltración, que alcanza a todo el
    sector. Las reducen la protección de las posiciones y el fuego del acceso.
  - Desenlace: muerto, herido grave evacuado a retaguardia o herido leve. El leve va al puesto de
    socorro, conserva su plaza y vuelve con el alta a las 72 h; si su plaza ya se cubrió, pasa a
    la reserva.
  - Parte de contacto con las bajas por papel y escuadra (prioritario con muertos). Aviso aparte
    cuando una escuadra se queda sin efectivos o sin tirador ni cargador.
- **Reemplazos**:
  - La reserva cubre las plazas vacantes por criticidad: tirador, cargador, jefe, tirador selecto,
    fusilero, proveedor. Llegan al sector a 30 km/h.
  - Cobertura automática cada 15 min, que se puede suspender; CUBRIR BAJAS a demanda por sector.
  - Prioridad de reemplazos para un sector.
  - El Alto Mando envía 4 reemplazos a las 0600 hasta el tope de la reserva (40). El resto se
    desvía a otras unidades.
- **Órdenes de escuadra**:
  - FORMAR: hombres de la reserva y material; instrucción en Base Central (8 a 14 h), marcha y
    posición en el acceso más débil del sector o en el elegido.
  - CAMBIAR DE PUESTO: 20 min; el acceso de origen pierde su fuego en el acto.
  - REPLEGAR: libera la plaza; los hombres vuelven a la reserva y el armamento al parque.
- **Mejoras de personal** (FRENTE):
  - REEMPLAZOS DEL ALTO MANDO: +2 diarios por nivel.
  - PUESTO DE SOCORRO AVANZADO: alta +30 % más rápida y −10 % de bajas por nivel.
  - ACUARTELAMIENTO DE LA RESERVA: +20 hombres de tope.
- **Pestaña FRENTE**:
  - Cada tarjeta de sector y cada acceso muestran su guarnición: ámbar con plazas vacantes, rojo
    sin guarnecer.
  - Panel GUARNICIÓN DEL SECTOR: reserva, totales, cobertura automática, prioridad y CUBRIR BAJAS.
  - Una tarjeta por escuadra con arma, puesto, estado, eficacia, bajas y plantilla en chips (apto,
    en camino, herido, vacante), REPLEGAR y cambio de puesto.
  - FORMAR ESCUADRA con las cinco escuadras tipo, su material y el puesto previsto.
- **Parte de situación**: hombres en posición, plazas sin cubrir, puesto de socorro, reserva y bajas
  desde el enlace.
- **Catálogo**: un documento con errores ya no provoca errores en cascada en los que dependen de él.
- **Guardado**: soldados, escuadras, puestos, reserva, heridos, reemplazos en camino, política y
  totales. Todo entra en la huella.
- **Contadores nuevos**: muertos, heridos, evacuados, reemplazos recibidos y enviados, escuadras
  formadas.
- **Verificado en flujo real** (cuatro campañas de seis días con la misma semilla):
  - BASE (amenaza ×1, sin órdenes): 5.5 bajas al día (8 muertos y 9 evacuados en seis días), 10
    altas, guarnición en posición al 100 % de media y nunca por debajo del 98 %.
  - DESATENDIDA (amenaza ×2, sin cobertura automática): 24 muertos y 48 plazas vacantes al cierre.
    La guarnición en posición baja al 67 % y HC al 10 % de solidez, con 8 de 20 hombres.
  - GESTIONADA (amenaza ×2; cinco mejoras de personal, ametralladora pesada para el parque de HC,
    anticarro para AD, prioridad nocturna): 15 muertos, 0 plazas vacantes al cierre, 99 % en
    posición de media y solidez mínima del 25 %. 8 reemplazos al día, tope de 60 y alta en 45 h.
  - Gemela guardada con heridos en el puesto de socorro y reemplazos en camino, idéntica hasta el
    final.
  - Coste: 9 µs y 14 B por ciclo; refresco de la pestaña en 0.11 ms.

## 0.0.41: Sectores del Perímetro

- **Módulo COMBATE en servicio** (`Retaguardia.Combat`, C# puro): entra en la composición tras
  Logística y no la conoce.
  - Lee el abastecimiento de cada sector por el contrato `ISectorSupply` (Economía), que publica el
    servicio de puestos.
  - Devuelve la postura de cada guarnición como intensidad de consumo del puesto
    (`sector.upkeep.<sector>`).
- **Estructura del perímetro** (`perimeter.json`, validado): seis sectores en anillo (PN, DF, HC,
  CE, ZI, AD), cada uno con flanco izquierdo y derecho.
  - 5550 m de frente, 20 accesos y 44 posiciones, 32 de ellas construidas al establecer el enlace.
  - Accesos con tipo, ancho, cubierta para el enemigo, exposición y flanco.
  - Posiciones con tipo, papel (fuego, obstáculo o vigilancia), integridad y valor táctico:
    trincheras, sacos terreros, búnkeres, alambradas, barricadas, muros, torres y proyectores.
  - Las posiciones por construir llevan su material y sus horas de trabajo.
- **Valores de cada acceso**, recalculados cada minuto:
  - Fuego protegido de sus posiciones de tiro y retención de sus obstáculos, ambos en proporción a
    la integridad.
  - Solidez: 60 % fuego y 40 % obstáculos. La del sector es la media de sus accesos ponderada por
    exposición.
  - Vigilancia de día según la cubierta y las torres; de noche cae salvo con proyectores.
- **Contactos en los accesos** (flujo `cmb.perimeter`):
  - Frecuencia según la amenaza del sector y la fase del día: noche ×1.8, alba y anochecer ×1.3.
  - Detectado a distancia, el grupo apenas desgasta las posiciones; a corta distancia, seis veces
    más. Los obstáculos absorben parte del daño.
  - Un acceso sin posiciones en servicio es una infiltración: el grupo llega al interior y castiga
    las posiciones de tiro de todo el sector.
  - Por radio solo los contactos a corta distancia, las infiltraciones y las posiciones por debajo
    de la mitad o inutilizadas (prioritarios).
- **Flancos**: un sector por debajo del 20 % de solidez es débil (vuelve a cubrir al 24 %).
  - Expone el flanco derecho de su vecino izquierdo y el izquierdo de su vecino derecho, con parte
    prioritario.
  - Los accesos de ese lado reciben más contactos.
- **Obras de los zapadores** (una o dos secciones por sector):
  - CONSTRUIR entrega el material de Base Central, que llega al sector tras el traslado; después,
    las horas de trabajo de una sección.
  - REPARAR solo cuesta mano de obra: 25 puntos de integridad por hora y sección, al 60 % de noche.
  - Mantenimiento automático cada 30 min: repara las posiciones por debajo del 70 %, primero las
    inutilizadas. Se puede suspender por sector.
  - ANULAR una construcción devuelve el material si aún no ha llegado.
  - La intemperie desgasta todas las posiciones, del 0.05 % diario del muro al 0.8 % de los sacos.
- **Postura de la guarnición**:
  - VIGILANCIA NORMAL.
  - ALERTA REFORZADA: consumo del puesto ×1.25, desgaste ×0.75, vigilancia +8 puntos, obras al
    85 %.
  - MÁXIMA ALERTA: ×1.6, ×0.5, +16 puntos, obras al 50 %.
- **Parte de situación del perímetro** a las 0600 y a las 1800: solidez de cada sector,
  contactos, contactos a corta distancia e infectados de las últimas 12 h, acceso más débil,
  posiciones construidas e inutilizadas, y obras.
- **Autorización ENLACE CON LOS SECTORES** (con el centro de control de rutas): abre la pestaña
  FRENTE (F5). Mejoras de defensa:
  - HERRAMIENTA DE ZAPADORES DE PERÍMETRO: +25 % de ritmo de obra por nivel.
  - VISORES NOCTURNOS Y PRISMÁTICOS: +12 % de vigilancia por nivel.
  - SECCIÓN DE ZAPADORES DE SECTOR: una obra simultánea más por sector.
- **Pestaña FRENTE**:
  - Tarjetas de los seis sectores con solidez, integridad, postura y obras. Borde rojo si el
    sector es débil, ámbar con un flanco expuesto.
  - Detalle del sector seleccionado: flancos, amenaza con el intervalo previsto entre contactos,
    autonomía del puesto, contactos, botones de postura y de mantenimiento.
  - Accesos con fuego, obstáculo, vigilancia de día y de noche, y solidez.
  - Posiciones con integridad, obra en curso, material y CONSTRUIR, REPARAR, PRIORIZAR o ANULAR.
  - Parte de situación, contactos recientes y totales.
- **Guardado**: posiciones, obras, postura, mantenimiento, debilidad, contactos y totales. La
  postura se vuelve a publicar al cargar; todo entra en la huella.
- **Contadores nuevos**: contactos, contactos a corta distancia, infectados abatidos, desgaste,
  integridad repuesta, posiciones construidas e inutilizadas, y partes de situación.
- **Verificado en flujo real** (tres campañas de cinco días con la misma semilla y amenaza ×2):
  - Enlace en el minuto 1 con los seis sectores; 2.1 contactos por hora en el perímetro de día y
    3.6 de noche.
  - DESATENDIDA (sin órdenes, sin mantenimiento en el Aeródromo): 322 contactos, el 58 % a corta
    distancia. AD llega al 0 % de solidez y al 12 % de integridad y expone los flancos de ZI y PN.
    6 posiciones inutilizadas en la campaña.
  - FORTIFICADA (material del Alto Mando para las 12 posiciones y 5 mejoras; MÁXIMA ALERTA
    nocturna en el sector más débil): 44 de 44 posiciones y 318 contactos, el 44 % a corta
    distancia. Solidez mínima del 27 %, integridad media del 83 % y ninguna posición inutilizada.
  - Con la postura el consumo del puesto sube a ×1.6 y vuelve a ×1 al amanecer.
  - Gemela guardada con obras en curso, idéntica hasta el final.
  - Coste: 16 µs y 10 B por ciclo.

## 0.0.40: Cierre de Fase 3

- **Cadena de suministro**: entra en servicio con el centro de convoyes y los puestos dotados y
  sigue, de Base Central al sector, cada artículo que consumen los puestos (combustible, repuestos
  y las cinco cajas de munición).
  - Cinco lecturas por artículo (fabricado, paletizado, entregado, consumido y no servido), una
    muestra por hora y análisis cada 10 min.
  - Caudal diario de cada eslabón (fábrica, muelle, convoy y sector) frente a la demanda de los
    puestos, existencias en Base Central, depósitos avanzados, ruta y puestos, y días en cadena.
  - Eslabón más débil por artículo; crítico por debajo del 90 % de la demanda con menos de 2 días
    por delante.
- **Estado logístico VERDE, ÁMBAR o ROJO**:
  - ROJO con un puesto desabastecido o con menos de medio día de autonomía.
  - ÁMBAR con un puesto corto, un eslabón crítico o puestos sin ruta terrestre.
  - Cada cambio sale por radio (inmediato al pasar a ROJO) y se cuentan los minutos en cada estado.
- **Parte logístico diario** cada 24 h de cadena: peor estado del día, convoyes, emboscadas,
  averías, toneladas entregadas y perdidas y, por artículo, entradas, entregado, consumo,
  desatendido y existencias. PARTE INMEDIATO redacta el balance del día en curso sin cerrarlo.
- **Jefatura de Logística** (autorización tras 25 convoyes cumplidos con órdenes permanentes):
  actúa cada 30 min, solo en las competencias que el mando le delega.
  - SOSTENIMIENTO: alta de una orden permanente por puesto (palés y, si corre a cargo de la base,
    gasóleo); ajuste de umbral, intervalo y riesgo solo de sus propias órdenes; baja de la reserva
    de su cisterna, hasta 100 L, si la reserva la detiene y el puesto se queda corto.
  - PROTECCIÓN: escolta a los convoyes de riesgo alto tras 2 emboscadas en 24 h, puente aéreo a
    puestos aislados y salvamento de la carga perdida.
  - MEDIOS: política del taller y altas de vehículos cuando las órdenes se rechazan por falta de
    unidades.
  - Nunca toca las órdenes del mando ni reactiva las suspendidas. Un servicio que el mando da de
    baja queda vetado y no se repone; delegar de nuevo el sostenimiento levanta los vetos.
  - Diario de 16 anotaciones con cada alta, ajuste, política, vehículo, negativa, delegación y veto.
- **Combustible de los puestos a cargo del Alto Mando** hasta GASÓLEO PROPIO:
  - Hasta entonces el combustible de los puestos no se descuenta y la cadena lo marca A CARGO DEL
    ALTO MANDO.
  - Con el gasóleo propio la carga pasa a Base Central y el Alto Mando entrega la primera cisterna
    con el depósito lleno.
  - El consumo de los sectores baja a la décima parte: PN 30, DF 36, HC 30, ZI 42, AD 60 y CE 48
    L/día.
- **Reserva de gasóleo acorde con el depósito de Base Central (400 L)**: 200 L por defecto (antes
  1000), pasos de 50 L hasta 2000 L; el puente aéreo guarda 200 L y carga bidones de 20 L. La
  cisterna parada lo dice: «GASÓLEO DE BC POR DEBAJO DE LA RESERVA (200 L)».
- **Taller**: sin material para la revisión pero sí para el chasis, el foso aplaza la revisión y
  hace solo la reparación. La política automática ya no inmoviliza en el foso una unidad en
  condiciones que solo espera una revisión sin material.
- **Panel CADENA DE SUMINISTRO** (primero de LOGÍSTICA):
  - Estado logístico con borde de color, reparto de minutos, puesto más comprometido, eslabón
    crítico y PARTE INMEDIATO.
  - Por artículo: demanda, caudales, existencias en cadena y cuatro barras de cobertura (FÁB, MUE,
    CNV, SEC).
  - Últimos partes, y la Jefatura con DELEGAR/RETIRAR por competencia, vetos del mando, diario y
    totales.
- **Correcciones**:
  - Obras de vías terminadas: la carga restauraba sin su plazo de detención y la gemela daba
    huella distinta (0.0.37).
  - Plano: las incidencias de repetidor caído (sin nodo ni tramo) se sitúan en el emplazamiento de
    radio (0.0.39).
  - La cadena y la Jefatura recorren sus listas con índice: sin asignación por ciclo.
  - Umbrales de los escenarios del sostenimiento, el puente aéreo, el plano y el taller
    recalculados con el combustible rebajado (el taller se mide ahora en doce días).
- **Guardado**: cadena (lecturas, anillo horario, partes y estado), Jefatura (delegaciones,
  órdenes propias, vetos, diario y relojes), combustible a cargo de la base, cisterna entregada y
  revisiones aplazadas; todo entra en la huella.
- **Contadores nuevos**: partes logísticos, alertas de estado, minutos en ROJO y ÁMBAR, y altas,
  ajustes, políticas y vehículos de la Jefatura.
- **Verificado en flujo real** (campaña integral de fase 3: dos campañas de doce días con la misma
  semilla, requisa del Alto Mando, remesa de suministros, gasóleo propio y relevo del mando):
  - Ciclo completo Base → Fábrica → Paletización → Convoy → Sector: cada artículo a cargo de la
    base pasa por todos los eslabones. Lo entregado en los puestos es lo consumido más lo que
    queda, por artículo.
  - JEFATURA (delegada en el minuto 6802): 12 altas de orden sin una sola orden de ruta del mando,
    2 ajustes, 1 política, 115 convoyes y 70.5 t entregadas; servicio a los puestos del 99 %.
  - MANDO (fija sus órdenes y no las toca): 67 convoyes y 47.5 t; servicio del 100 %. Solo la
    campaña de la Jefatura carga con el gasóleo de los puestos desde el gasóleo propio, y cierra
    con ZI desabastecido de combustible.
  - Sin delegar no actúa: en la campaña del mando se constituye sola en el minuto 6674 y no hace
    ninguna alta.
  - Respeta al mando: la orden suspendida sigue suspendida 12 h, la dada de baja no se repone
    (veto CE · PALÉS) y la que el mando registra después no la toca.
  - Un parte diario por cada 24 h de cadena; el inmediato no cierra el día. Minutos por estado
    iguales a los de la cadena; ROJO en cada auditoría con un puesto desabastecido.
  - Gemela guardada en el día 9, idéntica hasta el final.
  - Coste de la partida completa (industria, logística, cadena y Jefatura): 33.8 µs y 76 B por
    ciclo.
  - Batería completa: 304/304 comprobaciones conformes en los escenarios anteriores, 24/24 en la
    campaña integral y 561 pruebas superadas.

## 0.0.39: Reportes de Radio de Tránsito

- **Red de radio de tránsito**: diez estaciones fijas, una por nodo (28 km la directora de Base
  Central, 10 km los depósitos intermedios, 12 km los puestos), y tres repetidores de campaña sin
  instalar. Canales, riberas y trincheras ferroviarias hacen sombra y reducen el alcance.
  - Cobertura inicial del 89 % de la red abierta, con huecos en el camino del vertedero, la vía de
    servicio ferroviaria, la pista de las salinas y el acceso al aeródromo.
  - Señal plena, débil (emisión al doble de tiempo) o sin contacto según la distancia al mejor
    emplazamiento en servicio.
- **Partes de las unidades**: cada convoy y equipo de recuperación en ruta da parte de SALIDA,
  PASO por nodo, POSICIÓN (cada 15, 30 o 60 min), RETRASO, INCIDENCIA y LLEGADA o FIN DE MISIÓN.
  - El mando solo sabe lo que le llega: último parte, posición, estado y ETA de cada unidad.
  - Sin enlace, los partes quedan retenidos y cada posición o retraso sustituye al anterior. Al
    recuperar la señal llega primero el parte de ENLACE con la situación actual y después los
    diferidos.
  - Sin noticias 90 min: alarma prioritaria; 180 min: inmediata, con incidencia SIN NOTICIAS en
    la última posición conocida.
- **Cola y operadores**: cada operador cursa un minuto de emisión por minuto, por precedencia;
  con más de 40 partes en cola se descartan los de posición más antiguos.
- **Avisos de amenaza**: RETAGUARDIA avisa a la unidad en contacto de la actividad hostil de su
  tramo y del siguiente; avisada, su probabilidad de contacto en esa ruta baja un 30 % (convoyes
  y equipos de recuperación). El aviso caduca al dejar la ruta.
- **Repetidores de campaña**: INSTALAR entrega el material y lo pone en la cola de la sección de
  transmisiones (8 a 12 h). Pueden caer, más con actividad hostil en las rutas que cubren
  (incidencia REPETIDOR FUERA DE SERVICIO), y se reparan en 4 a 6 h.
- **Órdenes**: INSTALAR REPETIDOR, PETICIÓN DE POSICIÓN (la unidad responde al recibirla; fuera de
  cobertura, sin acuse de recibo) y CADENCIA DE POSICIÓN.
- **Autorización RED DE RADIO DE TRÁNSITO** tras tres convoyes completados, con tres mejoras:
  TURNO DE OPERADORES DE RADIO (+1 operador, 2 niveles), EQUIPOS DE RADIO DE LARGO ALCANCE (+20 %
  de alcance, 2 niveles) y SECCIÓN DE TRANSMISIONES ADICIONAL.
- **Panel RED DE TRÁNSITO** (LOGÍSTICA, tras SALVAMENTO EN RUTA):
  - Unidades en ruta con contacto y señal, último parte, posición conocida, ETA con retraso y
    PEDIR POSICIÓN.
  - Tráfico de la red, operadores, cola, latencia, cobertura y huecos, y botón de cadencia.
  - Repetidores con estado, rutas que cubren, cobertura que aportan o aportarían, material e
    INSTALAR; resumen de campaña.
- **Plano**: capa RADIO con los anillos de alcance (discontinuos sin instalar o caídos) y marcas
  RPT. Niebla de guerra: convoyes y equipos sin enlace aparecen en su última posición conocida
  con «?».
- **Guardado**: emplazamientos, seguimientos con partes retenidos y avisos, cola, tráfico,
  cadencia y totales; entran en la huella.
- **Escenario del plano (0.0.36)** adaptado a la niebla de guerra: cada marca de convoy está en su
  posición real o, sin enlace, en su última posición conocida y marcada (123 marcas así en el
  flujo, sin fallos).
- **Contadores nuevos**: partes cursados, diferidos, avisos de amenaza, descartados, alarmas sin
  noticias, repetidores instalados y caídas.
- **Verificado en flujo real** (tres campañas de 4 días con la misma semilla, amenaza ×2, misma
  flota y doce órdenes permanentes; la red se autoriza sola en el minuto 151, tras tres convoyes):
  - RED BÁSICA (estaciones fijas, un operador, parte cada 30 min): cobertura 89 %, sin enlace el
    22 % del tiempo en ruta, 638 partes (17 diferidos), latencia media 7.6 min, 3 alarmas sin
    noticias y 49 avisos de amenaza.
  - RED REFORZADA (tres repetidores, tres operadores, largo alcance, parte cada 15 min):
    cobertura 100 %, sin enlace el 6 %, 966 partes (5 diferidos), latencia media 1.7 min, una
    alarma sin noticias, 38 avisos y 2 caídas de repetidor reparadas.
  - Ningún parte descartado por saturación; contadores iguales al estado y a las incidencias del
    plano; entregas a los puestos de 23.2 t frente a 22.9 t.
  - Gemela guardada con un convoy sin enlace y partes retenidos, idéntica hasta el final.
  - Coste: 9.4 µs y 57 B por ciclo; refresco completo del panel en 1.2 ms.

## 0.0.38: Salvamento en Ruta

- **Restos en ruta**: cuatro clases de catálogo, una por origen, que quedan en el punto exacto de
  la ruta con incidencia RESTOS EN RUTA en el plano (12 a la vez como mucho).
  - CARGA DISPERSA tras una emboscada: chatarra y repuestos más la mitad de la carga perdida
    (unidades enteras; combustible en décimas).
  - RESTOS CALCINADOS al despejar un corte por convoy calcinado, en el punto del corte.
  - VEHÍCULOS ABANDONADOS al despejar un corte por abandono o localizados por las patrullas de
    ruta (vías abiertas, no bloqueadas y con poca actividad hostil).
  - RESTOS EN LA TRAZA cuando el reconocimiento de una obra halla restos de vehículos.
  - Cada clase fija contenido (por el rendimiento de salvamento), trampa explosiva posible (por
    la amenaza del sector), vida de 36 a 168 h y saqueo por hora, más rápido con actividad hostil
    y nunca mientras un equipo carga.
- **Equipos de recuperación** (RECUPERACIÓN-n, 1 de dotación, hasta 4):
  - Marchan a 40 km/h por la ruta más rápida hasta los restos y esperan si un tramo se corta.
  - Cargan a 15 kg/min tras 20 min de preparación, hasta 1.2 t: primero carga de convoy, después
    repuestos, combustible y chatarra. Entregan en Base Central; lo que no cabe se pierde y se
    informa.
  - Trampa: la localizan (40 % de base, +30 min para desactivarla) o estalla: los restos pierden
    la mitad, bajas, repliegue sin carga y 12 h fuera de servicio.
  - Ataques cada 10 min según el riesgo de la ruta (×1.5 cargando): de regreso pierden el
    30–60 % de la carga; de ida se repliegan una de cada cuatro veces; detenidos 20–40 min e
    incidencia ATAQUE A RECUPERACIÓN.
- **Órdenes**: RECUPERAR (equipo libre, ruta transitable, llegada antes de que caduquen),
  REPLEGAR, DAR DE BAJA y POLÍTICA DE SALIDA: MANUAL, CARGA Y RESTOS MAYORES (carga de convoy o
  250 kg o más, con riesgo bajo) o TODO RESTO ACCESIBLE.
- **Autorización SALVAMENTO EN RUTA** tras dos emboscadas, con tres mejoras: EQUIPO DE
  RECUPERACIÓN ADICIONAL (+1 equipo, 2 niveles), GRÚA DE RECUPERACIÓN PESADA (+50 % de carga,
  2 niveles) y SECCIÓN DE DESACTIVACIÓN DE EXPLOSIVOS (+40 % de localización de trampas).
- **Panel SALVAMENTO EN RUTA** (LOGÍSTICA, tras el centro de convoyes):
  - Equipos con fase, destino o carga, avance y REPLEGAR; botón de política con su nota.
  - Restos con origen, situación, contenido, estado, itinerario, riesgo y trampa posible, barra
    de vida restante, RECUPERAR (con su motivo de bloqueo) y DAR DE BAJA.
  - Resumen de campaña y recuento por origen.
- **Plano**: capa SALVAMENTO con las marcas R (ámbar con carga de convoy) y RC (equipos fuera,
  color por fase), RECUPERAR RESTOS o REPLEGAR EQUIPO en la ficha y recuento en la ficha de ruta.
- **Guardado**: restos, equipos (tramos, carga, retenciones), política, totales, recuento por
  origen y punto de cada corte; entran en la huella.
- **Contadores nuevos**: restos registrados, salidas, kg recuperados y saqueados, trampas,
  desactivaciones y ataques a recuperación.
- **Verificado en flujo real** (tres campañas de 6 días con la misma semilla, amenaza ×2, misma
  flota y doce órdenes permanentes; el salvamento se autoriza solo en el minuto 487):
  - MANUAL (sin salidas): 25 restos, 2.8 t saqueadas, 20 perdidos.
  - AUTOMÁTICA (TODO RESTO ACCESIBLE y segundo equipo): 19 restos, 25 salidas, dos equipos
    fuera a la vez, 1.8 t recuperadas (1519 de chatarra, 38 de repuestos, 161 L de combustible),
    1.2 t saqueadas, 6 perdidos, una trampa desactivada y 42 ataques.
  - Chatarra a disposición de la industria: 1559 frente a 40 sin salidas, descontada la
    dotación del segundo equipo. Contadores iguales al estado y a las incidencias del plano.
  - Entregas a los puestos de 20 t frente a 21.3 t, sin más demanda desatendida.
  - Gemela guardada con un equipo en camino, idéntica hasta el final.
  - Coste: 9.0 µs y 34.1 B por tick; refresco completo del panel 0.01 ms.

## 0.0.37: Rutas secundarias y desbloqueo de vías

- **Vías secundarias**: cinco tramos más en el catálogo de rutas, intransitables hasta abrirlos
  con una obra: TRAVESÍA NORTE (DIN–DIE, 15 km), PASO DEL VIADUCTO (DF–HC, 20 km), CAMINO DE LAS
  GRAVERAS (BC–ZI, 36 km de pista), CARRETERA DEL EMBALSE (DIE–CE, 43 km) y PISTA DE LAS DUNAS
  (AD–ZI, 58 km de pista).
  - Sin abrir no cuentan en el tráfico ni en los recuentos, no se pueden cerrar y no las usan el
    planificador, los depósitos ni las distancias de sector.
  - Sus incidencias tiran de un generador propio: abrir una vía no cambia la secuencia de la
    red principal.
- **Estado efectivo de cada ruta**: abierta, firme (el afirmado lo sube una clase sin tocar el
  catálogo) y factor de puestos de control sobre el riesgo base. Velocidad, desgaste, riesgo de
  convoy y planificador usan el estado efectivo.
- **Catálogo de obras de vías** (13): APERTURA de cada vía secundaria; AFIRMADO de pistas y
  carreteras (pista → carretera → autovía); PUESTOS DE CONTROL (riesgo base ×0.60–0.65, exigen
  las secciones de escolta).
  - Cada obra lleva material, horas de reconocimiento y de obra, obra previa y autorización.
  - El cargador rechaza aperturas de rutas principales o duplicadas, afirmados de autovía,
    obras duplicadas, obras previas desconocidas o en ciclo y vías secundarias sin apertura.
- **Órdenes**:
  - ORDENAR entrega el material al instante y pone la obra al final de la cola (6 como mucho).
  - CANCELAR devuelve todo si no ha empezado y la mitad si ya empezó; lo que no cabe en Base
    Central se pierde y se informa.
  - PRIORIZAR pasa la obra al primer puesto de la cola.
- **Ejecución**:
  - Trabajan las secciones de zapadores que no despejan bloqueos (el despeje va primero), una por
    obra y por orden de cola. Ritmo de día 100 %, alba y anochecer 80 %, noche 50 %.
  - Retenciones: sin sección, repliegue tras un ataque, ruta cortada por un bloqueo propio.
  - El reconocimiento puede hallar un obstáculo (firme hundido, puente dañado, restos de
    vehículos, campo de minas) que alarga la obra un 15–30 %.
  - Cada 10 min puede haber un ataque según el riesgo y la actividad de la ruta: retroceso de
    30–90 min, repliegue de 60 min, actividad hostil +0.2 e incidencia ATAQUE A OBRA en el plano.
  - Al terminar, informe con los tiempos a los puestos antes y después y los puntos únicos de
    fallo de la red; parte cada 6 h.
- **Planificación por supuesto**: el planificador mide una obra sin ejecutarla (tiempos a los
  puestos, riesgo, conexión). Análisis de redundancia: rutas cuyo corte aislaría a un puesto hoy
  conectado. La red principal entera no tiene ninguna; aparecen con bloqueos y cierres.
- **Autorización OBRAS DE VÍAS** tras 3 despejes de zapadores, con dos mejoras: SECCIÓN DE
  ZAPADORES ADICIONAL (+1 sección, 2 niveles) y MAQUINARIA DE OBRA PESADA (+25 % de ritmo,
  2 niveles).
- **Panel OBRAS DE VÍAS** (LOGÍSTICA, tras el mapa táctico de rutas):
  - Cola, reparto de secciones entre despeje, obra y libres; puntos únicos de fallo.
  - Catálogo con clase, ruta, efecto, coste, plazo, estado o motivo de bloqueo, barra de avance
    e impacto calculado: tiempos a los puestos y puntos cubiertos, o riesgo antes y después.
  - ORDENAR, ▲ PRIORIDAD y CANCELAR.
- **Plano y control de rutas**: vía sin abrir en punteado tenue, obra en curso con rombo ámbar y
  su avance, ORDENAR o PRIORIZAR OBRA en la ficha de la ruta; el control de rutas marca las vías
  secundarias y los atajos por sector.
- **Guardado**: cola, avance, hallazgos, retenciones, totales y estado efectivo de las rutas;
  entran en la huella.
- **Contadores nuevos**: obras terminadas, vías abiertas, ataques a obras y hallazgos.
- **Verificado en flujo real** (dos campañas de 6 días con la misma semilla, flota y doce
  órdenes permanentes; la columna CON OBRAS rellena la cola cada 3 h por prioridad y compra las
  dos mejoras):
  - CON OBRAS: 8 obras terminadas (las 5 aperturas y 3 afirmados), 2 secciones de zapadores,
    15 ataques (12.9 h de trabajo perdido), 4 obstáculos en reconocimiento. Contadores iguales al
    estado y a las incidencias del plano.
  - La carretera del embalse baja el tiempo nominal a CE de 1 h 22 min a 1 h 15 min; ningún
    puesto empeora.
  - 1819 minutos-convoy por vías secundarias (ninguno sin obras).
  - Las obras pagan gasóleo del depósito que despacha las cisternas: entregas de 27.1 t frente
    a 28.5 t sin obras, misma demanda desatendida.
  - Gemela guardada a mitad de obra, idéntica hasta el final.
  - Coste: 8.8 µs y 47.8 B por tick; refresco completo del panel 0.4 ms.

## 0.0.36: Interfaz visual de mapa logístico

- **Pestaña MAPA** (F4, tras LOGÍSTICA; se abre con el centro de control de rutas). Las pestañas
  pasan a F1–F7: MANDO, INDUSTRIA, LOGÍSTICA, MAPA, FRENTE, DOCTRINA, ARCHIVO.
- **Geometría del plano** (C# puro, sin azar):
  - Cada convoy en marcha se sitúa sobre su tramo, a la fracción recorrida, con rumbo hacia el
    nodo siguiente. Mientras carga está en su origen; mientras descarga, en el puesto.
  - Cada vuelo se sitúa sobre la recta Base Central–puesto según los km que le quedan, de ida y
    de vuelta, y sobre el puesto mientras opera.
  - Los sucesos de red se sitúan en un punto determinista del trazado (entre el 20 y el 80 %)
    sin consumir el generador de la partida: la evolución no cambia.
- **Incidencias situadas**: cada suceso queda anotado en el plano con hora, punto, ruta o nodo,
  texto seco y precedencia.
  - AVISTAMIENTO, BLOQUEO y FIRME DAÑADO en su punto de la ruta.
  - EMBOSCADA (inmediato) y AVERÍA (prioridad) en la posición del convoy, con su desenlace
    (rechazado por la escolta, pérdidas, vehículo inutilizado, horas de reparación).
  - IMPACTO ANTIAÉREO, DERRIBO (flash) y CARGA DISPERSA sobre el puesto.
  - PUESTO AISLADO (inmediato) en el nodo al perder la ruta terrestre.
  - El avistamiento que acompaña a una emboscada no se duplica.
  - Permanecen 24 h, 64 como mucho; los totales por clase son de campaña.
- **Plano de operaciones**:
  - Escala uniforme con norte arriba y barra de 10 km.
  - Rutas por banda de riesgo: gruesa en el itinerario elegido, discontinua con firme dañado o
    cerrada por el mando, aspa roja si está bloqueada. Halo rojo según la actividad hostil;
    grosor según el tráfico.
  - Anillo de autonomía de cada puesto sobre 3 días (ámbar bajo 1.5, rojo bajo 0.75) o AISLADO.
  - Convoyes con rumbo (ámbar de regreso, gris detenido, rojo en contacto); vuelos con su recta;
    incidencias que se desvanecen con la edad; sombra nocturna.
  - Capas conmutables: convoyes, puente aéreo, amenaza e incidencias, sostenimiento.
- **Ficha y órdenes desde el plano**: clic en un nodo, ruta, convoy, vuelo o incidencia.
  - Puesto: autonomía y artículo que la limita, existencias, situación por tierra y por aire;
    CONVOY DE PALÉS, CONVOY DE COMBUSTIBLE, ATERRIZAJE y LANZAMIENTO con su motivo de bloqueo.
  - Ruta: firme, situación, riesgo, actividad hostil, tráfico e incidencias de 24 h; CERRAR o
    REABRIR RUTA y PRIORIZAR DESPEJE.
  - Convoy y vuelo: fase, carga, riesgo y situación; incidencia: texto, ruta o nodo y tiempo
    hasta retirarse.
- **Situación general**: convoyes en marcha y detenidos, vuelos, puestos en reserva crítica o
  bajo mínimos, rutas cortadas, puestos aislados e incidencias en 24 h; lista de las 12 más
  recientes y leyenda.
- **Órdenes permanentes**: con el destino sin ruta terrestre, la orden queda en espera sin
  componer carga ni planificar de nuevo en cada reintento. Asignación con dos puestos aislados:
  de 110 a 6.3 B por tick.
- **Guardado**: incidencias, numeración y totales por clase; entran en la huella.
- **Contador nuevo**: incidencias situadas.
- **Verificado en flujo real** (5 días, órdenes permanentes a los seis puestos, cisterna y
  helicóptero de carga, amenaza en ruta ×2 y fuego antiaéreo ×3, corte de PN y ZI a las 84 h,
  plano refrescado cada 5 min):
  - 1577 posiciones de convoy en marcha sobre su tramo y 18 de vuelo sobre su recta, con desvío
    máximo inferior a 1E-14 km; hasta 3 convoyes, 1 vuelo y 37 incidencias a la vez.
  - 129 incidencias situadas (73 avistamientos, 33 emboscadas, 9 averías, 8 bloqueos, 3 firmes
    dañados, 3 puestos aislados), todas sobre su ruta o su nodo. Totales por clase iguales a los
    contadores de la simulación.
  - Ficha de los 10 nodos, 17 rutas, convoyes e incidencias sin fallos; PN y ZI AISLADOS y los
    otros cuatro puestos sostenidos entre 3.5 y 5 días.
  - Misma huella que una columna de control sin plano: el refresco no altera la partida.
  - Gemela guardada con un convoy en ruta, idéntica hasta el final y con el mismo plano.
  - Coste: refresco del plano 0.2 ms; simulación 8.5 µs y 6.3 B por tick.

## 0.0.35: Desgaste y reparación de flota en taller

- **Efectos del desgaste del chasis** en todo el parque:
  - La marcha baja hasta un 25 % y el consumo sube hasta un 30 % con el chasis gastado; la
    autonomía cuenta el consumo real. El convoy marcha al paso de su vehículo más lento.
  - Pasado su intervalo de revisión (kilómetros desde la última), la unidad queda FUERA DE
    REVISIÓN: desgaste ×1.5 y probabilidad de avería ×1.5.
- **Catálogo de vehículos**: cada tipo declara horas de foso de la revisión, horas para reparar
  el chasis entero y material de reparación, escalado por el daño. Camión 6×6: revisión de 3 h;
  chasis entero en 16 h con 24 repuestos y 250 kg de chatarra.
- **Taller del parque móvil**: la unidad enviada queda EN TALLER y no sale.
  - El trabajo une reparación del chasis y revisión: la revisión entra si está vencida o, por
    orden, como revisión anticipada.
  - Cada foso repara un vehículo a la vez; hasta 12 trabajos en cola.
  - El material se paga al pasar al foso. Sin material, el trabajo espera con un aviso PRIORIDAD
    único y el foso pasa al siguiente.
  - El chasis se recupera minuto a minuto. La revisión deja el intervalo a cero.
- **Cola y retirada**: PRIORIDAD adelanta un trabajo al primer puesto de la cola. RETIRAR devuelve
  la unidad sin coste si espera en cola; desde el foso conserva el chasis ya recuperado y pierde
  el material consumido.
- **Política automática**: SOLO POR ORDEN o reparación por debajo del 40, 60 u 80 % de chasis
  (siempre fuera de servicio), más revisiones vencidas automáticas.
  - Evalúa cada 5 min por peor chasis.
  - Nunca retira la última unidad lista de su tipo, salvo que esté fuera de servicio.
- **Obras**:
  - FOSO DE REPARACIÓN ADICIONAL: +1 foso, 2 niveles.
  - UTILLAJE DE TALLER: +25 % de ritmo por nivel, 2 niveles.
  - Ambas se desbloquean con el centro de control de rutas.
- **Partes** del TALLER DEL PARQUE:
  - Entrada con motivo, trabajo, material y horas de foso.
  - Paso al foso tras espera y salida con el chasis recuperado.
  - Cada 12 h, PARTE DEL TALLER DEL PARQUE, con prioridad si hay unidades fuera de servicio o
    trabajos sin material.
- **Negativas razonadas**: sin autorizar, unidad fuera del parque o destacada, nada que hacer,
  cola llena, ya en el taller.
- **Guardado**: trabajos con avance y espera, fosos, ritmo, política, material consumido,
  totales y kilometraje de la última revisión. Entran en la huella; al cargar se descartan los
  trabajos sin unidad y vuelve al parque la unidad en taller sin trabajo.
- **Contadores nuevos**: trabajos, reparaciones, revisiones y chasis recuperado.
- **Interfaz**:
  - Panel TALLER DEL PARQUE MÓVIL en LOGÍSTICA, tras el parque: estado, fosos, ritmo y botones
    de política.
  - Trabajos con barra de avance, espera, material, PRIORIDAD y RETIRAR.
  - Unidades del parque por peor chasis, con barras de chasis y de intervalo de revisión, efectos
    del desgaste en marcha y consumo, y AL TALLER con horas y material o el motivo del bloqueo.
  - Línea TALLER en el tablero.
- **Verificado en flujo real** (10 días, misma semilla, misma flota de 5 unidades, firmes
  degradados con desgaste ×4, doce órdenes permanentes):
  - Sin taller, el parque cierra con chasis medio del 38 %, el peor camión al 17 %, 71 h-unidad
    fuera de servicio y una unidad fuera de revisión.
  - Con reparación automática bajo el 60 % y revisiones vencidas, cierra al 75 %, sin horas
    fuera de servicio.
  - Riesgo medio de avería por 100 km: 23.9 % sin taller frente a 17.1 % con taller.
  - Entregas: 116.2 t con taller frente a 114.2 t sin él; autonomía mínima al cierre de 3 días
    frente a 2.7.
  - El taller hizo 4 entradas automáticas (4 reparaciones, 1 revisión): 159 puntos de chasis en
    23 h 52 min de foso, con 307 kg de chatarra, 35 repuestos, 4 rodamientos y 2 kits de filtros.
  - Gemela guardada con un camión en el foso al 20 %, idéntica hasta el final.
  - Coste: 8.5 µs y 5.9 B por tick.

## 0.0.34: Puentes aéreos y lanzamiento de suministros

- **Puente aéreo**: el helicóptero de carga (autorización de flota aérea, 72 h de montaje en el
  parque) vuela desde Base Central en línea recta a los puestos avanzados, sin depender de la red
  viaria. Llega a los puestos aislados por tierra.
  - Un helicóptero por vuelo y hasta 4 vuelos a la vez. Fases: carga, vuelo de ida, sobre el
    puesto y regreso, con consumo de gasóleo según la carga y desgaste del chasis.
  - Carga según necesidad: posición a posición, al artículo del puesto con menos días cubiertos
    (contando lo que va por tierra y por aire) hasta 3 días de consumo. Palés enteros o cajas
    sueltas; gasóleo en bidones sin bajar la reserva de 1000 L de Base Central.
- **Zonas de toma** (catálogo de sectores): HC y AD con helipuerto, PN y DF con zona de toma
  improvisada (descarga ×1.5 más lenta y más expuesta), ZI y CE sin zona de toma.
  - **Aterrizaje**: descarga en el depósito del puesto; los palés vacíos y lo que no cabe vuelven
    a Base Central.
- **Lanzamiento de suministros**, con la autorización LANZAMIENTO DE SUMINISTROS (tras 3 vuelos
  del puente aéreo): pasada de 3 min sin aterrizar, a la mitad de exposición.
  - Gasta un equipo de lanzamiento por posición. El Alto Mando entrega 24 y repone uno cada 3 h.
  - Cada posición cae en la zona con la precisión del puesto; de noche, el doble de dispersión, y
    bajo fuego, un 25 % menos. Lo disperso se pierde.
- **Fuego antiaéreo** por puesto, escalado por el riesgo general y la estadística FUEGO
  ANTIAÉREO: más en zona improvisada, la mitad al lanzar, menos de noche y en el crepúsculo.
  - Un impacto daña el chasis (8–30 %, menos el blindaje). Un aterrizaje bajo fuego se aborta y
    la carga regresa; un lanzamiento mantiene la pasada.
  - En un 10 % de los impactos, el helicóptero es derribado: baja del parque, carga perdida y
    parte FLASH.
- **Puente automático**: SOLO POR ORDEN, PUESTOS AISLADOS (aislados por tierra con menos de 1.5
  días cubiertos) o AISLADOS Y EN RESERVA CRÍTICA (además, menos de 1 día sin convoy en camino).
  Aterriza si hay zona de toma y lanza si no; un puesto que no puede atenderse queda en espera
  con el motivo, avisado una vez.
- **Negativas razonadas**: sin zona de toma, lanzamiento sin autorizar, sin equipos, sin
  helicóptero listo, sin alcance, puesto cubierto o sin existencias.
- **Convoyes terrestres**: el reparto de vehículos separa la flota aérea; los convoyes nunca
  cargan helicópteros.
- **Guardado**: vuelos en curso con su fase, carga y daños, política, equipos y totales. Entran
  en la huella; al cargar se descartan vuelos sin helicóptero y se liberan asignaciones huérfanas.
- **Contadores nuevos**: vuelos, kilos entregados, posiciones lanzadas y dispersas, impactos,
  aterrizajes abortados, derribos y gasóleo en vuelo.
- **Interfaz**:
  - Panel PUENTE AÉREO Y LANZAMIENTO DE SUMINISTROS en LOGÍSTICA: helicópteros con situación,
    depósito y chasis; equipos de lanzamiento y política automática.
  - Por puesto: zona de toma, distancia y minutos de vuelo, situación por tierra, fuego antiaéreo
    y precisión del momento, autonomía, carga del próximo vuelo, ATERRIZAJE y LANZAMIENTO o el
    motivo del bloqueo.
  - Vuelos en curso con fase, barra de avance, carga y fuego recibido. Línea PUENTE AÉREO en el
    tablero.
- **Verificado en flujo real** (7 días, misma semilla; a las 48 h se cierran las siete rutas de
  PN y ZI): sin puente aéreo, PN y ZI acumulan 1464 y 1948 unidades de consumo sin atender y
  cierran agotados. Con la política de puestos aislados, el helicóptero (alta en el minuto 4321)
  hace 9 vuelos automáticos: 4 aterrizajes en PN y 5 lanzamientos en ZI tras la autorización,
  11.6 t entregadas, 8 de 27 posiciones lanzadas dispersas. Demanda desatendida: 41 en PN y 827
  en ZI, con 2 días de autonomía al cierre. Gemela guardada con un vuelo en el aire, idéntica hasta
  el final. Coste: 5.9 µs y 1.3 B por tick.

## 0.0.33: Órdenes de rutas automáticas y condicionales

- **Sostenimiento de los puestos avanzados**: cada puesto consume a diario cajas de munición,
  gasóleo y repuestos según su sector (PN 48 cajas 7.62MM, 16 de 9MM, 300 L y 2 lotes; CE 72
  de 7.62MM, 24 de 12.7MM, 8 de mortero, 480 L y 4 lotes).
  - El Alto Mando entrega los puestos con 3 días de consumo. A partir de ahí, se sostienen
    por convoy.
  - Aviso PRIORITARIO por debajo de 1 día de autonomía y al agotar un artículo; parte de
    reposición al recuperar 1.5 días. Parte de sostenimiento cada 12 h.
  - La estadística CONSUMO DE LOS PUESTOS escala el consumo. El catálogo rechaza artículos
    repetidos, nulos o no almacenables.
- **Órdenes permanentes de ruta**, con la autorización ÓRDENES PERMANENTES (tras 15 convoyes
  cumplidos): hasta 12 órdenes origen → destino con carga PALÉS o CISTERNA.
  - **Disparo por umbral**: sale cuando el llenado del destino, contando la carga en camino,
    baja del mínimo (10–90 %).
  - **Disparo por intervalo**: un servicio cada 1 a 48 h. Si el destino está lleno, el servicio
    se omite.
  - **Condiciones**: riesgo máximo de ida y vuelta, convoyes en marcha (1–3), solo de día, con
    escolta y reserva de gasóleo del origen (1000 L por defecto en Base Central).
  - **Prioridad**: el orden de la lista decide qué orden toma primero unidades y carga.
- **Carga según necesidad**: hacia un puesto, la orden lleva solo los calibres que consume y en
  la proporción que le falta, más repuestos sueltos hasta 7 días de consumo.
  - Menos de 1 día de repuestos dispara la orden aunque los palés estén sobre el mínimo.
  - Si solo hacen falta repuestos, sale el vehículo más pequeño que los carga.
- **Espera y escalado**: una orden que no puede salir queda EN ESPERA con el motivo (sin unidades,
  sin existencias, riesgo, noche, depósito cerrado, sin hueco) y reintenta a los 10 min. Cada
  episodio cuenta una vez; a las 6 h en espera da aviso PRIORITARIO de escalado.
- **Guardado**: órdenes con su espera, plazo y registro, y el sostenimiento de cada puesto.
  Entran en la huella de la partida.
- **Contadores nuevos**: cajas y gasóleo consumidos por los puestos, demanda no atendida y
  convoyes despachados y esperas de las órdenes.
- **Interfaz**:
  - Panel SOSTENIMIENTO Y ÓRDENES PERMANENTES en LOGÍSTICA: autonomía con barra por puesto,
    artículo que la limita, consumo diario, demanda no atendida y órdenes que lo sirven.
  - Por orden: SUSPENDER/REANUDAR, prioridad ▲/▼, ANULAR, disparo y mínimo o intervalo, barra
    de llenado con la marca del mínimo, RIESGO, EN MARCHA, SOLO DE DÍA, CON ESCOLTA, RESERVA,
    motivo de la espera y registro.
  - Fila NUEVA ORDEN con origen, destino, carga y disparo. Línea de sostenimiento en el tablero.
- **Verificado en flujo real** (4 días, misma semilla y flota): 12 órdenes permanentes sostienen
  los seis puestos con 40 convoyes, sin demanda no atendida y con 3.3 días de autonomía mínima al
  cierre. Un plan fijo de 72 convoyes deja 497 unidades de consumo sin atender (cajas, litros y
  lotes), 1 día con consumo desatendido y 5952 cajas de calibres que el puesto no consume.
  Coste: 6.4 µs y 12.9 B por tick.

## 0.0.32: Depósitos avanzados y nodos de transbordo

- **Tres depósitos avanzados** en los nudos de la red viaria, con la autorización DEPÓSITOS
  AVANZADOS (tras 10 convoyes despachados):
  - NORTE (DIN): sirve a PN y DF; guarnición 4, surtidor 15 L/min; 700 chatarra y 50 repuestos,
    18 h de obra.
  - ESTE (DIE): sirve a HC, DF y ZI; guarnición 6, surtidor 20 L/min; 24 h.
  - SUR (DIS): sirve a AD y ZI; guarnición 4, surtidor 15 L/min; 20 h.
  - Cada uno tiene existencias propias (hasta 72–96 palés por tipo y 6000–8000 L de gasóleo) y
    da parte de radio al quedar operativo.
- **Convoyes entre nudos**: un convoy sale de Base Central o de un depósito operativo y va a un
  puesto avanzado o a un depósito.
  - **Tronco de transbordo** (Base Central → depósito): la carga se almacena tal cual y, a la
    vuelta, el tronco recoge los palés vacíos que el depósito ha acumulado.
  - **Convoy corto** (depósito → puesto): sale solo con las existencias y los vehículos del
    depósito y regresa a él con los palés vacíos.
  - **Destacar y replegar**: traslado sin carga de una unidad lista a la guarnición del depósito
    o de vuelta a Base Central, sin superar la guarnición.
- **Guarnición destacada**: repostan con el surtidor y el gasóleo del depósito y las escoltas
  remunicionan de sus cajas. Aviso PRIORITARIO de depósito sin gasóleo o sin munición, con parte
  de reanudación. Parte de depósitos avanzados cada 6 h.
- **Guardado**: obra, existencias, registro, parque de cada unidad y convoyes con origen y
  destino. Las partidas anteriores cargan sus convoyes con origen Base Central.
- **Contadores nuevos**: obras terminadas, gasóleo repostado, carga recibida y expedida, unidades
  destacadas y replegadas.
- **Interfaz**:
  - Panel DEPÓSITOS AVANZADOS en LOGÍSTICA: obra con coste, plazo y barra; existencias,
    guarnición y registro.
  - Órdenes ABASTECER DESDE BC (PALÉS, CISTERNA), DESTACAR y REPLEGAR por clase (CARGA, CISTERNA,
    ESCOLTA) y PALÉS / CISTERNA a cada puesto servido, con itinerario, riesgo y motivo de bloqueo.
  - Los convoyes muestran su origen («CONVOY 12 · DIN › PN», TRASLADO A DIN) y el parque móvil la
    unidad destacada («LISTO EN DIN»). Línea de depósitos en el tablero del puesto de mando.
- **Verificado en flujo real**: con la misma semilla y la misma flota, los convoyes cortos desde
  DIN llegan a PN y DF con 17.6 min de marcha media frente a 36.5 min del suministro directo, y
  pierden 2.8 t en ruta frente a 4.7 t.

## 0.0.31: Escoltas armadas para convoyes

- **Vehículo de escolta (ESC)** nuevo en el parque móvil: todoterreno armado sin carga, 80 km/h,
  blindaje 25 %, potencia de fuego 1.0 y dotación de 8 cajas de 7.62 mm.
  - Alta de 10 h con la autorización SECCIONES DE ESCOLTA, que llega tras 3 emboscadas sufridas.
  - El camión blindado (BLD) lleva también armamento: potencia 0.6 y 4 cajas.
- **Dotación de munición real**:
  - En el parque, cada escolta carga 2 cajas por minuto de las existencias de Base Central.
  - Aviso PRIORITARIO si faltan cajas, y parte de reanudación cuando vuelven.
  - Un vehículo de escolta no sale con menos de la mitad de su dotación.
- **Combate de escolta**:
  - La potencia de fuego del convoy disuade hasta un 30 % de los contactos.
  - Cada emboscada tiene una intensidad según la amenaza del sector y la actividad del tramo.
  - **Rechazada** si la potencia la iguala: sin pérdida de carga, la mitad de detención y de
    daños, sin vehículos calcinados en la vía.
  - **Contenida** si no la iguala: pérdida, daños y corte de vía solo en la parte no detenida.
  - Cada combate gasta cajas de la dotación según la intensidad. La escolta que se queda sin
    munición lo comunica y deja de escoltar hasta remunicionar.
- **Política de escolta automática** del centro de convoyes, guardada con la partida:
  - NUNCA, CON RIESGO ALTO (ida y vuelta ≥ 25 %, por defecto) o SIEMPRE, con 1 a 3 escoltas por
    convoy.
  - Las órdenes PALÉS, CISTERNA y MANIFIESTO agregan las escoltas listas, de más a menos
    potencia.
  - Aviso si el convoy sale sin escolta o con escolta incompleta.
- **Guardado**: dotación por unidad, política, combates rechazados y contenidos, y cajas
  gastadas (por convoy y por artículo) se guardan con la partida. La gemela cargada es idéntica.
- **Contadores nuevos**: cajas cargadas, cajas gastadas, ataques rechazados y contenidos.
- **Modificador nuevo**: «POTENCIA DE FUEGO DE ESCOLTA».
- **Interfaz**:
  - CENTRO DE CONVOYES: escoltas listas con dotación y potencia; línea POLÍTICA DE ESCOLTA con
    NUNCA / RIESGO ALTO / SIEMPRE y −1/+1 ESCOLTA.
  - Cada puesto indica si su próximo convoy sale con escolta (en verde) o si falta escolta.
  - Por convoy: escoltas con sus cajas. Balance de campaña de combates de escolta y munición
    gastada.
  - PARQUE MÓVIL: línea de dotación con barra (roja por debajo de la mitad) y situación
    REMUNICIONANDO.
- **Verificado en flujo real**: con la misma semilla, la columna escoltada pierde unos 10 kg de
  carga por convoy frente a 44 kg de la columna sin escolta, y sufre un 37 % menos de
  emboscadas por kilómetro.

## 0.0.30: Riesgo en ruta

- **Emboscadas de infectados** en cada tramo según su riesgo de catálogo, la fase del día, la
  actividad hostil y el estado del firme. El riesgo de un tránsito se reparte por kilómetro.
  - El convoy emboscado se detiene de 10 a 40 min para reagrupar.
  - Sus vehículos sufren daño de chasis según su blindaje.
  - La actividad hostil del tramo sube.
  - Parte de radio INMEDIATO: «CONTACTO: CONVOY 3 EMBOSCADO EN … SIN ESCOLTA. PERDIDOS: …».
- **Pérdida parcial de carga sin escolta**: cada línea de lo que viaja, a la ida o a la vuelta,
  pierde entre el 10 y el 35 %, menos el blindaje del convoy. Los bidones se pierden con su
  gasóleo. La masa, el reparto por vehículo y el consumo siguen a la carga que queda.
- **Escolta**: un vehículo blindado en el convoy (camión BLD) rechaza el ataque sin pérdida de
  carga, con la mitad de detención y de daños. Las escoltas armadas dedicadas llegan en la
  0.0.31.
- **Vía cortada por vehículos calcinados**: un 15 % de las emboscadas sin escolta bloquean el
  tramo de 3 a 6 h de zapadores. Los convoyes siguientes reitineran.
- **Averías mecánicas** por vehículo, según el firme (pista el doble que carretera, autovía la
  mitad), el desgaste del chasis y la carga.
  - Reparación en ruta de 20 a 60 min.
  - Con 2 lotes de repuestos en la carga, se consumen y la reparación tarda la mitad.
  - Una de cada diez es grave: chasis −15 % y el convoy sigue a remolque a media marcha.
- **Conservación verificada**: lo cargado es lo entregado, más lo perdido, más los repuestos
  gastados.
- **Guardado**: detenciones, incidencias y pérdidas por convoy y de campaña se guardan con la
  partida. El azar de ruta tiene flujo propio, así que la gemela cargada es idéntica.
- **Contadores nuevos**: emboscadas, averías y kg perdidos.
- **Modificador nuevo**: «AVERÍAS EN RUTA». El desgaste de flota ya afecta al chasis en marcha.
- **Interfaz** del CENTRO DE CONVOYES:
  - Por puesto: riesgo de contacto de ida y vuelta según la fase del día, con ESCOLTA
    RECOMENDADA por encima del 25 %.
  - Blindado listo para escoltar, o aviso de que los convoyes salen sin escolta.
  - Por convoy: escolta, riesgo restante, detención por contacto (en rojo) o por reparación, e
    incidencias del viaje.
  - Resumen de campaña: emboscadas, rechazadas, averías, carga perdida y repuestos gastados.
  - El manifiesto indica si el reparto lleva escolta.
- **Correcciones**: «1 PALÉ 7.62MM» y «1 CAJA 9MM» en singular en los textos de carga.

## 0.0.29: Capacidad y peso de carga

- **Embalajes de convoy** (nuevo catálogo `cargo.json`): cada artículo transportable viaja con su
  embalaje.
  - Palé cargado: 1 por posición, 2 min por palé con carretilla.
  - Cajas sueltas: 20 por posición (el palé lleva 24), 15 s por caja estibada a mano.
  - Repuestos: 50 lotes por posición.
  - Gasóleo: a granel en cisterna o, sin ella, en bidones de 20 L en carga general: 600 L por
    posición y 0.2 kg de tara por litro.
  - Lo que no tiene embalaje (chatarra, cartuchos sueltos, componentes) no viaja en convoy.
- **Límite de peso y de posiciones por vehículo**: cada posición lleva un solo artículo, y cada
  vehículo admite lo que permitan sus posiciones libres y su carga útil restante, con la tara.
  Los líquidos llenan primero las cisternas y el resto va en bidones.
- **Motivo exacto cuando la carga no cabe**: «CARGA ÚTIL AGOTADA: NO CABEN 8 PALÉS 7.62MM»,
  «POSICIONES DE CARGA AGOTADAS», «SIN VEHÍCULO ADECUADO».
- **Carga y descarga** en paralelo por vehículo: manda el más lento.
- **Masa de regreso**: tras descargar, cada vehículo vuelve con los palés vacíos, los bidones
  vacíos y lo no entregado. Esa masa fija su consumo de vuelta.
- **Manifiesto de carga** del mando: hasta 8 líneas con cualquier mezcla de calibres en palés o
  cajas sueltas, repuestos y combustible. Se guarda con la partida.
  - La orden MANIFIESTO a un puesto exige existencias de todas las líneas.
  - Compone con la flota lista el menor vehículo que lo lleva todo. Si no basta uno, usa
    cisternas y camiones de más a menos posiciones, sin vehículos sobrantes.
  - El manifiesto queda como plantilla para el siguiente convoy.
- **Entrega mixta en el puesto avanzado**:
  - Los palés se despaletizan.
  - Las cajas sueltas y los repuestos van al depósito por unidades enteras.
  - El combustible se trasiega.
  - Los depósitos de puesto admiten repuestos (cuatro veces la capacidad de Base Central).
- **Contadores nuevos**: repuestos entregados y masa entregada.
- **Rechazos nuevos**: «ARTÍCULO NO TRANSPORTABLE EN CONVOY» y «MANIFIESTO COMPLETO».
- **Interfaz**: panel MANIFIESTO DE CARGA dentro del CENTRO DE CONVOYES.
  - Totales del manifiesto: líneas, masa, posiciones y minutos de carga.
  - Una fila por artículo con existencias: −/+ por paso de embalaje y TODO.
  - Encaje en la flota lista o el motivo por el que no sale.
  - Reparto por vehículo con barras de carga útil y de posiciones.
  - Orden MANIFIESTO por puesto avanzado.

## 0.0.28: Despacho de convoyes en tiempo real

- **CENTRO DE CONVOYES**: entra en servicio con el centro de control de rutas y la dotación del
  parque móvil. Despacha convoyes de Base Central al puesto avanzado de cualquier sector y los
  mueve minuto a minuto: carga, marcha, descarga y regreso.
- **Depósito en cada puesto avanzado** (Puente Norte, Depósito Ferroviario, Hospital Central,
  Zona Industrial, Aeródromo y Contención Este): recibe las cajas despaletizadas y el
  combustible. Su capacidad es ocho veces la de Base Central para suministros y diez veces
  para combustible.
- **Carga**: cada palé ocupa una posición y su masa en un vehículo de carga general. El
  gasóleo solo viaja en cisterna. La formación dura 10 min, más 2 min por palé del vehículo más
  cargado o el trasiego de las cisternas a 100 L/min.
- **Marcha tramo a tramo** por el itinerario del centro de control de rutas, a la velocidad
  del vehículo más lento según el firme y el estado de cada tramo.
  - En cada nodo comprueba el tramo siguiente; si está cortado o cerrado, cambia de itinerario.
  - Si se corta el tramo que recorre, se detiene hasta que los zapadores lo despejan.
  - Sin ruta transitable queda retenido y reintenta en cuanto cambia la red.
- **Consumo real de gasóleo** por vehículo: km × consumo del tipo × (70 % en vacío + 30 % según
  la carga). Sale del depósito de cada unidad. El vehículo que se queda sin combustible sigue a
  remolque y el convoy marcha a la mitad. Cada kilómetro desgasta el chasis según el firme.
- **Entrega automática**: el puesto despaletiza los palés completos que caben en su depósito y
  recibe el combustible. El convoy regresa con los palés vacíos y con lo que no cupo, que vuelve
  al muelle. Al llegar a Base Central las unidades vuelven al parque para repostar.
- **Órdenes**: despacho con unidades y carga a elección; orden rápida PALÉS, que compone el
  convoy con los camiones y camionetas listos (de más a menos posiciones) y reparte los palés
  del muelle por turno entre los calibres; orden rápida CISTERNA, que nunca deja el depósito por
  debajo de la reserva del parque. La carga de las órdenes rápidas es ajustable: palés por
  convoy y litros por cisterna.
- **Rechazos** con motivo: centro sin constituir, sin vehículos listos, unidad no lista o
  aérea, sin carga, existencias insuficientes, la carga no cabe, sin ruta terrestre, autonomía
  insuficiente para ida y vuelta con margen, demasiados convoyes en marcha (máximo 12).
- **Radio del CENTRO DE CONVOYES**: formación, salida con itinerario y llegada estimada, cambio
  de itinerario, detención y reanudación, unidad sin combustible, llegada, descarga y regreso.
- **Interfaz** (pestaña LOGÍSTICA, panel CENTRO DE CONVOYES):
  - convoyes en servicio por fase;
  - carga de la orden rápida, ajustable;
  - palés en muelle y próximo convoy compuesto;
  - gasóleo disponible sobre la reserva;
  - cada puesto avanzado con su itinerario, depósito, convoyes en camino y las órdenes PALÉS y
    CISTERNA, o el motivo del bloqueo;
  - cada convoy con fase, tramo, llegada estimada, barra de avance, unidades, carga y recorrido;
  - línea de convoyes en el tablero del Puesto de Mando.
- Las partidas guardadas conservan los convoyes en marcha con su posición exacta en el tramo.

## 0.0.27: Flota vehicular

- **PARQUE MÓVIL**: se constituye con el centro de control de rutas y recibe una sola vez la
  dotación inicial con los depósitos llenos: dos CAMIONETA 4X4 (LIG-01, LIG-02) y un CAMIÓN
  6X6 (TTE-01). Cada unidad lleva indicativo propio del tipo y nunca se reutiliza.
- **Cinco tipos de vehículo**, cada uno con su código: CAMIONETA 4X4 (LIG), CAMIÓN 6X6 (TTE),
  CAMIÓN BLINDADO (BLD), CISTERNA DE COMBUSTIBLE (CIS) y HELICÓPTERO DE CARGA (HEL).
  - LIG y TTE se pueden dar de alta desde el principio.
  - Cisterna: con la refinería de diésel.
  - Camiones blindados: nueva autorización tras 5 bloqueos de ruta.
  - Helicóptero de carga: nueva autorización tras los blindados y 250 palés expedidos.
- **Ficha de cada unidad**: situación (EN BASE, EN SERVICIO, EN TALLER), cuentakilómetros,
  estado del chasis (lo merma el desgaste por kilómetro según el firme), litros en depósito,
  autonomía y salidas. Sale si está en base con el chasis por encima del 25 % y al menos medio
  depósito.
- **Altas**: el material se entrega al ordenar el alta y el vehículo se monta en una nave de
  preparación (de 4 h la camioneta a 72 h el helicóptero). Llega con el depósito vacío.
  - Las altas ocupan plaza del parque mientras se montan.
  - Hasta 6 altas en cola, por orden de llegada.
  - Cancelar un alta devuelve el material aún no montado.
- **Plazas, naves y surtidor**: 6 plazas, 1 nave de preparación y un surtidor de 20 L/min de
  serie. Mejoras nuevas: AMPLIACIÓN DEL PARQUE MÓVIL (+3 plazas por nivel), NAVE DE
  PREPARACIÓN ADICIONAL (+1 nave) y SURTIDOR DE ALTO CAUDAL (+50 % de caudal).
- **Repostaje**: el surtidor atiende primero a los depósitos más bajos. Hasta la refinería de
  diésel abastece el Alto Mando; después, el depósito de Base Central, con aviso único si se
  queda sin gasóleo y aviso al reanudarse.
- **Bajas**: el desguace recupera la mitad del coste según el estado del chasis, y el gasóleo
  del depósito vuelve a Base Central.
- **PARTE DE FLOTA** cada 6 h: unidades por tipo, listas, repostando, en servicio, altas en
  preparación, capacidad de carga lista, plazas y gasóleo repostado.
- **Interfaz** (pestaña LOGÍSTICA, panel PARQUE MÓVIL):
  - unidades con barra de depósito, autonomía, kilómetros, chasis y BAJA;
  - altas en preparación con avance, tiempo restante o alta estimada, y CANCELAR;
  - tipos de vehículo con ficha, coste, montaje y ALTA, o el motivo por el que no se puede;
  - línea de flota en el tablero del Puesto de Mando;
  - el muelle de expedición indica cuántos camiones y camionetas hay listos.
- Los vehículos de los servicios fijos (enlace con el Alto Mando y recogida de vainas) siguen
  adscritos a esos servicios, fuera de la flota de convoyes.

## 0.0.26: Mapa táctico de rutas

- **MAPA TÁCTICO DE RUTAS**: Base Central, tres depósitos intermedios (NORTE, ESTE, SUR) y un
  puesto avanzado por sector, unidos por 17 rutas de doble sentido. Cada ruta tiene:
  - distancia por carretera;
  - clase de vía: autovía, carretera o pista, que fija la velocidad y el desgaste del firme;
  - riesgo base por tránsito.

  La ruta más corta a cada puesto coincide con la distancia del sector, y el catálogo rechaza
  cualquier red que la contradiga.
- **CENTRO DE CONTROL DE RUTAS**: se constituye con la paletización de cargas. Cada ruta está
  ABIERTA, con FIRME DAÑADO (circulación al 60 % y más expuesta) o BLOQUEADA, y el mando puede
  además cerrarla al tráfico.
  - Avistamientos: suben la actividad hostil, que remite en unas 6 h. Se avisa cuando pasa de
    la mitad.
  - Bloqueos: vehículos abandonados, concentraciones de infectados, derrumbes. Los despejan los
    zapadores en 3–9 h.
  - Daños del firme: los repara la cuadrilla de vías en 8–20 h.

  Las incidencias son más frecuentes en rutas de riesgo alto, cerca de sectores con más
  amenaza y de noche.
- **Riesgo e itinerarios**: el riesgo de una ruta sube con la amenaza del sector, la
  oscuridad (×1,7 de noche) y la actividad hostil. Para cada sector se elige el itinerario según
  el criterio del mando, que se cambia desde el mapa:
  - RÁPIDA: el menor tiempo;
  - SEGURA: el menor riesgo acumulado;
  - EQUILIBRADA: pondera las dos cosas.
- **Zapadores**: una sección despeja un bloqueo a la vez, empezando por el más antiguo. El mando
  puede ordenar que despeje otro antes.
- **Aislamiento**: si un sector se queda sin ruta terrestre desde Base Central, aviso inmediato.
  Cuando vuelve a haber ruta, aviso de restablecimiento con el itinerario.
- **PARTE DE RUTAS** cada 6 h: rutas abiertas, degradadas, bloqueadas y cerradas; incidencias
  del periodo; sector más expuesto y sectores sin ruta.
- **Interfaz** (pestaña LOGÍSTICA):
  - plano con las rutas coloreadas por riesgo (trazo grueso para los itinerarios en uso,
    discontinuo para firme dañado, bloqueo o cierre) y los nodos por indicativo;
  - itinerario a cada sector con distancia, tiempo para el CAMIÓN 6X6, riesgo y desvío;
  - lista de rutas con CERRAR / REABRIR y PRIORIZAR DESPEJE;
  - línea de rutas en el tablero del Puesto de Mando.

## 0.0.25: Cierre de la fase 2: dirección de producción

- **DIRECCIÓN DE PRODUCCIÓN**: el Alto Mando la constituye a los 25 000 cartuchos. El mando le
  delega o retira tres competencias, cada una por separado:
  - ÓRDENES DEL DIAGNÓSTICO: reequipar, mantenimiento preventivo, prioridad eléctrica y
    prioridad de llenado de los tres recursos que más frenan; nunca pone en marcha lo que paró
    el mando; una hora entre órdenes iguales (seis por reequipamiento).
  - OBRAS Y ACOPIOS: una obra por hora (ampliar, construir, grupo electrógeno u obra de
    almacén) cuando el cuello de botella principal se sostiene 30 minutos.
  - EQUILIBRIO DE EXISTENCIAS: topes de los productos intermedios según su consumo.
  
  Sigue trabajando fuera de línea: durante la ausencia la fábrica la gobierna la dirección.
- **La red, por delante de la carga**: si las líneas en servicio, a plena marcha, piden más de
  la potencia instalada, la dirección levanta el grupo que cubre el déficit sin esperar al
  apagón. Una ampliación que la red no soportaría va precedida de su grupo.
- **Acopios**:
  - El plazo se calcula según el ritmo al que llega el material: lo que fabrican las líneas y
    las cuadrillas, menos lo que gastan las líneas que siguen en marcha. Va de 2 a 6 h.
  - Durante el acopio la dirección para las líneas que gastan lo que falta sin fabricarlo y
    abre los topes de quien lo fabrica.
  - Pone a trabajar los puestos manuales que lo producen sin gastar nada de lo que falta.
  - Ejecuta la obra en cuanto hay material.
  - Si el material no se puede reunir en 6 h, la obra se aplaza (OBRA APLAZADA) sin parar
    ninguna línea.
- **Encargos del mando**: con las obras delegadas, una línea nueva que no se puede pagar se
  encarga a la dirección (botón ENCARGAR A LA DIRECCIÓN en LÍNEAS AUTOMÁTICAS). El encargo va
  antes que las obras propias: la dirección acopia el material con un plazo de hasta 12 h, levanta
  antes el grupo electrógeno si la red no soporta la línea y la construye en cuanto puede. Se
  retira desde el panel; uno nuevo sustituye al pendiente.
- **La cadena del gasóleo en el diagnóstico**: cuando el racionamiento deja líneas sin energía,
  la recomendación ya no es solo "reponer gasóleo". Ahora es la obra que lo repone: ampliar o
  construir la refinería de diésel (destilación y, después, el bombeo de crudo) o dar prioridad
  ALTA a la refinería que el propio racionamiento deja sin grupos.
- **Topes de equilibrio**: cubren 2 h del consumo nominal por defecto (1, 2, 4 u 8 h a
  elegir), con estos límites:
  - al menos dos ciclos de la línea;
  - nunca por debajo de lo que pide la línea nueva más cara que el mando puede construir;
  - como máximo el 90 % del depósito;
  - en el polvorín, sin superar el 60 % de llenado, umbral de riesgo de accidente.
  
  Si un tope frena a un consumidor, la cobertura de ese artículo se dobla (hasta 16 h) y vuelve
  a bajar tras 24 h sin frenar. Un tope que fija el mando prevalece; al quitarlo, la dirección
  vuelve a gestionar la línea.
- **Obra de almacén en el diagnóstico**: si una ampliación no cabe en el depósito del material
  que pide, la recomendación es ampliar ese almacén; se ejecuta desde el panel o por la
  dirección.
- **Interfaz**: panel DIRECCIÓN DE PRODUCCIÓN en INDUSTRIA con:
  - competencias con DELEGAR / RETIRAR y la cobertura;
  - acopio en curso con barra, plazo, líneas paradas y ANULAR ACOPIO;
  - encargo del mando con su estado y RETIRAR ENCARGO;
  - próxima obra, topes de equilibrio y diario.
  
  Las fichas de línea indican el tope que fija la dirección y el tablero lleva la línea
  DIRECCIÓN.
- **Campaña integral de la fase 2** (168 h sin cabeza): plan industrial completo con el mando
  delegando en la dirección, comparado con el operador que lo decide todo. Incluye:
  - auditoría por minuto de existencias, reparto del diagnóstico, potencia, máquinas, topes y
    acopios;
  - reinicios desde disco cada 24 h y una ausencia de 30 h, ambos idénticos a la partida gemela;
  - medición de producción, coste por ciclo y tamaño del archivo.

## 0.0.24: Diagnóstico automático de cuellos de botella

- **Límite de carga por línea**: cada línea registra qué limitó su última carga (falta de
  material, hueco en depósito o tope) y la entrada más escasa. Se guarda con la partida.
- **OFICINA TÉCNICA**: reparte en cada ciclo la capacidad de cada línea entre trabajo útil y
  14 frenos, en una media móvil de la última hora por freno y por entrada:
  - material, sin hueco, tope cubierto, energía;
  - averías sin repuestos, reparación, mantenimiento, desgaste;
  - horno frío, cambio de utillaje, reforma, investigación de accidentes;
  - parada por orden, utillaje sin autorizar.
  
  Una línea parcial carga las máquinas paradas a su límite; el trabajo útil descuenta el horno
  frío y el desgaste.
- **Causa raíz**: si falta material se sigue al proveedor que más suministro pierde o, si
  trabaja a plena carga, a la línea que no da abasto; si no hay hueco, al consumidor; hasta
  seis escalones o un ciclo. Además:
  - sin productor, distingue receta automática disponible, solo manual o solo por entregas;
  - un depósito compartido lleno (patio de acopio al tope de la prioridad del artículo) o un
    límite de stock es la causa, no la capacidad de nadie.
- **Recomendaciones con orden directa** (botón EJECUTAR):
  - ampliar las máquinas que cubren el hueco y cuyo coste cabe en depósito;
  - construir otra línea igual si la siguiente máquina no cabe;
  - reequipar o poner en marcha;
  - elevar el tope o hacer mantenimiento preventivo;
  - prioridad eléctrica alta, en deslastre o si la barra protegida la sostiene en un apagón;
  - grupo electrógeno, si la demanda supera la red y hay gasóleo; se propone el menor que cubre
    el déficit;
  - prioridad de llenado alta para el material que no cabe en el patio.
  
  Sin orden directa: ampliar generación, dar salida, ampliar depósito, elevar el límite de
  stock o esperar a que pase una situación transitoria.
- **Recursos que frenan** clasificados por líneas equivalentes perdidas:
  - cuello de botella principal si cuesta un cuarto de línea;
  - parte PRIORITARIO si se sostiene 30 min y cuesta media línea;
  - parte RUTINARIO de resolución tras 30 min por debajo de 0,2 líneas.
- **Panel DIAGNÓSTICO DE PRODUCCIÓN** al principio de INDUSTRIA:
  - resumen, cuello de botella principal con EJECUTAR y parte vigente;
  - recursos que frenan con su balance de fabricación y consumo;
  - fila por línea: barra apilada de la capacidad de la última hora, freno, causa raíz y
    recomendación.
  
  Además, las tarjetas de línea resaltan el material que frena en sus entradas, el plano de
  fábrica marca el nodo cuello de botella y añade la columna DIAGNÓSTICO 1H, y el tablero lleva
  la línea DIAGNÓSTICO.
- **Escenario de 72 h** con una fábrica desequilibrada (fundición de latón, tres prensas de 5.56
  y una de 9MM, sin cebadora). La partida ejecuta cada hora la orden del cuello de botella
  principal; el control no recibe órdenes. Secuencia de órdenes:
  - construir la cebadora y ampliarla;
  - construir el grupo electrógeno al restringirse la acometida civil, acopiando latón;
  - ampliar la fundición, acopiando latón;
  - ampliar la prensa de 5.56.
  
  Resultados:
  - la producción calculada a partir de la utilización diagnosticada se desvía de la medida un
    1,7 % como máximo por receta en 12 h, y los repartos suman uno en cada minuto;
  - 10 partes de cuello de botella, todos resueltos; sin disparos del disyuntor en la última
    jornada;
  - 185 000 cartuchos en la última jornada frente a ninguno del control, que queda frenado sin
    fulminantes con el patio de acopio lleno;
  - una partida gemela guardada en mitad de la secuencia termina con la misma huella;
  - coste de 9 µs y 5 B por ciclo; panel de 2 µs y 200 B por refresco.

## 0.0.23: Taller de fabricación y servicio técnico

- **Autorización TALLER DE FABRICACIÓN Y SERVICIO TÉCNICO** (refinería de diésel autorizada,
  60 repuestos gastados en mantenimiento y 150 000 cartuchos): el taller divisional se traslada
  al frente y las revisiones de grupos electrógenos y vehículos pasan a Base Central.
- **Componentes nuevos**: RODAMIENTOS y KITS DE FILTROS; solo salen del taller de fabricación.
- **Taller de fabricación** (línea automática, 8 kW, hasta 2 líneas de 6 máquinas):
  - MECANIZADO DE REPUESTOS: 8 de chatarra + 1,2 de latón → 2 repuestos en 16 min (más barato
    que el puesto manual);
  - RECTIFICADO DE RODAMIENTOS: 3 de chatarra + 0,3 de latón → 6 rodamientos en 12 min;
  - KITS DE FILTROS: 2 de chatarra + 1 L de químicos → 2 kits en 15 min;
  - REPUESTOS FORJADOS, tras la reforma de nivel 25: 11 + 1,2 → 3 repuestos.
- **PLANTA DE MECANIZADO** con cuatro hitos:
  - bancada de rectificado (+10 % de cadencia);
  - prensa de forja;
  - control dimensional (+10 % de rendimiento, −20 % de desgaste);
  - segunda nave (+2 plazas, +10 % de cadencia).
- **Fichas de taller** por grupo electrógeno y por vehículo del parque móvil:
  - GE de 60 kW: revisión cada 100 h de marcha, 30 min en taller, 1 repuesto, 2 rodamientos
    y 1 kit de filtros;
  - GP de 150 kW: cada 120 h, 45 min, el doble de material;
  - camioneta 4x4: cada 1200 km; camión 6x6: cada 1500 km; se revisan entre salidas.
- **Estados de la ficha**:
  - REVISIÓN PRÓXIMA al 90 % del intervalo;
  - REVISIÓN VENCIDA al 100 %: +15 % de gasóleo en grupos y +20 % en vehículos;
  - AVERIADO al 150 %: el grupo sale de la red y el vehículo no sale, de modo que se cancela su
    servicio (cupo de gasóleo o remesa de vainas);
  - la reparación tras una avería cuesta el doble de material y de parada.
- **Programación automática** del JEFE DE TALLER:
  - abre cada revisión al 90 % si el material está en almacén;
  - mete en revisión un solo grupo a la vez; las reparaciones no esperan turno;
  - emite un parte por falta de material.
  
  Se pueden ordenar revisiones y reparaciones a mano y suspender la programación.
- **Panel TALLER Y SERVICIO TÉCNICO** en INDUSTRIA:
  - existencias de repuestos, rodamientos y filtros, y producción del taller;
  - demanda de revisiones por día y cobertura en días, con aviso si el taller no la cubre;
  - ficha por grupo y vehículo: barra de uso hasta la avería, estado, material y orden
    REVISAR/REPARAR.
  
  La red muestra los grupos EN REVISIÓN o AVERIADOS y el panel de producción añade la línea
  TALLER.
- **Escenario de 336 h** del plan completo de la fase 2, con taller, frente a un control sin
  taller:
  - con taller: 5 revisiones, ninguna avería ni servicio cancelado;
  - el material gastado (12 rodamientos y 6 kits) coincide exactamente con las fichas;
  - ningún grupo parado entrega potencia y nunca hay dos grupos en revisión programada a la vez;
  - el control sufre 2 averías de grupo y 1 de vehículo, y cancela 7 salidas de enlace;
  - producción del 99,0 % de cartuchos y el 99,7 % de cajas del control en la campaña, y del
    114 % en la última jornada, con el control averiado;
  - una partida gemela guardada con un grupo en taller termina con la misma huella;
  - coste de 21 µs y 28 B por ciclo con 21 líneas; panel de 1 µs y 0 B por refresco.
- **Operador sin cabeza**:
  - taller con cola de rodamientos (tope 24), filtros (tope 12) y repuestos (tope 20);
  - no reforma la planta de mecanizado, que no es cuello de botella;
  - el escenario de combustible incluye el taller desde esta versión.

## 0.0.22: Combustible y refinería de diésel

- **Autorización REFINERÍA DE DIÉSEL Y RACIONAMIENTO** (300 L quemados en grupos y 60 000
  cartuchos):
  - el Alto Mando reduce a la mitad el cupo de los grupos (30 L cada 8 h);
  - el parque móvil de Base Central pasa a gastar del depósito propio.
- **Parque de combustibles** (800 L, nueva clase de almacén) para gasóleo y crudo de
  recuperación; obra CUBETOS DE COMBUSTIBLE (+25 % por nivel).
- **Refinería de diésel** (línea automática, 9 kW por máquina):
  - BOMBEO: 6 L de crudo cada 15 min;
  - GASÓLEO: 8 L de crudo → 6,4 L;
  - GSL HT con hidrotratamiento, tras la reforma de nivel 25: 8 L + 0,4 de químicos → 8,6 L.
- **PLANTA DE COMBUSTIBLES** con cuatro hitos:
  - separadores (+10 % de cadencia);
  - reactor de hidrotratamiento;
  - recuperación de calor (−20 % de consumo eléctrico, −25 % de desgaste);
  - segundo tren de destilación (+2 plazas, +10 % de rendimiento).
- **Perímetro agotable**:
  - el trasvase manual cuenta lo recuperado desde el inicio de la campaña;
  - rinde al 100 % hasta 600 L y cae hasta el 20 % a los 1200 L;
  - el JEFE DE COMBUSTIBLES emite partes al 75, 50 y 25 % y al agotarse.
- **Reserva de flota** (40 L por defecto, órdenes de ±20 L): los grupos electrógenos no queman
  por debajo de la reserva y paran con el parte "GASÓLEO EN RESERVA DE FLOTA".
- **Régimen de los grupos**:
  - LIBRE;
  - RACIONADO: sin grupos para las líneas de prioridad BAJA;
  - MÍNIMO: grupos solo para prioridad ALTA.
  
  Las líneas excluidas se desconectan de la última construida a la primera, hasta que la
  carga cabe en la acometida civil.
- **Modo AUTO** del JEFE DE COMBUSTIBLES:
  - la autonomía se mide sobre la reserva, al consumo sin racionar;
  - RACIONADO bajo 8 h (se levanta sobre 16 h), MÍNIMO bajo 3 h (se levanta sobre 6 h);
  - un escalón por ciclo;
  - alertas de autonomía baja y de reserva comprometida.
- **Parque móvil**:
  - ENLACE CON EL ALTO MANDO (camioneta 4x4, 120 km, 16,8 L) recoge el cupo de gasóleo;
  - RECOGIDA DE VAINAS (camión 6x6, 80 km, 28 L) trae cada remesa;
  - sin gasóleo para el viaje, la salida se cancela: el cupo no se recoge o la remesa queda
    retenida en el frente.
- **Panel COMBUSTIBLE Y RACIONAMIENTO** en INDUSTRIA:
  - parque de combustibles con marca de reserva y balance de la última hora;
  - autonomía, régimen y reserva, con las órdenes AUTO, LIBRE, RACIONADO, MÍNIMO y RESERVA ±20 L;
  - refinería, perímetro y una fila por servicio de flota.
  
  El panel de producción añade la línea COMBUSTIBLE.
- **Escenario de 336 h** del plan completo de la fase 2, con refinería a demanda, frente a un
  control sin refinería:
  - el control agota el perímetro (20 % de rendimiento), raciona 19.600 línea-min y baja a
    3,2 h de autonomía;
  - con refinería se racionan 2.600 línea-min, no se cancela ningún servicio y el depósito
    cierra con 340 L;
  - producción del 98,9 % de cartuchos y el 99,8 % de cajas del control;
  - balance de masa del crudo cerrado;
  - ninguna quema por debajo de la reserva;
  - ninguna línea racionada fuera de su régimen ni con carga;
  - una partida gemela guardada con la refinería en servicio termina con la misma huella;
  - coste de 20 µs y 25 B por ciclo con 20 líneas; panel de 1 µs y 0 B por refresco.
- **Operador sin cabeza**:
  - refinería a demanda de gasóleo y detrás de las reformas pendientes;
  - trasvase manual solo de emergencia con refinería;
  - recogida manual de chatarra mientras el desguace está averiado: corrige un bloqueo por
    falta de repuestos.

## 0.0.21: Mejoras de planta por hitos

- **Plantas de producción**: una por tipo de línea (prensado, empaquetado, fundición, química,
  calibre pesado, explosivos, reciclaje), definidas en `plants.json`. Todas las líneas de un
  tipo suman horas-máquina a su planta en cada ciclo completado (máquinas cargadas × minutos
  de receta).
- **Nivel 1–100** con curva geométrica (2 h el primer tramo, ×1,055 por nivel):
  - nivel 10 ≈ 22,5 h-máquina;
  - nivel 25 ≈ 95 h;
  - nivel 50 ≈ 466 h;
  - nivel 100 ≈ 7.250 h.
- **Hitos 10/25/50/100**: al cruzar cada uno, el JEFE DE PLANTA emite un parte prioritario
  una sola vez (REFORMA DISPONIBLE, con los minutos de parada).
- **Reforma por orden del mando** (ORDENAR REFORMA):
  - Requisitos: tipo de línea autorizado, ninguna obra en curso, nivel alcanzado y recursos
    (chatarra, latón y repuestos, más reactivos en química, explosivos y reciclaje). Se paga
    entera o se deniega con el motivo.
  - Las reformas van en orden de hito.
  - Durante 30/60/120/240 min, todas las líneas del tipo quedan EN REFORMA: el ciclo se
    congela, no hay carga eléctrica y los hornos se enfrían. El taller sigue con
    mantenimientos y reparaciones.
- **Efectos acumulados** por planta (modificadores `plant:<línea>`):
  - cadencia, rendimiento, consumo eléctrico por máquina, desgaste por ciclo, rechazo en
    banco y riesgo de accidente;
  - plazas de máquina extra (segunda bancada, hasta +4 sobre el máximo del catálogo).
- **Utillaje autorizado por reforma**: 9MM BM y 5.56 BM (baja merma), 7.62 BM, LATÓN FS
  (fundente), POL. DB (doble base) y TNT FC (fundido continuo). Antes de la reforma, el
  cambio de utillaje y la cola se deniegan con PENDIENTE DE REFORMA <NOMBRE> (<PLANTA>
  NIVEL n).
- **Panel PLANTAS DE PRODUCCIÓN** en INDUSTRIA:
  - por planta: nivel con barra y horas-máquina, y pista 1–100 con marcas de hito
    (alcanzado, en obra, concluido);
  - efectos vigentes;
  - bloque de reforma con efectos, coste, minutos de parada, estado de la orden y barra de
    obra.
- Etiqueta de planta en la cabecera de cada tarjeta de línea (PLANTA NV n · REFORMA
  DISPONIBLE · EN REFORMA) y línea PLANTAS en el panel de producción.
- **Correcciones**:
  - Una línea con el ciclo cargado vuelve a EN MARCHA en cuanto termina un corte de energía,
    una parada por orden o una reforma. Antes conservaba el estado anterior hasta acabar el
    ciclo.
  - Nuevo contrato `IRestoreFinalizer`: al cargar, las líneas recalculan sus factores
    derivados antes de que la red eléctrica los lea en el primer ciclo.
- **Escenario de 144 h** del plan completo de la fase 2 con un jefe de plantas, comparado
  con un control sin reformas:
  - 11 hitos anunciados una vez y 11 reformas concluidas en orden;
  - 0 líneas en marcha o con carga durante una obra;
  - modificadores vigentes iguales a la suma de las reformas concluidas;
  - 22.000 cartuchos 9MM BM;
  - +5,8 % de cartuchos y +1,6 % de cajas requisadas sobre el control;
  - una partida gemela guardada a mitad de reforma termina con la misma huella;
  - coste de 23 µs y 38 B por ciclo con 18 líneas; panel de 7 µs y 0 B por refresco.

## 0.0.20: Interfaz de fábrica completa

- **Plano de fábrica** en INDUSTRIA (modo PLANO DE FÁBRICA, atajo P). Cada línea automática
  es un nodo. También lo son los puestos manuales en uso (con cola, detenidos o con un ciclo
  completado en la última hora), el muelle de expedición y las remesas de vainas, si están
  autorizados. Las columnas siguen el escalón de la cadena del producto principal y las filas
  se ordenan junto a sus proveedores. Un flujo une productor y consumidor por cada material
  que comparten.
- **Semáforo de cuellos de botella**:
  - Nodos: verde en servicio; ámbar con aviso (parcial, cambio de utillaje, mantenimiento o
    desgaste alto); rojo detenido (sin material, sin hueco, sin energía, averiada, parada de
    seguridad); gris en espera o parado por orden.
  - Materiales: ámbar con cobertura baja o depósito casi lleno; rojo si detiene algún
    puesto.
  - Un flujo se pone rojo si su consumidor se detiene por ese material o si su productor no
    tiene hueco para su salida. Si el que se detiene por ese material es otro consumidor, el
    flujo queda en ámbar.
  - Una línea a plena carga (≥ 95 % de máquinas activas en la última hora) es **LIMITANTE**
    cuando su salida falta a los consumidores.
- **Balance de materiales** de la última hora de campaña por artículo del plano: existencias
  y techo, entrada y salida por hora, cobertura y causa (FALTA EN n PUESTOS, SIN HUECO PARA
  n PUESTOS, DEPÓSITO CASI LLENO, COBERTURA BAJA).
- **Filtro de cadena** (TODAS o una por caja de munición): resalta solo los nodos, flujos y
  materiales aguas arriba de la caja elegida.
- **Ficha de inspección** al seleccionar un nodo:
  - Estado, máquinas y reparto de la última hora (en marcha, parcial, detenida).
  - Entradas y salidas con existencias y causa de bloqueo.
  - De dónde se abastece y a quién abastece.
  - Órdenes PARAR/PONER EN MARCHA, + MÁQUINA y MANTENIMIENTO.
- La telemetría de producción registra cada minuto de campaña el estado y la carga de cada
  línea (anillo de una hora). Es estado derivado: no se guarda.
- Línea PLANO en el panel de producción con unidades en servicio, con aviso y detenidas, y
  la línea limitante (ámbar si hay unidades detenidas o limitante).
- Vista UI Toolkit: los nodos y la ficha se construyen en C#. Los flujos se dibujan como
  curvas con flecha mediante `generateVisualContent`. El árbol solo se rehace cuando cambian
  nodos o flujos, y la capa de flujos solo se repinta cuando cambia su firma.
- Escenario de 96 h con auditoría horaria del plano frente a la simulación:
  - 0 fallos de nodo, de flujo y de semáforo.
  - Hasta 23 nodos y 62 flujos.
  - 38 h con una línea limitante señalada.
- Simulacro sin latón: se para la fundición y se vacía el latón durante 30 min. La prensa
  sin latón, sus flujos y la fila de latón quedan en rojo, y la fundición parada en gris.
- Refresco del plano: 37,8 µs y 2,4 KB por refresco con 21 nodos, 45 flujos y 33
  materiales. No altera la huella de la simulación.
- 12 pruebas nuevas (330 en total). Escenarios sin cabeza: 128/128 conformes.

## 0.0.19: Almacenes fraccionados y paletización

- **Secciones de depósito**: cada depósito puede reservar una fracción de su capacidad para
  un artículo, en pasos del 5 %. Entre todas las secciones se reserva como mucho el 90 %; el
  resto es zona común y se rige por las prioridades de llenado. Un artículo con sección
  dispone del hueco que le quede en su sección y de lo que su prioridad le permita en la zona
  común; lo que excede su sección ocupa zona común. Sin secciones el hueco se calcula igual
  que antes.
- Partes y avisos de la zona común (80 % y completa, con histéresis). El motivo de bloqueo de
  puestos y líneas distingue SECCIÓN COMPLETA Y ZONA COMÚN de ZONA COMÚN SIN ESPACIO. Las
  secciones se guardan, cargan en partidas anteriores sin ellas y entran en la huella.
- **Muelle de expedición** (autorización con 100 cajas cerradas producidas): depósito nuevo
  medido en posiciones de palé (16 de serie). Los equipos de muelle arman palés vacíos con
  12 kg de chatarra y paletizan 24 cajas cerradas por palé (18 de mortero). Primero va el
  calibre con más masa sobrante por encima de su reserva suelta. Con el muelle lleno, el
  equipo retiene el palé y lo entrega en cuanto se libera una posición.
- Órdenes de muelle: SUSPENDER/REANUDAR PALETIZADO, PALETIZAR/RETENER por calibre, reserva
  suelta por calibre en medios palés y objetivo de palés vacíos. Partes de primer palé por
  calibre, muelle sin posiciones (PRIORITARIO), sin palés vacíos ni chatarra, reanudación y
  un parte de muelle cada 6 h.
- Obras: AMPLIACIÓN DEL MUELLE (+25 % de posiciones por nivel), SEGUNDO EQUIPO DE MUELLE
  (hasta 3 equipos) y CARRETILLAS ELEVADORAS (+20 % de cadencia por nivel).
- **Manifiesto de carga**: palés, toneladas, posiciones y cajas listas en muelle. Calcula los
  viajes por vehículo según plazas y carga útil y queda listo para los convoyes de la fase 3.
- Ensamblado nuevo `Retaguardia.Logistics` (C# puro). El catálogo admite palés de carga
  (`plt.*`, categoría `Cargo`), posiciones por artículo y recetas de muelle. El cargador
  rechaza paletizados con más de una clase de caja, palés fuera del muelle y líneas con
  puesto de muelle.
- Interfaz: panel MUELLE DE EXPEDICIÓN en LOGÍSTICA (estado, posiciones, carga lista y
  vehículos, equipos, palés vacíos, reglas por calibre). Los depósitos muestran la barra de
  secciones, la zona común y SECCIÓN −/+ por artículo. Línea MUELLE en el panel de
  producción.
- Verificación: las referencias entre ensamblados dejan de ser transitivas, como en Unity, y
  `Tools/unity_layer.py` compila Bootstrap y UI contra UnityEngine con las referencias exactas
  de su `.asmdef` (paso 5 de `verify.sh`). Detectó que UI necesitaba la referencia a
  Logistics.
- Escenario de 120 h con un convoy del Alto Mando cada 24 h frente a un control con las
  cajas esperando en el polvorín: salen 276 cajas frente a 254 (+8,7 %) y 165 446 cartuchos
  (+4,4 %). El polvorín queda al 29 % de media frente al 33 % y hay 686 minutos de
  empaquetado parado por llenado frente a 1263 (−46 %). El guardado a las 90 h es idéntico
  y el coste es de 11,6 µs y 35,1 B por ciclo.
- Ejercicio de secciones sobre el polvorín con la zona común colmada: sin sección la línea de
  7.62 no entrega ninguna caja en 6 h; con una sección del 15 % sigue entregando, con aviso de
  zona común y motivo de bloqueo exacto.

## 0.0.18: Reciclaje de vainas

- **Programa de recuperación de vainas** (autorización con 40 000 cartuchos producidos): el
  frente devuelve cada 8 h una remesa de vainas servidas por calibre (`calibers.json`:
  9 mm → 6000 vainas ligeras; 5.56 y 7.62 → 3000 de fusil; 12.7 → 150 pesadas). La recogida
  crece un 2,5 % por remesa hasta ×1,50. Las vainas van al depósito a granel; lo que no cabe
  se pierde con parte PRIORITARIO.
- **Suspender / aceptar remesas**: Base Central puede suspender la recepción; la remesa queda
  retenida en el frente (ni llega ni se pierde) y el plazo de 8 h se reinicia.
- **Línea de reciclaje de vainas** (RCV, 5 kW): recalibra vaina ligera, de fusil o pesada con
  reactivo y descarta un 10 % rajada. Puesto manual de recalibrado de vaina ligera. La
  fundición admite vaina servida como chatarra de latón.
- **Utillaje con vaina recuperada** en prensas (9MM VR, 5.56 VR, 7.62 VR, 12.7 VR): el
  cartucho sale sin latón nuevo. El banco de pruebas del calibre pesado devuelve las vainas
  de los rechazos al patio y solo funde la diferencia.
- Obras: CLASIFICACIÓN ÓPTICA DE VAINAS (+5 % de rendimiento por nivel) y ENLACE CON EL
  FRENTE (+25 % de vainas por remesa y nivel).
- Colas: un material que la receta montada también consume solo exige una carga para que
  otra orden tome la línea (antes se exigía la reserva entera y la orden nunca quedaba lista).
- Catálogo: etiqueta corta opcional por receta para el utillaje; el cargador rechaza
  subproductos que desplacen al producto principal y recetas que produzcan material
  recuperado.
- Interfaz: panel PROGRAMA DE RECUPERACIÓN DE VAINAS en INDUSTRIA (próxima remesa, patio de
  acopio, vainas por tipo, SUSPENDER/ACEPTAR REMESAS) y línea RECICLAJE en el panel de
  producción.
- Escenario de 120 h frente a un control con remesas suspendidas: 9 remesas recibidas sin
  pérdidas, 73 800 vainas recalibradas, 71 609 cartuchos con vaina recuperada y 608 kg de
  latón recuperado. Salen 171 750 cartuchos (+2,9 %) con 1206 kg de latón fundido frente a
  1716 (−30 %). El coste es de 287 cajas requisadas frente a 299 (−4 %): la línea, el patio
  ocupado y los cambios de utillaje restan chatarra recogida (−7,5 %). Guardado a las 90 h
  idéntico; 14,2 µs y 18,6 B por ciclo.

## 0.0.17: Colas de fabricación inteligentes

- **Cola de fabricación por línea** (hasta 6 órdenes por prioridad) con tres modalidades:
  LOTE (N unidades entregadas, exacto; la orden se retira al cumplirse con parte), EXISTENCIAS
  (mantener N en Base Central) y CONTINUA (mientras haya material y espacio).
- **Despacho automático entre ciclos**: la línea trabaja la primera orden lista y cambia el
  utillaje sola, informando del motivo (INICIO DE ORDEN, PRIORIDAD, EXISTENCIAS CUBIERTAS, SIN
  MATERIAL, SIN ESPACIO, SIN AUTORIZACIÓN). La orden vigente sin material, espacio o
  autorización cede tras 10 min de espera, antes del parte de detención.
- **Histéresis contra cambios en vano**: una orden no vigente solo toma la línea con material
  para amortizar el montaje (el mayor de 3 ciclos y 2 × montaje/ciclo, sin pasar del resto
  del lote) y, si es de existencias, bajo el rearme del 80 % del nivel. Con todo cubierto la
  línea espera sin ciclos ni partes.
- **Utillaje permanente**: la primera orden guarda el utillaje montado; al agotarse la cola la
  línea vuelve a él con su tope. Con cola, el cambio de utillaje y el tope del mando pasan a
  ser los permanentes.
- Órdenes: añadir (con posición), retirar, subir/bajar, ajustar cantidad y anular la cola.
  Cola, avance de lotes, orden vigente y utillaje permanente se guardan con la partida.
- Interfaz: bloque COLA DE FABRICACIÓN en cada tarjeta de línea (cabecera, órdenes con barra
  de avance, estado y SUBIR/BAJAR/−/+/QUITAR; fila de alta con utillaje, modalidad y cantidad;
  AÑADIR A COLA y ANULAR COLA) y recuento de colas en el panel de producción.
- Escenario de 120 h con requisa horaria: las 3 líneas con utillaje alternativo trabajan con
  cola. Son 16 cambios automáticos y ninguna orden de utillaje del operador, frente a 29
  órdenes con la alternancia manual. Rinden 314 cajas y 173 487 cartuchos frente a 311 y
  166 275. Lote del Alto Mando de 2000 fulminantes en cabeza de la cola de PRN-1: cumplido en
  90 min, exacto, con vuelta a la prensa de 9 mm. Guardado a las 90 h idéntico a la partida
  gemela; 13,7 µs por ciclo.

## 0.0.16: Desgaste de maquinaria y mantenimiento

- **Desgaste por ciclo** en todas las líneas automáticas (`lines.json`: prensa 0,3 %,
  empaquetado 0,25 %, fundición 0,5 %, refinería 0,4 %, pesada 0,5 %, explosivos 0,4 %).
  Por encima del 50 % la cadencia cae hasta −30 % con la maquinaria al 100 %.
- **Averías**: por encima del 40 % de desgaste cada ciclo completado tiene riesgo de avería
  por máquina (curva cuadrática hasta la tasa del tipo: 3–5 %). La avería entrega el lote,
  para la línea (estado AVERIADA, parte PRIORITARIO) y exige REPARACIÓN: doble de repuestos,
  triple de tiempo, y la línea vuelve al servicio con el desgaste en el 35 %.
- **Mantenimiento preventivo**: deja la maquinaria a punto (desgaste 0). Se inicia al término
  del ciclo por política automática (50/70/90 %, 70 % por defecto, o solo por orden del
  mando) o por orden directa. Repuestos y tiempo según el tipo y las máquinas de la línea.
  Sin repuestos el mantenimiento se aplaza sin parar la línea y la reparación espera, con
  un único parte.
- **Repuestos**: puesto manual FABRICACIÓN DE REPUESTOS (5 de chatarra + 0,8 de latón → 1
  repuesto en 20 min). Obras PROGRAMA DE ENGRASE (−10 % de desgaste por nivel) y TALLER DE
  MANTENIMIENTO (−15 % de tiempo de servicio por nivel).
- Interfaz: en cada tarjeta de línea, línea de desgaste (cadencia, riesgo de avería, política,
  falta de repuestos) con barra, botón MANTENIMIENTO con los repuestos necesarios y botón
  AUTO para rotar la política; estados AVERIADA (rojo) y MANTENIMIENTO PREVENTIVO. El panel
  de producción cuenta averiadas y desgaste medio.
- Operador sin cabeza: jefe de taller (repuestos con antelación a los servicios que se
  avecinan) y opción de política impuesta; el ejecutable sin cabeza admite `--only
  <escenario>`.
- Escenario de 120 h con convoy de requisa horario (las líneas trabajan sin tope): con
  mantenimiento al 70 %, 4 averías y 16 mantenimientos, 430 min-línea fuera de servicio y
  166 275 cartuchos; solo por orden, 21 averías, 985 min-línea parados y 159 962 cartuchos;
  sin puesto de taller los repuestos se agotan: 8 086 min-línea averiados en espera y
  109 351 cartuchos. Contabilidad de repuestos exacta, guardado a las 90 h idéntico a la
  partida gemela, 9,3 µs por ciclo con 17 líneas.

## 0.0.15: Red eléctrica de retaguardia

- **Red eléctrica**: cada línea consume potencia por máquina mientras tiene ciclo en curso
  (prensa 6 kW, empaquetado 3, fundición 15, refinería 10, pesada 10, explosivos 8). La
  ACOMETIDA DE RED CIVIL da 80 kW sin combustible; a los 30 000 cartuchos la subestación se
  satura, la acometida queda restringida a 45 kW y el Alto Mando autoriza grupos diésel.
- **Grupos electrógenos** (`power.json`): GRUPO ELECTRÓGENO 60 KW (0,3 L/kWh, 4 plazas) y
  GRUPO ELECTRÓGENO PESADO 150 KW (0,26 L/kWh, 2 plazas, tras 60 000 cartuchos), con orden
  ARRANCAR/PARAR. Consumen gasóleo según la carga que entregan (la acometida cubre primero);
  sin gasóleo paran y se informa en FLASH.
- **Sobrecarga y apagón**: una demanda por encima de la capacidad durante 3 min abre el
  DISYUNTOR GENERAL (FLASH): 10 min de apagón en las líneas sin prioridad ALTA, que conservan
  el ciclo congelado (estado SIN ENERGÍA). La barra ALTA sigue en servicio si cabe.
- **Prioridad eléctrica por línea** (BAJA/NORMAL/ALTA, guardada) y CUADRO DE DESLASTRE
  AUTOMÁTICO: ante una sobrecarga desconecta líneas BAJA y después NORMAL en lugar de abrir
  el disyuntor, con parte al activarse y al concluir.
- **Gasóleo**: cupo del Alto Mando de 60 L cada 8 h (lo que no cabe se pierde y se informa),
  puesto manual TRASVASE DE COMBUSTIBLE (5 L en 15 min) y obra INYECTORES REVISADOS (−8 % de
  consumo por nivel).
- Interfaz: panel RED ELÉCTRICA DE RETAGUARDIA en INDUSTRIA (demanda/capacidad, disyuntor,
  gasóleo con autonomía y próximo cupo, fuentes con carga y estado, obras de grupo), línea de
  red y botones de prioridad en cada tarjeta, y línea RED en el panel de producción.
- Operador sin cabeza: jefe de red (prensas en barra ALTA, materia prima en BAJA, cuadro de
  deslastre, grupos según la carga instalada, trasvase por debajo del 60 % de gasóleo) y, en
  los escenarios de explosivos y red, prioridad de la obra de polvorín en zona de riesgo.
- Escenario de 120 h: red autorizada en el minuto 2197, primer grupo en el 2349; con jefe de
  red 0 disparos y prensas siempre alimentadas, frente a 317 disparos y 3161 min de apagón sin
  gestionar; 74 526 cartuchos frente a 58 081. Robo de gasóleo a las 112 h: 15 min de
  deslastre sin abrir el disyuntor y reposición en 15 min. 206 L quemados, 10 cupos;
  guardado a las 90 h idéntico a la partida gemela; 7,0 µs por ciclo con 17 líneas.
- Verificación: 275 pruebas; simulación sin cabeza 85/85.

## 0.0.14: Planta de explosivos, cohetes AT y granadas de mortero

- **PLANTA DE EXPLOSIVOS** (`line.explosives`, puesto `Explosives`, hasta 4 líneas y 4
  máquinas, cambio de utillaje 30 min), autorizada tras 50 000 cartuchos: fusión de TNT
  (2,4 L de químicos + 0,4 kg de pólvora → 2 kg), carga de ojivas AT, tubos propulsores y
  ensamblaje de cohetes AT de 84 mm (ojiva + motor).
- **Granadas de mortero 81 mm**: autorizadas tras 30 cohetes o granadas fabricados
  (contador `prod.ordnance`). La fundición cuela cuerpos de granada y la planta los carga con
  TNT, cargas de proyección y cebo. Embalaje automático: 3 cohetes o 4 granadas por caja.
  Empaquetadoras ampliadas a 3 líneas y fundiciones a 4.
- **Riesgo de accidente**: cada ciclo de máquina tiene un 0,4 % de riesgo, multiplicado por la
  saturación del polvorín (×1 hasta el 60 %, ×2,5 lleno). Un accidente destruye el lote y una
  máquina si la línea tiene más de una, se informa en FLASH y abre una PARADA DE SEGURIDAD de
  45 min sin cargas. La tirada es determinista (flujo guardado con la partida). La tarjeta
  muestra riesgo vigente, factor de polvorín, accidentes y lotes perdidos; el resumen y el
  tablero cuentan las paradas como fuera de servicio.
- **Obras**: PROTOCOLO DE SEGURIDAD DE PLANTA (−20 % de riesgo por nivel) y MEZCLADORAS DE
  FUSIÓN (+10 % de cadencia de la planta).
- Contabilidad de línea completa: entregado + rechazado + merma + perdido = lote.
- Operador sin cabeza: plan de 0.0.14, alternancia por tope, topes dinámicos de cajas según
  el llenado del polvorín, ampliación del patio cuando la obra de polvorín no cabe en él, y
  las obras con utillaje pendiente de autorización ya no bloquean el resto del plan.
- Escenario de 120 h: planta autorizada en el minuto 3590 y construida en el 3729, primer
  cohete en el 4467, granadas de 81 mm autorizadas en el 4684; 10 cajas de cohetes y 8 de
  granadas; 1 accidente con su parada de seguridad y el lote cuadrado; polvorín al 69 %;
  guardado a las 84 h idéntico a la partida gemela; 6,4 µs por ciclo con 16 líneas.
- Verificación: 263 pruebas; simulación sin cabeza 76/76.

## 0.0.13: Líneas pesadas 7.62 / 12.7

- **LÍNEA DE CALIBRE PESADO** (`line.heavy`, puesto nuevo `HeavyPress`, hasta 2 líneas y 6
  máquinas, cambio de utillaje 40 min): prensa pesada 7.62 (1,4 kg de latón + 1,4 kg de
  chatarra + 100 fulminantes + 0,3 kg de pólvora → 100 cartuchos en 8 min) y 12.7 (20
  cartuchos en 10 min, 0,5 kg de pólvora). Línea autorizada tras 35 000 cartuchos; 12.7
  tras 70 000.
- **Munición en cinta**: la fundición estampa ESLABONES DE CINTA (200 por kg de chatarra en
  5 min) y la empaquetadora encinta cajas de 7.62 (400 cartuchos + 400 eslabones) y 12.7
  (100 + 100).
- **Banco de pruebas balísticas**: la línea pesada rechaza el 3 % de cada lote en cartuchos
  enteros, con el resto fraccionario arrastrado al lote siguiente; el metal rechazado
  vuelve como chatarra al 80 %. Obra BANCO DE PRUEBAS BALÍSTICAS: −15 % de rechazo por
  nivel. La tarjeta de la línea muestra tasa vigente y cartuchos rechazados.
- **Merma por línea**: cada línea registra la salida perdida por almacén lleno y la tarjeta
  la muestra; entregado + rechazado + merma cuadra exacto con el lote.
- Operador sin cabeza: plan de 0.0.13 (eslabones, 7.62, encintado con alternancia 7.62/12.7
  por cambio de utillaje y prensa de 12.7 al autorizarse); no construye con un utillaje aún
  sin autorizar.
- Escenario de 96 h frente al plan de 0.0.12: línea pesada autorizada en el minuto 2366 y
  construida en el 2519, 12.7 en prensa desde el 3919; 42 cajas de 7.62 y 13 de 12.7
  encintadas; 18 429 cartuchos pesados aceptados y 579 rechazados (3,00 %) con cuenta
  exacta; guardado a las 60 h idéntico a la partida gemela; 6 µs por ciclo con 11 líneas.
- Verificación: 253 pruebas; simulación sin cabeza 67/67.

## 0.0.12: Fundición de metales y refinería química

- **FUNDICIÓN DE METALES** (`line.foundry`, hasta 3 líneas y 6 máquinas): desguace mecanizado
  (12 kg de chatarra y 0,4 kg de latón cada 10 min, sin entradas), horno de latón (15 kg de
  chatarra + 0,5 L de fundente → 6 kg de latón: 40 % frente al 25 % de la fundición manual) y
  estampado de cajas vacías. Autorizada tras 10 000 cartuchos fabricados.
- **REFINERÍA QUÍMICA** (`line.refinery`): destilación de reactivos (4 L cada 10 min) y
  nitración continua (3 L → 1,4 kg de pólvora, casi el triple por litro que a mano).
  Autorizada tras 20 000 cartuchos.
- **Hornos y reactores con calor**: salen de obra en frío al 25 % de cadencia, alcanzan
  régimen tras 40 min (fundición) o 30 min (refinería) de marcha y se enfrían en 60 / 90 min
  si la línea para por cualquier motivo. La tarjeta muestra PRECALENTANDO, temperatura y
  cadencia efectiva. Calor guardado y en la huella de determinismo.
- **Obras de producción**: utillaje de prensa templado (+10 % de cadencia de prensa por
  nivel), revestimiento refractario (+10 % de cadencia de fundición) y catalizadores de
  refinería (+8 % de rendimiento).
- Operador sin cabeza de la fase 2 reutilizable (`IndustryOperator`): plan de obras,
  ahorro de material para la siguiente obra (para las líneas que lo consumen y pide lo que
  falta a los puestos manuales), topes, ampliación de la línea del cuello de botella y obras
  de almacén y producción.
- Escenario de 72 h frente a un control con solo las líneas de 0.0.11: el tercer día
  fabrica 52 800 cartuchos frente a 29 400 con 50 ciclos manuales frente a 403; los hornos
  funden 528 kg de latón frente a 267 kg del puesto manual; guardado a las 36 h idéntico a
  la partida gemela; 3,6 µs por ciclo con 7 líneas.
- Verificación: 245 pruebas; simulación sin cabeza 59/59.

## 0.0.11: Líneas de prensa automáticas 9 mm / 5.56

- **Tipos de línea en el catálogo** (`lines.json`, `LineDefinition`): LÍNEA DE PRENSA
  AUTOMÁTICA (hasta 3 líneas, 8 máquinas, cambio de utillaje 30 min) y EMPAQUETADORA
  AUTOMÁTICA (2 líneas, 6 máquinas, 15 min). Coste de obra con la primera máquina incluida;
  cada máquina más se encarece ×1,55 / ×1,5. La carga valida puesto, receta por defecto y
  que todo puesto no manual tenga línea.
- **Recetas automáticas**: prensa 9 mm (1 kg latón + 1,8 kg chatarra + 200 fulminantes +
  0,08 kg pólvora → 200 cartuchos en 6 min: embute vainas y conforma puntas en la propia
  línea), prensa 5.56 (con autorización de fusil), cebadora (200 fulminantes en 6 min) y
  empaquetado 9 mm / 5.56 (una caja en 4 min). Los puestos manuales siguen siendo los
  productores primarios del planificador.
- **Autorizaciones**: LÍNEAS DE PRENSA AUTOMÁTICAS tras 3 cajas cerradas; EMPAQUETADORAS tras 6.
- **Operación continua con N máquinas**: cada ciclo carga tantas máquinas como permitan
  material, hueco en almacén y tope de existencias (MARCHA PARCIAL si son menos). Estados EN
  MARCHA, MARCHA PARCIAL, SIN MATERIAL, SIN ESPACIO, EN ESPERA (tope), CAMBIO DE UTILLAJE,
  PARADA POR ORDEN y SIN AUTORIZACIÓN. Una detención real se informa por radio una sola vez
  si dura 20 min de campaña; la reanudación solo si hubo parte.
- **Órdenes del mando**: construir, añadir máquina, cambiar utillaje (el ciclo cargado
  vuelve a almacén y el tope se anula), parar/poner en marcha (el ciclo queda en pausa) y
  tope de existencias en escalones de 5 ciclos de máquina.
- **Pestaña INDUSTRIA**: sección LÍNEAS AUTOMÁTICAS (`LinesModel`, `LinesView`) con obras
  disponibles, tarjetas por línea (barra de ciclo interpolada, entrada/salida por ciclo,
  capacidad por hora de campaña, entregado, utillaje, tope, + MÁQUINA con coste) y resumen.
  El panel de producción de MANDO añade el estado de las líneas y el cuello de botella las
  incluye.
- **Memoria por ciclo**: los puestos manuales detenidos componían su texto de falta en cada
  ciclo (124 B/ciclo en una campaña con muchas detenciones); ahora el texto y el parte se
  componen solo al cambiar el motivo. Las líneas guardan sus textos de estado en caché.
- Entrega de producción común a puestos y líneas (`ProductionDelivery`).
- Escenario sin cabeza de 48 h: la prensa se construye en el minuto 313, cebadora y
  empaquetadora antes de 17 h; el segundo día fabrica 48 000 cartuchos frente a 14 400 del
  control manual y 77 cajas frente a 29 en 48 h; guardado/recarga idénticos a la partida
  gemela; 3,9 µs por ciclo.
- Verificación: 235 pruebas; simulación sin cabeza 52/52.

## 0.0.10: Integración de la fase 1

- **Panel de producción** en la pestaña MANDO (`ProductionDashboardModel`): cartuchos, cajas,
  chatarra y ciclos por hora de campaña (ventana móvil de 60 min, extrapolada al arrancar);
  cajas listas para expedición por calibre con su peso y orden rápida **+1 CAJA** por el
  planificador de cadena; puestos en curso, detenidos y en espera; cuello de botella
  principal (lo que falta y a cuántos puestos detiene, o qué salida no tiene hueco);
  alertas de almacén; cadenas abiertas y ciclos en espera de turno.
- **Telemetría de producción** (`ProductionTelemetry`, una muestra por minuto de campaña en
  un anillo de una hora, sin asignaciones; estado derivado, no se guarda).
- **Diagnóstico básico de cuellos de botella** (`BottleneckAnalysis`): agrega los puestos
  detenidos por artículo y prioriza la causa aguas arriba.
- **Simulación estable en segundo plano**: guardado al perder el foco (máx. uno cada 30 s)
  además de suspensión y cierre; la simulación sigue con la ventana en segundo plano.
- **Memoria por ciclo**: sonda de asignaciones por subsistema en el planificador (diagnóstico
  sin cabeza). La vigilancia de almacenes dejaba 229 B por ciclo (claves de alerta
  concatenadas y enumeradores); ahora 0 B. Simulación completa: ≈2 µs y ≈0 B por ciclo.
- **Escenario integral de la fase 1** (sin cabeza): 72 h de campaña jugadas solo con las
  acciones de los modelos de interfaz, autoguardado a disco, tres reinicios del proceso
  desde disco idénticos a una partida de control, ausencia de 30 min reales con progreso
  fuera de línea, coste por ciclo, memoria y tamaño del archivo.
- Verificación: 218 pruebas; simulación sin cabeza 45/45 (fase 1: 58 cajas en 72 h, 25
  obras, archivo de 73 KB, 1,9 µs y 0,1 B por ciclo).

## 0.0.9: Motor de recetas y transformación

- **Cadena completa en el catálogo** (14 recetas manuales): materia prima (recolección de
  chatarra, requisa de reactivos) → refinado (fundición manual de latón 12 kg → 3 kg,
  nitración de pólvora 1,5 L → 0,5 kg) → subcomponentes (vainas, puntas y fulminantes de
  calibre ligero y de fusil, cajas vacías) → calibre (las prensas 9 mm y 5.56 mm ensamblan
  100 cartuchos desde 100 vainas + 100 puntas + 100 fulminantes + carga de pólvora) → caja
  de suministro (1000 × 9 mm, 840 × 5.56 mm). Base Central arranca con 300 vainas, 300 puntas
  y 400 fulminantes de calibre ligero.
- **Grafo de recetas** (`RecipeGraph`): productores/consumidores por artículo, escalón de la
  cadena, detección de ciclos (reciclado futuro).
- **Calculadora de lista de materiales** (`ProductionPlanner`): ciclos completos exactos por
  fase, existencias descontadas, sobrantes por redondeo, subproductos acreditados, plazo
  máximo por camino crítico y faltas sin medios.
- **Órdenes de cadena** (`PlanOrderCommand`): un pedido abre una orden en el libro de cadenas
  (máx. 8, guardado) y despacha a cada puesto sus ciclos, de la materia prima al producto; lo
  que no cabe en las colas espera turno y lo despacha `ChainDispatchSystem` al liberarse
  hueco. Los planes descuentan lo ya comprometido en cola y en espera. Cadena inviable (fase
  sin autorización): no se ordena nada y se informa con precedencia prioritaria. Anulación de
  lo que espera turno con `ChainCancelCommand`.
- Puestos manuales: el parte de detención por falta de material se emite al cambiar lo que
  falta, no a cada entrega parcial.
- **Planificador de cadena** en la pestaña INDUSTRIA: selector de producto (de caja a
  refinado, solo lo autorizado), cantidad ×1/×5/×10 ciclos, lista de materiales sangrada por
  escalón (NECESARIO · EN BASE · FABRICAR, puesto, ciclos, minutos, sobrante), estado
  VIABLE/INVIABLE, ORDENAR CADENA y órdenes abiertas con progreso y ANULAR ESPERA.
- Verificación: 215 pruebas; simulación sin cabeza 41/41 (24 h de planificador: 13 cadenas,
  13 cajas 9 mm, balance de todos los artículos con desviación 1,3e-13; operador de 8 h: 5
  cajas y prensa 5.56 autorizada en el minuto 174).

## 0.0.8: Almacenes y contenedores

- **Árbol de depósitos en el catálogo** (`storage.json`, `FacilityDefinition`): Base Central
  dispone de PATIO DE ACOPIO (600 kg a granel), PARQUE DE TANQUES (600 L), POLVORÍN
  (1200 kg), PAÑOL DE COMPONENTES (800 kg) y ARCHIVO DE OPERACIONES (sin tope). Cada
  depósito tiene capacidad **compartida** entre sus artículos, medida en kg, L o unidades.
  Validación al cargar: un depósito por clase y ubicación, medida coherente con el artículo
  y cobertura de todas las clases en Base Central.
- **Hueco real por artículo** = mínimo de su cubeta, su **límite de stock** y lo que su
  **prioridad de llenado** permite en el depósito: BAJA hasta el 80 %, NORMAL hasta el 95 %,
  ALTA hasta el 100 % (las cajas de suministro cerradas nacen en ALTA). Todas las entradas
  (producción, asignaciones, transferencias) respetan esa regla; lo que no cabe se
  contabiliza como merma.
- **Límites de stock** (`SetStockLimitCommand`): detienen entradas sin destruir existencias.
  **Prioridades** (`SetFillPriorityCommand`). Ambos se guardan y entran en la huella.
- **Vigilancia de almacenes** (`StorageMonitorSystem`, 1/s): avisos de radio al 80 % (rutina)
  y al 100 % (prioritario) por artículo y por depósito, con histéresis (75 %/97 %) para no
  repetir partes; evento `StorageThresholdCrossed`. Las obras de ampliación amplían cubetas
  y depósito a la vez.
- Producción manual: un puesto se detiene si su salida principal no tiene hueco e indica la
  causa exacta (ALMACÉN LLENO, LÍMITE DE STOCK ALCANZADO, depósito sin espacio para su
  prioridad); los subproductos que no caben se pierden.
- **Pestaña LOGÍSTICA › ALMACENES** (autorizada junto con las obras de almacenamiento):
  depósitos con barra de ocupación verde/ámbar/rojo y estado; por artículo, existencias
  frente a techo real, ritmo, prioridad (ciclo NORMAL → ALTA → BAJA) y límite en pasos del
  10 % de la cubeta, con motivo de bloqueo. La barra superior muestra ya el techo real.
- Verificación: 206 pruebas; simulación sin cabeza 38/38 (recuperación continua: aviso de
  chatarra al 80 % en el minuto 270, patio en aviso en el 318, puesto detenido al 100 % en el
  348; límite, prioridad baja, ampliación del patio a 750 kg y huella idéntica tras guardar;
  refresco de LOGÍSTICA ≈13 µs).

## 0.0.7: Producción manual

- **Recetas en el catálogo** (`recipes.json`, `RecipeDefinition`): entradas y salidas
  exactas por ciclo, puesto, duración, estadística de cadencia y de rendimiento,
  autorización requerida. Validación al cargar: ninguna receta con entradas crea masa; una
  caja de calibre lleva exactamente su dotación (1000 × 9 mm, 840 × 5.56 mm...).
- **Módulo INDUSTRIA** (`Retaguardia.Industry`, C# puro) con seis **puestos manuales**:
  recolección de chatarra (8 kg + 0,25 kg de vainas por salida de 6 s), armado de cajas
  vacías, prensa manual 9 mm y 5.56 mm (100 cartuchos por ciclo), empaquetado 9 mm y 5.56 mm.
- Mecánica de puesto: cola de ciclos (10 por puesto, ampliable), entradas retiradas al
  empezar y salidas entregadas al completar, detención con el detalle de lo que falta o
  por almacén lleno y reanudación automática, anulación de cola, partes de radio por lote.
  Cadencia (`manual.speed`) y rendimiento (`manual.scrap.yield`, `manual.press.yield`) por
  modificadores. Eventos `ProductionCompleted`/`ResourceWasted`; contadores de cartuchos,
  cajas, chatarra recuperada y ciclos; estado guardado y en la huella de determinismo.
- **Pestaña INDUSTRIA** en el Puesto de Mando: tarjetas por grupo con entrada/salida, barra
  de ciclo interpolada a la tasa de cuadro, estado (EN CURSO / DETENIDO / SIN AUTORIZACIÓN),
  cola, órdenes ×1/×5/×10 y ANULAR COLA, destello en cada entrega.
- Progresión: pestaña INDUSTRIA autorizada desde el inicio; **prensa de calibre de fusil**
  autorizada al cerrar 2 cajas; nueva obra **RELEVOS DE DOTACIÓN** (+5 ciclos de cola por nivel).
- Núcleo: `ServiceRegistry.Alias<T>()` y contrato `IUnlockQuery` para consultar
  autorizaciones sin depender de Progresión.
- Verificación: 198 pruebas; simulación sin cabeza 32/32 (8 h de taller con operador
  automático: 5100 cartuchos, 4 cajas, prensa 5.56 autorizada en el minuto 166, huella
  idéntica tras guardar a mitad de ciclo).

## 0.0.6: Puesto de Mando (interfaz base)

- **Modelos de vista en C# puro** (`Retaguardia.Presentation`, sin motor): barra de
  existencias con umbrales (ámbar ≥80 %, rojo al 100 %, vacío), reloj y cadencia, consola
  de radio (reconstrucción solo con partes nuevos, filtros TODO/PRIORITARIOS/CRÍTICOS,
  alerta pendiente), pestañas habilitadas por autorizaciones con motivo de bloqueo, página
  MANDO (situación, autorizaciones con porcentaje de avance, obras con estado y coste) y
  página ARCHIVO (estado del archivo, último arranque, parte de ausencia).
- **Puesto de Mando en UI Toolkit construido en C#** (`Retaguardia.UI`): se crea solo al
  pulsar Play; panel a escala de pantalla (referencia 1920×1080) sobre papel cuadriculado;
  barra superior con indicadores, ritmo y llenado; columna de pestañas F1–F6; consola de
  radio inferior coloreada por precedencia con seguimiento del último parte; órdenes
  AUTORIZAR OBRA y GUARDAR AHORA por la cola de comandos; ESPACIO pausa, 1/2/3 cadencia.
- Tema militar oscuro (oliva, ámbar, rojo de alerta) en `CommandCenter.uss` + tema
  `CommandCenterTheme.tss`; fuente monoespaciada IBM Plex Mono (OFL 1.1) incluida.
- Condiciones de autorización en lenguaje de mando ("CHATARRA EN BASE: 60 KG",
  "NOCHES RESISTIDAS: 1") en lugar de claves internas.
- Herramientas: `unity_meta.py` admite metas generados por el Editor para hojas de estilo y
  recursos bajo `Resources/`; `bump_version.py` actualiza también el README.
- Verificación: 186 pruebas; simulación sin cabeza 28/28 (vista emulada a 60 cuadros/s:
  ≈1 µs por cuadro y ≈70 µs por refresco lento; consola reconstruida 3 veces en 10 800
  cuadros); capa Unity (Bootstrap + UI) compilada contra los módulos de Unity sin avisos.

## 0.0.5: Bus de eventos desacoplado y autorizaciones

- **EventBus** en el núcleo (`Core.Events`): eventos struct tipados, sin asignaciones en
  régimen estable. Suscriptores de simulación síncronos y deterministas (orden de
  suscripción, protección contra cascadas de más de 16 niveles) y **búferes de
  presentación** circulares que la UI/audio vacían por cuadro sin ejecutar código dentro
  del ciclo.
- **Contratos de eventos compartidos** para que ningún módulo dependa de otro:
  `ProductionCompleted`, `ShipmentDispatched`, `ShipmentDelivered`, `ShipmentIncident`,
  `CombatImpact`, `SectorAlert` (VERDE/ÁMBAR/ROJO/CRÍTICO/CAÍDO), `UnlockGranted`,
  `UpgradeCompleted`, `StorageThresholdCrossed`, `ResourceWasted`, `DayPhaseChanged`.
- Publicadores operativos: calendario (fases), Intendencia (excedente perdido), obras
  (mejora completada).
- **Contadores de campaña** (`CampaignCounters`): persistentes y en la huella de estado
  (jornadas, noches, obras, autorizaciones); base para estadísticas y condiciones.
- **Autorizaciones del Alto Mando** (`unlocks.json` + `UnlockState`/`UnlockSystem`):
  condiciones por existencias, material recibido, contadores, día, nivel de mejora u otra
  autorización; evaluación determinista cada segundo y antes de cada orden de obra; parte
  PRIORITARIO al concederse; progreso por condición para la UI. Las mejoras pueden exigir
  una autorización (estado `Locked`).
- Autorizaciones iniciales: obras de almacenamiento (60 kg de chatarra en base),
  cuadrillas de recuperación (150 kg recibidos), guardia nocturna (primera noche).
- Verificación: 179 pruebas; simulación sin cabeza 21/21 conformes.

## 0.0.4: Serialización, autoguardado y progreso fuera de línea

- **Instantánea del núcleo** (`Core.Persistence.GameSnapshot`): ciclo, flujos de azar
  (estado xoshiro en hexadecimal), participantes y los últimos 256 partes de radio.
  `GameManager.StartFromSnapshot` restaura tras inicializar subsistemas y reanuda con
  parte "REANUDACIÓN DE OPERACIONES".
- **Contrato `ISaveParticipant`** descubierto automáticamente en subsistemas y servicios:
  calendario, contabilidad de Intendencia, existencias por ubicación (por clave de
  artículo, no por índice) y niveles de mejora (los modificadores se reconstruyen).
- **`save.json` versionado** con esquema, versión de juego, fecha UTC, hora de campaña,
  semilla, motivo y suma de control FNV-1a. Escritura atómica con respaldo `.bak`.
- **Recuperación ante corrupción**: archivo truncado o editado → respaldo; si ambos fallan,
  se aparta como `save.corrupt.*.json` y se inicia campaña nueva con parte INMEDIATO.
- **Migraciones** encadenadas por esquema; partidas de esquema futuro rechazadas.
- **Autoguardado** por tiempo real (60 s), al suspender y al salir; guardado manual con
  parte de radio. El autoguardado no ensucia la consola de radio.
- **Progreso fuera de línea**: la ausencia se simula a x1 con el motor determinista hasta
  24 h; parte de ausencia con balance de existencias. Durante la recuperación solo los
  partes INMEDIATO/FLASH llegan a consola (umbral de destinos en `MilitaryLog`).
- Host de Unity: carga al arrancar desde `persistentDataPath/Saves/save.json`, autoguardado,
  menú contextual "Guardar campaña ahora" / "Borrar archivo de campaña".
- Nuevo ensamblado `Retaguardia.SaveSystem`.
- Verificación: 171 pruebas (ida y vuelta con huella idéntica y futuro idéntico, ausencia
  equivalente a juego continuo, límite de ausencia, respaldo, cuarentena, suma de control,
  migraciones, disco real); simulación sin cabeza 19/19 conformes.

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
