import { Download, Upload, Volume2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Page } from '../components/Page';
import { useGymStore } from '../store/gym';
import type { WeightUnit } from '../types/gym';
import { parseBackup, serializeBackup } from '../utils/backup';
import { saveFile } from '../utils/file';
import {
  getSpanishVoices,
  isVoiceSupported,
  onVoicesChanged,
  phrases,
  speak,
} from '../utils/voice';
import type { VoiceSettings } from '../utils/voice';

const UNITS: { value: WeightUnit; label: string }[] = [
  { value: 'kg', label: 'Kilos (kg)' },
  { value: 'lb', label: 'Libras (lb)' },
];

export function SettingsPage() {
  const settings = useGymStore((state) => state.settings);
  const updateSettings = useGymStore((state) => state.updateSettings);
  const { voice } = settings;
  const updateVoice = (change: Partial<VoiceSettings>) =>
    updateSettings({ voice: { ...voice, ...change } });

  const [voices, setVoices] = useState(getSpanishVoices);
  useEffect(() => onVoicesChanged(() => setVoices(getSpanishVoices())), []);

  return (
    <Page title="Ajustes">
      <div className="space-y-4">
        <section className="space-y-4 rounded-2xl bg-slate-900 p-4">
          <h2 className="text-lg font-bold">Guía por voz</h2>
          {isVoiceSupported ? (
            <>
              <label className="flex min-h-12 cursor-pointer items-center justify-between gap-3">
                Anunciar series y descansos
                <input
                  type="checkbox"
                  role="switch"
                  className="peer sr-only"
                  checked={voice.enabled}
                  onChange={(event) => updateVoice({ enabled: event.target.checked })}
                />
                <span
                  aria-hidden="true"
                  className="h-8 w-14 shrink-0 rounded-full bg-slate-700 p-1 transition-colors peer-checked:bg-cyan-400 peer-focus-visible:outline-2 peer-focus-visible:outline-offset-2 peer-focus-visible:outline-cyan-400 *:transition-transform peer-checked:*:translate-x-6"
                >
                  <span className="block size-6 rounded-full bg-white" />
                </span>
              </label>
              <label className="block">
                <span className="mb-1 block text-sm text-slate-400">Voz</span>
                <select
                  className="field"
                  value={voice.voiceURI ?? ''}
                  onChange={(event) => updateVoice({ voiceURI: event.target.value || null })}
                >
                  <option value="">Automática</option>
                  {voices.map((option) => (
                    <option key={option.voiceURI} value={option.voiceURI}>
                      {option.name} ({option.lang}){option.localService ? '' : ', necesita conexión'}
                    </option>
                  ))}
                </select>
              </label>
              {voices.length === 0 && (
                <p className="text-sm text-amber-200">
                  No se encontró ninguna voz en español. Puedes instalarla en los ajustes de texto a
                  voz de tu teléfono.
                </p>
              )}
              <label className="block">
                <span className="mb-1 flex justify-between text-sm text-slate-400">
                  Velocidad <span>{voice.rate.toLocaleString('es')}×</span>
                </span>
                <input
                  type="range"
                  className="h-12 w-full accent-cyan-400"
                  min={0.5}
                  max={2}
                  step={0.1}
                  value={voice.rate}
                  onChange={(event) => updateVoice({ rate: Number(event.target.value) })}
                />
              </label>
              <button
                type="button"
                className="btn-secondary w-full"
                onClick={() => speak(phrases.test(), { force: true })}
              >
                <Volume2 size={20} /> Probar voz
              </button>
            </>
          ) : (
            <p className="text-amber-200">Este navegador no puede leer los avisos en voz alta.</p>
          )}
        </section>

        <fieldset className="rounded-2xl bg-slate-900 p-4">
          <legend className="float-left mb-3 w-full text-lg font-bold">Unidad de peso</legend>
          <div className="clear-both grid grid-cols-2 gap-2">
            {UNITS.map(({ value, label }) => (
              <label
                key={value}
                className="btn-secondary cursor-pointer has-checked:bg-cyan-400 has-checked:text-slate-950 has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-cyan-400"
              >
                <input
                  type="radio"
                  name="unit"
                  className="sr-only"
                  checked={settings.unit === value}
                  onChange={() => updateSettings({ unit: value })}
                />
                {label}
              </label>
            ))}
          </div>
        </fieldset>

        <BackupSection />
      </div>
    </Page>
  );
}

function BackupSection() {
  const exportData = useGymStore((state) => state.exportData);
  const importData = useGymStore((state) => state.importData);
  const [message, setMessage] = useState<string | null>(null);

  const exportFile = async () => {
    const day = new Date().toISOString().slice(0, 10);
    const blob = new Blob([serializeBackup(exportData())], { type: 'application/json' });
    await saveFile(blob, `gymvoz-${day}.json`);
  };

  const importFile = async (file: File) => {
    setMessage(null);
    try {
      const data = parseBackup(await file.text());
      const accepted = window.confirm(
        `La copia tiene ${data.routines.length} rutinas, ${data.sessions.length} entrenamientos y ` +
          `${data.machines.length} máquinas personalizadas.\n\n` +
          'Sustituirá todos los datos actuales de la app. ¿Continuar?',
      );
      if (!accepted) return;
      await importData(data);
      setMessage('Datos importados.');
    } catch (error) {
      setMessage(error instanceof Error ? error.message : 'No se pudo importar el archivo.');
    }
  };

  return (
    <section className="rounded-2xl bg-slate-900 p-4">
      <h2 className="text-lg font-bold">Copia de seguridad</h2>
      <p className="mt-1 mb-3 text-sm text-slate-400">
        Tus datos solo están en este teléfono. La copia incluye rutinas, historial, ajustes, máquinas
        y fotos.
      </p>
      <div className="grid gap-2 sm:grid-cols-2">
        <button type="button" className="btn-secondary" onClick={() => void exportFile()}>
          <Download size={20} /> Exportar datos (JSON)
        </button>
        <label className="btn-secondary cursor-pointer has-focus-visible:outline-2 has-focus-visible:outline-cyan-400">
          <Upload size={20} /> Importar datos (JSON)
          <input
            type="file"
            accept="application/json,.json"
            className="sr-only"
            onChange={(event) => {
              const file = event.target.files?.[0];
              event.target.value = '';
              if (file) void importFile(file);
            }}
          />
        </label>
      </div>
      <p role="status" className="mt-3 text-sm text-amber-200 empty:hidden">
        {message}
      </p>
    </section>
  );
}
