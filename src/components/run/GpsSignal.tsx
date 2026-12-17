import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { KV } from '@/components/ui/KV';
import { useReadable } from '@/core/store/store';
import { useNow } from '@/core/time/useNow';
import { READINESS_TONE, readinessText } from '@/core/gps/readiness';
import { gpsStore, readinessOf, retryGps, type GpsStatus } from '@/state/gps';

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

const IOS = typeof navigator !== 'undefined' && (/iPhone|iPad|iPod/.test(navigator.userAgent) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1));

const HELP: Partial<Record<GpsStatus, string>> = {
  denied: IOS
    ? 'iPhone: Ajustes → Privacidad y seguridad → Localización: activada, y en Safari (o en esta app si la instalaste) «Al usar la app». Después tocá Reintentar.'
    : 'Android: tocá el candado junto a la dirección → Permisos → Ubicación → Permitir (app instalada: mantené el ícono → Información → Permisos). Ubicación del teléfono encendida. Después tocá Reintentar.',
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
  const ready = readinessOf(g, now.getTime());
  const rTone = READINESS_TONE[ready];
  const rCls = rTone === 'ok' ? 'text-ok' : rTone === 'alert' ? 'text-alert' : rTone === 'active' ? 'text-active' : 'text-dim';

  return (
    <HudFrame label="Señal GPS" accent={TONE[g.status]}>
      <div className="mb-3 flex items-center justify-between">
        <span className={`text-sm font-bold uppercase tracking-[0.15em] ${TONE[g.status] === 'ok' ? 'text-ok' : TONE[g.status] === 'alert' ? 'text-alert' : TONE[g.status] === 'active' ? 'text-active' : 'text-dim'}`}>
          ■ {LABEL[g.status]}
        </span>
        <SignalBars acc={g.last?.acc ?? null} />
      </div>
      <div className="mb-3 flex items-end justify-between gap-3 border-b border-line pb-3" role="status" aria-live="polite" aria-atomic="true">
        <p className={`font-mono text-5xl font-bold leading-none tabular-nums ${rCls}`}>
          {g.last ? `±${Math.round(g.last.acc)}` : '—'}
          {g.last && <span className="ml-1 text-base">m</span>}
        </p>
        <p data-ready={ready} className={`min-w-0 text-right text-xs font-bold uppercase leading-snug tracking-[0.12em] ${rCls}`}>
          {ready === 'ready' ? '✔ ' : ''}
          {readinessText(ready, g.last?.acc ?? null, g.streak)}
        </p>
      </div>
      <dl>
        <KV k="Posición" v={g.last ? `${g.last.lat.toFixed(5)}, ${g.last.lon.toFixed(5)}` : '—'} />
        <KV k="Lecturas" v={g.fixes} />
        <KV k="Última" v={age === null ? '—' : `hace ${age} s`} tone={age !== null && age > 10 ? 'text-alert' : 'text-ink'} />
      </dl>
      {HELP[g.status] && <p className="mt-3 text-xs uppercase leading-relaxed tracking-[0.08em] text-alert">{HELP[g.status]}</p>}
      {(g.status === 'denied' || g.status === 'unavailable') && (
        <Button tone="ghost" className="mt-3 w-full" onClick={retryGps}>
          Reintentar GPS
        </Button>
      )}
    </HudFrame>
  );
}
