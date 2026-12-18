package ar.deficitos.app;

import android.app.Activity;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Context;
import android.content.Intent;
import android.media.AudioAttributes;
import android.media.AudioFocusRequest;
import android.media.AudioManager;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.os.Handler;
import android.os.Looper;
import android.provider.MediaStore;
import android.speech.tts.TextToSpeech;
import android.speech.tts.UtteranceProgressListener;
import android.speech.tts.Voice;
import android.util.Base64;
import android.view.WindowManager;
import android.webkit.JavascriptInterface;
import android.widget.Toast;
import androidx.core.content.FileProvider;
import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.util.Locale;
import java.util.concurrent.atomic.AtomicInteger;
import org.json.JSONArray;
import org.json.JSONObject;

/** Lo que el WebView no trae, expuesto a la página como `window.DosNative` (ver assets/dos-native.js). */
public class DosNative {

    static final String FOLDER = "DEFICIT-OS";

    /**
     * La voz sale como guía de navegación (C2 0.0.106): mientras habla pide el foco de audio «transitorio, se puede
     * bajar» y Android baja la música de otra app (Spotify, YouTube Music…) sin pausarla; al terminar la devuelve.
     */
    private static final AudioAttributes SPEECH = new AudioAttributes.Builder()
        .setUsage(AudioAttributes.USAGE_ASSISTANCE_NAVIGATION_GUIDANCE)
        .setContentType(AudioAttributes.CONTENT_TYPE_SPEECH)
        .build();

    private final Activity activity;
    private TextToSpeech tts;
    private volatile boolean ttsReady = false;
    private String[] pending;

