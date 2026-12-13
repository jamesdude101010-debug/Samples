using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
namespace S2Spike;

/// <summary>
/// Security test. Each trigger's script can only set its own marker field; its /Next named action is reported
/// back to the host and proves that the trigger reached the action carrying the script.
/// The form environment exists only to attack the build. The product must not create one.
/// </summary>
internal static unsafe class JavaScriptMatrix
{
    // The conclusions apply to these two files only.
    private static readonly Dictionary<string, string> Audited = new()
    {
        ["42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29"] = "Windows pdfium.dll",
        ["c76dc0f7839644bfa7c3e3107a6068df714e339c861bb7d4519907b821d427f9"] = "Linux libpdfium.so",
    };
    private static readonly string[] Keys = ["Names", "Open", "WC", "WS", "DS", "WP", "DP", "PageO", "PageC", "E", "X", "D", "U", "Fo", "Bl", "K", "V", "F", "C", "A"];
    // Triggers with an independent delivery signal. The rest are listed with the reason they have none.
    private static readonly string[] Signalled = ["Open", "WC", "WS", "DS", "WP", "DP", "PageO", "PageC", "E", "X", "D", "U", "Fo", "Bl", "A"];
    private static readonly string[] PlatformSlots = ["app_alert", "app_beep", "app_response", "Doc_getFilePath", "Doc_mail", "Doc_print", "Doc_submitForm", "Doc_gotoPage", "Field_browse"];

