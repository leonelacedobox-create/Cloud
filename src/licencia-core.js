// Núcleo del sistema de activación de Mis Horas.
// Cada celular tiene un "código de celular" derivado de un identificador propio del aparato.
// El código de activación es una firma digital Ed25519 de ese código de celular, hecha con
// la clave privada del vendedor. La app solo contiene la clave pública: puede comprobar
// un código, pero no fabricarlo.
import * as ed from '@noble/ed25519';
import { sha256, sha512 } from '@noble/hashes/sha2.js';

ed.hashes.sha512 = sha512;

const ALPHA = '0123456789ABCDEFGHJKMNPQRSTVWXYZ'; // base32 de Crockford: sin I, L, O, U
const PREFIX = 'MH1';
const SIG_CHARS = 103; // 64 bytes = 512 bits -> 103 caracteres de 5 bits

export function base32(bytes) {
  let out = '', bits = 0, val = 0;
  for (const b of bytes) {
    val = (val << 8) | b; bits += 8;
    while (bits >= 5) { out += ALPHA[(val >>> (bits - 5)) & 31]; bits -= 5; }
  }
  if (bits > 0) out += ALPHA[(val << (5 - bits)) & 31];
  return out;
}

export function unbase32(str, nBytes) {
  const out = new Uint8Array(nBytes);
  let bits = 0, val = 0, i = 0;
  for (const ch of str) {
    const v = ALPHA.indexOf(ch);
    if (v < 0) return null;
    val = ((val << 5) | v) & 0xffff; bits += 5;
    if (bits >= 8) {
      if (i >= nBytes) break;
      out[i++] = (val >>> (bits - 8)) & 255; bits -= 8;
    }
  }
  return i === nBytes ? out : null;
}

// Corrige confusiones típicas al copiar a mano: O->0, I/L->1, U->V
function cleanUp(s) {
  return String(s).toUpperCase().replace(/O/g, '0').replace(/[IL]/g, '1').replace(/U/g, 'V').replace(/[^0-9A-Z]/g, '');
}

const enc = s => new TextEncoder().encode(s);

export function deviceCodeFrom(rawId) {
  const c = base32(sha256(enc('MisHoras-celular|' + rawId))).slice(0, 10);
  return c.slice(0, 5) + '-' + c.slice(5);
}

export function normalizeDeviceCode(s) {
  const c = cleanUp(s);
  return c.length === 10 ? c.slice(0, 5) + '-' + c.slice(5) : null;
}

function message(deviceCode) { return enc('MisHoras|licencia|1|' + deviceCode); }

// Busca el código de activación dentro de cualquier texto pegado (por ejemplo un mensaje de WhatsApp entero).
export function extractActivation(text) {
  const raw = String(text).toUpperCase().replace(/[\s\-_.]/g, '');
  const m = raw.match(new RegExp(PREFIX + '([0-9A-Z]{' + SIG_CHARS + '})'));
  if (!m) return null;
  return PREFIX + cleanUp(m[1]);
}

export function verify(activation, deviceCode, publicKeyHex) {
  try {
    const code = extractActivation(activation);
    if (!code) return false;
    const sig = unbase32(code.slice(PREFIX.length), 64);
    if (!sig) return false;
    return ed.verify(sig, message(deviceCode), ed.etc.hexToBytes(publicKeyHex));
  } catch (e) {
    return false;
  }
}

export function sign(deviceCode, secretKeyHex) {
  const sig = ed.sign(message(deviceCode), ed.etc.hexToBytes(secretKeyHex));
  return PREFIX + base32(sig);
}

export function publicKeyOf(secretKeyHex) {
  return ed.etc.bytesToHex(ed.getPublicKey(ed.etc.hexToBytes(secretKeyHex)));
}

export function newSecretKey() {
  return ed.etc.bytesToHex(ed.utils.randomSecretKey());
}
