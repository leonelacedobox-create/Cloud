import type { ReactNode } from 'react';

/** Piezas reutilizables con las que se componen las ilustraciones (lienzo 240x180). */

export const COLORS = {
  frame: '#475569',
  frameLight: '#64748b',
  pad: '#1e293b',
  accent: '#06b6d4',
  motion: '#22c55e',
  muscle: '#ef4444',
  body: '#94a3b8',
  paper: '#f8fafc',
  grid: '#dbeafe',
} as const;

export const FLOOR_Y = 160;

type Point = readonly [x: number, y: number];

const GRID_PATH = [
  ...Array.from({ length: 11 }, (_, i) => `M${(i + 1) * 20} 0V180`),
  ...Array.from({ length: 8 }, (_, i) => `M0 ${(i + 1) * 20}H240`),
].join('');

export function Blueprint({ children }: { children: ReactNode }) {
  return (
    <>
      <rect width={240} height={180} fill={COLORS.paper} />
      <path d={GRID_PATH} stroke={COLORS.grid} strokeWidth={0.75} fill="none" />
      <path d={`M10 ${FLOOR_Y + 3}H230`} stroke={COLORS.frameLight} strokeWidth={1.5} />
      <g fill="none" strokeLinecap="round" strokeLinejoin="round">
        {children}
      </g>
    </>
  );
}

interface PathProps {
  d: string;
  width?: number;
}

/** Viga o tubo de la estructura metálica. */
export const Beam = ({ d, width = 6 }: PathProps) => (
  <path d={d} stroke={COLORS.frame} strokeWidth={width} />
);

/** Palanca o pieza móvil: tono más claro que la estructura fija. */
export const Lever = ({ d, width = 5 }: PathProps) => (
  <path d={d} stroke={COLORS.frameLight} strokeWidth={width} />
);

/** Asiento, respaldo o almohadilla. */
export const Pad = ({ d, width = 10 }: PathProps) => (
  <path d={d} stroke={COLORS.pad} strokeWidth={width} />
);

/** Rodillo acolchado visto de perfil. */
export const Roller = ({ at: [cx, cy], r = 7 }: { at: Point; r?: number }) => (
  <>
    <circle cx={cx} cy={cy} r={r} fill={COLORS.pad} />
    <circle cx={cx} cy={cy} r={r * 0.3} fill={COLORS.body} />
  </>
);

export const Cable = ({ d }: { d: string }) => (
  <path d={d} stroke={COLORS.pad} strokeWidth={1.5} />
);

export const Grip = ({ d, width = 6 }: PathProps) => (
  <path d={d} stroke={COLORS.accent} strokeWidth={width} />
);

export const Pulley = ({ at: [cx, cy], r = 7 }: { at: Point; r?: number }) => (
  <>
    <circle cx={cx} cy={cy} r={r} fill={COLORS.paper} stroke={COLORS.accent} strokeWidth={3} />
    <circle cx={cx} cy={cy} r={1.8} fill={COLORS.frame} />
  </>
);

/** Eje de giro. */
export const Pivot = ({ at: [cx, cy] }: { at: Point }) => (
  <circle cx={cx} cy={cy} r={4.5} fill={COLORS.paper} stroke={COLORS.frame} strokeWidth={3} />
);

/** Disco de pesas visto de perfil. */
export const Disc = ({ at: [cx, cy], r = 15 }: { at: Point; r?: number }) => (
  <>
    <circle cx={cx} cy={cy} r={r} fill={COLORS.frame} stroke={COLORS.accent} strokeWidth={2.5} />
    <circle cx={cx} cy={cy} r={r * 0.25} fill={COLORS.paper} />
  </>
);

interface StackProps {
  x: number;
  /** Altura a la que empieza la torre; siempre llega al suelo. */
  top?: number;
  width?: number;
}

/** Torre con pila de placas; las seleccionadas van en color de acento. */
export function Stack({ x, top = 28, width = 30 }: StackProps) {
  const plates = 8;
  const plateHeight = 7;
  const firstPlate = FLOOR_Y - 4 - plates * plateHeight;
  return (
    <>
      <rect
        x={x}
        y={top}
        width={width}
        height={FLOOR_Y - top}
        rx={3}
        stroke={COLORS.frame}
        strokeWidth={4}
      />
      <path d={`M${x + width / 2} ${top}V${firstPlate}`} stroke={COLORS.pad} strokeWidth={1.5} />
      {Array.from({ length: plates }, (_, i) => (
        <rect
          key={i}
          x={x + 5}
          y={firstPlate + i * plateHeight}
          width={width - 10}
          height={plateHeight - 1.5}
          rx={1}
          fill={i < 3 ? COLORS.accent : COLORS.frameLight}
        />
      ))}
    </>
  );
}

interface BodyProps {
  head: Point;
  torso: string;
  limbs: string[];
  torsoWidth?: number;
}

/** Silueta tenue del usuario: da escala y muestra la postura. */
export const Body = ({ head: [cx, cy], torso, limbs, torsoWidth = 15 }: BodyProps) => (
  <g stroke={COLORS.body} opacity={0.5}>
    <circle cx={cx} cy={cy} r={8.5} fill={COLORS.body} stroke="none" />
    <path d={torso} strokeWidth={torsoWidth} />
    {limbs.map((d) => (
      <path key={d} d={d} strokeWidth={8} />
    ))}
  </g>
);

/** Zona muscular que trabaja: trazo rojo sobre la silueta. */
export const Muscle = ({ d, width = 7 }: PathProps) => (
  <path d={d} stroke={COLORS.muscle} strokeWidth={width} opacity={0.75} />
);

interface MotionProps {
  from: Point;
  to: Point;
  /** Punto de control para una flecha curva. */
  via?: Point;
}

/** Flecha con la dirección del movimiento. */
export function Motion({ from, to, via }: MotionProps) {
  const [x, y] = to;
  const [ox, oy] = via ?? from;
  const angle = Math.atan2(y - oy, x - ox);
  const wing = (offset: number) =>
    `${(x - 10 * Math.cos(angle + offset)).toFixed(1)} ${(y - 10 * Math.sin(angle + offset)).toFixed(1)}`;
  const curve = via ? `Q${via[0]} ${via[1]} ${x} ${y}` : `L${x} ${y}`;
  return (
    <path
      d={`M${from[0]} ${from[1]}${curve}M${wing(0.55)}L${x} ${y}L${wing(-0.55)}`}
      stroke={COLORS.motion}
      strokeWidth={4}
    />
  );
}
