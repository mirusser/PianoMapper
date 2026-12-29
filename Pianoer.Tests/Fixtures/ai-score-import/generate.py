#!/usr/bin/env python3
"""Generate original evaluation scores and their engraved PNGs.

Requires verovio 6.4.1, CairoSVG 2.9.1, Pillow 13.0.0 and pypdf 6.4.2. The music is dedicated to the
public domain under CC0-1.0; see README.md.
"""
from pathlib import Path
from io import BytesIO
import random
from xml.etree import ElementTree as ET

import cairosvg
import verovio
from PIL import Image, ImageFilter
from pypdf import PdfReader, PdfWriter
from pypdf.generic import ArrayObject, ByteStringObject

ROOT = Path(__file__).resolve().parent


def add(parent, name, value=None, **attributes):
    element = ET.SubElement(parent, name, attributes)
    if value is not None:
        element.text = str(value)
    return element


def note(measure, pitch, duration, kind, staff, finger=None, chord=False):
    element = add(measure, "note")
    if chord:
        add(element, "chord")
    if pitch is None:
        add(element, "rest")
    else:
        pitched = add(element, "pitch")
        add(pitched, "step", pitch[0])
        add(pitched, "octave", pitch[1])
    add(element, "duration", duration)
    add(element, "voice", staff)
    add(element, "type", kind)
    add(element, "staff", staff)
    if finger is not None:
        add(add(add(element, "notations"), "technical"), "fingering", finger)


def make_score(name, count):
    root = ET.Element("score-partwise", version="4.0")
    add(add(root, "work"), "work-title", name)
    part_list = add(root, "part-list")
    add(add(part_list, "score-part", id="P1"), "part-name", "Piano")
    part = add(root, "part", id="P1")
    for index in range(count):
        measure = add(part, "measure", number=str(index + 1))
        if index == 0:
            attributes = add(measure, "attributes")
            add(attributes, "divisions", 2)
            add(add(attributes, "key"), "fifths", 0)
            time = add(attributes, "time")
            add(time, "beats", 4)
            add(time, "beat-type", 4)
            add(attributes, "staves", 2)
            for number, sign, line in [(1, "G", 2), (2, "F", 4)]:
                clef = add(attributes, "clef", number=str(number))
                add(clef, "sign", sign)
                add(clef, "line", line)
        if count == 18 and index in (6, 12):
            add(measure, "print", **{"new-page": "yes"})
        elif count > 4 and index in (2, 4, 6, 8, 10, 14, 16):
            add(measure, "print", **{"new-system": "yes"})
        if count == 4:
            note(measure, ("C", 4), 2, "quarter", 1, 1)
            note(measure, ("E", 4), 2, "quarter", 1, 3, chord=True)
            note(measure, ("C", 4), 2, "quarter", 1, 1)
            note(measure, None, 2, "quarter", 1)
            note(measure, ("G", 4), 2, "quarter", 1, 5)
            add(add(measure, "backup"), "duration", 8)
            note(measure, ("C", 3), 4, "half", 2, 5)
            note(measure, ("G", 2), 4, "half", 2, 1)
        else:
            pitches = [("C", 4), ("D", 4), ("E", 4), ("G", 4),
                       ("A", 4), ("G", 4), ("E", 4), ("D", 4)]
            for offset in range(8):
                pitch = None if count == 18 and index == 1 and offset == 3 else pitches[(offset + index) % len(pitches)]
                note(measure, pitch, 1, "eighth", 1,
                     (offset % 5) + 1 if index == 0 else None)
                if count == 18 and index == 0 and offset == 0:
                    note(measure, ("E", 4), 1, "eighth", 1, 3, chord=True)
            add(add(measure, "backup"), "duration", 8)
            for offset in range(4):
                note(measure, [("C", 3), ("G", 2), ("E", 3), ("G", 2)][(offset + index) % 4],
                     2, "quarter", 2)
    ET.indent(root)
    return ET.tostring(root, encoding="unicode", xml_declaration=True)


def write_pdf(name, pages, password=None):
    writer = PdfWriter()
    for page in pages:
        writer.add_page(page)
    if password:
        # A fixed identifier is appropriate for this public test fixture only.
        writer._ID = ArrayObject([ByteStringObject(b"pianomapper-test"), ByteStringObject(b"pianomapper-test")])
        writer.encrypt(password, algorithm="RC4-128")
    writer.write(ROOT / name)


def pdf_pages(svg_pages):
    return [PdfReader(BytesIO(cairosvg.svg2pdf(bytestring=svg.encode()))).pages[0] for svg in svg_pages]


