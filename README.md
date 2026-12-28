# 🎹 PianoMapper

PianoMapper is a local-first piano practice studio for learning to read sheet music and play the pieces you love.

> Load MusicXML, a photo, or a PDF of your sheet music\
> Play it on a MIDI piano or the on-screen 88 keys\
> Read notes on a live grand staff, practice pitch, timing and note length\
> Work through guided exercises

[![.NET 11](https://img.shields.io/badge/.NET-11-512bd4?style=flat-square&logo=dotnet)](PianoMapper.Web/PianoMapper.Web.csproj) [![Blazor](https://img.shields.io/badge/Blazor-WebAssembly%20PWA-512bd4?style=flat-square&logo=blazor)](PianoMapper.Web/) [![Docker](https://img.shields.io/badge/Docker-Compose-2496ed?style=flat-square&logo=docker)](compose.yaml) [![Audiveris](https://img.shields.io/badge/Audiveris-OMR-2e7d32?style=flat-square)](docs/user-guide.md#image-and-pdf-import) [![Web MIDI](https://img.shields.io/badge/Web%20MIDI-USB%20piano-black?style=flat-square)](docs/user-guide.md#browser)

## 🎓 Practice and play

- **Note reading.** Practice treble, bass or grand staff with ranges, ledger lines, key signatures, accidentals and chord inversions. The guided path recommends the next level from your practice history, and you can drill your weak notes.
- **Scales and chords.** Play major and natural, harmonic and melodic minor scales with fingering, one or both hands, in similar or contrary motion. Work on triads, their inversions and chord progressions in different keys.
- **Practice feedback.** Choose **Pitch only**, **Rhythm only** (note reading), **Pitch + rhythm**, **Pitch + hold**, or **Pitch + hold + rhythm**. **Wait for me** advances when you answer each prompt. In rhythm-graded modes, **Play along** follows the clock and records missed and extra notes. Use the timing gauge, review your results and retry difficult notes.
- **Score practice.** Play selected measures with a tempo cursor, following repeats, endings and D.C., D.S., coda and Fine jumps, or check notes at your own pace with **Pitch + hold with cursor**. Practice either staff while the app accompanies you with the other in timed practice.
- **Fingering.** Edit and lock fingerings, then regenerate suggestions for the remaining notes using your hand's reach profile.
- **Input and sound.** Play by MIDI, mouse, touch or computer keys (show **Free play** from the ☰ menu to enable them). Use the built-in piano sounds or compatible Roland MIDI piano output, and a metronome with tap tempo.

The [user guide](docs/user-guide.md) covers practice modes, timing, notation, keyboard controls and fingering. New to notation? Start with [music basics](docs/music-basics.md).

## 🎼 Bring your own scores

Import MusicXML (`.mxl`, `.musicxml`, `.xml`) or use the hosted app to recognize JPEG, PNG and PDF sheet music with Audiveris. Drop a file on the picker under **Scores**. Saved scores can be downloaded as MusicXML.

Optional [AI review](docs/ai-image-review.md) can help correct recognized scores. See [supported notation](docs/user-guide.md#what-musicxml-import-covers), [image and PDF import](docs/user-guide.md#image-and-pdf-import) and the [boundaries](#-boundaries) before importing.

## ⚡ Quick start

For the complete browser app on Linux x86_64, you'll need the .NET 11 SDK, Bash, Make, a running Docker installation with the Compose plugin, and the [first-run utilities](docs/make.md#prerequisites). Use a current desktop browser with WebAssembly, Web Audio and Canvas 2D support.

> [!IMPORTANT]
> The development launcher listens on all network interfaces and has no account authentication. Run it on a trusted network. See [remote access](docs/remote-access.md) and [server security guidance](docs/http-api.md#operating-the-score-routes) before making it available remotely.

From the repository root, trust the local HTTPS development certificate and start the app.

```bash
dotnet dev-certs https --trust
make
```

The launcher starts PostgreSQL in Docker and sets up Audiveris and PDF screening tools when needed. Open <https://localhost:5443>. If the browser rejects the certificate, see [HTTPS setup](docs/make.md#https).

1. If your browser requires an interaction to start audio, your first click, tap or computer key press will turn it on.
2. Optionally select the MIDI connection status next to **Audio** to play using a USB MIDI keyboard. Web MIDI requires a compatible browser and a secure context (HTTPS or localhost).
3. Open **Ode to Joy (very easy)** under **Scores** and select **Play score** above the grand staff. You should see the playback cursor move across the grand staff and hear the score.

When you're ready to practice, open **Practice** and select **Start recommended** under **Note reading** to begin the guided path.

See the [make guide](docs/make.md) for installing Audiveris on other platforms, using an existing PostgreSQL instance, and publishing the app.

## 💾 Offline practice and storage

Your score library, practice history and settings are stored in the browser profile. Use **Device storage** to export or restore a portable backup, including when moving to another browser or device. PostgreSQL stores the hosted app's AI import retry records and remembered OpenRouter keys.

For an installable progressive web app (PWA) with offline startup, run the published build on Linux x86_64.

```bash
make run-release
```

Open <https://localhost:5443>, show **Device storage** from the ☰ menu, and wait until it shows **Ready** under **Offline access** before disconnecting. MusicXML import, saved scores, practice and piano sounds work offline. Image and PDF recognition needs the running server. The published launcher binds to localhost by default.

For MusicXML practice without Docker or image recognition, run the standalone browser app locally.

```bash
dotnet run --project PianoMapper.Web/PianoMapper.Web.csproj --urls http://127.0.0.1:5080
```

Open <http://localhost:5080>. See [deployment](docs/deployment.md) to put this app online on AWS for a few cents a month, with a PC at home as the server for image import, [publishing by hand](docs/make.md#publishing-by-hand) for the standalone offline PWA, and [backup and recovery](docs/user-guide.md#backup-and-recovery) for moving your library between site addresses or devices.

## 🧪 Development

| Project | Purpose |
| --- | --- |
| [PianoMapper.Core](PianoMapper.Core/) | Music model, MusicXML import, layout, playback and grading |
| [PianoMapper.Web](PianoMapper.Web/) | Blazor WebAssembly PWA, MIDI, audio, canvas and browser storage |
| [PianoMapper.Server](PianoMapper.Server/) | ASP.NET Core host and score recognition APIs |
| [PianoMapper.Tests](PianoMapper.Tests/) | .NET and browser tests |

Run the .NET test suite with Docker running, excluding paid live AI evaluations.

```bash
dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter 'Category!=LiveApi'
```

Without Docker, run the non-integration tests.

```bash
dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter 'Category!=Integration&Category!=LiveApi'
```

Run the JavaScript tests with Node.js and verify a release build.

```bash
node --test PianoMapper.Tests/JavaScript/*.test.mjs
dotnet build PianoMapper.slnx --configuration Release
```

- [Browser test matrix](docs/browser-test-matrix.md)
- [Server routes and operating guidance](docs/http-api.md)
- [AI review correction contract](docs/ai-score-import-contract.md)
- [Domain glossary](CONTEXT.md)

## ⚖️ Boundaries

> [!IMPORTANT]
>
> - MusicXML import takes one part with one or two staves, or two single-staff parts. Meter changes at measure boundaries and numeric tempo changes are retained. Practice uses the opening tempo, and counts in with the opening meter. Mid-measure meter changes, cue notes and more than two staves cause readable import errors. Grace notes are played but optional in practice. Tremolos are drawn but played as plain notes.
> - Clef changes and trill lines are omitted from the drawing and listed under **Simplified on import**. Notes after a clef change keep their pitch on the treble and bass staves, with ledger lines where needed.
> - [Image and PDF import](docs/user-guide.md#image-and-pdf-import) screens for printed piano music on every page. The filter can miss unsuitable content or reject valid scores. Recognition is approximate. Check pitches, rhythm and fingering against the original before practicing.
> - [AI review](docs/ai-image-review.md) is experimental and off by default. It requires HTTPS, server configuration and your own OpenRouter key. Opting in for an import sends screened page images and recognized MusicXML to OpenRouter and may incur charges.
> - [D.C., D.S., coda and Fine jumps](docs/user-guide.md#repeats-endings-and-jumps) are taken at barlines only and need standard wording, such as "D.S. al Coda".
> - Timed exercises currently grade without audio output latency compensation, and sustain pedal input is ignored.
> - Each browser profile and site address has its own score library and progress. There are no accounts. Export backups in **Device storage** before clearing browser data or moving to another device.

<p align="center">
  <sub><em>Built with ❤️, ☕ and plenty of wrong notes 🎹✨</em></sub>
</p>
