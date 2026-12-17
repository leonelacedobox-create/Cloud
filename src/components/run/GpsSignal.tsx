import { HudFrame } from '@/components/hud/HudFrame';
import { KV } from '@/components/ui/KV';
import { useReadable } from '@/core/store/store';
import { useNow } from '@/core/time/useNow';
import { gpsStore, type GpsStatus } from '@/state/gps';

const LABEL: Record<GpsStatus, string> = {
  off: 'GPS apagado',
  acquiring: 'Buscando satélites…',
  weak: 'Señal débil',
  locked: 'Señal fijada',
  denied: 'Permiso denegado',
  unavailable: 'GPS no disponible',
  insecure: 'Requiere HTTPS',
  unsupported: 'Sin GPS en este navegador',
};

const TONE: Record<GpsStatus, 'ok' | 'active' | 'alert' | 'line'> = {
  off: 'line',
  acquiring: 'active',
  weak: 'active',
  locked: 'ok',
  denied: 'alert',
  unavailable: 'alert',
  insecure: 'alert',
  unsupported: 'alert',
};

const HELP: Partial<Record<GpsStatus, string>> = {
  denied: 'Habilitá la ubicación para este sitio en los ajustes del navegador y del sistema. Sin GPS no hay carrera.',
  insecure: 'El navegador bloquea el GPS fuera de HTTPS. Abrí la app desde la URL segura (https://).',
  unsupported: 'Usá Chrome (Android) o Safari (iOS).',
  unavailable: 'Salí al aire libre, lejos de edificios altos.',
};

/** Barras de señal según precisión. */
export function SignalBars({ acc }: { acc: number | null }) {
  const lvl = acc === null ? 0 : acc <= 10 ? 4 : acc <= 20 ? 3 : acc <= 35 ? 2 : 1;
  const color = lvl >= 3 ? 'bg-ok' : lvl === 2 ? 'bg-active' : 'bg-alert';
  return (
    <span role="img" className="inline-flex items-end gap-0.5" aria-label={`Señal ${lvl} de 4`}>
      {[1, 2, 3, 4].map((i) => (
        <span key={i} className={`w-1 ${i <= lvl ? color : 'bg-line'}`} style={{ height: 4 + i * 3 }} />
      ))}
    </span>
  );
}

export function GpsSignal() {
  const g = useReadable(gpsStore);
  const now = useNow(1000);
  const age = g.last ? Math.max(0, Math.round((now.getTime() - g.last.t) / 1000)) : null;

  return (
    <HudFrame label="Señal GPS" accent={TONE[g.status]}>
      <div className="mb-3 flex items-center justify-between">
        <span className={`text-sm font-bold uppercase tracking-[0.15em] ${TONE[g.status] === 'ok' ? 'text-ok' : TONE[g.status] === 'alert' ? 'text-alert' : TONE[g.status] === 'active' ? 'text-active' : 'text-dim'}`}>
          ■ {LABEL[g.status]}
        </span>
        <SignalBars acc={g.last?.acc ?? null} />
      </div>
      <dl>
        <KV k="Precisión" v={g.last ? `±${Math.round(g.last.acc)} M` : '—'} tone={g.last && g.last.acc <= 25 ? 'text-ok' : 'text-active'} />
        <KV k="Posición" v={g.last ? `${g.last.lat.toFixed(5)}, ${g.last.lon.toFixed(5)}` : '—'} />
        <KV k="Lecturas" v={g.fixes} />
        <KV k="Última" v={age === null ? '—' : `hace ${age} s`} tone={age !== null && age > 10 ? 'text-alert' : 'text-ink'} />
      </dl>
      {HELP[g.status] && <p className="mt-3 text-[0.6875rem] uppercase leading-relaxed tracking-[0.08em] text-alert">{HELP[g.status]}</p>}
    </HudFrame>
  );
}
