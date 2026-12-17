import { playTones, unlockAudio } from '@/core/audio/beep';
import { vibrate } from '@/core/audio/speech';
import { SFX, type Sfx } from '@/core/audio/sfx';
import { eventDef, resolvePattern, type HapticEvent } from '@/core/audio/haptics';
import type { NoticeTone } from '@/core/notify/queue';
import { settingsStore } from './settings';

/** Ventana anti-ráfaga por tipo (ms): varios avisos juntos suenan una vez. */
export const SFX_GATE_MS: Record<Sfx, number> = { tap: 40, confirm: 350, success: 350, alert: 350, error: 350 };
const last = new Map<Sfx, number>();

export interface FeedbackOpts {
  /** ignora las preferencias (botón «Probar») */
  force?: boolean;
  /** sin vibración (para el click de cada botón) */
  silentHaptic?: boolean;
  now?: number;
}

/** Respuesta sensorial de la interfaz: sonido (si está activado) + vibración (si está activada). */
export function feedback(kind: Sfx, o: FeedbackOpts = {}): void {
  const now = o.now ?? Date.now();
  const prev = last.get(kind);
  if (!o.force && prev !== undefined && now - prev < SFX_GATE_MS[kind]) return;
  last.set(kind, now);
  const st = settingsStore.get();
  if (o.force || st.uiSound) {
    if (o.force) unlockAudio();
    playTones(SFX[kind]);
  }
  if (!o.silentHaptic && (o.force || st.haptics)) {
    const ms = resolvePattern(kind, st.hapticMap, st.hapticGain);
    if (ms.length) vibrate(ms);
  }
}

/**
 * Vibración de un evento con su patrón (el de fábrica o el que elegiste en Ajustes) y la intensidad elegida.
 * Carrera sigue «Vibración en carrera»; el resto, «Vibración háptica». `force` ignora ambas (botón Probar).
 */
export function buzz(ev: HapticEvent, o: { force?: boolean } = {}): number[] {
  const st = settingsStore.get();
  const on = eventDef(ev).group === 'carrera' ? st.vibrate : st.haptics;
  if (!o.force && !on) return [];
  const ms = resolvePattern(ev, st.hapticMap, st.hapticGain);
  if (ms.length) vibrate(ms);
  return ms;
}

export const toneSfx: Record<NoticeTone, Sfx> = { ok: 'success', alert: 'alert', active: 'confirm', water: 'confirm' };

/** Para tests. */
export const resetFeedbackGate = () => last.clear();
