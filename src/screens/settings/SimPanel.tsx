import { useEffect, useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { HoldButton } from '@/components/ui/HoldButton';
import { KV } from '@/components/ui/KV';
import { simSummary } from '@/core/sim/clean';
import { SIM_DAYS } from '@/core/sim/generate';
import { dayKey, fmtDay } from '@/core/time/dates';
import type { AutoCopy } from '@/state/backup';
import { cleanSimData, discardSim, enterSim, exitSim, exitSimFromCopy, hasRealCopy, readSimFlag, rescueCopy, simLeftovers } from '@/state/sim';

const hhmm = (iso: string) => new Date(iso).toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hour12: false });
const NOTE = 'mt-3 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim';

/** Entrar y salir del modo simulación, y limpiar datos de prueba que hayan quedado mezclados con los reales. */
export function SimPanel() {
  const flag = readSimFlag();
  const [msg, setMsg] = useState<{ text: string; bad?: boolean } | null>(null);
  const [realCopy, setRealCopy] = useState<boolean | null>(null);
  const [rescue, setRescue] = useState<AutoCopy | null>(null);
  const [left, setLeft] = useState(() => (flag ? [] : simLeftovers()));

  useEffect(() => {
    if (!flag) return;
    let alive = true;
    void hasRealCopy().then((ok) => {
      if (!alive) return;
      setRealCopy(ok);
      if (!ok) void rescueCopy().then((c) => alive && setRescue(c));
    });
    return () => {
      alive = false;
    };
  }, [flag]);

  const act = async (fn: () => Promise<{ ok: boolean; error?: string }> | { ok: boolean; error?: string }) => {
    setMsg(null);
    const r = await fn();
    if (!r.ok) setMsg({ text: `✕ ${r.error ?? 'No se pudo.'}`, bad: true });
  };
  const clean = async () => {
    setMsg(null);
    const n = left.length;
    const r = await cleanSimData();
    if (!r.ok) return setMsg({ text: `✕ ${r.error}`, bad: true });
    setLeft(simLeftovers());
    setMsg({ text: `✔ ${n} dato${n === 1 ? '' : 's'} de prueba quitado${n === 1 ? '' : 's'} · queda copia para deshacer en Respaldo` });
  };

  return (
    <div id="sim-panel" className="scroll-mt-16">
      <HudFrame label="Modo simulación" accent={flag ? 'active' : left.length ? 'alert' : 'line'}>
        {flag ? (
          <>
            <dl>
              <KV k="Estado" v="Simulando · datos de prueba" tone="text-active" />
              <KV k="Desde" v={`${fmtDay(dayKey(new Date(flag.since)))} · ${hhmm(flag.since)}`} />
            </dl>
            {realCopy !== false ? (
              <>
                <p className={NOTE}>Tus datos reales esperan guardados en el teléfono. Al salir vuelven exactos; todo lo que cargaste en la simulación se descarta.</p>
                <HoldButton className="mt-3" tone="active" onConfirm={() => act(() => exitSim())}>
                  Mantener para salir
                </HoldButton>
              </>
            ) : (
              <div data-rescue>
                <p className="mt-3 text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">
                  ✕ No está la copia de tus datos reales (el navegador borró la bóveda). Elegí cómo salir:
                </p>
                {rescue && (
                  <HoldButton className="mt-3" tone="active" onConfirm={() => act(() => exitSimFromCopy(rescue))}>
                    Mantener para volver a la copia del {fmtDay(rescue.day)}
                  </HoldButton>
                )}
                <p className={NOTE}>
                  {rescue ? 'O, si tenés un .json exportado, descartá la simulación y restauralo desde el alta.' : 'Sin copias automáticas reales. Si tenés un .json exportado, descartá la simulación y restauralo desde el alta.'}
                </p>
                <HoldButton className="mt-3" tone="alert" onConfirm={() => act(() => discardSim())}>
                  Mantener para descartar y empezar de cero
                </HoldButton>
              </div>
            )}
          </>
        ) : (
          <>
            {left.length > 0 && (
              <div className="mb-3 border border-alert p-2" data-leftovers>
                <p className="text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">⚠ Datos de prueba mezclados con los tuyos: {simSummary(left)}.</p>
                <p className="mt-1 text-[0.625rem] uppercase leading-relaxed tracking-[0.12em] text-dim">
                  Llegaron al combinar un respaldo de la simulación. Los pesajes y medidas no se pueden separar: revisalos a mano.
                </p>
                <HoldButton className="mt-2" tone="alert" onConfirm={clean}>
                  Mantener para limpiar
                </HoldButton>
              </div>
            )}
            <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
              Campaña de prueba de {SIM_DAYS} días (pesajes, comidas, carreras GPS, fuerza, medidas…) para ver la app llena o probar sin miedo. Tus datos se
              guardan en el teléfono y vuelven exactos al salir. Las copias automáticas se pausan mientras tanto.
            </p>
            <HoldButton className="mt-3" tone="active" onConfirm={() => act(() => enterSim())}>
              Mantener para simular
            </HoldButton>
          </>
        )}
        <div role="status">{msg && <p className={`mt-2 text-xs font-bold uppercase leading-relaxed tracking-[0.1em] ${msg.bad ? 'text-alert' : 'text-ok'}`}>{msg.text}</p>}</div>
      </HudFrame>
    </div>
  );
}
