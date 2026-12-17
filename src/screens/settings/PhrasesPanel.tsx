import { useRef, useState, type FormEvent } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { Field } from '@/components/ui/Field';
import { Segmented } from '@/components/ui/Segmented';
import { Toggle } from '@/components/ui/Toggle';
import { say } from '@/core/audio/speech';
import { fillPhrase, groupOf, KIND_HINT, KIND_LABEL, KIND_MARKERS, MOTTO_MAX, PHRASE_GROUPS, PHRASE_KINDS, PHRASE_MAX, SAMPLE_VALUES, type PhraseGroup, type PhraseKind } from '@/core/phrases/phrases';
import { useStore } from '@/core/storage/persisted';
import { addPhrase, editPhrase, phrasesStore, poolFor, removePhrase, setMotto, setPhraseMode, SYSTEM_PHRASES, toggleSystemPhrase } from '@/state/phrases';

const GROUPS = PHRASE_GROUPS.map((g) => ({ value: g.id, label: g.label }));

/** Texto de frase con los marcadores («~{km}», «{kg}») sin cortar en dos renglones. */
function PhraseText({ text }: { text: string }) {
  return text.split(/(\S*\{\w+\}\S*)/).map((part, i) => (i % 2 ? <span key={i} className="whitespace-nowrap">{part}</span> : part));
}

