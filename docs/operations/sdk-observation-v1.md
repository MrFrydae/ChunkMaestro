# Private SDK observation v1

Issue #14, N2/F2: this unused Python module checks supplied bytes against one
fixed, unverified SDK observation. It has no production or CI caller. It cannot
qualify a dependency, grant execution authority, evaluate an SDK project, or
close the H1 hosting gate.

`tooling/ci/sdk_observation_v1.py` exposes:

```python
observe_v1(wire: bytes, buffers: tuple, cancel: bool = False) -> bytes
```

Arguments must be exact built-in types, including the nested buffer tuple:
`(("source", source_bytes),)`. Subclasses and other containers are refused before
their methods run. The caller owns input acquisition and retains its own trust
obligations. The module reads no files, environment variables, network resources,
XML, project imports, or external receipts. It executes no SDK or downloaded code.

## Fixed observation

The profile binds one linux-x64 SDK import row, two assignments, two assignment
groups, four condition records and eighteen byte ranges in a 3,969-byte source.
The source SHA256 is
`e7b0bdb12309142f15fbb751b29f606977a5631097862b0d3635195d8066696a`.
Profile constants are immutable literals generated from the reviewed fixture;
they are not loaded from disk by the module. The fixture provenance records the
original design, its work-accounting correction and independent design recheck.

The records describe lexical observations. `SELECTED105_ONLY` remains incomplete;
condition text is not evaluated and no assignment is selected as an actual value
or winner. Parent context has three distinct forms: absent, unknown (`null`), or
the fixed asserted-but-unverified record. None proves parent provenance.

## Results and failure order

Every result is one of 31 prebuilt canonical byte literals of at most 512 bytes.
Even `E_OBSERVED` reports `REFUSED` admission/readiness, `UNVERIFIED` proof,
`NOT_GRANTED` authority and `NOT_EVALUATED` evaluation. Value, winner and runtime
pin stay `null`; FINAL eligibility stays false. Source bytes and exception text
never appear in results.

Checks proceed through exact API types, cancellation, buffer count/type/identity,
source length, wire length, on-demand JSON scanning, complete structural typing,
fixed identity, condition coverage, whole-source digest, ordered range bindings,
parent assertion and canonical hashing. Local structural checks reject unknown
fields before missing fields; all structural typing precedes identity claims.
The scanner does not prevalidate future bytes and thereby mask an earlier error.
The committed precedence fixtures cover combined failures.

`MemoryError`, `KeyboardInterrupt` and other internal failures publish prebuilt
`E_MEMORY`, `E_CANCELLED` and `E_INTERNAL` results. Those emergency paths bypass
the ordinary result lookup. State is per call: a subsequent valid observation
starts with fresh budgets after refusal or interruption. Cancellation is an entry
flag; the API accepts no cancellation callback. Internal checkpoints support
bounded logical work intervals and exception-injection tests, not asynchronous
cancellation or a wall-clock deadline.

## Resource accounting

| Resource | Limit |
| --- | ---: |
| Wire bytes | 65,536 |
| Decoded bytes per string / across all strings and keys | 4,096 / 16,384 |
| JSON nodes / depth | 512 / 8 |
| Members per object / across objects | 16 / 256 |
| Items per array | 32 |
| Unsigned integer maximum | 4,294,967,295 |
| Raw bytes hashed / computed memo entries | 9,362 / 18 |
| Canonical bytes / domain plus canonical bytes hashed | 16,384 / 16,405 |
| Work units / checkpoint interval / hash chunk bytes | 2,000,000 / 1,024 / 1,024 |
| Logical storage units | 1,048,576 |

Growth is reserved before allocation. The fixed 74,752-unit bootstrap precedes
counter tables and includes scanner/scratch/bookkeeping/stack/hash allowances.
Nodes, members, decoded strings, memo entries and the canonical sink have separate
reservations. Structural validation annotates the parsed tree without copying a
second typed tree. Selection sorting explicitly charges candidate visits,
including empty keys, in both structural and canonical passes. Duplicate checks
charge prefix comparisons and conclusions; sparse constant-key dispatch charges
each comparison without hashing input keys.

The corrected conservative work bound is 1,088,775 logical units. Its categories
are shape selection (270,336), canonical selection (270,336), duplicate-prefix
checking (278,560), other text comparisons (137,216), wire scanning (65,536),
decoded emission (16,384), bookkeeping (8,192), hashing (25,767), canonical
emission (16,384), and memo operations (64). Keys use one sparse-trie traversal
with at most five comparisons per byte; other fixed identity, text and digest
comparisons stay within the reviewed eight-pass allowance. These bounds are
checked against diagnostic counters; they do not certify Python interpreter CPU,
heap allocation, RSS or physical latency. Caller inputs, module constants and
interpreter overhead are outside logical call storage. There is no clock or hard
physical memory guarantee.

Memo keys contain the fixed buffer/range/algorithm tuple. Values are computed
digests, independent of caller assertions. Repeated ranges compare every later
assertion with that cached digest and consume no additional raw-hash reservation.
Uncached ranges reserve their full byte count before hashing in chunks of at
most 1,024 bytes. Canonical ASCII JSON uses sorted keys, decimal UInt32 values,
minimal quote/backslash escaping and six-byte escapes for all control characters.
The digest domain is `CM.SDK.OBSERVATION.1` followed by a NUL byte.

## Validation and remaining gates

Run the focused tests with the repository's Python 3.15 test interpreter:

```sh
python3.15 -m unittest discover -s tooling/ci -p test_sdk_observation_v1.py -v
```

Tests exercise all 71 reviewed wires and three parent forms through the public
API, canonical bytes/digests, refusal precedence, exact-type traps, parser caps,
hash/memo budgets, guarded growth, interruption, emergency publication and fresh
recovery. Golden fixtures are binary Git attributes so checkout conversion does
not alter hostile or canonical bytes. Sensitivity controls and allocation/work
coverage reports are diagnostic evidence, not substitutes for independent review.

F1 source-range coverage, F2 producer/build closure, F3 installed profiles, H1/H2
hosting and all product/native gates remain open. The external Windows allocation
and temporary-directory cleanup findings remain open. This module adds no runtime
pin and no installed, native UI, authentication or product acceptance.
