# H1 private supplied source references

`tooling/ci/h1_source_references.py` provides only
`check(envelope_bytes: bytes, supplied: tuple[tuple[str, bytes], ...], /) -> dict`. Both arguments,
both tuple levels, IDs and payloads require exact builtin types. There is no
CLI, reader, filesystem/URI/environment resolution, evaluator, verifier, producer
authentication, source acquisition, fallback, export or production integration.
Opaque IDs containing path punctuation remain keys into supplied memory.

Only internally coherent claims receive `OK_STATIC` with status
`STATIC_REFERENCES_UNQUALIFIED_ONLY`. Every result retains admission/readiness
`REFUSED`, proof `UNVERIFIED`, authority `NOT_GRANTED`, evaluation
`NOT_EVALUATED` and null actual_value/winner/runtime_pin. No source, candidate,
canonical bytes or exception details are returned. Geometry checks metadata
claims; they do not reconstruct XML, authenticate namespaces/paths/ancestry,
prove candidate completeness or qualify source/build/runtime/installed behavior.
Source cycles remain data; evidence cycles refuse. Arrays retain order and
multiplicity; neither alternative is selected or dropped.

The schema-directed parser checks decoded duplicate and unknown keys before
consuming their values, incompatible types before descent, UInt digits/value
before arithmetic, and string/container growth before append. Canonical output
sorts ASCII keys, escapes only quote/backslash and retains array multiplicity.
Each invocation has separate counters and whole-ID/exact-range digest caches.
Range cache keys contain the buffer ID, bounds and algorithm. Cached values are
computed digests; every later assertion is compared without rehashing the range,
including at the hash-budget limit (H1-RANGE-MEMO-01 regression).
Every asserted digest is checked. Entire hash operations reserve their byte
budget before any update, with at most 1024 bytes per update. Cooperative
monotonic checkpoints and actual work charges defend the boundary; they provide
no hard CPU, memory, GC, scheduler or deadline guarantee. Ordinary exceptions
refuse without diagnostics; MemoryError, cancellation and abrupt death can yield
no result. No acceptance is published before the final deadline/work check.

ConditionRef explicitly claims SELF or ANCESTOR_BEFORE_ELEMENT. SELF lies within
the element; ancestor conditions lie within context and end before the element.
A condition source edge must match an existing declared syntax claim, including
classification. Hash-rebound movement cannot silently change placement. Empty
candidate text refuses the entire request as `NARROW_SCOPE`, after closed shapes
and constants, before generic nonempty span/hash checks. Other invalid spans
refuse `RAW_BINDING`. The 327-byte actual empty conditioned fixture keeps both
candidates and invents no adjacent text.

## Design and fixture bindings

The embedded closed algebra and synthetic vectors derive from corrected packet
`n2-f2-source-ref-corrected-design-root-20261130`, manifest
`43eeae0ccafcf6fe4286fd8695d9c6aad3f2aa25983b3b381b12680c7d195101`.
The complete normative CONTRACT/schema/policy/decision table/resource ledger,
machine contract and future tests were read as inert data. All 127 payloads,
MANIFEST and separate SEAL were reopened for exact membership/hash/size and
0444-file/0555-directory/no-symlink integrity. No supplied helper was imported or
executed. Policy SHA256 is
`f41e15f0a35b6f87552e7712fbd60e510779a78f4dce076c8884e0b35e8a3f2c`;
schema SHA256 is
`ed5a3bf2f10f0d6ec062491997d1cf2c375150fa57628ec7c4e7b14818e1712c`.
Positive canonical/wire SHA256 is
`dd6451967293b1b3441249c25fba1c2085b6b36451901bc468016fceafa30ed7`.
The 331-byte source SHA256 is
`904ae859f60da19992489a9c31749272e59801b4cf82a91d5250d9985c6e15da`;
102-byte ledger SHA256 is
`07ec832f78796eacc4e567c908606e9317ef8397254be173a6da91ac406585f0`;
327-byte empty source SHA256 is
`52812661e8cbd6685df80dca647b9db50c0f77323246fcd9507a50f3121a9ecd`.

Independent corrected DESIGN-only review manifest
`19fc32e064e7d95bb53b85392ef9da7e88134412c0833c3ab635eb5a835be8e8`
was separately authenticated and its original report/verdict read. Its 130
finite controls and PASS do not accept this implementation. Original review
manifest `de94f36ef2530fcf779d1cd39d203fb698853967bf9f674a25e9f95268235098`
remains FAIL history; its placement, empty-text and resource-vector findings
supply regression triggers. PR44 checker/policy remain unchanged and are never
invoked for this shape.

## Validation and limitations

Run with the existing Python standard library:

```sh
python3 -B -m unittest discover -s tooling/ci -p test_h1_source_references.py -v
python3 -B -m unittest discover -s tooling/ci -p 'test_*.py' -v
```

Tests use the real bytes/tuple API, including independent mutations, exact type
and iterator traps, decoded duplicate precedence, all truncated positive prefixes,
ASCII/escape/UInt failures, state/receipt escalation, missing/extra/duplicate
buffers, geometry/role/owner/hash changes, linked condition edges, condition
multiplicity, evidence chains/diamond/memo/cycles and early node/edge limits.
Complete synthetic envelopes with real 8192-byte buffers request 65535/65536/
65537 hash bytes; only the last refuses HASH_CAP. Those buffers carry coherent
false XML claims and establish no authenticity. Tests exercise input totals,
equal-byte distinct IDs, bounded hash chunks and cache isolation, internal
clock/hash exceptions, MemoryError/cancellation, final-publication interruption,
I/O/evaluation sentinels and deterministic byte fuzzing.

Diagnostic disposable compiled weakenings demonstrate sensitivity for placement,
whole-request empty text, hash budget and repeated digest integrity. They change
behavior to OK_STATIC and are caught by assertions, not syntax failures. Original
actual failing test logs are retained in the author handoff. The coverage package is
not installed; no dependency is added. A standard-library line-trace sample is
retained as a partial diagnostic, without a branch-coverage claim. Scores remain diagnostic under the later
owner testing policy. Defense-kernel probes for depleted work/hash/sink limits
are labelled internal, not API-valid boundary witnesses.

The resource ledger proves why generic nodes/depth/members, reference/memo/visit
limits, canonical16385 and output2048 cannot be independently reached through
valid earlier shapes. The finite type algebra bounds shape at 328 nodes/depth7/
14 members; after graph limits, references<=30, memo entries<=25 and root/edge
attempts<=8. Canonical is no larger than valid wire; fixed Result is at most249
bytes. These are structural bounds, not fabricated valid boundary tests. Direct
physical allocation/CPU/overshoot measurements, abrupt process-death tests,
exhaustive fault positions and cross-platform/native acceptance remain unexecuted.

This slice supports Q20/31/168 refusal and Q189–195 meaningful safety evidence.
It does not satisfy Q145/151/162 native product obligations or alter Q155 pins.
MATERIAL-CLEANUP-01, SRC-WIN-ALLOC-01, historical preservation/producer/muxer/source
FAILs and whole2114VMR/235public/146raw/source-binary/build/OS/runtime/installed
gaps remain unchanged. F1/F2/F3/H1/product remain OPEN. Root owns integration,
signing, current CI/bot evidence and three new applicable independent FINAL QA
roles after an exact committed head. Rollback is removal of these three new
files; no caller, workflow, requirement, pin or project file was changed.
