using System.Runtime.InteropServices;

namespace GlacierHUD.Native;

internal static class ObjCRuntime
{
    public const string ObjCLib = "/usr/lib/libobjc.A.dylib";
    public const string FoundationLib = "/System/Library/Frameworks/Foundation.framework/Foundation";
    public const string AppKitLib = "/System/Library/Frameworks/AppKit.framework/AppKit";

    private static bool _frameworksLoaded;
    private static nint _foundationHandle;

    public static void EnsureFrameworksLoaded()
    {
        if (_frameworksLoaded) return;
        _foundationHandle = NativeLibrary.Load(FoundationLib);
        NativeLibrary.Load(AppKitLib);
        _frameworksLoaded = true;
    }

    public static nint GetNSRunLoopCommonModes()
    {
        EnsureFrameworksLoaded();
        nint sym = NativeLibrary.GetExport(_foundationHandle, "NSRunLoopCommonModes");
        return Marshal.ReadIntPtr(sym);
    }

    [DllImport(ObjCLib)] public static extern nint objc_getClass(string name);
    [DllImport(ObjCLib)] public static extern nint sel_registerName(string name);
    [DllImport(ObjCLib)] public static extern nint objc_allocateClassPair(nint superclass, string name, nuint extraBytes);
    [DllImport(ObjCLib)] public static extern void objc_registerClassPair(nint cls);
    [DllImport(ObjCLib)] public static extern bool class_addMethod(nint cls, nint name, nint imp, string types);

    // Typed objc_msgSend overloads (safe across both x86_64 and arm64 ABIs)
    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern nint Send(nint receiver, nint selector);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern void SendVoid(nint receiver, nint selector);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern nint SendPtr(nint receiver, nint selector, nint arg1);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern void SendVoidPtr(nint receiver, nint selector, nint arg1);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern void SendVoidPtrPtr(nint receiver, nint selector, nint arg1, nint arg2);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern nint SendPtrPtr(nint receiver, nint selector, nint arg1, nint arg2);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern nint SendPtrPtrPtr(nint receiver, nint selector, nint arg1, nint arg2, nint arg3);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern nint SendDouble(nint receiver, nint selector, double arg1);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern void SendVoidLong(nint receiver, nint selector, nint arg1);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern void SendVoidBool(nint receiver, nint selector, [MarshalAs(UnmanagedType.I1)] bool arg1);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern nint SendUtf8(nint receiver, nint selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string arg1);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend")]
    public static extern nint SendTimer(
        nint receiver,
        nint selector,
        double timeInterval,
        nint target,
        nint actionSelector,
        nint userInfo,
        [MarshalAs(UnmanagedType.I1)] bool repeats);

    public static nint CreateNSString(string text)
    {
        EnsureFrameworksLoaded();
        nint cls = objc_getClass("NSString");
        nint sel = sel_registerName("stringWithUTF8String:");
        return SendUtf8(cls, sel, text);
    }

    public static nint AllocInit(string className)
    {
        EnsureFrameworksLoaded();
        nint cls = objc_getClass(className);
        nint obj = Send(cls, sel_registerName("alloc"));
        return Send(obj, sel_registerName("init"));
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void ObjCActionCallback(nint self, nint cmd, nint sender);
}
