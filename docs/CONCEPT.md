# Konzept

AnWa-Pipe plant die PVC-U-Verrohrung eines Swimmingpools: Technikraum, Pumpe, Filter, Wasseraufbereitung, Bypässe, Skimmer, Einläufe und Bodenabläufe. Das Ergebnis sind ein 3D-Modell, genaue Zuschnittlängen, eine Stückliste mit Preisen, Bauzeichnungen und Explosionszeichnungen.

Stand: 28.12.2026. M1 ist abgeschlossen, die Teilebibliothek aus M2 ist umgesetzt. Die bisher gefundenen Teile stehen in der [Teileliste](PARTS_SURVEY.md).

## Empfehlung

Ein Windows-Programm, in dem interaktiv in 3D geplant wird, mit SolidCraft als CAD-Kern im Hintergrund.

| Aufgabe | Zuständig |
|---|---|
| Räume, Geräte, Leitungsführung, Verbindungen, Zuschnitte, Toleranzen, Hydraulik, Stückliste, Preise | AnWa-Pipe |
| Interaktive 3D-Ansicht beim Planen | AnWa-Pipe |
| Genaue 3D-Modelle der Bibliotheksteile | SolidCraft |
| Komplette Baugruppe als `.sc` und STEP | SolidCraft, gesteuert von AnWa-Pipe |
| Bauzeichnungen und Explosionszeichnungen als PDF | SolidCraft, gesteuert von AnWa-Pipe |
| Vorschläge und Eingabe in normaler Sprache | KI, optional |

SolidCraft ist der richtige CAD-Kern, aber nicht die richtige Planungsoberfläche. Es gibt dort eine Funktion für Kabelwege, eine Rohrverlegung mit Fittings war unter den Befehlen aber nicht zu finden. SolidCraft kennt auch keine Klebemuffen, Shop-Artikel oder Pumpenkennlinien. Würde dort geplant, müssten bei jeder Rohränderung Teile von Hand verschoben werden.

## Was mit SolidCraft geprüft wurde

Getestet am 28.12.2026 mit SolidCraft 0.75.0 über `solidcraft-cli run`, ohne geöffnetes Programmfenster. Zwei einfache Zylinder standen dabei für ein Rohr und eine Muffe.

| Funktion | Ergebnis |
|---|---|
| Baugruppe aus einem JSON-Befehlsskript erzeugen | funktioniert, etwa 1,5 s für den ersten Testlauf mit Baugruppe, Stückliste und STEP |
| Artikelnummer und Rohrlänge je Bauteil in der Stückliste | funktioniert, die CSV zeigt `300 mm` |
| Explosionsansicht | funktioniert |
| A3-Zeichnung mit Rahmen, Schriftfeld, Explosionsansicht und Stückliste als PDF | funktioniert |
| Export als `.sc` und STEP | funktioniert |
| Deutsche Zeichnung | Auch mit Sprache `de` bleiben Schriftfeld und Tabellenköpfe englisch; AnWa-Pipe ersetzt die Texte beim Erzeugen, eine eigene Vorlage ist nicht nötig |
| Positionsnummern in der Explosionsansicht | funktioniert (M1); AnWa-Pipe berechnet die Lage der Nummern selbst |
| Echte Fitting-Geometrie | funktioniert (M1) für Winkel, T-Stück und Muffe |
| Größere Baugruppe | 81 Teile (41 Fittings, 40 Rohre) mit Zeichnung, `.sc` und STEP in 9,4 s (M1) |

## Ergebnis von M1

**Der geplante Aufbau trägt.** Getestet am 28.12.2026 mit zwei Winkeln, einem T-Stück, einer Muffe und drei Rohren:

- **3D-Ansicht:** HelixToolkit 3.1.2 (MIT-Lizenz) läuft unter .NET 11 in WPF. Es bringt kein eigenes Paket für .NET 11 mit, die Fassung für .NET 8 funktioniert.
- **Modelle:** Die Fittings entstehen aus der Maßtabelle über `solidcraft-cli`. Die 3D-Ansicht nutzt mitgelieferte Netze und braucht SolidCraft deshalb nicht.
- **Zeichnung:** A3-PDF mit Explosionsansicht, Stückliste, Positionsnummern und deutschem oder englischem Schriftfeld in etwa 6 s. Das Programm vergleicht die Stückliste von SolidCraft mit der eigenen und bricht bei einer Abweichung ab.
- **Stückliste nach Bauteil gruppieren:** SolidCraft fasst sonst Rohre mit gleicher Artikelnummer zusammen, auch wenn ihre Längen verschieden sind.
- **Offen für M5:** Lange Leitungen brauchen mehrere Blätter oder Ausschnitte. Bei der Probe mit 81 Teilen im Maßstab 1:50 überlappten sich die Positionsnummern; ihre Anordnung muss Überschneidungen auflösen.
- **Offene Maße:** Beim T-Stück sind beide Anschlagmaße (22 mm) angenommen. Die Schnittlängen aller Rohre am T-Stück sind bis zur Messung eines Musterteils unbestätigt.

