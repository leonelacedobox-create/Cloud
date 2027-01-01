import { create } from 'zustand';

/** Evento de Chrome, Edge y Samsung Internet; Safari no lo tiene. */
interface InstallPromptEvent extends Event {
  prompt(): Promise<void>;
}

interface InstallState {
  event: InstallPromptEvent | null;
  install: () => Promise<void>;
  dismiss: () => void;
}

/** Permite ofrecer la instalación con un botón propio. */
export const useInstall = create<InstallState>()((set, get) => ({
  event: null,
  async install() {
    const { event } = get();
    // Cada evento solo sirve para preguntar una vez.
    set({ event: null });
    await event?.prompt();
  },
  dismiss: () => set({ event: null }),
}));

window.addEventListener('beforeinstallprompt', (event) => {
  event.preventDefault();
  useInstall.setState({ event: event as InstallPromptEvent });
});
window.addEventListener('appinstalled', () => useInstall.setState({ event: null }));
