# Native fleet shell development preview

Issue #2 implements a bounded subset of Q25, Q45, Q81, Q114–148,
Q164, Q189 and Q191. It is not Phase 1 acceptance or a release.
The engineering baseline (PR5) and requirements baseline (PR7) are merged.
PR6 is merged into main as `4e155562d19a48c2d611a31a437ce5d926216ae1`.
The desktop-only commits are rebased onto that accepted storage and direct-CI
baseline. Historical validation below remains tied to its original date/source;
current desktop acceptance requires fresh integration and native evidence.

## Run and local authority

Use .NET SDK 10.0.404 pinned by global.json. macOS also needs Xcode command-line
tools to compile the storage identity shim against the host SDK. On this Mac:

```sh
export CHUNKMAESTRO_DOTNET=/Users/derek/.local/share/chunkmaestro/dotnet/dotnet
python3 tooling/build/build.py restore
python3 tooling/build/build.py build
python3 tooling/build/build.py run
```

Normal Release compilation, style and formatting checks run without analyzer
suppressions. Use a forced locked restore after dependency integration to expose
stale lockfiles that incremental assets could hide.

The native Avalonia 12.1.6 window invokes IFleetInventory directly. It opens no
HTTP listener, makes no host commands/probes and has no browser frontend.
Before opening SQLite the user must explicitly check that the displayed OS-user
application-data directory is local, nonsynchronized and unshared. Confirmation
is session-only, defaults false, and is passed to StorageLocation. The checkbox
is an attestation, not portable proof of disk locality. Check the directory in
your OS before confirming; do not share a live database or synchronize it via
NAS/cloud. Storage's ownership/link/lock checks still apply.

Open the store from **Local storage**, then use the sidebar's **Register fleet**,
**Register host** and **Register instance** dialogs in that order: a host needs a
selected parent fleet and an instance needs a selected parent host and at least
one endpoint. Java TCP and
Bedrock UDP ports can be supplied independently; blank omits an edition. The
instance endpoint address uses its selected host address in this slice. Storage
validates metadata, parent identity, duplicates and endpoint conflicts. No secret
fields exist; enter only non-secret names and addresses.

Registration is local metadata only. Targets are **Not enrolled / unknown**,
not adopted, authorized, connected or proven offline. Last host contact and
endpoint health remain unavailable/unknown. Cache read time is not contact time.
Uptime, players, TPS/MSPT, CPU/RAM/heap/disk, latency and alerts are unavailable.
Remote operations have a permanently disabled explanatory control and no service
execution path. No operations are queued. Local inventory can be read without
internet or host connectivity; no remote cached observations are supplied by
this storage version. Previously approved agent schedules are outside this slice.

## Shell layout and navigation (issue #50)

The window keeps the native OS titlebar and window controls. A sidebar holds a
local-store status card, **Inventory** and **Local storage** sections, the three
registration entry points and a fixed "local metadata only" footer. First launch
opens **Local storage**. It shows the actual storage directory, including its
`Fleet` segment, the session-only attestation (default false), **Open local store**
and **Reload metadata**, plus the existing lifecycle hint. A successful open
switches to **Inventory**. Switching sections performs no storage I/O.

**Inventory** shows fleet, host and instance counts from the local snapshot
(never gauges; host observations stay "—"). It also shows one state banner and a
**Registered inventory** card. The card's default **All items** list shows fleets,
hosts and instances with their parent context, so empty fleets and hosts stay
visible, searchable and inspectable. The **Instances** toggle shows a denser
instance table and explains when matching fleets or hosts appear only in
**All items**. A read-only inspector shows the selected instance, host or fleet.

The layout reflows instead of clipping:

- At 1180 px and wider, the inspector sits beside the list.
- From 960 to 1179 px, the inspector moves below the list.
- Below 960 px, the sidebar collapses to an icon rail whose buttons keep their
  automation names and tooltips. The summary cards become one wrapped line.
- At the 720x520 minimum, the registration dialog body scrolls and its footer
  stays on screen.

