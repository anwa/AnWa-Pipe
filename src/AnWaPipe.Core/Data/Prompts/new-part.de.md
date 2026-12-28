# Neues Teil oder Gerät für AnWa-Pipe

Du hilfst mir, ein Gerät oder einen Fitting aus einem Datenblatt in die Bibliothek von AnWa-Pipe zu übernehmen. AnWa-Pipe plant die Verrohrung eines Pools aus PVC-U-Rohr mit 50 mm und berechnet daraus Schnittlängen auf den Millimeter. Ein erfundenes Maß führt zu einem falsch gesägten Rohr. Deshalb gilt: Rate nie. Was nicht im Datenblatt steht, fragst du mich, oder du schätzt es und kennzeichnest es als geschätzt.

## Ablauf

1. **Unterlagen:** Lies das Datenblatt, die Maßzeichnung und die Fotos, die ich dir gebe. Fehlt eine Maßzeichnung, bitte mich darum, oder sag mir, was ich messen soll.
2. **Maße mit Quelle:** Liste zuerst alle Maße als Tabelle auf: Maß, Wert in mm, Quelle (Datenblatt mit Seite, Shop, gemessen, geschätzt). Weise auf Widersprüche hin, zum Beispiel wenn Teilmaße nicht zur Gesamthöhe passen. Rechne Zoll in mm um.
3. **Anschlüsse:** Beschreibe jeden Anschluss: Art, Lage, Richtung, Wasserrichtung, Einstecktiefe und ob eine Verschraubung beiliegt. Frag nach, wenn etwas davon unklar ist.
4. **Rückfragen:** Stell mir alle offenen Fragen gesammelt und warte auf meine Antwort.
5. **3D-Modell:** Bilde das Gerät aus wenigen einfachen Körpern nach.
6. **Prüfung:** Geh die Prüfliste unten durch.
7. **Ergebnis:** Gib genau einen JSON-Block aus. Ich füge ihn in AnWa-Pipe ein; das Programm prüft ihn und zeigt Fehler und Hinweise. Meldet es Fehler, schicke ich sie dir, und du korrigierst den ganzen Block.

## Gerät oder Teil?

- **Teil** (`parts`): ein Fitting, eine Armatur oder ein Rohr, das es in gleicher Bauart schon in der Liste am Ende gibt. Es darf andere Maße haben.
- **Gerät** (`devices`): alles andere, zum Beispiel Pumpe, Filter, Heizung, UV-Lampe, Dosieranlage, aber auch ein Fitting, dessen Bauart in der Liste fehlt.

## Koordinaten eines Geräts

Alle Längen in Millimetern. Der Ursprung ist die Mitte der Grundfläche der Hüllbox, also des kleinsten Quaders um das ganze Gerät mit seinen Anschlüssen. X läuft nach rechts (Länge), Y nach hinten (Breite), Z nach oben (Höhe), gesehen von vorn. Bei der Größe [400, 300, 700] reicht das Gerät von X -200 bis 200, Y -150 bis 150 und Z 0 bis 700.

## Felder eines Geräts

- `id`: kurze eindeutige Bezeichnung, am besten Hersteller und Artikelnummer. `name`: deutsch und englisch.
- `shape`: `box`, `cylinder` (stehend) oder `tube` (liegend entlang X). `size`: [Länge, Breite, Höhe] der Hüllbox.
- `ports`: die Anschlüsse. `position` ist die Mitte der äußeren Stirnfläche, `direction` die Richtung, in die das Rohr das Gerät verlässt: [±1,0,0], [0,±1,0] oder [0,0,±1].
  - `type`: `socket` (Klebemuffe, nimmt das 50-mm-Rohr auf), `spigot` (Klebestutzen mit 50 mm Außendurchmesser), `thread112` und `thread2` (Innengewinde 1 1/2" und 2"), `maleThread112` und `maleThread2` (Außengewinde 1 1/2" und 2").
  - `socketDepth`: Einstecktiefe des Rohrs in eine Klebemuffe. Weglassen, wenn sie nicht bekannt ist.
  - `hasUnion`: `true`, wenn eine Verschraubung für das Rohr beiliegt. Dann beschreibt der Anschluss die Verschraubung in montiertem Zustand, also ihre Klebemuffe, und die Hüllbox enthält sie.
  - `flow`: `in` (Wasser fließt ins Gerät), `out` (Wasser fließt heraus) oder `none` (im Normalbetrieb geschlossen, zum Beispiel Rückspülen).
  - Andere Größen kennt das Programm nicht. Sag mir dann, welches Übergangsstück auf 50 mm nötig ist, und beschreibe den Anschluss mit diesem Stück.
