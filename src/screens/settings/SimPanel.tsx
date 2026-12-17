import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { HoldButton } from '@/components/ui/HoldButton';
import { KV } from '@/components/ui/KV';
import { SIM_DAYS } from '@/core/sim/generate';
import { dayKey, fmtDay } from '@/core/time/dates';
import { enterSim, exitSim, readSimFlag } from '@/state/sim';

const hhmm = (iso: string) => new Date(iso).toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false });

/** Entrar y salir del modo simulación (campaña de prueba sin tocar los datos reales). */
export function SimPanel() {
  const flag = readSimFlag();
  const [err, setErr] = useState<string | null>(null);
  const run = async (fn: () => Promise<{ ok: boolean; error?: string }>) => {
    setErr(null);
    const r = await fn();
    if (!r.ok) setErr(r.error ?? 'No se pudo.');
  };

  return (
    <div id="sim-panel" className="scroll-mt-16">
      <HudFrame label="Modo simulación" accent={flag ? 'active' : 'line'}>
        {flag ? (
          <>
            <dl>
              <KV k="Estado" v="Simulando · datos de prueba" tone="text-active" />
              <KV k="Desde" v={`${fmtDay(dayKey(new Date(flag.since)))} · ${hhmm(flag.since)}`} />
            </dl>
            <p className="mt-3 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
              Tus datos reales esperan guardados en el teléfono. Al salir vuelven exactos; todo lo que cargaste en la simulación se descarta.
            </p>
            <HoldButton className="mt-3" tone="active" onConfirm={() => run(() => exitSim())}>
              Mantener para salir
            </HoldButton>
          </>
        ) : (
          <>
            <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
              Campaña de prueba de {SIM_DAYS} días (pesajes, comidas, carreras GPS, fuerza, medidas…) para ver la app llena o probar sin miedo. Tus datos se
              guardan en el teléfono y vuelven exactos al salir. Las copias automáticas se pausan mientras tanto.
            </p>
            <HoldButton className="mt-3" tone="active" onConfirm={() => run(() => enterSim())}>
              Mantener para simular
            </HoldButton>
          </>
        )}
        <div role="status">{err && <p className="mt-2 text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">✕ {err}</p>}</div>
      </HudFrame>
    </div>
  );
}
