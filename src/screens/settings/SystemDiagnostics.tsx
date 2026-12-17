import { HudFrame } from '@/components/hud/HudFrame';
import { KV } from '@/components/ui/KV';
import { isStandalone } from '@/core/device/displayMode';
import { useViewport } from '@/core/device/useViewport';
import type { BootRecord } from '@/core/storage/bootRecord';
import { fmtBytes, storageBytes } from '@/core/storage/usage';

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

  return (
    <HudFrame label="Diagnóstico de sistema" accent="line">
      <dl>
        <KV k="Viewport" v={`${width}×${height}`} />
        <KV k="Safe-area" v={`S${r(insets.top)} · I${r(insets.bottom)} · L${r(insets.left)} · R${r(insets.right)}`} />
        <KV k="Modo" v={isStandalone() ? 'INSTALADA' : 'NAVEGADOR'} />
        <KV k="Almacenamiento" v={boot ? 'OK' : 'FALLA — DATOS NO SE GUARDAN'} tone={boot ? 'text-ok' : 'text-alert'} />
        <KV k="Uso local" v={fmtBytes(storageBytes(safeLocalStorage()))} />
        <KV k="Arranques" v={boot ? String(boot.bootCount) : '—'} />
        <KV k="Primer arranque" v={boot ? fmtDate(boot.firstBoot) : '—'} />
      </dl>
    </HudFrame>
  );
}
