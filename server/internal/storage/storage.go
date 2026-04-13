package storage

import (
	"io"
	"os"
	"path/filepath"
)

// Local implements file storage on the local filesystem.
type Local struct {
	BaseDir string
}

// NewLocal creates a local storage rooted at baseDir.
func NewLocal(baseDir string) *Local {
	return &Local{BaseDir: baseDir}
}

// SaveDir returns the directory for a room's save files, creating it if needed.
func (l *Local) SaveDir(roomID string) (string, error) {
	dir := filepath.Join(l.BaseDir, "rooms", roomID, "saves")
	if err := os.MkdirAll(dir, 0o755); err != nil {
		return "", err
	}
	return dir, nil
}

// ScreenshotDir returns the directory for a room's screenshots, creating it if needed.
func (l *Local) ScreenshotDir(roomID string) (string, error) {
	dir := filepath.Join(l.BaseDir, "rooms", roomID, "screenshots")
	if err := os.MkdirAll(dir, 0o755); err != nil {
		return "", err
	}
	return dir, nil
}

// WriteFile streams content from r to a file at path, returning bytes written.
func (l *Local) WriteFile(path string, r io.Reader) (int64, error) {
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		return 0, err
	}
	tmp := path + ".tmp"
	f, err := os.Create(tmp)
	if err != nil {
		return 0, err
	}
	n, err := io.Copy(f, r)
	if closeErr := f.Close(); closeErr != nil && err == nil {
		err = closeErr
	}
	if err != nil {
		os.Remove(tmp)
		return 0, err
	}
	if err := os.Rename(tmp, path); err != nil {
		os.Remove(tmp)
		return 0, err
	}
	return n, nil
}

// FilePath returns the absolute path for a relative storage path.
func (l *Local) FilePath(relPath string) string {
	return filepath.Join(l.BaseDir, relPath)
}

// DeleteRoom removes all files for a room.
func (l *Local) DeleteRoom(roomID string) error {
	return os.RemoveAll(filepath.Join(l.BaseDir, "rooms", roomID))
}
