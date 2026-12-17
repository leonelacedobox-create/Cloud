import { useEffect, useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { KV } from '@/components/ui/KV';
import { isStandalone } from '@/core/device/displayMode';
import { useViewport } from '@/core/device/useViewport';
import type { BootRecord } from '@/core/storage/bootRecord';
import { fmtBytes, storageBytes } from '@/core/storage/usage';
import { useOnline } from '@/core/device/useOnline';
import { useReadable } from '@/core/store/store';
import { pwaStore } from '@/state/pwa';
import { TILE_CACHE } from '@/sw/logic';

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
  const online = useOnline();
  const tiles = useTileCount();

  return (
    <HudFrame label="Diagnóstico de sistema" accent="line">
      <dl>
        <KV k="Viewport" v={`${width}×${height}`} />
        <KV k="Safe-area" v={`S${r(insets.top)} · I${r(insets.bottom)} · L${r(insets.left)} · R${r(insets.right)}`} />
        <KV k="Modo" v={isStandalone() ? 'INSTALADA' : 'NAVEGADOR'} />
        <KV k="Red" v={online ? 'EN LÍNEA' : 'SIN CONEXIÓN'} tone={online ? 'text-ok' : 'text-alert'} />
        <KV k="Modo offline" v={pwa.offlineReady ? `ACTIVO${pwa.version ? ` · v${pwa.version}` : ''}` : 'NO DISPONIBLE'} tone={pwa.offlineReady ? 'text-ok' : 'text-dim'} />
        <KV k="Mapa sin red" v={tiles === null ? '—' : `${tiles} teselas`} />
        <KV k="Almacenamiento" v={boot ? 'OK' : 'FALLA — DATOS NO SE GUARDAN'} tone={boot ? 'text-ok' : 'text-alert'} />
        <KV k="Uso local" v={fmtBytes(storageBytes(safeLocalStorage()))} />
        <KV k="Arranques" v={boot ? String(boot.bootCount) : '—'} />
        <KV k="Primer arranque" v={boot ? fmtDate(boot.firstBoot) : '—'} />
      </dl>
    </HudFrame>
  );
}
