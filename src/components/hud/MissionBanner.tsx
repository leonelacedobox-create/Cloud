import type { CSSProperties } from 'react';
import { bannerStats, type BannerTint } from '@/core/hud/banner';
import { useStore } from '@/core/storage/persisted';
import { dayKey } from '@/core/time/dates';
import type { MissionView } from '@/state/mission';
import { missionStartDay } from '@/state/ledger';
import { photosStore } from '@/state/photos';
import { settingsStore } from '@/state/settings';
import { dec } from '@/core/format/number';

const FILTER: Record<BannerTint, string> = {
  color: 'brightness(0.85)',
  mono: 'grayscale(1) contrast(1.15) brightness(0.8)',
  alert: 'grayscale(1) contrast(1.2) brightness(0.95)',
  active: 'grayscale(1) contrast(1.2) brightness(0.95)',
  ok: 'grayscale(1) contrast(1.2) brightness(0.95)',
};
const OVERLAY: Partial<Record<BannerTint, string>> = { alert: 'var(--color-alert)', active: 'var(--color-active)', ok: 'var(--color-ok)' };
const n1 = (v: number) => dec(v);

interface View {
  image: string | null;
  title: string;
  motto: string;
  posY: number;
  tint: BannerTint;
}

/** El banner en sí (lo usan el HUD y la vista previa de Ajustes). */
export function BannerView({ v, m }: { v: View; m: MissionView }) {
  const s = bannerStats({ start: missionStartDay(m.profile), today: dayKey(), deadline: m.profile.deadline, startKg: m.profile.startWeight, currentKg: m.currentKg, targetKg: m.profile.targetWeight });
  const stripes: CSSProperties = { backgroundImage: 'repeating-linear-gradient(135deg, var(--color-line) 0 2px, transparent 2px 12px)' };
  return (
    <section aria-label="Banner de misión" className="relative aspect-[5/2] w-full overflow-hidden border border-line bg-panel" style={v.image ? undefined : stripes} data-banner={v.tint}>
      {v.image && (
        <>
          <img src={v.image} alt="" className="absolute inset-0 size-full object-cover" style={{ objectPosition: `50% ${v.posY}%`, filter: FILTER[v.tint] }} draggable={false} />
          {OVERLAY[v.tint] && <div className="absolute inset-0" style={{ background: OVERLAY[v.tint], mixBlendMode: 'multiply' }} aria-hidden="true" />}
        </>
      )}
      <div className="absolute inset-0 bg-gradient-to-t from-void via-void/55 to-transparent" aria-hidden="true" />
      <div className="absolute inset-x-0 bottom-0 flex flex-col gap-0.5 p-3">
        {v.title && <p className="line-clamp-2 break-words text-base font-black uppercase leading-tight tracking-[0.08em] text-ink [text-shadow:0_1px_2px_#000] min-[360px]:text-lg">{v.title}</p>}
        {v.motto && <p className="line-clamp-2 text-[0.6875rem] uppercase leading-snug tracking-[0.12em] text-ink/85 [text-shadow:0_1px_2px_#000]">{v.motto}</p>}
        <p className="mt-1 truncate text-[0.625rem] font-bold uppercase tracking-[0.1em] text-active tabular-nums [text-shadow:0_1px_2px_#000]">
          Día {s.day} · {s.leftKg ? `faltan ${n1(s.leftKg)} kg` : 'objetivo pisado'} · {s.daysLeft === 1 ? '1 día' : `${s.daysLeft} días`}
        </p>
        <div className="h-0.5 w-full bg-void/70" aria-hidden="true">
          <div className="h-full bg-active" style={{ width: `${Math.round(s.pct * 100)}%` }} />
        </div>
      </div>
    </section>
  );
}

/** Banner de misión arriba del HUD: tu imagen, tu nombre de operación, tu lema. */
export function MissionBanner({ m }: { m: MissionView }) {
  const st = useStore(settingsStore);
  const { banner } = useStore(photosStore);
  if (!st.bannerShow || (!banner && !st.bannerTitle.trim())) return null;
  return <BannerView m={m} v={{ image: banner, title: st.bannerTitle.trim(), motto: st.bannerMotto.trim(), posY: st.bannerPosY, tint: st.bannerTint }} />;
}
