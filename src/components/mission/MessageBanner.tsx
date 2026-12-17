import type { SystemMessage } from '@/core/mission/messages';

const STYLE = {
  ok: 'border-ok text-ok',
  active: 'border-active text-active',
  alert: 'border-alert text-alert',
} as const;

/** Mensaje del sistema: directo, sin adornos. */
export function MessageBanner({ msg }: { msg: SystemMessage }) {
  return (
    <div className={`border-l-4 bg-panel px-4 py-3 ${STYLE[msg.tone]}`} role="status">
      <p className="text-[0.5625rem] uppercase tracking-[0.3em] opacity-70">&gt; Sistema · {msg.code}</p>
      <p className="mt-1 text-sm font-semibold uppercase leading-snug tracking-[0.05em]">{msg.text}</p>
    </div>
  );
}
