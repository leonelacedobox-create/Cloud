import { useEffect } from 'react';
import { unlockAudio } from '@/core/audio/beep';
import { feedback } from '@/state/feedback';
import { settingsStore } from '@/state/settings';

const TARGETS = 'button, [role="switch"], [role="radio"], [role="tab"], a[href], summary';

/** Click táctico en cada control (sólo con «Sonidos tácticos» activado). Un único listener delegado. */
export function useTapSound(): void {
  useEffect(() => {
    const onDown = (e: PointerEvent) => {
      if (!settingsStore.get().uiSound || !e.isPrimary) return;
      const el = e.target instanceof Element ? e.target.closest(TARGETS) : null;
      if (!el || (el as HTMLButtonElement).disabled || el.getAttribute('aria-disabled') === 'true') return;
      unlockAudio();
      feedback('tap', { silentHaptic: true });
    };
    document.addEventListener('pointerdown', onDown, { capture: true, passive: true });
    return () => document.removeEventListener('pointerdown', onDown, { capture: true });
  }, []);
}
