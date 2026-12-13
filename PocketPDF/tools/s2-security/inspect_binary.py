#!/usr/bin/env python3
"""Static V8 / JavaScript-engine inspection of a PDFium binary. Reads files only; never loads them.
Needs Python 3 and GNU binutils (objdump, nm). Usage: inspect_binary.py <pdfium.dll|libpdfium.so> [--v8-control <binary known to contain V8>]"""
import hashlib, re, struct, subprocess, sys

MARKERS = [b"v8::", b"snapshot_blob", b"TurboFan", b"Maglev", b"Ignition", b"SyntaxError: ", b"--max-old-space-size", b"CFXJS_Engine"]
V8_ONLY_EXPORTS = ["FPDF_GetRecommendedV8Flags", "FPDF_GetArrayBufferAllocatorSharedInstance"]  # public/fpdfview.h, #ifdef PDF_ENABLE_V8
STUB_TEXT = "JavaScript support not present"   # fxjs/cjs_event_context_stub.cpp

def run(*cmd): return subprocess.run(cmd, capture_output=True, text=True, errors="replace").stdout

def markers(data):
    return {m.decode(): data.count(m) + data.count(m.decode().encode("utf-16-le")) for m in MARKERS}

def pe_layout(d):
    pe = struct.unpack_from("<I", d, 0x3c)[0]
    count, opt_size = struct.unpack_from("<H", d, pe + 6)[0], struct.unpack_from("<H", d, pe + 20)[0]
    base = struct.unpack_from("<Q", d, pe + 24 + 24)[0]
    secs = []
    for i in range(count):
        o = pe + 24 + opt_size + 40 * i
        vsize, va, rsize, raw = struct.unpack_from("<IIII", d, o + 8)
        secs.append((d[o:o+8].rstrip(b"\0").decode(), base + va, vsize, raw, rsize))
    return base, secs

def to_va(secs, off):
    for _, va, _, raw, rsize in secs:
        if raw <= off < raw + rsize: return va + off - raw

def file_offset(secs, va):
    for _, start, _, raw, rsize in secs:
        if start <= va < start + rsize: return raw + va - start

def windows_chain(path, d):
    """No symbols in the DLL, so follow: stub text -> RunScript -> its vtable -> NewEventContext -> its vtable -> Create."""
    _, secs = pe_layout(d)
    lines = [l for l in run("objdump", "-d", "--no-show-raw-insn", "-M", "intel", path).splitlines() if re.match(r"\s+[0-9a-f]+:\t", l)]
    ins = [(int(l.split(":")[0], 16), l.split("\t", 1)[1].strip()) for l in lines]
    index = {a: i for i, (a, _) in enumerate(ins)}
    refs = {}
    for a, text in ins:
        m = re.search(r"#\s*(?:0x)?([0-9a-f]+)", text)
        if m and text.startswith("lea"): refs.setdefault(int(m.group(1), 16), []).append(a)

    def start_of(a):                       # functions are separated by int3 padding
        i = index[a]
        while i > 0 and not ins[i-1][1].startswith("int3"): i -= 1
        return ins[i][0]
    def body(a):
        out, i = [], index[a]
        while i < len(ins) and not ins[i][1].startswith("int3"): out.append(ins[i]); i += 1
        return out
    def pointers_to(a):
        needle, found, p = struct.pack("<Q", a), [], 0
        while (p := d.find(needle, p)) >= 0: found.append(to_va(secs, p)); p += 1
        return [x for x in found if x]
    calls = {}
    for a, t in ins:
        m = re.match(r"(?:call|jmp)\s+(?:0x)?([0-9a-f]+)", t)
        if m: calls.setdefault(int(m.group(1), 16), []).append(a)

    def owners(fn):
        """Functions that load the address of the vtable holding fn (nearest referenced address at or before the slot)."""
        out = []
        for slot in pointers_to(fn):
            for back in range(0, 8 * 8, 8):
                if slot - back in refs:
                    out += [(slot - back, start_of(u)) for u in refs[slot - back]]; break
        return out
    def callers(fn): return sorted({start_of(c) for c in calls.get(fn, [])})
    def show(title, fn):
        print(f"--- {title} @ {fn:#x}")
        for a, t in body(fn)[:45]: print(f"  {a:x}: {t}")

    text = STUB_TEXT.encode("utf-16-le"); off = d.find(text)
    print(f"stub text '{STUB_TEXT}' (UTF-16LE): {d.count(text)} occurrence(s)")
    if off < 0: return
    for ref in refs.get(to_va(secs, off), []):
        run_script = start_of(ref); print(f"  referenced by function at {run_script:#x} (EventContextStub::RunScript candidate)")
        print(f"  data pointers to it (vtable slots): {[hex(x) for x in pointers_to(run_script)]}")

    for ref in refs.get(to_va(secs, off), []):
        run_script = start_of(ref); show("A. EventContextStub::RunScript candidate", run_script)
        for vt, ecs_ctor in owners(run_script):
            show(f"B. constructor storing its vtable {vt:#x}", ecs_ctor)
            for new_ctx in callers(ecs_ctor):
                show("C. caller of B (RuntimeStub::NewEventContext candidate)", new_ctx)
                for vt2, rt_ctor in owners(new_ctx):
                    show(f"D. function storing the vtable {vt2:#x} that holds C (RuntimeStub constructor candidate)", rt_ctor)
                    print(f"  vtable {vt2:#x} slots:", [hex(struct.unpack_from('<Q', d, file_offset(secs, vt2 + 8 * i))[0]) for i in range(7)])
                    for i in (0, 4, 5):
                        slot = struct.unpack_from('<Q', d, file_offset(secs, vt2 + 8 * i))[0]
                        if slot in index: show(f"  RuntimeStub vtable slot {i}", slot)
                    for create in callers(rt_ctor): show("E. caller of D (IJS_Runtime::Create candidate)", create)

