---
description: Install, clone, overlay, UpdateInfo.xml, UpdateVerdict, Verify/Repair, delta patches, catalog, safe paths, stock game, and launcher self-update rules.
paths:
  - WarsOfLibertyLauncher/Services/NativeInstallService.cs
  - WarsOfLibertyLauncher/Services/InstallerService.cs
  - WarsOfLibertyLauncher/Services/FolderCloneService.cs
  - WarsOfLibertyLauncher/Services/UpdateService.cs
  - WarsOfLibertyLauncher/Services/UpdateInfoService.cs
  - WarsOfLibertyLauncher/Services/UpdateVerdict.cs
  - WarsOfLibertyLauncher/Services/VerifyService.cs
  - WarsOfLibertyLauncher/Services/UninstallService.cs
  - WarsOfLibertyLauncher/Services/ArchiveService.cs
  - WarsOfLibertyLauncher/Services/RemoteZipIndex.cs
  - WarsOfLibertyLauncher/Services/PayloadFileBlockedException.cs
  - WarsOfLibertyLauncher/Services/InstallBaseGameMissingException.cs
  - WarsOfLibertyLauncher/Services/AuthenticodeCheck.cs
  - WarsOfLibertyLauncher/Services/UpdateNowArg.cs
  - WarsOfLibertyLauncher/Services/DownloadService.cs
  - WarsOfLibertyLauncher/Services/GitHubReleaseDownloader.cs
  - WarsOfLibertyLauncher/Services/DeltaPatchService.cs
  - WarsOfLibertyLauncher/Services/DeltaChainPlanner.cs
  - WarsOfLibertyLauncher/PatchGeneratorDialog.*
  - WarsOfLibertyLauncher/Services/ModRegistry.cs
  - WarsOfLibertyLauncher/Services/ModCatalogService.cs
  - WarsOfLibertyLauncher/Services/CatalogSignal.cs
  - WarsOfLibertyLauncher/Services/ModAssetCacheService.cs
  - WarsOfLibertyLauncher/Services/ModInstallProbe.cs
  - WarsOfLibertyLauncher/Services/ModVersionFingerprint.cs
  - WarsOfLibertyLauncher/Services/ModAutoUpdatePolicy.cs
  - WarsOfLibertyLauncher/Services/AoE3Detector.cs
  - WarsOfLibertyLauncher/Services/SetupPathPatcher.cs
  - WarsOfLibertyLauncher/Services/PrivateKeyHelper.cs
  - WarsOfLibertyLauncher/Services/SafeFolderName.cs
  - WarsOfLibertyLauncher/Services/InstallFolderRules.cs
  - WarsOfLibertyLauncher/Services/LauncherUpdateService.cs
  - WarsOfLibertyLauncher/Services/LauncherUpdateGate.cs
  - WarsOfLibertyLauncher/Services/StartupUpdateGate.cs
  - WarsOfLibertyLauncher/Services/AutoUpdatePolicy.cs
  - WarsOfLibertyLauncher/Services/TestChannel.cs
  - WarsOfLibertyLauncher/ModPropertiesDialog.TestVersions.cs
  - WarsOfLibertyLauncher/Services/Repair/**
  - WarsOfLibertyLauncher/InstallFolderDialog.*
  - WarsOfLibertyLauncher/UninstallDialog.*
  - WarsOfLibertyLauncher/LauncherUpdateDialog.*
  - WarsOfLibertyLauncher/PublishModDialog.*
  - WarsOfLibertyLauncher/Models/LauncherConfig.cs
  - WarsOfLibertyLauncher/Models/InstallManifest.cs
  - WarsOfLibertyLauncher/Models/UpdateInfo.cs
  - WarsOfLibertyLauncher/Models/ModProfile.cs
---

# Install, Update, Verify & Self-Update Rules

## Install pipeline, cloning & UHC model

- **`NativeInstallService` is the only live install path** (download multi-part ZIP -> clone -> flatten `bin\` -> overlay). `InstallerService` is a vestige whose Inno-Setup methods are removed.
- **Byte-faithful install (`RemoveStaleBuildArtifacts` is a deliberate NO-OP):** Never strip `.bak`, `.rar`, `.wav`, or `.xmb` from mod payloads. Patch `deleteList`s in `UpdateInfo.xml` are install-relative paths (e.g. `etc\120a_delete.lst`), never URLs; `ModProfile.CloneFilesRemovedByPatches` cleans base-game files superseded by a snapshot install.
- **Clone integrity gate:** `InstallAsync` aborts loudly (`InstallBaseGameMissingException`) if cloning copies 0 files; `FolderCloneService.CloneAsync` increments `filesCopied++` *inside* the `try` block so skipped/locked files never inflate the count. `LauncherConfig.GetSiblingInstallPaths` excludes `aoe3-tad` (stock game) so cloning doesn't exclude the source itself.
- **Direct payload extraction (`ModProfile.DirectPayloadInstall`):** WoL extracts straight into the install folder without staging a second loose copy in `%TEMP%`.
- **`InPlaceOverlay` vs `IsolatedFolder`:** `InPlaceOverlay` installs ONLY via `InstallModOnlyAsync` (never the clone branch, which stamps `clonedAoe3: true` and authorizes Uninstall to delete the whole folder). For `IsolatedFolder`, `ModInstallProbe.Inspect` requires BOTH the probe/marker AND a base-game engine exe at root (`HasEngineNearby`).
- **UHC decides the install model:** Non-UHC mods locate `.bar`/data via HKLM `setuppath`; UHC-patched mods use the working directory. Mods requiring a private HKLM 32-bit key (`privateSetupPath`, e.g. Napoleonic Era, Struggle of Indonesia) patch/clone via `SetupPathPatcher` + elevated `--write-private-key` (`PrivateKeyHelper`), and remove it on uninstall.
- **`install.userDataPayload`:** Seeds `Documents\My Games\<mod>` from a second release asset strictly **copy-if-absent, never overwrite** (`FileMode.CreateNew`).
- **Safe folder names & destination validation:** Every folder, shortcut, and registry key derived from `displayName` goes through `Services/SafeFolderName.cs` (strips colons etc. — AoE1: HD Edition broke NTFS streams otherwise). Validate destination before downloading via `Services/InstallFolderRules.cs`.
- **Antivirus mid-install:** Surface `PayloadFileBlockedException` (win32 `0x800700E1`/`0x800700E2`) with actionable `AntivirusExclusionDialog`, never a raw `IOException`.
- **Downloads & retries:** All transient network retries + `.part` resume live centrally in `DownloadService.DownloadFileAsync` — never retry user cancellation or permission errors (`DownloadRetryTests`).

## Detection, UpdateInfo.xml & UpdateVerdict

- **Content-based detection, never folder names:** Mods are found by `ModInstallProbe` (`InstallProbeFile` + optional `InstallMarker`); base AoE3 is found by `AoE3Detector.FindAll` probing `age3y.exe` (exclusive to TAD).
- **Stock game (`ModProfile.IsStockGame`, `aoe3-tad`):** Detect-only (`InPlaceOverlay` + `Manual`). Never installed, updated, repaired, or uninstalled (hard-refused by `UninstallService`).
- **`UpdateInfo.xml` resilience:** `UpdateInfoService.IsUsable` treats a well-formed-but-empty manifest as a failed fetch and falls back to the last validated `UpdateInfo-snapshot.xml`.
- **Stale `translations\_originals\` fallback:** `DetectCurrentVersionAsync` falls back to live `stringtabley.xml` if `_originals` matches nothing, then re-syncs `_originals` (`StaleOriginalsFallbackTests`).
- **Manifest recognition:** `InstallManifest` carries `FileHashes`, `EngineFileHashes`, and `KeyFileHashes`. Keep all three maps in sync and re-fingerprint after every patch (after `_originals` snapshot and after deletions).
- **Unrecognized valid `WolPatcher` install stays Play, never Update/Reinstall:** the mod is on disk and playable, and the fallback chain would reinstall it from scratch.
  - When `IsValidInstall == true` and `CurrentVersion == null` (e.g. modified `protoy.xml`/`techtreey.xml` or truncated `UpdateInfo.xml`), `UpdateService` returns the full fallback chain in `PendingDownloads`, `MainWindow.ApplyCheckResult` drops `_pendingDownloads` and keeps `PrimaryAction.Play`.
  - **`UpdateVerdict.Evaluate`** checks `string.IsNullOrEmpty(current)` **before** `PendingDownloads.Count > 0` for `WolPatcher`, returning `UpdateOffer.VersionUnknown` (never `UpdateAvailable`). **`UpdateVerdict.HasUpdate`** counts `VersionUnknown` only for `GitHubReleases` (in-place re-overlay stamps the version), never for `WolPatcher` — pinned by `UpdateVerdictTests.THE_ONE_THAT_MATTERS_WolPatcher_UnknownVersionWithFallbackPendingChain_IsNotAnUpdate`.
- **Version pin (`ModState.PinnedVersion`):** Pauses update prompts when matching `CurrentVersion`; ignored when stale.
- **Background auto-update (`AutoUpdateMods`, off by default):** Governed by `Services/ModAutoUpdatePolicy.cs` — never runs while playing, in a room, or when `!VersionKnown`.

## GitHubReleases, delta patches & split payloads

- **`followLatest` (`update.github.followLatest`):** Resolves newest stable release; cache (`LastKnownLatestVersion` + `LatestReleaseETag`) is tied to `ModState.LatestReleaseRepo` and discarded on repo migration.
- **Test versions ("Receive test versions", `ModInstall.TestVersions`, off by default, per copy):** `Services/TestChannel.cs` alone decides what is offered, by publication date and never by comparing tags. Only `followLatest` mods without external hosting (`TestChannel.Available`).
  - `LastKnownLatestVersion` is always the stable one; the newest test one is `LatestTestVersion`. The channel never writes `PinnedVersion` or `targetReleaseTag`: whoever pinned a version by hand stays there.
  - **Nothing of the channel is installed by itself** (`ModAutoUpdatePolicy`, verdict `TestVersion`), the way back to the stable one included. A stable fix is offered once (`DeclinedStableVersion`). The notification feed only knows stable versions, so it is ignored for a mod with the switch on.
  - The releases list is read only with the switch on, with its ETag. A new copy always starts on the stable version.
  - Leaving a test version runs `BaseFilesRestore` (own-folder installs only): the base game's files it had changed come back from the player's AoE3, with a backup. A `.XMB` twin comes only from the folder its `.xml` came from. What could not come back is said at the end (`StatusBaseFilesLeft`): Verify takes those bytes for the game's own afterwards.
  - To play the whole road, `AOE3ML_GITHUB_URL` (harness only, this machine only) points the launcher at a fake GitHub.
- **Asset picking (`GitHubReleaseDownloader.PickAssetIndex`):** Patch assets are excluded BEFORE picking the full payload `.zip` (prevents wiping a mod with a small delta zip). Split payloads (`<name>.zip.001`, `.002`, ...) must stay strictly ordered.
- **CRC fingerprinting (`ModVersionFingerprint` + `RemoteZipIndex`):** Identifies detected `GitHubReleases` installs via HTTP range reads of remote zip central directories. Unstamped detected installs still offer Update (in-place re-overlay stamps `LastKnownVersion`).
- **Delta patches & patch-only releases (`DeltaPatchService` + `DeltaChainPlanner`):** Opt-in shortcut with guaranteed full-payload fallback. `DeltaChainPlanner` picks the cheapest baseline (`BaselinePolicy.Any` vs `TargetOnly`). The paths of a patch are the install's: the generator takes off the folder each zip is wrapped in with the installer's own `ResolvePayloadPrefix`, and `StartsWhereTheInstallDoes` refuses a published patch that kept it (it used to add files where the game never looks, or delete the whole mod). Two equal zips write nothing.
- **GitHub asset digest verification:** Every GitHub download verifies against the published SHA-256 digest when present (`GitHubDigestTests`).

## Verify & Repair

- **`VerifyService`:** Real per-file SHA-256 pass against `install-manifest.json` (`FileHashes` + `EngineFileHashes`).
- **Repair flow (`RepairInstallAsync` / `InstallModOnlyAsync`):** Verifies first; skips download if intact; downloads only damaged files when supported or re-lays overlay otherwise. Re-applies active community addons ONLY for re-laid files (`AddonRelaidReapplyTests`), preserves/re-applies active translation, and never leaves a half-broken install.
- **Multi-install copies (`ModState.OtherInstalls`):** Inactive copies live in `OtherInstalls` (deduped, never hard-deleted). One long-running op at a time (`_operatingModId`), runs in background while user can switch and play another mod.

## Catalog, config & asset caching

- **`LauncherConfig` is per-mod:** Real state lives in `mods[modId]`. Legacy flat fields migrate on `Load()`. Writes are atomic (`LauncherConfig.WriteWhole` under `SaveLock`, `ConfigSaveTests`).
- **Prime catalog from cache BEFORE resolving active mod** in `MainWindow` ctor so the saved active mod always opens immediately (`ModRegistry.RefreshFromCatalogAsync` reconciles later).
- **Mod asset disk cache (`ModAssetCacheService`):** Only installed mods, the active dashboard mod, and any operating mod cache images to `mod-assets\`; others paint live from catalog URL. Stale-while-revalidate using `{modId}-{role}.meta` sidecars (`{ url, etag }`). GIFs animate ONLY in the detail screenshot gallery (`<= 5 MB`, max 8).
- **Catalog/image live refresh:** Refreshes on startup/periodic/window-activated triggers gated by `CheckUpdatesOnStartup`. While the notification server names the catalog's commit, the catalog is read only when that changed, at once and again 6 min later (GitHub's file copies last 5) (`CatalogSignal`, `LauncherConfig.CatalogCommit`); without it, or offline, every 15 min as before. The refresh buttons always read it. The commit is a signal and never part of an address: the catalog says where mods are downloaded from.

## Launcher self-update & startup update gate

- **Verify before swap (`LauncherUpdateService`):** Checks SHA-256 (from GitHub digest or `SHA256:` line in release body) AND **same-signer Authenticode subject** (`TryGetAuthenticodeSubject` -> `CN=Gorgorito`), then atomic swap with `.old` rollback.
- **Staging filename is `<running exe>.new`** (never a hardcoded name like `WarsOfLibertyLauncher_new.exe` — that trapped renamed copies).
- **ETag pairing:** Cache `launcherReleaseETag` TOGETHER with `launcherReleaseTag` (never send `If-None-Match` when the cached tag is older than the running binary — `LauncherUpdateServiceTests.THE_ONE_THAT_MATTERS_TwoCopiesSharingAConfigEachGetTheTruth`).
- **Startup gate (`StartupUpdateGate` + `AutoUpdatePolicy`):** Always-on auto-update before main window opens for published single-file `.exe`s. Three hard refusals: developer/build-output builds (`*.deps.json`/`*.runtimeconfig.json` beside exe), Debug/debugger, or `--no-update-gate`. Anti-loop latch (`MaxAttemptsPerTag`) prevents infinite re-downloads; failed checks never masquerade as "up to date".
- **Per-mod catalog notes:** Hundred Days (`randommapstringso.xml`, English base), Fire and Reform DE (`Startup/uhc.cfg`, `UHC.dll`), AoE1 HD Edition (colon in name -> `SafeFolderName`), The Ancient Age (uses cloned `age3y.exe`), The Ottoman Empire, AoE3 Unleashed Reloaded, Italy and Africa Expansion HD (keep the dates of its files; its maps come in `userdata.zip`) — all live as data in the catalog repo.
