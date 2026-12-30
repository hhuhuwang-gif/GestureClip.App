# GestureClip Regression Checklist

Use this checklist before publishing a build.

## Startup And Tray

- Program starts.
- Tray icon appears.
- Settings window opens.
- Tray Exit truly exits the app.
- Starting multiple times does not create multiple running instances.

## Clipboard

- Copying text saves a history item.
- Repeated identical text is not saved repeatedly.
- Pausing clipboard recording prevents new saves.
- Resuming clipboard recording saves again.
- Ctrl + \` opens clipboard history.
- Search works.
- Pasting a history item works.
- Pasting a history item does not pollute history.

## Mouse Gestures

- Normal right click still opens context menus.
- Up gesture copies.
- Down gesture pastes.
- Up then Down sends Enter.
- Down then Up sends Esc.
- Left gesture sends Back.
- Right gesture sends Forward.
- Disabling gestures restores normal right-click behavior.
- Gesture HUD appears and follows the gesture path.
- Pages do not freeze or lose click input.

## Screenshots

- Ctrl + Shift + PrintScreen opens the region overlay.
- Dragging a region shows the action toolbar (完成 / 长截图 / 重选区域 / 窗口截图 / 取消); 完成 or Enter saves the cropped PNG to clipboard history.
- Choosing 长截图 on the toolbar starts scroll stitching from the selected region.
- Choosing 重选区域 clears the selection; choosing 窗口截图 switches to click-a-window mode.
- Dragging a region and choosing 完成 saves a PNG to clipboard history.
- Hovering highlights the window under the cursor with its size; clicking or pressing Enter captures it.
- Clicking without dragging captures the window under the cursor.
- Long screenshot wheel scroll scales with selection height and retries briefly when scrolling is still settling.
- Long screenshot waits for smooth scrolling to settle before matching, ignores fixed headers/footers and the scrollbar area, and tolerates minor subpixel rendering noise.
- Esc and right-click cancel without writing to the clipboard.
- Window screenshot and long screenshot work from Settings and the tray.
- Long screenshot automatic scroll failure shows Continue / Finish / Cancel; Cancel writes nothing and Finish keeps captured frames.
- Limited windows (hardware accelerated, DRM, infinite scroll, dynamic content) show manual fallback guidance (Win + Shift + S / manual segments).

## Database Recovery

- A corrupt, read-only or migration-failed database shows the path and recovery guidance, then exits without deleting or overwriting the database.
- A failed migration is rolled back and keeps the existing database bytes.
- Maintenance read/checkpoint/VACUUM failures show actionable guidance and keep the page usable.

## Blacklist

- Adding `notepad.exe` prevents clipboard recording from Notepad.
- Removing `notepad.exe` restores recording from Notepad.
- Gesture blocking switch takes effect for a blacklisted process.

## Start With Windows

- Enabling startup creates `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\GestureClip`.
- Disabling startup removes the Run value.
- Published startup path points to `GestureClip.exe`, not `dotnet.exe`.

## Data Cleanup

- History count displays correctly.
- Clear unpinned keeps pinned items.
- Clear all removes pinned and unpinned items.
- Max item cleanup works.
- Retention-days cleanup works.

## Diagnostics

- Diagnostics can be copied.
- Diagnostics package contains only diagnostics.txt and logs/manifest.txt.
- Diagnostics do not contain clipboard text, database, images or raw log contents.
- Open logs directory works.
- Open data directory works.

## Release Package

- Published `GestureClip.exe` starts.
- Tray icon appears in the release build.
- Database remains under `%LOCALAPPDATA%\GestureClip`.
- Logs remain under `%LOCALAPPDATA%\GestureClip\logs`.