def linux_symbols(path):
    syms = run("nm", "-C", path)
    print(f"symbol lines: {len(syms.splitlines())}")
    names = sorted(set(re.findall(r"\b(?:CJS_\w+|CFXJSE?_\w+|CFX_V8\w*|CJX_\w+)\b", syms)))
    print("script-engine classes present:", names)
    print("v8:: / FXJS_ / fxv8:: / cppgc:: symbols:", len(re.findall(r"\bv8::|\bFXJS_|\bfxv8::|\bcppgc::", syms)))
    table = sorted((int(p[0], 16), p[2]) for p in (l.split(" ", 2) for l in syms.splitlines()) if len(p) == 3 and re.fullmatch("[0-9a-f]{16}", p[0]))
    for want in ["IJS_Runtime::Create(", "CJS_RuntimeStub::ExecuteScript(", "CJS_EventContextStub::RunScript("]:
        for addr, name in table:
            if name.startswith(want):
                end = min(a for a, _ in table if a > addr)
                out = run("objdump", "-d", "-C", "--no-show-raw-insn", f"--start-address={addr:#x}", f"--stop-address={end:#x}", path)
                print("---", name); print("\n".join(l for l in out.splitlines() if re.match(r"\s+[0-9a-f]+:\t", l) and "int3" not in l)); break
    d = open(path, "rb").read()
    print(f"stub text (UTF-32LE, Linux wchar_t): {d.count(STUB_TEXT.encode('utf-32-le'))} occurrence(s)")

def main():
    path = sys.argv[1]; d = open(path, "rb").read()
    print(f"file: {path.rsplit('/', 1)[-1]}\nsize: {len(d)}\nsha256: {hashlib.sha256(d).hexdigest()}")
    print("V8 string markers (ASCII + UTF-16LE):", markers(d))
    if d[:2] == b"MZ":
        info = run("objdump", "-p", path)
        print("imported DLLs:", re.findall(r"DLL Name: (\S+)", info))
        exports = re.findall(r"\b((?:FPDF|FORM|FSDK|EPDF)\w*)\s*$", info, re.M)
        print(f"PDFium exports: {len(set(exports))}")
        for e in V8_ONLY_EXPORTS: print(f"V8-only export {e}: {'PRESENT' if e in exports else 'absent'}")
        windows_chain(path, d)
    else:
        print("needed libraries:", re.findall(r"NEEDED\s+(\S+)", run("objdump", "-p", path)))
        dyn = run("nm", "-D", path)
        for e in V8_ONLY_EXPORTS: print(f"V8-only export {e}: {'PRESENT' if re.search(r'\b' + e + r'\b', dyn) else 'absent'}")
        print("undefined network symbols:", re.findall(r" U (socket|connect|getaddrinfo|sendto|recvfrom|send|recv)(?:@|$)", dyn, re.M))
        print("undefined process symbols:", sorted(set(re.findall(r" [Uw] (fork|vfork|execve|execvp|execv|execl|posix_spawn|system|popen|dlopen)(?:@|$)", dyn, re.M))))
        linux_symbols(path)
    if "--v8-control" in sys.argv:
        control = sys.argv[sys.argv.index("--v8-control") + 1]
        print(f"\nPOSITIVE CONTROL {control.rsplit('/', 1)[-1]} (contains V8):", markers(open(control, 'rb').read()))

main()
