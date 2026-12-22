package android.companion.virtual;
public final class VirtualDeviceManager {
    public VirtualDeviceManager(IVirtualDeviceManager service, android.content.Context context) {}
    public VirtualDevice createVirtualDevice(int associationId, VirtualDeviceParams params) { return null; }
    public static class VirtualDevice {
        public android.hardware.display.VirtualDisplay createVirtualDisplay(android.hardware.display.VirtualDisplayConfig config, java.util.concurrent.Executor executor, android.hardware.display.VirtualDisplay.Callback callback) { return null; }
        public void close() {}
    }
}
