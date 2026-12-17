import { HudFrame } from '@/components/hud/HudFrame';
import { fmtPace } from '@/core/run/format';
import type { RunRecord } from '@/core/run/record';
import { tagLabel, tagPaces } from '@/core/run/tags';

/** Cuánto te cuesta cada condición en s/km. Sin datos, no hay excusa que valga. */
export function TagPaceCard({ runs }: { runs: readonly RunRecord[] }) {
  const rows = tagPaces(runs);
  return (
    <HudFrame label="Ritmo por terreno y clima" accent="line">
      {rows.length === 0 ? (
        <p className="text-xs uppercase leading-relaxed tracking-[0.1em] text-dim">Etiquetá tus carreras (terreno y clima) al terminarlas: con 2 por etiqueta se ve cuánto te frenan de verdad.</p>
      ) : (
        <table className="w-full text-xs tabular-nums" data-tagpace>
          <caption className="sr-only">Ritmo medio con cada etiqueta contra las carreras sin ella</caption>
          <thead className="hud-label text-left">
            <tr>
              <th className="py-1 font-normal">Etiqueta</th>
              <th className="py-1 text-right font-normal">Carr.</th>
              <th className="py-1 text-right font-normal">Ritmo</th>
              <th className="py-1 text-right font-normal">vs resto</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((r) => (
              <tr key={r.tag} className="border-t border-line">
                <td className="py-1.5 font-bold uppercase tracking-[0.08em]">{tagLabel(r.tag)}</td>
                <td className="py-1.5 text-right text-dim">{r.runs}</td>
                <td className="py-1.5 text-right font-bold">{fmtPace(r.paceS)}</td>
                <td className={`py-1.5 text-right font-bold ${r.vsRest === null || r.vsRest === 0 ? 'text-dim' : r.vsRest > 0 ? 'text-alert' : 'text-ok'}`}>
                  {r.vsRest === null ? '—' : r.vsRest === 0 ? '=' : `${r.vsRest > 0 ? '+' : '−'}${Math.abs(r.vsRest)} s`}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </HudFrame>
  );
}
