# AnWa-Pipe

[English](README.md) | **Deutsch**

AnWa-Pipe ist ein Windows-Programm zum Planen der PVC-U-Verrohrung eines Swimmingpools. Es plant den Technikraum in 3D und erzeugt daraus genaue Zuschnittlängen, eine Stückliste mit Preisen, Bauzeichnungen und Explosionszeichnungen.

## Stand

Planung, Zuschnitt, Einkauf, Zeichnungen, Poolseite, Wasserströmung, Prüfungen und automatische Leitungsführung (Meilenstein M8), eigene Teile und Preisaktualisierung (Meilenstein M9), Bibliothek mit Geräten (Meilenstein M11), Bauen von Hand (Meilenstein M12), schräge Rohre und Schellen an der Wand (Meilenstein M13), Aufstellpools und Geräte bestimmter Hersteller (Meilenstein M14). Ein Raum mit Türen und Geräten als Platzhaltern wird in 3D und in Ansichten von oben, von vorn und von rechts geplant. Leitungen zwischen Anschlüssen bekommen einen vorgeschlagenen Weg, der sich mit der Maus verschieben lässt, oder entstehen Teil für Teil von Hand. Winkel, T-Stücke und Übergänge auf Gewinde entstehen automatisch, und jedes Rohr zeigt seine Schnittlänge. Eine Ecke kann statt eines 90°-Winkels zwei 45°-Winkel haben, und Fittings lassen sich beliebig drehen. Die Bibliothek enthält Geräte und 26 Teile in 3D mit Artikelnummern, Preisen, Shop-Links und Maßen und kennzeichnet unbestätigte Maße. Eigene Geräte und Teile entstehen aus einem Datenblatt, auf Wunsch mit einer KI.

Ein rechteckiger oder runder Pool neben dem Raum hat Skimmer, Einläufe und Bodenabläufe in Wänden und Boden. Leitungen aus Flexschlauch halten ihren Biegeradius ein, werden geklebt oder geklemmt und führen durch eine Wanddurchführung in den Raum.

Mit der Kennlinie der Pumpe berechnet das Programm Durchfluss, Geschwindigkeit und Druckverlust jeder Leitung. Hinweise nennen Kollisionen, zu wenig Freiraum für die Wartung, fehlende Ventile und Verschraubungen, eine unübliche Reihenfolge der Geräte und zu schnelles Wasser. Kugelhähne, ein Bypass, ein Elektrodenhalter mit Dosierstelle und der Anschluss aller Einläufe lassen sich mit einem Klick einsetzen.

Auf Wunsch verlegt das Programm alle Leitungen des Kreislaufs selbst. Es vergleicht mehrere Varianten nach Preis, Klebestellen und Durchfluss, zeigt sie in 3D und nennt, was es nicht verbinden konnte. Kein Gerät wird ohne deine Zustimmung verschoben; kleine Versätze, die zusätzliche Winkel kosten, nennt das Programm. Eine neue Leitung beginnt als Vorschau mit mehreren Wegen, und Anschlüsse rasten an Fanglinien ein (Meilenstein M10).

Die Seite für Zuschnitt und Einkauf nennt jedes Stück mit Länge und Einbauort, verteilt die Stücke zum niedrigsten Preis auf die lieferbaren Rohrlängen, markiert Stücke, die vor Ort gemessen werden, und erstellt eine Einkaufsliste mit Preisen als PDF, Excel oder CSV. Gemessene Maße ersetzen die Werte des Shops.

Teile anderer Lieferanten legst du als eigene Teile an. Auf Wunsch verwenden alle Pläne sie anstelle der mitgelieferten. Preise lassen sich von den Produktseiten des Shops aktualisieren oder in einem Plan festhalten.

Die Seite für Zeichnungen erzeugt A3-Blätter des Plans als PDF: eine Übersicht, bemaßte Ansichten der Geräte und Rohre und für jede Leitung eine Explosionszeichnung mit Stückliste. Das 3D-Modell lässt sich als STEP- und SolidCraft-Datei speichern.

Der Durchfluss ist eine Schätzung mit üblichen Verlustbeiwerten; vergleiche ihn mit Manometer oder Durchflussmesser. Die Prüfungen ersetzen keine Fachperson. Geplant wird nur mit Rohr und Schlauch in 50 mm. Maße der Geräte und einiger Teile sind Annahmen. Schneide deshalb keine Rohre zu, die als nicht bestätigt markiert sind, bevor du Musterteile gemessen hast.

## Installation

Die Datei `AnWaPipe-Setup-X.Y.Z.msi` aus den [Releases](https://github.com/anwa/AnWa-Pipe/releases) installiert das Programm für alle Benutzer nach `C:\Program Files\AnWa-Pipe`. .NET ist enthalten. Eine neuere Version ersetzt die installierte, die Einstellungen bleiben erhalten. [SolidCraft](https://github.com/tangency-labs/solidcraft) wird nur zum Erzeugen von Zeichnungen gebraucht.

## Planen mit Claude

AnWa-Pipe enthält einen MCP-Server, über den Claude Pläne anlegen, ändern, vergleichen, prüfen und exportieren kann. Die Einstellungen zeigen den Befehl, der ihn in Claude Code einträgt. Führe ihn einmal in einem Terminal aus:

```text
claude mcp add --scope user anwa-pipe -- "C:\Program Files\AnWa-Pipe\AnWa-Pipe.exe" --mcp
```

Andere Programme mit MCP-Unterstützung starten `AnWa-Pipe.exe` mit dem Argument `--mcp` und sprechen über Standardeingabe und -ausgabe mit ihm. Der Server arbeitet mit Plandateien (`.anwapipe`). Ein im Fenster geöffneter Plan zeigt die Änderungen sofort, und Rückgängig nimmt sie zurück. Speichere deine eigenen Änderungen vorher, damit Claude sie sieht. Der Server ändert Plandateien und schreibt die Listen und Zeichnungen, die du verlangst; er nutzt kein Netzwerk. Was Claude aus einem Plan liest, wird als Teil des Gesprächs an Claude übertragen.

## Bauen

Voraussetzungen: Windows, .NET 11 SDK und die lokale Paketquelle der Designbibliothek AnWa-Soft (siehe `nuget.config`). Für Zeichnungen wird zusätzlich [SolidCraft](https://github.com/tangency-labs/solidcraft) im Standardordner benötigt.

```text
dotnet build
dotnet run --project src/AnWaPipe.App
pwsh tools/Build-Installer.ps1
```

Der letzte Befehl schreibt den Installer nach `dist\installer`, siehe [Deployment](docs/DEPLOYMENT.md) (englisch).

## Dokumente

- [Handbuch](docs/manual/manual.de.md): alle Funktionen Schritt für Schritt, im Programm mit F1
- [Konzept](docs/CONCEPT.md): Umfang, Ablauf, Toleranzen, Technik und Meilensteine
- [Teileliste](docs/PARTS_SURVEY.md): Teile mit Artikelnummern, Preisen, Maßen und Links sowie die Auswahl für die erste Bibliothek
- [Messliste](docs/MEASURING_LIST.md): angenommene Maße der Bibliothek und wo sie gemessen werden

## Sprachen

Das Programm gibt es auf Deutsch (Hauptsprache) und Englisch. Sprache und helles oder dunkles Design lassen sich in den Einstellungen ohne Neustart ändern.

## Lizenz

[MIT](LICENSE). Software von Dritten steht in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
