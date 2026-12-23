# Encrypted GitDrive snapshot

GitDrive synchronizes files through Git. This branch uses gitdrive-age-v1. Keep a separate copy of your passphrase-protected identity. Loss of all identities or passphrases means loss of access.

Download a trusted [GitDrive release](https://github.com/myTselectionPublic/GitDrive/releases). You only need tools/gitdrive-age.exe from the complete ZIP. From a terminal, run the following command using absolute paths and a new destination. The tool prompts for your password and verifies each file before installation.

    gitdrive-age.exe restore C:\snapshot C:\backup\key.age C:\restored

Append a relative file or folder name with forward slashes for selective recovery. To recover an earlier version, check out that commit in an independent clone first. Never execute scripts from an untrusted repository. Inspect restore.ps1 or use the command directly.

For independent recovery, standard age can decrypt .gitdrive/manifest.age using the protected identity. The JSON snapshot maps paths to original lengths and SHA-256 values. Look up objects by original hash. Join objects/<id>/part-000000.bin onward in numeric order below .gitdrive, decrypt the joined stream with age and decompress gzip entries. Verify the original length and SHA-256 before use. Paths from untrusted sources must be validated before writing.