/** Frases propias del comandante (banner, antojo y voz en carrera), las del sistema que se callan, y el lema. */
export function PhrasesPanel() {
  const st = useStore(phrasesStore);
  const [kind, setKind] = useState<PhraseKind>('behind');
  const [draft, setDraft] = useState('');
  const [editing, setEditing] = useState<number | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [motto, setMottoDraft] = useState(st.motto);
  const inputRef = useRef<HTMLDivElement>(null);
  const group = groupOf(kind);
  const kinds = PHRASE_GROUPS.find((g) => g.id === group)!.kinds;
  const mine = st.mine[kind];
  const markers = KIND_MARKERS[kind];
  const total = PHRASE_KINDS.reduce((a, k) => a + st.mine[k].length, 0);
  const system = SYSTEM_PHRASES[kind];
  const silenced = system.filter((p) => st.off.includes(p)).length;
  const pool = poolFor(st, kind);
  const preview = draft.trim() ? fillPhrase(draft.trim(), SAMPLE_VALUES) : '';
  const isVoice = group === 'voz';

  const pick = (k: PhraseKind) => {
    setKind(k);
    setErr(null);
    setEditing(null);
    setDraft('');
  };
  const submit = (e: FormEvent) => {
    e.preventDefault();
    const r = editing !== null ? editPhrase(kind, editing, draft) : addPhrase(kind, draft);
    if (r.ok) {
      setDraft('');
      setErr(null);
      setEditing(null);
    } else setErr(r.error);
  };
  const startEdit = (i: number) => {
    setEditing(i);
    setDraft(mine[i] ?? '');
    setErr(null);
    inputRef.current?.querySelector('input')?.focus();
  };
  const insert = (m: string) => {
    const tag = `{${m}}`;
    setDraft((d) => (d.length + tag.length > PHRASE_MAX ? d : d && !d.endsWith(' ') ? `${d} ${tag}` : `${d}${tag}`));
    inputRef.current?.querySelector('input')?.focus();
  };

  return (
    <HudFrame label={`Frases del comandante · ${total}`} accent="line">
      <Segmented full label="Dónde se usan" value={group} options={GROUPS} onChange={(g: PhraseGroup) => pick(PHRASE_GROUPS.find((x) => x.id === g)!.kinds[0]!)} />
      {kinds.length > 1 && (
        <div className="mt-2">
          <Segmented full label="Categoría" value={kind} options={kinds.map((k) => ({ value: k, label: KIND_LABEL[k] }))} onChange={pick} />
        </div>
      )}
      <p className="mt-2 text-[0.625rem] uppercase tracking-[0.12em] text-dim">{KIND_HINT[kind]}</p>
      <p className="mt-0.5 text-[0.625rem] uppercase tracking-[0.12em] text-dim" data-phrase-pool={pool.length}>
        En rotación: <span className="font-bold text-ink">{pool.length}</span> {pool.length === 1 ? 'frase' : 'frases'}
      </p>

      {mine.length > 0 ? (
        <ul className="mt-2" aria-label={`Mis frases de ${KIND_LABEL[kind].toLowerCase()}`}>
          {mine.map((p, i) => (
            <li key={p} className={`flex items-start justify-between gap-1 border-b border-line py-1.5 last:border-b-0 ${editing === i ? 'bg-void' : ''}`}>
              <span className="min-w-0 flex-1 break-words text-xs leading-relaxed text-ink"><PhraseText text={p} /></span>
              <button type="button" onClick={() => startEdit(i)} aria-label={`Editar: ${p}`} className="flex size-11 shrink-0 items-center justify-center text-sm text-active">
                ✎
              </button>
              <button
                type="button"
                onClick={() => {
                  removePhrase(kind, i);
                  if (editing !== null) (setEditing(null), setDraft(''));
                }}
                aria-label={`Borrar: ${p}`}
                className="-mr-2 flex size-11 shrink-0 items-center justify-center text-sm text-alert"
              >
                ✕
              </button>
            </li>
          ))}
        </ul>
      ) : (
        <p className="mt-2 text-xs uppercase tracking-[0.12em] text-dim">Sin frases propias en esta categoría.</p>
      )}

      <form onSubmit={submit} className="mt-3">
        <div ref={inputRef}>
          <Field
            label={editing !== null ? 'Corregir frase' : 'Nueva frase'}
            value={draft}
            maxLength={PHRASE_MAX}
            onChange={(e) => setDraft(e.target.value)}
            error={err}
            placeholder={markers.length ? `Ej.: ${SYSTEM_PHRASES[kind].find((p) => p.includes('{')) ?? 'Escribila como te la dirías.'}` : 'Escribila como te la dirías.'}
            suffix={`${draft.length}/${PHRASE_MAX}`}
            enterKeyHint="done"
          />
        </div>
        {markers.length > 0 && (
          <div className="mt-1.5 flex flex-wrap gap-1.5" aria-label="Insertar marcador">
            {markers.map((m) => (
              <button key={m} type="button" onClick={() => insert(m)} className="min-h-11 border border-line px-2 text-[0.6875rem] font-bold tracking-[0.06em] text-active active:bg-void">
                + {`{${m}}`}
              </button>
            ))}
          </div>
        )}
        {preview && (
          <div className="mt-2 border-l-2 border-active bg-void px-2 py-1.5" data-phrase-preview>
            <p className="text-[0.5625rem] uppercase tracking-[0.15em] text-dim">{markers.length ? 'Así sale (con números de ejemplo)' : 'Así sale'}</p>
            <p className="text-xs leading-relaxed text-ink">{preview}</p>
          </div>
        )}
        <div className={`mt-2 grid gap-2 ${isVoice || editing !== null ? 'grid-cols-2' : 'grid-cols-1'}`}>
          <Button type="submit" className="px-2 tracking-[0.12em]" disabled={draft.trim().length === 0}>
            {editing !== null ? 'Guardar' : 'Agregar'}
          </Button>
          {editing !== null ? (
            <Button type="button" tone="ghost" className="px-2 tracking-[0.12em]" onClick={() => (setEditing(null), setDraft(''), setErr(null))}>
              Cancelar
            </Button>
          ) : (
            isVoice && (
              <Button type="button" tone="ghost" className="px-2 tracking-[0.12em]" disabled={!preview} onClick={() => say(preview)}>
                ▶ Escuchar
              </Button>
            )
          )}
        </div>
      </form>

      <div className="mt-3">
        <Toggle label="Solo las mías" hint="Si una categoría no tiene propias, se usan las del sistema" on={st.mode === 'mine'} onChange={(v) => setPhraseMode(v ? 'mine' : 'mix')} />
      </div>

      <details className="mt-2">
        <summary className="min-h-11 cursor-pointer py-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim">
          Las del sistema ({system.length}
          {silenced ? ` · ${silenced} ${silenced === 1 ? 'callada' : 'calladas'}` : ''})
        </summary>
        <p className="pb-1 text-[0.625rem] uppercase tracking-[0.1em] text-dim">Tocá una para callarla. Si las callás todas y no tenés propias, vuelven solas.</p>
        <ul className="pb-2">
          {system.map((p) => {
            const off = st.off.includes(p);
            return (
              <li key={p}>
                <button
                  type="button"
                  aria-pressed={!off}
                  aria-label={`${off ? 'Callada' : 'Activa'}: ${p}`}
                  onClick={() => toggleSystemPhrase(p)}
                  className="flex min-h-11 w-full items-start gap-2 border-b border-line py-1.5 text-left last:border-b-0"
                >
                  <span className={`mt-0.5 w-14 shrink-0 whitespace-nowrap text-[0.5625rem] font-bold uppercase tracking-[0.06em] ${off ? 'text-mute' : 'text-ok'}`}>{off ? 'Callada' : 'Activa'}</span>
                  <span className={`min-w-0 flex-1 text-[0.6875rem] leading-relaxed ${off ? 'text-mute line-through' : 'text-dim'}`}><PhraseText text={p} /></span>
                </button>
              </li>
            );
          })}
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
