/** iPhone no permite vibrar desde la web; en Android sí. */
export const canVibrate = typeof navigator !== 'undefined' && 'vibrate' in navigator;

export const VIBRATION_TIME_UP = [300, 120, 300, 120, 500];

export function vibrate(pattern: number[]): void {
  if (canVibrate) navigator.vibrate(pattern);
}
