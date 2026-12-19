import { int } from '@/core/format/number';
import { radarWord, spoken } from './callouts';
import { edgeMps, rand, type EvacLive } from './engine';

/**
 * Voz de la base (C2 0.0.107): lo que la radio dice además de los avisos. Puro: el motor de audio decide cuándo; acá,
 * qué se dice.
 * - Parte de situación cada tantos minutos: a cuánto está la horda (en palabras sin radar), cuánto le sacaste o te
 *   descontó desde el parte anterior y cuánto falta.
 * - Apoyo cada 2 a 4 min, según cómo venís: ganando terreno, perdiéndolo o parejo. Cada tanto, las kcal reales.
 * - Variantes: la misma situación no se dice siempre igual, y ninguna frase se repite hasta usar todas.
 */

/** Primer apoyo entre 75 y 135 s del «ya»; los siguientes, entre 150 y 240 s después del anterior. */
const SUPPORT_FIRST_S = [75, 60] as const;
const SUPPORT_NEXT_S = [150, 90] as const;
/** El apoyo no interrumpe: sale si la radio estuvo callada 25 s y no hay nada esperando; si no, prueba en 20 s. */
export const SUPPORT_QUIET_MS = 25_000;
export const SUPPORT_RETRY_S = 20;
/** Último empujón (sin «Extracción caliente», que ya tiene el suyo): al 92 % del camino, como mucho a 300 m del final. */
export const pushM = (km: number) => Math.min(300, km * 80);

/** Segundos (de persecución) hasta el próximo apoyo: el turno `n` con la semilla de la evacuación. */
export const supportAfterS = (seed: number, n: number) => {
  const [base, spread] = n === 0 ? SUPPORT_FIRST_S : SUPPORT_NEXT_S;
  return base + Math.round(rand(seed + 7, 300 + n) * spread);
};

/** Orden barajado (fijo por semilla y vuelta) de `len` frases. */
function order(len: number, seed: number, round: number): number[] {
  const a = Array.from({ length: len }, (_, i) => i);
  for (let i = len - 1; i > 0; i--) {
    const j = Math.floor(rand(seed, round * 101 + i) * (i + 1));
    [a[i], a[j]] = [a[j]!, a[i]!];
  }
  return a;
}

/** La frase del turno `n`: todas antes de repetir, y nunca la misma dos veces seguidas entre una vuelta y la otra. */
export function pick<T>(list: readonly T[], seed: number, n: number): T {
  const len = list.length;
  const round = Math.floor(n / len);
  const o = order(len, seed, round);
  if (round > 0 && len > 1 && o[0] === order(len, seed, round - 1)[len - 1]) [o[0], o[1]] = [o[1]!, o[0]!];
  return list[o[n % len]!]!;
}

/** Variante de un aviso: rota en orden (la primera es la de siempre). */
export const variant = (list: readonly string[], n: number) => list[n % list.length]!;

const leftText = (m: number) => {
  if (m < 1000) return `${int(Math.max(10, Math.round(m / 10) * 10))} metros`;
  const km = spoken(m / 1000);
  return `${km} ${km === '1' ? 'kilómetro' : 'kilómetros'}`;
};

/** Sin radar, lo ganado o perdido en palabras: rotan para que el parte no suene siempre igual. */
const TREND_WORDS = {
  up: [' y se está quedando', ', y cada vez más lejos', ': les estás ganando terreno'],
  down: [' y se acerca', ', pero se está acercando', ': te están ganando terreno'],
  same: ['', ', a la misma distancia', ', sin cambios'],
} as const;

export interface Report {
  /** minutos de persecución */
  minute: number;
  gapM: number;
  /** la ventaja del parte anterior (la inicial en el primero; null tras recuperar la app: sin comparación) */
  prevGapM: number | null;
  /** metros que faltan hasta el helicóptero */
  leftM: number;
  radar: boolean;
  /** tope de la ventaja (2 × la inicial): ahí «sin cambios» no es estar parejo, es tenerla a raya */
  maxGapM: number;
  /** número de parte, para rotar las palabras */
  n?: number;
}

/** Parte de situación. Sin radar la horda va en palabras, igual que en el HUD. */
export function reportLine(r: Report): string {
  const g = Math.max(0, r.gapM);
  const d = r.prevGapM === null ? 0 : Math.round(g - Math.max(0, r.prevGapM));
  const trend = d >= 10 ? 'up' : d <= -10 ? 'down' : 'same';
  const capped = trend !== 'down' && g >= r.maxGapM - 1;
  let head: string;
  if (r.radar) {
    const delta =
      r.prevGapM === null ? '' : capped ? ': la tenés a raya' : trend === 'up' ? `: les sacaste ${int(d)}` : trend === 'down' ? `: te descontaron ${int(-d)}` : ', sin cambios';
    head = `Horda a ${int(g)} metros${delta}`;
  } else head = `La horda está ${radarWord(g)}${r.prevGapM === null ? '' : capped ? ', la tenés a raya' : variant(TREND_WORDS[trend], r.n ?? 0)}`;
  return `Minuto ${int(r.minute)}. ${head}. Faltan ${leftText(r.leftM)}.`;
}