def generate_pdfs():
    xml = make_score("AI import multipage", 18)
    (ROOT / "multipage.musicxml").write_text(xml, encoding="utf-8")
    toolkit = verovio.toolkit()
    toolkit.resetXmlIdSeed(42)
    toolkit.setOptions({"pageWidth": 1800, "pageHeight": 2400, "scale": 50, "breaks": "encoded"})
    if not toolkit.loadData(xml) or toolkit.getPageCount() != 3:
        raise RuntimeError("Expected three pages for multipage")
    svg_pages = [toolkit.renderToSVG(page) for page in range(1, 4)]
    pages = pdf_pages(svg_pages)
    write_pdf("multipage.pdf", pages)
    clean = verovio.toolkit()
    clean.resetXmlIdSeed(42)
    clean.setOptions({"pageWidth": 1800, "pageHeight": 2400, "scale": 50,
                      "adjustPageHeight": True, "breaks": "encoded"})
    clean.loadData(make_score("AI import clean", 4))
    clean_page = pdf_pages([clean.renderToSVG(1)])[0]
    write_pdf("clean.pdf", [clean_page])
    write_pdf("two-pieces.pdf", [pages[0], pages[0]])
    blank = PdfWriter().add_blank_page(width=float(clean_page.mediabox.width), height=float(clean_page.mediabox.height))
    write_pdf("blank-page.pdf", [clean_page, blank, clean_page])
    write_pdf("encrypted.pdf", [clean_page], password="piano")

    rng = random.Random(42)
    scans = []
    for svg in svg_pages:
        png = cairosvg.svg2png(bytestring=svg.encode(), scale=2, background_color="white")
        with Image.open(BytesIO(png)) as source:
            image = source.convert("L").rotate(0.3, fillcolor=255).filter(ImageFilter.GaussianBlur(0.3))
        for _ in range(1500):
            image.putpixel((rng.randrange(image.width), rng.randrange(image.height)), rng.randrange(180, 256))
        scans.append(image.convert("RGB"))
    buffer = BytesIO()
    scans[0].save(buffer, format="PDF", save_all=True, append_images=scans[1:],
                  resolution=144, creationDate=None, modDate=None)
    write_pdf("multipage-scanned.pdf", PdfReader(buffer).pages)


def main():
    generate_pdfs()
    for basename, title, count in [("clean", "AI import clean", 4),
                                   ("dense", "AI import dense", 8)]:
        xml = make_score(title, count)
        (ROOT / f"{basename}.musicxml").write_text(xml, encoding="utf-8")
        toolkit = verovio.toolkit()
        toolkit.setOptions({"pageWidth": 1800, "pageHeight": 2400, "scale": 50,
                            "adjustPageHeight": True, "breaks": "encoded"})
        if not toolkit.loadData(xml):
            raise RuntimeError(f"Verovio could not load {basename}")
        if toolkit.getPageCount() != 1:
            raise RuntimeError(f"Expected one page for {basename}")
        cairosvg.svg2png(bytestring=toolkit.renderToSVG(1).encode(),
                         write_to=str(ROOT / f"{basename}.png"), scale=2,
                         background_color="white")
        # Keep the page dimensions while simulating loss of scan resolution.
        scale = 0.35 if basename == "clean" else 0.55
        with Image.open(ROOT / f"{basename}.png") as image:
            image.convert("RGB").resize(
                (round(image.width * scale), round(image.height * scale)), Image.Resampling.LANCZOS
            ).resize(image.size, Image.Resampling.LANCZOS).save(ROOT / f"{basename}-blurred.png")

    # Deliberate, labelled recognition-like errors for deterministic patch tests.
    # This file is not presented as Audiveris output.
    root = ET.fromstring(make_score("AI import clean", 4))
    measure = root.find("part/measure")
    notes = measure.findall("note")
    notes[1].find("pitch/step").text = "F"
    notes[2].find("pitch/step").text = "D"
    for element in notes[:2]:
        element.find("duration").text = "1"
        element.find("type").text = "eighth"
    notes[2].find("duration").text = "3"
    notes[2].insert(list(notes[2]).index(notes[2].find("type")) + 1, ET.Element("dot"))
    notes[3].remove(notes[3].find("rest"))
    pitch = ET.Element("pitch")
    add(pitch, "step", "A")
    add(pitch, "octave", 4)
    notes[3].insert(0, pitch)
    notes[4].remove(notes[4].find("pitch"))
    notes[4].insert(0, ET.Element("rest"))
    notes[4].remove(notes[4].find("notations"))
    notes[5].find("pitch/step").text = "D"
    ET.indent(root)
    (ROOT / "synthetic-errors.musicxml").write_text(
        ET.tostring(root, encoding="unicode", xml_declaration=True), encoding="utf-8")


if __name__ == "__main__":
    main()
