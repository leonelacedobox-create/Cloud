import { dec, int } from '@/core/format/number';
import type { EvacConfig } from './config';
import { progressM, type EvacLive, type EvacPhase } from './engine';

/**
 * Lo que dice y cómo suena la evacuación (C2 0.0.103), en puro: sin navegador, sin reloj propio. El motor de audio
 * (`audioEngine.ts`) lo conecta con la voz, los pitidos y la vibración que ya tiene la app.
 */

/** Pausa mínima entre dos frases (las urgentes, la largada y el final, no esperan). */
export const VOICE_GAP_MS = 12_000;
/** Distancias de la horda que se anuncian al cruzarlas hacia abajo. */
const GAP_MARKS = [100, 50, 25, 10] as const;
/** Un umbral ya dicho se rearma cuando la ventaja vuelve a abrirse: 10 m o 30 % por encima. */
const rearmAt = (m: number) => m + Math.max(10, m * 0.3);

export interface Cue {
  /** una frase nueva con la misma clave reemplaza a la que esperaba turno */
  key: string;
  text: string;
  /** mayor sale primero */
  prio: number;
  at: number;
  /** vencida, ya no sirve: no se dice */
  ttl: number;
  /** corta lo que suena, vacía la cola y sale ya */
  urgent?: boolean;
}

/**
 * Cola de voz con pausa mínima: nunca dos frases a menos de `gapMs`, lo más urgente primero, lo vencido se descarta.
 * Todo lo que se dice pasa por acá (también los km y las vueltas de la carrera), así nada pisa un aviso de la horda.
 */
export function createVoiceQueue(speak: (text: string) => void, gapMs = VOICE_GAP_MS) {
  let q: Cue[] = [];
  let lastAt = -Infinity;
  const pump = (now: number) => {
    q = q.filter((c) => now - c.at <= c.ttl);
    if (!q.length || now - lastAt < gapMs) return;
    q.sort((a, b) => b.prio - a.prio || a.at - b.at);
    const c = q.shift()!;
    lastAt = now;
    speak(c.text);
  };
  return {
    push(c: Cue) {
      if (c.urgent) {
        q = [];
        lastAt = c.at;
        speak(c.text);
        return;
      }
      q = q.filter((x) => x.key !== c.key);
      q.push(c);
      pump(c.at);
    },
    pump,
    get pending() {
      return q.length;
    },
    /** cuándo salió la última frase (ms) */
    get lastAt() {
      return lastAt;
    },
    reset() {
      q = [];
      lastAt = -Infinity;
    },
  };
}

/**
 * El umbral más chico recién cruzado (null: nada nuevo) y la lista de los ya dichos. Si la ventaja salta de 120 a 40 m
 * se dice solo «50» (y el 100 queda dicho). Los dichos se rearman cuando la ventaja vuelve a abrirse.
 */
export function crossMark(said: readonly number[], gapM: number): { mark: number | null; said: number[] } {
  const keep = said.filter((m) => gapM <= rearmAt(m));
  const crossed = GAP_MARKS.filter((m) => gapM < m && !keep.includes(m));
  if (!crossed.length) return { mark: null, said: keep };
  const mark = Math.min(...crossed);
  return { mark, said: [...new Set([...keep, ...GAP_MARKS.filter((m) => m >= mark)])] };
}

/** Cada umbral con sus variantes (C2 0.0.107): la primera es la de siempre y rotan en orden; el número va siempre. */
const MARK_LINES: Record<(typeof GAP_MARKS)[number], readonly string[]> = {
  100: ['Horda a 100 metros. Apretá el paso.', 'Cien metros. Ya los escucho desde acá. Apretá.', 'Horda a 100 metros. No es momento de mirar atrás.'],
  50: ['Horda a 50 metros. Crítico. Corré.', '50 metros. Zona crítica. ¡Corré ya!', 'Crítico: horda a 50 metros. ¡Movete!'],
  25: ['Horda a 25 metros. Te respiran en la nuca.', '25 metros. Los tenés encima. ¡Más rápido!', 'Horda a 25 metros. ¡No te dejes alcanzar!'],
  10: ['¡Horda a 10 metros! ¡Ahora o nunca!', '¡10 metros! ¡Todo lo que tengas!', '¡Horda a 10 metros! ¡Corré por tu vida!'],
};
/** El aviso del umbral `m`; `n`: cuántas veces ya se dijo ese umbral en esta evacuación. */
export const markLine = (m: number, n = 0) => {
  const list = MARK_LINES[m as (typeof GAP_MARKS)[number]];
  return list ? list[n % list.length]! : `Horda a ${int(m)} metros.`;
};

/** Sin radar: la horda en palabras (las mismas que el HUD). */
const RADAR_CLOSE_M = 50;
const RADAR_NEAR_M = 150;
export const radarWord = (gapM: number) => (gapM < RADAR_CLOSE_M ? 'encima' : gapM < RADAR_NEAR_M ? 'cerca' : 'lejos');

