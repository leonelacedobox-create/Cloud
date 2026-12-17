export interface Countdown {
  totalMs: number;
  days: number;
  hours: number;
  minutes: number;
  seconds: number;
  expired: boolean;
}

export function countdown(target: Date, now: Date): Countdown {
  const totalMs = target.getTime() - now.getTime();
  const ms = Math.max(0, totalMs);
  const s = Math.floor(ms / 1000);
  return {
    totalMs,
    days: Math.floor(s / 86400),
    hours: Math.floor((s % 86400) / 3600),
    minutes: Math.floor((s % 3600) / 60),
    seconds: s % 60,
    expired: totalMs <= 0,
  };
}

export const pad2 = (n: number) => String(n).padStart(2, '0');
