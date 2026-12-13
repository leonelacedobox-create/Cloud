// Genera la clave de vendedor (una sola vez). Guarda la privada en privado/clave-vendedor.json.
import fs from 'node:fs';
import { newSecretKey, publicKeyOf } from '../src/licencia-core.js';
const f = new URL('../privado/clave-vendedor.json', import.meta.url);
if (fs.existsSync(f)) { console.error('Ya existe privado/clave-vendedor.json; no la piso.'); process.exit(1); }
const secret = newSecretKey();
fs.mkdirSync(new URL('../privado/', import.meta.url), { recursive: true });
fs.writeFileSync(f, JSON.stringify({ secret, public: publicKeyOf(secret) }, null, 2));
console.log('Clave pública:', publicKeyOf(secret));
