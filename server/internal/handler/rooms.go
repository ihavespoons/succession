package handler

import (
	"database/sql"
	"encoding/json"
	"net/http"

	"github.com/bengittins/rim-succession/server/internal/hub"
	"github.com/bengittins/rim-succession/server/internal/models"
	"golang.org/x/crypto/bcrypt"
)

type RoomHandler struct {
	db  *sql.DB
	hub *hub.Hub
}

func NewRoomHandler(db *sql.DB, h *hub.Hub) *RoomHandler {
	return &RoomHandler{db: db, hub: h}
}

// CreateRoom handles POST /api/rooms
func (h *RoomHandler) CreateRoom(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Name       string `json:"name"`
		PlayerName string `json:"playerName"`
		Password   string `json:"password,omitempty"`
		Settings   json.RawMessage `json:"settings,omitempty"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, http.StatusBadRequest, "invalid request body")
		return
	}
	if req.Name == "" || req.PlayerName == "" {
		writeError(w, http.StatusBadRequest, "name and playerName are required")
		return
	}
	if len(req.Name) > 100 {
		writeError(w, http.StatusBadRequest, "room name too long (max 100)")
		return
	}
	if len(req.PlayerName) > 50 {
		writeError(w, http.StatusBadRequest, "player name too long (max 50)")
		return
	}

	roomID := models.NewID()
	code := models.NewCode()
	playerID := models.NewID()
	token := models.NewToken()

	var passwordHash string
	if req.Password != "" {
		hash, err := bcrypt.GenerateFromPassword([]byte(req.Password), bcrypt.DefaultCost)
		if err != nil {
			writeError(w, http.StatusInternalServerError, "failed to hash password")
			return
		}
		passwordHash = string(hash)
	}

	settings := "{}"
	if req.Settings != nil {
		settings = string(req.Settings)
	}

	tx, err := h.db.Begin()
	if err != nil {
		writeError(w, http.StatusInternalServerError, "database error")
		return
	}
	defer tx.Rollback()

	_, err = tx.Exec(
		`INSERT INTO rooms (id, name, code, password_hash, settings, state) VALUES (?, ?, ?, ?, ?, ?)`,
		roomID, req.Name, code, nilIfEmpty(passwordHash), settings, models.RoomWaiting,
	)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to create room")
		return
	}

	_, err = tx.Exec(
		`INSERT INTO players (id, room_id, name, token, turn_order, is_host) VALUES (?, ?, ?, ?, ?, ?)`,
		playerID, roomID, req.PlayerName, token, 0, 1,
	)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to create player")
		return
	}

	if err := tx.Commit(); err != nil {
		writeError(w, http.StatusInternalServerError, "database error")
		return
	}

	writeJSON(w, http.StatusCreated, map[string]any{
		"roomId":      roomID,
		"roomCode":    code,
		"playerToken": token,
		"playerId":    playerID,
	})
}

// GetRoom handles GET /api/rooms/{roomId}
func (h *RoomHandler) GetRoom(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID {
		writeError(w, http.StatusForbidden, "not a member of this room")
		return
	}

	var room models.Room
	var passwordHash sql.NullString
	var createdAt, updatedAt string
	err := h.db.QueryRow(
		`SELECT id, name, code, password_hash, settings, state, created_at, updated_at FROM rooms WHERE id = ?`,
		roomID,
	).Scan(&room.ID, &room.Name, &room.Code, &passwordHash, &room.Settings, &room.State, &createdAt, &updatedAt)
	if err != nil {
		writeError(w, http.StatusNotFound, "room not found")
		return
	}
	room.CreatedAt, _ = models.ParseTime(createdAt)
	room.UpdatedAt, _ = models.ParseTime(updatedAt)

	players, err := h.getPlayers(roomID)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to get players")
		return
	}

	// Get current turn.
	var currentTurn *models.Turn
	var t models.Turn
	var startedAt, completedAt, deadline sql.NullString
	err = h.db.QueryRow(
		`SELECT id, room_id, player_id, turn_number, state, started_at, completed_at, deadline
		 FROM turns WHERE room_id = ? ORDER BY turn_number DESC LIMIT 1`, roomID,
	).Scan(&t.ID, &t.RoomID, &t.PlayerID, &t.TurnNumber, &t.State, &startedAt, &completedAt, &deadline)
	if err == nil {
		t.StartedAt = models.ParseNullTime(startedAt)
		t.CompletedAt = models.ParseNullTime(completedAt)
		t.Deadline = models.ParseNullTime(deadline)
		currentTurn = &t
	}

	online := h.hub.OnlinePlayerIDs(roomID)

	writeJSON(w, http.StatusOK, map[string]any{
		"room":        room,
		"players":     players,
		"currentTurn": currentTurn,
		"online":      online,
		"hasPassword":  passwordHash.Valid,
	})
}

// JoinRoom handles POST /api/rooms/{code}/join
func (h *RoomHandler) JoinRoom(w http.ResponseWriter, r *http.Request) {
	code := pathValue(r, "code")

	var req struct {
		PlayerName string `json:"playerName"`
		Password   string `json:"password,omitempty"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, http.StatusBadRequest, "invalid request body")
		return
	}
	if req.PlayerName == "" {
		writeError(w, http.StatusBadRequest, "playerName is required")
		return
	}
	if len(req.PlayerName) > 50 {
		writeError(w, http.StatusBadRequest, "player name too long (max 50)")
		return
	}

	var room models.Room
	var passwordHash sql.NullString
	err := h.db.QueryRow(
		`SELECT id, name, code, password_hash, settings, state FROM rooms WHERE code = ? AND state IN ('waiting', 'active', 'paused')`, code,
	).Scan(&room.ID, &room.Name, &room.Code, &passwordHash, &room.Settings, &room.State)
	if err != nil {
		writeError(w, http.StatusNotFound, "room not found")
		return
	}

	// Check password if set.
	if passwordHash.Valid && passwordHash.String != "" {
		if err := bcrypt.CompareHashAndPassword([]byte(passwordHash.String), []byte(req.Password)); err != nil {
			writeError(w, http.StatusUnauthorized, "incorrect password")
			return
		}
	}

	// Get current max turn_order.
	var maxOrder int
	h.db.QueryRow(`SELECT COALESCE(MAX(turn_order), -1) FROM players WHERE room_id = ?`, room.ID).Scan(&maxOrder)

	playerID := models.NewID()
	token := models.NewToken()

	_, err = h.db.Exec(
		`INSERT INTO players (id, room_id, name, token, turn_order, is_host) VALUES (?, ?, ?, ?, ?, ?)`,
		playerID, room.ID, req.PlayerName, token, maxOrder+1, 0,
	)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to join room")
		return
	}

	// Broadcast player_joined.
	payload, _ := json.Marshal(map[string]string{"id": playerID, "name": req.PlayerName})
	h.hub.Broadcast(room.ID, hub.Message{Type: "player_joined", Payload: payload})

	writeJSON(w, http.StatusOK, map[string]any{
		"roomId":      room.ID,
		"playerToken": token,
		"playerId":    playerID,
	})
}

