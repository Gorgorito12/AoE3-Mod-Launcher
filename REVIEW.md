# Review instructions

This launcher writes into people's game folders and replaces its own `.exe`. The worst a bug can do
here is lose a player's files or leave them with a launcher that can no longer update itself.

## Always Important

- **Player files.** Deleting or overwriting saves, decks, recordings or settings under
  `Documents\My Games`. The most the launcher does is rename a folder to a dated backup.
- **Writing in the wrong place.** A file, shortcut or registry key outside the mod's own install, an
  archive entry that resolves outside its folder, or a name that skips `SafeFolderName`.
- **Any change to stock Age of Empires III** (`ModProfile.IsStockGame`), which the launcher only
  detects and starts.
- **Self-update.** Weakening the hash or same-signer check, or a version stamp that makes the
  launcher offer itself the same update again.
- **Ratings.** A match counted twice or for the wrong player, or a rating shown when its owner hid it.
- **Openings to the outside.** An external or mod-supplied URL that does not go through `SafeUrl`, a
  process that does not start through `HarnessMode.Start`, or a session token in a log or export.
- **A hang.** Network, disk or registry work on the UI thread.

## How to report

- Give the file and line, and what a player would do to hit it.
- If a bug is part of a pattern, list every place it happens.
- Read the file in `.claude/rules/` that covers the code before calling something wrong: several odd
  choices are deliberate and explained there.
- When a fix has no test that would have caught the bug, say so.

## Leave out

- `docs/design/design_*` (prototypes kept as they were delivered) and `docs/reference/` (history).
- What a test already checks, such as untranslated text or ASCII-only scripts.
- Style and naming are nits: five at most.
- On a second review, only what changed since the first.
