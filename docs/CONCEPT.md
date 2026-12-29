# Konzept

AnWa-Pipe plant die PVC-U-Verrohrung eines Swimmingpools: Technikraum, Pumpe, Filter, Wasseraufbereitung, Bypässe, Skimmer, Einläufe und Bodenabläufe. Das Ergebnis sind ein 3D-Modell, genaue Zuschnittlängen, eine Stückliste mit Preisen, Bauzeichnungen und Explosionszeichnungen.

Stand: 29.12.2026. Die Meilensteine M1 bis M14 sind abgeschlossen. Die bisher gefundenen Teile stehen in der [Teileliste](PARTS_SURVEY.md).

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
- **Lange Leitungen:** Bei der Probe mit 81 Teilen im Maßstab 1:50 überlappten sich die Positionsnummern. M5 verteilt lange Leitungen deshalb auf mehrere Blätter und löst Überschneidungen auf.
- **Offene Maße:** Beim T-Stück sind beide Anschlagmaße (22 mm) angenommen. Die Schnittlängen aller Rohre am T-Stück sind bis zur Messung eines Musterteils unbestätigt.

## Ergebnis von M2

- **Teiledaten:** Die 26 Teile stehen als JSON unter `src/AnWaPipe.Core/Data/Parts`. Jedes Maß hat eine Quelle: Shop, gemessen, zweifelhaft oder geschätzt. Ein fehlerhafter Eintrag wird gemeldet, die übrigen Teile werden geladen.
- **Modelle:** 23 Teile haben ein 3D-Modell; Kleber, Gel und Reiniger brauchen keines. Je Bauart gibt es eine Vorlage in AnWa-Pipe, SolidCraft erzeugt daraus die Netze. Ein Test erkennt Netze, die nicht mehr zu den Maßen passen.
- **Näherungen:** Gewindegänge, Rippen und Griffformen sind vereinfacht. Maße, die der Shop nicht nennt, sind geschätzt und so gekennzeichnet.
- **Noch nicht enthalten:** Geräte anderer Lieferanten (Pumpe, Filter, Skimmer, Einläufe, Bodenabläufe), weil Herstellerdaten fehlen.

## Ergebnis von M3

- **Plan:** Raum, Geräte und Leitungen stehen in einer Datei (`.anwapipe`). Gespeichert wird nur der Weg jeder Leitung; Fittings und Schnittlängen berechnet das Programm daraus jedes Mal neu.
- **Leitungen:** Der vorgeschlagene Weg verläuft parallel zu den Wänden und meidet Geräte. Verschobene Geräte nehmen ihre Leitungen mit; passt der alte Weg nicht mehr, entsteht ein neuer Vorschlag.
- **Fittings:** 90°-Winkel an jeder Ecke, T-Stück an jedem Abzweig, Nippel an Gewindeanschlüssen. Andere Teile setzt der Anwender in die Leitung.
- **Platzhalter:** Maße und Anschlüsse der Geräte sind Annahmen und lassen sich ändern. Schnittlängen, die davon abhängen, gelten als unbestätigt.
- **Annahme:** Das Gewinde eines Nippels ist ganz eingeschraubt. Mit Dichtung bleibt es in Wirklichkeit ein Stück weiter draußen; das steckt seit M4 in der Toleranzkette.
- **Noch nicht enthalten:** Kollisionen zwischen Rohren (M7), 45°-Winkel und Schlauch (M6).

## Ergebnis von M4

- **Zuschnitt:** Die Aufteilung sucht die billigste Kombination aus 1-m-, 2-m- und 5-m-Rohren mit Sägeschnitt, Längentoleranz der Rohre und Mindestmenge. Lässt sich nicht beweisen, dass sie die günstigste ist, steht das dabei.
- **Toleranzkette:** Je Leitung und Raumrichtung addieren sich Sägeschnitt, Anschlagmaß, Klebespalt und Gewinde. Als erwartete Abweichung gilt die Wurzel der Quadratsumme, als größte die einfache Summe. Ein Abzweig gilt als Festpunkt, weil die durchgehende Leitung zuerst entsteht.
- **Passstück:** Ab mehr als 5 mm möglicher Abweichung wird in dieser Richtung das längste Rohr vor Ort gemessen, mindestens eines je Leitung. Der Zuschnitt reserviert dafür die größte mögliche Länge.
- **Annahmen:** Sägeschnitt 3 mm, Schnitt ±1 mm, Anschlag ±1 mm (unbestätigt ±5 mm), Klebespalt 1 mm, Gewinde 5 mm. Alle außer dem Wert für unbestätigte Maße sind im Programm änderbar. Je Klebung sind 12 ml Kleber und 8 ml Reiniger angesetzt.
- **Gemessene Maße:** Sie gelten für alle Pläne auf diesem Rechner und stehen nicht in der Plandatei. Die mitgelieferten 3D-Modelle behalten die Shop-Maße, die Positionen und Schnittlängen folgen den gemessenen.
- **Noch nicht enthalten:** Vorschläge für Verschraubungen oder Schlauch als Ausgleich, Rohrschellen nach Abstand (nur die gesetzten zählen), aktuelle Preise und Reststücke aus früheren Einkäufen.

