import { clampTo, isVoiceLang, PITCH, RATE, VOLUME, type VoiceLang } from '@/core/audio/voice';
import { DEFAULT_FOCUS, isFocusMinutes, type FocusMinutes } from '@/core/focus/focus';
import { isHapticGain, parseHapticMap, type HapticGain, type HapticMap } from '@/core/audio/haptics';
import { isTextSize, type TextSize } from '@/core/theme/themes';
import { isAccentId, type AccentId } from '@/core/theme/accents';
import { isVisionMode, type VisionMode } from '@/core/theme/vision';
import { BANNER_MOTTO_MAX, BANNER_TITLE_MAX, cleanBannerText, isBannerTint, type BannerTint } from '@/core/hud/banner';
import { DEFAULT_TILES, parseTiles, type TileId } from '@/core/hud/tiles';
import { isTestKind, type TestKind } from '@/core/training/fitnessTest';
import { STORAGE_KEYS } from '@/config/app';
import type { SpeedUnit } from '@/core/run/format';
import { isGoal, type Goal } from '@/core/run/goal';
import { INTERVAL_PRESETS, isIntervalCfg, type IntervalCfg } from '@/core/run/intervals';
import { createPersistedStore } from '@/core/storage/persisted';
import { DEFAULT_HIIT, isHiitCfg, type HiitCfg } from '@/core/training/hiit';
import { DEFAULT_SET_PLAN, parseSetPlan, type SetPlan } from '@/core/strength/sets';
import { isRetoMode, type RetoMode } from '@/core/strength/reto100';
import { isStepGoal, type StepGoal } from '@/core/body/steps';
import { DEFAULT_THEME, isThemeId, isUiScale, type ThemeId, type UiScale } from '@/core/theme/themes';
import { DEFAULT_HUD, parseHudActions, type HudActionId } from '@/core/hud/actions';
import { DEFAULT_LAYOUT, parseHudLayout, type HudLayout } from '@/core/hud/layout';
import { DEFAULT_WEIGH_AT, parseHHMM } from '@/core/mission/weighIn';
import { isDayKey } from '@/core/time/dates';
import { isMilestoneStep, type MilestoneStep } from '@/core/mission/milestones';
import { isCardFormat, type CardFormat } from '@/core/share/format';

/** Preferencias del operador. Agregar campos con default: los viejos se completan solos. */
export interface Settings {
  mapInRun: boolean;
  autoPause: boolean;
  voice: boolean;
  /** acento de la voz ('auto' = la mejor en español del equipo) */
  voiceLang: VoiceLang;
  /** voz concreta elegida ('' = automática según el acento) */
  voiceName: string;
  voiceRate: number;
  voicePitch: number;
  voiceVolume: number;
  beep: boolean;
  vibrate: boolean;
  /** patrón de vibración elegido por evento (solo los que se cambiaron) */
  hapticMap: HapticMap;
  hapticGain: HapticGain;
  /** última meta usada (null = libre) */
  goal: Goal | null;
  /** ritmo objetivo de la liebre (seg/km), null = sin liebre */
  targetPaceS: number | null;
  runMode: 'run' | 'intervals' | 'test';
  /** prueba de esfuerzo elegida */
  testKind: TestKind;
  /** Wake Lock: pantalla siempre encendida en carrera */
  survival: boolean;
  intervals: IntervalCfg;
  /** sonidos tácticos de interfaz (clicks, confirmaciones, alertas) */
  uiSound: boolean;
  /** vibración en avisos, series y temporizadores */
  haptics: boolean;
  /** tema visual (solo marca y tinte de paneles; los colores de estado no cambian) */
  theme: ThemeId;
  /** escala de interfaz en % (texto y espaciado) */
  uiScale: UiScale;
  /** accesos rápidos del HUD (máx. 4, en orden) */
  hud: HudActionId[];
  /** formato de las tarjetas compartibles (se recuerda el último usado) */
  cardFormat: CardFormat;
  /** orden y visibilidad de los módulos del HUD */
  hudLayout: HudLayout;
  /** las 4 casillas del tablero principal */
  hudTiles: TileId[];
  /** logros (ascensos, rachas, desafíos) directo a la bitácora, sin saltar en pantalla; los fallos siempre saltan */
  quietWins: boolean;
  /** hora del pesaje diario (HH:MM) */
  weighAt: string;
  /** hora de acostarse (para la cafeína que llega a la cama) */
  bedAt: string;
  /** modo de visión sobre el tema (solar = contraste máximo a pleno sol) */
  vision: VisionMode;
  /** color de marca aparte del tema («theme» = el del tema) */
  accent: AccentId;
  /** piso de tamaño de la letra chica */
  textSize: TextSize;
  /** pasa solo a nocturno desde 1 h antes de acostarse hasta las 6:30 */
  nightAuto: boolean;
  /** animaciones de cambio de estado (se apagan igual si el sistema pide reducir movimiento) */
  motion: boolean;
  /** visión nocturna: todo en rojo (solo cuando el nocturno está activo) */
  nightRed: boolean;
  /** banner de misión del HUD (la imagen va con las fotos) */
  bannerShow: boolean;
  bannerTitle: string;
  bannerMotto: string;
  /** encuadre vertical de la imagen (0 = arriba, 100 = abajo) */
  bannerPosY: number;
  bannerTint: BannerTint;
  /** alerta diaria cuando se vence el pesaje */
  weighAlert: boolean;
  /** escudo de fin de semana (viernes a domingo: límite −10 %, castigo doble) */
  weekendShield: boolean;
  /** día desde el que rige el escudo (no se aplica para atrás) */
  shieldFrom: string | null;
  /** modo Sin piedad: HUD sólo con métricas crudas y órdenes */
  noMercy: boolean;
  /** metas intermedias cada 2 o 3 kg */
  milestoneStep: MilestoneStep;
  /** ajuste automático del límite por deuda calórica de la última semana */
  autoAdjust: boolean;
  /** día desde el que rige el ajuste (no se aplica para atrás) */
  adjustFrom: string | null;
  /** con meta de distancia, el número grande muestra lo que falta */
  countdown: boolean;
  /** ritmo en min/km o velocidad en km/h (en carrera y en el historial) */
  speedUnit: SpeedUnit;
  /** bloqueo anti-toques automático al largar */
  autoLock: boolean;
  /** comparación en vivo contra la carrera anterior */
  vsLast: boolean;
  /** ahorro extremo en carrera: sin mapa, sin pantalla siempre encendida, refresco cada 2 s */
  eco: boolean;
  /** último HIIT configurado */
  hiit: HiitCfg;
  /** plan de series × reps por ejercicio de fuerza */
  setPlan: SetPlan;
  /** reto diario de 100 reps */
  reto: RetoMode;
  /** día desde el que se mide el reto (null = todavía no se activó) */
  retoFrom: string | null;
  /** meta diaria de pasos (nunca menos de 10.000) */
  stepGoal: StepGoal;
  /** largo del bloque de enfoque (min) */
  focusMin: FocusMinutes;
  /** en enfoque, los avisos menores no saltan (quedan en la campana) */
  focusSilence: boolean;
}

