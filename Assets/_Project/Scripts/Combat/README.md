# Módulo COMBATE

**Estado:** contrato definido en 0.0.1. Sin código hasta su versión de entrada.

## Responsabilidad
Sectores del perímetro, guarniciones y escuadras, oleadas, consumo de munición por
arma, integridad de fortificaciones, caída y recaptura de sectores (0.0.41 – 0.0.55).

## Reglas de arquitectura
- Ensamblado `Retaguardia.Combat` en C# puro (`noEngineReferences: true`).
- Depende de `Retaguardia.Core` y `Retaguardia.Data`. No depende de Logística: recibe
  suministros a través de contratos/eventos, no de referencias directas.
- Subsistemas en las fases `SimulationPhase.Frontline` y `SimulationPhase.Resolution`.
- Composición de oleadas y bajas solo con flujos `SimulationContext.GetRandomStream("cmb.*")`.
- Partes en la red `LogChannel.Combat`; bajas con nombre y rango, tono seco y sin dramatismo.
