# Bundled third-party tools

GitDrive remains GPL-3.0-only. The Windows package also contains separate,
unmodified upstream executable distributions under their own licenses. They
are invoked as child processes, not linked into GitDrive assemblies.

| Distribution | Version | Notices in the extracted package | Versioned upstream source |
| --- | --- | --- | --- |
| Git for Windows MinGit, Windows x64 | 2.56.1.windows.2 | `tools/git/LICENSE.txt`, `tools/git/ucrt64/share/licenses`, `tools/git/usr/share/licenses` | [Git for Windows](https://github.com/git-for-windows/git/tree/v2.56.1.windows.2) |
| Git Credential Manager, included in MinGit | 3.1.0 | `tools/git/ucrt64/doc/git-credential-manager/LICENSE` and `NOTICE` | [GCM](https://github.com/git-ecosystem/git-credential-manager/tree/v3.1.0) |
| GitHub CLI | 2.108.0 | `tools/gh/LICENSE` (MIT) | [GitHub CLI](https://github.com/cli/cli/tree/v2.108.0) |
| GitLab CLI | 1.140.0 | `tools/glab/LICENSE` (MIT) | [GitLab CLI](https://gitlab.com/gitlab-org/cli/-/tree/v1.140.0) |

MinGit includes Git (GPL v2), GNU utilities, supporting libraries, OpenSSH and
credential infrastructure with their individual notices. Keep the entire
upstream distribution, including all license/notice files, rather than copying
only git.exe. `tools/git/etc/package-versions.txt` identifies its component
package versions. Their source packages and build recipes are available from
the [Git for Windows MSYS2 packages](https://github.com/git-for-windows/MSYS2-packages),
[MinGW packages](https://github.com/git-for-windows/MINGW-packages) and
[MSYS2 source package repository](https://repo.msys2.org/msys/sources/).
The [Git for Windows build scripts](https://github.com/git-for-windows/build-extra)
describe assembling MinGit from those packages.

The pinned download URLs and archive SHA-256 values are in
`scripts/tools-win-x64.json`, copied into the package as `tools/toolchain.json`.
Git and GitHub values come from their official release asset digests; GitLab's
value comes from its official release checksums.txt. They are integrity pins,
not an automatic update mechanism. Update pins deliberately and rerun checks.

No upstream tool or notice is relicensed by GitDrive. Redistributors must retain
the supplied notices and provide corresponding source for copyleft components
under their applicable terms. Versioned upstream references and package/build
metadata identify the sources; a binary package alone is not a source offer.
Public release source delivery/compliance must be checked before distribution.

The bundled .NET runtime retains its separate `DOTNET-LICENSE.txt` and
`DOTNET-ThirdPartyNotices.txt`. A locally published package does not imply code
signing, an installer or an independent licensing audit.

## PortableApps edition

The optional package uses PortableApps.com Installer 3.9.26 and its included NSIS compiler at build time. The PortableApps.com Platform is a separate product. GitDrive Portable is an independent build. See the [installer project](https://portableapps.com/apps/development/portableapps.com_installer) for source and licensing. Keep the launcher and installer source in Other/Source.

## Encryption helper

The build uses Go and [filippo.io/age](https://pkg.go.dev/filippo.io/age) v1.4.0 with dependencies pinned in src/agebridge/go.mod and go.sum. The package includes age-licenses.txt with the Go and module licenses. No Go installation is needed to run it.
