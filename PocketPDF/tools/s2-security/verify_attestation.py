#!/usr/bin/env python3
"""Cryptographically verifies PyPI attestations for a wheel (developer tool; needs: pip install pypi-attestations==0.0.32).
Uses the Sigstore trust root bundled with the sigstore package (offline=True).
Usage: verify_attestation.py <wheel> <provenance.json>"""
import hashlib, json, sys
from pathlib import Path
from pypi_attestations import Distribution, GitHubPublisher, Provenance

wheel, provenance = Path(sys.argv[1]).resolve(), Path(sys.argv[2])
print("wheel:", wheel.name, "sha256:", hashlib.sha256(wheel.read_bytes()).hexdigest())
dist = Distribution.from_file(wheel)
expected = GitHubPublisher(repository="pypdfium2-team/pypdfium2", workflow="main.yaml", environment="release")
count = 0
for bundle in Provenance.model_validate_json(provenance.read_text()).attestation_bundles:
    print("publisher claimed by index:", bundle.publisher.model_dump_json())
    for attestation in bundle.attestations:
        predicate, _ = attestation.verify(expected, dist, offline=True)   # identity pinned here, not taken from the file
        count += 1
        print("VERIFIED: signature, certificate identity and subject digest; predicate", predicate)
        claims = attestation.certificate_claims
        for oid, value in sorted(claims.items()):
            if oid.startswith("1.3.6.1.4.1.57264.1.") and oid.rsplit(".", 1)[1] in ("9", "10", "11", "12", "13", "14", "18", "19", "21"):
                print(f"  certificate claim {oid}: {value}")
# Negative control: the same attestation must NOT verify for a different publisher.
try:
    Provenance.model_validate_json(provenance.read_text()).attestation_bundles[0].attestations[0].verify(
        GitHubPublisher(repository="someone-else/pypdfium2", workflow="main.yaml", environment="release"), dist, offline=True)
    sys.exit("negative control FAILED: wrong identity was accepted")
except SystemExit: raise
except Exception as error:
    print("negative control: wrong publisher identity rejected:", type(error).__name__)
sys.exit(0 if count else 1)
