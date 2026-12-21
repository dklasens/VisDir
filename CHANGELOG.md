# Changelog

All notable changes to VisDir are documented here. Format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [1.3.2] - 2026-12-22

- Compatible reports the disk usage of files that Windows compresses with Compact OS or `compact /exe`. These files previously appeared as 0 bytes.
- Compatible measures a hardlinked file again when its names report different sizes, because Windows can leave an old size on the names a file was not written through. A scan that contains only the outdated name still shows the size Windows lists for it.
- Fast NTFS counts Windows-compressed contents as file data instead of an alternate stream. Totals are unchanged, and `--diff` now compares these files between engines.
- Fast NTFS reads an unreadable file record again before falling back to Compatible for the whole drive. A record that stays unreadable still triggers the fallback.
- The local debug log records the engine, any fallback reason and the time spent in each scan phase. Scanned paths are not included.

## [1.3.1] - 2026-12-02

- Browsing and ordinary folder scans run with the launching user's permissions. Windows requests administrator approval for the Fast NTFS worker on a local NTFS drive. Cancelling the prompt leaves VisDir open.
- After a per-machine in-app update, the desktop shell opens the new window as the desktop user and the updater waits for that window to report a healthy start.
- The Compatible badge and folder total explain that they cover default file data and exclude alternate streams and directory indexes.
- Compatible checks sparse-file allocation by handle. If Windows has buffered a write and still reports zero physical allocation, scan details identify the file for a rescan. Cloud placeholders and reparse points keep their enumeration-only path.
- Cross-engine verification recognises NTFS directory listings' aligned sizes for data stored inside an MFT record. The report shows the adjustment separately and continues to check file identity, paths and unexplained allocation differences.

## [1.3.0] - 2026-12-02

- The window title shows **VisDir 1.3** on the drive picker and while scanning or browsing.
- Large folders open subsequent contents pages using saved positions. Filtering keeps every match in size order and stores just one position per page.
- Deeply nested scan results load with a running count of pending children, eliminating repeated walks of the directory stack during snapshot validation.
- The x64 MSI now declares its architecture to Windows Installer.

## [1.2.8] - 2026-10-29

### Accuracy and architecture

- Resolve MFT attribute-list extents and reject incomplete reads or malformed in-use records; use cancellable asynchronous reads and report fallback reasons.
- Preserve real hardlink aliases, full 128-bit file identities and 64-bit volume identities; share deterministic allocation attribution between engines and selected subfolder scopes.
- Include directory alternate streams and distinguish stream and metadata allocation from ordinary data.
- Centralize scanner selection and fallback in `ScanCoordinator`; publish immutable snapshots with completeness, diagnostics, and phase timings.
- Add compact version 3 snapshots with version 2 read compatibility.
- Compare every path bidirectionally in `--diff`, reconcile aggregate totals, and report partial/fallback verification as inconclusive.

### Responsiveness and browsing

- Fix large scans appearing stuck at "Loading results": batch snapshot writes without per-field flushes, buffer the complete pipe response, and show accurate loading percentages and counts.
- Request administrator access once when the app opens, before showing the window; Automatic NTFS drive scans then use the direct MFT reader without a second UAC prompt. Cancelling startup UAC closes the app quietly.
- Keep scanning in a separate worker process with inherited permissions, authenticated pipe transfer, and cancellation throughout loading and initial layout. Headless CLI and test workers do not prompt.
- Prevent stale results from replacing newer scans and release scan/view caches together.
- Bound chart rendering, including zero-byte cloud folders; page large lists and expose every filter match and smaller object.
- Correct progress scaling and directory-overhead geometry; rescan the viewed folder and preserve navigation.
- Query drives off the UI thread, bound brush caches, clarify keyboard navigation, and expose an Open in Explorer action.
- Add end-to-end view timing logs and reproducible real-folder/synthetic pipeline benchmarks.

### Update safety

- Replace only manifest-owned files, preserve unrelated portable-installation content and locally modified originals, and roll back touched files after failed startup.
- Load Windows PowerShell's built-in signature-verification module explicitly and hash through .NET so inherited PowerShell 7 module paths cannot break updates.
- Preserve the startup health-check handoff when an older updater launches the newly elevated app.

### Validation

- Add scanner extent/alias/accounting regressions, immutable snapshot and legacy-format checks, bounded UI and real WPF checks, broker process/cancellation tests, and updater preservation/rollback tests.

## [1.2.7] - 2026-09-09

### Fixed

