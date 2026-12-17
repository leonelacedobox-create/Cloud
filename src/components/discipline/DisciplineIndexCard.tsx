import { HudFrame } from '@/components/hud/HudFrame';
import { Tick } from '@/components/ui/Tick';
import { disciplineIndex, indexTone, type IndexWindow } from '@/core/discipline/disciplineIndex';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { campaignStore, currentCampaign } from '@/state/campaign';
import { missionStartDay, useDiscipline } from '@/state/ledger';
import { APP_CAMPAIGN } from '@/config/app';
import { dec, pct } from '@/core/format/number';

const COLOR = { ok: 'text-ok', active: 'text-active', alert: 'text-alert', line: 'text-dim' } as const;
const BAR = { ok: 'bg-ok', active: 'bg-active', alert: 'bg-alert', line: 'bg-mute' } as const;

const fmt = (w: IndexWindow) => (w.pct === null ? '—' : pct(w.pct));

function Row({ label, w }: { label: string; w: IndexWindow }) {
  const t = indexTone(w.pct);
  return (
    <div className="flex items-baseline justify-between gap-2 text-xs">
      <span className="hud-label">{label}</span>
      <span className="tabular-nums text-dim">
        {w.ok}✔ {w.fail}✘ <b className={`ml-1 text-sm ${COLOR[t]}`}>{fmt(w)}</b>
      </span>
    </div>
  );
}

/** Índice de Disciplina: % en vivo de días cumplidos contra días con excusas o desvíos. */
export function DisciplineIndexCard() {
  const d = useDiscipline();
  const camps = useStore(campaignStore);
  if (!d) return null;
  const today = dayKey();
  const camp = currentCampaign(camps);
  const idx = disciplineIndex(d.ledger, today, missionStartDay(d.src.profile), d.todayVerdict, camp ? dayKey(new Date(camp.startedAt)) : null);
  const { total, delta } = idx;
  const tone = indexTone(total.pct);
  const verdict =
    total.pct === null ? 'Sin días juzgados todavía. Cerrá el primero cumpliendo.' : tone === 'ok' ? 'Disciplina de operador. Sostenela.' : tone === 'active' ? 'Zona gris. Cada excusa te cuesta puntos.' : 'Indisciplina. Más días fallados que cumplidos.';

  return (
    <HudFrame label="Índice de disciplina" accent={tone}>
      <div className="flex items-end justify-between gap-3">
        <p className={`text-6xl font-black leading-none tabular-nums ${COLOR[tone]}`} aria-label={`Índice de disciplina ${fmt(total)}`}>
          {total.pct === null ? '—' : <Tick value={total.pct} format={(v) => pct(v)} />}
        </p>
        {delta !== null && delta !== 0 && (
          <p className={`text-sm font-bold tabular-nums ${delta > 0 ? 'text-ok' : 'text-alert'}`}>
            {delta > 0 ? '▲' : '▼'} {dec(Math.abs(delta))} pts
          </p>
        )}
      </div>
      <div className="mt-3 h-1.5 w-full bg-void" role="presentation">
        <div className={`h-full ${BAR[tone]}`} style={{ width: `${total.pct ?? 0}%` }} />
      </div>
      <p className={`mt-2 text-xs font-bold uppercase tracking-[0.1em] ${COLOR[tone]}`}>{verdict}</p>
      <div className="mt-3 flex flex-col gap-1.5 border-t border-line pt-3">
        <Row label="Toda la misión" w={total} />
        <Row label="Últimos 30 días" w={idx.last30} />
        {idx.campaign && <Row label={`Campaña ${APP_CAMPAIGN}`} w={idx.campaign} />}
      </div>
    </HudFrame>
  );
}
