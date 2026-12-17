import { useState } from 'react';
import { HudFrame, type HudAccent } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { Segmented } from '@/components/ui/Segmented';
import { LazyShareSheet as ShareSheet } from '@/components/share/LazyShareSheet';
import { APP_VERSION } from '@/config/app';
import { reportText, type ReportStatus } from '@/core/report/fieldReport';
import type { CardSpec } from '@/core/share/cards';
import { useStore } from '@/core/storage/persisted';
import { addDays, dayKey, fmtDay } from '@/core/time/dates';
import { jumpToDay } from '@/state/calendar';
import { useDiscipline } from '@/state/ledger';
import { notify } from '@/state/notify';
import { mottoOf, phrasesStore } from '@/state/phrases';
import { reportFor } from '@/state/report';
import { ReportBody } from './ReportBody';

const ACCENT: Record<ReportStatus, HudAccent> = { ok: 'ok', fail: 'alert', risk: 'alert', open: 'active', void: 'line' };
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
        <div className={yesterdayOk ? 'mt-3' : ''}>
          <ReportBody key={r.day} rep={rep} date={date} streak={r.streak} live={view === 'today'} />
        </div>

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
          <Button tone="ghost" className="col-span-2 px-2 tracking-[0.12em]" onClick={() => jumpToDay(r.day)}>
            Ver en el calendario ›
          </Button>
        </div>
      </div>
      <ShareSheet open={sharing} onClose={() => setSharing(false)} spec={spec} filename={`deficit-os-reporte-${r.day}.png`} title="Reporte de campo" />
    </HudFrame>
  );
}