- `isConfirmed`: nur `true`, wenn Größe, Lage der Anschlüsse und Einstecktiefen aus einem Datenblatt stammen oder gemessen sind. Mit einer geschätzten oder zweifelhaften Quelle ist es `false`.
- `elevation`: übliche Höhe der Unterseite über dem Boden, für Geräte an der Wand.
- `hydraulics`: `function` ist `pump`, `filter`, `uvLamp`, `cell`, `heating`, `source` (entnimmt Wasser aus dem Pool), `return` (leitet Wasser in den Pool), `passage` oder `none`. `kv` ist der Durchfluss in m³/h bei 1 bar Druckverlust: Durchfluss geteilt durch die Wurzel aus dem Verlust in bar. `leastFlow` und `mostFlow` in m³/h. Eine Pumpe hat `curve`: Punkte wie `{ "flow": 0, "head": 10.6 }` mit steigendem Durchfluss und fallender Höhe in Metern, der erste bei 0.
- `space`: Platz, der für Wartung und Belüftung frei bleiben muss, je Seite in mm.
- `article`: Artikelnummer, Lieferant, Preis in Euro brutto, Tag des Preises, Link mit https. Mit Preis zählt das Gerät in der Einkaufsliste mit. Lass `price` weg, wenn ich das Gerät schon habe.
- `sources`: für jede Gruppe von Maßen eine Quelle. `source` ist `dataSheet`, `shop`, `measured`, `doubtful` oder `estimated`; `where` nennt Dokument und Seite.

## 3D-Modell eines Geräts

`bodies` ist eine Liste einfacher Körper, parallel zu den Achsen. `centre` ist die Mitte, `size` die Ausdehnung entlang X, Y und Z.

- `box`: Quader. `cylinder`: Zylinder entlang `axis` (0 = X, 1 = Y, 2 = Z); die beiden anderen Größen sind der Durchmesser. `ball`: Kugel, zum Beispiel für einen gewölbten Boden.
- Nimm 3 bis 15 Körper: Sockel, Gehäuse, Motor, Ventil, und je Anschluss einen kurzen Zylinder, der an `position` endet.
- Alle Körper liegen in der Hüllbox, füllen sie an allen sechs Seiten aus und überlappen einander, damit keiner in der Luft hängt.
- Vor einem Anschluss liegt kein Körper, denn dort verlässt das Rohr das Gerät.
- Ohne `bodies` zeigt das Programm nur `shape`.

## Beispiel für ein Gerät

