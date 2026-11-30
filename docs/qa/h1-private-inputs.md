# H1 supplied-byte preflight v2

`tooling/ci/h1_private_inputs.py` exposes
`preflight(manifest_bytes: bytes, supplied_blobs: tuple[tuple[str, bytes], ...])`.
Only exact built-in types are accepted, including both tuple levels. The caller
acquires buffers under its own authority. This module performs no I/O, invokes
no external commands and has no CLI, reader, publisher, cache or verifier hook.
Supplied IDs and absolute POSIX path labels resolve only within supplied data.

The fixed parser policy canonical SHA256 is
`0d2f27181b7f2166d2b5192f86331d4769a03993970320c600637e404dc2621a`.
The schema and policy are embedded from the sealed corrected v2 design. Parsing
uses schema-directed recursive descent with checks before container growth:
ASCII printable decoded strings, duplicate decoded keys, strict nonnegative
Int32 lexemes, exact bool/int distinction, closed objects and bounded arrays.
Document, aggregate, reference, forest, receipt and prerequisite checks apply.
Shared DAG subgraphs are memoized. Directory forests have no additional depth16
restriction; JSON containers and prerequisite/receipt DAGs retain their limits.
The internal monotonic two-second deadline is cooperative, checked during parsing,
canonicalization, relationship traversal and hashing chunks of at most 65536 bytes.
It is not a hard scheduling guarantee; abrupt process death returns no result.
Clock/hash/parse exceptions produce bounded sanitized refusals.

The only positive result is `VALIDATED_STATIC_INPUTS_UNQUALIFIED`. Every result
keeps admission/readiness `REFUSED`, execution/installed authority false and
runtime pin null. Authentication, source binding, build closure, confinement and
executable compatibility remain `UNVERIFIED`. Receipt payloads are opaque bytes;
the external trust registry is empty and requested verifiers must be null.
Coherent renamed roots can satisfy supplied-data consistency without proving any
real filesystem confinement. Synthetic code-role data proves no binary usability.

This issue14 slice supports Q20/31/168 scope denial and Q189–195 meaningful safety
validation under the later owner testing policy (scores diagnostic). It does not
replace Q145/151/162's native .NET product/Agent or change Q155 SDK pins. S/B/H/I,
F1/F2/F3/H1/product gates stay OPEN. Real source/build closure, native x64/ARM64,
OS authority, installed behavior and publication require separate implementations
and independent exact-head reviews. No native/product acceptance follows here.

Run the production-boundary tests with existing Python:

```sh
python3 -B -m unittest discover -s tooling/ci -p test_h1_private_inputs.py -v
python3 -B -m unittest discover -s tooling/ci -p 'test_*.py' -v
```

The embedded complete synthetic fixture derives from corrected v2 manifest
`64dd9b38ea9e6ddc316ce741094ffb97b9bfb04569d586c56eb8c31cc573001d`.
Its independent DESIGN_ONLY review manifest is
`2f5e63caecfd37607e712175efbc0491cb5af393e120b936bc012c0f409b181c`;
the earlier FAIL remains immutable. Those reviews cover design, not this code.
Tests rebind content digests and input-set identity for deeper semantic mutations,
patch zero-I/O sentinels only after import, inject internal clock/hash faults and
retain refusal authority limits. Unit tests are bounded evidence, not exhaustive
parser certification or native security proof. Complete cap-boundary coverage,
independent implementation review and later runtime acceptance remain required.