/** Número para la voz: «3», no «3,0» (que se lee «tres coma cero»). */
export const spoken = (n: number) => dec(n).replace(/,0$/, '');

/** Al tocar «Iniciar»: corto, entra en los 10 s de la cuenta regresiva. */
export const briefingLine = (c: EvacConfig, sim: boolean) =>
  `${sim ? 'Simulacro de evacuación' : 'Protocolo de evacuación'}. Horda a ${int(c.initialLeadMeters)} metros, a ${spoken(c.hordeSpeedKmh)} kilómetros por hora. ` +
  `Helicóptero a ${spoken(c.extractionDistanceKm)} ${c.extractionDistanceKm === 1 ? 'kilómetro' : 'kilómetros'}. Guardá el teléfono.`;

export const GO_LINE = '¡Ya! Corré.';
const PAUSE_LINE = 'Pausa táctica. La horda no espera.';
const STALL_LINE = 'Frenaste. La horda no espera.';
/** Variantes (C2 0.0.107): la primera es la de siempre. */
export const PAUSE_LINES = [PAUSE_LINE, 'Pausa táctica. Ellos siguen caminando.', 'Pausa táctica. Cada segundo quieto es un metro menos.'] as const;
export const STALL_LINES = [STALL_LINE, 'Estás quieto. Ellos no. Arrancá.', 'Te frenaste. Se escuchan más cerca. Movete.'] as const;

// ── Extras (C2 0.0.105) ──
export const FRENZY_LINE = '¡Frenesí! La horda acelera. Aguantá 40 segundos.';
const FRENZY_END_LINE = 'Fin del frenesí. La horda vuelve a su ritmo.';
export const FRENZY_END_LINES = [FRENZY_END_LINE, 'Se terminó el frenesí. Lo aguantaste. Ahora recuperá.', 'Fin del frenesí. Bien bancado. La horda afloja.'] as const;
export const TEST_LINE = 'Prueba de voz. Horda a 50 metros. Crítico. Corré.';

/** Punto de control: el señuelo y las kcal reales hasta acá (null: simulacro, sin kcal). */
export const checkpointLine = (n: number, total: number, kcal: number | null) =>
  `Punto de control ${n} de ${total}. Señuelo: la horda pierde 50 metros.${kcal !== null && kcal >= 1 ? ` Llevás ${int(kcal)} kilocalorías.` : ''}`;

export const hotLine = (m: number) => `Extracción caliente. Últimos ${int(m)} metros: la horda acelera. Dalo todo.`;

export function finalLine(l: EvacLive): string {
  if (l.phase === 'EXTRACTED') return `Extracción completada. ${dec(progressM(l) / 1000, 2)} kilómetros reales. La horda quedó a ${int(l.gapM)} metros.`;
  if (l.phase === 'CAUGHT') return 'Baja en combate. La horda te alcanzó. Los kilómetros reales cuentan igual.';
  return l.sim ? 'Simulacro terminado.' : 'Evacuación abortada. La carrera se guarda igual.';
}

/** Cuánto suena cada capa según la ventaja: la horda se oye desde 250 m y el latido desde 120 m. */
export interface Mix {
  /** volumen de la horda (0 a 0,3) */
  horde: number;
  /** pasa-bajos de la horda (Hz): lejos, un rumor sordo; encima, nítida */
  cutoff: number;
  /** latidos por minuto (0 = sin latido) */
  bpm: number;
  /** volumen del latido */
  heart: number;
}

const clamp01 = (x: number) => Math.min(1, Math.max(0, x));

/** `fast`: la horda acelerada (frenesí o extracción caliente): se oye más fuerte y más nítida. */
export function mixFor(gapM: number, phase: EvacPhase, fast = false): Mix {
  if (phase !== 'COUNTDOWN' && phase !== 'ACTIVE' && phase !== 'CRITICAL') return { horde: 0, cutoff: 160, bpm: 0, heart: 0 };
  const g = Math.max(0, gapM);
  const p = clamp01(1 - g / 250);
  const h = clamp01(1 - g / 120);
  const boost = fast ? 1.6 : 1;
  return {
    horde: Math.round(Math.min(0.32, (0.03 + 0.27 * p * p) * boost) * 1000) / 1000,
    cutoff: Math.round(160 + 1600 * p * p + (fast ? 500 : 0)),
    bpm: h > 0 ? Math.round(64 + 86 * h) : 0,
    heart: h > 0 ? Math.round((0.35 + 0.5 * h) * 100) / 100 : 0,
  };
}

/** Cuánto tapa la voz al ambiente (ms): una estimación por largo de la frase (el puente de Android no avisa el final). */
export const speechMs = (text: string) => 900 + text.length * 65;
