import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { Sheet } from '@/components/ui/Sheet';
import { Segmented } from '@/components/ui/Segmented';
import { Slider } from '@/components/ui/Slider';
import { Toggle } from '@/components/ui/Toggle';
import { dec, int } from '@/core/format/number';
import { fmtDuration, fmtPace } from '@/core/run/format';
import { caughtStandingS, EXTRACT_KM, extractAtHordeS, HORDE_KMH, hordePaceS, hotZoneM, LEAD_M, minPaceS, REPORT_MIN, type EvacConfig } from './config';
import { STORY_CHOICES, storyTitle, type StoryChoice } from './story';
import { evacStore, resetEvacConfig, setEvacConfig, useEvacConfig } from './storageAdapter';
import { startDrill, startEvacuation } from './session';
import { previewBaseVoice, previewEvacSound } from './audioEngine';
import { EvacuationTally, modsText } from './EvacuationSummary';
import { useReadable } from '@/core/store/store';
import { gpsBlocked, gpsStore } from '@/state/gps';

const hordeText = (c: EvacConfig) => `${dec(c.hordeSpeedKmh)} km/h · ${fmtPace(hordePaceS(c))}/km`;

/** Voz de la base (C2 0.0.107): cada cuántos minutos el parte y qué historia cuenta la radio. */
const REPORT_OPTS = REPORT_MIN.map((m) => ({ value: String(m), label: m === 0 ? 'No' : String(m) }));
const STORY_OPTS = STORY_CHOICES.map((v) => ({ value: v, label: storyTitle(v) }));

/** Acceso desde Correr: resumen de la configuración guardada y la hoja para cambiarla. No toca la carrera normal. */
export function EvacuationAccess() {
  const c = useEvacConfig();
  const [open, setOpen] = useState(false);
  const flags = [modsText(c), c.debtOnCaught && 'Deuda si caés', !c.ambience && 'Horda muda', c.qaPanel && 'Panel de prueba'].filter(Boolean).join(' · ');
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

/** Voz de la base: parte de situación, apoyo e historia por la radio. Todo sale por «Voz» de Correr. */
function VoiceOfBase({ c }: { c: EvacConfig }) {
  return (
    <section className="flex flex-col gap-2 border-t border-line pt-3" aria-labelledby="evac-voice-title" data-evac-voice>
      <h3 id="evac-voice-title" className="text-xs font-black uppercase tracking-[0.2em] text-active">
        Voz de la base
      </h3>
      <div>
        <p className="mb-1 text-[0.625rem] font-semibold uppercase tracking-[0.15em] text-dim">
          Parte de situación · cada cuántos minutos
        </p>
        <Segmented
          full
          label="Parte de situación: cada cuántos minutos"
          value={String(c.reportEveryMin)}
          options={REPORT_OPTS}
          onChange={(v) => setEvacConfig({ reportEveryMin: Number(v) })}
        />
        <p className="mt-1 text-[0.625rem] uppercase tracking-[0.1em] text-dim">A cuánto está la horda, cuánto le sacaste o te descontó y cuánto falta</p>
      </div>
      <Toggle label="Apoyo de la base" hint="Aliento y técnica cada 2 a 4 min, según si ganás o perdés terreno. Nunca encima de un aviso" on={c.support} onChange={(v) => setEvacConfig({ support: v })} />
      <div>
        <p className="mb-1 text-[0.625rem] font-semibold uppercase tracking-[0.15em] text-dim">Historia por la radio</p>
        <Segmented full label="Historia por la radio" value={c.story} options={STORY_OPTS} onChange={(story: StoryChoice) => setEvacConfig({ story })} />
        <p className="mt-1 text-[0.625rem] uppercase leading-relaxed tracking-[0.1em] text-dim">
          Te la cuentan mientras avanzás, con un final si llegás y otro si te atrapan. «Rotan»: una distinta en cada evacuación. Todo se escucha con «Voz» prendida en Correr.
        </p>
      </div>
      <Button tone="ghost" onClick={() => previewBaseVoice(c, evacStore.get().log.length)}>
        Escuchar la radio
      </Button>
    </section>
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
        Ritmo mínimo {fmtPace(minPaceS(c))}/km{c.heavyLoad ? ' con la carga' : ''}: a ese ritmo llegás en {fmtDuration(extractAtHordeS(c) * 1000)}. Si te frenás, te
        alcanzan en {fmtDuration(caughtStandingS(c) * 1000)}.
      </p>
      <div>
        <Toggle label="Oleadas" hint="Frenesí: 40 s a +35 %, cada 2,5 a 4,5 min, sin aviso previo" on={c.surgeEnabled} onChange={(v) => setEvacConfig({ surgeEnabled: v })} />
        <Toggle label="Puntos de control" hint="Al 25, 50 y 75 % del camino: +50 m de ventaja y las kcal hasta ahí" on={c.checkpoints} onChange={(v) => setEvacConfig({ checkpoints: v })} />
        <Toggle label="Carga pesada" hint="Tu velocidad cuenta al 90 % contra la horda (kcal y km reales, iguales)" on={c.heavyLoad} onChange={(v) => setEvacConfig({ heavyLoad: v })} />
        <Toggle
          label="Extracción caliente"
          hint={`En los últimos ${int(hotZoneM(c))} m la horda corre un 25 % más rápido`}
          on={c.hotExtraction}
          onChange={(v) => setEvacConfig({ hotExtraction: v })}
        />
        <Toggle label="Sin radar" hint="El HUD oculta la distancia a la horda: solo voz, sonido y «lejos / cerca / encima»" on={c.noRadarMode} onChange={(v) => setEvacConfig({ noRadarMode: v })} />
        <Toggle label="Deuda si te atrapan" hint="Baja en combate anota km de deuda (los km reales cuentan igual)" on={c.debtOnCaught} onChange={(v) => setEvacConfig({ debtOnCaught: v })} />
        <Toggle label="Sonido de la horda" hint="Latido y horda que se acercan; la voz sigue «Voz» de Correr" on={c.ambience} onChange={(v) => setEvacConfig({ ambience: v })} />
        <Toggle label="Panel de prueba" hint="En el simulacro: forzar frenesí, cortar el GPS y probar la voz" on={c.qaPanel} onChange={(v) => setEvacConfig({ qaPanel: v })} />
      </div>
      <VoiceOfBase c={c} />
      <Button tone="ghost" onClick={previewEvacSound}>
        Probar sonido (horda a 30 m)
      </Button>
      <p className="text-[0.625rem] font-semibold uppercase leading-relaxed tracking-[0.1em] text-dim">
        Frenesí y extracción caliente no se suman: manda el más fuerte. La deuda de una baja es lo que faltaba hasta el helicóptero.
        La auto-pausa no corre: pausar es pausa táctica y la horda sigue avanzando. Si el teléfono corta el sonido con la pantalla apagada, la vibración sigue avisando; en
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
