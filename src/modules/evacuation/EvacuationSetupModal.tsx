import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { Sheet } from '@/components/ui/Sheet';
import { Slider } from '@/components/ui/Slider';
import { Toggle } from '@/components/ui/Toggle';
import { dec, int } from '@/core/format/number';
import { fmtDuration, fmtPace } from '@/core/run/format';
import { caughtStandingS, EXTRACT_KM, extractAtHordeS, HORDE_KMH, hordePaceS, LEAD_M, type EvacConfig } from './config';
import { resetEvacConfig, setEvacConfig, useEvacConfig } from './storageAdapter';
import { startDrill, startEvacuation } from './session';
import { previewEvacSound } from './audioEngine';
import { EvacuationTally } from './EvacuationSummary';
import { useReadable } from '@/core/store/store';
import { gpsBlocked, gpsStore } from '@/state/gps';

const hordeText = (c: EvacConfig) => `${dec(c.hordeSpeedKmh)} km/h · ${fmtPace(hordePaceS(c))}/km`;

/** Acceso desde Correr: resumen de la configuración guardada y la hoja para cambiarla. No toca la carrera normal. */
export function EvacuationAccess() {
  const c = useEvacConfig();
  const [open, setOpen] = useState(false);
  const flags = [c.surgeEnabled && 'Oleadas', c.noRadarMode && 'Sin radar', c.debtOnCaught && 'Deuda si caés', !c.ambience && 'Horda muda'].filter(Boolean).join(' · ');
  return (
    <HudFrame label="Protocolo de Evacuación" accent="alert">
      <p className="text-xs font-semibold uppercase tracking-[0.1em] text-ink" data-evac-summary>
        Horda a {hordeText(c)} · ventaja {int(c.initialLeadMeters)} m · helicóptero a {dec(c.extractionDistanceKm)} km
      </p>
      {flags && <p className="mt-1 text-[0.625rem] font-bold uppercase tracking-[0.15em] text-active">{flags}</p>}
      <EvacuationTally />
      <Button tone="ghost" className="mt-3" onClick={() => setOpen(true)} aria-haspopup="dialog">
        Configurar evacuación
      </Button>
      <EvacuationSetupModal open={open} onClose={() => setOpen(false)} />
    </HudFrame>
  );
}

/** Hoja de configuración: cada cambio se guarda al instante en `dos:evac`. */
function EvacuationSetupModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  return (
    <Sheet open={open} onClose={onClose} title="Protocolo de Evacuación" tone="alert">
      {open && <Setup />}
    </Sheet>
  );
}

function Setup() {
  const c = useEvacConfig();
  const noGps = gpsBlocked(useReadable(gpsStore).status);
  return (
    <div className="flex flex-col gap-3">
      <p className="text-xs uppercase leading-relaxed tracking-[0.1em] text-dim">
        La horda sale detrás tuyo. El helicóptero espera adelante. Si te alcanza, es baja en combate: los km reales cuentan igual.
      </p>
      <Slider
        label="Velocidad de la horda"
        value={c.hordeSpeedKmh}
        min={HORDE_KMH.min}
        max={HORDE_KMH.max}
        step={HORDE_KMH.step}
        display={hordeText(c)}
        onChange={(v) => setEvacConfig({ hordeSpeedKmh: v })}
      />
      <Slider
        label="Distancia a la extracción"
        value={c.extractionDistanceKm}
        min={EXTRACT_KM.min}
        max={EXTRACT_KM.max}
        step={EXTRACT_KM.step}
        display={`${dec(c.extractionDistanceKm)} km`}
        onChange={(v) => setEvacConfig({ extractionDistanceKm: v })}
      />
      <Slider
        label="Ventaja inicial"
        value={c.initialLeadMeters}
        min={LEAD_M.min}
        max={LEAD_M.max}
        step={LEAD_M.step}
        display={`${int(c.initialLeadMeters)} m`}
        onChange={(v) => setEvacConfig({ initialLeadMeters: v })}
      />
      <p className="border-l-4 border-active bg-void p-3 text-xs font-semibold uppercase leading-relaxed tracking-[0.1em] text-active" data-evac-brief>
        Ritmo mínimo {fmtPace(hordePaceS(c))}/km: a ese ritmo llegás en {fmtDuration(extractAtHordeS(c) * 1000)}. Si te frenás, te alcanzan en{' '}
        {fmtDuration(caughtStandingS(c) * 1000)}.
      </p>
      <div>
        <Toggle label="Oleadas" hint="La horda acelera por tramos sin aviso" on={c.surgeEnabled} onChange={(v) => setEvacConfig({ surgeEnabled: v })} />
        <Toggle label="Sin radar" hint="El HUD oculta la distancia exacta: solo voz y sonido" on={c.noRadarMode} onChange={(v) => setEvacConfig({ noRadarMode: v })} />
        <Toggle label="Deuda si te atrapan" hint="Baja en combate anota km de deuda (los km reales cuentan igual)" on={c.debtOnCaught} onChange={(v) => setEvacConfig({ debtOnCaught: v })} />
        <Toggle label="Sonido de la horda" hint="Latido y horda que se acercan; la voz sigue «Voz» de Correr" on={c.ambience} onChange={(v) => setEvacConfig({ ambience: v })} />
      </div>
      <Button tone="ghost" onClick={previewEvacSound}>
        Probar sonido (horda a 30 m)
      </Button>
      <p className="text-[0.625rem] font-semibold uppercase leading-relaxed tracking-[0.1em] text-dim">
        Oleadas y Sin radar entran en juego en el Parche F. La deuda de una baja es lo que faltaba hasta el helicóptero. La
        auto-pausa no corre: pausar es pausa táctica y la horda sigue avanzando. Si el teléfono corta el sonido con la pantalla apagada, la vibración sigue avisando; en
        Android sacá la app de la optimización de batería (Ajustes → Apps → DEFICIT//OS → Batería → Sin restricciones).
      </p>
      {noGps && (
        <p id="evac-no-gps" className="border-l-4 border-alert bg-void p-3 text-xs font-semibold uppercase tracking-[0.1em] text-alert">
          Sin GPS no hay persecución: activá la ubicación o probá el simulacro.
        </p>
      )}
      <Button tone="alert" size="lg" disabled={noGps} aria-describedby={noGps ? 'evac-no-gps' : undefined} onClick={() => startEvacuation()}>
        Iniciar evacuación
      </Button>
      <Button tone="ghost" onClick={() => startDrill()}>
        Simulacro (sin GPS ni historial)
      </Button>
      <Button tone="ghost" onClick={resetEvacConfig}>
        Valores por defecto
      </Button>
    </div>
  );
}
