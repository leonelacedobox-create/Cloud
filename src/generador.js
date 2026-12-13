import { sign, verify, normalizeDeviceCode, publicKeyOf } from './licencia-core.js';

const SECRET = window.__CLAVE__;
const PUB = publicKeyOf(SECRET);
const HIST = 'misHoras.vendedor.ventas';
const $ = id => document.getElementById(id);

function load() { try { return JSON.parse(localStorage.getItem(HIST)) || []; } catch (e) { return []; } }
function save(v) { try { localStorage.setItem(HIST, JSON.stringify(v)); } catch (e) { /* sin historial */ } }

function mensaje(nombre, code) {
  return (nombre ? '¡Hola ' + nombre + '! ' : '¡Hola! ') + 'Gracias por comprar Mis Horas.\n\n' +
    'Tu código de activación es:\n\n' + code + '\n\n' +
    'Copiá este mensaje entero, abrí la app y tocá "Pegar código". Este código funciona solo en tu celular.';
}

function generar(e) {
  e.preventDefault();
  const dev = normalizeDeviceCode($('dev').value);
  const out = $('out');
  if (!dev) { $('err').textContent = 'El código del celular tiene 10 letras o números, por ejemplo 7K3Q9-XPAB4.'; $('err').hidden = false; out.hidden = true; return; }
  $('err').hidden = true;
  const code = sign(dev, SECRET);
  if (!verify(code, dev, PUB)) { $('err').textContent = 'Error interno al generar el código.'; $('err').hidden = false; return; }
  const nombre = $('nombre').value.trim();
  const msg = mensaje(nombre, code);
  $('msg').value = msg;
  $('wa').href = 'https://wa.me/?text=' + encodeURIComponent(msg);
  out.hidden = false;
  const v = load();
  if (!v.some(x => x.celular === dev)) {
    v.unshift({ fecha: new Date().toISOString().slice(0, 10), nombre, celular: dev, precio: $('precio').value.trim() });
    save(v);
  }
  pintar();
}

async function copiar() {
  try { await navigator.clipboard.writeText($('msg').value); $('copiar').textContent = '¡Copiado!'; }
  catch (e) { $('msg').select(); document.execCommand('copy'); $('copiar').textContent = '¡Copiado!'; }
  setTimeout(() => { $('copiar').textContent = 'Copiar mensaje'; }, 2000);
}

function pintar() {
  const v = load();
  const ul = $('hist');
  ul.textContent = '';
  $('cuenta').textContent = v.length ? '(' + v.length + ')' : '';
  for (const x of v) {
    const li = document.createElement('li');
    li.textContent = x.fecha + ' · ' + (x.nombre || 'sin nombre') + ' · ' + x.celular + (x.precio ? ' · $' + x.precio : '');
    li.onclick = () => { $('dev').value = x.celular; $('nombre').value = x.nombre || ''; };
    ul.appendChild(li);
  }
  $('vacio').hidden = v.length > 0;
}

$('form').onsubmit = generar;
$('copiar').onclick = copiar;
pintar();
