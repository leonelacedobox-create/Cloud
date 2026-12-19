# Módulo GUARDADO

**Estado:** contrato definido en 0.0.1. Implementación en 0.0.4.

## Responsabilidad
Serialización del estado de partida (`save.json` versionado), migración entre
versiones, autoguardado, cálculo de progreso offline y exportación/importación (0.0.83).

## Reglas de arquitectura
- Ensamblado `Retaguardia.SaveSystem` en C# puro; el acceso a disco se inyecta desde el host.
- Guarda el ciclo completado, la semilla y el estado de cada flujo de azar
  (`SimulationContext.RandomStreams`, `RandomState`) para que cargar y continuar sea
  determinista.
- La versión de formato se deriva de `GameVersion`; cada cambio de formato añade una migración.
- Tras cargar, la huella `GameManager.ComputeStateHash()` debe coincidir con la guardada.
- El progreso offline se calcula con `GameManager.Step`, nunca extrapolando tasas a mano.
