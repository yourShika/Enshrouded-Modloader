# Shared cases for choosing the mods

Both implementations of CONTRACTS.md 4.1 and 4.2 run these files: `core/resolve.cpp` (test
`tests/core_test.cpp`) and `Esl.Core` of the launcher. One file, one case.

| Field | Meaning |
|---|---|
| `input.side` | `client` or `server` |
| `input.loaderVersion` | optional, default `0.9.0` |
| `input.gameBuild` | optional, default `unknown` |
| `input.profile` | a complete profile file |
| `input.manifests[]` | one folder below `esl\mods`, in any order |
| `.folder` | name of the folder; also the key in `expect.states` and the `id` in `status.json` |
| `.manifest` | the `esl.mod.json` in it. Instead: `text` = a file with this text; neither = no file |
| `.disk` | optional, only for files that are not in order: `missing`, `changed` (other hash) or `x86`. All other files of `manifest.files` exist, are x64 and have the hash of the manifest |
| `input.foreignFiles` | files in the game folder: relative path to content (UTF-8). Evaluated with `loader/foreign.json` |
| `input.quarantine` | a complete `quarantine.json` |
| `expect.order` | ids in load order |
| `expect.states` | state per folder; `loaded` for everything in `order` |

Rules that these cases fix where the contract leaves room:

- Conflicts are looked at once, among the mods that all earlier checks let through. Only the mod
  that names the conflict stays off.
- Of several folders with one id only the folder with the name of the id counts, the others are
  `duplicate_id`. A single folder with another name than its id is `bad_manifest`.
- A loader version outside `loader`, and an untested build with `policy: block`, are `missing_dep`.
- A foreign mod counts only if a loader of its list `loadedBy` really starts: one of the `startFiles`
  of that loader is in the game folder, or our `dinput8.dll` starts it through `dinput8-chain.ini`,
  and nothing of its `needs` is missing. A switch (`notOff`) that is missing or unreadable is on.
- Order: always the smallest id whose needed and optional mods are placed already. If only
  optional entries are open, they do not count.
