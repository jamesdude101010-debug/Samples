# Bug report

## Phase 1.2.1 (2026-12-01)
Pipeline audit. No application code changed.

| ID | Severity | Finding | Fix | Verified |
|---|---|---|---|---|
| W01 | Blocker (pipeline) | Compiled-XAML check used a one-byte text search; .NET resource names are UTF-16, so a good build would fail | UTF-16 search | Reproduced and rechecked on a real assembly with equivalent names; not on WPF output |
| W02 | Preventive | SDK detection and Windows PowerShell 5.1 error output | Error stream handled separately | Not reproducible without 5.1 |
| W03 | Preventive | Release check could be confused by temporary WPF project files | File selected by exact name | Passed on stand-in; WPF behaviour unconfirmed |


## Phase 1.2 (2026-12-01)
No new application bug was confirmed. Nothing has run on Windows, so this does not mean none exist.

| ID | Where | Finding | Fix | Verified |
|---|---|---|---|---|
| P01 | Test runner | Private test methods were not discovered; tests with parameters or unsupported return types were not rejected with a clear failure | Runner rewritten; 30 s timeout; summary line | Four planted bad tests all fail with exit 1 |
| P02 | Tests (preventive) | Short Windows temp paths such as `RUNNER~1` could make path comparisons fail | Temp root is expanded | Not observed; needs Windows |
| P03 | Repository (preventive) | Without `.gitattributes`, Git on Windows could rewrite line endings in test PDFs | PDFs and images marked binary | A CRLF copy of the sources passed on Linux; no Git checkout tested |
| P04 | Test output (preventive) | Number format depended on the system language | Invariant culture | Passed with a German locale on Linux |
| P05 | New B10 test | A race in the test itself gave 5 calls instead of 4 | The view model captures the check function when a check starts | 15 repeated runs passed |
| P06 | New automation ID markup (preventive) | `StringFormat=Nav_{0}` was unquoted inside a binding, a risk for XAML compilation | Quoted | Text check only; XAML never compiled |
| P07 | New `ci-test.ps1` | After a failed test build, the previous run's `test-summary.txt` remained | Removed at start | Reproduced and rechecked with PowerShell 7.4 |
| P08 | New `ci-package.ps1` | `build-info.json` would record an empty script-test flag | Value converted correctly | Rechecked with PowerShell 7.4 |

P05 to P08 were introduced during this phase and fixed before delivery.
Added tests: rules behind B05, B07, B10 and B14 and theme resolution (5), plus pipeline contracts (4). The WPF wiring behind those fixes is still untested.

## Phase 1.1

None of these were seen in a running app: the WPF app has never run. They were found by auditing the code.
"Verified" states how far each fix has been checked.

- **Reproduced:** a test failed on the Phase 1 code and passes now (Linux).
- **Tested:** a test passes on the fix; it was not run against the old code.
- **Review only:** fixed in WPF code that has not been compiled or run.

| ID | Severity | Bug in Phase 1 | Fix | Verified |
|---|---|---|---|---|
| B01 | High | Minimum window 900x600 is larger than some scaled screens (1920x1080 at 200% is 960x540 before the taskbar) | Minimum 800x480; window limited to the work area | Tested: sizes and markup values only; screen behaviour is review only |
| B02 | Medium | "Could not be saved" warning was erased when the file open finished | Old message cleared before opening, not after | Reproduced |
| B03 | Medium | Session saved only once. If Windows shutdown was cancelled, later layout and open-document changes were lost | Saving can repeat | Reproduced (view model) |
| B04 | Medium | A settings or recents file locked by another program was renamed as "corrupt" and older data used | Retries; only bad content is set aside; clear warning | Reproduced on Linux file locks; Windows not verified |
| B05 | Medium | In a narrow window, dragging one splitter permanently saved the other panel's temporarily shrunk width | Only the dragged panel is saved | Review only |
| B06 | Medium | Primary button text was hard to read on hover (calculated 2.26:1 light) and while pressed (1.70:1) | Light translucent tints | Tested: colour calculation, not seen on screen |
| B07 | Low | Closing a maximized window while minimized forgot it was maximized | Last non-minimized state kept | Review only |
| B08 | Low | Home panel showed an outdated open-document count after closing tabs | Panel refreshes when tabs change | Reproduced |
| B09 | Low | A saved window could be restored larger than the available screen | Size limited on restore | Tested: size calculation only |
| B10 | Low | Each opened file started another full "is it missing?" check over all recents | Outdated checks stop | Review only |
| B11 | Low (possible) | Drop overlay could stay visible after the pointer left quickly | Hidden on every drag-leave; drag-over shows it again | Review only; check for flicker on Windows |
| B12 | Medium | A file check that never returned (such as a dead network drive) blocked every later open | 20-second limit with a message | Tested |
| B13 | Low | An unexpected error checking one file abandoned the rest of the selection | Errors handled per file | Reproduced |
| B14 | Low | Every Windows setting-change message reloaded the theme | Reloads only on change (always in high contrast) | Review only |

### Defects in tests and tools
| ID | Defect | Fix | Verified |
|---|---|---|---|
| T01 | The test runner silently ignored static tests and would report an `async void` test as passed | Runs static tests; rejects `async void` | Planted examples of both now fail |
| T02 | The old Windows self-test did not check dependencies, build, run unit tests, or launch the app the normal way | Script rewritten | Script logic tested with PowerShell 7.4 on Linux; never run on Windows |
| T03 | The in-app test expected a fixed window size after restart and would fail wrongly on a small or scaled screen | Compares with the saved size | Review only |

### Preventive change (no confirmed bug)
The menu item template no longer changes a column width from a trigger. This removes a construct I could not verify without WPF.
