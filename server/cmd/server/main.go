package main

import (
	"fmt"
	"log"
	"net/http"
	"os"

	"github.com/bengittins/rim-succession/server/internal/config"
	"github.com/bengittins/rim-succession/server/internal/db"
	"github.com/bengittins/rim-succession/server/internal/handler"
	"github.com/bengittins/rim-succession/server/internal/hub"
	"github.com/bengittins/rim-succession/server/internal/storage"
	"github.com/bengittins/rim-succession/server/internal/turnfsm"
)

func main() {
	cfg := config.Load()

	// Ensure data directory exists.
	if err := os.MkdirAll(cfg.DataDir, 0o755); err != nil {
		log.Fatalf("failed to create data dir: %v", err)
	}

	// Open database.
	database, err := db.Open(cfg.DatabasePath)
	if err != nil {
		log.Fatalf("failed to open database: %v", err)
	}
	defer database.Close()

	store := storage.NewLocal(cfg.DataDir)
	h := hub.New()
	fsm := turnfsm.New(database, h)

	// Re-arm any active turn timers after restart.
	if err := fsm.RestoreTimers(); err != nil {
		log.Printf("warning: failed to restore turn timers: %v", err)
	}

	mux := handler.NewRouter(database, store, h, fsm, &cfg)

	addr := fmt.Sprintf(":%d", cfg.Port)
	log.Printf("rim-succession server listening on %s", addr)
	if err := http.ListenAndServe(addr, mux); err != nil {
		log.Fatalf("server error: %v", err)
	}
}
