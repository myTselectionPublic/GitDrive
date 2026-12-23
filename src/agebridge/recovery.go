package main

import (
	"compress/gzip"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"filippo.io/age"
	"fmt"
	"golang.org/x/term"
	"io"
	"os"
	"path/filepath"
	"strings"
)

type part struct {
	Length int64
	Sha256 string
}
type entry struct {
	Length           int64
	Sha256, Encoding string
}
type object struct {
	ID    string
	Parts []part
}
type snapshot struct {
	Format   string
	Snapshot struct {
		Format  string
		Version int
		Files   map[string]entry
	}
	Objects map[string]object
}

var invalid = errors.New("invalid archive")

func plain(root *os.Root, name string) (*os.File, error) {
	info, err := root.Lstat(name)
	if err != nil || !info.Mode().IsRegular() {
		return nil, invalid
	}
	return root.Open(name)
}
func export(root, out *os.Root, path string, file entry, obj object, id age.Identity) error {
	if _, err := hex.DecodeString(obj.ID); err != nil || len(obj.ID) != 32 || len(obj.Parts) == 0 || len(obj.Parts) > 100000 {
		return invalid
	}
	if file.Length < 0 || file.Length > 1<<52 || len(file.Sha256) != 64 {
		return invalid
	}
	if file.Length > 80000000 && file.Encoding != "gzip" || file.Length <= 80000000 && file.Encoding != "raw" {
		return invalid
	}
	spool, err := os.CreateTemp("", "gitdrive-cipher-*")
	if err != nil {
		return err
	}
	defer os.Remove(spool.Name())
	defer spool.Close()
	for i, p := range obj.Parts {
		if p.Length <= 0 || p.Length > 50000000 {
			return invalid
		}
		f, err := plain(root, fmt.Sprintf("objects/%s/part-%06d.bin", obj.ID, i))
		if err != nil {
			return err
		}
		hash := sha256.New()
		n, err := io.Copy(io.MultiWriter(spool, hash), io.LimitReader(f, p.Length+1))
		f.Close()
		if err != nil || n != p.Length || hex.EncodeToString(hash.Sum(nil)) != p.Sha256 {
			return invalid
		}
	}
	if _, err = spool.Seek(0, 0); err != nil {
		return err
	}
	r, err := age.Decrypt(spool, id)
	if err != nil {
		return err
	}
	if file.Encoding == "gzip" {
		reader, err := gzip.NewReader(r)
		if err != nil {
			return err
		}
		defer reader.Close()
		r = reader
	}
	if err = out.MkdirAll(filepath.Dir(path), 0700); err != nil {
		return err
	}
	temp := ".gitdrive-tmp-restore"
	f, err := out.OpenFile(temp, os.O_CREATE|os.O_EXCL|os.O_WRONLY, 0600)
	if err != nil {
		return err
	}
	defer out.Remove(temp)
	hash := sha256.New()
	n, err := io.Copy(io.MultiWriter(f, hash), io.LimitReader(r, file.Length+1))
	closeErr := f.Close()
	if err != nil || closeErr != nil || n != file.Length || hex.EncodeToString(hash.Sum(nil)) != file.Sha256 {
		return invalid
	}
	if _, err = out.Lstat(path); !os.IsNotExist(err) {
		return invalid
	}
	return out.Rename(temp, path)
}

func recoverFiles() error {
	if len(os.Args) < 5 || len(os.Args) > 6 || os.Args[1] != "restore" {
		fmt.Fprintln(os.Stderr, "Usage: gitdrive-age restore REPOSITORY KEY.age NEW-FOLDER [file/or/folder]")
		return invalid
	}
	key, err := os.Open(os.Args[3])
	if err != nil {
		return err
	}
	defer key.Close()
	fmt.Fprint(os.Stderr, "Recovery passphrase: ")
	pass, err := term.ReadPassword(int(os.Stdin.Fd()))
	fmt.Fprintln(os.Stderr)
	if err != nil {
		return err
	}
	id, err := openKey(key, string(pass))
	clear(pass)
	if err != nil {
		return err
	}
	return restore(os.Args[2], os.Args[4], os.Args[5:], id)
}

func restore(source, destination string, selection []string, id age.Identity) error {
	src, err := filepath.Abs(source)
	if err != nil {
		return err
	}
	dest, err := filepath.Abs(destination)
	if err != nil {
		return err
	}
	if strings.HasPrefix(strings.ToLower(dest)+"\\", strings.ToLower(src)+"\\") {
		return invalid
	}
	root, err := os.OpenRoot(filepath.Join(src, ".gitdrive"))
	if err != nil {
		return err
	}
	defer root.Close()
	f, err := plain(root, "manifest.age")
	if err != nil {
		return err
	}
	defer f.Close()
	r, err := age.Decrypt(f, id)
	if err != nil {
		return err
	}
	data, err := io.ReadAll(io.LimitReader(r, 128000001))
	if err != nil || len(data) > 128000000 {
		return invalid
	}
	var m snapshot
	if json.Unmarshal(data, &m) != nil || m.Format != "gitdrive-age-v1" || m.Snapshot.Format != "gitdrive" || m.Snapshot.Version != 2 || m.Snapshot.Files == nil || len(m.Snapshot.Files) > 200000 {
		return invalid
	}
	if err = os.Mkdir(dest, 0700); err != nil {
		return err
	}
	out, err := os.OpenRoot(dest)
	if err != nil {
		return err
	}
	defer out.Close()
	count := 0
	for name, file := range m.Snapshot.Files {
		if len(selection) > 0 && name != selection[0] && !strings.HasPrefix(name, selection[0]+"/") {
			continue
		}
		path, err := filepath.Localize(name)
		if err != nil || !filepath.IsLocal(path) {
			return invalid
		}
		for _, s := range strings.Split(strings.ToLower(name), "/") {
			if s == "." || s == ".git" || s == ".gitdrive" || strings.HasPrefix(s, ".gitdrive-tmp-") || strings.ContainsAny(s, "\\:<>\"|?*") || strings.TrimRight(s, ". ") != s {
				return invalid
			}
		}
		if err = export(root, out, path, file, m.Objects[file.Sha256], id); err != nil {
			return err
		}
		count++
	}
	if count == 0 && len(selection) > 0 {
		return invalid
	}
	fmt.Printf("Verified and restored %d files.\n", count)
	return nil
}
