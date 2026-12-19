import type { EvacConfig } from './config';

/**
 * Historias por la radio (C2 0.0.107): alguien te habla mientras huís. Cada historia tiene una presentación a los 20 s
 * del «ya», capítulos que se cuentan al pasar por partes del camino (lejos de los puntos de control del 25, 50 y 75 %)
 * y un final distinto si llegás o si te atrapan. Puro: el motor de audio decide cuándo; acá, qué se dice.
 */

export const STORY_IDS = ['muestra', 'vuelo', 'faro'] as const;
export type StoryId = (typeof STORY_IDS)[number];
/** «auto»: una distinta en cada evacuación (rotan); «off»: sin historia. */
export type StoryChoice = 'auto' | 'off' | StoryId;
export const STORY_CHOICES: readonly StoryChoice[] = ['auto', ...STORY_IDS, 'off'];

/** La presentación sale a los 20 s del «ya» (después del «¡Ya! Corré.» y de acomodarse). */
export const STORY_INTRO_S = 20;

export interface Story {
  title: string;
  intro: string;
  /** [parte del camino (0 a 1), frase], en orden */
  beats: readonly (readonly [number, string])[];
  extracted: string;
  caught: string;
}

export const STORIES: Record<StoryId, Story> = {
  muestra: {
    title: 'La muestra',
    intro: 'Aquí Base, te habla Vera. En la mochila llevás la última muestra de la vacuna. Sin vos no hay cura. Corré y no mires atrás.',
    beats: [
      [0.12, 'Vera de nuevo. El hospital cayó hace diez minutos. Sos el único que salió de ahí. Mantené ese ritmo.'],
      [0.35, 'Los drones te ven desde arriba. La horda viene en fila, como si supiera adónde vas. No le des el gusto.'],
      [0.45, 'Te cuento algo: mi hermano está en el refugio que espera esa vacuna. No te lo digo para presionarte. Bueno, un poco sí.'],
      [0.6, 'Pasaste lo peor. El piloto ya prendió los motores. Dice que no espera a nadie. Le dije que a vos sí.'],
      [0.7, 'La muestra tiene que llegar fría. Igual que tu cabeza. Respirá y seguí.'],
      [0.85, 'Te veo en el radar. Estás a nada. Si te queda algo guardado, gastalo ahora.'],
    ],
    extracted: 'Muestra entregada. Vera, cambio y fuera. Gracias, de verdad.',
    caught: 'Vera llamando al corredor. Perdimos la señal. Mañana salimos de nuevo, y esta vez llegás.',
  },
  vuelo: {
    title: 'Último vuelo',
    intro: 'Aquí Ortega, piloto del último vuelo. Tengo combustible para una sola pasada y vos sos el único pasajero que falta.',
    beats: [
      [0.12, 'La ciudad se apagó. Desde acá arriba la horda parece un río negro. Vos sos el puntito que se mueve adelante.'],
      [0.35, 'Hace veinte años que vuelo y nunca dejé a nadie atrás. No me arruines el récord.'],
      [0.45, 'Tengo viento de frente. Vos también, seguro. Bajá la cabeza y empujá.'],
      [0.6, 'Ya te veo con los binoculares. Corrés feo, pero corrés. Con eso alcanza.'],
      [0.7, 'Motor caliente. Te bajo la escalera cuando llegues, ni un segundo antes.'],
      [0.85, 'Último tramo. Escucho el rotor y escucho a la horda. Que gane el rotor.'],
    ],
    extracted: 'Pasajero a bordo. Ortega, último vuelo, despegando. Buen trabajo, corredor.',
    caught: 'Ortega a Base: el pasajero no llegó. Doy una vuelta más. No, no hay combustible. Lo siento.',
  },
  faro: {
    title: 'Radio Faro',
    intro: 'Radio Faro, la única radio que sigue al aire. Hoy transmitimos en vivo la huida de un corredor. Sí, vos. No me hagas quedar mal.',
    beats: [
      [0.12, 'Para los que se suman: un corredor, una horda atrás y un helicóptero adelante. Las apuestas están parejas.'],
      [0.35, 'Llamó una oyente desde el refugio norte. Dice que te está alentando. Dice que corras. Eso lo digo yo, señora.'],
      [0.45, 'El tema musical de la tarde es tu respiración. Que no se corte, que estamos al aire.'],
      [0.6, 'Cambiaron las apuestas: ahora sos el favorito. No te la creas.'],
      [0.7, 'Mensaje de la producción: la horda no tiene piernas cansadas. Vos sí. Ganales igual.'],
      [0.85, 'Estamos en el final. Todo el refugio está en silencio, escuchando. Dale.'],
    ],
    extracted: '¡Lo logró! Radio Faro confirma: el corredor está a bordo. Mañana, otra transmisión.',
    caught: 'Silencio en el estudio. La horda alcanzó al corredor. Radio Faro despide la transmisión, con respeto.',
  },
};

export const isStoryChoice = (v: unknown): v is StoryChoice => typeof v === 'string' && (STORY_CHOICES as readonly string[]).includes(v);

/** Nombre para la pantalla. */
export const storyTitle = (c: StoryChoice) => (c === 'auto' ? 'Rotan' : c === 'off' ? 'Ninguna' : STORIES[c].title);

/**
 * Al largar: «auto» pasa a la que toca en la rotación (`n`: cuántas evacuaciones hay anotadas). La configuración
 * congelada de la evacuación guarda la elegida, así que al recuperar la app sigue la misma historia.
 */
export function resolveStory(c: EvacConfig, n: number): EvacConfig {
  if (c.story !== 'auto') return c;
  const i = ((Math.floor(n) % STORY_IDS.length) + STORY_IDS.length) % STORY_IDS.length;
  return { ...c, story: STORY_IDS[i] ?? 'muestra' };
}

/** La historia de una evacuación (null: sin historia). Una «auto» sin resolver (de una versión anterior) toma una fija. */
export function storyOf(c: EvacConfig, seed: number): Story | null {
  if (c.story === 'off') return null;
  if (c.story === 'auto') return STORIES[STORY_IDS[Math.abs(Math.floor(seed / 1000)) % STORY_IDS.length] ?? 'muestra'];
  return STORIES[c.story];
}

/** Primer capítulo que falta contar con `pct` del camino hecho (al recuperar la app no se repite lo ya contado). */
export const nextBeat = (s: Story, pct: number) => {
  const i = s.beats.findIndex(([p]) => p > pct);
  return i < 0 ? s.beats.length : i;
};

/**
 * Capítulo a contar al pasar de `from` (índice del próximo) con `pct` hecho: si se cruzaron varios de golpe (un corte
 * de GPS), solo el último; los anteriores quedan contados.
 */
export function beatAt(s: Story, from: number, pct: number): { text: string | null; next: number } {
  const next = Math.max(from, nextBeat(s, pct));
  if (next === from) return { text: null, next };
  return { text: s.beats[next - 1]?.[1] ?? null, next };
}

/** Cierre de la historia según cómo terminó (abortada o simulacro cortado: sin cierre). */
export function storyEnd(s: Story, phase: string): string | null {
  if (phase === 'EXTRACTED') return s.extracted;
  if (phase === 'CAUGHT') return s.caught;
  return null;
}
