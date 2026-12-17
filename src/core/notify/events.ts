import type { DayKey } from '@/core/time/dates';
import type { NoticeTone } from './queue';

/** Foto del estado que importa para avisar cambios entre una apertura y otra. */
export interface EventSnapshot {
  rankIndex: number;
  rankName: string;
  streak: number;
  week: DayKey;
  challengesDone: string[]; // títulos cumplidos en la semana
  closedDay: DayKey | null; // último día cerrado (ayer)
  closedStatus: 'ok' | 'fail' | 'void' | null;
  closedReasons: string[];
  closedPenaltyKm: number;
  debtKm: number;
  accomplished: boolean;
}

export interface EventNotice {
  tone: NoticeTone;
  title: string;
  body?: string;
  key?: string;
}

export const STREAK_MILESTONES = [3, 7, 14, 21, 30, 45, 60, 90, 120, 180, 270, 365] as const;

/** Avisos por diferencia entre la foto anterior y la actual. Sin foto previa: silencio. */
export function diffEvents(prev: EventSnapshot | null, next: EventSnapshot): EventNotice[] {
  if (!prev) return [];
  const out: EventNotice[] = [];

  if (!prev.accomplished && next.accomplished) out.push({ tone: 'ok', title: 'Misión cumplida', body: 'Objetivo alcanzado. Fijá una meta nueva o mantené.', key: 'mission' });

  if (next.rankIndex > prev.rankIndex) out.push({ tone: 'ok', title: `Ascenso: ${next.rankName}`, body: 'Ganado en kg y en km.', key: 'rank' });
  else if (next.rankIndex < prev.rankIndex) out.push({ tone: 'alert', title: `Degradado a ${next.rankName}`, body: 'Recuperaste peso. Recuperá el rango.', key: 'rank' });

  if (next.closedDay && next.closedDay !== prev.closedDay) {
    if (next.closedStatus === 'fail')
      out.push({
        tone: 'alert',
        title: 'Ayer fallaste',
        body: `${next.closedReasons.join(' · ')}${next.closedPenaltyKm > 0 ? ` · +${next.closedPenaltyKm.toFixed(1)} km de deuda` : ''}`,
        key: 'closed',
      });
    else if (next.closedStatus === 'ok') out.push({ tone: 'ok', title: 'Ayer: cumplido', body: `Racha en ${next.streak} día${next.streak === 1 ? '' : 's'}.`, key: 'closed' });
  }

  const milestone = STREAK_MILESTONES.filter((m) => prev.streak < m && next.streak >= m).pop();
  if (milestone) out.push({ tone: 'ok', title: `Racha de ${milestone} días`, body: 'Disciplina sostenida. No la cortes.', key: 'streak' });

  if (next.week === prev.week) {
    for (const c of next.challengesDone) if (!prev.challengesDone.includes(c)) out.push({ tone: 'ok', title: 'Desafío cumplido', body: c });
  }

  if (prev.debtKm > 0 && next.debtKm === 0) out.push({ tone: 'ok', title: 'Deuda saldada', body: 'Cero km pendientes. Que siga así.', key: 'debt' });

  return out;
}

export function parseSnapshot(v: unknown): EventSnapshot | null {
  const s = v as Partial<EventSnapshot> | null;
  if (!s || typeof s.rankIndex !== 'number' || typeof s.streak !== 'number' || typeof s.week !== 'string' || !Array.isArray(s.challengesDone)) return null;
  return s as EventSnapshot;
}
