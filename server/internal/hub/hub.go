package hub

import (
	"encoding/json"
	"sync"
)

// Message is a WebSocket message broadcast to room members.
type Message struct {
	Type    string          `json:"type"`
	Payload json.RawMessage `json:"payload,omitempty"`
}

// Client represents a connected WebSocket client.
type Client struct {
	PlayerID string
	RoomID   string
	Send     chan []byte
}

// Room holds the connected clients for a single room.
type Room struct {
	mu      sync.RWMutex
	clients map[*Client]struct{}
}

func newRoom() *Room {
	return &Room{clients: make(map[*Client]struct{})}
}

func (r *Room) add(c *Client) {
	r.mu.Lock()
	r.clients[c] = struct{}{}
	r.mu.Unlock()
}

func (r *Room) remove(c *Client) {
	r.mu.Lock()
	delete(r.clients, c)
	r.mu.Unlock()
}

func (r *Room) broadcast(data []byte) {
	r.mu.RLock()
	defer r.mu.RUnlock()
	for c := range r.clients {
		select {
		case c.Send <- data:
		default:
			// Client send buffer full; drop message.
		}
	}
}

func (r *Room) count() int {
	r.mu.RLock()
	defer r.mu.RUnlock()
	return len(r.clients)
}

// Hub manages per-room WebSocket client sets and broadcasts.
type Hub struct {
	mu    sync.RWMutex
	rooms map[string]*Room
}

// New creates a new Hub.
func New() *Hub {
	return &Hub{rooms: make(map[string]*Room)}
}

// Register adds a client to its room.
func (h *Hub) Register(c *Client) {
	h.mu.Lock()
	r, ok := h.rooms[c.RoomID]
	if !ok {
		r = newRoom()
		h.rooms[c.RoomID] = r
	}
	h.mu.Unlock()
	r.add(c)
}

// Unregister removes a client from its room, cleaning up empty rooms.
func (h *Hub) Unregister(c *Client) {
	h.mu.RLock()
	r, ok := h.rooms[c.RoomID]
	h.mu.RUnlock()
	if !ok {
		return
	}
	r.remove(c)
	if r.count() == 0 {
		h.mu.Lock()
		// Double-check after acquiring write lock.
		if r.count() == 0 {
			delete(h.rooms, c.RoomID)
		}
		h.mu.Unlock()
	}
}

// Broadcast sends a message to all clients in a room.
func (h *Hub) Broadcast(roomID string, msg Message) {
	data, err := json.Marshal(msg)
	if err != nil {
		return
	}
	h.BroadcastRaw(roomID, data)
}

// BroadcastRaw sends raw bytes to all clients in a room.
func (h *Hub) BroadcastRaw(roomID string, data []byte) {
	h.mu.RLock()
	r, ok := h.rooms[roomID]
	h.mu.RUnlock()
	if !ok {
		return
	}
	r.broadcast(data)
}

// OnlinePlayerIDs returns the player IDs currently connected to a room.
func (h *Hub) OnlinePlayerIDs(roomID string) []string {
	h.mu.RLock()
	r, ok := h.rooms[roomID]
	h.mu.RUnlock()
	if !ok {
		return nil
	}
	r.mu.RLock()
	defer r.mu.RUnlock()
	ids := make([]string, 0, len(r.clients))
	for c := range r.clients {
		ids = append(ids, c.PlayerID)
	}
	return ids
}
