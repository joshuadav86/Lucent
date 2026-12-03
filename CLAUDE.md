# Working on Lucent

Where things live is in [docs/LAYOUT.md](docs/LAYOUT.md), what each feature does is in [docs/specs](docs/specs/README.md), and the rules for a change are in [CONTRIBUTING.md](CONTRIBUTING.md).

## Review helpers

Three read-only reviewers are in `.claude/agents`. Run the one that fits before marking a pull request ready, and fix or answer what it reports. Skip them for changes they don't cover (the website, docs, CI).

| Helper | Run it when the change |
| --- | --- |
| `parity-checker` | touches `src/Lucent.Windows`, `src/Lucent.Mac`, or `src/Lucent.Core` |
| `layout-checker` | changes how windows are sized, placed, docked, skinned, or switched between modes |
| `visual-reviewer` | adds or reworks a visual in `content/Presets` |

They add to CI's checks (`tools/ParityCheck`, `tools/LayoutCheck`, each app's layout check) and don't replace them.
