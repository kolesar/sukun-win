# Windows release process

Sukun for Windows uses a tag-driven GitHub Actions release.

## Automatic release

1. Bump `<Version>` in `Directory.Build.props`.
2. Update `README.md`, `docs/`, and the guided-exercise screenshot.
3. Run the local checks:
   ```powershell
   dotnet run --project tests/Sukun.Tests/Sukun.Tests.csproj
   Sukun.exe --uitest .\artifacts\uitest
   ```
4. Commit and push `main`.
5. Create and push a matching tag:
   ```powershell
   git tag v1.2.1
   git push origin main --tags
   ```

The `.github/workflows/release.yml` workflow then:

- builds the self-contained `SukunSetup.exe`,
- runs the 127-test core suite,
- computes SHA-256 and byte size,
- writes `latest.json` for the in-app updater,
- creates the GitHub release and uploads both assets.

The updater reads:

```text
https://github.com/kolesar/sukun-win/releases/latest/download/latest.json
```

and verifies the installer SHA-256 before launching it.

## Manual fallback

If Actions is unavailable:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build-setup.ps1
```

Then create the release manually and upload:

- `artifacts/SukunSetup.exe`
- `artifacts/latest.json`

`latest.json` must contain `version`, `releaseURL`, `downloadURL`, `sha256`, and
`fileSizeBytes`. The release tag must match the version with a leading `v`.
