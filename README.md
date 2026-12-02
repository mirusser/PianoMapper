# 🎹 PianoMapper

**A local-first piano practice studio: read, play, import, and improve at a MIDI piano, the on-screen keyboard, or your computer keyboard.**

> **Practice, by design:**
>
> Load MusicXML, a photo, or a PDF of your sheet music.\
> Play it on a MIDI piano or the on-screen 88 keys.\
> Watch early, late, and wrong notes appear on a live grand staff.\
> Drill note reading with exercises built from your own history.

</br>

<sub>![.NET 10](https://img.shields.io/badge/.NET-10-512bd4?style=flat-square&logo=dotnet) ![Blazor](https://img.shields.io/badge/Blazor-WebAssembly%20PWA-512bd4?style=flat-square&logo=blazor) ![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169e1?style=flat-square&logo=postgresql) ![Docker](https://img.shields.io/badge/Docker-Compose-2496ed?style=flat-square&logo=docker) ![Audiveris](https://img.shields.io/badge/Audiveris-OMR-2e7d32?style=flat-square) ![Web MIDI](https://img.shields.io/badge/Web%20MIDI-USB%20piano-black?style=flat-square)</sub>

## 📝 TL;DR

**Run `make`, open `http://localhost:5080`, select Enable audio, and load a score.**

PianoMapper ships three clients on one engine (`PianoMapper.Core`): a browser app hosted by ASP.NET Core with sheet-music recognition and a saved-score library, the same browser app as a standalone PWA, and an OpenTK desktop app.

### Why?

Reading music means linking a dot on the staff to a key under your finger, at the right moment, for the right length. PianoMapper checks all three (pitch, timing, hold) on generated exercises and on the scores you want to play.

## ✨ Features

### 🎓 Learn to read

- Note-reading exercises for treble, bass, or grand staff: five-note ranges, octaves, ledger lines, keys, accidentals, triad inversions.
- Five practice focuses, from pitch only to pitch + hold + rhythm. Pace them with **Wait for me** or **Play along**.
- A timing gauge during the run, then a review of pitch, timing, and missed notes with a one-click retry.
- A guided path that picks the next exercise from your progress history.

### 🎼 Play your scores

- Import MusicXML (`.mxl`, `.musicxml`, `.xml`), or JPEG, PNG, and PDF through Audiveris recognition.
- Opt in to AI review of image and PDF imports (experimental, OpenRouter).
- Play back with repeats, endings, a tempo cursor, measure ranges, and per-staff practice.
- Read a grand staff with ties, beams, tuplets, octave shifts, fingering, beat lines, and note-length bars.
- Edit fingering, lock corrections, and regenerate the rest from your hand's reach profile.
- Save scores to a PostgreSQL library and download any of them as `.mxl`.

### 🎹 Plug in

- USB MIDI in the browser with velocity, plus Roland FP-10 output for sound and metronome clicks.
- An 88-key on-screen piano for mouse and touch, and an optional computer-key layout.
- A metronome with tap tempo and irregular-meter groupings.
- An installable PWA that starts offline. The hosted app also saves progress to PostgreSQL.

## ⚡ Quick Start

| I want to… | Run |
| --- | --- |
| Use the full browser app **(recommended)** | `make` |
| Use the full browser app, AOT-compiled | `make run-release` |
| Try MusicXML in a standalone PWA (no server) | `dotnet run --project PianoMapper.Web/PianoMapper.Web.csproj` |
| Run the desktop app | `dotnet run --project PianoMapper/PianoMapper.csproj` |

`make` starts PostgreSQL in Docker, installs Audiveris into `.tools/` on first run, and serves the app at `http://localhost:5080`. Targets, environment variables, and publishing: [docs/make.md](docs/make.md).

### Your first session

1. Run `make` and open the printed URL.
2. Select **Enable audio**. Browsers block sound until you click something.
3. Select **Connect MIDI piano** (optional). On a Roland FP-10, use the square **USB COMPUTER** port and a data-capable cable.
4. Load a score and press **Play**, or open the note-reading exercise and pick a mode.

Web MIDI needs HTTPS or localhost. The on-screen piano and computer keys work without MIDI.

To open a score in the desktop app at launch:

```bash
dotnet run --project PianoMapper/PianoMapper.csproj -- --score path/to/piece.musicxml
```

## 🧠 Practice Modes

| Focus | What PianoMapper checks |
| --- | --- |
| **Pitch only** | The right key, no timing pressure |
| **Rhythm only** | Onset timing; any key answers |
| **Pitch + rhythm** | The right key on the beat |
| **Pitch + hold** | The right key for its written length |
| **Pitch + hold + rhythm** | All three |

**Wait for me** starts the clock on your first correct key and waits for each right note. **Play along** counts in one measure and keeps going, scoring missed and extra notes. Timing rules, scores, notation, and fingering: [docs/user-guide.md](docs/user-guide.md).

## 🎛️ Controls

| Function | Desktop | Browser |
| --- | --- | --- |
| Play notes | `A W S E D F R J U K I L ;` | MIDI, on-screen piano, or `Z S X D C V G B H N J M , L .` |
| Clear / abort practice | Space | `C` |
| Change octave | Arrow Down / Up, or `1`–`8` | On-page controls |
| Toggle staff / piano roll | Tab | n/a |
| Play or restart score | `P` | `P` |
| Previous / next measures | Page Up / Down | `[` / `]` |
| Start / retry practice | Enter | `T` |
| Random measure | `M` | `M` |
| Exit | `Q` | Close the tab |

Turn on computer-key playing under **Free play**. While it's on, `C` and `M` play notes; their buttons still work.

## 🧩 Requirements

| Path | Needs |
| --- | --- |
| All clients | .NET SDK 10.0 |
| Desktop | An OpenAL audio device and a display |
| Browser | A current desktop browser with WebAssembly, Web Audio, and Canvas 2D; Web MIDI for a USB piano |
| `make` | Bash, Make, Docker with the Compose plugin |
| Automatic Audiveris install | Linux x86_64 with `curl`, `ar`, `sha256sum`, `tar`, `unzstd` |
| `make run-release` | Linux x86_64 with `curl`, `gzip`, `sha512sum`, `tar` |

On other platforms, install Audiveris yourself and set `Omr__AudiverisExecutable`. Optional add-ons:

- [AI image review](docs/ai-image-review.md): an OpenRouter key and a vision model.
- [Alternate recognizer](docs/make.md#alternate-image-recognizer-oemer): [`uv`](https://docs.astral.sh/uv/) and about 650 MiB of disk.

## 🧪 Running Tests

```bash
# .NET tests; the database tests start a postgres:17-alpine container, so Docker must run
dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj

# Without Docker
dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "Category!=Integration"

# Browser JavaScript tests
node --test PianoMapper.Tests/JavaScript/*.test.mjs

# Release build
dotnet build PianoMapper.slnx --configuration Release
```

Without Docker, a bare `dotnet test` fails instead of skipping the database tests. Manual browser coverage lives in the [browser test matrix](docs/browser-test-matrix.md).

## 🧭 Project Map

| Project | Purpose |
| --- | --- |
| `PianoMapper.Core` | Music model, MusicXML import, layout, timing, playback scheduling, grading |
| `PianoMapper` | OpenTK/OpenAL desktop app |
| `PianoMapper.Web` | Blazor WebAssembly PWA: Web MIDI, Web Audio, canvas UI |
| `PianoMapper.Server` | ASP.NET Core host: Audiveris recognition, saved scores, progress |
| `PianoMapper.Tests` | .NET unit and integration tests, plus JavaScript tests |

- Running, configuration, and publishing: [docs/make.md](docs/make.md)
- Practice, notation, and fingering in depth: [docs/user-guide.md](docs/user-guide.md)
- AI image review: [docs/ai-image-review.md](docs/ai-image-review.md) and its [correction contract](docs/ai-score-import-contract.md)
- Server routes and progress sync: [docs/http-api.md](docs/http-api.md)
- Domain glossary: [CONTEXT.md](CONTEXT.md)
- New to reading music: [docs/music-basics.md](docs/music-basics.md)
- Running on another machine: [docs/remote-access.md](docs/remote-access.md)

## ⚖️ Boundaries

> [!IMPORTANT]
> - MusicXML import takes one two-staff part or two single-staff parts. Grace notes, tempo or meter changes, and more than two staves fail with a readable error.
> - Image and PDF recognition is approximate. Check pitches, rhythm, and fingering against the source before you practice.
> - AI review is experimental, sends your image and score to OpenRouter, and each review costs OpenRouter credit.
> - Playback ignores segno, coda, D.C., D.S., and Fine. The desktop client plays straight through.
> - Timed exercises don't compensate for audio output latency yet, and the sustain pedal is ignored.
> - The hosted server keeps one shared progress history. There are no accounts and no mobile layout.

---

<p align="center">
  <sub><em>Built with ❤️, ☕ and plenty of wrong notes 🎹✨</em></sub>
</p>
