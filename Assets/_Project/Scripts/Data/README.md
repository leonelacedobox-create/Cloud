# Módulo DATOS (`Retaguardia.Data`)

**Estado:** operativo desde 0.0.3.

## Responsabilidad
Definiciones estáticas e inmutables de diseño: artículos (recursos, subcomponentes,
munición suelta, cajas de suministro), calibres, vehículos, sectores y mejoras. En
versiones posteriores: recetas, máquinas, red de rutas, escuadras, amenazas, doctrina.

## Reglas
- **JSON como fuente única de verdad** en `Assets/_Project/Resources/Retaguardia/Catalog/`.
  Se eligió JSON frente a ScriptableObjects porque el catálogo debe cargarse igual en
  Unity, en pruebas y en la simulación sin cabeza, ser legible en revisiones de código y
  validarse sin Editor. Unity lo lee como `TextAsset` vía `Resources`.
- Claves estables con prefijo de familia (`res.`, `cmp.`, `ammo.`, `box.`, `cal.`, `veh.`,
  `sec.`, `upg.`). La lógica solo referencia claves de `ItemKeys` y `StatKeys`.
- `CatalogLoader` valida todo y devuelve **todos** los errores a la vez
  (`CatalogException.Errors`). Un catálogo inválido impide arrancar la partida.
- Sin referencias a otros módulos de juego: solo `Retaguardia.Core`.
