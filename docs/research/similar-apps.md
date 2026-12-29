# Similar apps, and what sets PianoMapper apart

**Date:** 2026-12-28

**Question:** Which programs already do what PianoMapper does, and what is different about ours?

**Evidence type:** product pages, store listings and READMEs, read on the date above. **None of the apps was tried.** "Not stated" means that the pages we read don't mention a feature, so the app may still have it. Prices change, so check them again before quoting them.

## Summary

1. **No single feature of PianoMapper is unique.** Practice with your own scores, waiting for the right key, scanning, fingering suggestions and grading of hold length all exist elsewhere.
2. **The combination is what we didn't find elsewhere:** your own MusicXML, photos and PDFs, separate verdicts for pitch, timing and hold length, and generated exercises, free and without an account.
3. **SightReader is the closest overall.** It generates exercises, marks early and late notes, shows how long you held them and accepts your own sheet music. It runs on iPhone and iPad, and your own uploads need its paid plan.
4. **The course apps are a different product.** They sell lessons and a song catalog.

## The closest apps

| App | Runs on | Your own music | Waits for the right key | Early or late | Hold length | Exercises | Price |
| --- | --- | --- | --- | --- | --- | --- | --- |
| **PianoMapper** | Web browser | MusicXML; photos and PDFs through the server | Yes | Yes | Yes | Generated: note reading, scales, chords | Free, no account |
| [SightReader](https://apps.apple.com/app/id6777734489) | iPhone, iPad | Yes, with Pro; formats not stated | Not stated | Yes | Yes | Generated: notes, scales, chords and more | Free tier; Pro $5.99 or $57.99 |
| [Scoreflection](https://www.scoreflection.com/) (open beta) | iPhone, Android, web | MusicXML, Guitar Pro, ABC and others; scanning in development | Not stated | Grades timing | Yes | Flash notes, chord builder, trouble spots | Free for reading; grading needs Practice, €9.99 a month or €99 a year |
| [midipiano.app](https://midipiano.app/) | Web browser | MusicXML, MEI | Yes | Not stated | Not stated | Graded catalog, a new piece every day | [Free](https://alternativeto.net/software/midipiano-app/about/), no account |
| [Etude](https://github.com/michaelvessia/etude) | Chromium browsers | MusicXML | Not stated | Grades timing | Not stated | Not stated | Open source (MIT) |
| [Soundslice](https://www.soundslice.com/plans) | Web browser | MusicXML, Guitar Pro, photos, PDFs | [Yes](https://www.soundslice.com/practice-piano/) | Not stated | Not stated | Not stated | Free with 2 scanned pages a month; Plus $5 a month |
| [Amadeus](https://apps.apple.com/app/id6751009429) | iPhone, iPad | MusicXML, ABC, photos, PDFs | Yes | Not stated | Not stated | Not stated | 3 free uploads; Pro $4.99, or $49.99 a year |
| [pianotrainer](https://apps.apple.com/app/id6819183791) | iPad | Photos, PDFs | Not stated | Shows timing by color | Not stated | Not stated | Free for 3 pieces a day; Pro $22.99 a year |

## Other kinds of apps

| Kind | Examples | How they differ from PianoMapper |
| --- | --- | --- |
| Large practice library | [Piano Marvel](https://pianomarvel.com/pricing) | More than 25,000 songs, lessons, tools for teachers and a [sight-reading test](https://pianomarvel.com/feature/sasr) with 90 sublevels. Practice Mode waits for you. [Uploads](https://pianomarvel.com/feature/uploads) need a paid plan, at $17.99 a month or $129.99 a year. |
| Falling notes | [Synthesia](https://synthesiagame.com/), [Sightread](https://github.com/huytd/sightread) | Falling notes come first. Synthesia can also show notation, waits for the right note in melody practice, and opens MIDI and MusicXML files. It was $29 in a sale, regularly $39. Sightread is for playing "without needing to learn sheet music". |
| Exercise generator | [Sight Reading Factory](https://www.sightreadingfactory.com/) | Generates sight-reading exercises for more than 30 instruments and assesses accuracy, timing and intonation. Import of your own scores isn't stated. |
| Courses | [Simply Piano](https://www.hellosimply.com/simply-piano), [flowkey](https://www.flowkey.com/en), Skoove, Playground Sessions | Step-by-step lessons and popular songs, mostly by subscription. |

## Our four differences, checked

Four differences were chosen on 2026-12-18 as the ones future work must protect. This is how they hold up:

| Difference | Still sets us apart? | Why |
| --- | --- | --- |
| Real notation | Partly | It separates us from the falling-notes apps. Soundslice, SightReader, Scoreflection, midipiano.app and Etude show notation too. |
| Your own music | Partly | All seven apps in the first table accept it. Few take MusicXML, photos and PDFs together: only Soundslice and Amadeus say so. |
| Three-way grading | Partly | SightReader and Scoreflection also cover pitch, timing and hold length. Choosing which of the three to be graded on is something we saw only in PianoMapper. |
| Local-first and free | **Yes, the strongest** | Most of the others put imports, scans or grading behind a paid plan or a limit. midipiano.app and Etude come closest, but neither mentions photos, PDFs or hold length. Scoreflection also grades on the device and keeps its library offline, but its grading needs an account and a paid plan. |

One smaller difference is **fingering for your hand**. You can lock the fingerings you want, and the app suggests the rest from your hand's reach. Amadeus and Scoreflection suggest fingerings too, but their pages don't mention reach or locking.

## Where others are ahead

- **Teaching.** Video lessons, teacher accounts and licensed songs. PianoMapper has guided paths but no lessons.
- **iPhone and iPad.** Native apps connect to a MIDI piano there. Web MIDI has [limited browser support](https://developer.mozilla.org/en-US/docs/Web/API/Web_MIDI_API), and midipiano.app sends iPhone and iPad users to a special browser.
- **Acoustic pianos.** SightReader and Scoreflection can listen through the microphone. PianoMapper needs MIDI, the on-screen piano or computer keys.
- **Measured progress.** Piano Marvel's test gives a score from 100 to 1900 that can be compared over time.
- **Known limits of ours.** Use of the sustain pedal isn't graded, timed exercises don't compensate for audio delay, a score can have one piano part with up to two staves, and scans must be checked by hand. See [Boundaries](../../README.md#-boundaries).
- **License.** Etude is open source under MIT. This repository has no license file, so it shouldn't be described as open source yet.

## What this means for PianoMapper

- **Lead with the combination:** learn to read the music you already own, see whether pitch, timing or hold length went wrong, for free and without an account.
- **Don't lead with** scanning, waiting for the right key or hold-length grading alone. Others have each of them.
- **Watch SightReader and Scoreflection.** They are closest to our grading, and Scoreflection is adding scanning.

## Not verified

- **PianoFlow.** A search summary says that it scores timing, rhythm and duration, and imports MusicXML and MIDI. Its [listing](https://index.dodopayments.com/pianolearnings-com) couldn't be opened, so it isn't in the tables.
- **Skoove, Playground Sessions and sightread.dev.** The Skoove and sightread.dev pages returned no usable text, and we didn't open a Playground Sessions page. What is said about the first two comes from a search summary of a [sponsored comparison](https://hackernoon.com/best-piano-learning-apps-in-2026-an-in-depth-comparison-of-music-education-technology).
- **Piano Marvel's upload formats.** One of its pages lists [MusicXML and PDF](https://pianomarvel.com/new-features), another [MIDI, MusicXML and audio](https://pianomarvel.com/feature/uploads).
- **How well anything works.** Recognition and grading quality can only be compared by trying the apps with the same score.
