# NX Extractor for Android

Android port of [siriusgoldsmith/NxExtractor](https://github.com/siriusgoldsmith/NxExtractor) v1.8.1 (MIT).
Extracts ExeFS, RomFS (update applied), DLC RomFS and `control.nacp` + icons from NSP / NSZ / XCI / XCZ and
Switch 2 `.nup` dumps. **Bring your own `prod.keys`** (and optionally `title.keys`) from your own console.
No keys or game content are included. Use it only with games you own.

## What is shared and what is new

- `Extractor.cs`, `Ncz.cs`, `Nup.cs`, `Lang.cs` are the original extraction code, **unchanged**: (copied byte-for-byte from upstream).
- `NxFormat.Android.cs` replaces the Windows `NxFormat.cs`. `.nx` files need the Windows-only `nxformat.dll`,
  so they report "not supported" here.
- `MainActivity.cs`, `InputResolver.cs`, `AndroidProgress.cs` are the new Android UI and storage glue.
- Not ported: the Convert tab (XCI/NSZ/NSP/NX conversion), the Firmware tab, `.nx` extraction.

## Build

Requires the .NET 10 SDK and the Android workload.

```
dotnet workload install android
dotnet publish -c Release -f net10.0-android -p:AndroidPackageFormat=apk
```

Or push these files to GitHub, put `build.yml` at `.github/workflows/build.yml`, and run the **Build APK** workflow; download the APK from the run's artifacts.
(Each CI build uses a fresh signing key, so install updates by uninstalling the old build first, or add your own
keystore to the workflow.)

## Using it

1. **Import prod.keys** (and title.keys if you have it). They are stored in the app's private folder.
2. Pick the base game, update and DLC files.
3. Tap **Extract**. Keep the screen on for big files (the app asks Android to).

Output folder: by default the app's own folder (`Android/data/com.nxextractor.android/files/extracted`).
On Android 11+ other apps cannot browse that, so tap **Grant all-files access** to save to
`/storage/emulated/0/NxExtractor` instead.

## Notes

- Input files are opened in place via a `/proc/self/fd` symlink (no copy). Providers that can't seek
  (some cloud drives) are copied into the app cache first, which needs free space equal to the file.
- NSZ/XCZ decompression writes a temporary NCA into the output folder (`.nxextractor_tmp`), so leave room for it.
- Large extractions are heavy on battery and storage; a phone may throttle.
