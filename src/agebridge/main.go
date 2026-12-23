// Command gitdrive-age handles a single request over inherited anonymous pipes.
// Only age's standard file format is used, including passphrase-protected identities.
package main

import (
	"bufio"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"strings"

	"filippo.io/age"
)

type request struct {
	Action, Password, Identity string
	Recipients                 []string
}

func openKey(input io.Reader, password string) (*age.X25519Identity, error) {
	id, err := age.NewScryptIdentity(password)
	if err != nil {
		return nil, err
	}
	id.SetMaxWorkFactor(19)
	r, err := age.Decrypt(input, id)
	if err != nil {
		return nil, err
	}
	raw, err := io.ReadAll(io.LimitReader(r, 4097))
	if err != nil || len(raw) > 4096 {
		return nil, errors.New("invalid key")
	}
	return age.ParseX25519Identity(strings.TrimSpace(string(raw)))
}

func process() error {
	in := bufio.NewReaderSize(os.Stdin, 65536)
	line, err := in.ReadSlice('\n')
	if err != nil {
		return err
	}
	var req request
	if err = json.Unmarshal(line, &req); err != nil {
		return err
	}
	switch req.Action {
	case "new", "protect":
		var id *age.X25519Identity
		if req.Action == "new" {
			id, err = age.GenerateX25519Identity()
		} else {
			id, err = age.ParseX25519Identity(req.Identity)
		}
		if err != nil {
			return err
		}
		recipient, err := age.NewScryptRecipient(req.Password)
		if err != nil {
			return err
		}
		w, err := age.Encrypt(os.Stdout, recipient)
		if err != nil {
			return err
		}
		if _, err = fmt.Fprintln(w, id.String()); err != nil {
			return err
		}
		return w.Close()
	case "unlock":
		id, err := openKey(in, req.Password)
		if err != nil {
			return err
		}
		return json.NewEncoder(os.Stdout).Encode([]string{id.String(), id.Recipient().String()})
	case "encrypt", "validate":
		if len(req.Recipients) < 1 || len(req.Recipients) > 32 {
			return errors.New("invalid recipients")
		}
		var recipients []age.Recipient
		for _, s := range req.Recipients {
			r, err := age.ParseX25519Recipient(s)
			if err != nil {
				return err
			}
			recipients = append(recipients, r)
		}
		if req.Action == "validate" {
			return nil
		}
		w, err := age.Encrypt(os.Stdout, recipients...)
		if err != nil {
			return err
		}
		if _, err = io.Copy(w, in); err != nil {
			return err
		}
		return w.Close()
	case "decrypt":
		id, err := age.ParseX25519Identity(req.Identity)
		if err != nil {
			return err
		}
		r, err := age.Decrypt(in, id)
		if err != nil {
			return err
		}
		_, err = io.Copy(os.Stdout, r)
		return err
	}
	return errors.New("unknown action")
}

func main() {
	if len(os.Args) > 1 {
		if recoverFiles() != nil {
			fmt.Fprintln(os.Stderr, "Recovery failed. Verify the key, snapshot and destination.")
			os.Exit(1)
		}
		return
	}
	if process() != nil {
		os.Exit(1)
	}
}
