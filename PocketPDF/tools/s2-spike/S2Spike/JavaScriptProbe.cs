using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
namespace S2Spike;

/// <summary>
/// Gives PDFium every opportunity to run the fixture's scripts and counts calls into the host's JavaScript callbacks.
/// The viewer must never do this. Limit: no V8 build is available here as a positive control.
/// </summary>
internal static unsafe class JavaScriptProbe
{
    private const int JsPlatformOffset = 128;   // checked against pypdfium2's generated bindings (FPDF_FORMFILLINFO)
    private static int _calls;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static nint NoOp() => 0;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int Alert(nint self, nint message, nint title, int type, int icon) { _calls++; return 0; }

    public static void Run(string fixturePath)
    {
        Report.Section("JavaScript");
        using var d = PdfDocument.Open(File.ReadAllBytes(fixturePath));
        var scripts = Native.FPDFDoc_GetJavaScriptActionCount(d.Handle);
        var raw = File.ReadAllText(fixturePath, System.Text.Encoding.Latin1);
        Report.Check("fixture really contains scripts", scripts >= 1 && raw.Contains("open action ran") && raw.Contains("/OpenAction"), $"document-level scripts seen by PDFium: {scripts}");

        // FPDF_FORMFILLINFO (version 1) and IPDF_JSPLATFORM, zeroed, with only the fields set that matter.
        var platform = (byte*)NativeMemory.AllocZeroed(256);
        var info = (byte*)NativeMemory.AllocZeroed(512);
        *(int*)platform = 3;
        *(nint*)(platform + 8) = (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, int, int, int>)&Alert;
        *(int*)info = 1;
        // Every callback slot before m_pJsPlatform gets a do-nothing function, so PDFium cannot jump to null.
        for (var offset = 8; offset < JsPlatformOffset; offset += nint.Size)
            *(nint*)(info + offset) = (nint)(delegate* unmanaged[Cdecl]<nint>)&NoOp;
        *(nint*)(info + JsPlatformOffset) = (nint)platform;
        var form = Native.FPDFDOC_InitFormFillEnvironment(d.Handle, (nint)info);
        Report.Check("form environment with a JavaScript platform was created", form != 0);
        if (form != 0)
        {
            Native.FORM_DoDocumentJSAction(form);
            Native.FORM_DoDocumentOpenAction(form);
            d.WithPage(0, page => { Native.FORM_OnAfterLoadPage(page, form); Native.FORM_DoPageAAction(page, form, 0); Native.FORM_OnBeforeClosePage(page, form); return 0; });
            Native.FPDFDOC_ExitFormFillEnvironment(form);
        }
        Report.Check("no JavaScript callback was invoked", _calls == 0, $"app.alert calls: {_calls}");
        NativeMemory.Free(info); NativeMemory.Free(platform);
    }
}
