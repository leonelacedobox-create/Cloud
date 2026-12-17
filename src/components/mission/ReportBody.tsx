import { Changed } from '@/components/ui/Changed';
import type { FieldReport, ReportStatus, ReportTone } from '@/core/report/fieldReport';

export const REPORT_BADGE: Record<ReportStatus, string> = { ok: 'Cumplido', fail: 'Perdido', risk: 'Zona roja', open: 'En curso', void: 'Sin datos' };
const BADGE_TONE: Record<ReportStatus, string> = {
  ok: 'border-ok text-ok',
  fail: 'border-alert bg-alert text-void',
  risk: 'border-alert text-alert',
  open: 'border-active text-active',
  void: 'border-line text-dim',
};
const TONE: Record<ReportTone, string> = { ok: 'text-ok', alert: 'text-alert', active: 'text-active', dim: 'text-dim' };
const km1 = (v: number) => v.toLocaleString('es-AR', { minimumFractionDigits: 1, maximumFractionDigits: 1 });

/** Cuerpo del reporte de campo: estado, titular, líneas, objetivos y órdenes. `live` = día en curso. */
export function ReportBody({ rep, date, streak, live }: { rep: FieldReport; date: string; streak?: number; live: boolean }) {
  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
        <span className="text-[0.625rem] font-bold uppercase tracking-[0.15em] text-dim">
          {rep.title} · {date}
        </span>
        <Changed value={rep.status} anim={rep.status === 'ok' ? 'ring' : 'pop'} className={`border px-1.5 py-0.5 text-[0.625rem] font-black uppercase tracking-[0.15em] ${BADGE_TONE[rep.status]}`}>
          {REPORT_BADGE[rep.status]}
        </Changed>
      </div>
      <p className={`mt-2 text-sm font-bold leading-snug ${rep.status === 'ok' ? 'text-ok' : rep.status === 'fail' || rep.status === 'risk' ? 'text-alert' : 'text-ink'}`}>{rep.headline}</p>

      <dl className="mt-3 border-t border-line">
        {rep.lines.map((l) => (
          <div key={l.id} className="flex min-h-9 items-baseline justify-between gap-3 border-b border-line py-1.5" data-report-line={l.id}>
            <dt className="shrink-0 text-[0.625rem] uppercase tracking-[0.15em] text-dim">{l.label}</dt>
            <dd className={`min-w-0 text-right text-xs font-bold tabular-nums ${TONE[l.tone]}`}>
              <Changed value={l.value} anim="flash">
                {l.value}
              </Changed>
            </dd>
          </div>
        ))}
      </dl>

      <div className="mt-2 flex flex-wrap items-baseline justify-between gap-x-3 text-[0.625rem] font-bold uppercase tracking-[0.15em]">
        <Changed value={rep.score.done} className={rep.score.done === rep.score.total ? 'text-ok' : rep.score.done >= 3 ? 'text-active' : 'text-alert'}>
          Objetivos {rep.score.done}/{rep.score.total}
        </Changed>
        {streak !== undefined && <span className={streak > 0 ? 'text-ok' : 'text-dim'}>Racha {streak} d</span>}
        {rep.penaltyKm > 0 && (
          <span className="text-alert" data-report-debt>
            {live ? 'Si cerrás así' : 'Deuda'} +{km1(rep.penaltyKm)} km
          </span>
        )}
      </div>

      {rep.pending.length > 0 && (
        <div className="mt-3 border-l-2 border-active bg-void px-2.5 py-2">
          <p className="text-[0.5625rem] font-bold uppercase tracking-[0.2em] text-active">Órdenes pendientes</p>
          <ol className="mt-1 space-y-1">
            {rep.pending.map((p, i) => (
              <li key={p} className="flex gap-2 text-xs leading-snug text-ink">
                <span className="shrink-0 font-bold tabular-nums text-active">{i + 1}.</span>
                <span className="min-w-0">{p}</span>
              </li>
            ))}
          </ol>
        </div>
      )}
    </>
  );
}
