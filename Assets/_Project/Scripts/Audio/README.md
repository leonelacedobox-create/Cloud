# Módulo AUDIO

**Estado:** red de audio táctica operativa desde 0.0.72 (catálogo `audio.json`, síntesis y director en C# puro,
reproductor en la consola). Ajustes de audio desde 0.0.71.

## Responsabilidad
Ambiente de radio (estática, teletipo), clic mecánico de prensas, alertas graves de
reserva crítica, mezcla por canal.

## Reglas de arquitectura
- Ensamblado `Retaguardia.Audio` (Unity), solo presentación.
- Reacciona a eventos y a la precedencia de los partes (`Precedence.Immediate` y
  `Precedence.Flash` disparan alertas); nunca altera el estado de simulación.
- Volumen general, volumen de cada canal, silencio y sonido sin foco son ajustes de mando (0.0.71,
  `set.audio.*`, archivados en `ajustes.json`); el volumen general y el silencio van a `AudioListener` y
  el de cada canal a su ganancia en el director (0.0.72).

## Red de audio táctica (0.0.72)
Todo sonido del puesto sale de datos y se sintetiza en el arranque: no hay archivos de audio.

| Pieza | Capa | Papel |
|---|---|---|
| `audio.json` | Datos | Canales (`Bus`), señales (`Cue`), disparadores por parte de radio (`Trigger`) y lechos de ambiente (`Ambient`). |
| `AudioDefinition`, `AudioCatalog` | Datos | Definición y catálogo resuelto (índices de canal y de señal, disparadores por prioridad, señal de cada tono de alerta). |
| `AudioValidator` | Datos | Coherencia de la red (ver `Data/README.md`). |
| `AudioSynth` | Presentación (C# puro) | Sintetiza cada señal en muestras: senoidal, cuadrada, triangular, diente de sierra o ruido; envolvente, barrido exponencial, armónico y repeticiones; banda de radio (300–3400 Hz) o de graves (220 Hz); bucles sin salto en el enlace; pico normalizado a la ganancia de la señal; ruido sembrado por la clave (determinista). |
| `AudioDirector` | Presentación (C# puro) | Decide qué suena en cada cuadro (detalle abajo). Sin asignaciones por cuadro. |
| `TacticalAudioPlayer` | UI (Unity) | Una `AudioSource` por canal para las señales sueltas y una en bucle por lecho; aplica las ganancias del director. |

Canales, de más a menos rango: SEÑALES DE ALERTA (`set.audio.alerts`), RED DE RADIO (`set.audio.radio`),
PUESTO DE MANDO (`set.audio.console`) y AMBIENTE (`set.audio.ambient`). Cada canal tiene voces simultáneas y
una atenuación que impone a los de menos rango mientras suena (la alerta deja la radio y el ambiente al 30 %).

El director:
- Toma la señal pendiente del tablero de alertas (`AlertBoardModel.TryTakeCue`) y la hace sonar por el canal
  de alertas; con una Z sin acuse y el puesto sin silenciar repite la señal triple cada 8 s.
- Oye los partes nuevos del registro (nunca el historial al enlazar, tampoco tras el repliegue) y elige el
  primer disparador que casa por red, precedencia y texto; cada disparador respeta su espera, cada canal
  admite un disparo por cuadro (gana el de más prioridad) y no pasa de sus voces.
- Mide una vez por minuto de campaña el tráfico de la última hora por red: la maquinaria sigue a la red de
  industria y el fuego del frente a la de combate; la estática es constante. Los niveles se suavizan.
- `Request` sirve las señales del propio puesto (pulsación de los mandos).
- Nunca toca la simulación: la huella de la partida es idéntica con y sin red de audio.
