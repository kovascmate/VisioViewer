# VisioViewer

Visio rajzok (`.vsd`, `.vsdx`, `.vsdm`, `.vdx`, …) **megtekintése** és **PDF-be exportálása** C#/.NET 8 alatt –
a rajz **összes oldalával (fülével)**.

> **Licenc röviden:** nem üzleti célra (magáncél, tanulás, nonprofit) szabadon használható,
> módosítható és terjeszthető. **Üzleti felhasználáshoz előzetes engedély kell** – kérd egy
> [Issue-ban](../../issues/new?template=commercial-license.md). Részletek: [LICENSE](LICENSE).

---

## Használati útmutató

### Első indítás előtt (egyszer kell)

1. Töltsd le a hordozható LibreOffice-t (ez végzi a konvertálást, **nem települ** a gépre):

   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\Get-PortableLibreOffice.ps1
   ```

   Kb. 350 MB letöltés, néhány perc. Utána a `libreoffice\` mappában lesz.
   *(A kész, publikált programban ez a mappa már benne van – ott ez a lépés kimarad.)*

2. Indítsd el a nézegetőt:

   ```powershell
   dotnet run --project src\VisioViewer.App -c Release
   ```

   vagy a publikált változatban egyszerűen: **`VisioViewer.exe`**

### Rajz megnyitása

Háromféleképpen nyithatsz meg egy Visio fájlt:

- **Megnyitás…** gomb (vagy `Ctrl+O`), majd válaszd ki a `.vsd` / `.vsdx` fájlt,
- **húzd rá a fájlt** az ablakra,
- parancssorból: `VisioViewer.exe "D:\Rajzok\alaprajz.vsd"`
  (így a Windows „Társítás” / „Megnyitás ezzel” menüjébe is beállítható).

A megnyitás néhány másodpercig tart (a legelső alkalommal kb. 10 mp, mert a LibreOffice
ekkor készíti el a beállításait).

### Oldalak (fülek) böngészése

- A rajz **minden oldala külön fülön** van az ablak **alján**, a Visióban megadott nevükkel.
- Váltás oldalak között:
  - kattints a fülre,
  - vagy használd a felső eszköztár **legördülő listáját** / a **◀ ▶** gombokat,
  - vagy a billentyűzetet: `Ctrl+PgUp` (előző), `Ctrl+PgDn` (következő).
- Az állapotsor jobb oldalán látod, hányadik oldalon vagy, és mekkora az oldal (mm-ben).

### Nagyítás, mozgatás

| Művelet | Egér / gomb | Billentyű |
|---|---|---|
| Nagyítás / kicsinyítés | `Ctrl` + egérgörgő, vagy **+** / **−** gomb | `Ctrl` `+` / `Ctrl` `−` |
| Egész oldal az ablakban | **Teljes oldal** gomb | `Ctrl+0` |
| Igazítás az ablak szélességéhez | **Szélesség** gomb | – |
| Valós méret | **100%** gomb | `Ctrl+1` |
| Rajz mozgatása | bal egérgombbal húzd a rajzot | görgetősávok / egérgörgő |

Nagyításkor a program automatikusan élesebb képet készít, így a kis feliratok is olvashatók.

### Exportálás PDF-be

1. Nyisd meg a rajzot.
2. Kattints az **Exportálás PDF-be…** gombra (vagy `Ctrl+S`).
3. Válaszd ki a mentés helyét → a PDF **az összes oldalt** tartalmazza, oldalanként egy-egy Visio-lapot.
4. A program felajánlja, hogy megnyitja az elkészült PDF-et.

### Sok fájl exportálása egyszerre (parancssor)

```powershell
vsd2pdf "D:\Rajzok\alaprajz.vsd"                  # alaprajz.pdf a fájl mellé
vsd2pdf "D:\Rajzok\alaprajz.vsd" -o "D:\PDF\x.pdf" # megadott helyre
vsd2pdf "D:\Rajzok" -o "D:\PDF" -r                 # egész mappa, almappákkal együtt
```

(Fejlesztői környezetben: `dotnet run --project src\VisioViewer.Cli -c Release -- <paraméterek>`)

### Ha valami nem működik

| Hibaüzenet / jelenség | Megoldás |
|---|---|
| „Nincs elérhető konverziós motor” | Hiányzik a `libreoffice\` mappa → futtasd a `tools\Get-PortableLibreOffice.ps1` szkriptet, vagy másold a program mellé. |
| A konvertálás nagyon lassú vagy időtúllépés | Nagyon nagy rajzoknál ez előfordulhat (időkorlát: 5 perc/fájl). Zárj be más programokat, próbáld újra. |
| Egy plusz, „üres” vagy rácsos fül is megjelenik | Ez a Visio-rajz **háttéroldala**; a LibreOffice ezt is külön oldalként adja vissza (lásd lent: *Ismert eltérés*). |
| Néhány alakzat kicsit máshogy néz ki, mint a Visióban | A LibreOffice saját maga rajzolja újra a Visio-alakzatokat; ha a gépen van Visio, válaszd a **Motor: Microsoft Visio** lehetőséget. |
| „A fájl nem található” / nem nyílik meg | Ellenőrizd, hogy a fájl nincs-e éppen megnyitva és zárolva más programban, illetve hogy valóban Visio-fájl-e. |

---

## Projektek

| Projekt | Leírás |
|---|---|
| `src/VisioViewer.Core` | Konverziós könyvtár (Visio COM vagy LibreOffice motor) |
| `src/VisioViewer.App`  | WPF nézegető (`VisioViewer.exe`) – minden Visio-oldal külön fülön |
| `src/VisioViewer.Cli`  | Parancssoros exportáló (`vsd2pdf.exe`) – egy fájl vagy egész mappa |

## Konverziós motor: hordozható LibreOffice

A `.vsd` egy zárt bináris formátum, ingyenes .NET könyvtár nincs hozzá. A program ezért a
LibreOffice-t használja **hordozható módon**: a LibreOffice a program mellett, a `libreoffice\`
mappában van, a gépre semmit nem kell telepíteni.

### 1. A hordozható LibreOffice előkészítése (egyszer kell)

```powershell
powershell -ExecutionPolicy Bypass -File tools\Get-PortableLibreOffice.ps1
```

A szkript:
- letölti a legújabb hivatalos LibreOffice MSI-t (`-Version 25.8.3` kapcsolóval adott verzió),
  és ellenőrzi a The Document Foundation digitális aláírását;
- **telepítés nélkül** kibontja (`msiexec /a`) a `libreoffice\` mappába;
- hordozhatóvá alakítja: a Visual C++ futtatókörnyezetet a `program\` mappába másolja (így
  VC++ Redistributable nélküli gépen is indul), a betűtípusokat a `share\fonts\truetype` alá teszi;
- karcsúsítja: törli a helyesírási szótárakat és a felesleges nyelvi fájlokat
  (~1,5 GB → ~780 MB; a `-Full` kapcsolóval minden megmarad).

### 2. Keresési sorrend

1. `VISIOVIEWER_SOFFICE` környezeti változó (a `soffice.exe` vagy a mappája),
2. **hordozható példány**: `libreoffice\program\soffice.exe` (vagy bármely `LibreOffice*` mappa,
   pl. a PortableApps-féle `LibreOfficePortable\App\libreoffice\…`) a program mappájában vagy
   annak szülőmappáiban – fejlesztés közben így a repo gyökerében lévő `libreoffice\` is megtalálható,
3. telepített LibreOffice (registry, Program Files), PATH.

Ha a gépen **Microsoft Visio** is van, az `Automatikus` mód azt használja (az a legpontosabb);
a nézegetőben és a `--engine` kapcsolóval kézzel is választható motor.

## Fordítás és terjesztés

```powershell
dotnet build -c Release
```

### Kiadási csomag (zip) egy paranccsal

```powershell
powershell -ExecutionPolicy Bypass -File tools\Build-Release.ps1
```

Eredmény: `publish\VisioViewer-<verzió>-win-x64.zip` (+ `.sha256`) – benne a `VisioViewer.exe`,
a `vsd2pdf.exe` (egyfájlos, **self-contained**: a célgépen semmit nem kell telepíteni), a hordozható
LibreOffice, a licencfájlok és egy rövid `OLVASSEL.txt`. A verziószám a `src\Directory.Build.props`
fájlban állítható. `-FrameworkDependent` kapcsolóval kisebb exe-k készülnek, de akkor a célgépen
kell a .NET 8 Desktop Runtime.

### Kézi publikálás

Kész, másolható program készítése – a `dotnet publish` **automatikusan a kimenet mellé másolja
a `libreoffice\` mappát** (kikapcsolható: `-p:BundleLibreOffice=false`):

```powershell
dotnet publish src\VisioViewer.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
dotnet publish src\VisioViewer.Cli -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

