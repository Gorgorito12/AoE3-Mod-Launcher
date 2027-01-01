---
description: UI architecture, unified Library, design handoffs, glass/accent theme, chrome/titlebar, animation clocks, ClearType, layout storms, UiScale, and settings/notification UI rules.
paths:
  - WarsOfLibertyLauncher/MainWindow.*
  - WarsOfLibertyLauncher/App.xaml*
  - WarsOfLibertyLauncher/Controls/**
  - WarsOfLibertyLauncher/Styles/**
  - WarsOfLibertyLauncher/LauncherSettingsDialog.*
  - WarsOfLibertyLauncher/ModPropertiesDialog.*
  - WarsOfLibertyLauncher/ThemedConfirmDialog.*
  - WarsOfLibertyLauncher/Services/Notification*.cs
  - WarsOfLibertyLauncher/Services/BellReminder.cs
  - WarsOfLibertyLauncher/Services/NoticeText.cs
  - WarsOfLibertyLauncher/Services/FeedNews.cs
  - WarsOfLibertyLauncher/Services/SavedNotices.cs
  - WarsOfLibertyLauncher/Services/ToastRouting.cs
  - WarsOfLibertyLauncher/Localization/Strings.Toasts.cs
  - WarsOfLibertyLauncher/Services/GlassTheme.cs
  - WarsOfLibertyLauncher/Services/EffectsGovernor.cs
  - WarsOfLibertyLauncher/Services/LayoutStormDetector.cs
  - WarsOfLibertyLauncher/Services/ModAccent*.cs
  - WarsOfLibertyLauncher/Services/TextScale.cs
  - WarsOfLibertyLauncher/Services/ScreenTrace.cs
  - WarsOfLibertyLauncher/Services/ScreenRoom.cs
  - WarsOfLibertyLauncher/Services/LayoutAudit.cs
  - docs/design/design_*/**
---

# UI, Layout, Theme & Window Chrome Rules

## Unified Library & main shell

- **Library and Workshop are ONE tab (design 68a, `docs/design/design_base_launcher`):** `TopTabMods` is hidden and `SwitchTopTab(TopTab.Mods)` lands on the Library. `MainWindow` is three rows: title bar (`36` / compact `34`), nav (`54` / compact `42`), content.
- **Nav order vs opening tab:** `LauncherConfig.TopTabBarOrder` controls bar order (default Library · Multiplayer); first entry of `TopTabOrder` controls which tab opens first.
- **`LegacyPlayContent` / `ActionPanelControl` is `Collapsed`:** Setting `Visibility` there paints nothing on screen. Only what `SetPrimaryAction` / `RefreshLibrary*` mirrors into the dashboard is live UI.
- **Library context menu (`MainWindow.Library.cs`):** Show `LibUpdate` ONLY for `WolPatcher`/`GitHubReleases` when `state.Status == UpdateAvailable`, and guard the click with `if (_primaryAction == PrimaryAction.Update)` so clicking Update can never fall through to `ExecutePlay`.
- **Library rail drawing:** A hidden Library has width 0 and draws no rail, so `ApplyLibraryLayout` redraws it whenever `LibraryMetrics.RailNeedsDrawing` says it was never drawn or no longer matches the width (`LibraryListTests`).
- **The mod's page leads to its rooms, its tournament and its medals** (design 168, `LibraryBoxesView`, `MainWindow.LibraryBoxes.cs`): a box only where there is something to see, always in thirds, from what the launcher already asked for. Their glass is `LibraryBox`, in `GlassTheme.Followers`.
- **"Remove from my mods" is a visibility toggle** (`LauncherConfig.RemoveUserMod`), never deletes files; confirms when installed.
- **Hero title stacking:** `"Game: Subtitle"` stacks onto two lines via `DisplayName.ToUpperInvariant().Replace(": ", ":\n")`.
- **Tab lag instrumentation:** Tab switches log `SWITCH a -> b N ms` and `SETTLE <page> N ms` (`ScreenTrace`). Keep pages building once on open and rebuilding only changed sections (`ActivityPaintKey`, `RenderRankingIfChanged`, `RenderStatsTabIfChanged`).

## Theme, transparency, accent & ClearType

