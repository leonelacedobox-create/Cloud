import { waterGoalMl } from '@/core/discipline/checklist';
import { evaluateDay } from '@/core/discipline/verdict';
import { fieldReport, type FieldReport } from '@/core/report/fieldReport';
import { lastOnOrBefore } from '@/core/time/byDate';
import { addDays, daysBetween, type DayKey } from '@/core/time/dates';
import { getDay } from './days';
import { activityOn } from './exercise';
import { factsFor, missionStartDay, type Discipline } from './ledger';
import { weightAt } from './weights';

export interface DayReport {
  day: DayKey;
  report: FieldReport;
  streak: number;
}

/** Reporte de campo de `day` (hoy en curso, o un día ya cerrado) con los datos de la disciplina en vivo. */
export function reportFor(d: Discipline, day: DayKey, today: DayKey, now: Date = new Date()): DayReport | null {
  const { src } = d;
  const start = missionStartDay(src.profile);
  if (day < start || day > today) return null;
  const closed = day < today;
  const verdict = !closed ? d.todayVerdict : (d.ledger[day] ?? evaluateDay(factsFor(day, src)));
  const log = getDay(src.days, day);
  const act = activityOn(day, src.runs, src.strength, src.workouts);
  const bodyKg = weightAt(src.weights, day, src.profile.startWeight);
  const todayEntry = src.weights.find((w) => w.date === day) ?? null;
  const prev = lastOnOrBefore(src.weights, addDays(day, -1));
  const report = fieldReport({
    verdict,
    closed,
    hour: now.getHours(),
    missionDay: daysBetween(start, day) + 1,
    waterMl: log.waterMl,
    waterGoalMl: waterGoalMl(bodyKg),
    sleepH: log.sleepH,
    steps: log.steps ?? null,
    runs: act.runs,
    strengthEq: Math.round(act.strength.eq),
    workoutMin: act.workouts.trainMin,
    kgToday: todayEntry?.kg ?? null,
    kgPrev: prev?.kg ?? (todayEntry ? src.profile.startWeight : null),
    bodyKg,
    streak: d.streak.current,
  });
  return { day, report, streak: d.streak.current };
}
