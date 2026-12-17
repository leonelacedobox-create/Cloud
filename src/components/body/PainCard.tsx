import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { MIDLINE, NOTE_MAX, PAIN_FROM, PAIN_ZONES, SEVERE, SIDE_LABEL, ZONE_LABEL, levelWord, painAdvice, type PainZone, type Side, type ZoneStatus } from '@/core/body/pain';
import { dayKey } from '@/core/time/dates';
import { notify } from '@/state/notify';
import { logPain, usePainZones } from '@/state/pains';

const SIDES: Side[] = ['l', 'r', 'both'];
const toneOf = (l: number) => (l >= SEVERE ? 'text-alert' : l >= PAIN_FROM ? 'text-active' : 'text-dim');
const bgOf = (l: number) => (l >= SEVERE ? 'bg-alert' : l >= PAIN_FROM ? 'bg-active' : 'bg-dim');

/** Molestias y dolores: registrar en 3 toques y ver qué zona manda hoy. */
export function PainCard() {
  const today = dayKey();
  const zones = usePainZones(today);
  const [zone, setZone] = useState<PainZone | null>(null);
  const [side, setSide] = useState<Side>('both');
  const [level, setLevel] = useState(3);
  const [note, setNote] = useState('');
  const worst = zones[0];
  const save = () => {
    if (!zone) return;
    const e = logPain({ zone, side, level, note });
    if (!e) return;
    setZone(null);
    setNote('');
    const name = `${ZONE_LABEL[zone]}${!MIDLINE.has(zone) && side !== 'both' ? ` ${side === 'l' ? 'izq.' : 'der.'}` : ''}`;
    notify({ tone: level >= SEVERE ? 'alert' : 'active', log: level >= SEVERE, title: `${name} · ${level}/10`, body: level >= SEVERE ? 'Dolor fuerte: hoy esa zona no se carga. Si sigue 48 h, al médico.' : `${levelWord(level)} anotada. Se vigila.` });
  };
  return (
    <HudFrame label="Molestias y dolores" accent={!worst ? 'line' : worst.severe ? 'alert' : worst.level >= PAIN_FROM ? 'active' : 'line'}>
      <div data-pain={worst?.level ?? 0}>
        {worst ? (
          <p className={`text-xs font-bold uppercase leading-snug tracking-[0.08em] ${toneOf(worst.level)}`} role={worst.severe ? 'alert' : undefined}>
            {painAdvice(worst)}
          </p>
        ) : (
          <p className="text-xs font-bold uppercase tracking-[0.08em] text-ok">Sin dolores activos. Cuerpo entero: a entrenar.</p>
        )}
      </div>
      {zones.length > 0 && (
        <ul className="mt-2 flex flex-col" aria-label="Zonas activas">
          {zones.map((z) => (
            <ZoneRow key={z.key} z={z} />
          ))}
        </ul>
      )}
      <p className="mt-3 hud-label">Registrar</p>
      <div className="mt-1 grid grid-fit-20 gap-1" role="radiogroup" aria-label="Zona">
        {PAIN_ZONES.map((zn) => (
          <button
            key={zn}
            type="button"
            role="radio"
            aria-checked={zone === zn}
            onClick={() => setZone(zone === zn ? null : zn)}
            className={`h-11 border px-1 text-[0.625rem] font-bold uppercase tracking-[0.04em] ${zone === zn ? 'border-active bg-active text-void' : 'border-line text-dim'}`}
          >
            {ZONE_LABEL[zn]}
          </button>
        ))}
      </div>
      {zone && (
        <div className="mt-2 flex flex-col gap-2" data-pain-form>
          {!MIDLINE.has(zone) && (
            <div className="grid grid-cols-3 gap-1" role="radiogroup" aria-label="Lado">
              {SIDES.map((s) => (
                <button key={s} type="button" role="radio" aria-checked={side === s} onClick={() => setSide(s)} className={`h-11 border text-[0.625rem] font-bold uppercase tracking-[0.08em] ${side === s ? 'border-ink text-ink' : 'border-line text-dim'}`}>
                  {SIDE_LABEL[s]}
                </button>
              ))}
            </div>
          )}
          <label className="flex flex-col gap-1">
            <span className="flex items-baseline justify-between text-[0.625rem] uppercase tracking-[0.1em] text-dim">
              Intensidad
              <b className={`text-lg tabular-nums ${toneOf(level)}`}>
                {level}/10 <span className="text-[0.625rem]">{levelWord(level)}</span>
              </b>
            </span>
            <input type="range" min={0} max={10} step={1} value={level} onChange={(e) => setLevel(Number(e.target.value))} className="h-11 w-full accent-[var(--color-active)]" aria-valuetext={`${level} de 10: ${levelWord(level)}`} />
          </label>
          <input
            value={note}
            onChange={(e) => setNote(e.target.value.slice(0, NOTE_MAX))}
            placeholder="Nota (opcional): al bajar escaleras, tras 5 km…"
            aria-label="Nota del dolor"
            className="h-11 border border-line bg-void px-2 text-xs text-ink placeholder:text-dim"
          />
          <button type="button" onClick={save} className="h-11 border border-active bg-active text-xs font-bold uppercase tracking-[0.15em] text-void">
            Registrar {ZONE_LABEL[zone]} · {level}/10
          </button>
        </div>
      )}
      <p className="mt-2 text-[0.625rem] text-dim">Referencia para entrenar, no diagnóstico. Dolor fuerte o que no baja en 48 h: médico.</p>
    </HudFrame>
  );
}

function ZoneRow({ z }: { z: ZoneStatus }) {
  const [busy, setBusy] = useState(false);
  return (
    <li className="flex min-h-11 items-center gap-2 border-b border-line py-1 last:border-b-0" data-zone={z.key}>
      <span className="min-w-0 flex-1">
        <span className="block text-xs font-bold uppercase tracking-[0.08em]">
          {z.name}{' '}
          <span className={toneOf(z.level)}>
            {z.level}/10 {z.trend === 'up' ? '▲' : z.trend === 'down' ? '▼' : ''}
          </span>
          <span className="sr-only">{z.trend === 'up' ? ' subiendo' : z.trend === 'down' ? ' bajando' : ''}</span>
        </span>
        <span className="block text-[0.625rem] uppercase tracking-[0.08em] text-dim">
          {z.recentN} día{z.recentN === 1 ? '' : 's'} esta semana{z.persistent ? ' · persistente' : ''}
          {z.last.note ? ` · ${z.last.note}` : ''}
        </span>
      </span>
      <span className="flex h-6 items-end gap-px" aria-hidden>
        {z.series.slice(-7).map((s) => (
          <span key={s.date} className={`w-1.5 rounded-t-[2px] ${bgOf(s.level)}`} style={{ height: `${Math.max(8, s.level * 10)}%` }} />
        ))}
      </span>
      <button
        type="button"
        disabled={busy}
        onClick={() => {
          setBusy(true);
          logPain({ zone: z.zone, ...(z.side ? { side: z.side } : {}), level: 0 });
          notify({ tone: 'ok', title: `${z.name}: sin dolor`, body: 'Zona cerrada. Volvé de a poco.' });
        }}
        aria-label={`${z.name}: ya no duele`}
        className="h-11 shrink-0 border border-ok px-2 text-[0.5625rem] font-bold uppercase tracking-[0.08em] text-ok"
      >
        Ya no duele
      </button>
    </li>
  );
}
