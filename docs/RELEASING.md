# Publishing a release

For maintainers.

## Before a release

1. Set the same version in `src/Patches/Plugin.cs`, `Thunderstore/manifest.json` and `Thunderstore/thunderstore.toml`.
2. Describe the changes in `Thunderstore/CHANGELOG.md`. The GitHub release uses that text.
3. Run `dotnet build` and test the two files in `artifacts/release`, on PC and Quest.
4. Push to `main`.

## Release

On GitHub, open **Actions > Release** and press **Run workflow**. It builds the mod for PC and Quest, makes a GitHub release with both files, and uploads the PC version to Thunderstore. Untick the box to leave out Thunderstore.

If a step fails, fix the cause and use **Re-run failed jobs**. A GitHub release that already exists is left as it is, and Thunderstore gets the file from it.

The other workflow, **Build and validate**, only checks that every push still builds. Its file has no Quest version and no online play, so do not give it to players.

## What it needs

These are in the settings of the repository, under **Secrets and variables > Actions**:

| Secret | Value |
| --- | --- |
| `GAME_REFERENCE_ARCHIVE_URL` | Link to the private ZIP with the files from [`lib/README.md`](../lib/README.md) |
| `GAME_REFERENCE_ARCHIVE_TOKEN` | A token that can read it |
| `EOS_CONFIG` | The text of `Crawlspace2MP.eos.txt` |
| `TCLI_AUTH_TOKEN` | Token of a service account of the Thunderstore team. It can also be in the environment `thunderstore-release` |

The ZIP has to be updated when the game, `lib/mpassets`, `quest/mpassets.quest` or Epic's SDK changes.

Never commit game files, credentials or the archive.
