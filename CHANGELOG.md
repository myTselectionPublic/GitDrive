# Changelog

Each completed change set is summarized here, validated and committed to Git. Versions follow the policy in [AGENTS.md](AGENTS.md): PATCH for compatible fixes/refinements/maintenance, MINOR for compatible features, MAJOR for breaking changes. Application and storage-protocol versions are separate.

## 0.2.0

Compatible feature release collecting the account-access repair and desktop branding updates previously built as local previews 0.1.1 and 0.1.2. The GitDrive storage protocol remains v1; existing profile bindings and baselines are preserved.

- Added optional per-profile Git account selection and explicit GitHub browser sign-in through Git Credential Manager. Account preferences stay in each private cache; existing settings without the new field remain supported.
- Improved GitHub repository-not-found/authentication errors to explain account access and provide sign-in steps. Added a device-login fallback to the setup guide.
- Added a cloud-and-Git icon for the executable, taskbar/window, notification area and sidebar. The editable SVG and native generator produce eight ICO sizes and the PNG without external image dependencies.
- Added configurable publish destinations so new builds can be created beside running previews.
- Recorded the required commit/changelog/version workflow in the project instructions and regeneration specification.
- Made the desktop version label read assembly metadata, with `Directory.Build.props` as the single source of the application version.

Validation: the account/sync regression suite passed 13/13 checks. The icon preview passed Release build, portable publish, UI/tray-resource smoke checks, all eight ICO-frame checks and exact native executable-icon comparison. The 0.2.0 Release build, publish, executable-version check and UI/tray-resource smoke check passed; the rendered footer displays `Preview 0.2.0`. See [docs/VALIDATION.md](docs/VALIDATION.md). Hosted access authorization and live taskbar/tray observation remain separate manual checks.

## 0.1.0

Initial Windows x64 preview with a clean four-project architecture, automatic Git-backed folder synchronization, three-way conflict preservation, bounded streaming compression/part splitting, and regeneration/protocol documentation.
