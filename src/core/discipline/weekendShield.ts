import { parseDayKey, type DayKey } from '@/core/time/dates';

/** Recorte del límite calórico con el escudo activo. */
export const SHIELD_CUT = 0.1;
/** Multiplicador de castigo en días de escudo. */
export const SHIELD_PENALTY_X = 2;

/** Viernes, sábado o domingo. */
export const isWeekendDay = (day: DayKey) => [5, 6, 0].includes(parseDayKey(day).getDay());

/** El escudo rige un día si está encendido desde antes (no se aplica para atrás) y cae viernes a domingo. */
export const shieldOn = (day: DayKey, from: DayKey | null | undefined) => !!from && day >= from && isWeekendDay(day);

/** Límite estricto: −10 % redondeado. */
export const shieldLimit = (limit: number) => Math.round(limit * (1 - SHIELD_CUT));

/** Jueves: aviso de que mañana arranca el escudo. */
export const shieldEve = (day: DayKey) => parseDayKey(day).getDay() === 4;
