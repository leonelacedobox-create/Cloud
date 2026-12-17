import { HudFrame } from '@/components/hud/HudFrame';
import { campaignDay } from '@/core/campaign/campaign';
import { useReadable } from '@/core/store/store';
import { countdown, pad2 } from '@/core/time/countdown';
import { daysBetween, dayKey, endOfDay, fmtDay } from '@/core/time/dates';
import { useNow } from '@/core/time/useNow';
import { campaignStore, currentCampaign } from '@/state/campaign';
import type { MissionView } from '@/state/mission';

function Unit({ value, label, tone }: { value: string; label: string; tone: string }) {
  return (
    <div className="flex flex-col items-center">
      <span className={`text-5xl font-bold leading-none tabular-nums ${tone}`}>{value}</span>
      <span className="mt-2 hud-label">{label}</span>
    </div>
  );
}

/** Tarjeta central: cuenta regresiva a la fecha límite y estado global. */
export function MissionStatusCard({ m }: { m: MissionView }) {
  const now = useNow(1000);
  const camp = currentCampaign(useReadable(campaignStore));
  const c = countdown(endOfDay(m.profile.deadline), now);
  const accomplished = m.currentKg <= m.profile.targetWeight;
  const startDay = dayKey(new Date(m.profile.startDate));
  const totalDays = Math.max(1, daysBetween(startDay, m.profile.deadline) + 1);
  const dayN = Math.min(totalDays, Math.max(1, daysBetween(startDay, dayKey(now)) + 1));

  const state = accomplished ? 'CUMPLIDA' : c.expired ? 'VENCIDA' : 'EN CURSO';
  const accent = accomplished ? 'ok' : c.expired ? 'alert' : 'active';
  const tone = accomplished ? 'text-ok' : c.expired ? 'text-alert' : 'text-ink';
  const lowTime = !c.expired && !accomplished && c.days < 7;

  return (
    <HudFrame label="Estado de misión" accent={accent}>
      <div className="mb-5 flex items-center justify-between text-[0.625rem] uppercase tracking-[0.25em]">
        <span className={`font-bold ${accomplished ? 'text-ok' : c.expired ? 'text-alert' : 'text-active'}`}>
          ■ {state}
        </span>
        <span className="text-dim">
          Día {dayN}/{totalDays}
        </span>
      </div>
      <div className="grid grid-cols-[1fr_auto_1fr_auto_1fr] items-start" role="timer" aria-live="off">
        <Unit value={String(c.days)} label="Días" tone={lowTime ? 'text-alert' : tone} />
        <span className="pt-1 text-4xl text-mute" aria-hidden>:</span>
        <Unit value={pad2(c.hours)} label="Horas" tone={tone} />
        <span className="pt-1 text-4xl text-mute" aria-hidden>:</span>
        <Unit value={pad2(c.minutes)} label="Min" tone={tone} />
      </div>
      <div className="mt-5 flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5 border-t border-line pt-3 text-[0.625rem] uppercase tracking-[0.2em]">
        <span className="whitespace-nowrap text-dim">Límite</span>
        <span className="ml-auto whitespace-nowrap text-ink">{fmtDay(m.profile.deadline)} · 23:59</span>
      </div>
      {camp && (
        <div className="mt-2 flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5 text-[0.625rem] uppercase tracking-[0.2em]">
          <span className="whitespace-nowrap text-dim">Campaña {camp.n}</span>
          <span className="ml-auto whitespace-nowrap text-ink">
            Inicio {fmtDay(dayKey(new Date(camp.startedAt)))} · Día {campaignDay(camp, now)}
          </span>
        </div>
      )}
      <div className="mt-3 h-1 bg-line" aria-hidden>
        <div className={`bar-fill h-full ${c.expired ? 'bg-alert' : 'bg-active'}`} style={{ width: `${(dayN / totalDays) * 100}%` }} />
      </div>
    </HudFrame>
  );
}
