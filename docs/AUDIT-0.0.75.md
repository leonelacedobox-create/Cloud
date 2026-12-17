# Auditoría 0.0.75: respaldo e importación (cierre de 0.0.71–0.0.75)

## Qué se entregó

| Versión | Pieza |
|---|---|
| 0.0.71 | Importar respaldo: validación del archivo y de cada clave con el parse/migración de su propio store, vista previa «ahora vs respaldo», reemplazo total atómico; también desde el alta («Tengo un respaldo») |
| 0.0.72 | Deshacer importación: copia exacta de lo previo en una bóveda IndexedDB, fuera de la cuota de localStorage |
| 0.0.73 | Combinar (modo por defecto si hay misión): suma historial sin perder nada del teléfono |
| 0.0.74 | Copias automáticas diarias en la bóveda (quedan 3), restaurables con la misma hoja |
| 0.0.75 | Aviso «Respaldo vencido» una vez por semana vencida (7, 14, 21… días sin exportar) |

## Garantías (y dónde se prueban)

- **Nada se escribe sin validar.** Cada clave pasa por `store.validate`, que usa el mismo `parse` con el que el store
  lee del disco, así que la misma regla decide qué carga la app y qué acepta la importación. Una clave dañada o de
  una versión más nueva bloquea todo; no hay importaciones a medias. (`restore.test.ts`, `persisted.test.ts`)
- **Migraciones.** El sobre del respaldo se escribe tal cual (`{v, data}`); cada store migra al leer, igual que con
  sus propios datos viejos. Un perfil v1 importado en la app v2 carga migrado. (`restore.test.ts`)
- **Atómico.** Si la cuota se llena a mitad de la escritura, se restaura lo que había clave por clave.
  (`restore.test.ts`: cuota simulada en la 2.ª escritura → storage idéntico al original)
- **Deshacible.** Antes de reemplazar o combinar se guarda una copia en IndexedDB. Si hay misión y esa copia no se
  puede guardar, no se importa.
- **Nunca durante una carrera.** Importar, deshacer y la copia automática esperan a que termine (`updateAllowed`).

## Verificado de punta a punta (Playwright, build de producción)

| Escenario | Resultado |
|---|---|
| Exportar (52 carreras, 61 pesajes, 37 días) → teléfono nuevo → «Tengo un respaldo» → reemplazar | localStorage idéntico al de origen, aviso «Respaldo importado», vuelve al HUD |
| Archivo con perfil roto | Bloqueado: «El respaldo no trae un perfil válido», sin cambios |
| Respaldo viejo y más chico sobre un teléfono con más datos | «▼ 40 / ▼ 10» en rojo y «Perdés 21 pesajes, 42 carreras» antes de confirmar |
| Reemplazar → deshacer | Storage original exacto (0 claves distintas), aviso «Importación deshecha» |
| Restaurar en el alta → deshacer | Vuelve al alta con 0 claves |
| Combinar (10 pesajes propios + 61 del respaldo, 5 días en común) | 66 pesajes, 52 carreras, perfil del teléfono intacto; deshacer exacto |
| Copias automáticas con 3 viejas | Se escribe la de hoy y se borra la más vieja; abrir una ofrece combinar o reemplazar |
| Respaldo de hace 15 días | Un solo aviso «Respaldo vencido · 14+ días», guardado en la bitácora; no se repite al recargar |

Ningún escenario tuvo errores de consola. Tests: 80 archivos, 306 casos.

## Límites conocidos

- Las copias automáticas viven en el mismo teléfono: sirven si algo se rompe, no si se pierde el teléfono.
  Por eso existe el aviso semanal de exportar.
- Combinar une historial; no resuelve dos misiones distintas. El perfil del teléfono manda y el del respaldo se ignora.
- iOS puede borrar IndexedDB y localStorage de un sitio no instalado tras 7 días sin uso (ITP). Instalada en la
  pantalla de inicio no aplica. Ya se pide almacenamiento persistente (0.0.60).
