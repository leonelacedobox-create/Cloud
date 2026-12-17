import { STORAGE_KEYS } from '@/config/app';
import { WARNINGS } from '@/core/discipline/craving';
import { AHEAD, BEHIND, ON, type MessageBank } from '@/core/mission/messages';
import { checkPhrase, cleanMotto, EMPTY_PHRASES, parsePhrases, poolOf, type PhraseCheck, type PhraseKind, type PhraseMode, type PhrasesState } from '@/core/phrases/phrases';
import { createPersistedStore } from '@/core/storage/persisted';

export const phrasesStore = createPersistedStore<PhrasesState>({
  key: STORAGE_KEYS.phrases,
  version: 1,
  initial: EMPTY_PHRASES,
  parse: parsePhrases,
});

export const SYSTEM_PHRASES: Record<PhraseKind, readonly string[]> = { behind: BEHIND, ahead: AHEAD, on: ON, craving: WARNINGS };

export function addPhrase(kind: PhraseKind, raw: string): PhraseCheck {
  const s = phrasesStore.get();
  const c = checkPhrase(raw, s.mine[kind]);
  if (c.ok) phrasesStore.set({ ...s, mine: { ...s.mine, [kind]: [...s.mine[kind], c.text] } });
  return c;
}

export const removePhrase = (kind: PhraseKind, index: number) =>
  phrasesStore.set((s) => ({ ...s, mine: { ...s.mine, [kind]: s.mine[kind].filter((_, i) => i !== index) } }));

export const setPhraseMode = (mode: PhraseMode) => phrasesStore.set((s) => ({ ...s, mode }));
export const setMotto = (raw: string) => phrasesStore.set((s) => ({ ...s, motto: cleanMotto(raw) }));

export const poolFor = (s: PhrasesState, kind: PhraseKind) => poolOf(SYSTEM_PHRASES[kind], s.mine[kind], s.mode);

export const bankOf = (s: PhrasesState): MessageBank => ({ behind: poolFor(s, 'behind'), ahead: poolFor(s, 'ahead'), on: poolFor(s, 'on') });

/** Lema para las tarjetas compartibles (undefined = el del sistema). */
export const mottoOf = (s: PhrasesState) => s.motto || undefined;
