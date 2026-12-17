import { unlockAudio } from '@/core/audio/beep';
import { startCraving } from '@/state/cravings';

/** Botón de emergencia: siempre a mano en el HUD. */
export function CravingButton() {
  return (
    <button
      type="button"
      onClick={() => (unlockAudio(), startCraving())}
      className="min-h-11 border border-alert bg-alert/10 px-3 text-[0.625rem] font-black uppercase tracking-[0.2em] text-alert active:bg-alert active:text-void"
    >
      ⚠ Antojo
    </button>
  );
}
