import { HudFrame } from '@/components/hud/HudFrame';
import { isStandalone } from '@/core/device/displayMode';
import { useViewport } from '@/core/device/useViewport';
import type { BootRecord } from '@/core/storage/bootRecord';

interface Props {
  boot: BootRecord | null;
}

function Row({ k, v, tone = 'text-ink' }: { k: string; v: string; tone?: string }) {
  return (
    <div className="flex items-baseline justify-between gap-4 border-b border-line py-1.5 last:border-b-0">
      <dt className="text-[10px] uppercase tracking-[0.2em] text-dim">{k}</dt>
      <dd className={`text-xs font-medium ${tone}`}>{v}</dd>
    </div>
  );
}

function fmtDate(iso: string): string {
  const d = new Date(iso);
  const p = (n: number) => String(n).padStart(2, '0');
  return `${p(d.getDate())}/${p(d.getMonth() + 1)}/${d.getFullYear()} ${p(d.getHours())}:${p(d.getMinutes())}`;
}

/** Panel de verificación del dispositivo (se moverá a Ajustes cuando exista). */
export function SystemDiagnostics({ boot }: Props) {
  const { width, height, insets } = useViewport();
  const r = (n: number) => Math.round(n);

  return (
    <HudFrame label="Diagnóstico de sistema" accent="line">
      <dl>
        <Row k="Viewport" v={`${width}×${height}`} />
        <Row
          k="Safe-area"
          v={`S${r(insets.top)} · I${r(insets.bottom)} · L${r(insets.left)} · R${r(insets.right)}`}
        />
        <Row k="Modo" v={isStandalone() ? 'INSTALADA' : 'NAVEGADOR'} />
        <Row
          k="Almacenamiento"
          v={boot ? 'OK' : 'FALLA — DATOS NO SE GUARDAN'}
          tone={boot ? 'text-ok' : 'text-alert'}
        />
        <Row k="Arranques" v={boot ? String(boot.bootCount) : '—'} />
        <Row k="Primer arranque" v={boot ? fmtDate(boot.firstBoot) : '—'} />
      </dl>
    </HudFrame>
  );
}
