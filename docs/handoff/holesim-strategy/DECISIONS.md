# Decisions: hole simulator strategy tab and strategy sheet

All decided by Alex on **9 Dec 2026**. They are binding for stages 1 and 2. The full wording is in each stage file's section 9; this is the index.

| # | Decision | Applies to | Spec |
|---|---|---|---|
| D1 | Penal and Open are allowed exceptions to "no single ideal line". A Single ideal line on either is recorded as "penal (exception)" or "open (exception)", and is marked intended only when Alex ticks it in the Record. A course-level count of exceptions feeds the routing check | Tab | 01 §9 |
| D2 | Lines gets a Pricing toggle. The default switches to Through the hole once E2's tests pass. Drive only reproduces today's numbers exactly. Each finding records the pricing it was made under | Tab, Lines | 01 §3, §9, §12 |
| D3 | Blow-up = double bogey or worse (`strategy.blowup.over` = 2). It is the headline: the chart's x-axis, the Double+ column and the classifier. Bogey+ is a context column only | Tab | 01 §6, §9 |
| D4 | Ship the threshold defaults as PLACEHOLDER. Calibrate on the synthetic fixtures, then Pilolcura 8 and Cassimbo 3, then **stop and show Alex**. No tuning to taste | Both | 01 §9, 02 §8 |
| D5 | At most two type labels, joined as "Heroic + Detour", ordered by how far each cleared its threshold. Any more get a "+N more" marker, with the full list in the evidence card | Both | 01 §9, 02 §7 |
| D6 | This stage only writes `Hole Sim/strategy types.json`. The next stage adds shot types to the Shot variety card and the routing check, with "not analysed" for holes that have no current entry | Tab, later | 01 §9 |
| D7 | The sheet is Letter landscape, 11 × 8.5 in, one page per hole | Sheet | 02 §5, §9 |
| D8 | Per-hole sheets only. No workbook or batch build | Sheet | 02 §4, §9 |
| D9 | Every pin gets a card (1–4). Fewer pins get wider cards, to a 3.5 in maximum. More than four in a file: stop and flag it | Sheet | 02 §7, §9 |
| D10 | Power plays from the back tee and Normal one tee forward (`VarietyGolfer.TeesUp`). Two tee origins on the map, and both tees in the header | Sheet | 02 §4, §9 |
| D10a | The tab's robustness grid plays its Normal column one tee forward too, labelled with its tee | Tab | 01 §4 E5 |
| D11 | The sheet defaults to calm. An optional wind version writes its own file with the wind in the header. The calm sheet prints a wind-shift line when the prevailing wind moves a best aim by `sheet.windShiftMin` (15 yd) or more | Sheet | 02 §9 |
| D12 | Landing zones are a smoothed 80% density contour of finishes, with a percentile-ellipse fallback below `sheet.zoneMinSamples` (150). One shared `LandingZone.Contour` for the tab and the sheet | Both | 01 §6, 02 §6b, §9 |
| D13 | Decision markers are deep green (`#23402f`) discs with white numerals. Gold stays reserved for yardages | Sheet | 02 §6d, §9 |

New PLACEHOLDER assumption rows, all dated 2026-12-09:
- **Strategy:** `blowup.over`, `open.hazardMax`, `heroic.rho`, `heroic.minSpan`, `detour.minLines`, `coupling.findingMin`, `heatCoverageMin`
- **Sheet:** `sideZoneMin`, `sideZoneMerge`, `decisionMin`, `windShiftMin`, `zoneMinSamples`
