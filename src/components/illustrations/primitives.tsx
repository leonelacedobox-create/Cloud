import type { ReactNode } from 'react';

/** Piezas reutilizables con las que se componen las ilustraciones (lienzo 240x180). */

export const COLORS = {
  frame: '#475569',
  frameLight: '#64748b',
  shine: '#a3b1c4',
  pad: '#1e293b',
  padShine: '#51627a',
  accent: '#06b6d4',
  accentDark: '#0e7490',
  motion: '#22c55e',
  muscle: '#ef4444',
  skin: '#d5dde7',
  skinFar: '#b3bfce',
  skinEdge: '#8496ad',
  paper: '#f8fafc',
  grid: '#e3edf9',
} as const;

export const FLOOR_Y = 160;

export type Point = readonly [x: number, y: number];

const GRID_PATH = [
  ...Array.from({ length: 11 }, (_, i) => `M${(i + 1) * 20} 0V180`),
  ...Array.from({ length: 8 }, (_, i) => `M0 ${(i + 1) * 20}H240`),
].join('');

export function Blueprint({ children }: { children: ReactNode }) {
  return (
    <>
      <rect width={240} height={180} fill={COLORS.paper} />
      <path d={GRID_PATH} stroke={COLORS.grid} strokeWidth={0.75} fill="none" />
      <rect x={8} y={FLOOR_Y + 3} width={224} height={3} rx={1.5} fill="#cbd5e1" />
      <g fill="none" strokeLinecap="round" strokeLinejoin="round">
        {children}
      </g>
    </>
  );
}

/** Dibuja el contenido y su reflejo respecto al eje vertical del lienzo. */
export const Mirrored = ({ children }: { children: ReactNode }) => (
  <>
    <g transform="translate(240 0) scale(-1 1)">{children}</g>
    {children}
  </>
);

/* ---------------------------------- Máquina --------------------------------- */

interface PathProps {
  d: string;
  width?: number;
}

/** Tubo con borde oscuro y brillo superior para darle volumen. */
function Tube({ d, width, edge, fill, shine }: Required<PathProps> & Record<'edge' | 'fill' | 'shine', string>) {
  return (
    <>
      <path d={d} stroke={edge} strokeWidth={width + 2} />
      <path d={d} stroke={fill} strokeWidth={width} />
      <path
        d={d}
        stroke={shine}
        strokeWidth={width * 0.2}
        transform={`translate(${-width * 0.2} ${-width * 0.2})`}
      />
    </>
  );
}

/** Viga de la estructura fija. */
export const Beam = ({ d, width = 6 }: PathProps) => (
  <Tube d={d} width={width} edge="#334155" fill={COLORS.frame} shine={COLORS.frameLight} />
);

/** Palanca o pieza móvil: tono más claro que la estructura fija. */
export const Lever = ({ d, width = 5 }: PathProps) => (
  <Tube d={d} width={width} edge={COLORS.frame} fill={COLORS.frameLight} shine={COLORS.shine} />
);

/** Asiento, respaldo o almohadilla. */
export const Pad = ({ d, width = 11 }: PathProps) => (
  <Tube d={d} width={width} edge="#0f172a" fill={COLORS.pad} shine={COLORS.padShine} />
);

export const Grip = ({ d, width = 5 }: PathProps) => (
  <Tube d={d} width={width} edge={COLORS.accentDark} fill={COLORS.accent} shine="#a5f3fc" />
);

export const Cable = ({ d }: { d: string }) => (
  <path d={d} stroke={COLORS.pad} strokeWidth={1.6} />
);

/** Rodillo acolchado visto de perfil. */
export const Roller = ({ at: [cx, cy], r = 8 }: { at: Point; r?: number }) => (
  <>
    <circle cx={cx} cy={cy} r={r} fill={COLORS.pad} stroke="#0f172a" strokeWidth={1} />
    <circle cx={cx} cy={cy} r={r * 0.62} stroke={COLORS.padShine} strokeWidth={1} />
    <circle cx={cx} cy={cy} r={r * 0.28} fill={COLORS.shine} />
  </>
);

export const Pulley = ({ at: [cx, cy], r = 7 }: { at: Point; r?: number }) => (
  <>
    <circle cx={cx} cy={cy} r={r} fill={COLORS.paper} stroke={COLORS.accentDark} strokeWidth={4} />
    <circle cx={cx} cy={cy} r={r} stroke={COLORS.accent} strokeWidth={2.5} />
    <circle cx={cx} cy={cy} r={2} fill={COLORS.frame} />
  </>
);

