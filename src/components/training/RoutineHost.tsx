import { useEffect, useMemo, useRef, useState } from 'react';
import { Sheet } from '@/components/ui/Sheet';
import { HoldButton } from '@/components/ui/HoldButton';
import { Button } from '@/components/ui/Button';
import { startCooldown } from './CooldownPrompt';
import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { beep, unlockAudio } from '@/core/audio/beep';
import { say } from '@/core/audio/speech';
import { useWakeLock } from '@/core/device/wakeLock';
import { fmtDuration } from '@/core/run/format';
import { useStore } from '@/core/storage/persisted';
import { useReadable } from '@/core/store/store';
import { cueFor, stepTitle, type Beep } from '@/core/training/cues';
import { MOVES } from '@/core/training/moves';
import { buildTimeline, positionAt, workSteps, type Position } from '@/core/training/timeline';
import type { Workout, WorkoutKind } from '@/core/training/workout';
import { useNow } from '@/core/time/useNow';
import { buzz } from '@/state/feedback';
import { notify } from '@/state/notify';
import { cancelRoutine, elapsedOf, finishRoutine, routineStore, skipStep, togglePause, type RoutineSession } from '@/state/routine';
import { settingsStore } from '@/state/settings';
import { hideRoutine, routineSheetStore, showRoutine } from '@/state/sheets';
import { int } from '@/core/format/number';

/** Cómo se llama el trabajo según la sesión: no es lo mismo un HIIT que estirar. */
const WORK_WORD: Record<WorkoutKind, string> = { express: 'A fondo', hiit: 'A fondo', test: 'A fondo', warmup: 'Activá', cooldown: 'Soltá', activeRest: 'Suave' };

const BEEPS: Record<Beep, () => void> = {
  go: () => beep(1320, 160, 1),
  rest: () => beep(660, 220, 1),
  tick: () => beep(880, 70, 1),
  done: () => beep(1320, 180, 3, 100),
};

/**
 * Rutina guiada, montada una sola vez en la app: corre aunque la hoja esté minimizada
 * (voz y pitidos siguen) y retoma tras recargar porque el reloj es absoluto.
 */
export function RoutineHost() {
  const session = useStore(routineStore);
  const open = useReadable(routineSheetStore);
  const [result, setResult] = useState<Workout | 'short' | null>(null);
  const kg = useRef(80);
  if (session) kg.current = session.kg;
  if (!session && !result) return null;
  return (
    <>
      {session && <Engine s={session} onDone={setResult} />}
      <Sheet open={open} onClose={hideRoutine} title={session ? session.label : 'Rutina'} tone="active">
        {session ? <Player s={session} onDone={setResult} /> : result && <Result r={result} kg={kg.current} onClose={() => (setResult(null), hideRoutine())} />}
      </Sheet>
    </>
  );
}

/** Reloj, voz, pitidos, pantalla encendida y cierre automático: siempre montado, con la hoja abierta o no. */
function Engine({ s, onDone }: { s: RoutineSession; onDone: (r: Workout | 'short') => void }) {
  const paused = s.pausedAt !== null;
  const now = useNow(paused ? 60_000 : 250);
  useWakeLock(!paused);
  const tl = useMemo(() => buildTimeline(s.steps), [s.steps]);
  const pos = positionAt(tl, elapsedOf(s, now.getTime()));
  usePlayerCues(pos, paused, s.startedAt);
  useEffect(() => {
    if (!pos.finished) return;
    onDone(endRoutine());
    showRoutine();
  }, [pos.finished, onDone]);
  return null;
}

