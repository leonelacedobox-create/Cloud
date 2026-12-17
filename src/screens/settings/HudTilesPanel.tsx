import { HudFrame } from '@/components/hud/HudFrame';
import { DEFAULT_TILES, setTile, TILE_IDS, TILE_LABEL, TILE_SLOTS, type TileId } from '@/core/hud/tiles';
import { useStore } from '@/core/storage/persisted';
import { setSetting, settingsStore } from '@/state/settings';

/** Las 4 casillas del tablero principal: qué número ves primero al abrir. */
export function HudTilesPanel() {
  const { hudTiles } = useStore(settingsStore);
  const same = hudTiles.every((t, i) => t === DEFAULT_TILES[i]);
  return (
    <HudFrame label="Tablero principal" accent="line">
      <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">Las 4 casillas de arriba del HUD. Tocarlas lleva a su módulo. Si elegís una que ya está, se intercambian.</p>
      <div className="mt-3 grid grid-cols-2 gap-2" data-tiles-panel={hudTiles.join(',')}>
        {Array.from({ length: TILE_SLOTS }, (_, i) => (
          <label key={i} className="flex flex-col gap-1 text-[0.625rem] uppercase tracking-[0.12em] text-dim">
            Casilla {i + 1}
            <select
              value={hudTiles[i]}
              onChange={(e) => setSetting('hudTiles', setTile(hudTiles, i, e.target.value as TileId))}
              className="h-11 min-w-0 border border-line bg-void px-1.5 text-xs font-bold uppercase tracking-[0.04em] text-ink"
            >
              {TILE_IDS.map((t) => (
                <option key={t} value={t}>
                  {TILE_LABEL[t]}
                </option>
              ))}
            </select>
          </label>
        ))}
      </div>
      {!same && (
        <button type="button" onClick={() => setSetting('hudTiles', [...DEFAULT_TILES])} className="mt-2 h-11 w-full border border-line text-[0.625rem] font-bold uppercase tracking-[0.15em] text-dim">
          Volver a las de fábrica
        </button>
      )}
    </HudFrame>
  );
}
