# Módulo INTERFAZ

**Estado:** contrato definido en 0.0.1. Centro de Mando en 0.0.6.

## Responsabilidad
Capa de presentación: barra de recursos, consola de radio, pestañas, fábrica,
mapa logístico, monitor de frente, doctrina.

## Reglas de arquitectura
- Ensamblado `Retaguardia.UI` (Unity). Es el único lugar, junto con `Bootstrap`, donde
  se permiten MonoBehaviours.
- Solo lee estado del núcleo y envía órdenes mediante `GameManager.Enqueue(ISimCommand)`;
  nunca modifica el estado de simulación directamente.
- Refresco desacoplado de la simulación (sin trabajo por ciclo en la UI).
- Consola de radio alimentada por `MilitaryLog` (`ILogSink` + `Query` con `LogFilter`).
- Tono: militar, seco, monoespaciado; sin humor ni exclamaciones.
