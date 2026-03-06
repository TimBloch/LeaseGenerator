# LeasePdfGeneratorPOC

Standalone Visual Studio / .NET 8 console project that:

1) Loads Lease data from MySQL (LeaseId) using your existing `questproperties` schema
2) Uses a *flat* RLHD-3x lease PDF as the background
3) Overlays values at template locations defined in `templates/rlhd3x/mapping.json`
4) Writes an output PDF in `bin/.../output/`

## Setup

1. Open `src/LeasePdfGeneratorPOC/LeasePdfGeneratorPOC.csproj` in Visual Studio (or `dotnet build`).
2. Update `src/LeasePdfGeneratorPOC/appsettings.json` with a valid MySQL connection string (replace the password placeholder).
3. Ensure `templates/rlhd3x/base_flat.pdf` exists (included if available from your earlier upload).

## Run

### Generate lease (default LeaseId=27)
`dotnet run --project src/LeasePdfGeneratorPOC -- --leaseId=27 --mode=generate`

### Dump phrases from page 2 (to help pick anchors)
`dotnet run --project src/LeasePdfGeneratorPOC -- --mode=dump-anchors`

## Expand field coverage

- Add new entries to `templates/rlhd3x/mapping.json`.
- Each entry uses an **anchor phrase** found on the target page plus dx/dy offsets.
- For values that are conditional, use flags in `LeasePacket.Flags` and declare requirements in `rules.json`.

## Notes

- This POC uses:
  - Dapper + MySqlConnector
  - UglyToad.PdfPig (anchor phrase search)
  - PdfSharpCore (draw text and save PDF)
- The included `mapping.json` is minimal (a handful of high-impact fields). You expand it to your “Core 50” and beyond.
