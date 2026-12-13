// Arma privado/generador-de-codigos.html con la clave privada adentro. NUNCA subir ese archivo.
import * as esbuild from 'esbuild';
import fs from 'node:fs';

const { secret } = JSON.parse(fs.readFileSync('privado/clave-vendedor.json', 'utf8'));
const js = (await esbuild.build({
  entryPoints: ['src/generador.js'], bundle: true, minify: true, format: 'iife',
  target: 'es2019', write: false, legalComments: 'none',
})).outputFiles[0].text;

const html = `<!doctype html>
<html lang="es-AR"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Generador Mis Horas</title>
<style>
:root{--bg:#101826;--card:#1a2436;--line:#2c3b57;--text:#f1f5fb;--muted:#9aa9c2;--accent:#4f8cff;--ok:#2fbf71;--bad:#ff5d5d}
*{box-sizing:border-box}body{margin:0 auto;max-width:520px;padding:16px;background:var(--bg);color:var(--text);font:16px system-ui,sans-serif}
h1{font-size:1.3rem;margin:6px 0 4px}p{color:var(--muted);margin:0 0 14px;font-size:.92rem}
.card{background:var(--card);border:1px solid var(--line);border-radius:16px;padding:16px;margin-bottom:14px}
label{display:block;color:var(--muted);font-size:.9rem;margin-bottom:12px}
input,textarea{display:block;width:100%;margin-top:6px;background:var(--bg);color:var(--text);border:1px solid var(--line);border-radius:12px;padding:12px;font:inherit}
#dev{font-size:1.3rem;letter-spacing:.08em;text-transform:uppercase;font-family:ui-monospace,monospace}
textarea{height:170px;font-size:.85rem;word-break:break-all}
button,.btn{display:block;width:100%;padding:14px;border:0;border-radius:12px;font:inherit;font-weight:700;color:#fff;background:var(--accent);text-align:center;text-decoration:none;margin-top:10px;cursor:pointer}
.wa{background:var(--ok)}.err{color:var(--bad);margin:0 0 10px}
ul{list-style:none;padding:0;margin:0}li{padding:10px 0;border-top:1px solid var(--line);font-size:.9rem;cursor:pointer}
.aviso{border-color:#6b5a1d;background:#2a2a1c}.aviso p{color:#ffd166;margin:0}
</style></head><body>
<h1>Generador de códigos · Mis Horas</h1>
<p>Solo para vos. Este archivo tiene tu clave secreta: no lo compartas ni lo subas a internet.</p>
<form class="card" id="form">
  <label>Código del celular del comprador<input id="dev" autocomplete="off" autocapitalize="characters" placeholder="7K3Q9-XPAB4" required></label>
  <label>Nombre (para tu registro)<input id="nombre" autocomplete="off" placeholder="Ej: Juan"></label>
  <label>Precio cobrado (opcional)<input id="precio" inputmode="decimal" autocomplete="off" placeholder="Ej: 5000"></label>
  <p class="err" id="err" hidden></p>
  <button type="submit">Generar código de activación</button>
</form>
<div class="card" id="out" hidden>
  <label>Mensaje para mandarle<textarea id="msg" readonly></textarea></label>
  <button type="button" id="copiar">Copiar mensaje</button>
  <a class="btn wa" id="wa" target="_blank" rel="noopener">Mandar por WhatsApp</a>
</div>
<div class="card"><h1 style="font-size:1.05rem">Ventas <span id="cuenta"></span></h1>
  <p id="vacio">Todavía no generaste ningún código.</p><ul id="hist"></ul></div>
<div class="card aviso"><p>Guardá una copia de este archivo en un lugar seguro (por ejemplo, en tu Google Drive privado). Si lo perdés, no vas a poder generar códigos nuevos.</p></div>
<script>window.__CLAVE__=${JSON.stringify(secret)};</script>
<script>${js}</script>
</body></html>`;
fs.writeFileSync('privado/generador-de-codigos.html', html);
console.log('privado/generador-de-codigos.html listo (' + html.length + ' bytes)');
