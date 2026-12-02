# Harmadik féltől származó komponensek / Third-party notices

## LibreOffice

A VisioViewer a konvertáláshoz a [LibreOffice](https://www.libreoffice.org/) programot használja
(külön folyamatként indítva, parancssorból). A LibreOffice **nem része** ennek a repónak, és
**nem** vonatkozik rá a VisioViewer licence.

- Licenc: Mozilla Public License 2.0 (MPL-2.0), valamint a benne lévő komponensek saját
  licencei – <https://www.libreoffice.org/about-us/licenses/>
- Forráskód: <https://www.libreoffice.org/about-us/source-code/>
- Szerzői jog: The Document Foundation és a LibreOffice közreműködői

A `tools/Get-PortableLibreOffice.ps1` szkript a hivatalos, változatlan LibreOffice csomagot
tölti le a The Document Foundation oldaláról, és csak kibontja (a nem szükséges szótárakat és
nyelvi fájlokat törli). Ha a `dotnet publish` által készített csomagot (benne a `libreoffice\`
mappával) továbbadod, a LibreOffice licencfájljait (`libreoffice\LICENSE.html`,
`libreoffice\license.txt`, `libreoffice\NOTICE`, `libreoffice\CREDITS.fodt`) is mellékelni kell –
ezek a kibontott mappában benne maradnak.

---

VisioViewer uses [LibreOffice](https://www.libreoffice.org/) as an external process for file
conversion. LibreOffice is **not** part of this repository and is **not** covered by the
VisioViewer license. It is licensed under the Mozilla Public License 2.0 and other licenses
(<https://www.libreoffice.org/about-us/licenses/>); its source code is available at
<https://www.libreoffice.org/about-us/source-code/>. When redistributing a published build that
contains the `libreoffice\` folder, keep the LibreOffice license files that are included in it.

## Microsoft Visio

Ha telepítve van, a program a Microsoft Visiót COM automatizáláson keresztül vezérli. A Visio
a Microsoft Corporation terméke és védjegye; a VisioViewer nem áll kapcsolatban a Microsofttal.

If installed, Microsoft Visio is controlled via COM automation. Visio is a product and
trademark of Microsoft Corporation; VisioViewer is not affiliated with Microsoft.
