using System.Runtime.InteropServices;
using System.Text;

namespace GlacierHUD.Native;

internal static class IOKitNative
{
    public const string IOKitLib = "/System/Library/Frameworks/IOKit.framework/IOKit";
    public const string CoreFoundationLib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    public const uint kCFStringEncodingUTF8 = 0x08000100;
    public const int kCFNumberSInt32Type = 3;
    public const int kCFNumberSInt64Type = 4;
    public const int kCFNumberFloat64Type = 6;

    public const int kIOHIDReportTypeInput = 0;
    public const int kIOHIDReportTypeOutput = 1;
    public const int kIOHIDReportTypeFeature = 2;

    public const uint kIOHIDOptionsTypeNone = 0;

    private static readonly nint _cfHandle = NativeLibrary.Load(CoreFoundationLib);
    public static readonly nint kCFTypeDictionaryKeyCallBacks = NativeLibrary.GetExport(_cfHandle, "kCFTypeDictionaryKeyCallBacks");
    public static readonly nint kCFTypeDictionaryValueCallBacks = NativeLibrary.GetExport(_cfHandle, "kCFTypeDictionaryValueCallBacks");

    // IOKit Service / Registry
    [DllImport(IOKitLib)] public static extern nint IOServiceMatching(string name);
    [DllImport(IOKitLib)] public static extern uint IOServiceGetMatchingService(uint mainPort, nint matching);
    [DllImport(IOKitLib)] public static extern int IOServiceGetMatchingServices(uint mainPort, nint matching, out uint existing);
    [DllImport(IOKitLib)] public static extern uint IOIteratorNext(uint iterator);
    [DllImport(IOKitLib)] public static extern int IOServiceOpen(uint service, uint owningTask, uint type, out uint connect);
    [DllImport(IOKitLib)] public static extern int IOServiceClose(uint connect);
    [DllImport(IOKitLib)] public static extern int IOObjectRelease(uint obj);
    [DllImport(IOKitLib)] public static extern unsafe int IOConnectCallStructMethod(
        uint connection,
        uint selector,
        void* inputStruct,
        nuint inputStructCnt,
        void* outputStruct,
        ref nuint outputStructCnt);
    [DllImport(IOKitLib)] public static extern nint IORegistryEntryCreateCFProperty(uint entry, nint key, nint allocator, uint options);

    // IOKit HID
    [DllImport(IOKitLib)] public static extern nint IOHIDManagerCreate(nint allocator, uint options);
    [DllImport(IOKitLib)] public static extern void IOHIDManagerSetDeviceMatching(nint manager, nint matching);
    [DllImport(IOKitLib)] public static extern int IOHIDManagerOpen(nint manager, uint options);
    [DllImport(IOKitLib)] public static extern int IOHIDManagerClose(nint manager, uint options);
    [DllImport(IOKitLib)] public static extern nint IOHIDManagerCopyDevices(nint manager);
    [DllImport(IOKitLib)] public static extern int IOHIDDeviceOpen(nint device, uint options);
    [DllImport(IOKitLib)] public static extern int IOHIDDeviceClose(nint device, uint options);
    [DllImport(IOKitLib)] public static extern nint IOHIDDeviceGetProperty(nint device, nint key);
    [DllImport(IOKitLib)] public static extern unsafe int IOHIDDeviceSetReport(
        nint device,
        int reportType,
        nint reportID,
        byte* report,
        nint reportLength);