- **In-App Self-Update UAC Elevation**:
  - Restored the missing `Test-AccessDenied` PowerShell function in the update helper script, resolving a fatal `CommandNotFoundException` that silently aborted updates for MSI/`Program Files` installations when requesting UAC elevation.
  - Pre-created the update candidate folder with `New-Item -ItemType Directory` before copying payload files, preventing `Copy-Item` container-to-leaf corruption errors.
  - Added `Move-ItemWithRetry` with backoff retries to absorb transient antivirus / Windows Defender scan locks during the atomic directory swap.
  - Extended `EnsureSecureTempRoot()` ACL to grant `BuiltinAdministratorsSid` full control so elevated update helpers can access the plan and staging payloads.
  - Added failure logging in the update script's catch block to `%TEMP%\VisDir\Updates\apply-update.log` and graceful fallback to relaunching the installed application if the UAC prompt is declined.
  - Added unit tests in `UpdaterDownloadTests` covering `Test-AccessDenied` error detection and full directory swap execution.

## [1.2.6] - 2026-09-09

### Added

- **Harmonic Palette & Folder-Tree Gradients**:
  - Replaced the static hue array with a dynamic harmonic chord system for top-level branches, avoiding monochromatic adjacent sectors.
  - Introduced hierarchical angular gradients across branch sectors: subfolders smoothly fan out across the sector in harmonious hue transitions matching directory structure.
  - Added radial depth luminance progression (depth 1 anchor to luminous outer rings) and subtle analogous temperature drift with depth.
  - Added sibling micro-contrast to clearly delineate adjacent subfolders in the same ring.
  - Dynamic center disk readout: hovering over any sunburst wedge now illuminates the center size readout in that wedge's specific gradient color.
- **Windows Token Privilege Management (`SeBackupPrivilege`, `SeRestorePrivilege`)**:
  - Implemented `TokenPrivilegeManager` to enable Windows backup privileges on process tokens, allowing elevated scans to read restricted system locations with backup semantics.
  - Integrated into `GenericScanner`, `NtfsMftScanner`, and the CLI worker.
- **Interactive Elevation & Permission UX (DaisyDisk style)**:
  - Upgraded `ScanWarningBadge` into an interactive amber button with detailed permission explanations and one-click relaunch as Administrator with the Fast NTFS engine.
  - Added informative hover tooltips to `EngineBadge` and `ScanWarningBadge` explaining Fast NTFS (raw MFT) vs. Compatible (directory traversal) scan contracts.

## [1.2.5] - 2026-09-09

### Fixed

- In-app updates no longer require a code-signing certificate that was never
  provisioned: Authenticode is enforced only when the running build is itself
  signed (bootstrap-consistent trust, mirrored in the elevated helper).
  Unsigned installs update on checksums-manifest integrity; shipping a signed
  release with a pinned thumbprint raises the gate automatically.

- Release pipeline signs binaries and the MSI when `WINDOWS_SIGNING_PFX_B64`
  (+ optional `WINDOWS_SIGNING_PFX_PASSWORD`) secrets are configured; without
  a certificate builds stay unsigned.

## [1.2.4] - 2026-09-09

### Fixed

- Both engines bill recall-marked but resident files instead of zeroing them.
  Seen live: a 189 GB game install carrying `RECALL_ON_OPEN` with fully
  allocated runs was hidden to 0 bytes by the placeholder rule. Allocation
  numbers are on-disk truth; dehydrated placeholders already report 0 either
  way, so both engines now agree with Explorer and each other.
- Split-namespace names merge by rank across extension records: a base record
  holding only a DOS-mangled `$FILE_NAME` (`CALLOF~1`) adopts the WIN32 name
  from its extension instead of rendering the mangled name.

## [1.2.3] - 2026-09-08

### Fixed

- Updater download genuinely fixed: v1.2.1 chased concurrent temp paths, but
  the full progress bar showed the bytes always landed and the failure came
  after — at the final rename, which needs DELETE access that a just-finished
  antivirus/indexer scan withholds. The artifact is now verified and used in
  place (no rename); lock retries cover slow scans (sharing and denied,
  ~11 s envelope); the finished archive is cleaned up after staging.
- Download failures now log type, HResult and stack to
  `%TEMP%\VisDir\Updates\download-error.log` and show the error kind in the
  dialog, so any recurrence is diagnosable without guessing.

## [1.2.2] - 2026-09-08

### Fixed

- FAST NTFS no longer bills `$BadClus` at volume size (1.9 TB phantom):
  record #8 is zeroed unconditionally after the extension fold. Its `$Bad`
  stream is named, so it never sets the sparse flag that gated the old guard,
  and fold ADS-summing could resurrect bytes past a pre-fold guard.
