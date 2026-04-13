# Next Steps

Status as of initial commit: server fully implemented and smoke-tested end-to-end via curl. Mod compiles cleanly to `RimSuccession.dll` (84KB) but has not yet been load-tested against a live RimWorld instance.

## High priority — required before the mod is playable

### 1. Wire turn-start flow in the lobby UI
**Where:** `Source/RimSuccession/UI/Window_RoomLobby.cs:99-105`

The "Start my turn (download save)" button currently shows a placeholder `Messages.Message("Turn flow not yet wired...")`. Replace with a call to `TurnTransitionController.StartMyTurnAsync(roomId, turnId, turnNumber, durationTicks)`. The duration must be derived from `RoomDto.Settings` JSON (`turnLengthDays * Constants.TicksPerDay`).

### 2. Patch the game-load path
**New file:** `Source/RimSuccession/Patches/Patch_GameLoad.cs`

After a save loads, `SuccessionGameComponent.FinalizeInit` runs but the room/turn state stored in the save file may be stale (the server may have advanced things). Need a Harmony postfix on `Game.FinalizeInit` (or `SavedGameLoaderNow.LoadGameFromSaveFileNow`) that:
- Reads `TurnTracker.RoomId` from the loaded game
- Calls `ApiClient.GetCurrentTurnAsync(roomId)` to re-sync turn state from the server
- Reconnects the WebSocket
- Opens `Window_TurnStatus` if it's the player's turn

### 3. Auto-pause on turn end
**Where:** `Source/RimSuccession/Turns/TurnTracker.cs` — `TurnTimeExpired` event currently has no subscriber.

Wire `SuccessionGameComponent.FinalizeInit` to subscribe `TurnTimeExpired` → `TurnTransitionController.EndMyTurn()`. Also call `Find.TickManager.Pause()` defensively before showing the "end turn" confirmation dialog.

### 4. WebSocket reconnection
**Where:** `Source/RimSuccession/Networking/ConnectionManager.cs`

Currently `WebSocketClient.Disconnected` fires once and we just log. Implement exponential backoff reconnection (1s, 2s, 4s, 8s, max 30s) when state changes to `Disconnected` while we still have a `RoomId`. Should buffer outgoing messages during disconnect.

### 5. Server-side broadcast handling in the mod
**Where:** `Source/RimSuccession/Core/SuccessionGameComponent.cs` or a new `Networking/ServerMessageRouter.cs`

`ConnectionManager.MessageReceived` fires for every WebSocket message but only the chat handler subscribes. We need to handle:
- `turn_started` → if for me, prompt to download/start turn
- `turn_ended` → refresh lobby UI
- `room_deleted` → close lobby and inform user
- `presence` → update player online indicators

## Medium priority — robustness and UX

### 6. Open turn HUD automatically during succession games
**Where:** `Patch_GameLoad` (see #2 above) and game start.

When `SuccessionGameComponent.TurnTracker.RoomId` is non-empty, `Find.WindowStack.Add(new Window_TurnStatus())` should run automatically. Currently the HUD window is never opened.

### 7. Chat keybinding + notification badge
- Add a `KeyBindingDef` for toggling `Window_Chat` (default: Tab).
- Show a small unread-count badge on the turn HUD when `ChatManager.UnreadCount > 0`.

### 8. Settings update from lobby
**Where:** `Window_RoomLobby.cs`

Host should be able to edit room settings (turn length, max players) from the lobby and call `ApiClient.UpdateSettingsAsync`. Currently settings are write-once at room creation.

### 9. Save-file integrity verification on download
**Where:** `Source/RimSuccession/SaveFiles/SaveFileHandler.cs`

`UploadAsync` returns SHA-256, but `DownloadAsync` doesn't verify it. The server doesn't currently expose the hash on the download endpoint either — add it (e.g. as a header `X-Save-Hash`) and verify after download. Re-download on mismatch.

### 10. Player rejoin flow
**Server:** the `players/{id}/rejoin` endpoint mentioned in the plan was never built. Add it for hosts to issue rejoin tokens to players who lost their auth token.

### 11. Concurrent save uploads / race conditions
**Server:** `internal/handler/turns.go:EndTurn` calls `BeginUpload` then parses multipart. If parsing fails, the turn is stuck in `uploading` state. Wrap in a deferred state revert on error.

## Lower priority — polish

### 12. Reduce screenshot file count
Screenshots are stored forever in `data/rooms/{roomId}/screenshots/`. Add a retention policy (e.g. keep last 100, or last N per turn).

### 13. Event payload schema validation
Server currently accepts any JSON blob in `events.payload`. Add a thin schema check or at least size limit.

### 14. CORS for web spectator UI
The router exposes `*` CORS by default but a future web dashboard would need actual origin handling. No work needed yet — flagged for when a dashboard is built.

### 15. Web spectator dashboard (out of scope for v1)
A read-only web UI showing live screenshots, events, and chat. Would consume the same REST + WebSocket APIs.

### 16. RimWorld Steam Workshop publishing
Add `About/PublishedFileId.txt` (after first upload), `About/Preview.png` (512×512 cover image), and ensure the mod is uploaded with a release tag.

## Server cleanup

### 17. Tests
Server has zero tests. At minimum cover:
- Turn FSM state transitions (including timeout)
- Auth middleware (valid/invalid tokens, missing tokens)
- Round-robin player advancement after a kicked player

### 18. Structured logging
Currently using `log.Printf`. Switch to `slog` (Go 1.21+) for structured logs that play nicely with hosted log aggregators.

### 19. Health check probes
`/api/health` exists but doesn't actually check DB connectivity or storage. Make it reflect real readiness.

## Operational

### 20. CI
GitHub Actions workflow that:
- Builds the server (`go build`, `go vet`, `go test`)
- Builds the mod (`dotnet build`)
- Runs the server smoke test (curl flow)
- Optionally publishes a Docker image on tag

### 21. Versioning
Decide on tag/release format. The mod's `About.xml` and the server should report a matching version so clients can warn on incompatibility.

---

When picking up this work, read [README.md](./README.md) for project orientation and the implementation plan at `~/.claude/plans/crispy-waddling-wall.md` for the original design rationale.
