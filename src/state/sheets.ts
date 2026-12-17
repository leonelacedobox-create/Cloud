import { createStore } from '@/core/store/store';

/** Hoja de pesaje: la abre el botón flotante o un acceso rápido del HUD. */
export const weighSheetStore = createStore(false);
export const openWeigh = () => weighSheetStore.set(true);
export const closeWeigh = () => weighSheetStore.set(false);