A `publish` mappa (≈ 780 MB, zip-elve jóval kisebb) bármelyik Windows 10/11 gépre átmásolható.
A célgépen csak a .NET 8 Desktop Runtime kell; `--self-contained true` esetén az sem
(ekkor a mappa a beépített .NET futtatókörnyezettel nagyobb).

## Ismert eltérés

A LibreOffice a Visio **háttéroldalait** (background page) is külön oldalként exportálja
(pl. egy „Hintergrund” vagy rácsos háttérlap külön fülön is megjelenik), míg a Visio csak az
előtér-oldalakat. A háttér az előtér-oldalak mögött is látszik, ahogy kell.

## Nézegető (VisioViewer.exe)

- Megnyitás: gomb / `Ctrl+O` / fájl ráhúzása az ablakra / `VisioViewer.exe rajz.vsd`
- **Minden oldal egy-egy fül** az ablak alján (mint a Visióban), a lapok neveivel;
  ugrás oldalra a legördülő listával, `Ctrl+PgUp` / `Ctrl+PgDn`, ◀ ▶
- Nagyítás: `Ctrl+egérgörgő`, `Ctrl +` / `Ctrl −`, *Teljes oldal* (`Ctrl+0`), *Szélesség*, *100%* (`Ctrl+1`)
- Mozgatás: bal egérgombbal húzva
- **Exportálás PDF-be** (`Ctrl+S`): az összes oldal egyetlen PDF-be

