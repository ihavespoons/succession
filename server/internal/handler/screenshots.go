package handler

import (
	"crypto/sha256"
	"database/sql"
	"encoding/hex"
	"fmt"
	"io"
	"net/http"
	"os"
	"path/filepath"

	"github.com/bengittins/rim-succession/server/internal/config"
	"github.com/bengittins/rim-succession/server/internal/hub"
	"github.com/bengittins/rim-succession/server/internal/storage"
)

type ScreenshotHandler struct {
	db    *sql.DB
	store *storage.Local
	hub   *hub.Hub
	cfg   *config.Config
}

func NewScreenshotHandler(db *sql.DB, store *storage.Local, h *hub.Hub, cfg *config.Config) *ScreenshotHandler {
	return &ScreenshotHandler{db: db, store: store, hub: h, cfg: cfg}
}

// Upload handles POST /api/rooms/{roomId}/screenshots
func (h *ScreenshotHandler) Upload(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID {
		writeError(w, http.StatusForbidden, "not a member of this room")
		return
	}

	r.Body = http.MaxBytesReader(w, r.Body, h.cfg.MaxScreenshotSize)
	if err := r.ParseMultipartForm(10 << 20); err != nil {
		writeError(w, http.StatusBadRequest, "failed to parse upload")
		return
	}

	file, _, err := r.FormFile("screenshot")
	if err != nil {
		writeError(w, http.StatusBadRequest, "missing screenshot file")
		return
	}
	defer file.Close()

	turnID := r.FormValue("turnId")

	dir, err := h.store.ScreenshotDir(roomID)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "storage error")
		return
	}

	// Write to temp file while computing hash.
	tmpPath := filepath.Join(dir, "tmp-upload.png")
	hasher := sha256.New()
	tee := io.TeeReader(file, hasher)

	if _, err := h.store.WriteFile(tmpPath, tee); err != nil {
		writeError(w, http.StatusInternalServerError, "failed to write screenshot")
		return
	}

	hash := hex.EncodeToString(hasher.Sum(nil))
	filename := fmt.Sprintf("%s.png", hash[:16])
	finalPath := filepath.Join(dir, filename)

	if err := os.Rename(tmpPath, finalPath); err != nil {
		writeError(w, http.StatusInternalServerError, "failed to finalize screenshot")
		return
	}

	relPath := filepath.Join("rooms", roomID, "screenshots", filename)

	_, err = h.db.Exec(
		`INSERT INTO screenshots (room_id, turn_id, player_id, file_path) VALUES (?, ?, ?, ?)`,
		roomID, nilIfEmpty(turnID), player.ID, relPath,
	)
	if err != nil {
		writeError(w, http.StatusInternalServerError, "failed to store screenshot metadata")
		return
	}

	h.hub.Broadcast(roomID, hub.Message{Type: "screenshot_new"})
	w.WriteHeader(http.StatusNoContent)
}

// GetLatest handles GET /api/rooms/{roomId}/screenshots/latest
func (h *ScreenshotHandler) GetLatest(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID {
		writeError(w, http.StatusForbidden, "not a member of this room")
		return
	}

	var filePath string
	err := h.db.QueryRow(
		`SELECT file_path FROM screenshots WHERE room_id = ? ORDER BY id DESC LIMIT 1`, roomID,
	).Scan(&filePath)
	if err != nil {
		writeError(w, http.StatusNotFound, "no screenshots found")
		return
	}

	http.ServeFile(w, r, h.store.FilePath(filePath))
}
