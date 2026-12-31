# Módulo ARCHIVO DE CAMPAÑA (`Retaguardia.SaveSystem`)

**Estado:** operativo desde 0.0.4.

## Responsabilidad
- `save.json` versionado: `{format, schema, gameVersion, savedAtUtc, campaignTime, tick,
  seed, reason, checksum, game}`. `game` es la instantánea del núcleo
  (`Core.Persistence.GameSnapshot`): ciclo, flujos de azar, participantes, historial de radio.
- Desde 0.0.56 el archivo se escribe en JSON compacto (sin sangría, unas 2,7 veces menor); los
  archivos con sangría de versiones anteriores se leen igual.
- Integridad: suma FNV-1a de la serialización compacta de `game`. Archivo alterado o
  truncado → se intenta `save.json.bak`; si también falla, se aparta como
  `save.corrupt.<fecha>.json` y se inicia campaña nueva sin destruir nada.
- Escritura atómica (temporal + sustitución) con rotación del respaldo.
- Migraciones encadenadas por esquema (`SaveMigrator`); una partida de esquema posterior
  se rechaza.
- Autoguardado por tiempo real (60 s por defecto), al suspender y al salir.
- Progreso fuera de línea: el tiempo real ausente se simula a x1 con el mismo motor
  determinista, con límite (24 h por defecto). Resultado idéntico a haber jugado.

## Exportación e importación (0.0.83)
- `CampaignCode`: código de campaña `RTG1.` + Base64 URL sin relleno de [longitud 4 B][CRC-32 4 B]
  [longitud comprimida 4 B][DEFLATE] del archivo de partida en UTF-8 (≈28 % del archivo: unos 50-70 KB a
  las cuatro jornadas). La cabecera dice cuántos caracteres siguen: el lector salta espacios, saltos de
  línea, relleno y marcas de cita de correo, acepta el alfabeto Base64 normal, ignora el texto alrededor y
  acepta también el archivo de partida en JSON tal cual. Nunca descomprime más de lo declarado ni de 32 MB.
  `Sheet` da la hoja de exportación (cabecera legible y líneas de 76); `Fingerprint`, la huella para cotejar.
- `CampaignTransfer.Inspect` → `TransferPreview`: decodifica y valida (CRC, suma de control, formato,
  esquema; uno posterior se rechaza) y lee la cabecera sin arrancar nada.
- `SaveGameService.ExportCode`: código de la partida en curso, sin escribir ranura. `Import`: aparta
  primero la campaña en curso en la ranura `save-previa` (si no puede, no sigue), carga la importada SIN
  cómputo de ausencia y la escribe en la principal; `LoadOutcome.ImportedFrom` dice de dónde vino. Recuperar
  la apartada es otra importación: intercambia las dos. `PreviousRevision` sube con cada escritura de la
  apartada para que la consola solo la relea al cambiar.
- `CampaignFileStore`: carpeta de exportación (`persistentDataPath/Exports`): hojas `.rtg` con nombre
  `RTG_<semilla>_<hora>_<fecha UTC>.rtg`, escritas en temporal y renombradas, sin sobrescribir; lista y lee
  `.rtg`, `.json` y `.txt` por nombre sencillo dentro de la carpeta, con tope de 64 MB.

## Ajustes de mando (0.0.71, `Settings/`)
- `CommandSettings`: valores de los ajustes de `settings.json` (interruptor, cifra, lista, atajo) con
  revisión, marca de cambios y lecturas sin asignaciones; reasignación de atajos por intercambio; ESC
  reservada; restablecer ajuste, sección o todo.
- `SettingsService`: archivo `ajustes.json` aparte de la campaña (`persistentDataPath/Settings`), con
  `{schema, values}` y solo lo que se aparta del reglamento. Carga: sin archivo, reglamento; con
  valores inadmisibles, se reparan con aviso (REPARADOS); archivo ilegible, se lee el respaldo y se
  reescribe (DEL RESPALDO); sin respaldo o de esquema ajeno, se aparta (`ajustes.corrupt.<fecha>.json`)
  y rige el reglamento. `Report()` da el parte de carga a la radio.
- Los ajustes no son estado de simulación: no entran en `save.json` ni en la huella.

## Instrucción inicial (0.0.76, `Instruction/`)
- `InstructionRecord`: estado de cada paso (pendiente, cumplido u omitido) con su hora de campaña,
  cierre por el mando, revisión y marca de cambios. `Restore` descarta con aviso los pasos retirados del
  catálogo, los estados desconocidos, las anotaciones repetidas y las ilegibles.
- `InstructionService`: archivo `instruccion.json` junto a `ajustes.json`, `{schema, closed, steps}`, con
  la misma carga que los ajustes (respaldo, reparación y cuarentena). Lo carga `GameManagerHost` al
  arrancar y la consola lo archiva en cuanto se anota un paso y al salir. No entra en `save.json`.

## Contrato para módulos
Todo estado persistente implementa `Core.Persistence.ISaveParticipant` (clave estable,
`CaptureState`/`RestoreState`) y se registra como subsistema o servicio del contexto: el
núcleo lo descubre solo. Datos retirados del catálogo se omiten con aviso, nunca con
excepción. Lo derivable (modificadores, capacidades calculadas) se reconstruye, no se guarda.
Desde 0.0.73 el libro de guardia (`core.watchbook`) viaja con la campaña: anotaciones ilegibles o repetidas
se descartan con aviso y nunca se pasa de 24.
Desde 0.0.74 el registrador de tendencias (`sim.trends`) guarda cada resolución (último minuto, número de
muestras y, por serie, las muestras como texto `float` "R" separado por comas, vacío en los huecos, y la
lectura anterior de los ritmos): unos 40 KB. Al cargar, una resolución retirada o con otro intervalo pierde
su historia con aviso; con menos casillas se quedan las más recientes; las series retiradas y las muestras
ilegibles se avisan y quedan en blanco.