## Parancssor (vsd2pdf.exe)

```text
vsd2pdf rajz.vsd                          -> rajz.pdf a fájl mellé
vsd2pdf rajz.vsd -o D:\kimenet\rajz.pdf
vsd2pdf D:\Rajzok -o D:\PDF -r            -> mappa (rekurzívan) összes Visio fájlja
vsd2pdf rajz.vsd --engine libreoffice     -> motor kényszerítése (auto | visio | libreoffice)
```

Kilépési kódok: `0` siker, `1` legalább egy fájl hibás, `2` hibás paraméter, `3` nincs konverziós motor.

## Licenc

Copyright (c) 2026 kovascmate. Minden jog fenntartva.

- **Nem üzleti felhasználás** (magáncél, tanulás, oktatás, kutatás, nonprofit): **szabad** –
  használhatod, módosíthatod és továbbadhatod, a szerzői jogi megjegyzés és a licenc megtartásával.
- **Üzleti felhasználás** (cégnél, vállalkozásban, fizetős termékben vagy szolgáltatásban):
  **csak előzetes írásbeli engedéllyel**. Engedélyt egy
  [GitHub Issue-ban](../../issues/new?template=commercial-license.md) kérhetsz.

A pontos feltételek a [LICENSE](LICENSE) fájlban vannak. A LibreOffice-ra a saját licence
vonatkozik, lásd: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
