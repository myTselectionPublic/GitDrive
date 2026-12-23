# Publishing the GitDrive site

The self-contained [site](../site/index.html) uses relative links for assets. Open the HTML directly or serve the project locally. The screenshot gallery works without a build step. With JavaScript disabled, the links open the PNGs directly.

## Deploy when ready

1. Review the public files in `site/` and push the approved source changes to `main`. Publishing the app ZIP as a GitHub Release is a separate step. Review [third-party obligations](THIRD_PARTY.md) before distributing binaries.
2. Open [Settings → Pages](https://github.com/myTselectionPublic/GitDrive/settings/pages). Under **Build and deployment**, choose **GitHub Actions** as the source.
3. In [Actions → Publish GitDrive site](https://github.com/myTselectionPublic/GitDrive/actions/workflows/pages.yml), select **Run workflow** on `main`. Approve the Pages deployment if the environment requires it.
4. Check the URL reported by the deployment. The expected project address is [mytselectionpublic.github.io/GitDrive/](https://mytselectionpublic.github.io/GitDrive/). Test the screenshot links, Releases, user guide and FAQ. Once live, add the URL to the repository’s About section.

The [workflow](../.github/workflows/pages.yml) runs only on manual dispatch. Only `site/` goes into the Pages artifact. Git tags, pushes and local application builds do not deploy the site. See [GitHub’s custom workflow guidance](https://docs.github.com/en/pages/getting-started-with-github-pages/using-custom-workflows-with-github-pages).

## Update the screenshots

Run the packaged UI smoke check from the repository root in PowerShell. Use an isolated output directory.

```powershell
$probe = Join-Path $PWD ('.tools/docs-' + [guid]::NewGuid())
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
$exe = "artifacts/v$version/win-x64/GitDrive.Desktop.exe"
New-Item -ItemType Directory -Path $probe | Out-Null
$arguments = '--smoke-test "{0}/overview.png"' -f $probe
$process = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if ($process.ExitCode) { throw 'UI render failed' }
```

Inspect the images for personal details before copying them. Keep only the twenty-one public renders below in `site/assets/`. The sidebar logo comes from `src/GitDrive.Desktop/Assets/GitDrive.svg`.

| Smoke output | Public name |
| --- | --- |
| overview.png | overview.png |
| encryption.png | encryption.png |
| key-management.png | key-management.png |
| dashboard.png | dashboard.png |
| dashboard-dark.png | dashboard-dark.png |
| timeline.png | timeline.png |
| issues.png | issues.png |
| browser.png | browser.png |
| performance.png | performance.png |
| updates.png | updates.png |
| capacity.png | capacity.png |
| create-repository-github.png | setup.png |
| safety.png | safety.png |
| recovery.png | recovery.png |
| storage.png | storage.png |
| profiles.png | profiles.png |
| sync-options.png | sync-options.png |
| portability.png | portability.png |
| schedule.png | schedule.png |
| backups.png | backups.png |
| diagnostics.png | diagnostics.png |

Use the same files in the README and gallery. Update version references in README.md, docs/GUIDE.md and site/index.html when releasing. Check both direct download URLs against the release assets and compare their SHA-256 digests before deploying. If the project moves, update the GitHub links and social preview URL.
