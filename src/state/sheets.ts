import { createStore } from '@/core/store/store';

/** Hoja de pesaje: la abre el botón flotante o un acceso rápido del HUD. */
export const weighSheetStore = createStore(false);
export const openWeigh = () => weighSheetStore.set(true);
export const closeWeigh = () => weighSheetStore.set(false);

/** Pantalla de la rutina guiada: se puede minimizar sin cortar la rutina (sigue el reloj). */
export const routineSheetStore = createStore(false);
export const showRoutine = () => routineSheetStore.set(true);
export const hideRoutine = () => routineSheetStore.set(false);
