#!/usr/bin/env python3
"""Tries the files of a release the way a stranger does, on the system this runs on.

    python tools/try-download/try-download.py --files <folder> --version 1.1.0 [--library]

<folder> holds what the release page offers: the archives, SHA256SUMS.txt and, with --library, the package
Rendlio.Sheets.<version>.nupkg. Nothing else of this repository is used, so that what passes here is the
download and not the source beside it.

The archive of this system:
  1. its SHA-256 is the one in SHA256SUMS.txt;
  2. unpacked into an empty folder, `rendlio --version` starts and names the version;
  3. it converts a small invoice whose formulas have no saved result. The report says that the formula library
     answered, and the PDF carries the typed words and, from 1.1.0 on, the calculated numbers.
The package, with --library: a new program that references Rendlio.Sheets from that folder alone builds, converts
the same invoice and finds the same in the PDF. It needs the .NET SDK and nuget.org for the packages ours asks for.

Only the standard library of Python, on purpose: it runs on every machine of GitHub as it is. Exit 0 = every step
passed, 1 = one did not, and the last line says which.
"""
import argparse
import hashlib
import json
import os
import platform
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile
import zlib

MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
REL = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PACKAGE = "http://schemas.openxmlformats.org/package/2006/"
XML = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n'

# An invoice as a program writes it that calculates nothing: three formulas, none with a saved result, and one
# conditional format with a formula. Excel prints 3579.75, 286.38 and 3,866.13.
TYPED = ["Desk", "Chair", "1234.5", "2345.25", "Total", "To pay"]
CALCULATED = ["3579.75", "286.38", "3,866.13"]
INVOICE = {
    "[Content_Types].xml": f'<Types xmlns="{PACKAGE}content-types">'
        f'<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        '<Default Extension="xml" ContentType="application/xml"/>'
        + "".join(f'<Override PartName="/xl/{part}.xml" ContentType="application/vnd.openxmlformats-officedocument.'
                  f'spreadsheetml.{kind}+xml"/>'
                  for part, kind in (("workbook", "sheet.main"), ("worksheets/sheet1", "worksheet"), ("styles", "styles")))
        + "</Types>",
    "_rels/.rels": f'<Relationships xmlns="{PACKAGE}relationships"><Relationship Id="rId1" Type="{REL}/officeDocument" '
        'Target="xl/workbook.xml"/></Relationships>',
    "xl/workbook.xml": f'<workbook xmlns="{MAIN}" xmlns:r="{REL}"><sheets><sheet name="Invoice" sheetId="1" '
        'r:id="rId1"/></sheets></workbook>',
    "xl/_rels/workbook.xml.rels": f'<Relationships xmlns="{PACKAGE}relationships">'
        f'<Relationship Id="rId1" Type="{REL}/worksheet" Target="worksheets/sheet1.xml"/>'
        f'<Relationship Id="rId2" Type="{REL}/styles" Target="styles.xml"/></Relationships>',
    "xl/styles.xml": f'<styleSheet xmlns="{MAIN}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>'
        '<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>'
        '</fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf/></cellStyleXfs>'
        '<cellXfs count="1"><xf/></cellXfs><dxfs count="1"><dxf><font><b/></font></dxf></dxfs></styleSheet>',
    "xl/worksheets/sheet1.xml": f'<worksheet xmlns="{MAIN}"><cols><col min="1" max="2" width="16" customWidth="1"/></cols>'
        "<sheetData>"
        + "".join(f'<row r="{row}"><c r="A{row}" t="inlineStr"><is><t>{name}</t></is></c>{cell}</row>'
                  for row, (name, cell) in enumerate((
                      ("Desk", '<c r="B1"><v>1234.5</v></c>'),
                      ("Chair", '<c r="B2"><v>2345.25</v></c>'),
                      ("Total", '<c r="B3"><f>SUM(B1:B2)</f></c>'),
                      ("Tax", '<c r="B4"><f>B3*0.08</f></c>'),
                      ("To pay", '<c r="B5" t="str"><f>TEXT(B3+B4,"#,##0.00")</f></c>')), 1))
        + '</sheetData><conditionalFormatting sqref="B1:B4"><cfRule type="expression" dxfId="0" priority="1">'
        "<formula>B1&gt;2000</formula></cfRule></conditionalFormatting></worksheet>",
}

