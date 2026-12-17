import type { AuditInput, AuditIssue } from '@/core/audit/audit';
import { isSimId } from './generate';

const dm = (d: string) => `${d.slice(8, 10)}/${d.slice(5, 7)}`;

/**
 * Registros generados por el modo simulación que quedaron en datos reales (por ejemplo, al combinar un respaldo
 * exportado en simulación). Se reconocen por el prefijo del id; pesajes, medidas y antojos no llevan id y no se
 * pueden separar (por eso importar un respaldo de simulación pide confirmación).
 */
export function simIssues(i: AuditInput): AuditIssue[] {
  const out: AuditIssue[] = [];
  const add = (store: AuditIssue['store'], ref: string, what: string, sub?: string) =>
    out.push({ store, ref, ...(sub ? { sub } : {}), problem: `Dato de prueba de la simulación: ${what}`, fix: 'remove', kind: 'sim' });
  for (const r of i.runs) if (isSimId(r.id)) add('runs', r.id, `carrera del ${dm(r.date)}`);
  for (const s of i.strength) if (isSimId(s.id)) add('strength', s.id, `serie de fuerza del ${dm(s.date)}`);
  for (const w of i.workouts ?? []) if (isSimId(w.id)) add('workouts', w.id, `${w.label} del ${dm(w.date)}`);
  for (const c of i.caffeine ?? []) if (isSimId(c.id)) add('caffeine', c.id, `cafeína del ${dm(c.date)}`);
  for (const p of i.pains ?? []) if (isSimId(p.id)) add('pains', p.id, `dolor del ${dm(p.date)}`);
  for (const g of i.gallery ?? []) if (isSimId(g.id)) add('gallery', g.id, `foto del ${dm(g.date)}`);
  for (const [day, d] of Object.entries(i.days)) for (const f of d.food) if (isSimId(f.id)) add('days', day, `comida del ${dm(day)}${f.label ? ` (${f.label})` : ''}`, f.id);
  return out;
}

/** Resumen por tipo para mostrar: «12 carreras · 40 comidas…». */
export function simSummary(xs: readonly AuditIssue[]): string {
  const n = (s: AuditIssue['store']) => xs.filter((x) => x.kind === 'sim' && x.store === s).length;
  const parts: [number, string, string][] = [
    [n('runs'), 'carrera', 'carreras'],
    [n('days'), 'comida', 'comidas'],
    [n('strength'), 'serie de fuerza', 'series de fuerza'],
    [n('workouts'), 'sesión', 'sesiones'],
    [n('caffeine'), 'dosis de cafeína', 'dosis de cafeína'],
    [n('pains'), 'dolor', 'dolores'],
    [n('gallery'), 'foto', 'fotos'],
  ];
  return parts
    .filter(([v]) => v > 0)
    .map(([v, one, many]) => `${v} ${v === 1 ? one : many}`)
    .join(' · ');
}
