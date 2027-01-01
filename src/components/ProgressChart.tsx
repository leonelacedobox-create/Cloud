import { useState } from 'react';
import type { PointerEvent } from 'react';
import { formatNumber } from '../utils/units';

interface ChartPoint {
  id: string;
  date: Date;
  value: number;
  detail: string;
}

interface ProgressChartProps {
  points: ChartPoint[];
  measure: string;
}

const WIDTH = 340;
const HEIGHT = 190;
const PLOT = { left: 38, right: 318, top: 30, bottom: 160 };
// Comprobado con el validador de paletas sobre slate-900.
const LINE = '#0891b2';

const shortDate = (date: Date) => date.toLocaleDateString('es', { day: 'numeric', month: 'short' });

/** Marcas redondas (1, 2, 2,5 o 5 × 10ⁿ) que abarcan los datos. */
function niceTicks(min: number, max: number): number[] {
  const span = max - min || Math.max(max * 0.2, 2);
  const power = 10 ** Math.floor(Math.log10(span / 3));
  const step = [1, 2, 2.5, 5, 10].map((n) => n * power).find((n) => span / n <= 3.5)!;
  const first = Math.max(0, Math.floor((min === max ? min - step : min) / step) * step);
  const ticks = [first];
  while (ticks.at(-1)! < max || ticks.length < 3) ticks.push(ticks.at(-1)! + step);
  return ticks;
}

/** Línea de una sola serie. Tocar o arrastrar muestra el valor de cada día. */
export function ProgressChart({ points, measure }: ProgressChartProps) {
  const [active, setActive] = useState<number | null>(null);

  const values = points.map(({ value }) => value);
  const ticks = niceTicks(Math.min(...values), Math.max(...values));
  const [low, high] = [ticks[0]!, ticks.at(-1)!];
  const times = points.map(({ date }) => date.getTime());
  const [start, end] = [times[0]!, times.at(-1)!];
  const x = (index: number) =>
    PLOT.left + ((times[index]! - start) / (end - start || 1)) * (PLOT.right - PLOT.left);
  const y = (value: number) =>
    PLOT.bottom - ((value - low) / (high - low)) * (PLOT.bottom - PLOT.top);

  const last = points.length - 1;
  const shown = active ?? last;
  const point = points[shown]!;
  const label = `${formatNumber(point.value)} ${measure}`;

  const pick = (event: PointerEvent<SVGSVGElement>) => {
    const box = event.currentTarget.getBoundingClientRect();
    const at = ((event.clientX - box.left) / box.width) * WIDTH;
    let nearest = 0;
    points.forEach((_, i) => {
      if (Math.abs(x(i) - at) < Math.abs(x(nearest) - at)) nearest = i;
    });
    setActive(nearest);
  };

  return (
    <>
      <svg
        viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
        className="mt-1 w-full touch-pan-y text-slate-400 select-none"
        role="img"
        aria-label={`De ${formatNumber(values[0]!)} a ${formatNumber(values[last]!)} ${measure} en ${points.length} entrenamientos. Los valores están en la tabla.`}
        onPointerDown={pick}
        onPointerMove={pick}
        onPointerLeave={() => setActive(null)}
      >
        {ticks.map((tick) => (
          <g key={tick}>
            <path d={`M${PLOT.left} ${y(tick)}H${PLOT.right}`} className="stroke-slate-700/60" />
            <text
              x={PLOT.left - 8}
              y={y(tick) + 4}
              textAnchor="end"
              fontSize={12}
              fill="currentColor"
            >
              {formatNumber(tick)}
            </text>
          </g>
        ))}
        {active !== null && (
          <path d={`M${x(shown)} ${PLOT.top}V${PLOT.bottom}`} className="stroke-slate-500" />
        )}
        <path
          d={points
            .map(({ value }, i) => `${i ? 'L' : 'M'}${x(i).toFixed(1)} ${y(value).toFixed(1)}`)
            .join('')}
          fill="none"
          stroke={LINE}
          strokeWidth={2}
          strokeLinejoin="round"
          strokeLinecap="round"
        />
        {points.map(({ id, value }, i) =>
          // Con muchos días los puntos se tocarían: solo se marca el elegido.
          points.length <= 20 || i === shown ? (
            <circle
              key={id}
              cx={x(i)}
              cy={y(value)}
              r={i === shown ? 6 : 4}
              fill={LINE}
              strokeWidth={2}
              className="stroke-slate-900"
            />
          ) : null,
        )}
        <text
          x={Math.min(PLOT.right + 14, Math.max(PLOT.left, x(shown) + 20))}
          y={16}
          textAnchor={x(shown) < WIDTH / 2 ? 'start' : 'end'}
          fontSize={14}
          fontWeight={700}
          className="fill-slate-100"
        >
          {label}
          <tspan fontSize={12} fontWeight={400} className="fill-slate-300">
            {`  ${point.detail ? `× ${point.detail} · ` : ''}${shortDate(point.date)}`}
          </tspan>
        </text>
        <text x={PLOT.left} y={HEIGHT - 10} fontSize={12} fill="currentColor">
          {shortDate(points[0]!.date)}
        </text>
        <text x={PLOT.right} y={HEIGHT - 10} textAnchor="end" fontSize={12} fill="currentColor">
          {shortDate(points[last]!.date)}
        </text>
      </svg>
      <details className="text-sm">
        <summary className="flex min-h-11 cursor-pointer items-center text-slate-300 underline">
          Ver como tabla
        </summary>
        <table className="w-full text-left tabular-nums">
          <thead className="text-slate-400">
            <tr>
              <th className="py-1 font-medium">Fecha</th>
              <th className="py-1 text-right font-medium">Mejor serie</th>
            </tr>
          </thead>
          <tbody>
            {points.toReversed().map(({ id, date, value, detail }) => (
              <tr key={id} className="border-t border-slate-800">
                <td className="py-2">{date.toLocaleDateString('es')}</td>
                <td className="py-2 text-right">
                  {formatNumber(value)} {measure}
                  {detail && ` × ${detail}`}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </details>
    </>
  );
}
