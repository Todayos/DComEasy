"""Inspect generated regression PDFs with PyMuPDF (developer test dependency only)."""
import pathlib
import re
import sys
import pymupdf

directory = pathlib.Path(sys.argv[1])
for language in ("zh-CN", "en-US"):
    with pymupdf.open(directory / f"{language}.pdf") as document:
        text = "\n".join(page.get_text() for page in document)
        compact = re.sub(r"\s+", "", text)
        for marker in ("报告中文测试", "LONG-ROW-90不得丢失", "END-50", "Snapshotvalue50"):
            assert marker in compact, (language, "missing text", marker)
        assert len(document) > 1, "fixture must exercise pagination"
        for page in document:
            assert "REPORT-TEST-PC" in page.get_text(), "page metadata must repeat"
            for word in page.get_text("words"):
                assert word[0] >= 30 and word[2] <= page.rect.width - 30, (language, page.number, "horizontal overflow", word)
                assert word[1] >= 15 and word[3] <= page.rect.height - 8, (language, page.number, "vertical overflow", word)
        header = "检查项" if language == "zh-CN" else "Check"
        for index in (0, 1):
            assert header in document[index].get_text().splitlines(), (language, index + 1, "missing table header", header)
        for index in (0, 1, len(document) - 1):
            document[index].get_pixmap(matrix=pymupdf.Matrix(1.3, 1.3)).save(directory / f"{language}-page-{index + 1}.png")
        print(f"PASS: {language}, {len(document)} pages, Chinese text, long rows, repeated headers, page bounds")
