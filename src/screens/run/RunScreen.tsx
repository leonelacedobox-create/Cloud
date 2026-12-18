import { SunButton } from '@/components/ui/SunButton';
import { useEffect, useRef, useState } from 'react';
import { ManualRunSheet } from '@/components/run/ManualRunSheet';
import { Screen } from '@/components/layout/Screen';
import { LazyRunMap } from '@/components/map/LazyRunMap';
import { GhostPicker } from '@/components/run/GhostPicker';
import { GoalPicker } from '@/components/run/GoalPicker';
import { TestPicker, TestResultCard } from '@/components/run/TestPicker';
import { TEST_SHORT } from '@/core/training/fitnessTest';
import { WarmupPrompt } from '@/components/training/WarmupPrompt';
import { CooldownPrompt } from '@/components/training/CooldownPrompt';
import { finishRoutine, routineStore } from '@/state/routine';
import { hideRoutine } from '@/state/sheets';
import { IntervalHud } from '@/components/run/IntervalHud';
import { IntervalPicker } from '@/components/run/IntervalPicker';
import { elapsedMs } from '@/core/run/engine';
import type { IntervalCfg } from '@/core/run/intervals';
import { useNow } from '@/core/time/useNow';
import { useWakeLock, type WakeState } from '@/core/device/wakeLock';
import { GpsSignal } from '@/components/run/GpsSignal';
import { LiveRunHud } from '@/components/run/LiveRunHud';
import { RunLockOverlay } from '@/components/run/RunLockOverlay';
import { LapButton } from '@/components/run/LapButton';
import { LapsTable } from '@/components/run/LapsTable';
import { KcalMinuteChart } from '@/components/charts/KcalMinuteChart';
import { RunDebrief } from '@/components/run/RunDebrief';
import { RunTagsPicker } from '@/components/run/RunTagsPicker';
import { RouteWarning } from '@/components/run/RouteWarning';
import { KmPaceChart } from '@/components/charts/KmPaceChart';
import { lockRun } from '@/state/runLock';
import { LOW_BATTERY, readBattery, type BatterySample } from '@/core/device/battery';
import { PowerLine } from '@/components/run/PowerLine';
import '@/state/runPower';
import { NewRecords } from '@/components/records/NewRecords';
import { RunSummaryCard } from '@/components/run/RunSummaryCard';
import { SplitsTable } from '@/components/run/SplitsTable';
import { computeSplits } from '@/core/run/splits';
import { Button } from '@/components/ui/Button';
import { HoldButton } from '@/components/ui/HoldButton';
import { Toggle } from '@/components/ui/Toggle';
import { HudFrame } from '@/components/hud/HudFrame';
import { brokenBy } from '@/core/records/records';
import { useStore } from '@/core/storage/persisted';
import { useReadable } from '@/core/store/store';
import { summarize } from '@/core/run/summary';
import { gpsQuality } from '@/core/run/persist';
import { acquireGps, gpsBlocked, gpsStore, readinessOf } from '@/state/gps';
import { useMission } from '@/state/mission';
import { discardSession, finishSession, pauseSession, resumeSession, routeIssuesStore, runStore, savedRunStore, startSession } from '@/state/run';
import { deleteRun, runsStore } from '@/state/runs';
import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { setSetting, settingsStore } from '@/state/settings';
import { usePainZones } from '@/state/pains';
import { runBlockedBy } from '@/core/body/pain';
import { int, pct } from '@/core/format/number';
import { EvacuationAccess } from '@/modules/evacuation/EvacuationSetupModal';
import { EvacuationDrill, EvacuationHud } from '@/modules/evacuation/EvacuationHud';
import { EvacuationSummary } from '@/modules/evacuation/EvacuationSummary';
import { useEvacLive } from '@/modules/evacuation/session';
import { EVAC_ACCURACY_M } from '@/modules/evacuation/engine';

