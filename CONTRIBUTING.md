# Contributing to Lucent

Thanks for wanting to help. Lucent is a small, carefully kept codebase, so a few rules keep it that way.

## Open an issue first

Before you start on a new feature, a redesign, or a refactor, open an [issue](../../issues) so we can talk it through. Small bug fixes and typo fixes can go straight to a pull request.

Please don't send AI-generated refactors or feature overhauls nobody asked for. Pull requests like that may be closed without review. Using tools to help you write code is fine, as long as you understand and have tested every line you send.

## Where help is most welcome

- **New visuals.** Each one is a single HLSL shader in [`content/Presets`](content/Presets). The README shows a small example, and [`content/Shaders/Common.hlsli`](content/Shaders/Common.hlsli) lists the inputs and helpers.
- **Audio and DSP.** Analysis, the equalizer, and the editor's effects live in [`src/Lucent.Core`](src/Lucent.Core).
- **Bug reports** with steps to reproduce. Lucent's **🐞 Report a bug** button fills in the details for you.

## Ground rules

- **Windows and Mac stay at feature parity.** A change to one app goes into the other in the same pull request. The few exceptions are in [`docs/PARITY.md`](docs/PARITY.md).
- **Keep it focused.** One change per pull request, matching the style of the code around it.
- **Make sure it builds.** CI builds both apps and checks the shaders on every pull request, and it has to pass before anything merges.
- **Credit what isn't yours.** Presets, skins, and other art need their author's permission or an open licence, credited in the folder's `CREDITS.md`.

## Pull request titles

A pull request's title is what people read under **What's new** when Lucent updates, so it has to make sense to someone who has only used the app. Say what is different now, and be specific:

- **Name the thing and say what it is.** "The Plumage visual is replaced by Tiddlywinks, boxes that keep splitting", not "Tiddlywinks replaces Plumage".
- **Name both sides of a swap or a rename**, the old and the new.
- **Say where a change is and what it does for people.** "The queue window can search for a song, artist, or album", not "Queue improvements".
- **When there are too many to name**, give the number and the kind of thing. Replaced visuals are then listed under the title by name on their own, as long as each one is in `ReplacedVisuals` in [`AppSettings.cs`](src/Lucent.Core/Settings/AppSettings.cs).

Where the code lives is in [`docs/LAYOUT.md`](docs/LAYOUT.md), and what each feature does is in [`docs/specs`](docs/specs).

By contributing, you agree your work is released under the [MIT License](LICENSE).