    private final AudioManager audio;
    private final AudioFocusRequest duckFocus = new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT_MAY_DUCK)
        .setAudioAttributes(SPEECH)
        .build();
    private final Handler main = new Handler(Looper.getMainLooper());
    private final DuckGate gate = new DuckGate(
        new DuckGate.Main() {
            @Override
            public void post(Runnable r) {
                main.post(r);
            }

            @Override
            public void postDelayed(Runnable r, long ms) {
                main.postDelayed(r, ms);
            }

            @Override
            public void remove(Runnable r) {
                main.removeCallbacks(r);
            }
        },
        this::duck,
        this::releaseFocus
    );
    private final AtomicInteger seq = new AtomicInteger();

    DosNative(Activity activity) {
        this.activity = activity;
        audio = (AudioManager) activity.getApplicationContext().getSystemService(Context.AUDIO_SERVICE);
        tts = new TextToSpeech(activity.getApplicationContext(), (status) -> {
            ttsReady = status == TextToSpeech.SUCCESS;
            TextToSpeech t = tts;
            if (ttsReady && t != null) {
                t.setAudioAttributes(SPEECH);
                t.setOnUtteranceProgressListener(new Progress());
            }
            String[] p = pending;
            pending = null;
            if (ttsReady && p != null) speakWith(p[0], p[1], Float.parseFloat(p[2]), Float.parseFloat(p[3]), Float.parseFloat(p[4]), p[5]);
        });
    }

    /** El idioma pedido si está; si no, rioplatense, español de EE. UU. o cualquier español. */
    private Locale pickLocale(String lang) {
        Locale[] tries = {
            Locale.forLanguageTag(lang == null || lang.isEmpty() ? "es-AR" : lang),
            new Locale("es", "AR"),
            new Locale("es", "US"),
            new Locale("es")
        };
        for (Locale l : tries) {
            if (tts.isLanguageAvailable(l) >= TextToSpeech.LANG_AVAILABLE) return l;
        }
        return Locale.getDefault();
    }

    @JavascriptInterface
    public void speak(String text, String lang, float rate) {
        speakWith(text, lang, rate, 1f, 1f, "");
    }

    /** Con voz concreta (nombre de `voices()`, vacío = la del idioma), tono y volumen (0–1). */
    @JavascriptInterface
    public void speakWith(String text, String lang, float rate, float pitch, float volume, String voiceName) {
        if (tts == null || text == null || text.isEmpty()) return;
        if (!ttsReady) {
            pending = new String[] { text, lang, String.valueOf(rate), String.valueOf(pitch), String.valueOf(volume), voiceName == null ? "" : voiceName };
            return;
        }
        tts.setLanguage(pickLocale(lang));
        Voice chosen = findVoice(voiceName);
        if (chosen != null) tts.setVoice(chosen);
        tts.setSpeechRate(rate > 0 ? rate : 1f);
        tts.setPitch(pitch > 0 ? pitch : 1f);
        Bundle params = new Bundle();
        params.putFloat(TextToSpeech.Engine.KEY_PARAM_VOLUME, Math.max(0f, Math.min(1f, volume > 0 ? volume : 1f)));
        String id = "dos" + seq.incrementAndGet();
        gate.hold(id, DuckGate.safetyMs(text.length(), rate));
        if (tts.speak(text, TextToSpeech.QUEUE_FLUSH, params, id) != TextToSpeech.SUCCESS) gate.finished(id);
    }

    private void duck() {
        try {
            if (audio != null) audio.requestAudioFocus(duckFocus);
        } catch (Exception e) {
            /* sin foco (llamada en curso, o la app en segundo plano en Android 15+): la voz suena igual, encima */
        }
    }

    private void releaseFocus() {
        try {
            if (audio != null) audio.abandonAudioFocusRequest(duckFocus);
        } catch (Exception e) {
            /* no lo tenía */
        }
    }

    private final class Progress extends UtteranceProgressListener {
        @Override
        public void onStart(String id) {}

        @Override
        public void onDone(String id) {
            gate.finished(id);
        }

        @Override
        @Deprecated
        public void onError(String id) {
            gate.finished(id);
        }

        @Override
        public void onError(String id, int code) {
            gate.finished(id);
        }

        @Override
        public void onStop(String id, boolean interrupted) {
            gate.finished(id);
        }
    }

    private Voice findVoice(String name) {
        if (name == null || name.isEmpty() || tts == null) return null;
        try {
            for (Voice v : tts.getVoices()) if (name.equals(v.getName())) return v;
        } catch (Exception e) {
            /* motor sin lista de voces */
        }
        return null;
    }

    /** Voces en español del motor del teléfono, como JSON: [{name, lang, local}]. */
    @JavascriptInterface
    public String voices() {
        JSONArray out = new JSONArray();
        if (tts == null || !ttsReady) return out.toString();
        try {
            for (Voice v : tts.getVoices()) {
                Locale l = v.getLocale();
                if (l == null || !"es".equals(l.getLanguage())) continue;
                if (v.getFeatures() != null && v.getFeatures().contains(TextToSpeech.Engine.KEY_FEATURE_NOT_INSTALLED)) continue;
                JSONObject o = new JSONObject();
                o.put("name", v.getName());
                o.put("lang", l.toLanguageTag());
                o.put("local", !v.isNetworkConnectionRequired());
                out.put(o);
            }
        } catch (Exception e) {
            /* sin lista: queda vacía */
        }
        return out.toString();
    }

    @JavascriptInterface
    public void stopSpeaking() {
        pending = null;
        if (tts != null && ttsReady) tts.stop();
        gate.stopped();
    }

    @JavascriptInterface
    public void keepScreenOn(boolean on) {
        activity.runOnUiThread(() -> {
            if (on) activity.getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
            else activity.getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        });
    }

    private void toast(String msg) {
        activity.runOnUiThread(() -> Toast.makeText(activity, msg, Toast.LENGTH_LONG).show());
    }

    /** Guarda en Descargas/DEFICIT-OS (Android 10+). En Android 8–9 abre la hoja para compartir. */
    @JavascriptInterface
    public boolean saveFile(String base64, String name, String mime) {
        if (base64 == null || base64.isEmpty()) {
            toast("No se pudo guardar " + name);
            return false;
        }
        String type = mime == null || mime.isEmpty() ? "application/octet-stream" : mime;
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) return shareFile(base64, name, type, name);
        try {
            byte[] bytes = Base64.decode(base64, Base64.DEFAULT);
            ContentResolver r = activity.getContentResolver();
            ContentValues v = new ContentValues();
            v.put(MediaStore.Downloads.DISPLAY_NAME, name);
            v.put(MediaStore.Downloads.MIME_TYPE, type);
            v.put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS + "/" + FOLDER);
            Uri uri = r.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, v);
            if (uri == null) throw new IllegalStateException("sin destino");
            try (OutputStream os = r.openOutputStream(uri)) {
                if (os == null) throw new IllegalStateException("sin destino");
                os.write(bytes);
            }
            toast("Guardado en Descargas/" + FOLDER + ": " + name);
            return true;
        } catch (Exception e) {
            toast("No se pudo guardar " + name);
            return false;
        }
    }

    /** Hoja para compartir de Android con el archivo (WhatsApp, Drive, Instagram…). */
    @JavascriptInterface
    public boolean shareFile(String base64, String name, String mime, String title) {
        try {
            byte[] bytes = Base64.decode(base64, Base64.DEFAULT);
            File dir = new File(activity.getCacheDir(), "compartir");
            if (!dir.exists() && !dir.mkdirs()) throw new IllegalStateException("sin carpeta");
            File f = new File(dir, name.replaceAll("[\\\\/:*?\"<>|]", "_"));
            try (FileOutputStream os = new FileOutputStream(f)) {
                os.write(bytes);
            }
            Uri uri = FileProvider.getUriForFile(activity, activity.getPackageName() + ".fileprovider", f);
            Intent send = new Intent(Intent.ACTION_SEND)
                .setType(mime == null || mime.isEmpty() ? "application/octet-stream" : mime)
                .putExtra(Intent.EXTRA_STREAM, uri)
                .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            Intent chooser = Intent.createChooser(send, title == null || title.isEmpty() ? name : title);
            activity.runOnUiThread(() -> activity.startActivity(chooser));
            return true;
        } catch (Exception e) {
            return false;
        }
    }

    void shutdown() {
        gate.close();
        if (tts != null) tts.shutdown();
        tts = null;
    }
}
