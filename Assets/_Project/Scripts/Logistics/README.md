# Módulo LOGÍSTICA

**Estado:** contrato definido en 0.0.1. Sin código hasta su versión de entrada.

## Responsabilidad
Almacenes y contenedores (0.0.8), paletización (0.0.19), red de rutas, flota y
convoyes (0.0.26 – 0.0.40): todo lo que mueve material desde la retaguardia hasta
los sectores.

## Reglas de arquitectura
- Ensamblado `Retaguardia.Logistics` en C# puro (`noEngineReferences: true`).
- Depende de `Retaguardia.Core` (y de `Retaguardia.Data` cuando exista). Nunca de UI ni de Unity.
- Sus subsistemas se ejecutan en la fase `SimulationPhase.Logistics`.
- Riesgo en ruta, emboscadas y averías solo con `SimulationContext.GetRandomStream("log.*")`.
- Comunica cambios por el EventBus (0.0.5) y emite partes en la red `LogChannel.Logistics`.
- Se instala mediante un `IGameModule` registrado en `GameComposition`.