export function RunScreen() {
  const s = useReadable(runStore);
  // GPS "caliente" mientras la pantalla está abierta, para fijar señal antes de salir.
  // Se apaga solo a los 3 min sin iniciar: no se drena batería en la mochila.
  // Mientras dura un calentamiento guiado el GPS no se duerme: al terminar, la señal ya está fija.
  const [warm, setWarm] = useState(true);
  const warming = useStore(routineStore)?.kind === 'warmup';
  useEffect(() => {
    if (warming) setWarm(true);
  }, [warming]);
  useEffect(() => {
    if (!warm) return;
    const release = acquireGps();
    const t = warming ? undefined : setTimeout(() => setWarm(false), 180_000);
    return () => {
      clearTimeout(t);
      release();
    };
  }, [warm, warming]);
  const gps = useReadable(gpsStore);

  const { runMode } = useStore(settingsStore);
  const kg = useMission()?.currentKg ?? 80;
  const [manual, setManual] = useState(false);
  const usesGps = runMode !== 'intervals';
  const noGps = usesGps && gpsBlocked(gps.status);
  const drill = useEvacLive()?.sim ?? false;
  if (s.status === 'running' || s.status === 'paused') return <LiveLayout />;
  if (drill) return <EvacuationDrill />;

  return (
    <Screen title="Correr" aside={<SunButton />}>
      {s.status === 'idle' && (
        <>
          <ModeSwitch mode={runMode} />
          <GpsSignal />
          {!warm && (
            <Button tone="ghost" onClick={() => setWarm(true)}>
              GPS en reposo (ahorro) · Reactivar
            </Button>
          )}
          {runMode === 'run' ? (
            <>
              <GoalPicker />
              <GhostPicker />
            </>
          ) : runMode === 'test' ? (
            <TestPicker />
          ) : (
            <IntervalPicker />
          )}
          <LowBatteryWarning />
          <PreRunOptions />
          {warm && usesGps && <WeakGpsWarning />}
          <PainWarning />
          <WarmupPrompt kg={kg} />
          {noGps && (
            <p id="no-gps" className="border-l-4 border-alert bg-panel p-3 text-xs font-semibold uppercase tracking-[0.1em] text-alert">
              Sin GPS no se mide la carrera: sumaría tiempo y 0 km. Registrala a mano o hacé intervalos (van por tiempo).
            </p>
          )}
          <Button
            size="lg"
            tone={runMode === 'run' ? 'ok' : 'alert'}
            className="h-16"
            disabled={noGps}
            aria-describedby={noGps ? 'no-gps' : undefined}
            onClick={() => {
              // calentamiento a medias: se guarda lo hecho y se larga
              if (routineStore.get()?.kind === 'warmup') {
                finishRoutine();
                hideRoutine();
              }
              startSession();
            }}
          >
            {runMode === 'run' ? 'Iniciar carrera' : runMode === 'test' ? 'Iniciar prueba' : 'Iniciar intervalos'}
          </Button>
          <Button tone="ghost" onClick={() => setManual(true)}>
            Registro manual (cinta / sin GPS)
          </Button>
          <ManualRunSheet open={manual} onClose={() => setManual(false)} />
          <EvacuationAccess />
        </>
      )}
      {s.status === 'finished' && <Finished />}
    </Screen>
  );
}

/** Dolor fuerte en una zona que la carrera castiga: se avisa antes de largar (no se bloquea: la decisión es tuya). */
function PainWarning() {
  const z = runBlockedBy(usePainZones());
  if (!z) return null;
  return (
    <p className="border-l-4 border-alert bg-panel p-3 text-xs font-semibold uppercase tracking-[0.1em] text-alert" role="alert" data-pain-run={z.key}>
      {z.name} en {z.level}/10. Hoy no se corre: correr con dolor fuerte es pedir una lesión de meses.
    </p>
  );
}

/** Batería baja antes de salir: el GPS gasta; sin batería no hay carrera registrada. */
function LowBatteryWarning() {
  const { eco } = useStore(settingsStore);
  const [b, setB] = useState<BatterySample | null>(null);
  useEffect(() => {
    void readBattery().then(setB);
  }, []);
  if (!b || b.charging || b.level >= LOW_BATTERY) return null;
  return (
    <div className="border-l-4 border-alert bg-panel p-3" role="alert" data-lowbatt={b.level}>
      <p className="text-xs font-semibold uppercase tracking-[0.1em] text-alert">
        Batería {b.level} %. El GPS gasta {eco ? '— ahorro extremo activo.' : 'mucho: activá el ahorro extremo o no llegás.'}
      </p>
      {!eco && (
        <Button tone="ghost" className="mt-2 w-full" onClick={() => setSetting('eco', true)}>
          Activar ahorro extremo
        </Button>
      )}
    </div>
  );
}

