/** Navegación del calendario del Historial (en memoria): mes a la vista y día abierto. Permite saltar a un día desde cualquier pantalla. */
import { monthOf, type MonthKey } from '@/core/history/month';
import { createStore } from '@/core/store/store';
import type { DayKey } from '@/core/time/dates';
import { setHistoryView, setTab } from './ui';

export interface CalendarNav {
  /** null = el mes actual */
  month: MonthKey | null;
  /** día con el detalle abierto */
  day: DayKey | null;
}

export const calendarStore = createStore<CalendarNav>({ month: null, day: null });

export const showMonth = (month: MonthKey) => calendarStore.set((s) => ({ ...s, month }));
/** abre el detalle del día y pone su mes a la vista */
export const openDay = (day: DayKey) => calendarStore.set({ month: monthOf(day), day });
export const closeDay = () => calendarStore.set((s) => ({ ...s, day: null }));

/** Salto desde otra pantalla: Historial → Calendario con el día abierto. */
export function jumpToDay(day: DayKey) {
  setTab('history');
  setHistoryView('calendar');
  openDay(day);
}
