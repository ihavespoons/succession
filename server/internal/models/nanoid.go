package models

import (
	"crypto/rand"
	"math/big"
)

const (
	idAlphabet   = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"
	codeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789" // no 0/O/1/I to avoid confusion
	idLen        = 12
	codeLen      = 6
	tokenLen     = 32 // 256 bits
)

// NewID generates a 12-character nanoid for database IDs.
func NewID() string {
	return randString(idAlphabet, idLen)
}

// NewCode generates a 6-character room code (uppercase, no ambiguous chars).
func NewCode() string {
	return randString(codeAlphabet, codeLen)
}

// NewToken generates a 256-bit hex-encoded auth token.
func NewToken() string {
	b := make([]byte, tokenLen)
	if _, err := rand.Read(b); err != nil {
		panic("crypto/rand failed: " + err.Error())
	}
	const hexAlpha = "0123456789abcdef"
	out := make([]byte, tokenLen*2)
	for i, v := range b {
		out[i*2] = hexAlpha[v>>4]
		out[i*2+1] = hexAlpha[v&0x0f]
	}
	return string(out)
}

func randString(alphabet string, length int) string {
	max := big.NewInt(int64(len(alphabet)))
	b := make([]byte, length)
	for i := range b {
		n, err := rand.Int(rand.Reader, max)
		if err != nil {
			panic("crypto/rand failed: " + err.Error())
		}
		b[i] = alphabet[n.Int64()]
	}
	return string(b)
}