## Ergebnis von M5

- **Zeichnungssatz:** Fünf Blätter zum Raum (Übersicht, Geräte, Rohre im Grundriss, von vorne und von rechts) und je Leitung mindestens eine Explosionszeichnung, alle in A3. Der Beispielraum ergibt 11 Blätter in etwa 20 s. Ein Plan mit Fehlern bekommt keine Zeichnungen.
- **Bemaßung:** Abstände von der linken Wand, der vorderen Wand und vom Boden, bei Rohren bis zur Achse, gerundet auf ganze Millimeter. Die Schnittlängen stehen genauer in der Stückliste des Blatts.
- **Lange Leitungen:** Bevor der Maßstab kleiner als 1:15 wird, beginnt ein neues Blatt. Ein einzelnes sehr langes Rohr darf kleiner dargestellt werden.
- **Kanten an langen Rohren:** SolidCraft 0.75 sucht eine Kante mit etwa 0,1 % der Teilegröße als Toleranz. Ab rund 2,4 m Rohrlänge trifft ein Punkt deshalb Innen- und Außenkante; AnWa-Pipe rückt ihn nach außen.
- **Vereinfachungen:** Geräte erscheinen als Quader oder Zylinder, die Wanddicke von 60 mm ist angenommen, Freiflächen fehlen.
- **Noch nicht enthalten:** Schnitte und Einzelheiten. In dichten Plänen kann ein Text oder eine Hinweislinie auf den Raumblättern eine Linie kreuzen.

## Ergebnis von M6

- **Pool:** Rechteckig oder rund, mit Innenmaßen und Lage zum Raum. Skimmer, Einläufe und Bodenabläufe sind Platzhalter nach Datenblatt und bleiben an ihrer Wand, auch wenn sich der Pool ändert. Beim runden Pool sitzen Einbauteile nur in der Mitte der vier Seiten.
- **Wanddurchführung:** Sie verbindet Rohr innen mit Rohr oder Schlauch außen und ist so lang, wie die Wand dick ist.
- **45°-Winkel:** Zwei davon ersetzen auf Wunsch einen 90°-Winkel. Ein kleiner Versatz, für den zwei 90°-Winkel zu lang sind, wird zu einem schrägen Rohr. Der Weg einer Leitung blieb bis M12 sonst parallel zu den Wänden; seit M13 sind schräge Rohre möglich.
- **Flexschlauch:** Eine Leitung ist ganz aus Rohr oder ganz aus Schlauch. Ecken werden zu Bögen mit 250 mm Radius (mindestens 215 mm laut Shop), kleine Versätze zu einem S-Bogen. T-Stücke und Ventile brauchen ein gerades Stück.
- **Schlauchenden:** Geklebt steckt der Schlauch direkt in der 50-mm-Muffe. Geklemmt sitzt am Gewinde die Klemme mit 1 1/2" AG, an einer Muffe ein kurzes Rohr mit Klemme. Die Einstecktiefe der Klemmen ist nicht bestätigt.
- **Zuschnitt von Schlauch:** Jedes Stück bekommt 100 mm Zugabe und wird vor Ort abgelängt. Eine Toleranzkette gibt es für Schlauch nicht, weil er Abweichungen ausgleicht.
- **Zeichnungen:** Vier weitere Blätter zeigen Raum mit Pool und die Poolseite in drei Ansichten. Das Beispiel mit Pool ergibt 21 Blätter in etwa 30 s. Von einem Bogen misst SolidCraft nur die geraden Enden.
- **Sicherheit:** Ist nur ein Bodenablauf angeschlossen, erscheint ein Hinweis auf die Ansauggefahr. Er ersetzt keine Prüfung durch eine Fachkraft.
- **Noch nicht enthalten:** 45°-T-Stücke, Teile zwischen zwei 45°-Winkeln einer Ecke, Gefälle, Erdreich und Schlauch in anderen Größen.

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

