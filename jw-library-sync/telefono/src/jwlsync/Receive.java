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
import java.util.zip.ZipFile;

/** The share target: stores a backup of JW Library where the PC can read it. */
public class Receive extends Activity {
    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        final Uri uri = getIntent().getParcelableExtra(Intent.EXTRA_STREAM);
        final boolean byHand = !Driver.DISPLAY.equals(getWindowManager().getDefaultDisplay().getName()); // otherwise the driver is at work
        new Thread() { @Override public void run() {
            final boolean good = store(uri, byHand ? "condiviso" : "ricevuto");
            runOnUiThread(new Runnable() { @Override public void run() {
                if (byHand) Toast.makeText(Receive.this, good ? "Ricevuto: ora continua il PC. Lascia chiusa JW Library." : "Questo non è un backup di JW Library.", Toast.LENGTH_LONG).show();
                // Away from JW Library: what is written there from now on is not in this backup
                if (byHand && good) startActivity(new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME).setFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
                finish();
            } });
        } }.start();
    }

    private boolean store(Uri uri, String name) {
        File folder = getExternalFilesDir(null), part = new File(folder, name + ".tmp");
        try {
            try (InputStream in = getContentResolver().openInputStream(uri); OutputStream out = new FileOutputStream(part)) {
                byte[] b = new byte[1 << 16];
                for (int n; (n = in.read(b)) > 0; ) out.write(b, 0, n);
            }
            try (ZipFile zip = new ZipFile(part)) { if (zip.getEntry("userData.db") == null) return false; }
            return part.renameTo(new File(folder, name + ".jwlibrary"));
        } catch (IOException | RuntimeException e) {
            return false;
        } finally {
            part.delete();
        }
    }
}
