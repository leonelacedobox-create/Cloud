import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import '@fontsource-variable/jetbrains-mono';
import '@/styles/index.css';
import { App } from '@/App';
import { APP_VERSION } from '@/config/app';
import { lockViewport } from '@/core/device/lockViewport';
import { registerBoot } from '@/core/storage/bootRecord';
import { getLocalStorage } from '@/core/storage/localStore';
import { recoverActiveRun } from '@/state/run';
import { setTab } from '@/state/ui';

lockViewport();

// Fuera de React: un solo registro por carga (StrictMode duplica efectos en dev).
const boot = registerBoot(getLocalStorage(), APP_VERSION);

// Si el sistema mató la app en plena carrera, se recupera en pausa.
if (recoverActiveRun()) setTab('run');

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App boot={boot} />
  </StrictMode>,
);