/** Lo que se ve: el mismo reloj absoluto, sin efectos (los maneja Engine). */
function Player({ s, onDone }: { s: RoutineSession; onDone: (r: Workout | 'short') => void }) {
  const paused = s.pausedAt !== null;
  const now = useNow(paused ? 60_000 : 250);
  const tl = useMemo(() => buildTimeline(s.steps), [s.steps]);
  const elapsed = elapsedOf(s, now.getTime());
  const pos = positionAt(tl, elapsed);

  const step = pos.step;
  const total = workSteps(tl);
  const doneWork = tl.steps.slice(0, pos.index).filter((x) => x.kind === 'work').length + (step?.kind === 'work' ? 1 : 0);
  const stepPct = step && step.s > 0 ? Math.min(1, pos.inMs / (step.s * 1000)) : 1;
  const tone = step?.kind === 'work' ? 'text-active' : step?.kind === 'rest' ? 'text-water-lite' : 'text-ink';
  const bar = step?.kind === 'work' ? 'bg-active' : 'bg-water-lite';
  const stop = () => onDone(endRoutine());

  return (
    <div className="flex flex-col gap-3" data-routine={step?.kind ?? 'end'}>
      <div className="flex items-baseline justify-between text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim">
        <span>
          Ejercicio <span className="tabular-nums text-ink">{Math.max(1, doneWork)}</span>/{total}
          {step?.tag && step.kind === 'work' ? ` · ${step.tag}` : ''}
        </span>
        <span className="tabular-nums">Faltan {fmtDuration(tl.totalMs - elapsed + 999)}</span>
      </div>
      <div className="h-1 bg-line" aria-hidden>
        <div className="h-full bg-ink/60" style={{ width: `${Math.min(100, (elapsed / tl.totalMs) * 100)}%` }} />
      </div>

      <div className="flex min-h-64 flex-col items-center justify-center border-2 border-line bg-void px-3 py-4 text-center short:min-h-48" role="timer" aria-live="off">
        <span className={`text-[0.6875rem] font-bold uppercase tracking-[0.3em] ${tone}`}>
          {paused ? 'En pausa' : step?.kind === 'work' ? WORK_WORD[s.kind] : step?.kind === 'rest' ? 'Pausa' : 'Preparate'}
        </span>
        <h3 className={`mt-1 text-3xl font-black uppercase leading-tight ${tone}`} data-move>
          {step?.kind === 'work' ? stepTitle(step) : step?.kind === 'rest' ? 'Respirá' : 'En posición'}
        </h3>
        <span className={`mt-2 text-[6rem] font-black leading-none tabular-nums short:text-[4.5rem] ${paused ? 'text-dim' : tone}`} data-left>
          {Math.ceil(pos.leftMs / 1000)}
        </span>
        <div className="mt-3 h-1.5 w-full bg-line" aria-hidden>
          <div className={`h-full ${bar}`} style={{ width: `${stepPct * 100}%` }} />
        </div>
        <p className="mt-3 min-h-8 text-xs text-dim">
          {step?.kind === 'work' && step.move ? MOVES[step.move].cue : pos.next ? (
            <>
              Sigue: <b className="font-bold uppercase text-ink">{stepTitle(pos.next)}</b>
            </>
          ) : (
            'Último esfuerzo.'
          )}
        </p>
      </div>
      {/* lector de pantalla: sólo cambios de paso, no cada segundo */}
      <p className="sr-only" aria-live="polite">
        {paused ? 'Rutina en pausa' : `${stepTitle(step)}${step?.kind === 'work' ? `, ${Math.round(step.s)} segundos` : ''}`}
      </p>

      <div className="grid grid-cols-2 gap-2">
        <Button tone={paused ? 'active' : 'ghost'} size="lg" onClick={() => (unlockAudio(), togglePause())}>
          {paused ? 'Seguir' : 'Pausar'}
        </Button>
        <Button tone="ghost" size="lg" onClick={() => skipStep()} disabled={paused}>
          Saltar
        </Button>
      </div>
      <HoldButton onConfirm={stop} tone="alert">
        Terminar y guardar
      </HoldButton>
      <ConfirmButton onConfirm={() => (cancelRoutine(), hideRoutine())} className="min-h-11">
        Descartar sin guardar
      </ConfirmButton>
    </div>
  );
}

/** Guarda lo hecho y avisa. */
function endRoutine(): Workout | 'short' {
  const w = finishRoutine();
  if (!w) return 'short';
  notify({
    tone: w.partial ? 'active' : 'ok',
    log: true,
    title: `${w.label}: ${w.partial ? 'cortada' : 'completa'}`,
    body: `${fmtDuration(w.totalS * 1000)} · ${int(w.kcal)} kcal quemadas.${w.partial ? ' Se guardó lo hecho.' : ' Sin excusas.'}`,
  });
  return w;
}

/** Voz y pitidos al cambiar de paso y en los últimos 3 s. Al retomar tras recargar no repite lo ya dicho. */
function usePlayerCues(pos: Position, paused: boolean, startedAt: number) {
  const prev = useRef<Position | null>(null);
  const fresh = useRef(Date.now() - startedAt < 1500);
  useEffect(() => {
    if (paused) return;
    const p = prev.current;
    prev.current = pos;
    if (!p && !fresh.current) return; // retomada: arrancar callado desde donde está
    const c = cueFor(p, pos);
    const st = settingsStore.get();
    if (c.beep && st.beep) BEEPS[c.beep]();
    if (c.beep === 'go') buzz('routineGo');
    if (c.beep === 'rest') buzz('routineRest');
    if (c.speak && st.voice) say(c.speak);
  }, [pos, paused]);
}

function Result({ r, kg, onClose }: { r: Workout | 'short'; kg: number; onClose: () => void }) {
  if (r === 'short')
    return (
      <div className="flex flex-col gap-3" data-routine-result="short">
        <p className="text-sm font-bold uppercase tracking-[0.15em] text-alert">Menos de un minuto: no se guardó.</p>
        <p className="text-xs text-dim">Arrancar y cortar no es entrenar.</p>
        <Button onClick={onClose}>Cerrar</Button>
      </div>
    );
  return (
    <div className="flex flex-col gap-3" data-routine-result={r.partial ? 'partial' : 'full'}>
      <p className={`text-sm font-black uppercase tracking-[0.15em] ${r.partial ? 'text-active' : 'text-ok'}`}>{r.partial ? 'Rutina cortada: se guardó lo hecho.' : '✔ Rutina completa.'}</p>
      <dl className="grid grid-cols-3 gap-2 text-center">
        <Stat k="Tiempo" v={fmtDuration(r.totalS * 1000)} />
        <Stat k="Trabajo" v={fmtDuration(r.workS * 1000)} />
        <Stat k="Kcal" v={String(Math.round(r.kcal))} />
      </dl>
      {(r.kind === 'express' || r.kind === 'hiit') && (
        <Button tone="ghost" onClick={() => (onClose(), startCooldown(kg))}>
          Enfriar 5′ · guiado
        </Button>
      )}
      <Button onClick={onClose}>{r.kind === 'warmup' ? 'Listo: a correr' : 'Cerrar'}</Button>
    </div>
  );
}

function Stat({ k, v }: { k: string; v: string }) {
  return (
    <div className="border border-line px-2 py-2">
      <dt className="hud-label">{k}</dt>
      <dd className="text-xl font-black tabular-nums">{v}</dd>
    </div>
  );
}
