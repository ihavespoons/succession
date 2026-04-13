package turnfsm

import (
	"database/sql"
	"encoding/json"
	"fmt"
	"log"
	"sync"
	"time"

	"github.com/bengittins/rim-succession/server/internal/hub"
	"github.com/bengittins/rim-succession/server/internal/models"
)

// FSM manages turn state transitions.
type FSM struct {
	db  *sql.DB
	hub *hub.Hub

	mu     sync.Mutex
	timers map[string]*time.Timer // turnID -> deadline timer
}

// New creates a new turn state machine.
func New(db *sql.DB, h *hub.Hub) *FSM {
	return &FSM{
		db:     db,
		hub:    h,
		timers: make(map[string]*time.Timer),
	}
}

// StartTurn transitions a turn from pending to active, sets the deadline, and starts a timer.
func (f *FSM) StartTurn(turnID string, deadlineMinutes int) error {
	f.mu.Lock()
	defer f.mu.Unlock()

	now := time.Now().UTC()
	deadline := now.Add(time.Duration(deadlineMinutes) * time.Minute)

	_, err := f.db.Exec(
		`UPDATE turns SET state = ?, started_at = ?, deadline = ? WHERE id = ? AND state = ?`,
		models.TurnActive, now.Format(time.RFC3339), deadline.Format(time.RFC3339),
		turnID, models.TurnPending,
	)
	if err != nil {
		return fmt.Errorf("start turn: %w", err)
	}

	// Broadcast turn_started.
	turn, err := f.getTurn(turnID)
	if err == nil {
		f.broadcastTurnUpdate("turn_started", turn)
	}

	// Start deadline timer.
	f.setTimer(turnID, time.Until(deadline))

	return nil
}

// BeginUpload transitions a turn from active to uploading.
func (f *FSM) BeginUpload(turnID string) error {
	_, err := f.db.Exec(
		`UPDATE turns SET state = ? WHERE id = ? AND state = ?`,
		models.TurnUploading, turnID, models.TurnActive,
	)
	if err != nil {
		return fmt.Errorf("begin upload: %w", err)
	}
	f.cancelTimer(turnID)
	return nil
}

// CompleteTurn transitions a turn from uploading to completed and creates the next turn.
func (f *FSM) CompleteTurn(turnID string, saveFile string, saveSize int64, saveHash string) error {
	f.mu.Lock()
	defer f.mu.Unlock()

	now := time.Now().UTC()

	tx, err := f.db.Begin()
	if err != nil {
		return fmt.Errorf("begin tx: %w", err)
	}
	defer tx.Rollback()

	// Complete current turn.
	_, err = tx.Exec(
		`UPDATE turns SET state = ?, completed_at = ?, save_file = ?, save_size = ?, save_hash = ? WHERE id = ?`,
		models.TurnCompleted, now.Format(time.RFC3339), saveFile, saveSize, saveHash, turnID,
	)
	if err != nil {
		return fmt.Errorf("complete turn: %w", err)
	}

	// Get current turn info to determine next player.
	var roomID, playerID string
	var turnNumber int
	err = tx.QueryRow(`SELECT room_id, player_id, turn_number FROM turns WHERE id = ?`, turnID).
		Scan(&roomID, &playerID, &turnNumber)
	if err != nil {
		return fmt.Errorf("get turn: %w", err)
	}

	// Find the next player in turn order.
	nextPlayerID, err := f.nextPlayer(tx, roomID, playerID)
	if err != nil {
		return fmt.Errorf("next player: %w", err)
	}

	// Create next turn.
	nextTurnID := models.NewID()
	_, err = tx.Exec(
		`INSERT INTO turns (id, room_id, player_id, turn_number, state) VALUES (?, ?, ?, ?, ?)`,
		nextTurnID, roomID, nextPlayerID, turnNumber+1, models.TurnPending,
	)
	if err != nil {
		return fmt.Errorf("create next turn: %w", err)
	}

	if err := tx.Commit(); err != nil {
		return fmt.Errorf("commit: %w", err)
	}

	// Broadcast turn_ended and turn_started.
	if turn, err := f.getTurn(turnID); err == nil {
		f.broadcastTurnUpdate("turn_ended", turn)
	}
	if turn, err := f.getTurn(nextTurnID); err == nil {
		f.broadcastTurnUpdate("turn_started", turn)
	}

	return nil
}

