---
name: istick-v2-csharp-documentation
description: >-
  Documents and maintains C# comments for iStick2War *_V2 scripts (especially
  Assets/Scripts/Game_V2): file-level block comments, line comments only, no
  XML doc ///. Use when the user edits or adds documentation for *_V2 files,
  Game_V2, Unity V2 refactors, or asks for comment style consistency in that tree.
---

# iStick2War: dokumentation för `*_V2` (C# / Unity)

## När ska detta följas

- Alla filer som matchar `*_V2.cs` (särskilt under `Assets/Scripts/Game_V2/` inklusive `Editor/`).
- När användaren ber om nya kommentarer, omformatering av docs eller ”samma stil som V2”.

## Grundregler (obligatoriska)

1. **Ingen XML-dokumentation**  
   Använd **inte** `/// <summary>`, `<param>`, `<see cref="…"/>` eller andra `///`-rader i dessa filer.

2. **Filnivå**  
   Lägg övergripande syfte, ansvar, viktiga varningar och kontext i ett **ett** block överst i filen:
   - Format: `/* … */` (flera rader tillåtna).
   - Håll det kort och läsbart; undvik upprepning av det som står i Unity Inspector.

3. **Typ- och medlemsnivå**  
   Använd **`//`** framför klasser, fält, egenskaper, händelser och metoder som behöver förklaring.
   - En mening räcker ofta; flera rader med `//` är okej vid behov.
   - Skriv på **svenska eller engelska** så att det matchar befintlig fil (blanda inte språk i samma fil utan skäl).

4. **Referenser till typer/medlemmar**  
   Om något måste nämnas uttryckligen: skriv namnet i **klartext** (t.ex. `Time.realtimeSinceStartup`, `WaveRunTelemetry_V2`), inte som borttagen `<see cref="…"/>`-rest som lämnar tomma luckor i meningen.

5. **Teckenuppsättning**  
   Föredra **ASCII** i `//`-kommentarer där det går (t.ex. ` - ` istället för em-dash `—`) så att inget ser trasigt ut i fel kodning.

## Vid masoändring från gamla `///`

Om gammal kod har `///` med `<see cref="X"/>`:

1. Ersätt först `cref`-innehållet med **läsbar text** (typen/medlemmens namn).
2. Ta bort kvarvarande XML-taggar.
3. Byt `///` till `//`.
4. Kontrollera att inga meningar blev **tomma** (t.ex. ”när  gäller …”) — fyll i saknat namn manuellt.

**Fälla:** I vissa filer finns **utkommenterad** kod som ser ut som kommentarer med mellanslag och `$"…"` (t.ex. loggbyggen). Rör inte dessa rader; de är inte dokumentation.

## Snabbkontroll innan klart

- Sök efter `^\s*///` i målmappen: **ska ge 0 träffar** för `*_V2`-filer som följer denna standard.
- Läs igenom nya `//`-rader: inga dubbla mellanslag där ett namn försvunnit, ingen `?`-skräp från felaktig teckenkodning.

## Omfattning

- **Gör:** Uppdatera endast dokumentation/kommentarer som uppgiften kräver.
- **Gör inte:** Orelaterade refaktorer eller nya markdown-filer i repo om användaren inte bett om det.
