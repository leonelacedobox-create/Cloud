import { HudFrame } from '@/components/hud/HudFrame';
import { Segmented } from '@/components/ui/Segmented';
import { milestones, nextMilestone } from '@/core/mission/milestones';
import { useStore } from '@/core/storage/persisted';
import { fmtDay } from '@/core/time/dates';
import { missionStartDay } from '@/state/ledger';
import type { MissionView } from '@/state/mission';
import { setSetting, settingsStore } from '@/state/settings';
import { dec } from '@/core/format/number';

const n1 = (v: number) => dec(v);
const STEPS = [
  { value: '2', label: '2 kg' },
  { value: '3', label: '3 kg' },
] as const;

/** Metas intermedias: un hito cada 2 o 3 kg con la fecha en que lo cruzaste y cuánto tardaste. */
export function MilestonesCard({ m }: { m: MissionView }) {
  const { milestoneStep } = useStore(settingsStore);
  const ms = milestones(m.weights, m.profile.startWeight, m.profile.targetWeight, missionStartDay(m.profile), milestoneStep);
  const next = nextMilestone(ms, m.currentKg);
  const done = ms.filter((x) => x.day).length;
  return (
    <HudFrame label={`Metas intermedias · ${done}/${ms.length}`} accent={next ? 'active' : 'ok'}>
      <div className="flex items-center justify-between gap-3">
        {next ? (
          <p className="text-xs font-bold uppercase tracking-[0.1em]">
            Próximo: <span className="text-active">{n1(next.m.kg)} kg</span> · faltan <span className="text-active">{n1(next.leftKg)}</span>
          </p>
        ) : (
          <p className="text-xs font-bold uppercase tracking-[0.1em] text-ok">✔ Todos los hitos cruzados</p>
        )}
        <Segmented label="Hitos cada" value={String(milestoneStep) as '2' | '3'} options={STEPS} onChange={(v) => setSetting('milestoneStep', v === '3' ? 3 : 2)} />
      </div>
      <ol className="mt-3">
        {ms.map((x) => (
          <li key={x.n} className={`flex items-center gap-3 border-t border-line py-2 text-xs ${x.day ? '' : 'text-dim'}`}>
            <span aria-hidden className={`flex size-6 shrink-0 items-center justify-center border text-[0.625rem] font-black ${x.day ? 'border-ok bg-ok text-void' : 'border-line'}`}>
              {x.final ? '★' : x.n}
            </span>
            <span className="flex-1 font-bold uppercase tracking-[0.08em]">
              −{n1(x.lostKg)} kg <span className="font-normal text-dim">· {n1(x.kg)}</span>
            </span>
            <span className="text-right tabular-nums">
              {x.day ? (
                <>
                  <span className="text-ok">{fmtDay(x.day)}</span>
                  <span className="block text-[0.5625rem] uppercase tracking-[0.1em] text-dim">{x.tookDays} días</span>
                </>
              ) : (
                <span className="uppercase tracking-[0.1em]">Pendiente</span>
              )}
            </span>
          </li>
        ))}
      </ol>
    </HudFrame>
  );
}
