# Native messaging architecture (design — not implemented yet)

```
 Chrome / Edge ──(MV3 service worker)── chrome.runtime.connectNative("com.swiftfetch.host")
        │  stdio: 4-byte little-endian length + UTF-8 JSON (max 1 MB host→browser per Chrome limits)
        ▼
 SwiftFetch.NativeHost.exe  (tiny, launched BY THE BROWSER, one per connection; no UI, no engine)
        │  named pipe  \\.\pipe\SwiftFetch.<user-sid>   (ACL: current user only)
        ▼
 SwiftFetch.App (single instance)  → BrowserBridgeServer → DownloadEngine
```
Why a relay host: the browser must be able to start it even when the app is closed; it then launches the app (`--background`) and waits for the pipe.

**Registration (per user, no admin):** manifest `com.swiftfetch.host.json` with `allowed_origins` = the Chrome extension id; Edge reads the same
mechanism from its own registry location. Written by the installer to `HKCU\Software\Google\Chrome\NativeMessagingHosts\…` and
`HKCU\Software\Microsoft\Edge\NativeMessagingHosts\…`. (Both keys must be tested on real browsers.)

**Protocol v1 (JSON, every message `{ "v":1, "id":"<uuid>", "type":"…", … }`, replies echo `id`):**

| type | direction | payload |
|---|---|---|
| `hello` / `hello.ok` | ext→host | `{extVersion, browser}` → `{hostVersion, appRunning, minExtVersion}`; version mismatch ⇒ `error.version` |
| `download.add` | ext→host | `{url, referrer, fileName?, userAgent, cookies?, headers?, size?, mime?, silent?, category?}` → `{ok, downloadId}` or `error.*` |
| `download.query` / `download.event` | both | state/progress push for the popup |
| `media.list` | ext→host | detected media variants (`url, quality, container, kind`) for the video panel |
| `settings.get/set` | both | interception rules & file-type list kept in sync |
| `ping` | both | keep-alive / reconnect detection |

**Privacy rules:** cookies/headers are sent only for the specific URL being captured and only when the user's setting allows; nothing about
unrelated browsing is ever transmitted; messages are schema-validated on both ends; unknown `type`s are rejected, not ignored.
**Failure handling:** host not installed → popup says so with install link; app not running → host starts it and retries; pipe lost → extension
reconnects with back-off and replays nothing (downloads are idempotent via `id`); when interception fails the browser's own download proceeds.