    private static readonly List<string> Named = [];
    private static readonly List<string> Uris = [];
    private static readonly int[] PlatformCalls = new int[9];

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static nint NoOp() => 0;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static void NamedAction(nint self, nint name) => Named.Add(Marshal.PtrToStringUTF8(name) ?? "");
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static void UriAction(nint self, nint uri) => Uris.Add(Marshal.PtrToStringUTF8(uri) ?? "");
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int P0() { PlatformCalls[0]++; return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int P1() { PlatformCalls[1]++; return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int P2() { PlatformCalls[2]++; return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int P3() { PlatformCalls[3]++; return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int P4() { PlatformCalls[4]++; return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int P5() { PlatformCalls[5]++; return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int P6() { PlatformCalls[6]++; return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int P7() { PlatformCalls[7]++; return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int P8() { PlatformCalls[8]++; return 0; }

    public static void Run(string fixture)
    {
        Report.Section("Security: audited binary");
        var library = File.ReadAllBytes(Native.LibraryPath);
        var hash = Convert.ToHexStringLower(SHA256.HashData(library));
        Report.Check("library is one of the two audited files", Audited.TryGetValue(hash, out var which), which ?? hash);
        var handle = NativeLibrary.Load(Native.LibraryPath);
        foreach (var export in new[] { "FPDF_GetRecommendedV8Flags", "FPDF_GetArrayBufferAllocatorSharedInstance" })
            Report.Check($"V8-only export {export} is absent", !NativeLibrary.TryGetExport(handle, export, out _));
        Report.Check("control: an always-present export is found the same way", NativeLibrary.TryGetExport(handle, "FPDF_LoadDocument", out _));
        // The no-V8 engine's own message. wchar_t is UTF-16 on Windows and UTF-32 elsewhere.
        var message = (OperatingSystem.IsWindows() ? Encoding.Unicode : Encoding.UTF32).GetBytes("JavaScript support not present");
        Report.Check("the stub engine's message is compiled into the library", library.AsSpan().IndexOf(message) >= 0);

        var bytes = File.ReadAllBytes(fixture);
        Report.Section("Security: JavaScript trigger matrix");
        Report.Try("A. no form environment (recommended): open, render with annotations, extract text; all markers unchanged", () =>
        {
            using var d = PdfDocument.Open(bytes);
            d.Render(0, 1.0); d.Text(0);
            // A reader environment is created only afterwards, without a JavaScript platform, to read the values.
            var markers = InForm(d, jsPlatform: false, (form, page) => ReadFields(form, page));
            return Unchanged(markers);
        });
        Report.Line("      B. form environment, m_pJsPlatform = NULL");
        Drive(bytes, jsPlatform: false);
        Report.Line("      C. hostile setup: form environment WITH a JavaScript platform");
        Drive(bytes, jsPlatform: true);
    }

    private static (bool, string) Unchanged(Dictionary<string, string> fields)
    {
        var markers = Keys.Where(k => fields.GetValueOrDefault("m_" + k) == "UNCHANGED").Count();
        var changed = Keys.Where(k => fields.GetValueOrDefault("m_" + k) != "UNCHANGED").ToList();
        return (markers == Keys.Length, $"{markers}/{Keys.Length} unchanged{(changed.Count > 0 ? "; changed or missing: " + string.Join(",", changed) : "")}");
    }

    private static void Drive(byte[] bytes, bool jsPlatform)
    {
        Named.Clear(); Uris.Clear(); Array.Clear(PlatformCalls);
        var tag = jsPlatform ? "C" : "B";
        using var d = PdfDocument.Open(bytes);
        var fields = InForm(d, jsPlatform, (form, page) =>
        {
            Native.FORM_DoDocumentJSAction(form);
            Native.FORM_DoDocumentOpenAction(form);
            Native.FORM_DoPageAAction(page, form, 0);
            void Move(double x, double y) => Native.FORM_OnMouseMove(form, page, 0, x, y);
            void Click(double x, double y) { Native.FORM_OnLButtonDown(form, page, 0, x, y); Native.FORM_OnLButtonUp(form, page, 0, x, y); }
            Move(5, 5); Move(150, 715); Move(5, 5); Move(150, 715);   // enter, exit, enter the probe field
            Click(150, 715);                                           // mouse down/up and focus
            Native.FORM_OnChar(form, page, 'a', 0); Native.FORM_OnChar(form, page, 'b', 0);
            Native.FORM_ForceToKillFocus(form);                        // blur and commit: validate, calculate, format
            Move(100, 595); Click(100, 595);                           // push button
            Native.FORM_ForceToKillFocus(form);
            foreach (var type in new[] { 0x10, 0x11, 0x12, 0x13, 0x14 }) Native.FORM_DoDocumentAAction(form, type);
            Native.FORM_DoPageAAction(page, form, 1);
            return ReadFields(form, page);
        });

        var (ok, detail) = Unchanged(fields);
        Report.Check($"{tag}. no script changed any marker", ok, detail);
        // Proves that marker reading can see a change, and that mouse and keyboard events really reached the field.
        Report.Check($"{tag}. control: typed text appears in the probe field", fields.GetValueOrDefault("probe") == "ab", $"probe='{fields.GetValueOrDefault("probe")}'");
        var delivered = Keys.Where(k => Named.Contains("D_" + k)).ToList();
        var missing = Signalled.Except(delivered).ToList();
        Report.Check($"{tag}. control: {Signalled.Length} triggers reached their script-carrying action", missing.Count == 0,
            $"delivered: {string.Join(",", delivered)}{(missing.Count > 0 ? "; MISSING: " + string.Join(",", missing) : "")}");
        Report.Info($"{tag}. no separate delivery signal: {string.Join(",", Keys.Except(delivered))}");
        Report.Check($"{tag}. control: non-script URI action is only handed to the host", Uris.SequenceEqual(["https://example.invalid/uri"]), $"host URI callbacks: {Uris.Count}");
        if (jsPlatform)
        {
            var used = Enumerable.Range(0, 9).Where(i => PlatformCalls[i] > 0).Select(i => $"{PlatformSlots[i]}={PlatformCalls[i]}").ToList();
            // Doc_submitForm and Doc_getFilePath come from the NON-script SubmitForm action.
            var unexpected = Enumerable.Range(0, 9).Where(i => PlatformCalls[i] > 0 && i is not (3 or 6)).ToList();
            Report.Check("C. no script-only platform callback ran", unexpected.Count == 0, used.Count > 0 ? "calls: " + string.Join(", ", used) : "no platform calls");
            Report.Check("C. a non-script SubmitForm action DOES reach the host when a platform is installed", PlatformCalls[6] == 1, $"Doc_submitForm calls: {PlatformCalls[6]}");
        }
        else Report.Check("B. with no platform there is no route for SubmitForm", PlatformCalls.All(c => c == 0), "platform not installed");
    }

    private static T InForm<T>(PdfDocument d, bool jsPlatform, Func<nint, nint, T> body)
    {
        var platform = (byte*)NativeMemory.AllocZeroed(256);
        var info = (byte*)NativeMemory.AllocZeroed(512);
        try
        {
            *(int*)platform = 3;
            nint[] slots = [(nint)(delegate* unmanaged[Cdecl]<int>)&P0, (nint)(delegate* unmanaged[Cdecl]<int>)&P1, (nint)(delegate* unmanaged[Cdecl]<int>)&P2,
                (nint)(delegate* unmanaged[Cdecl]<int>)&P3, (nint)(delegate* unmanaged[Cdecl]<int>)&P4, (nint)(delegate* unmanaged[Cdecl]<int>)&P5,
                (nint)(delegate* unmanaged[Cdecl]<int>)&P6, (nint)(delegate* unmanaged[Cdecl]<int>)&P7, (nint)(delegate* unmanaged[Cdecl]<int>)&P8];
            for (var i = 0; i < slots.Length; i++) *(nint*)(platform + 8 + i * nint.Size) = slots[i];
            *(int*)info = 1;
            // Offsets checked against pypdfium2's generated bindings: callbacks at 8..120, m_pJsPlatform at 128.
            for (var offset = 8; offset < 128; offset += nint.Size) *(nint*)(info + offset) = (nint)(delegate* unmanaged[Cdecl]<nint>)&NoOp;
            *(nint*)(info + 96) = (nint)(delegate* unmanaged[Cdecl]<nint, nint, void>)&NamedAction;
            *(nint*)(info + 112) = (nint)(delegate* unmanaged[Cdecl]<nint, nint, void>)&UriAction;
            *(nint*)(info + 128) = jsPlatform ? (nint)platform : 0;
            var form = Native.FPDFDOC_InitFormFillEnvironment(d.Handle, (nint)info);
            if (form == 0) throw new InvalidOperationException("form environment not created");
            try
            {
                return d.WithPage(0, page =>
                {
                    Native.FORM_OnAfterLoadPage(page, form);
                    try { return body(form, page); }
                    finally { Native.FORM_OnBeforeClosePage(page, form); }
                });
            }
            finally { Native.FPDFDOC_ExitFormFillEnvironment(form); }
        }
        finally { NativeMemory.Free(info); NativeMemory.Free(platform); }
    }

    private static Dictionary<string, string> ReadFields(nint form, nint page)
    {
        var result = new Dictionary<string, string>();
        for (var i = 0; i < Native.FPDFPage_GetAnnotCount(page); i++)
        {
            var annot = Native.FPDFPage_GetAnnot(page, i);
            if (annot == 0) continue;
            try
            {
                var name = PdfDocument.ReadUtf16((b, n) => Native.FPDFAnnot_GetFormFieldName(form, annot, b, n));
                result[name] = PdfDocument.ReadUtf16((b, n) => Native.FPDFAnnot_GetFormFieldValue(form, annot, b, n));
            }
            finally { Native.FPDFPage_CloseAnnot(annot); }
        }
        return result;
    }
}
