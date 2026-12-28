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

## Contrato para módulos
Todo estado persistente implementa `Core.Persistence.ISaveParticipant` (clave estable,
`CaptureState`/`RestoreState`) y se registra como subsistema o servicio del contexto: el
núcleo lo descubre solo. Datos retirados del catálogo se omiten con aviso, nunca con
excepción. Lo derivable (modificadores, capacidades calculadas) se reconstruye, no se guarda.
