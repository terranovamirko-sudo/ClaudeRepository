package android.view;
public interface IWindowManager {
    boolean isKeyguardLocked() throws android.os.RemoteException;
    abstract class Stub { public static IWindowManager asInterface(android.os.IBinder binder) { return null; } }
}