/** Eje de giro. */
export const Pivot = ({ at: [cx, cy], r = 5 }: { at: Point; r?: number }) => (
  <>
    <circle cx={cx} cy={cy} r={r} fill={COLORS.shine} stroke="#334155" strokeWidth={2} />
    <circle cx={cx} cy={cy} r={r * 0.3} fill="#334155" />
  </>
);

/** Disco de pesas visto de perfil. */
export const Disc = ({ at: [cx, cy], r = 16 }: { at: Point; r?: number }) => (
  <>
    <circle cx={cx} cy={cy} r={r} fill={COLORS.pad} stroke="#0f172a" strokeWidth={1} />
    <circle cx={cx} cy={cy} r={r * 0.8} stroke={COLORS.accent} strokeWidth={2} />
    <circle cx={cx} cy={cy} r={r * 0.5} fill={COLORS.frame} />
    <circle cx={cx} cy={cy} r={r * 0.2} fill={COLORS.shine} />
  </>
);

interface StackProps {
  x: number;
  /** Altura a la que empieza la torre; siempre llega al suelo. */
  top?: number;
  width?: number;
  plates?: number;
}

/** Torre con guías y pila de placas; las seleccionadas van en color de acento. */
export function Stack({ x, top = 14, width = 36, plates = 10 }: StackProps) {
  const plateHeight = 7;
  const first = FLOOR_Y - 5 - plates * plateHeight;
  const center = x + width / 2;
  const right = x + width;
  return (
    <>
      <rect x={x} y={top} width={width} height={FLOOR_Y - top} fill="#e8eef5" />
      <path
        d={`M${x + width * 0.28} ${top}V${FLOOR_Y}M${right - width * 0.28} ${top}V${FLOOR_Y}`}
        stroke={COLORS.shine}
        strokeWidth={2}
      />
      <Cable d={`M${center} ${top}V${first}`} />
      <rect x={center - 4} y={first - 5} width={8} height={6} rx={1} fill={COLORS.frame} />
      {Array.from({ length: plates }, (_, i) => (
        <rect
          key={i}
          x={x + 5}
          y={first + i * plateHeight}
          width={width - 10}
          height={plateHeight - 1}
          rx={1}
          fill={i < 4 ? COLORS.accent : COLORS.frameLight}
          stroke={i < 4 ? COLORS.accentDark : COLORS.frame}
          strokeWidth={0.7}
        />
      ))}
      <Beam d={`M${x} ${FLOOR_Y}V${top}H${right}V${FLOOR_Y}Z`} width={4} />
    </>
  );
}

/* ----------------------------------- Figura ---------------------------------- */

const UPPER_ARM = 23;
const FOREARM = 22;
const THIGH = 34;
const SHIN = 34;

/** Contorno de una extremidad que se estrecha: une dos círculos de radio distinto. */
function taper([ax, ay]: Point, ra: number, [bx, by]: Point, rb: number): string {
  const length = Math.hypot(bx - ax, by - ay) || 1;
  const nx = -(by - ay) / length;
  const ny = (bx - ax) / length;
  const p = (x: number, y: number) => `${x.toFixed(1)} ${y.toFixed(1)}`;
  return (
    `M${p(ax + nx * ra, ay + ny * ra)}` +
    `A${ra} ${ra} 0 0 1 ${p(ax - nx * ra, ay - ny * ra)}` +
    `L${p(bx - nx * rb, by - ny * rb)}` +
    `A${rb} ${rb} 0 0 1 ${p(bx + nx * rb, by + ny * rb)}Z`
  );
}

/** Codo o rodilla que respeta la longitud de los huesos. `bend` elige hacia qué lado dobla. */
function joint(a: Point, b: Point, first: number, second: number, bend: 1 | -1): Point {
  const dx = b[0] - a[0];
  const dy = b[1] - a[1];
  const distance = Math.hypot(dx, dy);
  const reach = Math.min(distance, first + second);
  const along = (first ** 2 - second ** 2 + reach ** 2) / (2 * reach);
  const aside = Math.sqrt(Math.max(0, first ** 2 - along ** 2)) * bend;
  const ux = dx / distance;
  const uy = dy / distance;
  return [a[0] + ux * along - uy * aside, a[1] + uy * along + ux * aside];
}

/** Une varias piezas en una sola silueta con contorno exterior. */
function Silhouette({ parts, far = false }: { parts: string[]; far?: boolean }) {
  const d = parts.join('');
  return (
    <>
      <path d={d} fill={COLORS.skinEdge} stroke={COLORS.skinEdge} strokeWidth={2} />
      {parts.map((part) => (
        <path key={part} d={part} fill={far ? COLORS.skinFar : COLORS.skin} />
      ))}
    </>
  );
}

interface LimbProps {
  from: Point;
  to: Point;
  /** Codo o rodilla explícitos; si faltan, se calculan. */
  mid?: Point;
  bend?: 1 | -1;
  /** Extremidad del lado alejado: más oscura. */
  far?: boolean;
}

