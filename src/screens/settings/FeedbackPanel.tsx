import { HudFrame } from '@/components/hud/HudFrame';
import { KV } from '@/components/ui/KV';
import { Toggle } from '@/components/ui/Toggle';
import { SFX_KINDS, type Sfx } from '@/core/audio/sfx';
import { useStore } from '@/core/storage/persisted';
import { feedback } from '@/state/feedback';
import { setSetting, settingsStore } from '@/state/settings';

const LABEL: Record<Sfx, string> = { tap: 'Click', confirm: 'OK', success: 'Logro', alert: 'Alerta', error: 'Error' };
const TONE: Record<Sfx, string> = {
  tap: 'border-line text-dim',
  confirm: 'border-active text-active',
  success: 'border-ok text-ok',
  alert: 'border-alert text-alert',
  error: 'border-alert text-alert',
};

const canVibrate = () => typeof navigator !== 'undefined' && typeof navigator.vibrate === 'function';

/** Sonidos tácticos de interfaz y vibración háptica. */
export function FeedbackPanel() {
  const st = useStore(settingsStore);
  return (
    <HudFrame label="Respuesta sensorial" accent={st.uiSound ? 'active' : 'line'}>
      <Toggle
        label="Sonidos tácticos"
        hint="Click en cada control, confirmaciones y alertas"
        on={st.uiSound}
        onChange={(v) => {
          setSetting('uiSound', v);
          if (v) feedback('confirm', { force: true });
        }}
      />
      <Toggle
        label="Vibración háptica"
        hint="Avisos, series, temporizadores, botones de mantener"
        on={st.haptics}
        onChange={(v) => {
          setSetting('haptics', v);
          if (v) feedback('confirm', { force: true });
        }}
      />
      <Toggle
        label="Logros en silencio"
        hint="Ascensos, rachas y desafíos van directo a la campana. Los fallos saltan siempre."
        on={st.quietWins}
        onChange={(v) => setSetting('quietWins', v)}
      />
      <dl className="mt-1">
        <KV k="Vibración en este equipo" v={canVibrate() ? 'SOPORTADA' : 'NO SOPORTADA'} tone={canVibrate() ? 'text-ok' : 'text-dim'} />
      </dl>
      <p className="mt-3 text-[0.625rem] uppercase tracking-[0.15em] text-dim">Probar</p>
      <div className="mt-1.5 grid grid-fit-11 gap-1.5">
        {SFX_KINDS.map((k) => (
          <button
            key={k}
            type="button"
            onClick={() => feedback(k, { force: true })}
            className={`min-h-11 border text-[0.625rem] font-bold uppercase tracking-[0.1em] active:bg-ink active:text-void ${TONE[k]}`}
          >
            {LABEL[k]}
          </button>
        ))}
      </div>
      <p className="mt-3 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        El pitido y la vibración por km de la carrera se configuran en Correr.
      </p>
    </HudFrame>
  );
}
