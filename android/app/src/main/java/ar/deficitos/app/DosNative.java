package ar.deficitos.app;

import android.app.Activity;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Intent;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.MediaStore;
import android.speech.tts.TextToSpeech;
import android.util.Base64;
import android.view.WindowManager;
import android.webkit.JavascriptInterface;
import android.widget.Toast;
import androidx.core.content.FileProvider;
import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.util.Locale;

/** Lo que el WebView no trae, expuesto a la página como `window.DosNative` (ver assets/dos-native.js). */
public class DosNative {

    static final String FOLDER = "DEFICIT-OS";

    private final Activity activity;
    private TextToSpeech tts;
    private volatile boolean ttsReady = false;
    private String[] pending;

    DosNative(Activity activity) {
        this.activity = activity;
        tts = new TextToSpeech(activity.getApplicationContext(), (status) -> {
            ttsReady = status == TextToSpeech.SUCCESS;
            String[] p = pending;
            pending = null;
            if (ttsReady && p != null) speak(p[0], p[1], Float.parseFloat(p[2]));
        });
    }

    /** es-AR si está; si no, el idioma pedido, español de EE. UU. o cualquier español. */
    private Locale pickLocale(String lang) {
        Locale[] tries = {
            new Locale("es", "AR"),
            Locale.forLanguageTag(lang == null || lang.isEmpty() ? "es" : lang),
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
        if (tts == null || text == null || text.isEmpty()) return;
        if (!ttsReady) {
            pending = new String[] { text, lang, String.valueOf(rate) };
            return;
        }
        tts.setLanguage(pickLocale(lang));
        tts.setSpeechRate(rate > 0 ? rate : 1f);
        tts.speak(text, TextToSpeech.QUEUE_FLUSH, null, "dos");
    }

    @JavascriptInterface
    public void stopSpeaking() {
        pending = null;
        if (tts != null && ttsReady) tts.stop();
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
        if (tts != null) tts.shutdown();
        tts = null;
    }
}