/** Aviso «no largues»: con su propio reloj de 1 s para no redibujar toda la pantalla. */
function WeakGpsWarning() {
  const gps = useReadable(gpsStore);
  const r = readinessOf(gps, useNow(1000).getTime());
  if (!(r === 'none' || r === 'stale' || r === 'poor')) return null;
  return (
    <p className="border-l-4 border-alert bg-panel p-3 text-xs font-semibold uppercase tracking-[0.1em] text-alert">
      Señal sin fijar. Si salís ahora, perdés metros. Esperá «Listo para largar».
    </p>
  );
}

function ModeSwitch({ mode }: { mode: 'run' | 'intervals' | 'test' }) {
  return (
    <div className="flex flex-wrap gap-1" role="radiogroup" aria-label="Tipo de sesión">
      {(
        [
          ['run', 'Carrera'],
          ['intervals', 'Intervalos'],
          ['test', 'Prueba'],
        ] as const
      ).map(([m, label]) => (
        <button
          key={m}
          type="button"
          role="radio"
          aria-checked={mode === m}
          onClick={() => setSetting('runMode', m)}
          className={`h-12 min-w-max flex-1 border px-2 text-xs font-bold uppercase tracking-[0.08em] ${mode === m ? 'border-active bg-active text-void' : 'border-line text-dim'}`}
        >
          {label}
        </button>
      ))}
    </div>
  );
}

function PreRunOptions() {
  const st = useStore(settingsStore);
  return (
    <HudFrame label="Opciones de sesión" accent="line">
      <Toggle
        label="Auto-pausa"
        hint="Pausa sola si frenás >5 s (semáforo) o caminás muy lento"
        on={st.autoPause}
        onChange={(v) => setSetting('autoPause', v)}
      />
      <Toggle
        label="Modo supervivencia"
        hint="Pantalla siempre encendida en carrera (más batería, cero bloqueos)"
        on={st.survival}
        onChange={(v) => setSetting('survival', v)}
      />
      <Toggle
        label="Ahorro extremo"
        hint="Sin mapa, sin pantalla siempre encendida y números cada 2 s: para batería baja o carreras largas"
        on={st.eco}
        onChange={(v) => setSetting('eco', v)}
      />
      <Toggle label="Mapa en carrera" hint="Apagado ahorra batería" on={st.mapInRun} onChange={(v) => setSetting('mapInRun', v)} />
      <Toggle
        label="Velocidad en km/h"
        hint="En vez de ritmo min/km (carrera e historial)"
        on={st.speedUnit === 'kmh'}
        onChange={(v) => setSetting('speedUnit', v ? 'kmh' : 'pace')}
      />
      <Toggle
        label="Comparar con la carrera anterior"
        hint="En vivo: segundos adelante o atrás de tu última carrera a la misma distancia"
        on={st.vsLast}
        onChange={(v) => setSetting('vsLast', v)}
      />
      <Toggle
        label="Bloqueo automático"
        hint="Al iniciar, la pantalla ignora toques; se libera manteniendo apretado 1,5 s"
        on={st.autoLock}
        onChange={(v) => setSetting('autoLock', v)}
      />
      <Toggle label="Voz por km" hint="Kilómetro y ritmo en voz alta · acento y velocidad en Ajustes" on={st.voice} onChange={(v) => setSetting('voice', v)} />
      <Toggle label="Pitido por km" on={st.beep} onChange={(v) => setSetting('beep', v)} />
      <Toggle label="Vibración por km" on={st.vibrate} onChange={(v) => setSetting('vibrate', v)} />
    </HudFrame>
  );
}

/** Reloj de 250 ms sólo para los intervalos: si no hay, la vista en carrera no se redibuja 4 veces por segundo. */
function LiveIntervals({ cfg }: { cfg: IntervalCfg }) {
  const s = useReadable(runStore);
  const now = useNow(250).getTime();
  return <IntervalHud cfg={cfg} elapsedMs={elapsedMs(s, now)} />;
}

