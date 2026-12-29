<p align="center"><img src="branding/png/thixscribe-full.png" alt="ThixScribe" width="420"></p>

# ThixScribe

Das Schreibprogramm für Romane und Geschichten, für Windows, macOS und Linux (C#, Avalonia mit MatDesktop). Es bietet:

- das Manuskript in Kapiteln und Szenen
- Figuren, Orte und Recherche
- einen Zeitstrahl der Handlung und ein Denkbrett für Ideen
- Stilanalyse und Lesbarkeit
- Schreibziele mit Statistik
- den Export als Normseite, Word, PDF und E-Book

Mit MatCloud ist alles auf jedem PC und Mac gleich.

![Das Manuskript: Kapitel und Szenen links, der Text in der Mitte, der Inspektor der Szene rechts](docs/images/main-manuscript-light.png)

## Screenshots

| Projekte | Fokusmodus |
|---|---|
| ![Die Projekte mit Wortzahl, Ziel und Fortschritt](docs/images/main-projects-light.png) | ![Nur der Text, im Vollbild](docs/images/main-focus-dark.png) |

| Figuren & Welt | Eine Figur |
|---|---|
| ![Figuren, Orte, Gegenstände, Gruppen und Recherche](docs/images/main-organizer-light.png) | ![Das Formular einer Figur mit ihren Reitern](docs/images/main-element-light.png) |

| Zeitstrahl | Denkbrett |
|---|---|
| ![Ereignisse auf Handlungssträngen](docs/images/main-timeline-light.png) | ![Karten und Verbindungen](docs/images/main-board-light.png) |

| Analyse | Ziele |
|---|---|
| ![Stilanalyse mit Lesbarkeit und Hinweisen](docs/images/main-analysis-light.png) | ![Tagesziel, Serie, Fortschritt und die letzten 30 Tage](docs/images/main-goals-light.png) |

| Exportieren | Dunkel |
|---|---|
| ![Export als Word, PDF, EPUB …](docs/images/main-export-light.png) | ![Das Manuskript im dunklen Erscheinungsbild](docs/images/main-manuscript-dark.png) |

Alle Bilder in [`docs/images`](docs/images) gibt es hell und dunkel. Sie entstehen mit `ThixScribe --snapshot` aus dem Beispielprojekt „Der Leuchtturm von Kerrin“.

## Was ThixScribe kann

### Projekte

Ein Projekt ist ein Buch. Es hat:

- Titel, Untertitel, Autorin oder Autor, Genre und Status (Planung, Schreiben, Überarbeitung, Lektorat, Fertig, Archiviert)
- einen Klappentext
- Wortziel, Tagesziel und Abgabetermin

Für ein neues Projekt gibt es Vorlagen: leer, drei Akte, Heldenreise (12 Stationen), sieben Punkte und Kurzgeschichte. Jede Vorlage legt Kapitel und Szenen mit einem Hinweis an, wofür sie gedacht sind.

Ein archiviertes Projekt bleibt lesbar, exportierbar und analysierbar, lässt sich aber nicht mehr ändern. Beim ersten Start liegt das Beispielprojekt bereit.

### Manuskript

- **Navigator:** Kapitel und Szenen mit Status (Idee, Rohfassung, Überarbeitet, Fertig) und Wortzahl.
  - Darüber eine Suche über Titel und Text.
  - Darunter: neues Kapitel, neue Szene, nach oben, nach unten, löschen.
  - Im Kontextmenü: umbenennen, in ein anderes Kapitel verschieben.
  - Wählst du ein Kapitel, zeigt es seine Szenen als Karten mit Zusammenfassung.
- **Text:**
  - Eine Spalte wie eine Buchseite. Schrift, Größe, Zeilenabstand und Breite stellst du selbst ein.
  - `*kursiv*` und `**fett**` (Strg+I, Strg+B) erscheinen gleich als kursiv und fett. Eine Zeile `* * *` trennt Teile einer Szene.
  - Namen von Figuren und Orten (auch ihre weiteren Namen) sind im Text hervorgehoben.
  - Auf Wunsch unterstreicht ThixScribe Stilhinweise schon beim Schreiben.
  - Suchen in der Szene, Ersetzen im ganzen Manuskript, Szene am Cursor teilen.
- **Schreibmaschinenmodus:** Die Zeile mit dem Cursor bleibt in der Mitte.
- **Fokusmodus** (F11 oder Strg+Umschalt+F): Vollbild, nur der Text und eine ruhige Statuszeile.
- **Inspektor** rechts:
  - Titel, Status, Sichtweise, Figuren, Ort, Zeit in der Geschichte, Handlungsstrang, Wortziel, Zusammenfassung, Notizen.
  - „Im Text erkannt“ schlägt Figuren und Orte vor, die die Szene nennt.
- **Statusleiste:** Wörter der Szene, des Kapitels und des Buchs, heute geschriebene Wörter mit dem Tagesziel, Lesezeit, Zeile und Spalte.
- **Speichern:** Der Text speichert sich selbst, kurz nach dem Tippen, beim Wechsel der Szene und beim Schließen. Strg+S geht auch.

### Figuren & Welt

Figuren, Orte, Gegenstände, Gruppen sowie Notizen und Recherche. Die Liste hat Suche, Filter nach Art und Sortierung.

Jede Art hat ihre eigenen Reiter. Eine Figur hat zum Beispiel Allgemein, Aussehen, Persönlichkeit, Antrieb, Hintergrund und Notizen. Ein Ort hat keine Felder einer Figur.

Zu jedem Eintrag gehören außerdem:

- ein Bild und eine Farbe
- weitere Namen, unter denen ihn der Text findet
- die Szenen, in denen er vorkommt

### Zeitstrahl und Denkbrett

- **Zeitstrahl:** die Ereignisse der Geschichte mit Datum und, wenn du willst, Uhrzeit, auf ihren Handlungssträngen, mit Beteiligten und Szenen. Als Zeitstrahl oder als Liste.
- **Denkbrett:** eine große Fläche für Karten mit Gedanken, Fragen und Figuren, verbunden durch beschriftete Linien.

### Analyse

Die Stilanalyse für eine Szene, ein Kapitel oder das ganze Manuskript zeigt:

- Wortwiederholungen auf kurzem Abstand
- Füllwörter
- lange Sätze
- Passiv
- schwache Verben
- Floskeln
- Nominalstil
- gleiche Satzanfänge
- doppelte Wörter
- Typografie (gerade Anführungszeichen, drei Punkte, Bindestrich statt Gedankenstrich …)

Dazu kommen die Zahlen: Lesbarkeit (Flesch nach Amstad), Satzlängen, Dialoganteil, Wortvielfalt, Normseiten und die häufigsten Wörter. Ein Doppelklick auf einen Hinweis springt an die Stelle im Text.

Die Analyse zeigt nur Stellen. Was davon gut ist, entscheidest du.

### Ziele

Gezählt werden die heute netto geschriebenen Wörter: geschrieben minus gelöscht, über alle Geräte. Die Seite zeigt:

- Tagesziel und Serie der Tage mit Schreiben
- Fortschritt zum Wortziel
- wie viele Wörter pro Tag der Abgabetermin verlangt
- wann das Buch bei diesem Tempo fertig wäre
- die letzten 30 Tage als Diagramm

Auf Wunsch erinnert ThixScribe zur gewählten Uhrzeit an das Tagesziel.

### Exportieren und sichern

- **Word (.docx)** und **PDF**, jeweils als **Normseite** oder als **Buchseite**:
  - Normseite: Courier 12 pt, 30 Zeilen zu 60 Zeichen, Kopfzeile mit Name, Titel und Seitenzahl.
  - Buchseite: A5, Serifenschrift, Blocksatz.
- **EPUB** für E-Reader, **Markdown**, **reiner Text** und **HTML**.
- Optionen: Titelseite, nummerierte Kapitel, Szenentitel, nur Szenen ab einem Status, eine Auswahl der Kapitel.
- **Projektdatei (.thixscribe):** das ganze Projekt in einer Datei, zum Weitergeben oder Aufheben. Beim Importieren entsteht immer ein neues Projekt, nichts wird überschrieben.
- **Automatische Sicherung:** täglich oder wöchentlich in `Dokumente/ThixScribe/Sicherungen`. ThixScribe behält die neuesten 5 bis 50 je Projekt.

## Installation

Fertige Builds liegen unter [Releases](https://github.com/Real-TTX/ThixScribe/releases):

- **Windows:** `ThixScribeSetup.exe` installiert ThixScribe ohne Administratorrechte für dein Benutzerkonto nach `%LocalAppData%\Programs\ThixScribe`. Die Exe ist zugleich ihr eigenes Setup: Starten installiert oder aktualisiert, „Installierte Apps“ deinstalliert.
- **macOS:** `ThixScribe-macOS-arm64.dmg` (Apple Silicon) oder `ThixScribe-macOS-x64.dmg` (Intel) öffnen und ThixScribe in „Programme“ ziehen.
- **Linux** (x64): `ThixScribe-linux-x64.tar.gz` entpacken und `./install.sh` starten – ohne Root-Rechte; `./install.sh --remove` entfernt es wieder.

Das Setup fragt nach dem Autostart bei der Anmeldung und nach „Anwendung ins Tray minimieren“, beides ist zunächst aus. Beides lässt sich später unter Einstellungen › Allgemein ändern.

- **„Anwendung ins Tray minimieren“ an:** Das Fenster zu schließen versteckt es nur. ThixScribe läuft im Infobereich beziehungsweise in der Menüleiste weiter (auf dem Mac dann ohne Symbol im Dock), sichert dort deine Projekte und erinnert an das Tagesziel. Der Autostart startet es unsichtbar dort. Ganz beenden geht über „Beenden“ im Symbol.
- **Aus (Standard):** Kein Symbol im Infobereich. Das Fenster zu schließen beendet ThixScribe, und jeder Start, auch der Autostart, öffnet das Fenster.

Tray-Standard (entschieden 13.12.2026): „Anwendung ins Tray minimieren“ aus, Autostart aus – ThixScribe ist ein gewöhnliches Programm. Der Autostart-Standard gilt nur für Neuinstallationen; ein eingerichteter Autostart bleibt. Auf dem Mac noch ungetestet.

Ohne Fenster (für Skripte, Intune und Ähnliches):

| Befehl | Wirkung |
|---|---|
| `ThixScribeSetup.exe --quiet` | installiert mit den Standardoptionen |
| `ThixScribeSetup.exe --update` | installiert oder aktualisiert still |
| `ThixScribe.exe --uninstall [--quiet]` | deinstalliert; deine Projekte bleiben erhalten, wenn du nichts anderes wählst |

### Updates

Jeder Kanal hat ein mitlaufendes Release: `release-channel` für den Branch `main` und `nightly-channel` für `dev`. Darin liegt `thixscribe-update.json` mit Version, Build-Nummer und SHA-256 jedes Pakets.

ThixScribe prüft kurz nach dem Start und danach alle 6 Stunden. Es lädt eine neue Version im Hintergrund und prüft die Prüfsumme.

Mit „Updates automatisch installieren“ (Full-Auto-Update, Standard) installiert ThixScribe ohne Rückfrage, aber nie, während du schreibst: Ist das Fenster offen und wurde in den letzten zehn Minuten benutzt, wartet das Update. Vorher speichert ThixScribe immer den Text, danach öffnet es die Szene wieder. Unter Einstellungen › Updates geht es auch von Hand. Lokale Builds aktualisieren sich nie selbst.

Administratoren können per Richtlinie eingreifen. Unter Windows liegt sie in `HKLM\SOFTWARE\Policies\ThixScribe` (DWORD 1), unter macOS im Konfigurationsprofil `info.schmoldt.thixscribe`:

- `LockConfiguration` sperrt die Einstellungen. Schreiben, Projekte und Sicherungen gehen weiter.
- `DisableCloud` schaltet die Synchronisierung ab.
- `DisableUpdates` schaltet die Updates ab.

## Sync mit MatCloud

MatCloud ist die selbst betriebene Cloud der Thix-Apps. Mit ihr sind deine Projekte auf allen PCs und Macs gleich, mit Manuskript, Welt, Zeitstrahl, Denkbrett und Schreibstatistik. ThixScribe nutzt die allgemeine Synchronisierung von MatCloud (App `scribe`).

**Verbinden:** Einstellungen › Cloud.

1. Die Adresse steht schon da (`https://matcloud.info`); nur ändern, wenn du eine eigene MatCloud betreibst.
2. **Im Browser anmelden:** ThixScribe zeigt einen Code. Du meldest dich auf der Seite der Cloud an, mit Passwort oder über MatIdentity, und bestätigst den Code.
3. Oder mit Benutzername und Passwort eines lokalen Kontos. Das Passwort wird nie gespeichert, nur ein Geräte-Token, geschützt über DPAPI unter Windows und den Schlüsselbund unter macOS.

Installiert MatLauncher ThixScribe, übernimmt ThixScribe dessen Anmeldung.

**Was abgeglichen wird:** Projekte, Kapitel, Szenen, Figuren und Orte, Ereignisse, Karten und Linien des Denkbretts und die Schreibtage. Die zuletzt gemachte Änderung gewinnt. Gelöschtes verschwindet auf allen Geräten. ThixScribe gleicht im Hintergrund ab, sofort nach dem Speichern. Änderungen anderer Geräte kommen innerhalb von Sekunden an.

**Kein Text geht verloren:** Wurde dieselbe Szene auf zwei Geräten gleichzeitig geändert, bleibt die Fassung des anderen Geräts in der Szene. Deine Fassung liegt direkt dahinter als „Titel (Konflikt Gerätename)“. Ein offener Editor überschreibt nie einen Text, der sich inzwischen anderswo geändert hat.

## Aufbau

| Projekt | Inhalt |
|---|---|
| `src/ThixScribe.Core` | Modelle, Business-Layer (statische Klassen: `ProjectService`, `ManuscriptService`, `ElementService`, `TimelineService`, `BoardService`, `GoalService`, `StyleAnalyzer`, `ExportService`, `BackupService`, `AccessGuard`, `SyncService` …), Infrastruktur (`ScribeStore` mit SQLite, `SettingsStore`, `TokenStore`, `Log` …) |
| `src/ThixScribe.Core/MatCloud` | Kopie des Vertrags von MatCloud. Wird hier nie bearbeitet. |
| `src/ThixScribe` | Avalonia-App mit MatDesktop und AvaloniaEdit: Hauptfenster, Seiten, Editor, Dialoge, Setup, Tray, Selbsttest, Snapshots |
| `src/ThixScribe/MatDesktop` | Kopie des Desktop-Toolkits aus MatDesign. Wird hier nie bearbeitet. |
| `tests/ThixScribe.Tests` | Business-Layer, Sync zweier Computer, Oberfläche headless, Setup und Updates |
| `branding/`, `tools/` | Logo in allen Detailstufen und das Skript, das daraus PNG, ICO und ICNS macht |

## Bauen

```bash
dotnet build ThixScribe.slnx
dotnet test tests/ThixScribe.Tests
dotnet run --project src/ThixScribe
```

- Eine eigene Instanz mit eigenen Daten bekommst du mit `THIXSCRIBE_DATA_DIR=<ordner>`.
- Windows-Build wie in der CI: `dotnet publish src/ThixScribe -c Release -r win-x64 -o publish`. Danach prüft sich das Programm mit `publish\ThixScribe.exe --self-test bericht.txt` selbst.
- Die Bilder für README und Doku: `dotnet run --project src/ThixScribe -- --snapshot docs/images`.

## Versionierung

| Kanal | Branch | Format | Beispiel |
|---|---|---|---|
| Release | `main` | `<major>.<minor>.<build>-<builddate>` | `0.1.42-20261201` |
| Nightly | `dev` | `nightly-<build>-<builddate>` | `nightly-42-20261201` |
| Local | alles andere | `local-<builddate>` | `local-20261201` |

`major.minor` steht in `Directory.Build.props`. Die Build-Nummer ist die Laufnummer der GitHub-Action `desktop`. Der Update-Check vergleicht sie.

## Hinweise

- macOS: Das DMG ist nur ad-hoc signiert, denn es gibt kein Apple-Developer-Konto. Beim ersten Start mit Rechtsklick auf die App „Öffnen“ wählen.
- Windows: Setup und Exe sind nicht signiert. SmartScreen kann beim ersten Start nachfragen.
- Eine Rechtschreibprüfung ist noch nicht eingebaut.
