# Contributing

Thanks for helping improve Crawlspace 2 Multiplayer. Keep changes focused, preserve existing multiplayer behavior, and describe compatibility or progression impact clearly.

Before opening a pull request:

- Build `Crawlspace2MP.sln` in Release configuration with the private game references described in `lib/README.md`.
- Test the affected multiplayer path when a game installation and another player are available. State when a change was only compile-checked.
- Update `Thunderstore/CHANGELOG.md` for user-visible changes. Keep the plugin version and Thunderstore manifest synchronized for releases.
- Do not add game assemblies, credentials, generated packages, or decompiled game files.
- Preserve third-party notices and license terms.

Keep `main` buildable. Maintainers review and merge pull requests. GitHub and Thunderstore releases require maintainer approval.
