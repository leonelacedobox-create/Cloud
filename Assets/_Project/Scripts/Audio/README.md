# Módulo AUDIO

**Estado:** contrato definido en 0.0.1. Sistema completo en 0.0.74.

## Responsabilidad
Ambiente de radio (estática, teletipo), clic mecánico de prensas, alertas graves de
reserva crítica, mezcla por canal.

## Reglas de arquitectura
- Ensamblado `Retaguardia.Audio` (Unity), solo presentación.
- Reacciona a eventos y a la precedencia de los partes (`Precedence.Immediate` y
  `Precedence.Flash` disparan alertas); nunca altera el estado de simulación.
- Volumen por canal mediante AudioMixer; ajustes persistidos por el sistema de opciones (0.0.78).