export const DEFAULT_SETTINGS: Settings = {
  mapInRun: true,
  autoPause: false,
  voice: true,
  voiceLang: 'auto',
  voiceName: '',
  voiceRate: RATE.def,
  voicePitch: PITCH.def,
  voiceVolume: VOLUME.def,
  beep: true,
  vibrate: true,
  hapticMap: {},
  hapticGain: 'normal',
  goal: null,
  targetPaceS: null,
  runMode: 'run',
  testKind: 'km1',
  survival: true,
  intervals: INTERVAL_PRESETS[0]!.cfg,
  uiSound: false,
  haptics: true,
  theme: DEFAULT_THEME,
  hud: [...DEFAULT_HUD],
  uiScale: 100,
  cardFormat: 'post',
  hudLayout: DEFAULT_LAYOUT,
  hudTiles: [...DEFAULT_TILES],
  quietWins: false,
  weighAt: DEFAULT_WEIGH_AT,
  bedAt: '23:00',
  vision: 'normal',
  accent: 'theme',
  textSize: 'normal',
  nightAuto: false,
  motion: true,
  nightRed: false,
  bannerShow: true,
  bannerTitle: '',
  bannerMotto: '',
  bannerPosY: 50,
  bannerTint: 'mono',
  weighAlert: true,
  weekendShield: true,
  shieldFrom: null,
  noMercy: false,
  milestoneStep: 2,
  autoAdjust: true,
  adjustFrom: null,
  countdown: true,
  speedUnit: 'pace',
  autoLock: false,
  vsLast: true,
  eco: false,
  hiit: DEFAULT_HIIT,
  setPlan: DEFAULT_SET_PLAN,
  reto: 'both',
  retoFrom: null,
  stepGoal: 10_000,
  focusMin: DEFAULT_FOCUS,
  focusSilence: true,
};

