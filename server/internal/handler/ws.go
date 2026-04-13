package handler

import (
	"context"
	"database/sql"
	"encoding/json"
	"log"
	"net/http"
	"time"

	"github.com/bengittins/rim-succession/server/internal/hub"
	"github.com/coder/websocket"
	"github.com/coder/websocket/wsjson"
)

type WSHandler struct {
	db  *sql.DB
	hub *hub.Hub
}

func NewWSHandler(db *sql.DB, h *hub.Hub) *WSHandler {
	return &WSHandler{db: db, hub: h}
}

// Handle upgrades the connection to WebSocket and manages the client lifecycle.
// GET /api/rooms/{roomId}/ws?token=...
func (h *WSHandler) Handle(w http.ResponseWriter, r *http.Request) {
	player := PlayerFromContext(r.Context())
	roomID := pathValue(r, "roomId")

	if player.RoomID != roomID {
		writeError(w, http.StatusForbidden, "not a member of this room")
		return
	}

	conn, err := websocket.Accept(w, r, &websocket.AcceptOptions{
		InsecureSkipVerify: true, // Allow any origin for game mod clients.
	})
	if err != nil {
		log.Printf("websocket accept error: %v", err)
		return
	}
	defer conn.CloseNow()

	client := &hub.Client{
		PlayerID: player.ID,
		RoomID:   roomID,
		Send:     make(chan []byte, 64),
	}

	h.hub.Register(client)
	defer h.hub.Unregister(client)

	// Broadcast presence update.
	h.broadcastPresence(roomID)
	defer h.broadcastPresence(roomID)

	ctx, cancel := context.WithCancel(r.Context())
	defer cancel()

	// Write pump: sends messages from client.Send to the WebSocket.
	go func() {
		defer cancel()
		for {
			select {
			case msg, ok := <-client.Send:
				if !ok {
					return
				}
				writeCtx, writeCancel := context.WithTimeout(ctx, 10*time.Second)
				err := conn.Write(writeCtx, websocket.MessageText, msg)
				writeCancel()
				if err != nil {
					return
				}
			case <-ctx.Done():
				return
			}
		}
	}()

	// Read pump: reads messages from WebSocket and handles them.
	for {
		var msg struct {
			Type    string `json:"type"`
			Content string `json:"content,omitempty"`
		}
		err := wsjson.Read(ctx, conn, &msg)
		if err != nil {
			break
		}

		switch msg.Type {
		case "chat":
			if len(msg.Content) > 2000 {
				msg.Content = msg.Content[:2000]
			}
			h.handleChat(roomID, player.ID, player.Name, msg.Content)
		case "ping":
			data, _ := json.Marshal(map[string]string{"type": "pong"})
			select {
			case client.Send <- data:
			default:
			}
		}
	}

	conn.Close(websocket.StatusNormalClosure, "")
}

func (h *WSHandler) handleChat(roomID, playerID, playerName, content string) {
	// Store in database.
	h.db.Exec(
		`INSERT INTO messages (room_id, player_id, content) VALUES (?, ?, ?)`,
		roomID, playerID, content,
	)

	// Broadcast to room.
	payload, _ := json.Marshal(map[string]string{
		"playerId":   playerID,
		"playerName": playerName,
		"content":    content,
	})
	h.hub.Broadcast(roomID, hub.Message{Type: "chat_message", Payload: payload})
}

func (h *WSHandler) broadcastPresence(roomID string) {
	ids := h.hub.OnlinePlayerIDs(roomID)
	payload, _ := json.Marshal(map[string]any{"players": ids})
	h.hub.Broadcast(roomID, hub.Message{Type: "presence", Payload: payload})
}
