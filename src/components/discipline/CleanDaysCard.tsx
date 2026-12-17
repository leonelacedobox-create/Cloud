import { HudFrame } from '@/components/hud/HudFrame';
import { Tick } from '@/components/ui/Tick';
import { cleanDays } from '@/core/discipline/cleanDays';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import { daysStore, getDay, junkOn } from '@/state/days';
import { missionStartDay, useDiscipline } from '@/state/ledger';
import { int } from '@/core/format/number';

/** Días limpios: sin chatarra y sin pasarse del límite. Distinto de la racha: acá no cuenta correr, cuenta comer. */
export function CleanDaysCard() {
  const d = useDiscipline();
  const days = useStore(daysStore);
  if (!d) return null;
  const today = dayKey();
  const c = cleanDays(d.ledger, (k) => junkOn(days, k), missionStartDay(d.src.profile), today, d.todayVerdict);
  const logged = getDay(days, today).food.length > 0;
  const tone = c.todayJunk || (d.todayVerdict.logged && !d.todayVerdict.deficitOk) ? 'alert' : c.current > 0 ? 'ok' : 'active';
  const color = { alert: 'text-alert', ok: 'text-ok', active: 'text-active' }[tone];
  return (
    <HudFrame label="Días limpios" accent={tone}>
      <div className="flex items-end justify-between">
        <div>
          <p className={`text-6xl font-black leading-none tabular-nums ${color}`}>
            <Tick value={c.current} format={int} />
          </p>
          <p className="mt-1 hud-label">Seguidos sin chatarra ni exceso</p>
        </div>
        <dl className="text-right">
          <dt className="hud-label">Récord</dt>
          <dd className="text-2xl font-bold tabular-nums">{c.best}</dd>
          <dt className="mt-1 hud-label">Total</dt>
          <dd className="text-sm font-bold tabular-nums text-dim">{c.total}</dd>
        </dl>
      </div>
      <p className={`mt-3 border-t border-line pt-3 text-xs font-bold uppercase tracking-[0.1em] ${color}`}>
        {c.todayJunk
          ? '✘ Hoy entró chatarra. El contador vuelve a cero mañana.'
          : d.todayVerdict.logged && !d.todayVerdict.deficitOk
            ? '✘ Hoy te pasaste del límite. Día sucio.'
            : logged
              ? '✔ Hoy, limpio hasta ahora. Que siga así a la noche.'
              : 'Hoy sin registrar: un día sin registro no es limpio.'}
      </p>
    </HudFrame>
  );
}
