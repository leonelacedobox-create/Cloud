# Módulo DATOS

**Estado:** contrato definido en 0.0.1. Catálogos completos en 0.0.3.

## Responsabilidad
Definiciones estáticas de juego: recursos, calibres (9mm, 5.56mm, 7.62mm, 12.7mm,
cohetes AT, mortero), vehículos, sectores, recetas y mejoras.

## Reglas de arquitectura
- Dos capas: definiciones en C# puro (`Retaguardia.Data`, sin motor) y autoría en Unity
  mediante ScriptableObjects que se traducen a esas definiciones al arrancar
  (mismo patrón que `GameConfigAsset` → `GameConfig`).
- Las definiciones son inmutables en ejecución y se identifican por claves estables
  (`"cal.762"`), nunca por índice ni por referencia de objeto de Unity.
- Todo catálogo debe poder cargarse también desde JSON para la simulación sin cabeza.
