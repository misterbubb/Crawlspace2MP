# Contributing

Thanks for helping out! Small, focused pull requests are the easiest to review.

## Before you open a pull request

- Build the PC version, and the Quest version too if you changed anything both use. See [Building from source](docs/BUILDING.md).
- Test it with another player if you can. If you could only check that it builds, say so.
- Mention anything that affects saves, progress or compatibility with other versions.
- Add changes that players will notice to `Thunderstore/CHANGELOG.md`.

## Writing code for both PC and Quest

- Read private game fields with `GameField(...)`.
- Use `UnityKey<T>` for dictionaries and sets with Unity objects as keys.

Normal reflection and dictionaries work on PC but fail silently on Quest. [`quest/BUILDING.md`](quest/BUILDING.md#notes-for-contributors) explains why.

## Please don't commit

- Game files, decompiled code or built packages
- Epic's SDK, or credentials of any kind
