# Rim Succession

A RimWorld mod + relay server that enables [succession-style games](https://dwarffortresswiki.org/index.php/Succession_games) between players. Take turns running the same colony, with automatic save file transfer, event streaming, screenshots, and chat — all coordinated through an in-game UI.

> **Status:** Early development. Both server and mod compile cleanly, and the server has been smoke-tested end to end via curl. The full in-game turn cycle has not yet been validated against a running RimWorld instance. See [NEXT_STEPS.md](./NEXT_STEPS.md) for what's left.

## How it works

1. **Host creates a room** in the in-game mod UI, picks a turn length (e.g. 1 quadrum), and shares the magic link.
2. **Players join** by pasting the magic link or room code (with optional password).
3. **The host starts the game** and player 1 plays through their configured turn duration.
4. **When a turn ends** (timer expires or player clicks "End turn"), the save file is uploaded to the server and the next player's turn becomes pending.
5. **The next player downloads** the save and continues. The cycle repeats.
6. **Throughout each turn**, the active player streams game events (raids, deaths, research) and periodic screenshots to the server. All players in the room can chat via WebSocket.

## Repository layout

```
.
├── About/                  # RimWorld mod metadata (About.xml)
├── Assemblies/             # Built mod DLL output (gitignored)
├── Source/RimSuccession/   # C# mod source (.NET Framework 4.7.2)
│   ├── Core/               # Mod entry point, settings, GameComponent
│   ├── Networking/         # HTTP + WebSocket client, DTOs
│   ├── Rooms / UI/         # Lobby, room browser, turn HUD, chat windows
│   ├── Turns/              # Turn tracker, transition controller
│   ├── SaveFiles/          # Upload/download .rws, mod-list validation
│   ├── Events/             # Game event capture + batched reporting
│   ├── Screenshots/        # Camera render + periodic upload
│   ├── Chat/               # Chat history + send/receive
│   └── Patches/            # Harmony patches (main menu, events)
└── server/                 # Go relay server
    ├── cmd/server/         # Entry point
    └── internal/           # config, db, models, handler, hub, storage, turnfsm
```

## Building

### Server (Go)

Requires Go 1.22+.

```sh
cd server
go build -o rim-succession-server ./cmd/server
DATA_DIR=./data DB_PATH=./data/rim-succession.db ./rim-succession-server
```

Or with Docker:

```sh
cd server
docker compose up --build
```

The server listens on `:8080` by default. See `internal/config/config.go` for environment variables.

### Mod (C# / .NET)

Requires .NET SDK (any recent version with net472 targeting pack — installed automatically via the SDK).

```sh
# If using mise:
mise use -g dotnet@10.0.105

cd Source/RimSuccession
dotnet build
```

The compiled `RimSuccession.dll` lands in `/Assemblies/`. To install in RimWorld, copy or symlink the entire repository into the local mods folder:

| Platform | Path |
|---|---|
| macOS | `~/Library/Application Support/RimWorld/Mods/` |
| Windows | `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Mods\` |
| Linux | `~/.config/unity3d/Ludeon Studios/RimWorld/Mods/` |

The mod requires [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077) (declared as a dependency in `About.xml`).

## Server API

The server exposes a small REST + WebSocket surface. See `server/internal/handler/router.go` for the full routing table. Key endpoints:

- `POST /api/rooms` — create room
- `POST /api/rooms/{code}/join` — join by code (magic link)
- `GET /api/rooms/{roomId}` — room info, players, current turn
- `POST /api/rooms/{roomId}/start` — host starts the game
- `POST /api/rooms/{roomId}/turns/start` — current player starts their turn
- `POST /api/rooms/{roomId}/turns/end` — multipart upload of `.rws` save, advances turn
- `GET /api/rooms/{roomId}/turns/{turnId}/save` — download a save file
- `POST /api/rooms/{roomId}/events` — batch post game events
- `POST /api/rooms/{roomId}/screenshots` — multipart upload PNG
- `GET /api/rooms/{roomId}/ws?token=…` — WebSocket for chat + notifications

All authenticated endpoints expect `Authorization: Bearer <token>` (token is returned from create/join).

## Hosting

The server is deliberately minimal — single Go binary, SQLite, local filesystem. It can run on:

- **Self-host**: any machine with Docker (`docker compose up`)
- **Fly.io**: deploy from `Dockerfile`, persistent volume for `/data`
- **VPS**: copy binary, run with systemd

Save files and screenshots live under `data/rooms/{roomId}/`.

## License

TBD.
