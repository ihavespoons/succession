package handler

import (
	"crypto/sha256"
	"database/sql"
	"encoding/hex"
	"fmt"
	"io"
	"net/http"
	"path/filepath"

	"github.com/bengittins/rim-succession/server/internal/config"
	"github.com/bengittins/rim-succession/server/internal/hub"
	"github.com/bengittins/rim-succession/server/internal/models"
	"github.com/bengittins/rim-succession/server/internal/storage"
	"github.com/bengittins/rim-succession/server/internal/turnfsm"
)

type TurnHandler struct {
	db    *sql.DB
	store *storage.Local
	hub   *hub.Hub
	fsm   *turnfsm.FSM
	cfg   *config.Config
}

func NewTurnHandler(db *sql.DB, store *storage.Local, h *hub.Hub, fsm *turnfsm.FSM, cfg *config.Config) *TurnHandler {
	return &TurnHandler{db: db, store: store, hub: h, fsm: fsm, cfg: cfg}
}

// StartGame handles POST /api/rooms/{roomId}/start
func (h *TurnHandler) StartGame(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID || !player.IsHost {
		writeError(w, http.StatusForbidden, "only the host can start the game")
		return
	}

	// Check room is in waiting state.
	var state string
	err := h.db.QueryRow(`SELECT state FROM rooms WHERE id = ?`, roomID).Scan(&state)
	if err != nil || state != string(models.RoomWaiting) {
		writeError(w, http.StatusBadRequest, "room is not in waiting state")
		return
	}

	// Get first player in turn order.
	var firstPlayerID string
	err = h.db.QueryRow(
		`SELECT id FROM players WHERE room_id = ? ORDER BY turn_order ASC LIMIT 1`, roomID,
	).Scan(&firstPlayerID)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "no players in room")
		return
	}

	tx, err := h.db.Begin()
	if err != nil {
		writeError(w, http.StatusInternalServerError, "database error")
		return
	}
	defer tx.Rollback()

	// Set room to active.
	_, err = tx.Exec(`UPDATE rooms SET state = ?, updated_at = datetime('now') WHERE id = ?`, models.RoomActive, roomID)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to update room state")
		return
	}

	// Create first turn.
	turnID := models.NewID()
	_, err = tx.Exec(
		`INSERT INTO turns (id, room_id, player_id, turn_number, state) VALUES (?, ?, ?, ?, ?)`,
		turnID, roomID, firstPlayerID, 1, models.TurnPending,
	)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to create first turn")
		return
	}

	if err := tx.Commit(); err != nil {
		writeError(w, http.StatusInternalServerError, "database error")
		return
	}

	h.hub.Broadcast(roomID, hub.Message{Type: "game_started"})

	writeJSON(w, http.StatusOK, map[string]any{
		"turnId":    turnID,
		"playerId":  firstPlayerID,
	})
}

// GetCurrentTurn handles GET /api/rooms/{roomId}/turns/current
func (h *TurnHandler) GetCurrentTurn(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID {
		writeError(w, http.StatusForbidden, "not a member of this room")
		return
	}

	var t models.Turn
	var startedAt, completedAt, deadline sql.NullString
	err := h.db.QueryRow(
		`SELECT id, room_id, player_id, turn_number, state, started_at, completed_at, deadline
		 FROM turns WHERE room_id = ? ORDER BY turn_number DESC LIMIT 1`, roomID,
	).Scan(&t.ID, &t.RoomID, &t.PlayerID, &t.TurnNumber, &t.State, &startedAt, &completedAt, &deadline)
	if err != nil {
		writeError(w, http.StatusNotFound, "no turns found")
		return
	}
	t.StartedAt = models.ParseNullTime(startedAt)
	t.CompletedAt = models.ParseNullTime(completedAt)
	t.Deadline = models.ParseNullTime(deadline)

	// Get player name for the turn.
	var playerName string
	h.db.QueryRow(`SELECT name FROM players WHERE id = ?`, t.PlayerID).Scan(&playerName)

	writeJSON(w, http.StatusOK, map[string]any{
		"turn":       t,
		"playerName": playerName,
	})
}