- FAST NTFS no longer silently drops the MFT tail: a short pipelined read
  falls through to the synchronous resume, and unexpected short/failed reads
  fail closed into the generic fallback instead of presenting a partial tree.
  Record-key collisions are now counted (`MFTSTAT dup=`).

## [1.2.1] - 2026-09-08

### Fixed

- Updater no longer fails with "being used by another process" when two
  downloads overlap (second instance, reopened dialog, cancel-then-retry):
  each attempt writes a unique partial path, the dialog refuses re-entrant
  downloads, and file open/move ride out transient locks (AV/indexer) with
  retries. Stale partials older than two days are swept at download start.

## [1.2.0] - 2026-09-08

### Fixed

- MFT engine no longer drops cloud-placeholder subtrees (OneDrive/Dropbox):
  descent is gated on the reparse tag (mount point/symlink only), and the tag
  is plumbed through `MftEntryInfo.ReparseTag`.
- Sparse and compressed files report on-disk bytes (offset `0x40`) instead of
  the hole-inclusive VCN range; `$BadClus` zeroing kept as a sparse-only guard.
- Closed an unsigned-overflow out-of-bounds read in the resident bounds checks;
  fixup derives the sector stride from the record instead of assuming 512 B.
- Hardlinked files take name and parent from the same `$FILE_NAME`; DOS 8.3
  names no longer inflate the link count; extension records fold name/parent.
- Generic engine attributes hardlinks deterministically (lexicographically
  first path keeps the bytes); placeholder handling no longer depends on
  per-process disguise luck; extd-class downgrade is scoped per volume.
- MFT failure falls back to the generic engine instead of exiting with code 3.
- Snapshot reader clamps `childCount` against nodes remaining (no giant
  preallocation from a crafted file). `SizeFormatter` gains TB/PB.

### Performance

- Elevated scans run in-process (no child + snapshot round trip); worker
  snapshots load with `recomputeTotals: false`; deleted MFT slots skip parsing.
- Generic per-worker buffers drop from 1 MiB to 64 KiB; `$MFT` handle uses
  `SEQUENTIAL_SCAN`.
- Navigation layouts run off the UI thread with stale-sequence abandon;
  search reconciles in bulk under a 1000-item cap.
- Benchmark measures the dictionary sink with deleted/extension records and
  per-phase timing; `--diff` tolerance tightened 5% to 1% with the engine
  accuracy contract documented (MFT counts index + ADS, generic unnamed
  `$DATA` only).

## [1.1.1] - 2026-09-07

Incremental release: lighter scans, cleaner chart, harder updater.

### Performance

- Cap scanner thread-local buffers at 4 MiB (were 16 MiB, never released).
- Size the MFT entry dictionary from the volume instead of a fixed 1M buckets;
  count files/folders inline rather than re-enumerating millions of entries.
- Replace per-file cross-core atomics and the single shared hardlink-dedup map
  with thread-local tallies and sharded dedup.
- Throttle MFT progress reports to 4 Hz; fold extension-record merges in one
  pass instead of up to eight sweeps.

### UI / UX

- Remove wedge labels from the sunburst; the center readout plus the contents
  list already carry names and sizes.
- Fix the scan progress bar: it now sweeps on real MFT-read progress and shows
  a live marquee with file/folder counts otherwise, instead of sitting near
  zero for whole folder scans.
- Cap sunburst layout to the six visible rings (was: whole subtree on the UI
  thread); drill-in animation snaps on charts over ~1500 nodes.
- Debounce the contents-list filter, drop per-row gauges, release the full
  scan tree when returning to the landing view.

### Correctness

- Saturate `TreeOps` totals instead of wrapping on overflow.
- Iterative `FsNode` path building with ownership guards; snapshot reader
  validates counts, flags and aggregates; writer supports non-seekable streams.
- MFT engine now matches the compatible engine on cloud placeholders, symlinks
  and offline files, and prunes whole-volume results to the requested subpath.

### Security

- Updater verifies Authenticode signatures (pinned thumbprint, fails closed)
  and cross-checks the published checksums manifest as a second channel.
- Elevated update helper runs from an ACL'd temp root with a validated plan;
  scanner CLI validates `--out`/`--mftprobe` arguments.
- Release workflow pins all actions to commit SHAs and splits build
  (`contents: read`) from publish (`contents: write`).

## [1.1.0] - 2026-08

- In-app auto-updater with GitHub release discovery and atomic restart.
- See GitHub Releases for earlier notes.