- **One transparency system (`GlassTheme.Apply(level, reducedEffects)`):** All glass surfaces register in `GlassTheme.Followers` so changing transparency or Reduced Effects updates every surface consistently (`GlassConsistencyTests`). Menus over the cover use `Controls/PopupGlass`.
- **Mod accent color (`Services/ModAccentResolver`):** Declared `accentColor` stays declared (`ModProfile.AccentDeclared`); otherwise derived from the mod's icon art (never hardcoded single `#3a8cd9`).
- **One palette:** Shared brushes use neutral `Ui*` (or existing `Mp*` blue ramp) — never re-introduce legacy gold-on-grey tokens on new surfaces.
- **ClearType rule:** Never put `Opacity < 1` or a `DropShadowEffect` / `BlurEffect` on an ancestor of text — both disable ClearType for every glyph underneath. Draw colored shadows/glows as cached sibling elements (`BitmapCache`), off when effects are reduced.
- **Typography & geometry tokens:**
  - `Styles/Tokens.xaml` is merged **first** in `App.xaml`: a `{StaticResource}` inside a `ControlTemplate` only sees dictionaries merged before it, and any other order throws `XamlParseException` at startup.
  - Bind semantic `FontSize*` tokens (or family-specific `Mp*Size`, `Ws*Size`, `Set*Size` — kept separate on purpose so families don't chain-break); never hardcode `FontSize`. Every scaled font key must be in `TextScale.ScaledKeys` (`TextScaleTests`).
  - `Styles/Controls.xaml` owns shared settings controls (switch, card, setting row, badge, notice box, action button, sidebar nav). Reuse them instead of duplicating.
- **WPF template precedence traps:**
  - Never hardcode state colors via `TargetName` inside a `ControlTemplate` meant to be a `BasedOn` style — derived styles cannot override them.
  - A `Border` with non-zero `CornerRadius` clips children (negative-margin decorations inside it become invisible).
  - Never set local `Foreground` on an element whose hover brightening relies on style/template triggers (title-bar brand button bug).
  - Never place name + author in a horizontal `StackPanel` (measures with infinite width, defeating ellipsis); use an `Auto|Auto|*` `Grid`.

## Animation clocks, performance & layout storms

- **STOP looping animations through their clock (`Controller.Stop()`):** `BeginAnimation(prop, null)` only detaches the animation and leaves the clock ticking at 60 fps until GC (caused ~40 % CPU in the tray). Cap looping UI clocks at 30 fps, pause when hidden/minimized, and disable when `ReducedEffects` is active (`RankBadgeClockTests`, `RankBadgeMotionTests`).
- **A loop goes through `Controls/LoopingLight.Attach`** (`LoopingLightTests.ANewLoopGoesThroughHere`): it runs only while its element is on screen, and starts and stops with it (another tab, minimized, an owned window whose owner is hidden). `onlyInFront: true` for decoration, `false` for a wheel that says work is under way. A finite beat restarted by a timer needs the same question: `RankBadge.OnScreen`.
- **`EffectsGovernor`:** Automatically turns off decorative lights after 3 consecutive slow seconds (ignores resizes and hidden windows).
- **The Tab key stops only at what is seen, and is never lost** (`KeyboardOnlyTests`): a panel that leaves rows undrawn calls `FitStackPanel.Reach`; a card over the page keeps Tab inside and gives the keyboard back when it closes (`MpAlertOverlay.ShowContent`); a piece drawn again hands it to the one with its automation id (`KeyedPanel`), asking first whether the old one is still in the panel, because WPF goes on saying that it has the focus. `testbed.py keys` walks a window with the keyboard alone.
- **Never trigger layout storms:**
  - A `SizeChanged` handler never changes anything that feeds the size it reacts to, or each pass triggers the next one.
  - Never hide a child by arranging it into a `0×0` slot (`FitStackPanel` lays out overflowing rows at the panel's width), and hide inline flags with `Visibility.Hidden`, never `Collapsed`, which changes the size that decided to hide them (`InlineFlagFitTests`, `RoomsActivityLayoutTests`, `CompactRoomsLayoutTests`).
  - `LayoutStormDetector` logs `NON-CONVERGING` if a storm has repeated size changes with no completed layout pass.
- **HiDPI & `UiScale`:** `App.OnStartup` globally sets `UseLayoutRounding = true` + `TextOptions` (`Display`/`ClearType`/`Fixed`) on `Window.Loaded` and declares `PerMonitorV2` in `app.manifest`. Never duplicate per-XAML. Window-size zoom goes through `Controls/UiScale.cs` attached ONLY to a foreground content root.

- **An outlined box keeps its four sides at 125 % (`LayoutAudit` `EDGE`):** 1 px is 0.8 there, so a gap that is not a whole number of pixels costs the box one line. Where a box clips (`ClipToBounds`), give the gap to a spacer element instead of its margin, and make the paddings or margins that add up on one axis a multiple of 4 (whole at 125, 150 and 175 %). Pinned for the Rooms page by `RoomOpenTests.NothingOnThePageLosesASideOnAnyScale` and for Friends by `FriendsTests.NothingInTheListLosesASideOnAnyScale`. A test at another scale lays its page out with `ScaledLayout.Lay` (`SetRootDpi` alone leaves pieces at the monitor's own scale, and the test passes having measured nothing), and draws text in `Display` mode, as the windows do. Columns that share out a width seldom come out whole either: `BentoPanel.PlaceOf` puts each card on whole pixels, and the test goes through the widths one pixel at a time (`RankingHighlightsTests.NothingLosesASideAtAnyWidth`).
- **A text that can grow never sits in an `Auto` column:** it is cut with no "…". Use `ShrinkRow` (`Shrinks="True"` on what gives way) or a `*` column.
- **How a long page moves is `Controls/PageScroll`** (design 157): `Wheel="True"` on its `ScrollViewer` (Windows' lines x 40 px a notch, by `Delta`, no animation) and, in the bar's style, `Jump`: a press beside the thumb goes straight there and goes on dragging. The bar and "back to the top" are shared styles in `Styles/Controls.xaml`: `MpOverlayScrollViewer` for a list in a panel, `MpPageScrollViewer` for a whole page (the bar stands on its margin, clear of the 6 px that resize the window: never shrink those nor give the bar `IsHitTestVisibleInChrome`), and `MpMatchesTopButton`, shown by `PageScroll.ShowsTop`. What is seen of the bar is 4 px of thumb; the rest is transparent and takes the press (`PageScrollTests`).
- **What gives way in a short window is chosen, not left to the clip:** the sections of a rail and the actions of a page stay whole, and the optional part goes (`ModPropertiesDialog.FitRail`, `WholeRowsPanel`).

## Chrome, dialogs, popups, settings & notifications

- **Global window chrome (`App.OnStartup`):** Globally installs `WM_GETMINMAXINFO` (maximize respects taskbar) and `DWMWA_WINDOW_CORNER_PREFERENCE` (`DWMWCP_ROUND`) on every `WindowStyle="None"` window. Never hand-roll per window.
- **A window comes up already painted (`Controls/WindowEntrance`):** Windows shows it before WPF paints it, and until then it is a full white rectangle. The title bar keeps it cloaked until its first frame is out, then the whole window fades in for 110 ms (at once with reduced effects), so a window with no `TitleBar` flashes white (`WindowEntranceTests`). Not from `Loaded`: a window of a fixed size is on screen by then. `MainWindow` and the desktop notices stay out.
- **Changing tab moves by `Controls/TabMotion`** (the maintainer chose the discreet one, 2026-12-31): the chosen tab's own `line` slides from the old one, and a veil of the page's colour over the new page fades in 110 ms. The veil fades and never the page, because text at partial opacity loses ClearType; it takes no clicks, so nothing waits for it. Only a real change moves (a refresh repaints the same tab), nothing moves without animations (`WindowEntrance.Fades`), and no transform or clock is left behind (`TabMotionTests`).
- **One title bar (`Controls/TitleBar`):** Used by every window; never hand-roll title bars. In the main window, Friends and the bell are two tiles, quiet until something waits: then they are blue, with the number in a red circle (design 164, over 152j), and Friends also says how many are online. Dressed only by `MainWindow.DressBarTile`, their tooltip only by `BarTip`; who is online changes with `FriendsPresenceChanged`, not with the hub's own event. Under `BarWordFrom` (1000 px) Friends gives up its word.
- **Small dialogs (`Controls/BaseDialog`, design 103):** Derive from `BaseDialog` (40 px bar, tone tile + serif headline, footer with Cancel + primary button). Yes/no prompts use `ThemedConfirmDialog.Ask(...)`, never `MessageBox`.
- **A form that grows with its content** calls `ModDialogChrome.FitForm`: as tall as its content up to the screen, then it scrolls with room under the last card. Ask `ScreenRoom` for the screen, never `SystemParameters.WorkArea`, which is the primary monitor's.
- **Non-modal resizable sheets:** `ModPropertiesDialog`, `LauncherSettingsDialog`, `LobbyWindow`, `ProfileWindow` share the non-modal + resizable + single-instance pattern.
- **Hand-built `Popup`s:** Coordinate centrally via `Controls/ChromePopups.cs` (two-tone punched-out rim; single-open tracking).
- **Settings windows:**
  - Both `LauncherSettingsDialog` and `ModPropertiesDialog` share `Controls/SectionSearch.cs`. A search never brings out what the window hid on purpose.
  - `LauncherSettingsDialog` has 5 sections (General · Interface · Games · Mods and updates · Advanced). Settings **apply instantly** except those in `DeferredSettingKeys`.
  - `ModPropertiesDialog` LOCAL FILES (screen 71): single card of copies with active copy first, others with "Use this one" + `⋯` menu (`BuildCopyMenu`).
  - `PublishModDialog` / `InstallFolderDialog` follow `docs/design/design_base_launcher` screens 73–79 (settings chassis, `FieldRowPanel`, `PathLinePanel`, `DiskSpacePrompt` blocks on low disk).
- **Three distinct notification surfaces:**
  1. **Bell (`Services/NotificationCenter.cs` + `Controls/NotificationPanel`, design 120):** Persistent, deduped history anchored directly under the bell (6 px below bar, tip pointing at bell, launcher icon on launcher notices, drawn glyphs). Fed by central `NotificationFeedService` (`wol-notify.duckdns.org`, ETag/304, every 5 min; between half hours only what it brings new) with GitHub fallback every 30; a list with no mods is a failure, not an answer. What of it is news is decided by `FeedNews` (the news of a launcher version waits until it is installed; of several together only the newest reaches the desktop), and the catalog is read again only when `CatalogSignal` says it changed. The feed only signals: the launcher's update and the catalog always come from GitHub; carries updates, announcements (`announcements.json`), rating refunds, and once-a-month highlights (`NotificationKind.MonthlyHighlights`). Every `NotificationKind` in the bell draws its mark as a path, never a character (`NotificationPanel.Dress`, `NotificationPanelTests.NoMarkAndNoGearIsACharacter`); a kind not listed there falls back to the mark of its tone, so give a new kind its own. **A notice is kept as a `NoticeText` (key and data), never as a finished sentence**, so it is read in whatever language the launcher has now; an announcement is the words as published, in both languages when it has them (`NoticeText.InEach`). Notices saved as sentences are recognised by `SavedNotices`. A new notice goes in the list of `NoticeTextTests`.
     - **It reminds (design 171d, `MainWindow.Bell.cs`):** `BellReminder` alone says when it shakes: on arrival, every 20 s, every minute after two; never once the panel was opened, while playing, away from the window or in "Do not disturb". One timer, stopped when nothing waits. `BellBubble` says for 6 s what came and takes no click around it. A notice that does not show in the bell never moves it.
     - **A notice is read whole:** four lines, then "See more" opens it in place. **Text of so many lines is cut by `Controls/WordCut.cs`, never by a `MaxHeight` with an ellipsis**: WPF drops the last line when the next would not fit, so two lines showed one.
  2. **Floating toasts (`Controls/AppToast.cs`, `ToastCard.cs`, `ToastLayout.cs` + `DesktopToastWindow`, design 142):** One 344-px card: a tile (the person's photo with their badge, else the mod's icon, the team's shield, the medal, or a drawn pictogram — never a Unicode character), a one-line title and a body of two lines at most. One button stands beside the text and two go under it; one goes under too when the words would be cut beside it. Texts for a notice go in `Strings.Toasts.cs` and in the list of `ToastTextsTests`, which measures every one at 100 and 125 %. Pass `Person` for whoever the notice is about: a long name is cut, never the sentence. A card being written in never closes and is never pushed out. Governed by `ToastRouting` ("Do not disturb" silences `ToastCause.News`, keeps `Request` invites/tournament calls and `Answer` feedback).
  3. **In-window alerts (`Controls/MpAlertOverlay.cs`):** Modal scrim + themed card inside Multiplayer/Lobby windows.
- **Support Discord:** Owned solely by `LauncherConfig.SupportDiscordUrl` + `Controls/SupportLink`.
