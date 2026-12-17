package ar.deficitos.app;

import android.net.Uri;
import android.webkit.WebView;
import androidx.webkit.WebViewCompat;
import androidx.webkit.WebViewFeature;
import com.getcapacitor.Logger;
import com.getcapacitor.Plugin;
import com.getcapacitor.WebViewListener;
import com.getcapacitor.annotation.CapacitorPlugin;
import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.Collections;

/**
 * Se carga antes que la página: expone `DosNative` e inyecta assets/dos-native.js al inicio de cada documento,
 * antes que los scripts de la app.
 */
@CapacitorPlugin(name = "DosShell")
public class DosShell extends Plugin {

    private DosNative nativeApi;

    @Override
    public void load() {
        WebView wv = getBridge().getWebView();
        nativeApi = new DosNative(getActivity());
        wv.addJavascriptInterface(nativeApi, "DosNative");
        String js = readAsset("dos-native.js");
        if (js == null) return;
        String origin = Uri.parse(getBridge().getAppUrl()).buildUpon().path(null).fragment(null).clearQuery().build().toString();
        if (WebViewFeature.isFeatureSupported(WebViewFeature.DOCUMENT_START_SCRIPT)) {
            try {
                WebViewCompat.addDocumentStartJavaScript(wv, js, Collections.singleton(origin));
                return;
            } catch (IllegalArgumentException e) {
                Logger.warn("DosShell", "origen inválido para el script de inicio: " + origin);
            }
        }
        // WebView viejo: se inyecta al empezar cada carga (antes de que el usuario pueda tocar nada).
        getBridge().addWebViewListener(
            new WebViewListener() {
                @Override
                public void onPageCommitVisible(WebView view, String url) {
                    view.evaluateJavascript(js, null);
                }
            }
        );
    }

    private String readAsset(String name) {
        try (InputStream in = getContext().getAssets().open(name)) {
            // readAllBytes() recién existe en Android 13: lectura a mano para Android 8+
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            for (int n; (n = in.read(buf)) > 0; ) out.write(buf, 0, n);
            return out.toString(StandardCharsets.UTF_8.name());
        } catch (Exception e) {
            Logger.error("DosShell", "no se pudo leer " + name, e);
            return null;
        }
    }

    @Override
    protected void handleOnDestroy() {
        if (nativeApi != null) nativeApi.shutdown();
        super.handleOnDestroy();
    }
}