## Ergebnis von M2

- **Teiledaten:** Die 26 Teile stehen als JSON unter `src/AnWaPipe.Core/Data/Parts`. Jedes Maß hat eine Quelle: Shop, gemessen, zweifelhaft oder geschätzt. Ein fehlerhafter Eintrag wird gemeldet, die übrigen Teile werden geladen.
- **Modelle:** 23 Teile haben ein 3D-Modell; Kleber, Gel und Reiniger brauchen keines. Je Bauart gibt es eine Vorlage in AnWa-Pipe, SolidCraft erzeugt daraus die Netze. Ein Test erkennt Netze, die nicht mehr zu den Maßen passen.
- **Näherungen:** Gewindegänge, Rippen und Griffformen sind vereinfacht. Maße, die der Shop nicht nennt, sind geschätzt und so gekennzeichnet.
- **Noch nicht enthalten:** Geräte anderer Lieferanten (Pumpe, Filter, Skimmer, Einläufe, Bodenabläufe), weil Herstellerdaten fehlen, und das Aktualisieren der Preise.

## Ablauf für den Anwender

1. **Raum:** Maße des Technikraums, Türen, Wanddurchbrüche und die Lage des Pools eingeben. Gesperrte Bereiche wie Türschwenkbereich und Wartungsfreiraum werden als Volumen dargestellt.
2. **Geräte:** Pumpe, Filter, UV-Klärer und Elektrolysezelle aus der Bibliothek in den Raum ziehen.
3. **Verbinden:** Erst einen Ausgang anklicken, dann einen Eingang. Das Tool schlägt Wege entlang der Wände vor; der Anwender wählt einen aus und verschiebt Abschnitte. An jeder Ecke und jedem Abzweig entstehen die Fittings automatisch.
4. **Einfügen:** Kugelhahn, Verschraubung oder Elektrodenhalter auf ein Rohr ziehen. Das Rohr wird geteilt, alle Längen werden neu berechnet.
5. **Prüfen:** Eine Liste zeigt Kollisionen, zu kurze Rohrstücke, fehlende Verschraubungen und zu hohe Fließgeschwindigkeiten. Ein Klick springt zur Stelle.
6. **Ausgeben:** Stückliste, Zuschnittliste, Zeichnungen, Montageschritte.

Das Fenster ist in 3D-Ansicht und Grundriss geteilt, Stückliste und Preis laufen live mit. Jeder Schritt lässt sich rückgängig machen.

Fertige Module decken die wiederkehrenden Gruppen ab: Bypass mit drei Kugelhähnen, Elektrodenstrecke, Dosierstelle, Filteranschluss, Verteiler für mehrere Einläufe, Bodenablaufleitung.

## Zuschnitte und Toleranzen

Das ist der Kern des Tools. Diese Berechnung liegt an genau einer Stelle und wird mit von Hand gerechneten Beispielen getestet.

Jeder Anschluss eines Bibliotheksteils hat eine Lage, eine Richtung, einen Typ (Klebemuffe, Klebestutzen, Gewinde, Klemme) und ein **Anschlagmaß z**: den Abstand vom Bezugspunkt des Fittings bis zu der Stelle, an der das Rohrende anschlägt. Laut Klebeanleitung des Shops wird das Rohr bis zum Anschlag eingeschoben, also gilt:

```text
Zuschnittlänge = Abstand der Bezugspunkte − z1 − z2
```

Beispiel mit zwei schwarzen 90°-Winkeln und 500 mm Achsabstand: 500 − 27 − 27 = **446 mm** Zuschnitt. Bei 31 mm Einstecktiefe je Seite bleiben 384 mm Rohr sichtbar. Die Bedeutung der Maße ist durch die Maßzeichnung des Shops bestätigt; die Werte selbst sind unverbindlich und sollten an einem Muster gemessen werden.