// StartTurn handles POST /api/rooms/{roomId}/turns/start
func (h *TurnHandler) StartTurn(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID {
		writeError(w, http.StatusForbidden, "not a member of this room")
		return
	}

	// Get the current pending turn.
	var turnID, turnPlayerID string
	err := h.db.QueryRow(
		`SELECT id, player_id FROM turns WHERE room_id = ? AND state = ? ORDER BY turn_number DESC LIMIT 1`,
		roomID, models.TurnPending,
	).Scan(&turnID, &turnPlayerID)
	if err != nil {
		writeError(w, http.StatusBadRequest, "no pending turn")
		return
	}

	if turnPlayerID != player.ID {
		writeError(w, http.StatusForbidden, "it's not your turn")
		return
	}

	if err := h.fsm.StartTurn(turnID, h.cfg.TurnTimeoutDefault); err != nil {
		writeError(w, http.StatusInternalServerError, "failed to start turn")
		return
	}

	w.WriteHeader(http.StatusNoContent)
}

// EndTurn handles POST /api/rooms/{roomId}/turns/end (multipart with save file)
func (h *TurnHandler) EndTurn(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID {
		writeError(w, http.StatusForbidden, "not a member of this room")
		return
	}

	// Get the current active turn.
	var turnID, turnPlayerID string
	var turnNumber int
	err := h.db.QueryRow(
		`SELECT id, player_id, turn_number FROM turns WHERE room_id = ? AND state = ? ORDER BY turn_number DESC LIMIT 1`,
		roomID, models.TurnActive,
	).Scan(&turnID, &turnPlayerID, &turnNumber)
	if err != nil {
		writeError(w, http.StatusBadRequest, "no active turn")
		return
	}

	if turnPlayerID != player.ID {
		writeError(w, http.StatusForbidden, "it's not your turn")
		return
	}

	// Transition to uploading.
	if err := h.fsm.BeginUpload(turnID); err != nil {
		writeError(w, http.StatusInternalServerError, "failed to begin upload")
		return
	}

	// Parse multipart form.
	r.Body = http.MaxBytesReader(w, r.Body, h.cfg.MaxSaveSize)
	if err := r.ParseMultipartForm(32 << 20); err != nil { // 32MB in memory, rest to disk
		writeError(w, http.StatusBadRequest, "failed to parse upload")
		return
	}

	file, _, err := r.FormFile("save")
	if err != nil {
		writeError(w, http.StatusBadRequest, "missing save file")
		return
	}
	defer file.Close()

	// Stream to disk with hash computation.
	saveDir, err := h.store.SaveDir(roomID)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "storage error")
		return
	}

	savePath := filepath.Join(saveDir, fmt.Sprintf("turn-%d.rws", turnNumber))
	hasher := sha256.New()
	tee := io.TeeReader(file, hasher)

	written, err := h.store.WriteFile(savePath, tee)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to write save file")
		return
	}

	hash := hex.EncodeToString(hasher.Sum(nil))
	relPath := filepath.Join("rooms", roomID, "saves", fmt.Sprintf("turn-%d.rws", turnNumber))

	if err := h.fsm.CompleteTurn(turnID, relPath, written, hash); err != nil {
		writeError(w, http.StatusInternalServerError, "failed to complete turn")
		return
	}

	writeJSON(w, http.StatusOK, map[string]any{
		"saveSize": written,
		"saveHash": hash,
	})
}

// DownloadSave handles GET /api/rooms/{roomId}/turns/{turnId}/save
func (h *TurnHandler) DownloadSave(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")
	turnID := pathValue(r, "turnId")

	if player.RoomID != roomID {
		writeError(w, http.StatusForbidden, "not a member of this room")
		return
	}

	var saveFile sql.NullString
	var turnNumber int
	err := h.db.QueryRow(
		`SELECT save_file, turn_number FROM turns WHERE id = ? AND room_id = ?`, turnID, roomID,
	).Scan(&saveFile, &turnNumber)
	if err != nil || !saveFile.Valid {
		writeError(w, http.StatusNotFound, "save file not found")
		return
	}

	path := h.store.FilePath(saveFile.String)
	w.Header().Set("Content-Disposition", fmt.Sprintf(`attachment; filename="turn-%d.rws"`, turnNumber))
	http.ServeFile(w, r, path)
}
