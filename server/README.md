# Dofus OCR

Windows OCR helper for Dofus auction popups. It reads the item name, extracts visible lot prices, and normalizes each lot to a kamas-per-item price.

## Quick run

From this folder:

```powershell
.\ocr.ps1 --image "C:\path\to\popup.png"
```

To capture the current screen:

```powershell
.\ocr.ps1 --screenshot
```

If the screenshot is the full game window, crop to the popup:

```powershell
.\ocr.ps1 --screenshot --crop 100,80,440,400
```

The crop format is `x,y,width,height`. Add `--save-capture captures\last.png` to inspect exactly what was OCRed.

For scripts or automation:

```powershell
.\ocr.ps1 --image "C:\path\to\popup.png" --json
```

## App integration

`server.py` serves the built front (`../front/dist`) and its `/api`. From the repository root:

```powershell
.\start.ps1
```

Open the printed local URL and paste a screenshot into Atelier Dofus. The app saves the detected unit price automatically when it identifies a single item and reads a usable price. To send screenshots directly from ShareX, follow the [ShareX setup](../front/README.md#import-sharex-captures-automatically).

`/api/data` reads and writes the Windows app's `atelier.db` for the site ([ADR 13](../docs/adr/0013-shared-data.md)). It looks in `%LOCALAPPDATA%\AtelierDofus`; `--data-dir` picks another folder.

## Output values

- `lots`: each visible auction row with `quantity`, `total_price`, and `unit_price`.
- `best_lot`: the visible row with the cheapest unit price.
- `weighted_average_unit_price`: `sum(total_price) / sum(quantity)` across visible rows.
- `practical_average_unit_price`: unit-price average used by Atelier Runes. It anchors on the best non-x1 lot, ignores clearly worse visible lots, and gives x1 a tiny weight.
- `simple_average_unit_price`: average of the visible row unit prices.
- `displayed_average_price`: the top `Prix moyen` value when OCR can read it. Icons sometimes make this field noisy, so price calculations use the lot rows.

## Notes

This uses the Windows built-in OCR API, so there is no Tesseract install. It is called in-process when the `winrt` packages from `pyproject.toml` are installed, and through PowerShell (about 350 ms slower per image) otherwise. The parser corrects common OCR digit mistakes such as `1 ooo` for `1 000`, then uses row positions and the standard Dofus lot order `1, 10, 100, 1000` to infer a missing quantity when the table is still unambiguous.

## Tests

```powershell
$env:PYTHONPATH = "src"
python -m unittest discover -s tests
```