Long text wraps. There is no splitter, no persisted pane state and no theme
toggle; appearance follows the system default.

Banners stay distinct by failure type:

| Situation | Banner style | Guidance |
| --- | --- | --- |
| Uncertain write | Error | "Registration outcome unknown" |
| Failed read | Caution | "Reload failed" |
| Write returned, then the follow-up read failed | Caution (read failure) | The registration "may already be saved"; it is not described as a failed write to retry. |

A cleanup failure on close is pinned above the workspace and dismisses any open
registration dialog so it cannot be covered. Drafts are kept.

## Inventory search

The **All items** list groups registered hosts and instances beneath their parent
fleets. Search matches names, addresses, service names, edition/transport labels
and ports in the current local snapshot (Q120/Q128/Q132/Q164). Matching is
case-insensitive; whitespace-separated terms must all match the same target's
metadata and parent context. Matching instances retain both Java TCP and Bedrock
UDP endpoint details and their fleet/host rows. Searching a fleet or host also
shows its descendants. The result count includes the visible parent items.

Use Ctrl+F (Windows) or Command+F (macOS) from either section to show Inventory
and focus and select the search field. Find is unavailable while a registration
dialog is open.
Escape in that field or **Clear search** restores all rows. A no-match message is
distinct from an empty store. Filtering performs no storage read or remote call,
does not change registration parents, and remains available on the retained
snapshot after a reload failure. A successful reload reapplies the current query.
This is inventory filtering; the global command palette remains unimplemented.

