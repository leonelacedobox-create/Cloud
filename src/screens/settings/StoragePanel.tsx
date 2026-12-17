import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { HoldButton } from '@/components/ui/HoldButton';
import { COMPACT_AFTER_DAYS, COMPACT_TOL_M } from '@/core/run/compact';
import { LOCAL_BUDGET_BYTES, storageFraction, type StorageLevel } from '@/core/storage/budget';
import { useStore } from '@/core/storage/persisted';
import { fmtBytes } from '@/core/storage/usage';
import { runsStore } from '@/state/runs';
import { compactCandidates, compactOldRuns, storageUsage } from '@/state/storage';

const TONE: Record<StorageLevel, { bar: string; text: string; accent: 'line' | 'active' | 'alert' }> = {
  ok: { bar: 'bg-ok', text: 'text-ok', accent: 'line' },
  warn: { bar: 'bg-active', text: 'text-active', accent: 'active' },
  full: { bar: 'bg-alert', text: 'text-alert', accent: 'alert' },
};
const VERDICT: Record<StorageLevel, string> = {
  ok: 'Sobra lugar.',
  warn: 'Más de la mitad usada. Exportá un respaldo y compactá.',
  full: 'Casi lleno: lo próximo que anotes puede no guardarse. Compactá ya.',
};

/** Cuánto ocupa la misión en el teléfono y cómo liberar lugar sin perder nada que importe. */
export function StoragePanel() {
  useStore(runsStore); // se recalcula al cambiar las carreras (compactar, guardar)
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const u = storageUsage();
  const pct = Math.min(1, storageFraction(u.total));
  const tone = TONE[u.level];
  const cand = compactCandidates();

  const compact = () => {
    const r = compactOldRuns();
    setMsg(r.ok ? { ok: true, text: r.touched ? `✔ ${r.touched} carreras compactadas · −${fmtBytes(r.savedBytes)}` : 'Nada para compactar.' } : { ok: false, text: r.error });
  };

  return (
    <HudFrame label="Almacenamiento" accent={tone.accent}>
      <div className="flex items-baseline justify-between gap-2">
        <span className={`text-2xl font-black tabular-nums ${tone.text}`}>{Math.round(pct * 100)}%</span>
        <span className="text-xs tabular-nums text-dim">
          {fmtBytes(u.total)} de {fmtBytes(LOCAL_BUDGET_BYTES)}
        </span>
      </div>
      <div className="mt-2 h-2 bg-line" role="meter" aria-label="Almacenamiento usado" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(pct * 100)}>
        <div className={`h-full ${tone.bar}`} style={{ width: `${pct * 100}%` }} />
      </div>
      <p className={`mt-2 text-xs uppercase leading-relaxed tracking-[0.12em] ${u.level === 'ok' ? 'text-dim' : tone.text}`}>{VERDICT[u.level]}</p>
      <dl className="mt-3 grid grid-cols-2 gap-x-4 gap-y-1">
        {u.parts.slice(0, 6).map((p) => (
          <div key={p.name} className="flex justify-between gap-2 border-b border-line py-1">
            <dt className="text-[0.625rem] uppercase tracking-[0.15em] text-dim">{p.label}</dt>
            <dd className="text-[0.6875rem] font-bold tabular-nums text-ink">{fmtBytes(p.bytes)}</dd>
          </div>
        ))}
      </dl>
      <p className="mt-3 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        Compactar simplifica a {COMPACT_TOL_M} m las rutas de más de {COMPACT_AFTER_DAYS / 30} meses: en el mapa se ven igual y ocupan la mitad. Distancia,
        tiempos, parciales y récords no cambian.
      </p>
      {cand > 0 ? (
        <HoldButton tone="active" onConfirm={compact} className="mt-3 w-full">
          {cand === 1 ? 'Compactar 1 carrera vieja' : `Compactar ${cand} carreras viejas`}
        </HoldButton>
      ) : (
        !msg && <p className="mt-3 text-xs font-bold uppercase tracking-[0.15em] text-dim">Nada para compactar.</p>
      )}
      {msg && (
        <p role="status" className={`mt-2 text-xs font-bold uppercase tracking-[0.12em] ${msg.ok ? 'text-ok' : 'text-alert'}`}>
          {msg.text}
        </p>
      )}
    </HudFrame>
  );
}
