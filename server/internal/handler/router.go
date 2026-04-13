package handler

import (
	"database/sql"
	"net/http"
	"time"

	"github.com/bengittins/rim-succession/server/internal/config"
	"github.com/bengittins/rim-succession/server/internal/hub"
	"github.com/bengittins/rim-succession/server/internal/storage"
	"github.com/bengittins/rim-succession/server/internal/turnfsm"
)

// NewRouter creates the HTTP router with all handlers wired up.
func NewRouter(db *sql.DB, store *storage.Local, h *hub.Hub, fsm *turnfsm.FSM, cfg *config.Config) http.Handler {
	rooms := NewRoomHandler(db, h)
	turns := NewTurnHandler(db, store, h, fsm, cfg)
	events := NewEventHandler(db, h)
	screenshots := NewScreenshotHandler(db, store, h, cfg)
	ws := NewWSHandler(db, h)

	auth := AuthMiddleware(db)

	mux := http.NewServeMux()

	// Public endpoints (no auth required).
	mux.HandleFunc("POST /api/rooms", rooms.CreateRoom)
	mux.HandleFunc("POST /api/rooms/{code}/join", rooms.JoinRoom)

	// Health check.
	mux.HandleFunc("GET /api/health", func(w http.ResponseWriter, r *http.Request) {
		writeJSON(w, http.StatusOK, map[string]string{"status": "ok"})
	})

	// Authenticated endpoints.
	authed := http.NewServeMux()
	authed.HandleFunc("GET /api/rooms/{roomId}", rooms.GetRoom)
	authed.HandleFunc("DELETE /api/rooms/{roomId}", rooms.DeleteRoom)
	authed.HandleFunc("PATCH /api/rooms/{roomId}/settings", rooms.UpdateSettings)
	authed.HandleFunc("POST /api/rooms/{roomId}/players/{playerId}/kick", rooms.KickPlayer)

	authed.HandleFunc("POST /api/rooms/{roomId}/start", turns.StartGame)
	authed.HandleFunc("GET /api/rooms/{roomId}/turns/current", turns.GetCurrentTurn)
	authed.HandleFunc("POST /api/rooms/{roomId}/turns/start", turns.StartTurn)
	authed.HandleFunc("POST /api/rooms/{roomId}/turns/end", turns.EndTurn)
	authed.HandleFunc("GET /api/rooms/{roomId}/turns/{turnId}/save", turns.DownloadSave)

	authed.HandleFunc("POST /api/rooms/{roomId}/events", events.PostEvents)
	authed.HandleFunc("GET /api/rooms/{roomId}/events", events.GetEvents)

	authed.HandleFunc("POST /api/rooms/{roomId}/screenshots", screenshots.Upload)
	authed.HandleFunc("GET /api/rooms/{roomId}/screenshots/latest", screenshots.GetLatest)

	authed.HandleFunc("GET /api/rooms/{roomId}/ws", ws.Handle)

	mux.Handle("/", auth(authed))

	// Apply rate limiting and CORS.
	limiter := NewRateLimiter(60, time.Second) // 60 req/s per IP
	return limiter.Middleware(corsMiddleware(cfg.CORSOrigins)(mux))
}

func corsMiddleware(origins string) func(http.Handler) http.Handler {
	return func(next http.Handler) http.Handler {
		return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
			w.Header().Set("Access-Control-Allow-Origin", origins)
			w.Header().Set("Access-Control-Allow-Methods", "GET, POST, PUT, PATCH, DELETE, OPTIONS")
			w.Header().Set("Access-Control-Allow-Headers", "Authorization, Content-Type")

			if r.Method == "OPTIONS" {
				w.WriteHeader(http.StatusNoContent)
				return
			}

			next.ServeHTTP(w, r)
		})
	}
}