/** Vista en carrera: sin scroll. Números arriba, mapa flexible, controles al pulgar. */
function LiveLayout() {
  const s = useReadable(runStore);
  const gps = useReadable(gpsStore);
  const { mapInRun: mapSetting, survival: survSetting, eco } = useStore(settingsStore);
  // Ahorro extremo: sin mapa ni pantalla siempre encendida, pase lo que pase con esas opciones.
  const mapInRun = mapSetting && !eco;
  const survival = survSetting && !eco;
  const wake = useWakeLock(survival);
  // en evacuación manda la persecución: números de carrera compactos (como en intervalos)
  const evac = useEvacLive();
  const compact = !!s.intervals || (!!evac && !evac.sim);
  // se llega desde abajo de Correr (la tarjeta de evacuación): la vista en carrera arranca arriba, no a mitad
  const top = useRef<HTMLDivElement>(null);
  useEffect(() => {
    top.current?.closest('main')?.scrollTo({ top: 0 });
  }, []);

  return (
    <div ref={top} className="flex h-full flex-col gap-3 p-3 short:gap-2 short:p-2">
      <EvacuationHud />
      {s.intervals && <LiveIntervals cfg={s.intervals} />}
      {s.test && (
        <p className="shrink-0 border border-alert py-1 text-center text-[0.625rem] font-bold uppercase tracking-[0.2em] text-alert short:hidden" data-live-test={s.test}>
          Prueba {TEST_SHORT[s.test]} · a fondo · corta sola
        </p>
      )}
      <LiveRunHud compact={compact} maxAccM={evac && !evac.sim ? EVAC_ACCURACY_M : undefined} lean={!!evac && !evac.sim} />
      <div className="relative min-h-0 flex-1 short:hidden">
        {mapInRun ? (
          <LazyRunMap points={s.points} position={gps.last} live className="h-full" targetPaceS={s.targetPaceS} />
        ) : (
          <div className="flex h-full items-center justify-center border border-dashed border-line text-[0.625rem] uppercase tracking-[0.25em] text-dim">
            {eco ? 'Ahorro extremo · mapa y pantalla fija apagados' : 'Mapa apagado · ahorro de batería'}
          </div>
        )}
        <div className="pointer-events-none absolute bottom-2 left-2 right-2 z-[500] flex flex-wrap gap-2 [&>*]:pointer-events-auto">
          <button
            type="button"
            disabled={eco}
            onClick={() => setSetting('mapInRun', !mapInRun)}
            className="min-h-11 whitespace-nowrap border border-line bg-void px-3 py-2 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim"
          >
            Mapa {mapInRun ? 'off' : 'on'}
          </button>
          <SurvivalButton on={survival} state={wake} />
          <SunButton />
        </div>
      </div>
      <div className="flex shrink-0 gap-2">
        {!s.intervals && <LapButton />}
        <span className="hidden short:contents">
          <SurvivalButton on={survival} state={wake} compact />
        </span>
        <button
          type="button"
          onClick={lockRun}
          aria-label="Bloquear pantalla contra toques"
          className={`h-11 whitespace-nowrap border border-active bg-void px-3 text-[0.625rem] font-bold uppercase tracking-[0.1em] text-active ${s.intervals ? 'flex-1' : ''}`}
        >
          Bloquear
        </button>
      </div>
      <div className="grid shrink-0 grid-cols-2 gap-3">
        {s.status === 'running' ? (
          <HoldButton tone="active" holdMs={1000} onConfirm={() => pauseSession()} className="short:h-14">
            Pausar
          </HoldButton>
        ) : (
          <Button size="lg" tone="ok" className="h-16 short:h-14" onClick={() => resumeSession()}>
            Reanudar
          </Button>
        )}
        <HoldButton tone="alert" holdMs={2000} onConfirm={() => finishSession()} className="short:h-14">
          Finalizar
        </HoldButton>
      </div>
      <RunLockOverlay />
    </div>
  );
}

