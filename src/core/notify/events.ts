import { levelRank, type StorageLevel } from '@/core/storage/budget';
import type { DayKey } from '@/core/time/dates';
import type { NoticeTone } from './queue';
import type { LoadLevel } from '@/core/training/load';
import { dec } from '@/core/format/number';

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
  /** predicción de llegada: true tarde, false en fecha, null sin datos (opcional: fotos viejas no lo tienen) */
  predLate?: boolean | null;
  predDate?: DayKey | null;
  /** semanas vencidas sin exportar respaldo (opcional: fotos viejas no lo tienen) */
  backupWeeks?: number;
  backupNever?: boolean;
  /** ocupación de localStorage (opcional: fotos viejas no lo tienen) */
  storageLevel?: StorageLevel;
  /** carga de entrenamiento (opcional: fotos viejas no lo tienen) */
  loadLevel?: LoadLevel;
  noRest?: boolean;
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
        body: `${next.closedReasons.join(' · ')}${next.closedPenaltyKm > 0 ? ` · +${dec(next.closedPenaltyKm)} km de deuda` : ''}`,
        key: 'closed',
      });
    else if (next.closedStatus === 'ok') out.push({ tone: 'ok', title: 'Ayer: cumplido', body: `Racha en ${next.streak} día${next.streak === 1 ? '' : 's'}.`, key: 'closed' });
  }

  const milestone = STREAK_MILESTONES.filter((m) => prev.streak < m && next.streak >= m).pop();
  if (milestone) out.push({ tone: 'ok', title: `Racha de ${milestone} días`, body: 'Disciplina sostenida. No la cortes.', key: 'streak' });

  if (next.week === prev.week) {
    for (const c of next.challengesDone) if (!prev.challengesDone.includes(c)) out.push({ tone: 'ok', title: 'Desafío cumplido', body: c });
  }

  if (prev.predLate === false && next.predLate === true)
    out.push({ tone: 'alert', title: 'Vas tarde', body: next.predDate ? `Al ritmo de 7 días llegás el ${next.predDate.split('-').reverse().join('/')}, después del límite.` : 'Estancado: así no llegás.', key: 'pred' });
  else if (prev.predLate === true && next.predLate === false)
    out.push({ tone: 'ok', title: 'De vuelta en fecha', body: next.predDate ? `Llegada predicha: ${next.predDate.split('-').reverse().join('/')}.` : 'La predicción volvió a entrar en el límite.', key: 'pred' });

  if (prev.debtKm > 0 && next.debtKm === 0) out.push({ tone: 'ok', title: 'Deuda saldada', body: 'Cero km pendientes. Que siga así.', key: 'debt' });

  // Una vez por semana vencida: 7, 14, 21… días sin exportar.
  const bw = next.backupWeeks ?? 0;
  if (bw >= 1 && bw > (prev.backupWeeks ?? 0)) {
    const d = bw * 7;
    out.push({
      tone: 'alert',
      title: 'Respaldo vencido',
      body: next.backupNever
        ? `${d}+ días de misión sin un solo respaldo. Si perdés el teléfono, perdés todo. Ajustes → Respaldo.`
        : `${d}+ días sin exportar. Si perdés el teléfono, perdés todo eso. Ajustes → Respaldo.`,
      key: 'backup',
    });
  }

  // Al subir de nivel, una sola vez: si baja (compactar, borrar fotos) y vuelve a subir, avisa de nuevo.
  if (next.storageLevel && levelRank(next.storageLevel) > levelRank(prev.storageLevel))
    out.push({
      tone: next.storageLevel === 'full' ? 'alert' : 'active',
      title: next.storageLevel === 'full' ? 'Almacenamiento casi lleno' : 'Almacenamiento por encima del 60 %',
      body:
        next.storageLevel === 'full'
          ? 'Lo próximo que anotes puede no guardarse. Ajustes → Almacenamiento: compactá rutas viejas y exportá un respaldo.'
          : 'Todavía hay lugar, pero se achica. Ajustes → Almacenamiento: compactá rutas viejas.',
      key: 'storage',
    });

  // Carga: sólo al entrar en sobrecarga o al cumplir 7 días seguidos (no cada apertura).
  if (next.loadLevel === 'overload' && prev.loadLevel !== undefined && prev.loadLevel !== 'overload')
    out.push({ tone: 'alert', title: 'Sobrecarga de entrenamiento', body: 'La carga de 7 días pasó 1,5× tu promedio. Riesgo de lesión: hoy suave o descanso activo.', key: 'load' });
  if (next.noRest && prev.noRest === false)
    out.push({ tone: 'alert', title: '7 días sin descanso', body: 'Mañana descanso activo. Sin descanso no hay progreso: hay lesión.', key: 'norest' });

  return out;
}

export function parseSnapshot(v: unknown): EventSnapshot | null {
  const s = v as Partial<EventSnapshot> | null;
  if (!s || typeof s.rankIndex !== 'number' || typeof s.streak !== 'number' || typeof s.week !== 'string' || !Array.isArray(s.challengesDone)) return null;
  return s as EventSnapshot;
}

/**
 * ¿El aviso salta en pantalla? Los fallos siempre (sin excusas) y la misión cumplida también;
 * los logros menores pueden ir directo a la bitácora si el operador lo eligió.
 */
export const shouldPop = (e: Pick<EventNotice, 'tone' | 'key'>, quietWins: boolean) => e.tone !== 'ok' || e.key === 'mission' || !quietWins;
