import { STORAGE_KEYS } from '@/config/app';
import { WARNINGS } from '@/core/discipline/craving';
import { FAST, GOAL_DONE, SLOW } from '@/core/run/announce';
import { AHEAD, BEHIND, ON, type MessageBank } from '@/core/mission/messages';
import { checkPhrase, cleanMotto, EMPTY_PHRASES, KIND_MARKERS, OFF_MAX, parsePhrases, poolOf, type PhraseCheck, type PhraseKind, type PhraseMode, type PhrasesState } from '@/core/phrases/phrases';
import { createPersistedStore } from '@/core/storage/persisted';

export const phrasesStore = createPersistedStore<PhrasesState>({
  key: STORAGE_KEYS.phrases,
  version: 1,
  initial: EMPTY_PHRASES,
  parse: parsePhrases,
});

export const SYSTEM_PHRASES: Record<PhraseKind, readonly string[]> = { behind: BEHIND, ahead: AHEAD, on: ON, craving: WARNINGS, slow: SLOW, fast: FAST, goal: GOAL_DONE };

export function addPhrase(kind: PhraseKind, raw: string): PhraseCheck {
  const s = phrasesStore.get();
  const c = checkPhrase(raw, s.mine[kind], KIND_MARKERS[kind]);
  if (c.ok) phrasesStore.set({ ...s, mine: { ...s.mine, [kind]: [...s.mine[kind], c.text] } });
  return c;
}

/** Corrige una frase propia en su lugar (se valida contra las demás). */
export function editPhrase(kind: PhraseKind, index: number, raw: string): PhraseCheck {
  const s = phrasesStore.get();
  const others = s.mine[kind].filter((_, i) => i !== index);
  const c = checkPhrase(raw, others, KIND_MARKERS[kind]);
  if (c.ok) phrasesStore.set({ ...s, mine: { ...s.mine, [kind]: s.mine[kind].map((p, i) => (i === index ? c.text : p)) } });
  return c;
}

/** Silencia (o reactiva) una frase del sistema. */
export const toggleSystemPhrase = (text: string) =>
  phrasesStore.set((s) => ({ ...s, off: s.off.includes(text) ? s.off.filter((p) => p !== text) : [...s.off, text].slice(-OFF_MAX) }));

export const removePhrase = (kind: PhraseKind, index: number) =>
  phrasesStore.set((s) => ({ ...s, mine: { ...s.mine, [kind]: s.mine[kind].filter((_, i) => i !== index) } }));

export const setPhraseMode = (mode: PhraseMode) => phrasesStore.set((s) => ({ ...s, mode }));
export const setMotto = (raw: string) => phrasesStore.set((s) => ({ ...s, motto: cleanMotto(raw) }));

export const poolFor = (s: PhrasesState, kind: PhraseKind) => poolOf(SYSTEM_PHRASES[kind], s.mine[kind], s.mode, s.off);

export const bankOf = (s: PhrasesState): MessageBank => ({ behind: poolFor(s, 'behind'), ahead: poolFor(s, 'ahead'), on: poolFor(s, 'on') });

/** Lema para las tarjetas compartibles (undefined = el del sistema). */
export const mottoOf = (s: PhrasesState) => s.motto || undefined;
