import { useRef, useState } from 'react';
import { flushSync } from 'react-dom';
import { HudFrame } from '@/components/hud/HudFrame';
import { IconEye, IconEyeOff } from '@/components/icons/Icons';
import { DEFAULT_LAYOUT, isDefaultLayout, isLocked, moduleLabel, moveModule, toggleModule, type HudLayout, type HudModuleId } from '@/core/hud/layout';
import { useStore } from '@/core/storage/persisted';
import { setSetting, settingsStore } from '@/state/settings';

// 44 px fijos (no crecen con la escala): con letra grande el nombre del módulo necesita el lugar.
const BTN = 'flex size-[44px] shrink-0 items-center justify-center border text-xs font-black disabled:opacity-25';

/** Orden y visibilidad de los módulos del HUD. Desvío y deuda se mueven pero no se ocultan. */
export function HudLayoutPanel() {
  const { hudLayout: l } = useStore(settingsStore);
  const [said, setSaid] = useState('');
  const refs = useRef(new Map<string, HTMLButtonElement | null>());
  const total = l.order.length;
  const shown = total - l.hidden.length;

  const save = (next: HudLayout) => setSetting('hudLayout', next);
  const move = (id: HudModuleId, dir: -1 | 1) => {
    const next = moveModule(l, id, dir);
    flushSync(() => save(next));
    const pos = next.order.indexOf(id);
    setSaid(`${moduleLabel(id)}: posición ${pos + 1} de ${total}`);
    // el foco sigue al módulo; si llegó al borde, pasa al botón de la otra dirección
    const atEdge = (dir === -1 && pos === 0) || (dir === 1 && pos === total - 1);
    refs.current.get(`${id}:${atEdge ? -dir : dir}`)?.focus();
  };
  const toggle = (id: HudModuleId) => {
    const next = toggleModule(l, id);
    save(next);
    setSaid(`${moduleLabel(id)}: ${next.hidden.includes(id) ? 'oculto' : 'visible'}`);
  };

  return (
    <HudFrame label={`Módulos del HUD · ${shown}/${total}`} accent="line">
      <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">
        Mensaje, accesos, estado y progreso quedan siempre arriba. Lo demás, en el orden que quieras.{' '}
        <span className="text-alert">Desvío y deuda se mueven, no se esconden.</span>
      </p>
      <ol className="mt-3 flex flex-col gap-1.5">
        {l.order.map((id, i) => {
          const hidden = l.hidden.includes(id);
          const locked = isLocked(id);
          const name = moduleLabel(id);
          return (
            // Si el nombre no entra junto a los botones (pantalla chica, letra grande), los botones bajan a otra línea.
            <li key={id} className={`flex flex-wrap items-center gap-1.5 border px-2 py-1 ${hidden ? 'border-line' : 'border-line bg-void/40'}`}>
              <span className="w-5 shrink-0 text-center text-[0.625rem] font-black tabular-nums text-dim" aria-hidden>
                {i + 1}
              </span>
              <span className="min-w-[6rem] flex-1 basis-0 text-[0.625rem] font-semibold uppercase leading-tight tracking-[0.08em]">
                <span className={`block ${hidden ? 'text-dim line-through' : 'text-ink'}`}>{name}</span>
                {locked && <span className="mt-0.5 block text-[0.5625rem] font-bold tracking-[0.15em] text-alert">Fijo · sin excusas</span>}
                {hidden && <span className="mt-0.5 block text-[0.5625rem] tracking-[0.15em] text-dim">Oculto</span>}
              </span>
              <div className="ml-auto flex gap-1.5">
                {!locked && (
                  <button
                    type="button"
                    aria-pressed={!hidden}
                    aria-label={`Mostrar ${name}`}
                    onClick={() => toggle(id)}
                    className={`${BTN} ${hidden ? 'border-line text-dim' : 'border-brand text-brand'}`}
                  >
                    {hidden ? <IconEyeOff width={18} height={18} /> : <IconEye width={18} height={18} />}
                  </button>
                )}
                <button
                  type="button"
                  ref={(el) => void refs.current.set(`${id}:-1`, el)}
                  aria-label={`Subir ${name}`}
                  disabled={i === 0}
                  onClick={() => move(id, -1)}
                  className={`${BTN} border-line text-ink`}
                >
                  ▲
                </button>
                <button
                  type="button"
                  ref={(el) => void refs.current.set(`${id}:1`, el)}
                  aria-label={`Bajar ${name}`}
                  disabled={i === total - 1}
                  onClick={() => move(id, 1)}
                  className={`${BTN} border-line text-ink`}
                >
                  ▼
                </button>
              </div>
            </li>
          );
        })}
      </ol>
      <p className="sr-only" aria-live="polite">
        {said}
      </p>
      {!isDefaultLayout(l) && (
        <button
          type="button"
          onClick={() => {
            save(DEFAULT_LAYOUT);
            setSaid('Orden por defecto restaurado');
          }}
          className="mt-3 min-h-11 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-dim"
        >
          Restaurar orden
        </button>
      )}
    </HudFrame>
  );
}