function GpsQualityLine({ q }: { q: number | null }) {
  if (q === null) return null;
  const tone = q >= 90 ? 'text-ok' : q >= 70 ? 'text-active' : 'text-alert';
  return (
    <p className={`text-center text-xs uppercase tracking-[0.12em] ${tone}`}>
      Calidad GPS: {pct(q)} lecturas válidas{q < 70 ? ' · distancia poco confiable' : ''}
    </p>
  );
}

const WAKE_TEXT: Record<WakeState, string> = { on: 'Superv. ON', off: 'Superv. OFF', unsupported: 'Sin wake lock', error: 'Superv. falló' };

/** Modo supervivencia: Wake Lock API para que el celular no se bloquee. */
function SurvivalButton({ on, state, compact = false }: { on: boolean; state: WakeState; compact?: boolean }) {
  const tone = state === 'on' ? 'border-ok text-ok' : on && state !== 'off' ? 'border-alert text-alert' : 'border-line text-dim';
  const text = on ? WAKE_TEXT[state] : 'Superv. OFF';
  return (
    <button
      type="button"
      onClick={() => setSetting('survival', !on)}
      className={`whitespace-nowrap border bg-void font-bold uppercase ${compact ? 'h-11 px-2 text-[0.625rem] tracking-[0.1em]' : 'min-h-11 px-3 py-2 text-[0.625rem] tracking-[0.2em]'} ${tone}`}
      aria-pressed={on}
    >
      {compact ? (
        <>
          Sup {state === 'on' ? '✓' : on && state !== 'off' ? '✗' : 'off'}
          <span className="sr-only"> · modo supervivencia: {text}</span>
        </>
      ) : (
        text
      )}
    </button>
  );
}

function Finished() {
  const s = useReadable(runStore);
  const saved = useReadable(savedRunStore);
  const kg = useMission()?.currentKg ?? 80;
  const runs = useStore(runsStore);
  const broken = saved ? brokenBy(runs, saved) : [];
  const savedRec = saved ? runs.find((r) => r.id === saved) : undefined;
  const issues = useReadable(routeIssuesStore);
  return (
    <>
      <EvacuationSummary />
      <RouteWarning />
      <NewRecords list={broken} />
      {savedRec?.test && <TestResultCard run={savedRec} runs={runs} />}
      <RunSummaryCard sum={summarize(s, kg)} />
      {s.distanceM >= 1000 && <CooldownPrompt kg={kg} endedAt={savedRec?.endedAt ?? Date.now()} />}
      {savedRec && <RunDebrief run={savedRec} runs={runs} />}
      {savedRec && <RunTagsPicker run={savedRec} />}
      {s.points.length > 1 && <LazyRunMap points={s.points} className="h-72" targetPaceS={s.targetPaceS} />}
      <KmPaceChart points={s.points} splitsMs={computeSplits(s.points).map((x) => x.durationMs)} totalMs={s.activeMs} targetPaceS={s.targetPaceS} />
      <SplitsTable splits={computeSplits(s.points)} points={s.points} totalMs={s.activeMs} />
      {s.laps.length > 0 && <LapsTable laps={s.laps} endMs={s.activeMs} endM={s.distanceM} />}
      <KcalMinuteChart points={s.points} kg={kg} activeMs={s.activeMs} />
      <GpsQualityLine q={gpsQuality(s)} />
      <PowerLine activeMs={s.activeMs} />
      <p className={`text-center text-xs font-bold uppercase tracking-[0.12em] ${saved ? 'text-ok' : 'text-alert'}`}>
        {saved ? `✔ Guardada · +${int(summarize(s, kg).kcal)} kcal al presupuesto de hoy` : issues.includes('vehicle') ? 'Ruta sospechosa: no se guardó' : 'Muy corta: no se guardó'}
      </p>
      <Button size="lg" tone="ghost" onClick={discardSession}>
        Cerrar informe
      </Button>
      {saved && (
        <ConfirmButton
          onConfirm={() => {
            deleteRun(saved);
            discardSession();
          }}
          armedLabel="Se borra del historial. Confirmá"
        >
          Eliminar esta carrera
        </ConfirmButton>
      )}
    </>
  );
}
