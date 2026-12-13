// Lado de la app: obtiene el identificador del celular, guarda y comprueba la activación.
import { deviceCodeFrom, verify, extractActivation } from './licencia-core.js';

const PUBLIC_KEY = '9e06122564740c67ad2a2df6ab7d98a4fb97078f1425137a31f8667ded70dab1';
const LIC_KEY = 'misHoras.licencia';
const DEV_KEY = 'misHoras.celular';

function isNative() {
  return !!(window.Capacitor && window.Capacitor.isNativePlatform && window.Capacitor.isNativePlatform());
}

function store(k, v) {
  try { if (v === undefined) return localStorage.getItem(k); localStorage.setItem(k, v); } catch (e) { return null; }
  return null;
}

async function rawDeviceId() {
  if (isNative()) {
    try {
      const Device = window.Capacitor.registerPlugin('Device');
      const r = await Device.getId();
      if (r && r.identifier) return 'android:' + r.identifier;
    } catch (e) { /* se usa el identificador guardado */ }
  }
  let id = store(DEV_KEY);
  if (!id) {
    const b = crypto.getRandomValues(new Uint8Array(16));
    id = 'web:' + Array.from(b, x => x.toString(16).padStart(2, '0')).join('');
    store(DEV_KEY, id);
  }
  return id;
}

let cached = null;
async function deviceCode() {
  if (!cached) cached = deviceCodeFrom(await rawDeviceId());
  return cached;
}

async function isActive() {
  const code = store(LIC_KEY);
  return !!code && verify(code, await deviceCode(), PUBLIC_KEY);
}

// Devuelve 'ok', 'vacio' (no se encontró un código en el texto) o 'otro' (código de otro celular o inválido)
async function activate(text) {
  const code = extractActivation(text);
  if (!code) return 'vacio';
  if (!verify(code, await deviceCode(), PUBLIC_KEY)) return 'otro';
  store(LIC_KEY, code);
  return 'ok';
}

window.Licencia = { deviceCode, isActive, activate, isNative };