    // CoreFoundation
    [DllImport(CoreFoundationLib)] public static extern void CFRelease(nint cf);
    [DllImport(CoreFoundationLib)] public static extern nint CFRetain(nint cf);
    [DllImport(CoreFoundationLib)] public static extern long CFSetGetCount(nint set);
    [DllImport(CoreFoundationLib)] public static extern void CFSetGetValues(nint set, [Out] nint[] values);
    [DllImport(CoreFoundationLib)] public static extern nint CFStringCreateWithCString(nint alloc, string str, uint encoding);
    [DllImport(CoreFoundationLib)] public static extern bool CFStringGetCString(nint theString, [Out] byte[] buffer, long bufferSize, uint encoding);
    [DllImport(CoreFoundationLib)] public static extern nint CFNumberCreate(nint allocator, int theType, ref int valuePtr);
    [DllImport(CoreFoundationLib)] public static extern bool CFNumberGetValue(nint number, int theType, out int valuePtr);
    [DllImport(CoreFoundationLib)] public static extern bool CFNumberGetValue(nint number, int theType, out long valuePtr);
    [DllImport(CoreFoundationLib)] public static extern bool CFNumberGetValue(nint number, int theType, out double valuePtr);
    [DllImport(CoreFoundationLib)] public static extern nuint CFGetTypeID(nint cf);
    [DllImport(CoreFoundationLib)] public static extern nuint CFNumberGetTypeID();
    [DllImport(CoreFoundationLib)] public static extern nuint CFDictionaryGetTypeID();
    [DllImport(CoreFoundationLib)] public static extern nint CFDictionaryCreateMutable(nint allocator, nint capacity, nint keyCallBacks, nint valueCallBacks);
    [DllImport(CoreFoundationLib)] public static extern void CFDictionarySetValue(nint dict, nint key, nint value);
    [DllImport(CoreFoundationLib)] public static extern nint CFDictionaryGetValue(nint dict, nint key);

    public static nint CreateCFString(string value)
        => CFStringCreateWithCString(0, value, kCFStringEncodingUTF8);

    public static string? ReadCFString(nint cfStr)
    {
        if (cfStr == 0) return null;
        byte[] buf = new byte[512];
        if (!CFStringGetCString(cfStr, buf, buf.Length, kCFStringEncodingUTF8))
            return null;
        int len = Array.IndexOf(buf, (byte)0);
        return Encoding.UTF8.GetString(buf, 0, len >= 0 ? len : buf.Length);
    }

    public static bool TryGetDictLong(nint dict, string key, out long value)
    {
        value = 0;
        if (dict == 0) return false;
        nint cfKey = CreateCFString(key);
        if (cfKey == 0) return false;
        try
        {
            nint val = CFDictionaryGetValue(dict, cfKey);
            if (val == 0 || CFGetTypeID(val) != CFNumberGetTypeID())
                return false;
            return CFNumberGetValue(val, kCFNumberSInt64Type, out value);
        }
        finally
        {
            CFRelease(cfKey);
        }
    }

    public static int GetHidIntProperty(nint device, string key)
    {
        nint cfKey = CreateCFString(key);
        if (cfKey == 0) return 0;
        try
        {
            nint val = IOHIDDeviceGetProperty(device, cfKey);
            if (val == 0) return 0;
            return CFNumberGetValue(val, kCFNumberSInt32Type, out int res) ? res : 0;
        }
        finally
        {
            CFRelease(cfKey);
        }
    }

    public static string GetHidStringProperty(nint device, string key)
    {
        nint cfKey = CreateCFString(key);
        if (cfKey == 0) return "";
        try
        {
            nint val = IOHIDDeviceGetProperty(device, cfKey);
            return ReadCFString(val) ?? "";
        }
        finally
        {
            CFRelease(cfKey);
        }
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct SMCKeyData_vers_t
{
    public byte major, minor, build, reserved;
    public ushort release;
}

[StructLayout(LayoutKind.Sequential)]
internal struct SMCKeyData_pLimitData_t
{
    public ushort version, length;
    public uint cpuPLimit, gpuPLimit, memPLimit;
}

[StructLayout(LayoutKind.Sequential)]
internal struct SMCKeyData_keyInfo_t
{
    public uint dataSize;
    public uint dataType;
    public byte dataAttributes;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SMCKeyData_t
{
    public uint key;
    public SMCKeyData_vers_t vers;
    public SMCKeyData_pLimitData_t pLimitData;
    public SMCKeyData_keyInfo_t keyInfo;
    public byte result;
    public byte status;
    public byte data8;
    public uint data32;
    public fixed byte bytes[32];
}