Search also matches canonical fleet, host and instance IDs (lowercase hyphenated
`D` format, matched case-insensitively) on each target's own ancestor path; see
[Local identity and duplicate names](#local-identity-and-duplicate-names-issue-52).

## Registered instance inspector

Selecting a fleet or host row in **All items** inspects that parent: its fleet,
address, host/instance counts, registration time (hosts only) and the snapshot
read time. Parent selection is rebound by stable ID after reload and cleared when
the parent disappears. Parents are never matched by name, and inspecting one never
sets a registration parent. A fleet is matched by its fleet ID and a host by its
host ID, so a host that moves to another fleet stays selected with fresh ancestry.

The **Instances** view is a labeled, keyboard-selectable instance list
(Q25/Q120/Q128/Q129/Q130/Q132/Q141/Q144/Q164, bounded metadata subset).
Each choice shows instance, fleet, host, address and service context, including
duplicate names. Tab to the list, Space to select the focused item, and use arrow
keys to change selection. The read-only inspector shows service metadata, separately
labeled Java TCP / Bedrock UDP endpoints, instance registration time and the local
snapshot-read time explicitly marked **NOT a host contact**. Times use the invariant
format `yyyy-MM-dd HH:mm:ss UTC±hh:mm`. Details wrap within
the existing 720-pixel minimum width. Health, enrollment, last contact and
operational metrics remain unknown/unavailable; selection performs no I/O and
never changes registration parents or authorizes operations.

The list uses the overview search's matching results. A search hiding the selected
instance clears its details. Successful reload rebinds the stable instance ID to
fresh snapshot fields if still visible, otherwise clears selection. Failed reload
or uncertain registration retains the previous snapshot/selection and explains
staleness/recovery inside the inspector. Pending storage work and closing also
have explicit cached-state notices; closing prevents late snapshot publication.
Headless control/keyboard/fault tests cover these transitions. This is not the full
Q129 metrics/actions surface, persistent default-view preferences, native
screen-reader acceptance or a Windows/macOS runtime acceptance result.

## Local identity and duplicate names (issue #52)

Bounded Q120/Q132/Q141/Q164/Q191 follow-up to the retained UX05 finding: two
empty fleets with the same name looked identical in **All items** and the
read-only inspector, although registration selectors already wrote by typed ID.

- **Inspector IDs:** the instance inspector shows its Instance ID, Host ID and
  Fleet ID. A host shows its Host ID and its fleet's Fleet ID; a fleet, including
  an empty one, shows its Fleet ID. Each value is a read-only text field with a
  visible label targeting it and the same automation name; its note explicitly
  explains that it is read-only and can be selected and copied. Keyboard focus,
  select-all and copy use the standard native text-field behavior; typing, cut and
  paste cannot change it. The section states that these are local metadata IDs
  assigned at registration, not proof of agent enrollment or host identity.
- **Duplicate fleet names:** names that match ignoring case (the same rule as the
  registration selectors, which now share the formatter) get
  `Name · Fleet ID: <id>` labels. The **All items** fleet row keeps the raw
  name as its title and adds the ID to its context; host and instance rows,
  **Instances** context lines, automation names and the inspector header use the
  same label, and the inspector adds a short notice. Unique names are shown as
  before. Labels are computed from the complete snapshot on each successful read,
  never from search results, and are never used for selection or joins.
- **ID search:** literal case-insensitive search also matches canonical IDs on a
  target's own path. A fleet ID shows that fleet's subtree, a host ID shows the
  host's subtree with its fleet, and an instance ID shows that instance with its
  ancestors. All terms must still match one target path, so a sibling's ID, name or
  service never combines with another target. To avoid short name or port terms
  matching random hexadecimal digits, ID matching needs at least 8 characters (for
  example, a full leading group). The visible search hint explains this limit. There is no query syntax: braces, prefixes or the undashed
  form are not recognized. A fleet, host and instance that happen to share GUID
  bytes all match the same literal text, but selection remains typed by kind.
- Search and inspection perform no storage I/O and never change registration
  parents or drafts. Existing reload, failed-read, uncertain-write, focus-recovery,
  scrolling and selection-contrast behavior is unchanged.

Not implemented: bundled JetBrains Mono for identifiers (Q123; system monospace is
used), copy buttons, query syntax, or any enrollment/host-identity proof. Native
screen-reader output and Windows runtime behavior remain unverified for this change.

## Registration guidance

Each registration form is an in-window modal dialog opened from the sidebar (or
**Register instance…** / the empty-state shortcut).

- **Opening:** refused unless registration is currently allowed. The first field
  receives focus.
- **Scope:** the shell behind the dialog is disabled and Tab cycles within the
  dialog. Hidden dialogs are both invisible and disabled, so their access keys,
  Enter and raised clicks cannot submit.
- **Escape:** dismisses the dialog without clearing search or writing. It is
  refused while the local write runs.
- **Drafts:** kept until a successful registration.
- **Validation error:** the dialog stays open with the error shown in place.
- **Success, uncertain write or read failure:** the dialog closes. Focus returns to
  the opener or, when a recovery gate disables the opener, to **Reload metadata**.
- **Selected parents:** rebound to the current snapshot by stable ID after every
  read. A parent object absent from the current snapshot is refused at selection
  and again at submit.
- **Host choices:** labeled with address and parent fleet.

The local metadata forms explain the next missing prerequisite (Q6/Q143/Q144).
Fleet registration needs a name; host registration needs a selected fleet, name
and address; instance registration needs a selected host, instance/service names
and at least one endpoint. Java TCP and Bedrock UDP ports can each be omitted
with blank/whitespace input; supplied ports must be invariant unsigned decimal
integers from 1 through 65535, without signs or surrounding spaces. Port fields
show compact example placeholders (`e.g. 25565`, `e.g. 19132`); their persistent
labels keep the edition, transport and "blank to omit" hint. Persistent
hints also provide automation help text, and parent labels target their selectors.

Buttons react to edits and parent selections while retaining the global busy,
closing, stale-read and uncertain-write gates (Q164). Required fields being
present permits submission; storage still checks format and conflicts. Editing
does not clear a storage error or replay a write. Search keeps the full parent
choices and selected registration parents (Q120). This guidance neither enrolls
hosts nor enables remote operations. Headless binding/keyboard/fault tests cover
this subset; native screen-reader and Windows acceptance remain unverified.

## Errors, lifecycle and recovery

Initialization/registration/read failures are shown as fixed category-based
messages without exception text, SQL, input values or backup paths. Initialization
can be retried; no delete/reset/restore shortcut is offered. Preserve SQLite,
sidecars and completed before-migration backups and follow fleet-storage.md for
reviewed recovery. A failed reload retains the prior displayed snapshot, marks
it potentially stale and blocks registration until reload succeeds. If a write
succeeded but reload failed, reload before retrying to avoid duplicate attempts.
An ambiguous local write failure retains the displayed rows and blocks further
registration until a manual reload succeeds. Validation errors remain correctable
without that recovery gate; no write is automatically replayed. Closing waits for
an in-flight local action and disposes the acquired store once, including
overlapping close requests, to release controller locks. If cleanup throws, a fixed
assertive message preserves recovery guidance, storage actions remain blocked,
and the window stays enabled so a second explicit close can exit without retrying
cleanup. That exit reports failure (code 1); raw exception details are not shown.
No tray/background process or automatic live host commands run.

## Appearance and accessibility subset

Native OS titlebar/window controls, system theme default, off-white #FAFAF9 and
graphite #242427 surfaces, accent #2563EB light / #60A5FA dark. Light/dark tokens
in `src/ChunkMaestro.Desktop/Themes/Tokens.axaml` add layered neutral surfaces,
accent text and selection fills, control borders distinct from dividers,
info/caution/error banner colors and legible disabled text. Icons are drawn
locally from stroke geometry; no icon font or package is added. Status uses text,
not color alone. Standard focusable native Avalonia controls have automation
names, persistent visible labels targeting all seven registration inputs,
access keys, default focus indicators and a scrollable form. Java TCP and
Bedrock UDP remain identified even when both populated inputs show the same port. Inline
state/errors request polite/assertive accessibility announcements. These are
implementation details, not proof of screen-reader interoperability.

Not implemented: persistent UI preferences, manual theme override UI, high
contrast/colorblind variants, bundled Inter/JetBrains Mono, global
search, topology, console, staging, custom dashboards, compact mode, tray,
multi-window or installers. Future sections are absent rather than shown as
disabled mock navigation. System fonts are used. No animation is introduced.
These selected v1.0 requirements remain open; do not advertise full accessibility,
colorblind support or complete Q114–148 fulfillment.

## UI renovation validation (2026-12-04)

These checks ran locally on macOS arm64 with the pinned SDK: locked restore,
Release build (0 warnings/errors), StyleCheck and generated-inclusive format
verification. The desktop headless project executed 108 cases, all passing, in
two consecutive runs. The 89 earlier cases were migrated to drive the real
sidebar openers and dialogs instead of always-visible forms, keeping their
assertions. Nineteen new cases cover:

- navigation and storage-path display
- empty parents in **All items** and parent inspection and rebinding
- registration-parent rebinding and stale-parent refusal
- Escape, Find and focus scope in dialogs
- double Enter and hidden-form submission
- distinct banners for each failure type
- busy gates
- close during a dialog write (disposed once, no follow-up read)
- cleanup failure with an open dialog
- layout at 720x520, 1024x768, 1280x800 and 1440x900
- duplicate host labels (the existing theme case now also checks the added tokens)

Credential and persistence suites were not run for this UI-only change. These
headless results are not native interaction, screen-reader, Windows or visual
acceptance; native evidence remains a separate lead and independent stage.

## Current integration (2026-11-23)

The managed CI jobs now execute the desktop headless test project on Windows,
macOS and Linux after building it. Tests have live output, raw TRX retention, a
60-second test hang timeout and the direct command wrapper's 150-second limit.
This is separate from the accepted storage gate; fake-service headless contracts
do not establish native desktop-to-SQLite or operating-system interactions.
The restack cold locked restore, normal Release build, syntax and formatting
passed. Combined verification now executes 28 headless/composition/lifecycle
cases and 270 macOS storage cases: 298 passed, zero failures/skips. Four
composition cases use real disposable SQLite with public window/viewmodel/store
operations; twelve lifecycle cases use explicitly injected service faults.
The original lifecycle implementation failed ten of those twelve cases.
Four additional contracts cover persistent filled-field labels, cleanup failure,
deferred normal closing, and repeated close requests during pending disposal.
A separate actual-App lifetime probe checks exit codes; its inventory is injected,
so it is narrower than the real-store native proof below.

Native macOS inspection used a development-only launch bundle and the real
application/window. Consent and keyboard focus gates, scrolling, disabled remote
actions and unknown/unavailable labels were observed without opening the normal
user store. A separate native harness supplies the same App with a real-store
opener targeting an owned `/private/tmp` fixture, with that actual path displayed
before consent. Native buttons/keyboard registered fleet/host/instance metadata
and separate TCP/UDP endpoints; after closing the process, read-only SQLite
inspection found preserved identities, two endpoints and a passing integrity
check. Only location selection uses the existing internal test seam; no storage
security, schema or service operation is mocked. This does not prove the normal
AppData opening path, Windows native behavior, screen readers or installers.

The App opener/path injection is a composition boundary; the parameterless
production constructor still uses the normal current-user storage location and
explicit consent. Native application identity is ChunkMaestro. Parent selectors
expose selected names through their automation peer instead of the underlying
record representation, with a focused headless regression. The pinned upstream
[collapsed selection behavior](https://github.com/AvaloniaUI/Avalonia/blob/12.1.6/src/Avalonia.Controls/Automation/Peers/ComboBoxAutomationPeer.cs)
explains that boundary. Native proof and harness/source/binary hashes are retained
under `.artifacts/native-preview/` and `.artifacts/native-composition/`; these are
development evidence, not installer or release packages. The attempted native close-fault harness could not be addressed by automation
(`cgWindowNotFound`), including a fresh launch of the previously working bundle
and the Finder control check. These processes were stopped without opening the
fixture. No native close-fault or corrected-label visual result is claimed from
that attempt. Current-head hosted checks, corrected native interaction and
independent desktop acceptance remain pending.

## Historical validation and integration evidence (2026-11-14)

Local macOS arm64 validation uses SDK 10.0.404 and the normal repository policy:

```sh
"$CHUNKMAESTRO_DOTNET" restore ChunkMaestro.slnx --locked-mode --force
python3 tooling/build/build.py verify
python3 tooling/specification/check.py
python3 -m unittest discover -s tooling/specification -p 'test_*.py' -v
```

Forced locked restore, Release build, syntax-aware explicit-type/multiline-brace
checks and generated-inclusive formatting pass with zero build warnings/errors.
The desktop stack executes 7 Avalonia headless tests plus 41 real storage and
platform-security tests on macOS: 48 passed, zero failed/skipped. The headless
inventory is a deterministic application-contract fake; SQLite runs separately.
These results do not establish complete desktop-to-storage composition or native
interaction. The requirements integrity checker and 14 regressions also pass.

The storage dependency now validates ancestor authority, holds native directory/
file identities and a SQLite connection, checks committed schema structure and
foreign-key integrity, sanitizes operational failures and runs serialized storage
I/O on background tasks. Windows precreates absent WAL/SHM files with explicit
ownership while refusing unsafe existing sidecars without repair. Actual Windows
confirmation of the latest correction remains pending. Linux desktop storage is
unsupported; its CI suite tests that refusal, not Windows/macOS persistence.
Current-head hosted checks, coverage/mutation/chaos acceptance and independent
storage/desktop QA remain required. See fleet-storage.md for the original FAILs,
correction evidence and precise unexecuted scopes.

The storage base owns central dependencies, probe and lock integration. The
solution adds Desktop, Presentation and AvaloniaHeadlessTests. No storage source,
shared build policy or lock contents are changed by the desktop layer. A prior
NU1004 failure was reproduced by forced locked restore and corrected in the
shared dependency integration. Cold locked restore is required after restacks.
Signed restacks retain backup refs and use exact force-with-lease checks.

Headless cases cover consent/empty state, registration hierarchy with TCP vs UDP,
cached reload failure and mutation gating/recovery, sanitized initialization
failure/retry, invalid ports before service invocation, labels/focus, light/dark
tokens and close-during-open session disposal. These tests do not prove installed
native behavior, host enrollment, authorization, screen readers or performance.
An earlier unbundled executable remained running, but native automation could
not address it (`Invalid app`); it was stopped. Native interaction is unverified.

No desktop Windows runtime interaction, installer/signing/notarization,
screen-reader, native visual, performance, coverage or mutation acceptance is
claimed. No live host/VM, enrollment, restart, production data, paid service,
release, independent approval or milestone completion is implied by local checks.

## Lead integration corrections (issue 50)

The lead added identity labels for same-named fleet choices, also used in host
labels when their parent fleets share a name. Only duplicate names display the
full fleet identifier; selection and writes still use typed IDs. The compact
rail has a persistent registration-gate reason in the status strip, outside
disabled buttons. Native visual inspection also caught an inspector connection
summary measuring beyond its pane; a constrained Grid now allows it to wrap.
Focused headless regressions cover these three integration corrections.

A fabricated in-memory native macOS fixture exercises the actual App/MainWindow
without opening the normal user store or contacting any host. Native platform
evidence and final independent exact-head verdicts are recorded separately from
the author's 108-case handoff; neither a design screenshot nor headless layout
establishes screen-reader, Windows runtime or installer acceptance.

Lead final integration: locked restore, full Release build/style (zero warnings/errors),
format verification, specification checks and all 111 desktop tests pass (zero
failed/skipped). Three added regressions cover duplicate fleet identity labels,
rail gate visibility and constrained inspector-summary wrapping. Native fixture
observations remain bounded as described above; final independent QA is separate.

Independent functional review F-01 found that recovery after registration on
Local storage closed the dialog without restoring keyboard focus: the fallback
looked only for Inventory's hidden Reload button. The fallback now chooses the
active page's visible Reload action. Both uncertain-write and returned-write/read-
failure regressions fail before the correction and pass afterward, including
manual recovery without another write. The corrected desktop suite executes
113 cases, all passing with no skips; full build/style and format also pass.
The original 9f53a4f functional FAIL remains historical; changed-head independent
acceptance is required rather than promoting this implementer correction.

Independent UX review of 9f53a4f found three material issues: a shared outer scroll
moved the docked inspector off screen, Fluent's default selection fill/ink failed
normal-text contrast, and generic errors duplicated recovery banners or lingered
after validation dismissal. The correction gives wide windows independent
inventory/inspector scrolling. Windows shorter than 640 DIP, and narrower layouts,
retain a page scroll with the inspector below; Local storage always stays scrollable.
TextBox and SelectableTextBlock use paired accent/ink selection brushes in both
themes. One recovery banner appears above either page; correctable validation is
announced in its active modal and does not leave a page-level error after dismissal.
The sanitized error data and drafts remain available; storage gates and write
behavior are unchanged. Ten new cases cover the reported states, theme contrast,
20-instance scrolling and resize/navigation transitions. Nine defect regressions
failed on the prior product code and passed after the correction. One existing
validation test now expects the active dialog's assertive announcement rather
than an announcement from its disabled background. Original FAIL reports remain
historical; final-head independent acceptance is still required.

For this correction, the full desktop suite has 123 passing cases (zero failed or
skipped). The lead also scrolled the actual native macOS in-memory fixture with
20 instances, selected a lower row and verified the inspector remained visible.
Native search selection used dark ink on the accent fill in Dark mode. These are
bounded native observations, not Windows, screen-reader speech or installer proof.

Security recheck SR-01 at 14425b7 found the consolidated read-failure banner hid
its sanitized failure-class recovery instructions. The banner now includes the
existing mapped error sentence in the same assertive text region, with notification
when that error changes. This also applies when an uncertain-write gate takes
precedence over a subsequent failed manual read. Generic exception text is never
rendered; the fixed storage-class messages remain authoritative. Six regressions
cover first read and cached reload, StorageUnavailable and raw I/O, both pages,
a failed reload after an uncertain write, replacement failure guidance and
successful manual recovery without another write. All six fail before the fix
and pass afterward. The original security FAIL remains historical; independent
changed-head rechecking is required.
