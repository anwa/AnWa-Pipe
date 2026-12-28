# AnWa-Pipe

[English](README.md) | **Deutsch**

AnWa-Pipe ist ein Windows-Programm in Entwicklung zum Planen der PVC-U-Verrohrung eines Swimmingpools. Es soll den Technikraum in 3D planen und daraus genaue Zuschnittlängen, eine Stückliste mit Preisen, Bauzeichnungen und Explosionszeichnungen erzeugen.

## Stand

Technik-Test (Meilenstein M1). Das Programm zeigt eine feste Rohrleitung mit echten Fittings in 3D, berechnet die Schnittlängen und erzeugt eine Explosionszeichnung mit Stückliste als PDF. Eigene Leitungen lassen sich noch nicht planen.

## Bauen

Voraussetzungen: Windows, .NET 11 SDK und die lokale Paketquelle der Designbibliothek AnWa-Soft (siehe `nuget.config`). Für Zeichnungen wird zusätzlich [SolidCraft](https://github.com/tangency-labs/solidcraft) im Standardordner benötigt.

```text
dotnet build
dotnet run --project src/AnWaPipe.App
dotnet run --project src/AnWaPipe.App -- --language en
```

## Dokumente

- [Konzept](docs/CONCEPT.md): Umfang, Ablauf, Toleranzen, Technik und Meilensteine
- [Teileliste](docs/PARTS_SURVEY.md): Teile mit Artikelnummern, Preisen, Maßen und Links sowie die Auswahl für die erste Bibliothek

## Sprachen

Das Programm gibt es auf Deutsch (Hauptsprache) und Englisch.