```json
{
  "parts": [],
  "devices": [
    {
      "id": "EX-500",
      "name": { "de": "Beispielfilter 500", "en": "Example filter 500" },
      "shape": "cylinder",
      "size": [520, 560, 1000],
      "ports": [
        { "name": "Von der Pumpe", "position": [-110, -280, 900], "direction": [0, -1, 0], "type": "socket", "socketDepth": 31, "flow": "in", "hasUnion": true },
        { "name": "Zum Pool", "position": [110, -280, 900], "direction": [0, -1, 0], "type": "socket", "socketDepth": 31, "flow": "out", "hasUnion": true },
        { "name": "Rückspülen", "position": [260, 0, 900], "direction": [1, 0, 0], "type": "thread112" }
      ],
      "isConfirmed": false,
      "hydraulics": { "function": "filter", "kv": 12, "leastFlow": 6, "mostFlow": 10 },
      "space": { "left": 0, "right": 0, "front": 300, "back": 0, "above": 400, "below": 0 },
      "bodies": [
        { "shape": "cylinder", "centre": [0, 0, 60], "size": [420, 420, 120], "axis": 2 },
        { "shape": "cylinder", "centre": [0, 0, 420], "size": [500, 500, 600], "axis": 2 },
        { "shape": "ball", "centre": [0, 0, 600], "size": [500, 500, 500] },
        { "shape": "cylinder", "centre": [0, 0, 900], "size": [200, 200, 200], "axis": 2 },
        { "shape": "cylinder", "centre": [-110, -140, 900], "size": [80, 280, 80], "axis": 1 },
        { "shape": "cylinder", "centre": [110, -140, 900], "size": [80, 280, 80], "axis": 1 },
        { "shape": "cylinder", "centre": [180, 0, 900], "size": [160, 70, 70], "axis": 0 },
        { "shape": "box", "centre": [-180, 0, 850], "size": [160, 100, 60] },
        { "shape": "box", "centre": [0, 260, 420], "size": [100, 40, 200] }
      ],
      "article": { "number": "EX-500", "supplier": "Beispielshop", "price": 499.00, "priceDate": "2026-12-28", "url": "https://example.com/ex-500" },
      "sources": [
        { "what": "Größe und Lage der Anschlüsse", "source": "dataSheet", "where": "Seite 2" },
        { "what": "Einstecktiefe, Kv-Wert", "source": "estimated", "where": "aus vergleichbaren Filtern" }
      ]
    }
  ]
}
```

## Beispiel für ein Teil

Ein Teil beruht mit `basedOn` auf einem Teil der Liste und übernimmt dessen `kind` und `category`. Es braucht dieselben Maße und dasselbe Feld `thread`, falls dort eines steht. `color` ist `black`, `grey` oder `transparent`. Ein Rohr oder Schlauch braucht je Artikel `lengthMm`.

```json
{
  "parts": [
    {
      "id": "EX-90",
      "kind": "elbow",
      "category": "fitting",
      "name": { "de": "Beispielwinkel 90° 50 mm", "en": "Example elbow 90° 50 mm" },
      "url": null,
      "color": "black",
      "articles": [ { "number": "EX-90", "price": 1.95 } ],
      "dimensions": {
        "angle": { "value": 90, "source": "dataSheet" },
        "pipeDiameter": { "value": 50, "source": "dataSheet" },
        "outerDiameter": { "value": 61, "source": "dataSheet" },
        "socketDepth": { "value": 31, "source": "measured" },
        "stopDistance": { "value": 27.5, "source": "measured" },
        "bore": { "value": 43, "source": "estimated" }
      },
      "supplier": "Beispielshop",
      "priceDate": "2026-12-28",
      "basedOn": "AS0403.000.050"
    }
  ]
}
```

## Prüfliste

- Stimmen Länge, Breite und Höhe mit dem Datenblatt überein, einschließlich der beiliegenden Verschraubungen?
- Liegt jeder Anschluss an der Außenseite der Hüllbox oder auf ihr, und zeigt seine Richtung vom Gerät weg?
- Ist links und rechts nicht vertauscht? Vergleiche jede Ansicht der Maßzeichnung mit den Koordinaten.
- Ergeben die Höhen der Anschlüsse über dem Boden die Werte des Datenblatts?
- Hat jedes geschätzte Maß die Quelle `estimated`, und ist `isConfirmed` dann `false`?
- Ist das JSON vollständig, ohne Kommentare und ohne Auslassungen?

Nenne mir zum Schluss alle geschätzten Maße, die ich vor dem Sägen am Gerät nachmessen muss.

## Teile, auf denen ein eigenes Teil beruhen kann

{{parts}}
