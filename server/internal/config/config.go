package config

import (
	"os"
	"strconv"
)

type Config struct {
	Port              int
	DataDir           string
	DatabasePath      string
	MaxSaveSize       int64
	MaxScreenshotSize int64
	MaxRoomsPerIP     int
	TurnTimeoutDefault int // minutes
	CORSOrigins       string
}

func Load() Config {
	c := Config{
		Port:              envInt("PORT", 8080),
		DataDir:           envStr("DATA_DIR", "./data"),
		DatabasePath:      envStr("DB_PATH", "./data/rim-succession.db"),
		MaxSaveSize:       envInt64("MAX_SAVE_SIZE", 200*1024*1024), // 200MB
		MaxScreenshotSize: envInt64("MAX_SCREENSHOT_SIZE", 10*1024*1024), // 10MB
		MaxRoomsPerIP:     envInt("MAX_ROOMS_PER_IP", 10),
		TurnTimeoutDefault: envInt("TURN_TIMEOUT_DEFAULT", 1440), // 24 hours
		CORSOrigins:       envStr("CORS_ORIGINS", "*"),
	}
	return c
}

func envStr(key, fallback string) string {
	if v := os.Getenv(key); v != "" {
		return v
	}
	return fallback
}

func envInt(key string, fallback int) int {
	if v := os.Getenv(key); v != "" {
		if n, err := strconv.Atoi(v); err == nil {
			return n
		}
	}
	return fallback
}

func envInt64(key string, fallback int64) int64 {
	if v := os.Getenv(key); v != "" {
		if n, err := strconv.ParseInt(v, 10, 64); err == nil {
			return n
		}
	}
	return fallback
}