export type Mood = 'gaining' | 'losing' | 'steady';
/** Cómo venís contra la horda: más de 0,2 m/s (0,7 km/h) a favor o en contra, con la carga si la hay. */
const MOOD_MPS = 0.2;
export function moodOf(l: EvacLive): Mood {
  const e = edgeMps(l);
  return e > MOOD_MPS ? 'gaining' : e < -MOOD_MPS ? 'losing' : 'steady';
}

export const SUPPORT: Record<Mood, readonly string[]> = {
  gaining: [
    'Así se corre. Cada paso que das es ventaja.',
    'Les estás sacando metros. Mantené ese ritmo, no lo regales.',
    'Vas muy bien. La horda se está quedando.',
    'Eso es. Zancada larga y la mirada al frente.',
    'Los estás dejando atrás. Que te escuchen respirar de lejos.',
    'Buen ritmo, corredor. Así volvemos los dos a casa.',
    'Desde acá se ve clarito: a este ritmo no te alcanzan.',
    'Estás corriendo como alguien que quiere vivir. Seguí así.',
  ],
  losing: [
    'Te están descontando. Alargá la zancada, ahora.',
    'No aflojes. Mové los brazos más rápido y las piernas los siguen.',
    'La horda no se cansa. Vos tampoco. ¿Me escuchaste?',
    'Te veo bajar el ritmo. Subilo. Ya.',
    'Partí la distancia en pedazos: hasta la próxima esquina, y después la otra.',
    'Duele, ya sé. Duele más que te alcancen.',
    'Un minuto fuerte, nada más. Después vemos.',
    'Acordate por qué saliste hoy. Ahora apretá.',
  ],
  steady: [
    'Ritmo parejo. Respirá hondo y soltá los hombros.',
    'Mantené. No hace falta ser un héroe: hace falta no parar.',
    'Estás aguantando. Eso también es ganar.',
    'Mirá al frente, no atrás. Atrás ya sabemos qué hay.',
    'Seguís en carrera. Es lo único que importa ahora.',
    'Vas justo. Un poquito más rápido y empezás a sacarles ventaja.',
    'Ni ganás ni perdés. Si te sobra algo, este es un buen momento.',
    'Todo en orden por acá. Vos ocupate de correr.',
  ],
};

/** Consejos de técnica: cada cuarto apoyo, si no venís perdiendo (ahí no hay tiempo para clases). */
export const TIPS = [
  'Si el terreno se pone feo, pasos cortos y rápidos.',
  'Aflojá la mandíbula y las manos. La tensión gasta energía.',
  'Apoyá el pie debajo del cuerpo, no adelante. Menos freno, más avance.',
  'Tomá aire en dos pasos y soltalo en dos. Ritmo de radio.',
  'Codos a noventa grados. Los brazos marcan el paso.',
  'En la subida, mirá dos metros adelante y acortá el paso.',
  'Hombros abajo, pecho abierto. Respirá con la panza.',
  'Si tenés agua, un trago chico. Sin frenar.',
] as const;

/**
 * El apoyo número `n` de la evacuación: cada tercero, las kcal reales (si hay y pasan de 20); cada cuarto, un consejo
 * de técnica (si no venís perdiendo); si no, una frase según cómo venís. `turn` cuenta por lista, para rotar sin repetir.
 */
export function supportLine(n: number, mood: Mood, kcal: number | null, seed: number, turn: (k: string) => number): string {
  if (n % 3 === 2 && kcal !== null && kcal >= 20) return kcalLine(kcal, turn('kcal'));
  if (n % 4 === 3 && mood !== 'losing') return pick(TIPS, seed + 51, turn('tip'));
  return pick(SUPPORT[mood], seed + MOOD_SALT[mood], turn(mood));
}
const MOOD_SALT: Record<Mood, number> = { gaining: 11, losing: 23, steady: 37 };

/** Cada tercer apoyo, si hay kcal reales (no en el simulacro): lo que llevás quemado. */
export const kcalLine = (kcal: number, n: number) =>
  variant([`Llevás ${int(kcal)} kilocalorías. Cada una cuenta.`, `Van ${int(kcal)} kilocalorías. El déficit también se gana corriendo.`], n);

/** Saliste de la zona crítica (la ventaja volvió a pasar los 50 m). */
export const RECOVER_LINES = [
  'Saliste de la zona crítica. Bien ahí, no te relajes.',
  'Uf, eso estuvo cerca. Ahora sacales más.',
  'Fuera del crítico. Respirá, pero no frenes.',
] as const;

/** El último empujón, a `m` metros del helicóptero. */
export const pushLine = (m: number, n: number) =>
  variant([`Faltan ${int(m)} metros. Ya se escucha el rotor. Todo lo que te quede.`, `${int(m)} metros. La escalera está bajando. ¡Vamos!`], n);