## Bibliothek

Ein Eintrag je Artikel: Hersteller, Artikelnummer, Lieferant, Link, Preis mit Datum, Packungsgröße, Mindestmenge, Druckstufe, Maße mit Quelle (Shop, Datenblatt, gemessen), Anschlüsse, 3D-Modell und Bildverweis.

- **Parametrische Modelle:** Eine SolidCraft-Vorlage je Bauart (Winkel, T-Stück, Muffe, Kugelhahn und so weiter), gefüllt aus der Maßtabelle. Eine neue Größe ist dann eine neue Datenzeile und kein neues Modell.
- **Detailgrad:** Anschlüsse und Außenmaße sind genau, Zierformen vereinfacht. Die Modelle entstehen aus den veröffentlichten Maßen, freie Formen sind daher Näherungen.
- **Geräte:** Größe, Anschlüsse und ein 3D-Modell aus einfachen Körpern (Quader, Zylinder, Kugel), jedes Maß mit Quelle. Daraus entstehen 3D-Ansicht, Kollisionsprüfung und Zeichnung. STEP-Dateien der Hersteller werden nicht importiert.
- **Preise:** Der Anwender startet die Aktualisierung, sieht die Unterschiede und bestätigt sie. Auf Wunsch hält ein Plan seine Preise fest. Produktfotos und Texte des Shops werden nicht ins Repository kopiert.

## Hydraulik

Das Tool berechnet Fließgeschwindigkeit und Druckverlust je Leitung und mit der Pumpenkennlinie den Betriebspunkt. Das ist schon vor dem Kauf wichtig, weil es die schwarze Serie nur in 50 mm gibt:

| Leitung | Innen-Ø | Durchfluss bei 1,5 m/s | Durchfluss bei 2,0 m/s | Geschwindigkeit bei 10 m³/h |
|---|---|---|---|---|
| Rohr 50 x 2,4 (PN 10) | 45,2 | 8,7 m³/h | 11,6 m³/h | 1,73 m/s |
| Rohr 50 x 3,7 (PN 16) | 42,6 | 7,7 m³/h | 10,3 m³/h | 1,95 m/s |
| Flexschlauch 50 | 43 | 7,8 m³/h | 10,5 m³/h | 1,91 m/s |
| Flexschlauch 63 | 55 | 12,8 m³/h | 17,1 m³/h | 1,17 m/s |

So rechnet das Tool:

- Das ganze Netz wird auf einmal gelöst: An jedem T-Stück fließt so viel Wasser zu wie ab, und auf jedem Weg ergeben Pumpe und Verluste zusammen null. Höhen spielen keine Rolle, weil das Wasser im Kreis zurück in den Pool läuft.
- Rohrreibung nach Darcy-Weisbach mit der Rauheit 0,01 mm (Rohr) und 0,1 mm (Schlauch) bei 25 °C. Die Rauheiten sind Annahmen.
- Formteile und Ventile haben Verlustbeiwerte für übliche Gewindefittings aus der [Engineering ToolBox](https://www.engineeringtoolbox.com/minor-loss-coefficients-pipes-d_626.html), Ein- und Austritt am Pool übliche Lehrbuchwerte (0,5 und 1,0). Hersteller der Teile nennen keine eigenen Werte.
- Geräte haben einen Kv-Wert, die Pumpe eine Kennlinie. Geräte ohne Kv-Wert zählen nicht mit; das Tool nennt sie, weil der echte Durchfluss dann kleiner ist.
- „Kurz vor dem Rückspülen“ rechnet mit 0,3 bar mehr Verlust am Filter.

Hinweise erscheinen ab 1,8 m/s auf der Saugseite und 2,3 m/s auf der Druckseite. Das sind die oberen empfohlenen Werte im [Kreiselpumpenlexikon von KSB](https://www.ksb.com/de-global/kreiselpumpenlexikon/artikel/rohrleitung-1074744), nicht speziell für Pools; beide Werte sind einstellbar. Je nach Pumpe können zwei parallele Saugleitungen oder 63 mm in Grau der bessere Plan sein.

## Prüfungen

- Kollisionen zwischen Rohren, Geräten, Wänden und Freiräumen für Wartung, Kugelhahngriffe und Lampenwechsel
- Ausbaubarkeit von Pumpe, Filter und Zelle: Verschraubungen und Absperrungen auf beiden Seiten
- Reihenfolge in Fließrichtung, zum Beispiel Dosierung nach den Elektroden; die Regeln bestätigen der Anwender und die Anleitung des Herstellers
- Biegeradius des Flexschlauchs (50 mm: 215 mm, 63 mm: 300 mm)
- Hochpunkte ohne Entlüftung, Tiefpunkte ohne Entleerung für den Winter
- Abstand der Rohrschellen
- Temperaturgrenze des Shops für PVC-U schwarz: 45 °C dauerhaft
- Noch nicht geprüft werden der Abstand der Rohrschellen, die Temperaturgrenze, die Filtergeschwindigkeit, die Saughöhe der Pumpe, gedrosselte Ventile und der Rückspülbetrieb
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

Erledigte Punkte sind abgehakt. Ein Meilenstein ist abgeschlossen, wenn der Anwender ihn bestätigt hat.

### M0 – Teile und Maße

Ergebnis: bestätigte Maße

- [x] Teile sammeln und die erste Auswahl treffen (A-Teile)
- [ ] Muster der Teile mit unsicheren Maßen messen: T-Stück, Verschraubung, Nippel 2", Klemmfittings, Anbohrschelle, Rohr mit Muffe
- [x] Maße von Pumpe (BADU Magic II 6) und Filter (Bali 400 mit 6-Wege-Ventil) aus den Unterlagen übernehmen
- [ ] Am Filter Kesselhöhe und Lage der Ventilanschlüsse messen, an der Pumpe die Einstecktiefe der Klebemuffen
- [ ] Maße von UV-Klärer und Elektrolyse-Anlage

### M1 – Technik-Test (abgeschlossen, v0.1.0)

Ergebnis: Entscheidung, ob der Aufbau trägt

- [x] 3D-Ansicht in WPF unter .NET 11
- [x] Drei echte Fittings aus SolidCraft
- [x] Explosionszeichnung mit Stückliste und Positionsnummern als PDF

### M2 – Programmrahmen und Teilebibliothek (abgeschlossen, v0.2.0)

Ergebnis: Bibliothek in 3D durchblättern

- [x] Programmrahmen in Deutsch und Englisch, helles und dunkles Design, Einstellungen
- [x] A-Teile als Daten mit Quelle jedes Maßes
- [x] 3D-Modelle je Bauart
- [x] Bibliothek mit Suche, Kategorien, Preisen und Shop-Links
- [x] Installer (vorgezogen aus M9, v0.2.1)

### M3 – Technikraum planen (abgeschlossen, v0.3.0)

Ergebnis: Technikraum in 3D planen

- [x] Raum mit Maßen, Türen und Öffnungen
- [x] Geräte als Platzhalter mit einstellbaren Maßen und Anschlüssen
- [x] Leitungen zwischen zwei Anschlüssen mit vorgeschlagenem Weg
- [x] Abschnitte verschieben und Umwege einfügen
- [x] Winkel, T-Stücke und Übergänge auf Gewinde entstehen automatisch
- [x] Kugelhähne und andere Teile in eine Leitung setzen
- [x] 3D-Ansicht und Grundriss nebeneinander
- [x] Rückgängig, Speichern und Öffnen
- [x] Hinweise bei zu kurzen Abschnitten und Leitungen außerhalb des Raums oder durch Geräte

### M4 – Zuschnitt und Einkauf (abgeschlossen, v0.4.0)

Ergebnis: **erste Version zum Einkaufen und Bauen**

- [x] Toleranzkette und Passstücke
- [x] Lange Rohre mit Muffen aus Lagerlängen zusammensetzen
- [x] Zuschnittliste mit günstigster Aufteilung auf die Rohrlängen
- [x] Stückliste mit Preisen und Links als PDF, CSV und Excel
- [x] Gemessene Maße im Programm eingeben

### M5 – Zeichnungen (abgeschlossen, v0.5.0)

Ergebnis: kompletter Zeichnungssatz

- [x] Zeichnungen eigener Pläne statt der Beispielleitung
- [x] Bauzeichnung mit Grundriss, Ansichten und Bemaßung
- [x] Explosionszeichnung über mehrere Blätter, Positionsnummern ohne Überschneidung
- [x] Export als STEP und `.sc`

### M6 – Poolseite (abgeschlossen, v0.6.0)

Ergebnis: ganze Anlage

- [x] Skimmer, Einläufe und Bodenabläufe
- [x] Flexschlauch mit Biegeradius und Klemmfittings
- [x] 45°-Winkel

### M7 – Hydraulik und Prüfungen (abgeschlossen, v0.7.0)

Ergebnis: geprüfter Plan

- [x] Fließgeschwindigkeit, Druckverlust und Betriebspunkt der Pumpe
- [x] Kollisionen, Freiräume und Reihenfolge der Geräte
- [x] Fertige Module, zum Beispiel Bypass und Filteranschluss

### M8 – Automatik und KI (abgeschlossen, v0.8.0)

Ergebnis: Vorschläge auf Knopfdruck

- [x] Automatische Leitungsführung für die ganze Anlage
- [x] Vergleich mehrerer Varianten
- [x] MCP-Server für die Bedienung durch Claude

Umsetzung:

- **Suche:** Ein A*-Verfahren sucht auf den Linien neben Geräten, Rohren und Wänden den günstigsten Weg. Ecken, frei im Raum hängende Rohre, Wartungsräume, Türbereiche und der Platz vor freien Anschlüssen kosten extra. Findet eine Leitung keinen Weg, wird sie im nächsten Versuch zuerst verlegt.
- **Varianten:** Zehn Sucharten, jeweils mit 90°- und 45°-Winkeln. Nur Varianten mit den wenigsten Problemen werden verglichen; ausgewogen heißt: kleinste Summe der Abstände zum besten Preis, zur kleinsten Zahl der Klebestellen und zum größten Durchfluss.
- **MCP-Server:** `AnWa-Pipe.exe --mcp` über Standardeingabe und -ausgabe, mit dem offiziellen C#-SDK (`ModelContextProtocol.Core`, Apache-Lizenz 2.0). Jeder Aufruf liest die Plandatei neu und speichert sofort. Bestehende Dateien überschreibt er nur auf ausdrücklichen Wunsch.
- **Messung:** In 60 Räumen von 3,5 × 2,5 m mit zufällig verteilten Geräten entstand mit bis zu drei Sucharten immer ein vollständiger Kreislauf, in 53 davon ohne jeden Hinweis. In den übrigen fehlte neben eng stehenden Geräten Platz für ein Ventil, oder Rohre lagen zu dicht.
- **Grenzen:** Die Geräte werden nicht verschoben, und es gibt genau eine Pumpe. Datenblätter auslesen und eine direkte Anbindung an die Claude API sind nicht enthalten.

### M9 – Für andere Anwender (abgeschlossen, v1.0.0)

Ergebnis: Version 1.0

- [x] Benutzerhandbuch auf Deutsch und Englisch
- [x] Weitere Lieferanten und eigene Teile
- [x] Preise aktualisieren
- [x] Signiertes Setup prüfen

Umsetzung:

- **Eigene Teile:** Jedes entsteht als Kopie eines mitgelieferten Teils und behält dessen Bauart und Anschlüsse. Steht es für das mitgelieferte Teil, setzen Leitungsführung, Module und Zuschnitt es überall dort ein. Lieferant und Preisdatum gehören zum Teil. Weitergabe über Export und Import. Ein zweiter Katalog wird nicht mitgeliefert, weil bestätigte Maße anderer Lieferanten fehlen.
- **Preise:** Das Programm liest jede Produktseite einmal, nacheinander und mit Pause, und nur auf Knopfdruck. Es erkennt die Artikeltabelle von pvc-welt.de und Produktdaten nach schema.org, die viele Shops veröffentlichen. Ein Preis, der nicht eindeutig ist, wird nicht übernommen.
- **Preise im Plan:** Ein Plan hält Preise nur fest, wenn der Anwender das wählt. Sonst gelten die Preise der Teilebibliothek, damit eine Einkaufsliste nicht unbemerkt veraltet.
- **Handbuch:** Markdown unter `docs/manual`, daraus erzeugte HTML-Seiten liegen dem Programm bei.

Signiertes Setup, geprüft am 28.12.2026:

| Weg | Kosten | Für dieses Projekt |
|---|---|---|
| [Azure Artifact Signing](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) | etwa 10 $ im Monat | Nicht möglich: Einzelpersonen nur aus den USA und Kanada |
| [SignPath Foundation](https://signpath.org/terms) | kostenlos für Open Source | Möglich, aber mit Auflagen: nachprüfbarer automatischer Build, Seite zur Signaturrichtlinie, Freigabe jeder Version, nachweisbare Bekanntheit des Projekts. Als Herausgeber erscheint SignPath Foundation. Der Build braucht bisher ein Paket aus einer lokalen Quelle und läuft deshalb nicht öffentlich. |
| OV-Zertifikat einer Zertifizierungsstelle | etwa 150 bis 300 $ im Jahr | Möglich, mit Hardware-Token und Identitätsprüfung |
| Ohne Signatur | keine | Windows nennt einen unbekannten Herausgeber. Die SHA-256-Prüfsumme belegt die Echtheit. |

Auch ein signiertes Setup löst anfangs eine Warnung aus, bis genug Installationen bekannt sind ([SmartScreen](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)). Empfehlung: vorerst ohne Signatur bleiben und SignPath beantragen, sobald andere das Programm nutzen.

### M10 – Ausrichten und Stückliste (abgeschlossen, v1.1.0)

Ergebnis: Geräte exakt ausrichten, Leitungen vor dem Verlegen sehen und die Stückliste bearbeiten

- [x] Zu enge Leitungen: Nach dem Verschieben eines Geräts stecken keine Winkel mehr ineinander. Passt der alte Weg nicht mehr, wird ein neuer gesucht; findet sich keiner, meldet das Programm die Stelle und färbt sie rot.
- [x] Fanglinien, an denen Anschlüsse beim Verschieben einrasten. Sie gelten für Anschlüsse und Rohre und haben Vorrang vor dem 10-mm-Raster.
- [x] Zwei Anschlüsse fluchten; das Programm fragt, welches Gerät es verschiebt. Gezeigt wird je Achse der Abstand; angeboten wird ein kleiner Versatz bis 250 mm, der Winkel spart.
- [x] Vorschau einer neuen Leitung mit mehreren Wegen, die der Anwender bestätigt. Bis zu sechs Wege; Geräte lassen sich während der Vorschau verschieben.
- [x] Stückliste: Mehrfachauswahl, Hervorheben in 3D und Zeichnung, gleiche Teile zum Aufklappen
- [x] Eingesetzte Teile aus der Stückliste löschen; fluchtende Rohre werden verbunden. Winkel, T-Stücke und Übergänge folgen bis M12 aus dem Weg und lassen sich nicht einzeln löschen.
- [x] Verbrauchsmaterial wie Kleber in der Stückliste kennzeichnen
- [x] Röntgenblick
- [x] Automatische Leitungsführung: kleine Versätze nennen und fragen, ob ein Gerät verschoben werden darf. Auch Claude kann die Versätze abfragen (`find_offsets`).

### M11 – Bibliothek (abgeschlossen, v1.2.0)

Ergebnis: Geräte und Teile an einem Ort, erweiterbar mit Claude

- [x] „Teilebibliothek“ heißt „Bibliothek“ und enthält auch Geräte
- [x] „Zum Projekt hinzufügen“: Das Teil steht als „noch nicht eingebaut“ in der Stückliste und zählt in Einkaufsliste und Preis mit
- [x] Anschlüsse genauer beschreiben: Klebemuffe, Klebestutzen, Innen- oder Außengewinde mit Größe, beiliegende Verschraubung
- [x] Skill für Claude: vom Datenblatt über Maße mit Quelle und Anschlüsse zum 3D-Modell, mit Prüfung am Ende
- [x] Prompt mit demselben Ablauf für Anwender ohne Claude Code

### M12 – Manuell bauen (abgeschlossen, v1.3.0)

Ergebnis: Leitungen Teil für Teil von Hand bauen

- [x] Planformat mit einzelnen Teilen, offenen Enden und offenen Abgängen; vorhandene Pläne öffnen sich unverändert und brauchen keine Umwandlung
- [x] Die automatische Leitungsführung erzeugt dieselben Teile
- [x] Anschluss wählen; nur passende Teile werden angeboten
- [x] Ein neues Rohr ist 50 cm lang; mit einem Fitting oder einem fluchtenden Ziel verbunden passt sich die Länge an
- [x] Teile tauschen und entlang der Rohrachse verschieben, solange es Spielraum gibt
- [x] Jedes Teil löschen; fluchtende Rohre werden verbunden, offene Enden als Problem gemeldet

### M13 – Frei drehen und Schellen (abgeschlossen, v1.4.0)

Ergebnis: schräge Leitungen und Schellen an der Wand

- [x] Fittings in 15°-Schritten oder mit freier Eingabe um die Rohrachse drehen. Alles bis zum offenen Ende dreht sich mit; sind beide Enden angeschlossen, legen sie die Drehung fest.
- [x] Schräge Rohre in Zuschnitt, Strömung, Prüfungen und Zeichnungen. Eine eigene Liste nennt Weg, Neigung und Drehung des Winkels. Die automatische Leitungsführung bleibt parallel zu den Wänden.
- [x] Schellen sitzen an der Wand und ziehen das Rohr auf ihren Abstand mit. Halten Geräte das Rohr, fragt das Programm, welches es verschieben soll.
- [x] Warnungen bei Konflikten mit Teil, Ursache und fehlenden Millimetern

### M14 – Pool und Geräte aus den Unterlagen (abgeschlossen, v1.4.0)

Ergebnis: der eigene Aufstellpool und die Geräte, zu denen Unterlagen vorliegen

- [x] Aufstellpools in sieben Größen mit Stützenfläche, Wasserstand und Wassermenge
- [x] AstralPool-Skimmer 11311 und Wärmepumpen Silverline FI 70 bis 200 mit den Maßen der Zeichnungen
- [x] UV-Klärer (Pool Total, AquaForte) und Intex QS1200 mit ihren Durchflussgrenzen. Baulänge und Lage der Anschlüsse nennen die Anleitungen nicht, sie sind geschätzt.
- [x] Prüfungen aus den Anleitungen: Durchströmung des UV-Klärers von unten nach oben, Abstand zu Dosierung und Elektrolyse, Reihenfolge der Geräte, Freiraum der Wärmepumpe auch außerhalb des Raums
- [x] Automatische Leitungsführung durch die Wand zu einem Gerät im Freien, Kugelhähne und Bypass im Raum

## Entscheidungen

Entschieden:

- 28.12.2026: Die A-Teile der Teileliste kommen zuerst, B und C später.
- 28.12.2026: Die App ist deutsch (Hauptsprache) und englisch.
- 28.12.2026: Geplant wird nur mit 50 mm. 63 mm in Grau bleibt vorerst draußen.
- 28.12.2026: Das Tool ist für den eigenen neuen Pool und auch für andere Anwender gedacht. Handbuch und weitere Lieferanten folgen in M9.
- 28.12.2026: Das GitHub-Repository wird öffentlich. Releases beginnen mit dem Abschluss von M3. Die Lizenz ist MIT.
- 28.12.2026: Pumpe ist die Speck BADU Magic II 6, Filter der OKU Bali 400 mit 6-Wege-Ventil. Die übrigen Geräte bleiben Platzhalter.
- 28.12.2026: Bauen von Hand kommt in M10 bis M13. Das Programm verschiebt kein Gerät von selbst, sondern fragt, welches es verschieben soll. Noch nicht eingebaute Teile zählen in Einkaufsliste und Preis mit.

- 28.12.2026: Eine Leitung bleibt im Plan eine geordnete Kette aus Abschnitten und Teilen, auch wenn sie von Hand gebaut ist. So nutzen Handarbeit und Automatik dieselben Daten. Muffen zwischen zwei Stangen ergeben sich weiterhin aus der Länge.
- 29.12.2026: Das Wählen von zwei Anschlüssen verlegt von selbst nur ein gerades Rohr, und nur wenn beide fluchten. Sonst nennt das Programm den Versatz und bietet das Ausrichten an. Wege mit Winkeln und das automatische Verlegen gibt es nur auf ausdrücklichen Klick. Verschieben mit Fanglinien geht in jeder Ansicht.
- 29.12.2026: Geräte drehen sich frei um alle Achsen, die ihr Einbau zulässt: freistehende um X, Y und Z, eingebaute nur quer zu ihrer Wand oder zum Boden. Der tiefste Punkt behält seine Höhe. Die Drehung gehört zum Gerät im Plan, nicht zur Bibliothek.

Offen:

1. Welcher UV-Klärer, welche Elektrolyse-Anlage und welche Wärmepumpe werden es? Baulänge und Lage der Anschlüsse müssen am Gerät gemessen werden.
2. Welche Maße hat der echte Technikraum? Bis dahin dient ein Beispielraum.
