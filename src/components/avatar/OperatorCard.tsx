import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { PhotoPicker } from '@/components/ui/PhotoPicker';
import { Sheet } from '@/components/ui/Sheet';
import { LazyShareSheet as ShareSheet } from '@/components/share/LazyShareSheet';
import { APP_VERSION } from '@/config/app';
import { rankFor } from '@/core/discipline/ranks';
import { predictArrival, predictionBadge } from '@/core/mission/predict';
import { PHOTO_OPTS } from '@/core/media/budget';
import type { CardSpec } from '@/core/share/cards';
import { dayKey, daysBetween, fmtDay } from '@/core/time/dates';
import { useDiscipline } from '@/state/ledger';
import { weightsStore } from '@/state/weights';
import { useStore } from '@/core/storage/persisted';
import { photosStore, setAvatar } from '@/state/photos';
import { mottoOf, phrasesStore } from '@/state/phrases';
import { runsStore } from '@/state/runs';
import { Avatar } from './Avatar';
import { RankInsignia } from './RankInsignia';
import { dec, num } from '@/core/format/number';

interface Props {
  currentKg: number;
  remainingKg: number;
  startKg: number;
  targetKg: number;
  since: string; // día de inicio de misión
  deadline: string;
}

function Bar({ label, value, goal, unit, frac, slow }: { label: string; value: number; goal: number; unit: string; frac: number; slow: boolean }) {
  return (
    <div>
      <div className="flex justify-between text-[0.625rem] uppercase tracking-[0.15em]">
        <span className={slow ? 'font-bold text-alert' : frac >= 1 ? 'font-bold text-ok' : 'text-dim'}>
          {frac >= 1 ? '✔ ' : ''}
          {label}
          {slow ? ' · te frena' : ''}
        </span>
        <span className="tabular-nums text-ink">
          {dec(value)} / {num(goal)} {unit}
        </span>
      </div>
      <div className="mt-1 h-1.5 bg-line">
        <div className={`bar-fill h-full ${slow ? 'bg-alert' : frac >= 1 ? 'bg-ok' : 'bg-active'}`} style={{ width: `${frac * 100}%` }} />
      </div>
    </div>
  );
}

/** Tarjeta de operador: avatar, rango táctico (kg + km) y avance al próximo. Tocar el avatar para cambiarlo. */
export function OperatorCard({ currentKg, remainingKg, startKg, targetKg, since, deadline }: Props) {
  const { avatar } = useStore(photosStore);
  const runs = useStore(runsStore);
  const [open, setOpen] = useState(false);
  const [sharing, setSharing] = useState(false);
  const weights = useStore(weightsStore);
  const streak = useDiscipline()?.streak.current ?? 0;
  const lost = Math.max(0, startKg - currentKg);
  const km = runs.filter((r) => r.date >= since).reduce((a, r) => a + r.distanceM, 0) / 1000;
  const st = rankFor(lost, km);
  const top = st.next === null;

  const spec = (): CardSpec => {
    const today = dayKey();
    const total = Math.max(1, daysBetween(since, deadline));
    return {
      kind: 'progress',
      data: {
        date: fmtDay(today),
        startKg,
        currentKg,
        targetKg,
        days: Math.max(1, daysBetween(since, today) + 1),
        pct: startKg > targetKg ? (startKg - currentKg) / (startKg - targetKg) : 1,
        streak,
        km,
        rank: st.rank.name,
        real: weights.filter((w) => w.date >= since).map((w) => ({ x: daysBetween(since, w.date), y: w.kg })),
        ideal: [
          { x: 0, y: startKg },
          { x: total, y: targetKg },
        ],
        xMax: total,
        motto: mottoOf(phrasesStore.get()),
        eta: predictionBadge(predictArrival(weights, targetKg, deadline, today)),
        version: APP_VERSION,
      },
    };
  };

  return (
    <HudFrame label="Operador" accent={top ? 'ok' : 'active'}>
      <div className="flex items-center gap-4">
        <button type="button" onClick={() => setOpen(true)} aria-label={avatar ? 'Cambiar avatar' : 'Sin foto: cambiar avatar'}>
          <Avatar src={avatar} size="clamp(4rem, 22vw, 6rem)" tone={top ? 'ok' : 'active'} />
        </button>
        <div className="min-w-0 flex-1">
          <div className="flex items-center gap-3">
            <RankInsignia index={st.index} max={top} />
            <div className="min-w-0">
              <p className="hud-label">Rango {st.index + 1}/8</p>
              <p className={`text-base font-black uppercase tracking-[0.08em] min-[320px]:text-xl min-[320px]:tracking-[0.12em] ${top ? 'text-ok' : 'text-active'}`}>{st.rank.name}</p>
            </div>
          </div>
          <p className="mt-2 text-[0.625rem] uppercase tracking-[0.1em] text-dim">{st.rank.motto}</p>
        </div>
      </div>
      <dl className="mt-4 grid grid-cols-3 gap-2 border-t border-line pt-3">
        <div>
          <dt className="hud-label">Peso</dt>
          <dd className="text-lg font-bold tabular-nums">{dec(currentKg)}</dd>
        </div>
        <div>
          <dt className="hud-label">Perdido</dt>
          <dd className={`text-lg font-bold tabular-nums ${lost > 0 ? 'text-ok' : 'text-dim'}`}>{dec(lost)}</dd>
        </div>
        <div className="text-right">
          <dt className="hud-label">Faltan</dt>
          <dd className={`text-lg font-bold tabular-nums ${remainingKg > 0 ? 'text-alert' : 'text-ok'}`}>{dec(remainingKg)}</dd>
        </div>
      </dl>
      {st.next ? (
        <div className="mt-3 flex flex-col gap-2 border-t border-line pt-3">
          <p className="hud-caption">
            Próximo: <span className="text-ink">{st.next.name}</span>
          </p>
          <Bar label="Kg perdidos" value={lost} goal={st.next.kg} unit="kg" frac={st.progress.kg} slow={st.bottleneck === 'kg'} />
          <Bar label="Km corridos" value={km} goal={st.next.km} unit="km" frac={st.progress.km} slow={st.bottleneck === 'km'} />
          <p className="text-[0.5625rem] uppercase tracking-[0.12em] text-dim">Recuperar peso te degrada. Se exigen ambas condiciones.</p>
        </div>
      ) : (
        <p className="mt-3 border-t border-line pt-3 text-xs font-bold uppercase tracking-[0.12em] text-ok">Rango máximo alcanzado · {dec(km, 0)} km</p>
      )}
      <Button className="mt-3" tone="ghost" onClick={() => setSharing(true)}>
        Compartir progreso
      </Button>
      <ShareSheet open={sharing} onClose={() => setSharing(false)} spec={spec} filename={`deficit-os-progreso-${dayKey()}.png`} title="Tarjeta de progreso" />
      <Sheet open={open} onClose={() => setOpen(false)} title="Avatar táctico">
        <div className="flex flex-col items-center gap-4">
          <Avatar src={avatar} size={160} />
          <PhotoPicker
            options={PHOTO_OPTS.avatar}
            onPicked={(u) => {
              setAvatar(u);
              setOpen(false);
            }}
          >
            {avatar ? 'Cambiar foto' : 'Subir foto'}
          </PhotoPicker>
          {avatar && (
            <Button tone="ghost" onClick={() => setAvatar(null)}>
              Quitar foto
            </Button>
          )}
        </div>
      </Sheet>
    </HudFrame>
  );
}
