import { useState } from 'react';
import { HudFrame, type HudAccent } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { Segmented } from '@/components/ui/Segmented';
import { LazyShareSheet as ShareSheet } from '@/components/share/LazyShareSheet';
import { APP_VERSION } from '@/config/app';
import { reportText, type ReportStatus, type ReportTone } from '@/core/report/fieldReport';
import type { CardSpec } from '@/core/share/cards';
import { useStore } from '@/core/storage/persisted';
import { addDays, dayKey, fmtDay } from '@/core/time/dates';
import { useDiscipline } from '@/state/ledger';
import { notify } from '@/state/notify';
import { mottoOf, phrasesStore } from '@/state/phrases';
import { reportFor } from '@/state/report';

const ACCENT: Record<ReportStatus, HudAccent> = { ok: 'ok', fail: 'alert', risk: 'alert', open: 'active', void: 'line' };
const BADGE: Record<ReportStatus, string> = { ok: 'Cumplido', fail: 'Perdido', risk: 'Zona roja', open: 'En curso', void: 'Sin datos' };
const BADGE_TONE: Record<ReportStatus, string> = {
  ok: 'border-ok text-ok',
  fail: 'border-alert bg-alert text-void',
  risk: 'border-alert text-alert',
  open: 'border-active text-active',
  void: 'border-line text-dim',
};
const TONE: Record<ReportTone, string> = { ok: 'text-ok', alert: 'text-alert', active: 'text-active', dim: 'text-dim' };

type Which = 'today' | 'yesterday';

async function copy(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    return false;
  }
}

/** Reporte de campo: el parte del día (o de ayer, ya cerrado), para leer de un vistazo o compartir. */
export function FieldReportCard() {
  const d = useDiscipline();
  const phrases = useStore(phrasesStore);
  const [which, setWhich] = useState<Which>('today');
  const [sharing, setSharing] = useState(false);
  if (!d) return null;
  const today = dayKey();
  const yesterdayOk = reportFor(d, addDays(today, -1), today) !== null;
  const view = which === 'yesterday' && yesterdayOk ? 'yesterday' : 'today';
  const r = reportFor(d, view === 'today' ? today : addDays(today, -1), today);
  if (!r) return null;
  const rep = r.report;
  const date = fmtDay(r.day);

  const spec = (): CardSpec => ({
    kind: 'day',
    data: { date, title: rep.title, status: rep.status, headline: rep.headline, lines: rep.lines, score: rep.score, streak: r.streak, motto: mottoOf(phrases), version: APP_VERSION },
  });

  return (
    <HudFrame label="Reporte de campo" accent={ACCENT[rep.status]}>
      <div data-report={rep.status} data-report-day={r.day}>
        {yesterdayOk && (
          <Segmented
            full
            label="Día del reporte"
            value={view}
            options={[
              { value: 'today', label: 'Hoy' },
              { value: 'yesterday', label: 'Ayer' },
            ]}
            onChange={setWhich}
          />
        )}
        <div className={`flex flex-wrap items-center justify-between gap-x-3 gap-y-1 ${yesterdayOk ? 'mt-3' : ''}`}>
          <span className="text-[0.625rem] font-bold uppercase tracking-[0.15em] text-dim">
            {rep.title} · {date}
          </span>
          <span className={`border px-1.5 py-0.5 text-[0.625rem] font-black uppercase tracking-[0.15em] ${BADGE_TONE[rep.status]}`}>{BADGE[rep.status]}</span>
        </div>
        <p className={`mt-2 text-sm font-bold leading-snug ${rep.status === 'ok' ? 'text-ok' : rep.status === 'fail' || rep.status === 'risk' ? 'text-alert' : 'text-ink'}`}>{rep.headline}</p>

        <dl className="mt-3 border-t border-line">
          {rep.lines.map((l) => (
            <div key={l.id} className="flex min-h-9 items-baseline justify-between gap-3 border-b border-line py-1.5" data-report-line={l.id}>
              <dt className="shrink-0 text-[0.625rem] uppercase tracking-[0.15em] text-dim">{l.label}</dt>
              <dd className={`min-w-0 text-right text-xs font-bold tabular-nums ${TONE[l.tone]}`}>{l.value}</dd>
            </div>
          ))}
        </dl>

        <div className="mt-2 flex flex-wrap items-baseline justify-between gap-x-3 text-[0.625rem] font-bold uppercase tracking-[0.15em]">
          <span className={rep.score.done === rep.score.total ? 'text-ok' : rep.score.done >= 3 ? 'text-active' : 'text-alert'}>
            Objetivos {rep.score.done}/{rep.score.total}
          </span>
          <span className={r.streak > 0 ? 'text-ok' : 'text-dim'}>Racha {r.streak} d</span>
          {rep.penaltyKm > 0 && (
            <span className="text-alert" data-report-debt>
              {view === 'today' ? 'Si cerrás así' : 'Deuda'} +{rep.penaltyKm.toLocaleString('es-AR', { minimumFractionDigits: 1, maximumFractionDigits: 1 })} km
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

        <div className="mt-3 grid grid-cols-2 gap-2">
          <Button tone="ghost" className="px-2 tracking-[0.12em]" onClick={() => setSharing(true)}>
            Tarjeta
          </Button>
          <Button
            tone="ghost"
            aria-label="Copiar texto"
            className="px-2 tracking-[0.12em]"
            onClick={async () => {
              const ok = await copy(reportText(rep, date, r.streak));
              notify(ok ? { tone: 'ok', title: 'Reporte copiado', body: 'Pegalo donde quieras rendir cuentas.' } : { tone: 'alert', title: 'No se pudo copiar', body: 'El navegador no dio acceso al portapapeles. Compartí la tarjeta.' });
            }}
          >
            Copiar
          </Button>
        </div>
      </div>
      <ShareSheet open={sharing} onClose={() => setSharing(false)} spec={spec} filename={`deficit-os-reporte-${r.day}.png`} title="Reporte de campo" />
    </HudFrame>
  );
}
