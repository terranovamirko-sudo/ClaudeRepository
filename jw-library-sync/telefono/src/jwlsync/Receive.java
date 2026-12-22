package jwlsync;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.widget.Toast;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;

/** The share target: stores a backup of JW Library where the PC can read it. */
public class Receive extends Activity {
    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        final Uri uri = getIntent().getParcelableExtra(Intent.EXTRA_STREAM);
        // On the hidden display nobody is there to read a message
        final boolean visible = getWindowManager().getDefaultDisplay().getDisplayId() == 0;
        new Thread() { @Override public void run() {
            final String result = store(uri);
            runOnUiThread(new Runnable() { @Override public void run() {
                if (visible) Toast.makeText(Receive.this, result, Toast.LENGTH_LONG).show();
                finish();
            } });
        } }.start();
    }

    private String store(Uri uri) {
        File folder = getExternalFilesDir(null), part = new File(folder, "ricevuto.tmp");
        try {
            if (uri == null) throw new IOException("no file");
            try (InputStream in = getContentResolver().openInputStream(uri); OutputStream out = new FileOutputStream(part)) {
                byte[] b = new byte[1 << 16];
                for (int n; (n = in.read(b)) > 0; ) out.write(b, 0, n);
            }
            if (!part.renameTo(new File(folder, "ricevuto.jwlibrary"))) throw new IOException("rename");
            return "Ricevuto: continua il PC, se è collegato.";
        } catch (IOException | RuntimeException e) {
            return "Il file non è stato ricevuto. Riprova.";
        }
    }
}