// DeleteRoom handles DELETE /api/rooms/{roomId}
func (h *RoomHandler) DeleteRoom(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID || !player.IsHost {
		writeError(w, http.StatusForbidden, "only the host can delete the room")
		return
	}

	_, err := h.db.Exec(`DELETE FROM rooms WHERE id = ?`, roomID)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to delete room")
		return
	}

	h.hub.Broadcast(roomID, hub.Message{Type: "room_deleted"})
	w.WriteHeader(http.StatusNoContent)
}

// UpdateSettings handles PATCH /api/rooms/{roomId}/settings
func (h *RoomHandler) UpdateSettings(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID || !player.IsHost {
		writeError(w, http.StatusForbidden, "only the host can update settings")
		return
	}

	var req struct {
		Settings json.RawMessage `json:"settings"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, http.StatusBadRequest, "invalid request body")
		return
	}

	_, err := h.db.Exec(
		`UPDATE rooms SET settings = ?, updated_at = datetime('now') WHERE id = ?`,
		string(req.Settings), roomID,
	)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to update settings")
		return
	}

	h.hub.Broadcast(roomID, hub.Message{Type: "settings_updated", Payload: req.Settings})
	w.WriteHeader(http.StatusNoContent)
}

// KickPlayer handles POST /api/rooms/{roomId}/players/{playerId}/kick
func (h *RoomHandler) KickPlayer(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")
	targetID := pathValue(r, "playerId")

	if player.RoomID != roomID || !player.IsHost {
		writeError(w, http.StatusForbidden, "only the host can kick players")
		return
	}
	if targetID == player.ID {
		writeError(w, http.StatusBadRequest, "cannot kick yourself")
		return
	}

	result, err := h.db.Exec(`DELETE FROM players WHERE id = ? AND room_id = ?`, targetID, roomID)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to kick player")
		return
	}
	if n, _ := result.RowsAffected(); n == 0 {
		writeError(w, http.StatusNotFound, "player not found in room")
		return
	}

	payload, _ := json.Marshal(map[string]string{"id": targetID})
	h.hub.Broadcast(roomID, hub.Message{Type: "player_kicked", Payload: payload})
	w.WriteHeader(http.StatusNoContent)
}

func (h *RoomHandler) getPlayers(roomID string) ([]models.Player, error) {
	rows, err := h.db.Query(
		`SELECT id, room_id, name, turn_order, is_host, joined_at, last_seen
		 FROM players WHERE room_id = ? ORDER BY turn_order`, roomID,
	)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	var players []models.Player
	for rows.Next() {
		var p models.Player
		var isHost int
		var joinedAt, lastSeen string
		if err := rows.Scan(&p.ID, &p.RoomID, &p.Name, &p.TurnOrder, &isHost, &joinedAt, &lastSeen); err != nil {
			return nil, err
		}
		p.IsHost = isHost == 1
		p.JoinedAt, _ = models.ParseTime(joinedAt)
		p.LastSeen, _ = models.ParseTime(lastSeen)
		players = append(players, p)
	}
	return players, rows.Err()
}

func nilIfEmpty(s string) any {
	if s == "" {
		return nil
	}
	return s
}
