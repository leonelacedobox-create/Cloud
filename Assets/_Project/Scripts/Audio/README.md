# Módulo AUDIO

**Estado:** contrato definido en 0.0.1. Ajustes de audio desde 0.0.71; red de audio en 0.0.72.

## Responsabilidad
Ambiente de radio (estática, teletipo), clic mecánico de prensas, alertas graves de
reserva crítica, mezcla por canal.

## Reglas de arquitectura
- Ensamblado `Retaguardia.Audio` (Unity), solo presentación.
- Reacciona a eventos y a la precedencia de los partes (`Precedence.Immediate` y
  `Precedence.Flash` disparan alertas); nunca altera el estado de simulación.
- Volumen general, volumen de señales, silencio y sonido sin foco son ajustes de mando (0.0.71,
  `set.audio.*`, archivados en `ajustes.json`); la consola los aplica a `AudioListener` y a la
  fuente de las señales de alerta.
