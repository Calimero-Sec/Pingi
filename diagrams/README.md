# Pingi Architecture Diagrams

This folder contains the Pingi architecture diagram in vector and raster formats. All files below were generated from `architecture.svg`.

Files:

- `architecture.svg` — source vector diagram (editable)
- `architecture.png` — high-DPI screen export (2800×1800 px)
- `architecture-print.png` — print-quality export (2400×1542 px, ~300 DPI)
- `architecture-web.png` — web-optimized export (1200×771 px)
- `architecture-thumb.png` — thumbnail (600×386 px)
- `architecture.pdf` — PDF export for documentation/print

Quick export commands (reproducible):

```powershell
# Inkscape (installed via winget on Windows)
& "C:\Program Files\Inkscape\bin\inkscape.exe" "E:\Pingi\diagrams\architecture.svg" --export-filename="E:\Pingi\diagrams\architecture.png" --export-width=2800 --export-height=1800
& "C:\Program Files\Inkscape\bin\inkscape.exe" "E:\Pingi\diagrams\architecture.svg" --export-filename="E:\Pingi\diagrams\architecture-print.png" --export-width=2400 --export-height=1542
& "C:\Program Files\Inkscape\bin\inkscape.exe" "E:\Pingi\diagrams\architecture.svg" --export-filename="E:\Pingi\diagrams\architecture-web.png" --export-width=1200
& "C:\Program Files\Inkscape\bin\inkscape.exe" "E:\Pingi\diagrams\architecture.svg" --export-filename="E:\Pingi\diagrams\architecture-thumb.png" --export-width=600
& "C:\Program Files\Inkscape\bin\inkscape.exe" "E:\Pingi\diagrams\architecture.svg" --export-filename="E:\Pingi\diagrams\architecture.pdf"
```

Notes:

- Use `--export-width` alone to preserve the aspect ratio; specifying both width and height forces exact pixels.
- For further web optimization, use `pngquant` or `oxipng` to losslessly reduce PNG size.
- If you need additional formats (WebP, JPG) or sizes, open an issue or request here and I'll add them.