# The program of somebody who has just read the package page, and the folder it may take Rendlio's packages from.
PROGRAM = """using Rendlio.Sheets;

SheetsConversionResult result = SheetsConverter.Convert("invoice.xlsx", "library.pdf");
File.WriteAllText("library.json", result.Report.ToJson());
Console.WriteLine($"{result.PageCount} page(s), {result.Status}");
"""
PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Rendlio.Sheets" Version="[{version}]" />
  </ItemGroup>
</Project>
"""
SOURCES = """<configuration>
  <packageSources>
    <clear />
    <add key="downloaded" value="{folder}" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="downloaded"><package pattern="Rendlio.*" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"""


class Failed(Exception):
    """A step that did not pass; the message names it."""


def say(text):
    print(text, flush=True)


def check(condition, text):
    if not condition:
        raise Failed(text)
    say(f"  ok: {text}")


def system():
    """The name our archives have for this system, or an end: there is no download to try."""
    machine = platform.machine().lower()
    arm = machine in ("arm64", "aarch64")
    name = {"Windows": "win-x64", "Linux": "linux-arm64" if arm else "linux-x64", "Darwin": "osx-arm64"}.get(platform.system())
    if name is None or (platform.system() == "Darwin" and not arm):
        raise Failed(f"there is no archive for {platform.system()} {machine}")
    return name


def run(command, folder, **environment):
    done = subprocess.run(command, cwd=folder, env={**os.environ, **environment}, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, timeout=900)
    text = done.stdout.decode("utf-8", "replace").strip()
    for line in text.splitlines()[-25:]:
        say(f"    | {line}")
    return done.returncode, text


def words(pdf):
    """The text of a PDF that Rendlio Sheets wrote, one line for each piece of text on a page."""
    with open(pdf, "rb") as file:
        data = file.read()
    objects = {}
    for number, dictionary, stream in re.findall(
            rb"(\d+) 0 obj\s*(<<.*?>>|\[.*?\])\s*(?:stream\r?\n(.*?)\r?\nendstream)?\s*endobj", data, re.S):
        if stream and b"/FlateDecode" in dictionary:
            stream = zlib.decompress(stream)
        objects[int(number)] = (dictionary, stream)

    def follow(dictionary, key):
        """The dictionary behind a key, whether it stands there or in an object of its own."""
        at = re.search(rb"/" + key + rb"\s*(?:(\d+) 0 R|(<<.*))", dictionary, re.S)
        return b"" if at is None else objects[int(at[1])][0] if at[1] else at[2]

    lines = []
    for dictionary, _ in list(objects.values()):
        if not re.search(rb"/Type\s*/Page\b", dictionary):
            continue
        letters = {}
        for name, font in re.findall(rb"/(F\d+)\s+(\d+) 0 R", follow(follow(dictionary, b"Resources") or dictionary, b"Font")):
            table = re.search(rb"/ToUnicode\s+(\d+) 0 R", objects[int(font)][0])
            letters[name] = letters_of(objects[int(table[1])][1]) if table else {}
        for content in re.findall(rb"(\d+) 0 R", re.search(rb"/Contents\s*(\[.*?\]|\d+ 0 R)", dictionary, re.S)[1]):
            for block in re.findall(rb"\bBT\b(.*?)\bET\b", objects[int(content)][1], re.S):
                font = re.search(rb"/(F\d+)\s", block)
                glyphs = b"".join(re.findall(rb"<([0-9A-Fa-f]+)>", block))
                lines.append("".join(letters[font[1]].get(glyphs[i:i + 4].upper(), "?") for i in range(0, len(glyphs), 4)))
    return lines


def letters_of(table):
    """Glyph number to letter, out of a ToUnicode table."""
    letter = lambda value: bytes.fromhex(value.decode()).decode("utf-16-be")
    found = {}
    for block in re.findall(rb"beginbfchar(.*?)endbfchar", table, re.S):
        for glyph, value in re.findall(rb"<([0-9A-Fa-f]{4})>\s*<([0-9A-Fa-f]+)>", block):
            found[glyph.upper()] = letter(value)
    for block in re.findall(rb"beginbfrange(.*?)endbfrange", table, re.S):
        for first, last, value in re.findall(rb"<([0-9A-Fa-f]{4})>\s*<([0-9A-Fa-f]{4})>\s*<([0-9A-Fa-f]{4})>", block):
            for step in range(int(last, 16) - int(first, 16) + 1):
                found[b"%04X" % (int(first, 16) + step)] = chr(int(value, 16) + step)
    return found


def look(folder, name, version, calculates):
    """Is the invoice on the page, and did the formula library answer?"""
    with open(os.path.join(folder, name + ".json"), encoding="utf-8") as file:
        report = json.load(file)
    check(report["engine"]["version"] == version, f"the report is of version {version}")
    evaluator = (report.get("formulas") or {}).get("expressionEvaluator") or {}
    check(evaluator.get("name") == "Formualizer" and evaluator.get("prepared") == 1 and evaluator.get("refused") == 0,
          "the formula library for this system was found and answered")
    page = words(os.path.join(folder, name + ".pdf"))
    for text in TYPED + (CALCULATED if calculates else []):
        check(text in page, f"the page says {text}")
    if not calculates:
        say(f"  (version {version} leaves a formula without a saved result empty, and its report says so)")


def archive(files, version, work, calculates):
    rid = system()
    name = f"rendlio-{version}-{rid}" + (".zip" if rid.startswith("win") else ".tar.gz")
    say(f"THE ARCHIVE {name}")
    path = os.path.join(files, name)
    with open(path, "rb") as file:
        digest = hashlib.sha256(file.read()).hexdigest()
    with open(os.path.join(files, "SHA256SUMS.txt"), encoding="utf-8") as file:
        listed = {line.split()[1].lstrip("*"): line.split()[0] for line in file if line.strip()}
    check(listed.get(name) == digest, f"its SHA-256 stands in SHA256SUMS.txt ({digest[:16]}...)")

    unpacked = os.path.join(work, "archive")
    os.makedirs(unpacked)
    if name.endswith(".zip"):
        with zipfile.ZipFile(path) as file:
            file.extractall(unpacked)
    else:
        subprocess.run(["tar", "-xzf", path, "-C", unpacked], check=True)
    program = os.path.join(unpacked, "rendlio" + (".exe" if rid.startswith("win") else ""))

    code, text = run([program, "--version"], work)
    check(code == 0 and text.startswith(f"Rendlio Sheets {version} ("), f"it starts and names version {version}")
    code, _ = run([program, "sheets", "convert", "invoice.xlsx", "-o", "archive.pdf", "--report", "archive.json"], work)
    check(code in ((0,) if calculates else (0, 1)), f"it converts the invoice (exit {code})")
    look(work, "archive", version, calculates)


def library(files, version, work):
    name = f"Rendlio.Sheets.{version}.nupkg"
    say(f"THE PACKAGE {name} in a new program")
    check(os.path.isfile(os.path.join(files, name)), "it is among the files")
    for file, text in (("Program.cs", PROGRAM), ("program.csproj", PROJECT.format(version=version)),
                       ("nuget.config", SOURCES.format(folder=os.path.abspath(files)))):
        with open(os.path.join(work, file), "w", encoding="utf-8") as out:
            out.write(text)
    # A package cache of its own: a package of that version that was installed here before is not the download.
    code, _ = run(["dotnet", "build", "-c", "Release", "-nologo"], work, NUGET_PACKAGES=os.path.join(work, "packages"))
    check(code == 0, "the program builds with the package")
    code, text = run(["dotnet", os.path.join("bin", "Release", "net10.0", "program.dll")], work)
    check(code == 0 and "1 page(s), Success" in text, "it converts the invoice")
    look(work, "library", version, True)


def main():
    parser = argparse.ArgumentParser(description="Tries the files of a release on this system.")
    parser.add_argument("--files", required=True, help="the folder with the files of the release")
    parser.add_argument("--version", required=True, help="the version they are of, such as 1.1.0")
    parser.add_argument("--library", action="store_true", help="try the package Rendlio.Sheets too")
    options = parser.parse_args()
    calculates = [int(part) for part in re.findall(r"\d+", options.version)[:2]] >= [1, 1]
    work = tempfile.mkdtemp(prefix="try-download-")
    say(f"{platform.system()} {platform.release()} {platform.machine()}, Python {platform.python_version()}")
    try:
        with zipfile.ZipFile(os.path.join(work, "invoice.xlsx"), "w", zipfile.ZIP_DEFLATED) as book:
            for part, text in INVOICE.items():
                book.writestr(part, XML + text)
        archive(options.files, options.version, work, calculates)
        if options.library:
            library(options.files, options.version, work)
    except (Failed, OSError, subprocess.SubprocessError) as failure:
        say(f"NOT PASSED: {failure}")
        return 1
    finally:
        shutil.rmtree(work, ignore_errors=True)
    say("EVERY STEP PASSED")
    return 0


if __name__ == "__main__":
    sys.exit(main())
