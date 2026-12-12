# ThixScribe – Logo

Eine beschriebene Seite und eine Füllfederspitze auf einer bernsteinfarbenen Kachel. Die Kachel hat die Farbe von altem Papier und Tinte.
Drei Zeilen stehen schon blass auf der Seite. Die dunkle Zeile wird gerade geschrieben und endet an der Spitze der Feder.

| Farbe | Wert | Einsatz |
|---|---|---|
| Akzent | **#9A5B13** | App-Akzent, weißer Text darauf 5,4 : 1 |
| Kachel-Verlauf | **#E9AC52 → #9A5B13** | Kachel |
| Tinte | **#2B2F4A** | Feder, geschriebene Zeile |
| Gold | **#FFC857** | Federschlitz |
| Dunkles Braun | **#5E3608** | Wolke |

| Datei | Detailstufe | Einsatz |
|---|---|---|
| `logo-icon.svg` | voll (ab 48 px): Seite mit Zeilen, Feder mit Schlitz, Loch und Schaft | App-Icon (Windows-.ico ab 48 px, macOS-.icns), Fenster, Über-Seite |
| `logo-small.svg` | reduziert (16–32 px): leere Seite, große Feder, Kachel randlos | Favicon, kleine .ico-Größen, Taskleiste |
| `logo-tray.svg` | einfarbig, ohne Kachel: Feder mit Schlitz und Linie | macOS-Menüleiste (Template-Bild, das System färbt es) |
| `logo-cloud.svg` | voll, randlose Kachel mit Wolke | Kachel für Startbildschirme und die MatCloud (auch „maskable“): `png/thixscribe-cloud-*.png` |
| `logo-full.svg` | Icon und Wortmarke „Thix**Scribe**“ | README, Kopfzeilen, Über-Seiten |

`png/` enthält alle gerenderten Größen. Nach jeder Änderung an einer SVG neu erzeugen:

```
cd tools && npm install && node render-icons.js
```

Das Skript rendert mit Playwrights Headless-Shell (nie Edge oder Chrome unter Windows) und schreibt zusätzlich `src/ThixScribe/Assets/*`: `thixscribe.ico`, die
Tray-Icons und die Logos. Die macOS-Varianten `png/thixscribe-mac-*.png` lassen den Rand frei, den Apple um die Kachel verlangt;
`scripts/package-macos.sh` baut daraus das `.icns`. Das Logo liegt außerdem in der MatCloud unter `src/MatCloud/wwwroot/img/apps/thixscribe*`.
