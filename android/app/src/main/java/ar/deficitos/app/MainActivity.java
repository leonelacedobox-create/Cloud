package ar.deficitos.app;

import android.os.Bundle;
import android.webkit.WebView;
import androidx.activity.EdgeToEdge;
import androidx.activity.OnBackPressedCallback;
import com.getcapacitor.BridgeActivity;

public class MainActivity extends BridgeActivity {

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        registerPlugin(DosShell.class);
        super.onCreate(savedInstanceState);
        EdgeToEdge.enable(this);

        // Atrás: la app abre sus hojas con history.pushState (useBackClose), así que retroceder en el WebView las
        // cierra. Sin nada que cerrar, la app va al fondo en vez de cerrarse: una carrera en curso no se corta.
        getOnBackPressedDispatcher().addCallback(
            this,
            new OnBackPressedCallback(true) {
                @Override
                public void handleOnBackPressed() {
                    WebView wv = getBridge() != null ? getBridge().getWebView() : null;
                    if (wv != null && wv.canGoBack()) wv.goBack();
                    else moveTaskToBack(true);
                }
            }
        );
    }
}
