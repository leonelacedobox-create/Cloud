import { useEffect, useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { KV } from '@/components/ui/KV';
import { isNativeApp, isStandalone } from '@/core/device/displayMode';
import { useViewport } from '@/core/device/useViewport';
import type { BootRecord } from '@/core/storage/bootRecord';
import { fmtBytes, storageBytes } from '@/core/storage/usage';
import { useOnline } from '@/core/device/useOnline';
import { useReadable } from '@/core/store/store';
import { APP_CAMPAIGN } from '@/config/app';
import { campaignStore } from '@/state/campaign';
import { pwaStore } from '@/state/pwa';
import { TILE_CACHE } from '@/sw/logic';
import { quotaUse, requestPersist, storageHealth, type StorageHealth } from '@/core/storage/persist';
import { gpsSupport, permissionState } from '@/core/gps/watcher';
import { fmtSeconds, perfSnapshot } from '@/core/device/perf';
import { PERM_LABEL, type PermState } from '@/core/gps/issue';

/** Permiso de ubicación sin disparar el diálogo. */
function useGpsPerm(): PermState | 'insecure' | 'unsupported' {
  const sup = gpsSupport();
  const [p, setP] = useState<PermState>('unknown');
  useEffect(() => {
    if (sup !== 'ok') return;
    let alive = true;
    void permissionState().then((x) => alive && setP(x as PermState));
    return () => {
      alive = false;
    };
  }, [sup]);
  return sup === 'ok' ? p : sup;
}
const GPS_PERM: Record<PermState | 'insecure' | 'unsupported', string> = { ...PERM_LABEL, insecure: 'Sin HTTPS', unsupported: 'Sin GPS' };

function useStorageHealth(): [StorageHealth | null, () => void] {
  const [h, setH] = useState<StorageHealth | null>(null);
  const [n, setN] = useState(0);
  useEffect(() => {
    let alive = true;
    void storageHealth().then((x) => alive && setH(x));
    return () => {
      alive = false;
    };
  }, [n]);
  return [h, () => setN((v) => v + 1)];
}

/** Teselas del mapa guardadas para uso sin red. */
function useTileCount(): number | null {
  const [n, setN] = useState<number | null>(null);
  useEffect(() => {
    if (typeof caches === 'undefined') return;
    let alive = true;
    caches
      .open(TILE_CACHE)
      .then((c) => c.keys())
      .then((k) => alive && setN(k.length))
      .catch(() => undefined);
    return () => {
      alive = false;
    };
  }, []);
  return n;
}

function fmtDate(iso: string): string {
  const d = new Date(iso);
  const p = (n: number) => String(n).padStart(2, '0');
  return `${p(d.getDate())}/${p(d.getMonth() + 1)}/${d.getFullYear()} ${p(d.getHours())}:${p(d.getMinutes())}`;
}

function safeLocalStorage(): Storage | null {
  try {
    return window.localStorage;
  } catch {
    return null;
  }
}

/** Panel de verificación del dispositivo. */
export function SystemDiagnostics({ boot }: { boot: BootRecord | null }) {
  const { width, height, insets } = useViewport();
  const r = (n: number) => Math.round(n);
  const pwa = useReadable(pwaStore);
  const campaigns = useReadable(campaignStore);
  const online = useOnline();
  const tiles = useTileCount();
  const [health, refresh] = useStorageHealth();
  const gpsPerm = useGpsPerm();
  const use = health ? quotaUse(health) : null;
  const protect = async () => {
    await requestPersist();
    refresh();
  };

  return (
    <HudFrame label="Diagnóstico de sistema" accent="line">
      <dl>
        <KV k="Viewport" v={`${width}×${height}`} />
        <KV k="Safe-area" v={`S${r(insets.top)} · I${r(insets.bottom)} · L${r(insets.left)} · R${r(insets.right)}`} />
        <KV k="Modo" v={isNativeApp() ? 'APP ANDROID' : isStandalone() ? 'INSTALADA' : 'NAVEGADOR'} />
        <KV k="Red" v={online ? 'EN LÍNEA' : 'SIN CONEXIÓN'} tone={online ? 'text-ok' : 'text-alert'} />
        {isNativeApp() ? (
          <KV k="Modo offline" v="ACTIVO · EN EL APK" tone="text-ok" />
        ) : (
          <KV k="Modo offline" v={pwa.offlineReady ? `ACTIVO${pwa.version ? ` · v${pwa.version}` : ''}` : 'NO DISPONIBLE'} tone={pwa.offlineReady ? 'text-ok' : 'text-dim'} />
        )}
        <KV k="Permiso GPS" v={GPS_PERM[gpsPerm].toUpperCase()} tone={gpsPerm === 'granted' ? 'text-ok' : gpsPerm === 'prompt' || gpsPerm === 'unknown' ? 'text-dim' : 'text-alert'} />
        <KV k="Mapa sin red" v={tiles === null ? '—' : `${tiles} teselas`} />
        <KV k="Almacenamiento" v={boot ? 'OK' : 'FALLA — DATOS NO SE GUARDAN'} tone={boot ? 'text-ok' : 'text-alert'} />
        <KV k="Uso local" v={fmtBytes(storageBytes(safeLocalStorage()))} />
        <KV
          k="Persistencia"
          v={health?.persisted === true ? 'GARANTIZADA' : health?.persisted === false ? 'PUEDE BORRARSE' : '—'}
          tone={health?.persisted === true ? 'text-ok' : health?.persisted === false ? 'text-alert' : 'text-dim'}
        />
        <KV k="Origen / cuota" v={health?.usage != null && health.quota ? `${fmtBytes(health.usage)} / ${fmtBytes(health.quota)}` : '—'} tone={use !== null && use > 0.8 ? 'text-alert' : 'text-ink'} />
        <PerfRows />
        <KV k="Arranques" v={boot ? String(boot.bootCount) : '—'} />
        <KV k="Primer arranque" v={boot ? fmtDate(boot.firstBoot) : '—'} />
        {campaigns.map((c) => (
          <KV key={c.n} k={`Campaña ${c.n}`} v={`Desde ${fmtDate(c.startedAt)}${c.n === APP_CAMPAIGN ? ' · EN CURSO' : ''}`} tone={c.n === APP_CAMPAIGN ? 'text-active' : 'text-dim'} />
        ))}
      </dl>
      {health?.persisted === false && (
        <>
          <p className="mt-3 text-xs uppercase leading-relaxed tracking-[0.12em] text-alert">
            Bajo presión de espacio el navegador puede borrar tus datos. Instalá la app o pedí protección.
          </p>
          <Button className="mt-2" tone="ghost" onClick={() => void protect()}>
            Proteger datos
          </Button>
        </>
      )}
    </HudFrame>
  );
}

/** Arranque y trabas del hilo principal en este teléfono (para comparar con la medición de laboratorio). */
function PerfRows() {
  const p = perfSnapshot();
  return (
    <>
      <KV k="Arranque" v={p.readyMs === null ? '—' : fmtSeconds(p.readyMs)} tone={p.readyMs !== null && p.readyMs > 3000 ? 'text-alert' : 'text-ink'} />
      <KV
        k="Trabas > 50 ms"
        v={p.longTasks === null ? 'NO INFORMA' : p.longTasks === 0 ? 'NINGUNA' : `${p.longTasks} · ${p.longMs} ms · peor ${p.worstMs} ms`}
        tone={p.worstMs !== null && p.worstMs > 500 ? 'text-alert' : p.longTasks === null ? 'text-dim' : 'text-ink'}
      />
    </>
  );
}
