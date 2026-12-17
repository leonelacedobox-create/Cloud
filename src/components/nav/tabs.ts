import type { ComponentType, SVGProps } from 'react';
import { IconHistory, IconHud, IconRun, IconSettings, IconWeight } from '@/components/icons/Icons';

export type TabId = 'hud' | 'run' | 'weight' | 'history' | 'settings';

export interface TabDef {
  id: TabId;
  label: string;
  Icon: ComponentType<SVGProps<SVGSVGElement>>;
}

export const TABS: readonly TabDef[] = [
  { id: 'hud', label: 'HUD', Icon: IconHud },
  { id: 'run', label: 'Correr', Icon: IconRun },
  { id: 'weight', label: 'Peso', Icon: IconWeight },
  { id: 'history', label: 'Historial', Icon: IconHistory },
  { id: 'settings', label: 'Ajustes', Icon: IconSettings },
];

export const isTabId = (v: unknown): v is TabId => TABS.some((t) => t.id === v);
