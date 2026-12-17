import { HudFrame } from '@/components/hud/HudFrame';
import { foodAction, HUD_MAX, STATIC_ACTIONS, toggleHudAction, type HudActionId } from '@/core/hud/actions';
import { useStore } from '@/core/storage/persisted';
import { foodCatalog, STATIC_LABEL } from '@/state/hudActions';
import { shortcutsStore } from '@/state/foods';
import { setSetting, settingsStore } from '@/state/settings';
import { int } from '@/core/format/number';

/** Elegir hasta 4 accesos rápidos para el HUD; el orden es el de elección. */
export function HudShortcutsPanel() {
  const { hud } = useStore(settingsStore);
  const mine = useStore(shortcutsStore);
  const full = hud.length >= HUD_MAX;
  type Opt = { id: HudActionId; label: string; sub?: string };
  const opts: Opt[] = [
    ...STATIC_ACTIONS.map((id) => ({ id, label: STATIC_LABEL[id] ?? id })),
    ...foodCatalog(mine).map((f) => ({ id: foodAction(f.id), label: f.label, sub: `${int(f.kcal)} kcal` })),
  ];

  const chip = (o: Opt) => {
    const pos = hud.indexOf(o.id);
    const on = pos >= 0;
    return (
      <button
        key={o.id}
        type="button"
        aria-pressed={on}
        disabled={!on && full}
        onClick={() => setSetting('hud', toggleHudAction(hud, o.id))}
        className={`flex min-h-11 items-center gap-2 border px-2.5 text-left text-[0.625rem] font-semibold uppercase tracking-[0.12em] disabled:opacity-30 ${
          on ? 'border-brand text-ink' : 'border-line text-dim'
        }`}
      >
        <span className={`flex size-5 shrink-0 items-center justify-center text-[0.625rem] font-black ${on ? 'bg-brand text-void' : 'border border-line'}`} aria-hidden>
          {on ? pos + 1 : ''}
        </span>
        <span className="min-w-0">
          <span className="block">{o.label}</span>
          {o.sub && <span className="block text-[0.5625rem] tracking-[0.1em] text-dim">{o.sub}</span>}
        </span>
      </button>
    );
  };

  return (
    <HudFrame label={`Accesos rápidos · ${hud.length}/${HUD_MAX}`} accent="line">
      <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        Aparecen bajo el mensaje del sistema, en el orden en que los elegís. Las comidas piden doble toque.
      </p>
      <p className="mt-3 hud-label">Acciones</p>
      <div className="mt-1 grid grid-fit-32 gap-2">{opts.slice(0, STATIC_ACTIONS.length).map(chip)}</div>
      <p className="mt-3 hud-label">Comidas</p>
      <div className="mt-1 grid grid-fit-32 gap-2">{opts.slice(STATIC_ACTIONS.length).map(chip)}</div>
      {hud.length > 0 && (
        <button type="button" onClick={() => setSetting('hud', [])} className="mt-3 min-h-11 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim">
          Quitar todos
        </button>
      )}
    </HudFrame>
  );
}
