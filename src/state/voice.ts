import { useEffect, useState } from 'react';
import { currentVoice, listVoices, onVoicesChanged, setVoiceConfig } from '@/core/audio/speech';
import { parseVoiceCfg, type VoiceCfg } from '@/core/audio/voice';
import { settingsStore, type Settings } from './settings';

export const voiceCfgOf = (s: Settings): VoiceCfg =>
  parseVoiceCfg({ lang: s.voiceLang, name: s.voiceName, rate: s.voiceRate, pitch: s.voicePitch, volume: s.voiceVolume });

/** La voz sigue los ajustes guardados (antes del primer anuncio y en cada cambio). */
export function startVoice() {
  const sync = () => setVoiceConfig(voiceCfgOf(settingsStore.get()));
  sync();
  settingsStore.subscribe(sync);
}

/** Voces del sistema y la que se usa ahora; se actualiza cuando el navegador termina de cargarlas. */
export function useVoices() {
  const read = () => ({ all: listVoices(), active: currentVoice() });
  const [st, setSt] = useState(read);
  useEffect(() => {
    const up = () => setSt(read());
    up();
    const off = onVoicesChanged(up);
    // algunos navegadores no avisan: una segunda mirada al rato
    const t = setTimeout(up, 1200);
    const unsub = settingsStore.subscribe(up);
    return () => {
      off();
      unsub();
      clearTimeout(t);
    };
  }, []);
  return st;
}