- **Toleranzkette:** Jedes Teil hat eine Toleranz auf z, jeder Schnitt eine Sägetoleranz, und jede Klebung kann knapp vor dem Anschlag enden. Für jede Strecke zwischen zwei Festpunkten zeigt das Tool die erwartete und die größtmögliche Abweichung.
- **Passstück:** In jeder geschlossenen Strecke wird ein Rohr als „vor dem Zuschnitt vor Ort messen“ markiert. Das Tool schlägt das beste vor und druckt die berechnete Länge samt möglichem Bereich.
- **Ausgleich:** Wo zwei starre Punkte ohne Spiel verbunden sind, schlägt das Tool eine Verschraubung, ein Stück Flexschlauch oder das Passstück vor.
- **Mindestlänge:** Ein Rohr zwischen zwei Fittings muss mindestens so lang sein wie beide Einstecktiefen zusammen. Für kürzere Abstände schlägt das Tool einen Winkel mit Klebestutzen vor, der direkt eingesteckt wird.
- **Kalibrierung:** Gemessene Werte der eigenen Teile ersetzen die Shop-Werte und sind als gemessen gekennzeichnet. Teile mit unbestätigten Maßen sind in der Zuschnittliste markiert.
- **Ausrichtung:** Für verdreht eingeklebte Winkel nennt der Montageplan den Drehwinkel, weil sich eine Klebung nicht korrigieren lässt.

## Teilebibliothek

Ein Eintrag je Artikel: Hersteller, Artikelnummer, Lieferant, Link, Preis mit Datum, Packungsgröße, Mindestmenge, Druckstufe, Maße mit Quelle (Shop, Datenblatt, gemessen), Anschlüsse, 3D-Modell und Bildverweis.

- **Parametrische Modelle:** Eine SolidCraft-Vorlage je Bauart (Winkel, T-Stück, Muffe, Kugelhahn und so weiter), gefüllt aus der Maßtabelle. Eine neue Größe ist dann eine neue Datenzeile und kein neues Modell.
- **Detailgrad:** Anschlüsse und Außenmaße sind genau, Zierformen vereinfacht. Die Modelle entstehen aus den veröffentlichten Maßen, freie Formen sind daher Näherungen.
- **Zugekaufte Geräte:** Eine STEP-Datei des Herstellers lässt sich importieren; sonst dient ein Quader mit Anschlüssen.
- **Preise:** Der Anwender startet die Aktualisierung, sieht die Unterschiede und bestätigt sie. Ein Plan behält die Preise, mit denen er erstellt wurde. Produktfotos und Texte des Shops werden nicht ins Repository kopiert.

## Hydraulik

Das Tool berechnet Fließgeschwindigkeit und Druckverlust je Leitung und mit der Pumpenkennlinie den Betriebspunkt. Das ist schon vor dem Kauf wichtig, weil es die schwarze Serie nur in 50 mm gibt:

| Leitung | Innen-Ø | Durchfluss bei 1,5 m/s | Durchfluss bei 2,0 m/s | Geschwindigkeit bei 10 m³/h |
|---|---|---|---|---|
| Rohr 50 x 2,4 (PN 10) | 45,2 | 8,7 m³/h | 11,6 m³/h | 1,73 m/s |
| Rohr 50 x 3,7 (PN 16) | 42,6 | 7,7 m³/h | 10,3 m³/h | 1,95 m/s |
| Flexschlauch 50 | 43 | 7,8 m³/h | 10,5 m³/h | 1,91 m/s |
| Flexschlauch 63 | 55 | 12,8 m³/h | 17,1 m³/h | 1,17 m/s |

Die Grenzwerte für Saug- und Druckleitung sind Einstellungen; übliche Empfehlungen müssen mit Quelle belegt sein, bevor sie Vorgabewerte werden. Je nach Pumpe können zwei parallele Saugleitungen oder 63 mm in Grau der bessere Plan sein.

## Prüfungen

- Kollisionen zwischen Rohren, Geräten, Wänden und Freiräumen für Wartung, Kugelhahngriffe und Lampenwechsel
- Ausbaubarkeit von Pumpe, Filter und Zelle: Verschraubungen und Absperrungen auf beiden Seiten
- Reihenfolge in Fließrichtung, zum Beispiel Dosierung nach den Elektroden; die Regeln bestätigen der Anwender und die Anleitung des Herstellers
- Biegeradius des Flexschlauchs (50 mm: 215 mm, 63 mm: 300 mm)
- Hochpunkte ohne Entlüftung, Tiefpunkte ohne Entleerung für den Winter
- Abstand der Rohrschellen
- Temperaturgrenze des Shops für PVC-U schwarz: 45 °C dauerhaft
- Ansaugschutz an Bodenabläufen und elektrische Schutzbereiche erscheinen als Hinweis mit Verweis auf die geltenden Normen; das Tool bescheinigt ihre Einhaltung nicht

## Ausgaben

