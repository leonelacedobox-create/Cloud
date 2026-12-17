import { useState, type FormEvent } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { Field } from '@/components/ui/Field';
import { Segmented } from '@/components/ui/Segmented';
import { Toggle } from '@/components/ui/Toggle';
import { KIND_HINT, KIND_LABEL, MOTTO_MAX, PHRASE_KINDS, PHRASE_MAX, type PhraseKind } from '@/core/phrases/phrases';
import { useStore } from '@/core/storage/persisted';
import { addPhrase, phrasesStore, removePhrase, setMotto, setPhraseMode, SYSTEM_PHRASES } from '@/state/phrases';

const KINDS = PHRASE_KINDS.map((k) => ({ value: k, label: KIND_LABEL[k] }));

/** Frases propias para el banner de misión y el protocolo de antojo, y el lema de las tarjetas. */
export function PhrasesPanel() {
  const st = useStore(phrasesStore);
  const [kind, setKind] = useState<PhraseKind>('behind');
  const [draft, setDraft] = useState('');
  const [err, setErr] = useState<string | null>(null);
  const [motto, setMottoDraft] = useState(st.motto);
  const mine = st.mine[kind];
  const total = PHRASE_KINDS.reduce((a, k) => a + st.mine[k].length, 0);

  const add = (e: FormEvent) => {
    e.preventDefault();
    const r = addPhrase(kind, draft);
    if (r.ok) {
      setDraft('');
      setErr(null);
    } else setErr(r.error);
  };

  return (
    <HudFrame label={`Frases propias · ${total}`} accent="line">
      <Segmented full label="Categoría" value={kind} options={KINDS} onChange={(k) => (setKind(k), setErr(null))} />
      <p className="mt-2 text-[0.625rem] uppercase tracking-[0.12em] text-dim">{KIND_HINT[kind]}</p>

      {mine.length > 0 ? (
        <ul className="mt-2" aria-label={`Mis frases de ${KIND_LABEL[kind].toLowerCase()}`}>
          {mine.map((p, i) => (
            <li key={p} className="flex items-start justify-between gap-2 border-b border-line py-1.5 last:border-b-0">
              <span className="text-xs leading-relaxed text-ink">{p}</span>
              <button type="button" onClick={() => removePhrase(kind, i)} aria-label={`Borrar: ${p}`} className="-mr-2 flex size-9 shrink-0 items-center justify-center text-sm text-alert">
                ✕
              </button>
            </li>
          ))}
        </ul>
      ) : (
        <p className="mt-2 text-[0.625rem] uppercase tracking-[0.12em] text-mute">Sin frases propias en esta categoría.</p>
      )}

      <form onSubmit={add} className="mt-3">
        <Field label="Nueva frase" value={draft} maxLength={PHRASE_MAX} onChange={(e) => setDraft(e.target.value)} error={err} placeholder={kind === 'behind' ? '{kg} kg de atraso. Corré {km} km.' : 'Escribila como te la dirías.'} enterKeyHint="done" />
        <Button type="submit" className="mt-2" disabled={draft.trim().length === 0}>
          Agregar
        </Button>
      </form>

      <div className="mt-3">
        <Toggle label="Solo las mías" hint="Si una categoría no tiene propias, se usan las del sistema" on={st.mode === 'mine'} onChange={(v) => setPhraseMode(v ? 'mine' : 'mix')} />
      </div>

      <details className="mt-2">
        <summary className="min-h-11 cursor-pointer py-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim">Ver las del sistema ({SYSTEM_PHRASES[kind].length})</summary>
        <ul className="pb-2">
          {SYSTEM_PHRASES[kind].map((p) => (
            <li key={p} className="py-1 text-[0.6875rem] leading-relaxed text-dim">
              {p}
            </li>
          ))}
        </ul>
      </details>

      <form
        className="mt-3 border-t border-line pt-3"
        onSubmit={(e) => {
          e.preventDefault();
          setMotto(motto);
        }}
      >
        <Field
          label="Lema de las tarjetas"
          value={motto}
          maxLength={MOTTO_MAX}
          placeholder="SIN EXCUSAS."
          onChange={(e) => setMottoDraft(e.target.value.toUpperCase())}
          onBlur={() => setMotto(motto)}
          suffix={`${motto.length}/${MOTTO_MAX}`}
          enterKeyHint="done"
        />
      </form>
    </HudFrame>
  );
}
