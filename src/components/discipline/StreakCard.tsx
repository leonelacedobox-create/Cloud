import { HudFrame } from '@/components/hud/HudFrame';
import { REASON_TEXT } from '@/core/discipline/verdict';
import { useDiscipline } from '@/state/ledger';
import { Tick } from '@/components/ui/Tick';
import { dec, int } from '@/core/format/number';

function Mark({ ok, label }: { ok: boolean; label: string }) {
  return (
    <span className={`flex items-center gap-2 text-[0.6875rem] font-semibold uppercase tracking-[0.12em] ${ok ? 'text-ok' : 'text-alert'}`}>
      <span className={`flex size-5 items-center justify-center border text-[0.625rem] ${ok ? 'border-ok bg-ok text-void' : 'border-alert'}`}>{ok ? '✔' : '✘'}</span>
      {label}
    </span>
  );
}

/** Racha: días consecutivos cumpliendo déficit y entrenamiento. Fallar = 0 en rojo. */
export function StreakCard() {
  const d = useDiscipline();
  if (!d) return null;
  const { streak, todayVerdict: t, yesterday } = d;
  const tone = streak.broken ? 'alert' : streak.current > 0 ? 'ok' : 'active';
  const color = { alert: 'text-alert', ok: 'text-ok', active: 'text-active' }[tone];

  return (
    <HudFrame label="Racha" accent={tone}>
      <div className="flex items-end justify-between">
        <div>
          <p className={`text-7xl font-black leading-none tabular-nums ${color}`}>
            <Tick value={streak.current} format={(v) => String(Math.round(v))} />
          </p>
          <p className="mt-1 hud-label">Días seguidos</p>
        </div>
        <div className="text-right">
          <p className="hud-label">Récord</p>
          <p className="text-2xl font-bold tabular-nums">{streak.best}</p>
        </div>
      </div>
      {streak.broken && yesterday && (
        <p className="mt-3 border border-alert bg-alert/10 p-2 text-xs font-bold uppercase tracking-[0.1em] text-alert">
          Racha rota ayer: {yesterday.reasons.map((r) => REASON_TEXT[r]).join(' · ')}. Vuelve a cero.
        </p>
      )}
      <div className="mt-4 flex flex-col gap-2 border-t border-line pt-3">
        <p className="hud-label">Hoy {streak.todayDone ? '· cumplido' : '· pendiente'}</p>
        {t.status === 'void' ? (
          <p className="text-xs uppercase text-dim">Completá la biometría para que el día se juzgue.</p>
        ) : (
          <>
            <Mark ok={t.deficitOk} label={t.logged ? `Déficit (${int(t.eaten)}/${int(t.limit + t.burned)} kcal)` : 'Déficit · sin comida registrada'} />
            <Mark ok={t.trained} label={t.trained ? `Entrenamiento (${dec(t.kmRun)} km)` : 'Entrenamiento pendiente'} />
          </>
        )}
      </div>
    </HudFrame>
  );
}
