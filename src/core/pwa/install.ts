/** Cómo se instala la app en este equipo. */
export type InstallMethod = 'installed' | 'prompt' | 'ios' | 'manual';

export const isIOS = (ua: string, platform = '', touchPoints = 0): boolean =>
  /iPad|iPhone|iPod/.test(ua) || (platform === 'MacIntel' && touchPoints > 1);

export function installMethod(o: { standalone: boolean; hasPrompt: boolean; ios: boolean }): InstallMethod {
  if (o.standalone) return 'installed';
  if (o.hasPrompt) return 'prompt';
  if (o.ios) return 'ios';
  return 'manual';
}

/** Evento de Chromium (no está en los tipos del DOM). */
export interface BeforeInstallPromptEvent extends Event {
  prompt: () => Promise<void>;
  userChoice: Promise<{ outcome: 'accepted' | 'dismissed' }>;
}
