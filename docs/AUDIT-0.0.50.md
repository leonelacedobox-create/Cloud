# Auditoría de rendimiento · checkpoint 0.0.50

Escenario: iPhone 13 emulado, **CPU 4× más lenta** (gama media), datos de 1 año:
365 pesajes, 365 días × 3 comidas con macros, 300 carreras, 500 series de fuerza (~330 KB en `localStorage`).

| Métrica (CPU 4×) | Antes | Después |
|---|---|---|
| Carga del HUD (hasta "Curva de peso") | 330–420 ms | 290–410 ms (ruido) |
| Toque "+250 ml" → pintado | 45–74 ms | 22–48 ms |
| Cambio a Historial (300 carreras) | 163–190 ms | lista paginada de a 25 |
| Fuentes en `dist/` | 5 subconjuntos | sólo latino (40 KB) |

## Cuellos de botella encontrados (perfil de CPU) y arreglos

1. **Fechas**: `addDays`/`daysBetween` creaban `Date` locales en cada paso de los bucles
   (libro de 365 días, racha, deuda, calendario). → aritmética de calendario en UTC.
2. **Búsquedas lineales por día**: `activityOn` y `strengthDay` recorrían todas las carreras/series
   por cada día evaluado. → índice por fecha memoizado por referencia (`core/time/byDate.ts`).
   `weightAt` → búsqueda binaria.
3. **Serialización en el toque**: cada cambio reserializaba y escribía el store completo (`days` ≈ 250 KB)
   dentro del evento. → escritura diferida y agrupada (60 ms), forzada en `pagehide`/oculto y antes de exportar.
4. **Cálculo repetido**: 7 tarjetas del HUD recalculaban la misma disciplina. → memo compartido
   (`disciplineOf`, `useChallenges`).
5. **Código muerto**: placeholders `Offline`/`ReservedSlot` y helpers sin uso eliminados.

Pendiente para 0.0.86–0.0.95: compactar días viejos, rutas GPS de cientos de carreras,
lazy-load de pantallas y medidor de cuota de almacenamiento.

Medición: Playwright + CDP (`Emulation.setCPUThrottlingRate`, `Profiler`).