// SkipTurn force-skips a turn (timeout or host action) and advances to the next player.
func (f *FSM) SkipTurn(turnID string) error {
	f.mu.Lock()
	defer f.mu.Unlock()

	f.cancelTimerLocked(turnID)

	now := time.Now().UTC()

	tx, err := f.db.Begin()
	if err != nil {
		return fmt.Errorf("begin tx: %w", err)
	}
	defer tx.Rollback()

	_, err = tx.Exec(
		`UPDATE turns SET state = ?, completed_at = ? WHERE id = ? AND state IN (?, ?)`,
		models.TurnSkipped, now.Format(time.RFC3339), turnID,
		models.TurnActive, models.TurnPending,
	)
	if err != nil {
		return fmt.Errorf("skip turn: %w", err)
	}

	var roomID, playerID string
	var turnNumber int
	err = tx.QueryRow(`SELECT room_id, player_id, turn_number FROM turns WHERE id = ?`, turnID).
		Scan(&roomID, &playerID, &turnNumber)
	if err != nil {
		return fmt.Errorf("get turn: %w", err)
	}

	nextPlayerID, err := f.nextPlayer(tx, roomID, playerID)
	if err != nil {
		return fmt.Errorf("next player: %w", err)
	}

	nextTurnID := models.NewID()
	_, err = tx.Exec(
		`INSERT INTO turns (id, room_id, player_id, turn_number, state) VALUES (?, ?, ?, ?, ?)`,
		nextTurnID, roomID, nextPlayerID, turnNumber+1, models.TurnPending,
	)
	if err != nil {
		return fmt.Errorf("create next turn: %w", err)
	}

	if err := tx.Commit(); err != nil {
		return fmt.Errorf("commit: %w", err)
	}

	if turn, err := f.getTurn(turnID); err == nil {
		f.broadcastTurnUpdate("turn_skipped", turn)
	}
	if turn, err := f.getTurn(nextTurnID); err == nil {
		f.broadcastTurnUpdate("turn_started", turn)
	}

	return nil
}

// RestoreTimers re-arms deadline timers for all active turns (called on server restart).
func (f *FSM) RestoreTimers() error {
	rows, err := f.db.Query(
		`SELECT id, deadline FROM turns WHERE state = ? AND deadline IS NOT NULL`,
		models.TurnActive,
	)
	if err != nil {
		return err
	}
	defer rows.Close()

	f.mu.Lock()
	defer f.mu.Unlock()

	for rows.Next() {
		var turnID, deadlineStr string
		if err := rows.Scan(&turnID, &deadlineStr); err != nil {
			continue
		}
		deadline, err := time.Parse(time.RFC3339, deadlineStr)
		if err != nil {
			continue
		}
		remaining := time.Until(deadline)
		if remaining <= 0 {
			// Already expired — skip immediately.
			go f.SkipTurn(turnID)
		} else {
			f.setTimerLocked(turnID, remaining)
		}
	}
	return rows.Err()
}

func (f *FSM) nextPlayer(tx *sql.Tx, roomID, currentPlayerID string) (string, error) {
	var currentOrder int
	err := tx.QueryRow(`SELECT turn_order FROM players WHERE id = ?`, currentPlayerID).Scan(&currentOrder)
	if err != nil {
		return "", err
	}

	// Find the next player with higher turn_order, wrapping around.
	var nextID string
	err = tx.QueryRow(
		`SELECT id FROM players WHERE room_id = ? AND turn_order > ? ORDER BY turn_order ASC LIMIT 1`,
		roomID, currentOrder,
	).Scan(&nextID)
	if err == sql.ErrNoRows {
		// Wrap around to the first player.
		err = tx.QueryRow(
			`SELECT id FROM players WHERE room_id = ? ORDER BY turn_order ASC LIMIT 1`,
			roomID,
		).Scan(&nextID)
	}
	return nextID, err
}

func (f *FSM) getTurn(turnID string) (models.Turn, error) {
	var t models.Turn
	var startedAt, completedAt, deadline sql.NullString
	var saveFile, saveHash sql.NullString
	var saveSize sql.NullInt64
	err := f.db.QueryRow(
		`SELECT id, room_id, player_id, turn_number, state, started_at, completed_at, save_file, save_size, save_hash, deadline
		 FROM turns WHERE id = ?`, turnID,
	).Scan(&t.ID, &t.RoomID, &t.PlayerID, &t.TurnNumber, &t.State,
		&startedAt, &completedAt, &saveFile, &saveSize, &saveHash, &deadline)
	if err != nil {
		return t, err
	}
	t.StartedAt = models.ParseNullTime(startedAt)
	t.CompletedAt = models.ParseNullTime(completedAt)
	t.Deadline = models.ParseNullTime(deadline)
	if saveFile.Valid {
		t.SaveFile = saveFile.String
	}
	if saveSize.Valid {
		t.SaveSize = saveSize.Int64
	}
	if saveHash.Valid {
		t.SaveHash = saveHash.String
	}
	return t, nil
}

func (f *FSM) broadcastTurnUpdate(msgType string, turn models.Turn) {
	payload, _ := json.Marshal(turn)
	f.hub.Broadcast(turn.RoomID, hub.Message{
		Type:    msgType,
		Payload: payload,
	})
}

func (f *FSM) setTimer(turnID string, d time.Duration) {
	f.setTimerLocked(turnID, d)
}

func (f *FSM) setTimerLocked(turnID string, d time.Duration) {
	if t, ok := f.timers[turnID]; ok {
		t.Stop()
	}
	f.timers[turnID] = time.AfterFunc(d, func() {
		log.Printf("turn %s deadline expired, skipping", turnID)
		f.SkipTurn(turnID)
	})
}

func (f *FSM) cancelTimer(turnID string) {
	f.mu.Lock()
	defer f.mu.Unlock()
	f.cancelTimerLocked(turnID)
}

func (f *FSM) cancelTimerLocked(turnID string) {
	if t, ok := f.timers[turnID]; ok {
		t.Stop()
		delete(f.timers, turnID)
	}
}
