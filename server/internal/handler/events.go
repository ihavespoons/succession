package handler

import (
	"database/sql"
	"encoding/json"
	"net/http"

	"github.com/bengittins/rim-succession/server/internal/hub"
	"github.com/bengittins/rim-succession/server/internal/models"
)

type EventHandler struct {
	db  *sql.DB
	hub *hub.Hub
}

func NewEventHandler(db *sql.DB, h *hub.Hub) *EventHandler {
	return &EventHandler{db: db, hub: h}
}

// PostEvents handles POST /api/rooms/{roomId}/events
func (h *EventHandler) PostEvents(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID {
		writeError(w, http.StatusForbidden, "not a member of this room")
		return
	}

	var req struct {
		TurnID string `json:"turnId"`
		Events []struct {
			Type    string          `json:"type"`
			Payload json.RawMessage `json:"payload"`
		} `json:"events"`
	}
	if err := decodeJSON(r, &req); err != nil {
		writeError(w, http.StatusBadRequest, "invalid request body")
		return
	}

	tx, err := h.db.Begin()
	if err != nil {
		writeError(w, http.StatusInternalServerError, "database error")
		return
	}
	defer tx.Rollback()

	for _, e := range req.Events {
		payload := "{}"
		if e.Payload != nil {
			payload = string(e.Payload)
		}
		_, err := tx.Exec(
			`INSERT INTO events (room_id, turn_id, player_id, type, payload) VALUES (?, ?, ?, ?, ?)`,
			roomID, nilIfEmpty(req.TurnID), player.ID, e.Type, payload,
		)
		if err != nil {
			writeError(w, http.StatusInternalServerError, "failed to store events")
			return
		}
	}

	if err := tx.Commit(); err != nil {
		writeError(w, http.StatusInternalServerError, "database error")
		return
	}

	// Broadcast events to the room.
	for _, e := range req.Events {
		data, _ := json.Marshal(map[string]any{
			"type":       e.Type,
			"payload":    e.Payload,
			"playerId":   player.ID,
			"playerName": player.Name,
		})
		h.hub.Broadcast(roomID, hub.Message{Type: "game_event", Payload: data})
	}

	w.WriteHeader(http.StatusNoContent)
}

// GetEvents handles GET /api/rooms/{roomId}/events?since=ID
func (h *EventHandler) GetEvents(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID {
		writeError(w, http.StatusForbidden, "not a member of this room")
		return
	}

	sinceID := r.URL.Query().Get("since")

	var rows *sql.Rows
	var err error
	if sinceID != "" {
		rows, err = h.db.Query(
			`SELECT id, room_id, turn_id, player_id, type, payload, created_at
			 FROM events WHERE room_id = ? AND id > ? ORDER BY id ASC LIMIT 100`,
			roomID, sinceID,
		)
	} else {
		rows, err = h.db.Query(
			`SELECT id, room_id, turn_id, player_id, type, payload, created_at
			 FROM events WHERE room_id = ? ORDER BY id DESC LIMIT 50`,
			roomID,
		)
	}
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to query events")
		return
	}
	defer rows.Close()

	var events []models.GameEvent
	for rows.Next() {
		var e models.GameEvent
		var turnID, playerID sql.NullString
		var createdAt string
		if err := rows.Scan(&e.ID, &e.RoomID, &turnID, &playerID, &e.Type, &e.Payload, &createdAt); err != nil {
			continue
		}
		e.CreatedAt, _ = models.ParseTime(createdAt)
		if turnID.Valid {
			e.TurnID = turnID.String
		}
		if playerID.Valid {
			e.PlayerID = playerID.String
		}
		events = append(events, e)
	}

	writeJSON(w, http.StatusOK, events)
}
