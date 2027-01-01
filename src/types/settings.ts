import type { VoiceSettings } from '../utils/voice';
import type { WeightUnit } from './gym';

export interface Settings {
  unit: WeightUnit;
  voice: VoiceSettings;
  vibration: boolean;
}
