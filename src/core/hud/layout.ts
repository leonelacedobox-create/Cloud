/**
 * Disposición del HUD: el núcleo (mensaje, accesos, estado, barra de progreso) es fijo arriba;
 * el resto son módulos que el operador ordena y oculta. Los que muestran fallos (desvío y deuda)
 * se pueden mover pero no esconder: sin excusas.
 */
export const HUD_MODULES = [
  { id: 'deviation', label: 'Desvío de misión', locked: true },
  { id: 'weighin', label: 'Cuenta regresiva de pesaje' },
  { id: 'report', label: 'Reporte de campo' },
  { id: 'plan', label: 'Plan semanal' },
  { id: 'intensity', label: 'Intensidad de hoy' },
  { id: 'predictor', label: 'Predicción' },
  { id: 'distance', label: 'Distancia al objetivo' },
  { id: 'projection', label: 'Proyección 30/60/90' },
  { id: 'scenario', label: 'Simulador' },
  { id: 'budget', label: 'Presupuesto calórico' },
  { id: 'hydration', label: 'Hidratación' },
  { id: 'sleep', label: 'Sueño' },
  { id: 'sleepperf', label: 'Sueño vs rendimiento' },
  { id: 'caffeine', label: 'Cafeína y estimulantes' },
  { id: 'steps', label: 'Pasos' },
  { id: 'strength', label: 'Fuerza' },
  { id: 'training', label: 'Rutinas y HIIT' },
  { id: 'reto100', label: 'Reto 100 diario' },
  { id: 'load', label: 'Carga y fatiga' },
  { id: 'pain', label: 'Molestias y dolores' },
  { id: 'fitness', label: 'Índice de mejora física' },
  { id: 'checklist', label: 'Checklist diario' },
  { id: 'streak', label: 'Racha' },
  { id: 'dindex', label: 'Índice de disciplina' },
  { id: 'clean', label: 'Días limpios' },
  { id: 'challenges', label: 'Desafíos semanales' },
  { id: 'patches', label: 'Parches tácticos' },
  { id: 'monthkm', label: 'Km del mes' },
  { id: 'heatmap', label: 'Calendario de disciplina' },
  { id: 'debt', label: 'KM de deuda', locked: true },
  { id: 'trend', label: 'Tendencia' },
  { id: 'weekcmp', label: 'Semana vs. semana' },
  { id: 'whtr', label: 'Cintura / altura' },
  { id: 'chart', label: 'Curva de peso' },
  { id: 'operator', label: 'Operador' },
] as const satisfies readonly { id: string; label: string; locked?: boolean }[];

export type HudModuleId = (typeof HUD_MODULES)[number]['id'];

export interface HudLayout {
  order: HudModuleId[];
  hidden: HudModuleId[];
}

export const DEFAULT_ORDER: readonly HudModuleId[] = HUD_MODULES.map((m) => m.id);
export const DEFAULT_LAYOUT: HudLayout = { order: [...DEFAULT_ORDER], hidden: [] };

export const isHudModuleId = (v: unknown): v is HudModuleId => DEFAULT_ORDER.includes(v as HudModuleId);
export const isLocked = (id: HudModuleId) => HUD_MODULES.some((m) => m.id === id && 'locked' in m && m.locked);
export const moduleLabel = (id: HudModuleId) => HUD_MODULES.find((m) => m.id === id)?.label ?? id;

/**
 * Normaliza lo guardado: descarta desconocidos y repetidos, y mete los módulos que falten
 * (agregados en versiones nuevas) detrás de su vecino anterior en el orden por defecto.
 */
export function parseHudLayout(raw: unknown): HudLayout {
  const r = typeof raw === 'object' && raw !== null ? (raw as Record<string, unknown>) : {};
  const order: HudModuleId[] = [];
  for (const v of Array.isArray(r.order) ? r.order : []) if (isHudModuleId(v) && !order.includes(v)) order.push(v);
  DEFAULT_ORDER.forEach((id, i) => {
    if (order.includes(id)) return;
    const prev = DEFAULT_ORDER.slice(0, i).reverse().find((p) => order.includes(p));
    order.splice(prev ? order.indexOf(prev) + 1 : 0, 0, id);
  });
  const hidden: HudModuleId[] = [];
  for (const v of Array.isArray(r.hidden) ? r.hidden : []) if (isHudModuleId(v) && !isLocked(v) && !hidden.includes(v)) hidden.push(v);
  return { order, hidden };
}

/** Mueve un módulo una posición (−1 sube, +1 baja). Fuera de rango no hace nada. */
export function moveModule(l: HudLayout, id: HudModuleId, dir: -1 | 1): HudLayout {
  const i = l.order.indexOf(id);
  const j = i + dir;
  if (i < 0 || j < 0 || j >= l.order.length) return l;
  const order = [...l.order];
  [order[i], order[j]] = [order[j]!, order[i]!];
  return { ...l, order };
}

/** Muestra u oculta un módulo. Los bloqueados siempre se ven. */
export function toggleModule(l: HudLayout, id: HudModuleId): HudLayout {
  if (isLocked(id)) return l;
  return { ...l, hidden: l.hidden.includes(id) ? l.hidden.filter((h) => h !== id) : [...l.hidden, id] };
}

export const visibleModules = (l: HudLayout): HudModuleId[] => l.order.filter((id) => !l.hidden.includes(id));

export const isDefaultLayout = (l: HudLayout) => l.hidden.length === 0 && l.order.every((id, i) => id === DEFAULT_ORDER[i]);
