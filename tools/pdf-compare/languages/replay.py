"""Regenerate a language study and compare two readers' output to its saved observations."""
import argparse
import csv
import json
import subprocess
from pathlib import Path

import pypdfium2 as pdfium
from pypdf import PdfReader


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("study", type=Path, help="Study CSV")
    parser.add_argument("font", type=Path, help="Same TTF used in the study")
    parser.add_argument("output", type=Path, help="Directory for regenerated PDFs")
    args = parser.parse_args()
    with args.study.open(encoding="utf-8-sig", newline="") as file:
        rows = [row for row in csv.DictReader(file) if row["build"] == "candidate"]
    if not rows:
        parser.error("The CSV has no candidate cases.")
    cases = [{"Text": r["input"], "Width": float(r["cell_width_pt"] or 0)} for r in rows]
    args.output.mkdir(parents=True, exist_ok=True)
    subprocess.run(
        ["dotnet", "run", str(Path(__file__).with_name("render.cs").resolve()),
         "--", str(args.font.resolve()), str(args.output.resolve())],
        input=json.dumps(cases), text=True, check=True,
    )
    for mode in ("embedded", "builtin"):
        path = args.output / f"{mode}.pdf"
        reader = PdfReader(path)
        with pdfium.PdfDocument(path) as document:
            if len(reader.pages) != len(document) or len(document) != len(rows):
                raise ValueError(f"{path} has an unexpected page count")
            changes = 0
            exact = 0
            total_wide = 0
            for index, row in enumerate(rows):
                page = document[index]
                text_page = page.get_textpage()
                try:
                    extracted = {
                        "pypdf": reader.pages[index].extract_text(),
                        "PDFium": text_page.get_text_bounded().replace("\r\n", "\n"),
                    }
                finally:
                    text_page.close()
                    page.close()
                for engine, text in extracted.items():
                    if text != row[f"{mode}_{engine}_text"].replace("\r\n", "\n"):
                        changes += 1
                        print(f"{path.name} page {index+1}, {engine}: {text!r} "
                              f"(input {row['input']!r})")
                if row["case"] == "wide":
                    total_wide += 1
                    exact += all(text == row["input"] for text in extracted.values())
            print(f"{mode}: {exact}/{total_wide} ordinary cases recovered exactly "
                  f"by both readers; {changes} reader observations changed across all cases.")


if __name__ == "__main__":
    main()
