package main

import (
	"bufio"
	"bytes"
	"crypto/sha256"
	"encoding/json"
	"filippo.io/age"
	"fmt"
	"os"
	"path/filepath"
	"testing"
)

func TestDesktopSnapshot(t *testing.T) {
	fixture := os.Getenv("GITDRIVE_TEST_CLONE")
	if fixture == "" {
		t.Skip("requires the isolated .NET fixture")
	}
	input := bufio.NewScanner(os.Stdin)
	if !input.Scan() {
		t.Fatal("missing fixture passphrase")
	}
	key, err := os.Open(filepath.Join(fixture, "backup.age"))
	if err != nil {
		t.Fatal(err)
	}
	defer key.Close()
	id, err := openKey(key, input.Text())
	if err != nil {
		t.Fatal(err)
	}
	out := filepath.Join(fixture, "recovered")
	if err = restore(filepath.Join(fixture, "clone"), out, nil, id); err != nil {
		t.Fatal(err)
	}
	data, err := os.ReadFile(filepath.Join(out, "notes"))
	if err != nil || string(data) != "after" {
		t.Fatal("raw file mismatch")
	}
	large, err := os.Stat(filepath.Join(out, "archive"))
	if err != nil || large.Size() != 80000001 {
		t.Fatal("large archive mismatch")
	}
}

func TestRecovery(t *testing.T) {
	check := func(err error) {
		t.Helper()
		if err != nil {
			t.Fatal(err)
		}
	}
	id, err := age.GenerateX25519Identity()
	check(err)
	encrypt := func(data []byte) []byte {
		var buf bytes.Buffer
		w, err := age.Encrypt(&buf, id.Recipient())
		check(err)
		_, err = w.Write(data)
		check(err)
		check(w.Close())
		return buf.Bytes()
	}
	hash := func(data []byte) string { return fmt.Sprintf("%x", sha256.Sum256(data)) }
	src := t.TempDir()
	root := filepath.Join(src, ".gitdrive")
	name := "0123456789abcdef0123456789abcdef"
	dir := filepath.Join(root, "objects", name)
	check(os.MkdirAll(dir, 0700))
	data := []byte("recovery fixture")
	cipher := encrypt(data)
	path := filepath.Join(dir, "part-000000.bin")
	check(os.WriteFile(path, cipher, 0600))
	var m snapshot
	m.Format = "gitdrive-age-v1"
	m.Snapshot.Format = "gitdrive"
	m.Snapshot.Version = 2
	m.Snapshot.Files = map[string]entry{"folder/test": {int64(len(data)), hash(data), "raw"}}
	m.Objects = map[string]object{hash(data): {name, []part{{int64(len(cipher)), hash(cipher)}}}}
	manifest, err := json.Marshal(m)
	check(err)
	check(os.WriteFile(filepath.Join(root, "manifest.age"), encrypt(manifest), 0600))
	out := filepath.Join(t.TempDir(), "files")
	check(restore(src, out, []string{"folder"}, id))
	got, err := os.ReadFile(filepath.Join(out, "folder", "test"))
	check(err)
	if !bytes.Equal(got, data) {
		t.Fatal("wrong content")
	}
	if restore(src, out, nil, id) == nil {
		t.Fatal("overwriting output")
	}
	wrong, err := age.GenerateX25519Identity()
	check(err)
	if restore(src, out+"2", nil, wrong) == nil {
		t.Fatal("wrong identity")
	}
	cipher[0] ^= 1
	check(os.WriteFile(path, cipher, 0600))
	if restore(src, out+"3", nil, id) == nil {
		t.Fatal("corrupt payload")
	}
}
