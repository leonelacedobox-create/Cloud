/*
 * Puente de la app Android (lo inyecta DosShell.java antes que cualquier script de la página).
 * El WebView no trae voz, Wake Lock, Web Share ni descargas de blobs: acá se cubren con `DosNative`
 * (TextToSpeech, FLAG_KEEP_SCREEN_ON, hoja para compartir de Android y la carpeta Descargas).
 * La app web no cambia: usa las mismas APIs que en el navegador.
 */
(function () {
  var N = window.DosNative;
  if (!N || window.__dosNative) return;
  window.__dosNative = true;

  function def(obj, key, value) {
    try {
      Object.defineProperty(obj, key, { value: value, configurable: true, writable: true });
    } catch (e) {
      /* sin reemplazo: queda la del WebView */
    }
  }

  function toBase64(blob) {
    return new Promise(function (ok, ko) {
      var r = new FileReader();
      r.onload = function () {
        var s = String(r.result);
        ok(s.slice(s.indexOf(',') + 1));
      };
      r.onerror = function () {
        ko(r.error);
      };
      r.readAsDataURL(blob);
    });
  }

  // ── Voz: TextToSpeech de Android ───────────────────────────────────────────
  function Utterance(text) {
    this.text = text == null ? '' : String(text);
    this.lang = '';
    this.voice = null;
    this.rate = 1;
    this.pitch = 1;
    this.volume = 1;
  }
  var synth = {
    speaking: false,
    pending: false,
    paused: false,
    onvoiceschanged: null,
    speak: function (u) {
      var lang = (u && (u.lang || (u.voice && u.voice.lang))) || 'es-AR';
      N.speak(String((u && u.text) || ''), lang, Number(u && u.rate) || 1);
    },
    cancel: function () {
      N.stopSpeaking();
    },
    pause: function () {},
    resume: function () {},
    getVoices: function () {
      return [];
    },
    addEventListener: function () {},
    removeEventListener: function () {},
  };
  def(window, 'speechSynthesis', synth);
  def(window, 'SpeechSynthesisUtterance', Utterance);

  // ── Pantalla encendida: FLAG_KEEP_SCREEN_ON ────────────────────────────────
  var locks = [];
  function Sentinel() {
    this.type = 'screen';
    this.released = false;
    this.onrelease = null;
    this._l = [];
  }
  Sentinel.prototype.addEventListener = function (t, fn) {
    if (t === 'release') this._l.push(fn);
  };
  Sentinel.prototype.removeEventListener = function (t, fn) {
    this._l = this._l.filter(function (x) {
      return x !== fn;
    });
  };
  Sentinel.prototype.release = function () {
    if (this.released) return Promise.resolve();
    this.released = true;
    var self = this;
    locks = locks.filter(function (s) {
      return s !== self;
    });
    if (!locks.length) N.keepScreenOn(false);
    var ev = { type: 'release', target: this };
    this._l.forEach(function (fn) {
      fn(ev);
    });
    if (typeof this.onrelease === 'function') this.onrelease(ev);
    return Promise.resolve();
  };
  def(navigator, 'wakeLock', {
    request: function () {
      if (document.visibilityState !== 'visible') return Promise.reject(new DOMException('La app no está visible', 'NotAllowedError'));
      var s = new Sentinel();
      locks.push(s);
      N.keepScreenOn(true);
      return Promise.resolve(s);
    },
  });
  // Como en el navegador: al ocultarse se suelta y la app lo vuelve a pedir al volver.
  document.addEventListener('visibilitychange', function () {
    if (document.visibilityState === 'hidden') locks.slice().forEach(function (s) {
      s.release();
    });
  });

  // ── Compartir: hoja de Android ─────────────────────────────────────────────
  def(navigator, 'canShare', function (d) {
    return !!(d && d.files && d.files.length === 1);
  });
  def(navigator, 'share', function (d) {
    var f = d && d.files && d.files[0];
    if (!f) return Promise.reject(new TypeError('Sólo se comparten archivos'));
    return toBase64(f).then(function (b64) {
      if (!N.shareFile(b64, f.name || 'archivo', f.type || 'application/octet-stream', (d && d.title) || '')) throw new Error('No se pudo compartir');
    });
  });

  // ── Descargas: <a download href="blob:…"> → carpeta Descargas ───────────────
  window.addEventListener(
    'click',
    function (e) {
      var a = e.target && e.target.closest ? e.target.closest('a[download]') : null;
      if (!a || String(a.href).indexOf('blob:') !== 0) return;
      e.preventDefault();
      var name = a.getAttribute('download') || 'archivo';
      fetch(a.href)
        .then(function (r) {
          return r.blob();
        })
        .then(function (b) {
          return toBase64(b).then(function (b64) {
            N.saveFile(b64, name, b.type || 'application/octet-stream');
          });
        })
        .catch(function () {
          N.saveFile('', name, '');
        });
    },
    true,
  );
})();
