import { HudFrame } from '@/components/hud/HudFrame';
import { latestMeasure } from '@/core/body/measures';
import { WHTR_HIGH, WHTR_LOW, WHTR_TARGET, WHTR_TEXT, whtr, whtrProgress } from '@/core/body/whtr';
import { useStore } from '@/core/storage/persisted';
import { measuresStore } from '@/state/measures';
import { profileStore } from '@/state/profile';

const MIN = 0.35;
const MAX = 0.75;
const pos = (r: number) => `${((Math.min(MAX, Math.max(MIN, r)) - MIN) / (MAX - MIN)) * 100}%`;
const n3 = (v: number) => v.toFixed(3).replace('.', ',');
const cm = (v: number) => v.toFixed(1).replace('.', ',');
const TONE = { low: 'line', healthy: 'ok', risk: 'active', high: 'alert' } as const;
const COLOR = { line: 'text-dim', ok: 'text-ok', active: 'text-active', alert: 'text-alert' } as const;

/** Relación cintura/altura: riesgo cardiometabólico y progreso. La meta es 0,50. */
export function WhtrCard() {
  const list = useStore(measuresStore);
  const profile = useStore(profileStore);
  const height = profile?.bio?.heightCm ?? null;
  const waist = latestMeasure(list, 'waist');
  const first = list.find((e) => e.waist !== undefined)?.waist ?? null;
  const w = whtr(waist, height);
  if (!w) {
    return (
      <HudFrame label="Cintura / altura" accent="line">
        <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
          {height ? 'Registrá tu cintura en Peso → Medidas para medir el riesgo.' : 'Cargá tu altura en Ajustes → Perfil y tu cintura en Peso → Medidas.'}
        </p>
      </HudFrame>
    );
  }
  const tone = TONE[w.band];
  const prog = whtrProgress(first, waist, height);
  const t = WHTR_TEXT[w.band];
  return (
    <HudFrame label="Cintura / altura" accent={tone}>
      <div className="flex items-end justify-between gap-3">
        <div>
          <p className={`text-5xl font-black leading-none tabular-nums ${COLOR[tone]}`}>{n3(w.ratio)}</p>
          <p className={`mt-1 text-xs font-bold uppercase tracking-[0.15em] ${COLOR[tone]}`}>{t.label}</p>
        </div>
        <p className="text-right text-[0.625rem] uppercase tracking-[0.12em] text-dim">
          {cm(waist!)} cm / {height} cm
          <br />
          meta: cintura ≤ {cm(w.targetCm)} cm
        </p>
      </div>
      <div className="relative mt-4 h-3" role="img" aria-label={`Relación ${n3(w.ratio)}. Saludable entre 0,40 y 0,50.`}>
        <div className="absolute inset-y-0 bg-mute/40" style={{ left: 0, width: pos(WHTR_LOW) }} />
        <div className="absolute inset-y-0 bg-ok/50" style={{ left: pos(WHTR_LOW), right: `calc(100% - ${pos(WHTR_TARGET)})` }} />
        <div className="absolute inset-y-0 bg-active/50" style={{ left: pos(WHTR_TARGET), right: `calc(100% - ${pos(WHTR_HIGH)})` }} />
        <div className="absolute inset-y-0 right-0 bg-alert/50" style={{ left: pos(WHTR_HIGH) }} />
        <div className="absolute -inset-y-1 w-1 -translate-x-1/2 bg-ink" style={{ left: pos(w.ratio) }} />
      </div>
      <div className="relative mt-1 h-3 text-[0.5625rem] tabular-nums text-dim" aria-hidden>
        <span className="absolute left-0">0,35</span>
        <span className="absolute -translate-x-1/2" style={{ left: pos(WHTR_LOW) }}>0,40</span>
        <span className="absolute -translate-x-1/2" style={{ left: pos(WHTR_TARGET) }}>0,50</span>
        <span className="absolute -translate-x-1/2" style={{ left: pos(WHTR_HIGH) }}>0,60</span>
        <span className="absolute right-0">0,75</span>
      </div>
      <p className="mt-3 text-xs font-semibold uppercase leading-relaxed tracking-[0.06em] text-ink">
        {w.toTargetCm > 0 ? `Te sobran ${cm(w.toTargetCm)} cm de cintura. ` : ''}
        {t.body}
      </p>
      {prog !== null && prog !== 0 && (
        <p className={`mt-2 text-[0.625rem] font-bold uppercase tracking-[0.12em] ${prog < 0 ? 'text-ok' : 'text-alert'}`}>
          Desde la primera medición: {prog < 0 ? '−' : '+'}
          {n3(Math.abs(prog))}
        </p>
      )}
    </HudFrame>
  );
}