export const settingsStore = createPersistedStore<Settings>({
  key: STORAGE_KEYS.settings,
  version: 1,
  initial: DEFAULT_SETTINGS,
  parse: (d) => {
    if (typeof d !== 'object' || d === null) return null;
    const out = { ...DEFAULT_SETTINGS };
    const r = d as Record<string, unknown>;
    for (const k of Object.keys(DEFAULT_SETTINGS) as (keyof Settings)[]) {
      const v = r[k];
      const def = DEFAULT_SETTINGS[k];
      if (def !== null && typeof def !== 'object' && typeof v === typeof def) (out as Record<string, unknown>)[k] = v;
    }
    out.goal = isGoal(r.goal) ? r.goal : null;
    out.theme = isThemeId(r.theme) ? r.theme : DEFAULT_THEME;
    out.hud = parseHudActions(r.hud);
    out.uiScale = isUiScale(r.uiScale) ? r.uiScale : 100;
    out.cardFormat = isCardFormat(r.cardFormat) ? r.cardFormat : 'post';
    out.hudLayout = parseHudLayout(r.hudLayout);
    out.hudTiles = parseTiles(r.hudTiles);
    out.weighAt = parseHHMM(r.weighAt) !== null ? (r.weighAt as string) : DEFAULT_WEIGH_AT;
    out.bedAt = parseHHMM(r.bedAt) !== null ? (r.bedAt as string) : '23:00';
    out.vision = isVisionMode(r.vision) ? r.vision : 'normal';
    out.accent = isAccentId(r.accent) ? r.accent : 'theme';
    out.hapticMap = parseHapticMap(r.hapticMap);
    out.voiceLang = isVoiceLang(r.voiceLang) ? r.voiceLang : 'auto';
    out.voiceName = out.voiceName.slice(0, 120);
    out.voiceRate = clampTo(r.voiceRate, RATE);
    out.voicePitch = clampTo(r.voicePitch, PITCH);
    out.voiceVolume = clampTo(r.voiceVolume, VOLUME);
    out.hapticGain = isHapticGain(r.hapticGain) ? r.hapticGain : 'normal';
    out.textSize = isTextSize(r.textSize) ? r.textSize : 'normal';
    out.bannerTint = isBannerTint(r.bannerTint) ? r.bannerTint : 'mono';
    out.bannerPosY = Math.min(100, Math.max(0, Math.round(out.bannerPosY))) || 0;
    out.bannerTitle = cleanBannerText(out.bannerTitle, BANNER_TITLE_MAX);
    out.bannerMotto = cleanBannerText(out.bannerMotto, BANNER_MOTTO_MAX);
    out.shieldFrom = isDayKey(r.shieldFrom) ? r.shieldFrom : null;
    out.adjustFrom = isDayKey(r.adjustFrom) ? r.adjustFrom : null;
    out.milestoneStep = isMilestoneStep(r.milestoneStep) ? r.milestoneStep : 2;
    out.runMode = r.runMode === 'intervals' || r.runMode === 'test' ? r.runMode : 'run';
    out.testKind = isTestKind(r.testKind) ? r.testKind : 'km1';
    out.speedUnit = r.speedUnit === 'kmh' ? 'kmh' : 'pace';
    out.intervals = isIntervalCfg(r.intervals) ? r.intervals : DEFAULT_SETTINGS.intervals;
    out.hiit = isHiitCfg(r.hiit) ? r.hiit : DEFAULT_HIIT;
    out.setPlan = parseSetPlan(r.setPlan);
    out.reto = isRetoMode(r.reto) ? r.reto : 'both';
    out.retoFrom = isDayKey(r.retoFrom) ? r.retoFrom : null;
    out.stepGoal = isStepGoal(r.stepGoal) ? r.stepGoal : 10_000;
    out.focusMin = isFocusMinutes(r.focusMin) ? r.focusMin : DEFAULT_FOCUS;
    out.targetPaceS = typeof r.targetPaceS === 'number' && r.targetPaceS >= 120 && r.targetPaceS <= 1200 ? r.targetPaceS : null;
    return out;
  },
});

export const setSetting = <K extends keyof Settings>(k: K, v: Settings[K]) => settingsStore.set((s) => ({ ...s, [k]: v }));

/** Día desde el que rige el escudo, o null si está apagado. */
export const shieldFromOf = (s: Pick<Settings, 'weekendShield' | 'shieldFrom'>) => (s.weekendShield ? s.shieldFrom : null);

/** Escudo encendido sin fecha (instalación nueva o recién prendido): rige desde hoy. */
export function armShield(today: string) {
  const s = settingsStore.get();
  if (s.weekendShield && !s.shieldFrom) setSetting('shieldFrom', today);
  if (s.autoAdjust && !s.adjustFrom) setSetting('adjustFrom', today);
}

/** Día desde el que rige el ajuste automático, o null si está apagado. */
export const adjustFromOf = (s: Pick<Settings, 'autoAdjust' | 'adjustFrom'>) => (s.autoAdjust ? s.adjustFrom : null);

export function setAutoAdjust(on: boolean, today: string) {
  settingsStore.set((s) => ({ ...s, autoAdjust: on, adjustFrom: on ? today : s.adjustFrom }));
}

export function setWeekendShield(on: boolean, today: string) {
  settingsStore.set((s) => ({ ...s, weekendShield: on, shieldFrom: on ? today : s.shieldFrom }));
}
