# Windows GitHub Releases updater

Sukun for Windows 1.3.0 ships the rebuilt Lottie exercise set and the calm, opt-out GitHub Releases updater. It is deliberately different
from the macOS `.app` updater: Windows downloads the existing self-contained `SukunSetup.exe` and
hands it to the per-user installer.

## Flow

1. Check `https://github.com/kolesar/sukun-win/releases/latest/download/latest.json`.
   If the manifest is absent, fall back to the GitHub Releases API once.
2. Compare the release semantic version with the running assembly version.
3. Show the available version and release notes in **About → Software updates**.
4. On **Download & install**, stream `SukunSetup.exe` to
   `%LOCALAPPDATA%\Sukun\updates`, verify SHA-256 and byte size, then start:
   `SukunSetup.exe --silent --no-launch`.
5. Sukun exits so the installer can replace the running files. User data and shortcuts are preserved
   by the installer.

## Trust and safety

- HTTPS only, with a host allowlist for `github.com` and GitHub release-asset hosts.
- Streaming SHA-256 verification; size check when the release exposes it.
- No silent install from a background check: installing requires the explicit button.
- The installer is currently **not code-signed**. SHA-256 detects corruption and accidental
  mismatches, but not a compromised repository. Code signing is the next security step.
- Auto-check is opt-out and runs at most once per app start (the app itself is normally long-lived).

## Manifest

At release time `scripts/build-setup.ps1` produces the installer; the release process uploads a
`latest.json` asset next to it:

```json
{
  "version": "1.3.0",
  "releaseNotes": "...",
  "releaseURL": "https://github.com/kolesar/sukun-win/releases/tag/v1.3.0",
  "downloadURL": "https://github.com/kolesar/sukun-win/releases/download/v1.3.0/SukunSetup.exe",
  "sha256": "...",
  "fileSizeBytes": 72008192
}
```

The updater is implemented in `src/Sukun.App/Services/WindowsUpdateService.cs`, with the check
surfaced from `AppHost` and the About page.
