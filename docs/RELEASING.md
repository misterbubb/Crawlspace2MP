# Publishing a release

For maintainers.

## Before a release

1. Set the same version in `src/Patches/Plugin.cs`, `Thunderstore/manifest.json` and `Thunderstore/thunderstore.toml`.
2. Describe the changes in `Thunderstore/CHANGELOG.md`.
3. Test the exact files that will be published, on PC and Quest.

A release has two files: the Thunderstore package for PC, and `Crawlspace2MP-Quest` for the headset.

## By hand

1. Run `dotnet build`. Both files are in `artifacts/release`.
2. Test them, then create a GitHub release with the version as its tag and attach both.
3. Upload the `Bub-Crawlspace2MP` file to Thunderstore.

## With GitHub Actions

Pushing a `vMAJOR.MINOR.PATCH` tag builds both files and prepares a GitHub release. **Actions > Build and validate** builds them without releasing. **Actions > Publish to Thunderstore** then uploads the package of an existing GitHub release, so a release can also stay on GitHub only.

The workflows stop when versions don't match, a release already exists, or anything needed for online play or Quest is missing.

They need this setup in the repository settings:

| Kind | Name | Value |
| --- | --- | --- |
| Secret | `GAME_REFERENCE_ARCHIVE_URL` | Private link to a ZIP with the files from [`lib/README.md`](../lib/README.md) |
| Secret | `GAME_REFERENCE_ARCHIVE_TOKEN` | Only if that link needs a token |
| Secret | `EOS_CONFIG` | The text of `Crawlspace2MP.eos.txt`, used for releases only |
| Variable | `THUNDERSTORE_NAMESPACE` | The Thunderstore team, `Bub` |
| Environment | `github-release` | With required reviewers |
| Environment | `thunderstore-release` | With required reviewers and the secret `TCLI_AUTH_TOKEN` |

Pull requests from forks cannot use these secrets, so their build stops early. Check such changes on a branch of this repository.

Never commit game files, credentials or the archive.
