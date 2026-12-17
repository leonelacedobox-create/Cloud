import { HudFrame } from '@/components/hud/HudFrame';
import { KV } from '@/components/ui/KV';
import { Slider } from '@/components/ui/Slider';
import { Toggle } from '@/components/ui/Toggle';
import { say } from '@/core/audio/speech';
import { PITCH, RATE, rateLabel, rateWord, requestLang, spanishVoices, VOICE_LANGS, VOICE_SAMPLE, voiceLabel, VOLUME } from '@/core/audio/voice';
import { useStore } from '@/core/storage/persisted';
import { setSetting, settingsStore } from '@/state/settings';
import { useVoices } from '@/state/voice';

const pct = (v: number) => `${Math.round(v * 100)} %`;
const pitchWord = (p: number) => (p < 0.9 ? 'Grave' : p > 1.1 ? 'Aguda' : 'Natural');

/** Voz del comandante: acento, voz concreta, velocidad, tono y volumen, con prueba en el acto. */
export function VoicePanel() {
  const st = useStore(settingsStore);
  const { all, active } = useVoices();
  const list = spanishVoices(all, st.voiceLang);
  const missing = st.voiceName !== '' && !list.some((v) => v.name === st.voiceName);
  const changed = st.voiceLang !== 'auto' || st.voiceName !== '' || st.voiceRate !== RATE.def || st.voicePitch !== PITCH.def || st.voiceVolume !== VOLUME.def;
  const live = active ? (
    voiceLabel(active)
  ) : (
    <>
      Voz del sistema · <span className="whitespace-nowrap">{requestLang({ lang: st.voiceLang }, null)}</span>
    </>
  );
  const reset = () =>
    settingsStore.set((s) => ({ ...s, voiceLang: 'auto', voiceName: '', voiceRate: RATE.def, voicePitch: PITCH.def, voiceVolume: VOLUME.def }));

  return (
    <HudFrame label="Voz del comandante" accent={st.voice ? 'active' : 'line'}>
      <Toggle label="Voz en carrera y rutinas" hint="Kilómetros, vueltas, metas, intervalos y pasos de la rutina" on={st.voice} onChange={(v) => setSetting('voice', v)} />

      <p className="mb-1 mt-3 hud-label">Acento</p>
      <div role="radiogroup" aria-label="Acento de la voz" className="grid grid-fit-26 gap-1.5" data-voice-lang={st.voiceLang}>
        {VOICE_LANGS.map((l) => {
          const on = l.id === st.voiceLang;
          return (
            <button
              key={l.id}
              type="button"
              role="radio"
              aria-checked={on}
              title={l.hint}
              onClick={() => settingsStore.set((s) => ({ ...s, voiceLang: l.id, voiceName: '' }))}
              className={`min-h-11 min-w-0 border px-1 text-[0.625rem] font-bold uppercase tracking-[0.06em] ${on ? 'border-brand bg-brand text-void' : 'border-line text-dim active:bg-void'}`}
            >
              {l.label}
            </button>
          );
        })}
      </div>
      <p className="mt-1 text-[0.625rem] uppercase tracking-[0.1em] text-dim">{VOICE_LANGS.find((l) => l.id === st.voiceLang)?.hint}</p>

      <label className="mt-3 block">
        <span className="mb-1 block hud-label">Voz</span>
        <select
          aria-label="Voz"
          value={missing ? '' : st.voiceName}
          onChange={(e) => setSetting('voiceName', e.target.value)}
          className="h-11 w-full min-w-0 border border-line bg-void px-2 text-xs font-bold uppercase tracking-[0.06em] text-ink"
        >
          <option value="">Automática · la mejor del acento</option>
          {list.map((v) => (
            <option key={`${v.name}|${v.lang}`} value={v.name}>
              {voiceLabel(v)}
            </option>
          ))}
        </select>
      </label>
      {list.length === 0 && (
        <p className="mt-1 text-[0.625rem] uppercase leading-relaxed tracking-[0.1em] text-dim" data-voice-empty>
          El sistema no lista voces en español: habla la que tenga instalada el equipo. Instalá una en Ajustes del teléfono → Texto a voz.
        </p>
      )}
      {missing && <p className="mt-1 text-[0.625rem] font-bold uppercase tracking-[0.1em] text-active">La voz elegida ya no está en este equipo: se usa la automática.</p>}

      <Slider label="Velocidad" value={st.voiceRate} min={RATE.min} max={RATE.max} step={RATE.step} onChange={(v) => setSetting('voiceRate', v)} display={`${rateLabel(st.voiceRate)} · ${rateWord(st.voiceRate)}`} />
      <Slider label="Tono" value={st.voicePitch} min={PITCH.min} max={PITCH.max} step={PITCH.step} onChange={(v) => setSetting('voicePitch', v)} display={pitchWord(st.voicePitch)} />
      <Slider label="Volumen" value={st.voiceVolume} min={VOLUME.min} max={VOLUME.max} step={VOLUME.step} onChange={(v) => setSetting('voiceVolume', v)} display={pct(st.voiceVolume)} />

      <dl className="mt-1" data-voice-live={active?.name ?? ''}>
        <KV k="Habla ahora" v={live} tone={active ? 'text-ink' : 'text-dim'} />
      </dl>

      <div className="mt-2 grid grid-cols-2 gap-2">
        <button
          type="button"
          onClick={() => say(VOICE_SAMPLE)}
          className="min-h-11 border border-active text-[0.6875rem] font-bold uppercase tracking-[0.12em] text-active active:bg-active active:text-void"
        >
          ▶ Probar voz
        </button>
        <button
          type="button"
          disabled={!changed}
          onClick={reset}
          className="min-h-11 border border-line text-[0.6875rem] font-bold uppercase tracking-[0.12em] text-dim active:bg-void disabled:opacity-40"
        >
          De fábrica
        </button>
      </div>
      <p className="mt-2 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        Con la pantalla bloqueada, que la voz siga depende del sistema: el navegador puede cortarla. La app instalada en Android usa el motor de voz del teléfono.
      </p>
    </HudFrame>
  );
}