export function Arm({ from, to, mid, bend = 1, far }: LimbProps) {
  const elbow = mid ?? joint(from, to, UPPER_ARM, FOREARM, bend);
  return (
    <Silhouette
      far={far}
      parts={[taper(from, 6.2, elbow, 4.6), taper(elbow, 4.6, to, 3.4), taper(to, 4.2, to, 4.2)]}
    />
  );
}

interface LegProps extends LimbProps {
  /** Dirección de la punta del pie. */
  toe?: Point;
  /** Refleja la suela, para figuras que miran a la izquierda. */
  flip?: boolean;
}

export function Leg({ from, to, mid, bend = -1, far, toe = [1, 0], flip = false }: LegProps) {
  const knee = mid ?? joint(from, to, THIGH, SHIN, bend);
  const size = Math.hypot(toe[0], toe[1]);
  const tx = toe[0] / size;
  const ty = toe[1] / size;
  const side = flip ? -1 : 1;
  const sole = (along: number, down: number): Point => [
    to[0] + tx * along - ty * down * side,
    to[1] + ty * along + tx * down * side,
  ];
  return (
    <>
      <Silhouette far={far} parts={[taper(from, 8.5, knee, 6), taper(knee, 6, to, 4)]} />
      <path d={taper(sole(-2, 2), 4.5, sole(11, 3.5), 3)} fill={COLORS.frame} stroke="#334155" />
    </>
  );
}

const skull = ([x, y]: Point) =>
  `M${x - 8.5} ${y}A8.5 10 0 1 1 ${x + 8.5} ${y}A8.5 10 0 1 1 ${x - 8.5} ${y}Z`;

interface TorsoProps {
  head: Point;
  shoulder: Point;
  hip: Point;
}

/** Cabeza y tronco de perfil. */
export const Torso = ({ head, shoulder, hip }: TorsoProps) => (
  <Silhouette
    parts={[
      taper(shoulder, 4, head, 4),
      taper(shoulder, 9.5, hip, 9),
      skull(head),
    ]}
  />
);

/** Cabeza y tronco de frente o de espaldas, centrados en el lienzo. */
export const FrontTorso = ({ shoulderY, hipY }: { shoulderY: number; hipY: number }) => (
  <Silhouette
    parts={[
      `M115 ${shoulderY - 14}H125V${shoulderY}H115Z`,
      `M114 ${shoulderY - 8}L102 ${shoulderY - 4}Q98 ${shoulderY} 101 ${shoulderY + 8}L108 ${hipY - 12}L106 ${hipY + 4}Q120 ${hipY + 12} 134 ${hipY + 4}L132 ${hipY - 12}L139 ${shoulderY + 8}Q142 ${shoulderY} 138 ${shoulderY - 4}L126 ${shoulderY - 8}Z`,
      skull([120, shoulderY - 24]),
    ]}
  />
);

/** Zona muscular que trabaja: óvalo rojo entre dos puntos. */
export function Muscle({ from, to, width = 8 }: { from: Point; to: Point; width?: number }) {
  const length = Math.hypot(to[0] - from[0], to[1] - from[1]);
  const angle = (Math.atan2(to[1] - from[1], to[0] - from[0]) * 180) / Math.PI;
  const cx = (from[0] + to[0]) / 2;
  const cy = (from[1] + to[1]) / 2;
  return (
    <ellipse
      cx={cx}
      cy={cy}
      rx={length / 2}
      ry={width / 2}
      transform={`rotate(${angle.toFixed(1)} ${cx} ${cy})`}
      fill={COLORS.muscle}
      stroke="#b91c1c"
      strokeWidth={0.8}
      opacity={0.9}
    />
  );
}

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
  const length = Math.hypot(x - ox, y - oy);
  const ux = (x - ox) / length;
  const uy = (y - oy) / length;
  const p = (along: number, aside: number) =>
    `${(x + ux * along - uy * aside).toFixed(1)} ${(y + uy * along + ux * aside).toFixed(1)}`;
  const base = p(-9, 0);
  const shaft = `M${from[0]} ${from[1]}${via ? `Q${via[0]} ${via[1]} ${base}` : `L${base}`}`;
  const tip = `M${p(-10, 7)}L${p(2, 0)}L${p(-10, -7)}Z`;
  return (
    <>
      <path d={shaft + tip} stroke="#fff" strokeWidth={8} />
      <path d={shaft} stroke={COLORS.motion} strokeWidth={4.5} />
      <path d={tip} fill={COLORS.motion} stroke={COLORS.motion} strokeWidth={1.5} />
    </>
  );
}
