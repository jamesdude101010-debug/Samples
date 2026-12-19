"""Trusted encrypted test PDFs for the password tests (Phase 2F). Passwords are test data only and are written here on purpose.
Source: pdf/one-page.pdf. Requires qpdf. Output goes to tests/fixtures/encrypted (separate from pdf/, which is governed by manifest.json)."""
import subprocess
from pathlib import Path

HERE = Path(__file__).parent
SRC = HERE / "pdf" / "one-page.pdf"
OUT = HERE / "encrypted"
OUT.mkdir(exist_ok=True)

def enc(name, user, owner, bits, extra=()):
    subprocess.run(["qpdf", "--allow-weak-crypto", "--encrypt", user, owner, bits, *extra, "--", str(SRC), str(OUT / name)], check=True)

enc("user-aes256.pdf", "user-pass-256", "owner-pass-256", "256")                         # different user and owner passwords
enc("owner-only-aes256.pdf", "", "owner-pass-only", "256", ("--print=none", "--modify=none"))   # opens without a password; restrictions only
enc("user-aes128.pdf", "user-pass-128", "owner-pass-128", "128", ("--use-aes=y",))   # older (R4) scheme, still common in the wild
enc("unicode-aes256.pdf", "pässwörd-日本語", "pässwörd-日本語", "256")