- **Stückliste** mit Artikelnummer, Menge, Preis, Link und Summe als PDF, CSV und Excel, nach Lieferant gruppiert; auf Wunsch mit Reserveteilen, Kleber und Reiniger
- **Zuschnittliste** mit Nummer, Länge und Einbauort jedes Stücks und der günstigsten Kombination aus 1-m-, 2-m- und 5-m-Rohren einschließlich Sägeschnitt und Verschnitt
- **Bauzeichnungen** mit Grundriss, Ansichten, isometrischen Darstellungen und Bemaßung
- **Explosionszeichnung** mit Positionsnummern passend zur Stückliste
- **Montageplan** in Schritten: was auf der Werkbank geklebt wird, was vor Ort, und in welcher Reihenfolge
- **Fließschema** der ganzen Anlage mit Ventilstellungen für Filtern, Rückspülen und Winter
- **Beschriftung** für Rohre und Kugelhähne mit Fließrichtung
- **3D-Dateien** als STEP und `.sc`

## KI

Die KI schlägt vor, das Tool rechnet. Längen, Preise und Artikelnummern stammen nie aus einem Sprachmodell.

- Anlage in Worten beschreiben und einen ersten Entwurf als normalen, bearbeitbaren Plan erhalten
- Mehrere Varianten nach Preis, Zahl der Klebestellen und Druckverlust vergleichen, mit Begründung
- Datenblatt eines Herstellers auslesen und ein neues Bibliotheksteil ausfüllen, das der Anwender bestätigt
- Fragen zum Plan stellen, zum Beispiel „Was ändert sich mit einer Saugleitung in 63 mm?“

Vorschlag: AnWa-Pipe bietet seine Funktionen über einen MCP-Server an, sodass Claude das Tool genauso bedienen kann wie SolidCraft. Eine direkte Anbindung an die Claude API kann für Funktionen im Programmfenster folgen. Die automatische Leitungsführung selbst ist ein gewöhnlicher Suchalgorithmus und funktioniert ohne KI und offline.

## Sprachen

- Die Oberfläche und alle Ausgaben (Stückliste, Zeichnungen, Montageplan) gibt es auf Deutsch und Englisch. Deutsch ist die Hauptsprache und voreingestellt.
- Konzept und Teileliste sind deutsch. `README.md` ist englisch und verweist auf die deutsche Fassung `README.de.md`.
- Code, Kommentare, Logmeldungen und Git-Commits sind englisch.

## Technik

Wie bei AnWa-Solar und AnWa-E-Planer: C# auf .NET 11, WPF, die Designbibliothek AnWa-Soft, eine Core-Bibliothek ohne Oberfläche, xUnit-Tests und ein WiX-Installer. Die Zweisprachigkeit folgt dem Muster von AnWa-Solar. Die 3D-Ansicht braucht eine zusätzliche Bibliothek; gewählt ist HelixToolkit, das in M1 unter .NET 11 getestet wurde. SolidCraft wird über `solidcraft-cli` aufgerufen. Ohne SolidCraft funktionieren Planung, Stückliste und Zuschnittliste weiterhin; nur CAD-Export und Zeichnungen fehlen.

## Meilensteine

| Schritt | Inhalt | Ergebnis für den Anwender |
|---|---|---|
| M0 | Teile ausgewählt (A-Teile); Muster messen, Gerätedaten sammeln | bestätigte Maße |
| M1 | Technik-Test: 3D-Ansicht in WPF, drei echte Fittings aus SolidCraft, eine Zeichnung mit Positionsnummern | Entscheidung, ob der Aufbau trägt |
| M2 | Programmrahmen in Deutsch und Englisch, Teilebibliothek mit den A-Teilen | Bibliothek in 3D durchblättern |
| M3 | Raum, Geräte, manuelle Leitungsführung, automatische Fittings | Technikraum in 3D planen |
| M4 | Zuschnitte, Toleranzkette, Stückliste, Zuschnittliste | **erste Version zum Einkaufen und Bauen** |
| M5 | SolidCraft-Export, Zeichnungen, Explosionszeichnung als PDF | kompletter Zeichnungssatz |
| M6 | Poolseite: Skimmer, Einläufe, Bodenabläufe, Flexschlauch | ganze Anlage |
| M7 | Hydraulik, Prüfungen, fertige Module | geprüfter Plan |
| M8 | Automatische Leitungsführung und KI | Vorschläge auf Knopfdruck |
| M9 | Installer und Release | |

## Entscheidungen

Entschieden:

- 28.12.2026: Die A-Teile der Teileliste kommen zuerst, B und C später.
- 28.12.2026: Die App ist deutsch (Hauptsprache) und englisch.

Offen:

1. Welche Pumpe, welcher Filter, welcher UV-Klärer und welche Elektrolyse-Anlage sind geplant, und welcher Durchfluss wird gebraucht?
2. Gibt es einen echten Technikraum mit Maßen als ersten Testfall?
3. Ist 50 mm fest, oder darf das Tool auch 63 mm in Grau planen?
4. Ist das Tool nur für den eigenen Pool oder auch für andere? Davon hängt ab, wie viel Aufwand in Installer, Handbuch und weitere Lieferanten fließt.
