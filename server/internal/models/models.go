package models

import (
	"database/sql"
	"time"
)

// SQLite datetime formats.
var timeFormats = []string{
	"2006-01-02 15:04:05",
	"2006-01-02T15:04:05Z",
	time.RFC3339,
}

// ParseTime parses a SQLite datetime string.
func ParseTime(s string) (time.Time, error) {
	for _, f := range timeFormats {
		if t, err := time.Parse(f, s); err == nil {
			return t, nil
		}
	}
	return time.Time{}, &time.ParseError{Value: s}
}

// ParseNullTime parses a sql.NullString into a *time.Time.
func ParseNullTime(ns sql.NullString) *time.Time {
	if !ns.Valid {
		return nil
	}
	t, err := ParseTime(ns.String)
	if err != nil {
		return nil
	}
	return &t
}

type RoomState string

const (
	RoomWaiting  RoomState = "waiting"
	RoomActive   RoomState = "active"
	RoomPaused   RoomState = "paused"
	RoomFinished RoomState = "finished"
)

type TurnState string

const (
	TurnPending   TurnState = "pending"
	TurnActive    TurnState = "active"
	TurnUploading TurnState = "uploading"
	TurnCompleted TurnState = "completed"
	TurnSkipped   TurnState = "skipped"
)

type Room struct {
	ID           string    `json:"id"`
	Name         string    `json:"name"`
	Code         string    `json:"code"`
	PasswordHash string    `json:"-"`
	Settings     string    `json:"settings"` // JSON blob
	State        RoomState `json:"state"`
	CreatedAt    time.Time `json:"createdAt"`
	UpdatedAt    time.Time `json:"updatedAt"`
}

type Player struct {
	ID        string    `json:"id"`
	RoomID    string    `json:"roomId"`
	Name      string    `json:"name"`
	Token     string    `json:"-"`
	TurnOrder int       `json:"turnOrder"`
	IsHost    bool      `json:"isHost"`
	JoinedAt  time.Time `json:"joinedAt"`
	LastSeen  time.Time `json:"lastSeen"`
}

type Turn struct {
	ID          string    `json:"id"`
	RoomID      string    `json:"roomId"`
	PlayerID    string    `json:"playerId"`
	TurnNumber  int       `json:"turnNumber"`
	State       TurnState `json:"state"`
	StartedAt   *time.Time `json:"startedAt,omitempty"`
	CompletedAt *time.Time `json:"completedAt,omitempty"`
	SaveFile    string    `json:"-"`
	SaveSize    int64     `json:"saveSize,omitempty"`
	SaveHash    string    `json:"saveHash,omitempty"`
	Deadline    *time.Time `json:"deadline,omitempty"`
}

type GameEvent struct {
	ID        int64     `json:"id"`
	RoomID    string    `json:"roomId"`
	TurnID    string    `json:"turnId,omitempty"`
	PlayerID  string    `json:"playerId,omitempty"`
	Type      string    `json:"type"`
	Payload   string    `json:"payload"` // JSON blob
	CreatedAt time.Time `json:"createdAt"`
}

type ChatMessage struct {
	ID        int64     `json:"id"`
	RoomID    string    `json:"roomId"`
	PlayerID  string    `json:"playerId,omitempty"`
	PlayerName string   `json:"playerName,omitempty"`
	Content   string    `json:"content"`
	CreatedAt time.Time `json:"createdAt"`
}

type Screenshot struct {
	ID        int64     `json:"id"`
	RoomID    string    `json:"roomId"`
	TurnID    string    `json:"turnId,omitempty"`
	PlayerID  string    `json:"playerId,omitempty"`
	FilePath  string    `json:"-"`
	CreatedAt time.Time `json:"createdAt"`
}

// RoomSettings is the structured form of Room.Settings JSON.
type RoomSettings struct {
	TurnLengthDays int      `json:"turnLengthDays"`
	MaxPlayers     int      `json:"maxPlayers"`
	ModList        []string `json:"modList,omitempty"`
}
