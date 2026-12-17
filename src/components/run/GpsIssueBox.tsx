import { Button } from '@/components/ui/Button';
import type { GpsIssue } from '@/core/gps/issue';
import { retryGps } from '@/state/gps';

/** Degradado pero usable (ámbar) vs sin GPS (rojo). */
const SOFT = new Set<GpsIssue['code']>(['approx', 'no-fix']);

/** Por qué no hay GPS y qué tocar, paso a paso, con reintento cuando tiene sentido. */
export function GpsIssueBox({ issue }: { issue: GpsIssue }) {
  const soft = SOFT.has(issue.code);
  return (
    <div data-gps-issue={issue.code} className={`mt-3 border-l-4 bg-void p-3 ${soft ? 'border-active' : 'border-alert'}`}>
      <p className={`text-xs font-black uppercase tracking-[0.12em] ${soft ? 'text-active' : 'text-alert'}`}>⚠ {issue.title}</p>
      <ol className="mt-2 list-decimal space-y-1.5 pl-4 text-xs leading-relaxed text-ink">
        {issue.steps.map((t) => (
          <li key={t}>{t}</li>
        ))}
      </ol>
      {issue.retry && (
        <Button tone="ghost" className="mt-3 w-full" onClick={retryGps}>
          Reintentar GPS
        </Button>
      )}
    </div>
  );
}
