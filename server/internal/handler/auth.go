package handler

import (
	"context"
	"database/sql"
	"net/http"
	"strings"

	"github.com/bengittins/rim-succession/server/internal/models"
)

type contextKey string

const playerKey contextKey = "player"

// PlayerFromContext returns the authenticated player from the request context.
func PlayerFromContext(ctx context.Context) *models.Player {
	p, _ := ctx.Value(playerKey).(*models.Player)
	return p
}

// AuthMiddleware extracts the Bearer token, looks up the player, and attaches it to context.
func AuthMiddleware(db *sql.DB) func(http.Handler) http.Handler {
	return func(next http.Handler) http.Handler {
		return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
			token := extractToken(r)
			if token == "" {
				http.Error(w, `{"error":"missing authorization token"}`, http.StatusUnauthorized)
				return
			}

			var p models.Player
			var isHost int
			var joinedAt, lastSeen string
			err := db.QueryRow(
				`SELECT id, room_id, name, token, turn_order, is_host, joined_at, last_seen
				 FROM players WHERE token = ?`, token,
			).Scan(&p.ID, &p.RoomID, &p.Name, &p.Token, &p.TurnOrder, &isHost, &joinedAt, &lastSeen)
			if err != nil {
				http.Error(w, `{"error":"invalid token"}`, http.StatusUnauthorized)
				return
			}
			p.IsHost = isHost == 1
			p.JoinedAt, _ = models.ParseTime(joinedAt)
			p.LastSeen, _ = models.ParseTime(lastSeen)

			// Update last_seen.
			go func() {
				db.Exec(`UPDATE players SET last_seen = datetime('now') WHERE id = ?`, p.ID)
			}()

			ctx := context.WithValue(r.Context(), playerKey, &p)
			next.ServeHTTP(w, r.WithContext(ctx))
		})
	}
}

func extractToken(r *http.Request) string {
	// Check Authorization header.
	auth := r.Header.Get("Authorization")
	if strings.HasPrefix(auth, "Bearer ") {
		return strings.TrimPrefix(auth, "Bearer ")
	}
	// Check query parameter (for WebSocket upgrades).
	if t := r.URL.Query().Get("token"); t != "" {
		return t
	}
	return ""
}
