# AnWa-Pipe

[English](README.md) | **Deutsch**

AnWa-Pipe ist ein Windows-Programm in Entwicklung zum Planen der PVC-U-Verrohrung eines Swimmingpools. Es soll den Technikraum in 3D planen und daraus genaue Zuschnittlängen, eine Stückliste mit Preisen, Bauzeichnungen und Explosionszeichnungen erzeugen.

## Stand

Teilebibliothek (Meilenstein M2). Das Programm zeigt 26 Teile in 3D mit Artikelnummern, Preisen, Shop-Links und Maßen und kennzeichnet unbestätigte Maße. Eine feste Beispielleitung zeigt die berechneten Schnittlängen und eine Explosionszeichnung mit Stückliste als PDF. Eigene Leitungen lassen sich noch nicht planen.

## Installation

Die Datei `AnWaPipe-Setup-X.Y.Z.msi` installiert das Programm für alle Benutzer nach `C:\Program Files\AnWa-Pipe`. .NET ist enthalten. Eine neuere Version ersetzt die installierte, die Einstellungen bleiben erhalten. [SolidCraft](https://github.com/tangency-labs/solidcraft) wird nur zum Erzeugen von Zeichnungen gebraucht.

## Bauen

Voraussetzungen: Windows, .NET 11 SDK und die lokale Paketquelle der Designbibliothek AnWa-Soft (siehe `nuget.config`). Für Zeichnungen wird zusätzlich [SolidCraft](https://github.com/tangency-labs/solidcraft) im Standardordner benötigt.

```text
dotnet build
dotnet run --project src/AnWaPipe.App
pwsh tools/Build-Installer.ps1
```

Der letzte Befehl schreibt den Installer nach `dist\installer`, siehe [Deployment](docs/DEPLOYMENT.md) (englisch).

## Dokumente

- [Konzept](docs/CONCEPT.md): Umfang, Ablauf, Toleranzen, Technik und Meilensteine
- [Teileliste](docs/PARTS_SURVEY.md): Teile mit Artikelnummern, Preisen, Maßen und Links sowie die Auswahl für die erste Bibliothek

## Sprachen

Das Programm gibt es auf Deutsch (Hauptsprache) und Englisch. Sprache und helles oder dunkles Design lassen sich in den Einstellungen ohne Neustart ändern.
