# Handbuch AnWa-Pipe

AnWa-Pipe plant die Verrohrung eines Swimmingpools aus PVC-U in 50 mm. Aus deinem Plan entstehen Zuschnittliste, Einkaufsliste mit Preisen, Bauzeichnungen und Explosionszeichnungen.

> **Vor dem ersten Schnitt:** Maße aus dem Shop sind unverbindlich, und einige fehlen dort. Längen, die von einem unbestätigten Maß abhängen, sind markiert. Miss diese Teile an einem Muster, bevor du Rohre zuschneidest. Das Programm ersetzt keine Fachperson. Arbeiten an der Elektrik gehören in die Hand einer Elektrofachkraft.

## Inhalt

- [Erste Schritte](#erste-schritte)
- [Raum und Pool](#raum-und-pool)
- [Geräte](#geräte)
- [Leitungen](#leitungen)
- [Leitungen automatisch verlegen](#leitungen-automatisch-verlegen)
- [Strömung und Prüfungen](#strömung-und-prüfungen)
- [Zuschnitt und Einkauf](#zuschnitt-und-einkauf)
- [Zeichnungen](#zeichnungen)
- [Bibliothek](#bibliothek)
- [Planen mit Claude](#planen-mit-claude)
- [Dateien und Einstellungen](#dateien-und-einstellungen)
- [Wenn etwas nicht klappt](#wenn-etwas-nicht-klappt)

## Erste Schritte

Beim Start zeigt das Programm einen Beispielraum. Zum Ausprobieren kannst du darin alles verändern. Über **Beispiel öffnen** gibt es auch ein Beispiel mit Pool.

![Planung mit Beispiel](images/planning.de.png)

So entsteht dein eigener Plan:

1. Öffne mit **Neuer Plan** einen leeren Raum und trage unter **Raum und Pool** seine Maße ein.
2. Füge Türen und Wandöffnungen hinzu, danach den Pool.
3. Stelle die Geräte auf und trage ihre Maße aus den Datenblättern ein.
4. Verbinde die Anschlüsse von Hand oder lass alle Leitungen automatisch verlegen.
5. Arbeite die Liste **Probleme** unten links ab.
6. Miss die Teile mit unbestätigten Maßen und trage die Werte in der Bibliothek ein.
7. Speichere Zuschnittliste, Einkaufsliste und Zeichnungen.

Die obere Ansicht zeigt den Plan in 3D: Die rechte Maustaste dreht, das Mausrad vergrößert. Darunter liegt die Zeichnung als Grundriss, von vorn oder von rechts. Dort vergrößert ebenfalls das Mausrad, die rechte oder mittlere Maustaste verschiebt den Ausschnitt, und **Ganze Zeichnung zeigen** stellt ihn zurück. Rechts stehen die Eigenschaften von dem, was ausgewählt ist. **Röntgenblick** macht Geräte und Fittings durchsichtig und zeigt die Rohre darin.

| Taste | Wirkung |
|---|---|
| Strg+O, Strg+S | Öffnen, Speichern |
| Strg+Z, Strg+Y | Rückgängig, Wiederholen |
| Strg+Klick | Ein weiteres Teil wählen oder wieder abwählen |
| Klick ins Leere | Einen gewählten Anschluss oder ein Teil abwählen |
| Umschalt beim Ziehen in 3D | Ein Gerät nach oben oder unten bewegen |
| Entf | Gewählte Teile, Leitung oder Gerät entfernen |
| Eingabe | Vorschau einer Leitung übernehmen |
| Esc | Weiterbauen, begonnene Verbindung, Vorschau oder Verschieben abbrechen |
| F1 | Dieses Handbuch |

## Raum und Pool

Alle Längen sind in Millimetern. X läuft von der linken zur rechten Wand, Y von der vorderen zur hinteren, Z vom Boden nach oben.

- **Türen und Öffnungen:** Der Abstand zählt vom linken Ende der Wand, bei der linken und rechten Wand vom vorderen Ende. Leitungen dürfen nicht durch eine Tür laufen.
- **Pool:** rechteckig oder rund, mit Innenmaßen. Die Position ist seine vordere linke Ecke, gemessen ab der vorderen linken Ecke des Raums. Liegt der Pool links vom Raum oder davor, ist der Wert negativ. **Rand Z** ist die Höhe des Beckenrands über dem Boden des Raums.
- **Aufstellpool in cm:** sieben übliche Größen. Das Programm stellt den Pool neben den Raum auf den Boden und trägt Stützen und Wasserstand ein. Der gestrichelte Rand in der Zeichnung ist die Fläche der Stützen. Wo die einzelnen Stützen stehen, weiß das Programm nicht; prüfe vor Ort, ob ein Rohr dazwischen passt.
- **Einbauteile:** Skimmer, Einlaufdüsen und Bodenabläufe sitzen in Wand oder Boden des Pools und wandern mit, wenn du den Pool änderst.

Führt eine Leitung vom Pool in den Raum, setzt du an der Wand eine Durchführung.

## Geräte

**Gerät hinzufügen** (das Pluszeichen neben „Geräte“) bietet Pumpe, Filter, UV-Klärer, Elektrolysezelle, Skimmer, Einlauf und weitere Geräte an. Die meisten sind Platzhalter mit angenommenen Maßen. Trage für dein Gerät ein:

- **Maße und Position**, dazu die Lage jedes Anschlusses. Setze danach das Häkchen **Maße stammen aus einem Datenblatt oder sind gemessen**. Bis dahin gelten die angeschlossenen Rohre als unbestätigt.
- **Art des Anschlusses:** Klebemuffe oder Klebestutzen 50 mm, Innen- oder Außengewinde 1 1/2 oder 2 Zoll. Muffen und Übergänge wählt das Programm selbst. Nur für Außengewinde 2 Zoll fehlt ein Teil; dafür legst du ein eigenes an. **Verschraubung liegt bei** heißt, dass sich das Gerät ohne weiteres Teil lösen lässt.
- **Funktion**, bei der Pumpe die **Kennlinie** aus dem Datenblatt, bei anderen Geräten den **Kv-Wert** und die Grenzen des Durchflusses. Daraus entsteht die Strömungsberechnung.
- **Freiraum für die Wartung:** der Platz, den zum Beispiel der Lampentausch am UV-Klärer oder der Korb der Pumpe braucht.

Einige Geräte sind schon mit den Angaben ihrer Hersteller vorhanden: ein AstralPool-Skimmer, **Wärmepumpen** von Silverline, UV-Klärer von Pool Total und AquaForte und das Salzwassersystem QS1200 von Intex. Was davon geschätzt ist, steht in der Bibliothek unter **Quellen**. Miss diese Werte am Gerät, bevor du Rohre zuschneidest.

Eine Wärmepumpe steht im Freien. Setze dafür zwei Wanddurchführungen, eine für jede Richtung.

Geräte ziehst du in jeder Ansicht mit der Maus. In 3D gleiten sie über den Boden, mit Umschalt bewegen sie sich nach oben und unten. Dabei rasten die Anschlüsse an Fanglinien ein, sobald sie mit einem anderen Anschluss oder einem Rohr fluchten. Angeschlossene Leitungen wandern mit. Reicht der Platz für die Winkel nicht mehr, sucht das Programm einen neuen Weg.

### Geräte drehen

![Eine gedrehte Pumpe](images/device.de.png)

Wähle ein Gerät. Unter **Drehen** gibt es für jede freie Achse eine Zeile: **−15°** und **+15°** drehen schrittweise, im Feld dazwischen gibst du jeden anderen Winkel ein. Der tiefste Punkt behält dabei seine Höhe, ein Gerät auf dem Boden bleibt also stehen. **Gerade ausrichten** stellt es wieder aufrecht und parallel zu den Wänden.

- Freistehende und hängende Geräte drehen sich um X, Y und Z.
- Eingebaute Geräte hält ihre Wand oder der Boden fest. Sie drehen sich nur um die Achse quer dazu.
- Angeschlossene Leitungen folgen. Passt der bisherige Weg nicht mehr zur Richtung des Anschlusses, bekommt die Leitung einen neuen mit den nötigen Winkeln. Mit Strg+Z nimmst du das zurück.

Pläne mit frei gedrehten Geräten lassen sich erst ab Version 1.4.2 öffnen.

**In die Bibliothek übernehmen** speichert ein Gerät mit allen Angaben, damit du es auch in anderen Plänen verwenden kannst.

Unter **Fertige Module** setzt ein Klick Kugelhähne an alle Anschlüsse des Geräts oder einen Bypass mit drei Kugelhähnen ein.

## Leitungen

Klicke auf einen grünen Anschluss und danach auf einen zweiten. Beide sind mit 1 und 2 markiert. Fluchten sie, verbindet sie sofort ein gerades Rohr mit passender Länge. Sonst wird nichts verlegt, und rechts steht, was fehlt.

![Zwei gewählte Anschlüsse](images/connect.de.png)

- **Fluchten:** Unter **Beide Anschlüsse fluchten** steht für jede Richtung der Abstand. Klicke auf das Gerät oder die Leitung, die sich verschieben soll. Danach erscheint **Mit geradem Rohr verbinden**.
- **Mit Winkeln verbinden:** **Wege vorschlagen** zeigt eine Vorschau und bis zu sechs Wege mit Ecken und Länge.

In der Vorschau zeigt **Anderer Weg** den nächsten, **Übernehmen** legt die Leitung an. Winkel, Übergänge und Muffen setzt das Programm selbst ein. Klickst du als Zweites auf ein Rohr, entsteht ein Abzweig mit T-Stück.

![Vorschau einer Leitung](images/course.de.png)

- **Kleinen Versatz beseitigen** erscheint, wenn die Anschlüsse fast fluchten. Das Programm nennt, wie viele Winkel im ganzen Plan wegfallen und welche Leitungen sich mit ändern.

- **Verschieben:** Ziehe ein Rohr, einen Winkel, ein T-Stück oder ein Ventil in einer beliebigen Ansicht. Auch sie rasten an Fanglinien ein. Zeigt die Maus ein Sperrzeichen, halten die Anschlüsse das Teil fest.
- **Beide Teile fluchten:** Klicke auf ein Teil und mit gedrückter Strg-Taste auf ein zweites. Rechts wählst du, was sich verschiebt.
- **Hindernis:** Wähle den Abschnitt und dann **Das Rohr um ein Hindernis führen**.
- **45°-Winkel:** Eine Ecke lässt sich mit zwei 45°-Winkeln bauen, ein Versatz schräg führen. Beides senkt den Druckverlust.
- **Flexschlauch:** Eine Leitung besteht ganz aus Rohr oder ganz aus Schlauch. Der Biegeradius wird geprüft, die Enden werden geklemmt oder geklebt.
- **Teil einsetzen:** Kugelhahn, Verschraubung, Rückschlagventil, Elektrodenhalter, Anbohrschelle und andere Teile kommen in einen geraden Abschnitt.
- **Module für die ganze Leitung:** Elektrodenhalter mit Dosierstelle, Anschluss aller freien Einläufe oder aller freien Skimmer und Abläufe.

### Von Hand bauen

![Teile an einen Anschluss ansetzen](images/build.de.png)

Klicke auf einen grünen Anschluss. Rechts stehen unter **Teil ansetzen** nur die Teile, die daran passen, bei Winkeln und T-Stücken mit der Richtung. Nach jedem Teil geht es an seinem freien Ende weiter, bis du auf **Hier aufhören** klickst. Offene Enden und offene Abgänge bleiben grün und stehen in der Liste der Probleme, bis du sie verbindest oder mit einer Endkappe verschließt.

- **Rohrlänge:** Ein neues Rohr ist 50 cm lang. Solange die Leitung ein offenes Ende hat, änderst du unter **Sägelänge in mm** jedes ihrer Rohre. Sonst ergibt sich die Länge aus den Anschlüssen.
- **Verbinden:** Klicke auf ein offenes Ende und dann auf einen zweiten Anschluss. Fluchten beide, wird daraus sofort ein Rohr mit passender Länge. Sonst richtest du sie aus oder lässt dir Wege mit Winkeln vorschlagen.
- **Ein Teil ändern:** Klicke es in der 3D-Ansicht oder in der Zeichnung an. Rechts verschiebst du es, solange die Rohre daneben Platz lassen, oder wählst unter **Gegen ein anderes Teil tauschen** ein Teil mit gleichen Anschlüssen.
- **Ein Teil löschen:** Entf oder **Dieses Teil entfernen**. Fluchtende Rohre werden zu einem Rohr, alle anderen bekommen ein offenes Ende. Eine ganze Leitung wählst du links in der Liste.

### Fittings drehen und schräg bauen

![Einen Winkel drehen](images/turn.de.png)

Klicke einen Winkel, ein T-Stück oder ein Teil im Rohr an. Mit **−15°** und **+15°** drehst du es schrittweise um das Rohr, unter **Winkel um das Rohr in °** gibst du jeden Winkel frei ein. 0° zeigt nach oben, bei einem senkrechten Rohr nach vorn. Nach dem Ansetzen eines Winkels stehen dieselben Felder gleich über den nächsten Teilen.

- **Was sich mitdreht:** alles dahinter bis zum offenen Ende. Ein angeschlossener Abgang bekommt einen neuen Weg.
- **Was fest ist:** Ist eine Leitung an beiden Enden angeschlossen, legen diese die Drehung ihrer Winkel fest. Nimm ein Rohr dahinter heraus, drehe den Winkel und verbinde es neu.
- **Schräge Wege:** Liegen zwei Anschlüsse in zwei Richtungen versetzt, schlägt das Programm auch einen Weg mit einem schrägen Rohr vor. Das spart Winkel. Beim automatischen Verlegen bleiben alle Rohre parallel zu den Wänden.

Schräge Rohre erscheinen mit genauer Länge in allen Listen. Die Tabelle **Schräge Rohre** nennt dazu den Weg in jeder Richtung, die Neigung und die Drehung des Winkels.

### Rohrschellen an der Wand

Setze eine Rohrschelle in einen Abschnitt und wähle unter **Befestigt an** eine Wand, den Boden oder die Decke. Die Schelle sitzt dann dort, und das Rohr rückt auf ihren Abstand. Halten Geräte das Rohr fest, bewegt sich nichts von selbst: Das Programm nennt die Geräte und die Strecke, und du klickst an, was verschoben werden soll. Liegt das Rohr später zu nah oder zu weit weg, steht unter den Problemen, wie viele Millimeter fehlen.

### Stückliste

Die Stückliste rechts zeigt jede Schnittlänge. Das ist die Länge, die du sägst: Der Teil, der in den Muffen steckt, ist enthalten.

- **Auswählen:** Mehrere Teile wählst du mit Strg oder Umschalt. Sie werden in der 3D-Ansicht und in der Zeichnung hervorgehoben. Der Pfeil vor gleichen Teilen zeigt sie einzeln.
- **Löschen:** Entf entfernt die gewählten Teile. Nur Muffen zwischen zwei Stangen bleiben, weil sie sich aus der Länge der Stangen ergeben.
- **Verbrauchsmaterial** wie Kleber und Reiniger ist gekennzeichnet, weil es nicht eingebaut wird.

## Leitungen automatisch verlegen

Der Zauberstab in der Werkzeugleiste verlegt alle Leitungen des Kreislaufs: Skimmer und Bodenabläufe, Pumpe, Filter, Wasseraufbereitung, Einläufe. Vorher brauchen die Geräte eine Funktion.

![Varianten vergleichen](images/variants.de.png)

Du siehst mehrere Varianten mit Preis, Klebestellen, Durchfluss und Hinweisen neben deinem bisherigen Plan. Vorhandene Leitungen lassen sich behalten, Kugelhähne und Bypässe auf Wunsch einsetzen. Was nicht verbunden werden konnte, steht bei der Variante.

Kein Gerät bewegt sich ohne deine Zustimmung. Braucht ein kleiner Versatz zusätzliche Winkel, nennt das Programm das Gerät und die Strecke. Ein Klick darauf verschiebt es und berechnet die Varianten neu.

**Rückgängig** stellt die bisherigen Leitungen wieder her.

## Strömung und Prüfungen

Sobald eine Pumpe mit Kennlinie auf beiden Seiten mit dem Pool verbunden ist, zeigt der Reiter **Strömung** Durchfluss, Geschwindigkeit und Druckverlust jeder Leitung, auch für den verschmutzten Filter kurz vor dem Rückspülen. Es ist eine Schätzung mit üblichen Verlustbeiwerten. Vergleiche sie nach dem Bau mit Manometer oder Durchflussmesser.

Die Liste **Probleme** nennt zum Beispiel:

- Kollisionen und zu wenig Freiraum für die Wartung, mit den beteiligten Teilen und den fehlenden Millimetern,
- Rohrschellen, deren Rohr nicht zur Wand passt,
- fehlende Kugelhähne und Verschraubungen an Geräten,
- Wasser, das ein Gerät in der falschen Richtung durchströmt,
- eine unübliche Reihenfolge der Geräte,
- UV-Klärer, in denen Luft bleibt oder die nah an Dosierung oder Elektrolyse sitzen,
- Geräte im Bereich der Poolstützen,
- zu schnelles Wasser oder einen Durchfluss außerhalb der Grenzen eines Geräts.

Ein Klick auf eine Zeile wählt die Stelle im Plan aus. Fehler machen die Listen unvollständig, Hinweise nicht.

## Zuschnitt und Einkauf

![Einkaufsliste](images/purchase.de.png)

- **Einkaufsliste:** alle Teile mit Menge, Artikelnummer, Lieferant, Preis und Link. Geräte zählen mit, wenn du für sie einen Preis eingetragen hast. Der Versand ist nicht enthalten. Das Programm bestellt nichts.
- **Zuschnittliste:** jedes Rohrstück mit Nummer, Länge und Einbauort. Stücke mit dem Hinweis „vor Ort messen“ schneidest du zuletzt, wenn der Rest der Leitung an seinem Platz ist.
- **Rohraufteilung:** welches Stück aus welchem Rohr kommt, zum niedrigsten Preis.
- **Abweichungen:** wie weit sich Säge- und Klebetoleranzen in einer Leitung aufsummieren können.
- **Schräge Rohre:** nur wenn es welche gibt, mit Weg, Neigung und Drehung des Winkels.
- **Wasserströmung** und **Prüfungen:** die Ergebnisse als Tabelle.

Links stehen die Annahmen zu Säge und Klebung. Säge ein paar Probestücke, miss nach und trage deine Werte ein. Alle Listen lassen sich als PDF, Excel oder CSV speichern.

**Preise im Plan festhalten** speichert die heutigen Preise im Plan. Neuere Preise der Bibliothek ändern ihn dann nicht mehr. Ohne das Häkchen gelten immer die Preise der Bibliothek.

## Zeichnungen

Die Seite **Zeichnungen** erstellt A3-Blätter als PDF: eine Übersicht, bemaßte Ansichten und zu jeder Leitung eine Explosionszeichnung mit Stückliste. Die Rohre tragen dieselben Nummern wie in der Zuschnittliste. Auf Wunsch entsteht auch das 3D-Modell als STEP- und SolidCraft-Datei. Dafür muss [SolidCraft](https://github.com/tangency-labs/solidcraft) installiert sein. Alle anderen Funktionen laufen ohne SolidCraft.

## Bibliothek

![Bibliothek](images/library.de.png)

Die Bibliothek enthält Geräte und Teile. Zu jedem Eintrag stehen Artikel, Preise, Anschlüsse und Maße mit ihrer Quelle: vom Shop, aus einem Datenblatt, gemessen, zweifelhaft oder geschätzt.

### Zum Projekt hinzufügen

**Zum Projekt hinzufügen** legt ein Teil oder Gerät in deinen Plan, ohne es einzubauen. Es steht in der Stückliste als „noch nicht eingebaut“ und zählt in Einkaufsliste und Preis mit. In der Stückliste änderst du die Menge und stellst Geräte in den Raum; Entf nimmt den Eintrag heraus. Setzt du später dasselbe Teil in eine Leitung oder stellst das Gerät auf, verwendet das Programm zuerst das wartende Stück.

### Gemessene Maße

Wähle ein Teil und dann **Gemessene Maße eingeben**. Trage nur ein, was du gemessen hast. Die obere Gruppe bestimmt die Schnittlängen. Deine Werte gelten für alle Pläne auf diesem Rechner.

### Eigene Teile und andere Lieferanten

Mitgeliefert sind nur Teile von pvc-welt.de. Kaufst du ein Teil woanders, legst du es selbst an:

1. Wähle das gleiche Teil in der Bibliothek und dann **Als eigenes Teil kopieren**.
2. Trage Lieferant, Artikelnummer, Preis und Maße ein. Gib zu jedem Maß an, woher es stammt.
3. Setze das Häkchen **Dieses Teil in allen Plänen statt … verwenden**, wenn das Programm es anstelle des mitgelieferten Teils einsetzen soll. Dafür müssen Durchmesser und Anschlüsse gleich sein.

![Eigenes Teil](images/own-part.de.png)

Die Einkaufsliste ist nach Lieferanten sortiert. Einzelne Kugelhähne, die schon im Plan sitzen, bleiben beim bisherigen Teil. Weicht ein eigenes Teil in seinen Maßen ab, zeigt die 3D-Ansicht es vereinfacht, ohne Bohrungen. Mit **Exportieren** und **Importieren** gibst du eigene Teile und Geräte weiter. Nach dem Import verwenden Pläne sie erst, wenn du bei einem Teil das Häkchen setzt.

### Eigene Geräte

**Als eigenes Gerät kopieren** legt ein mitgeliefertes Gerät mit deinem Lieferanten und Preis an. Eigene Geräte stehen beim Pluszeichen auf der Seite **Planung** ganz oben. Ein Gerät mit Preis zählt in der Einkaufsliste mit. Lass den Preis leer, wenn du es schon hast.

### Neue Teile und Geräte mit KI

Eine KI wie Claude kann aus einem Datenblatt einen fertigen Eintrag machen, auch mit 3D-Modell:

1. Klicke auf **Neu mit KI** und dann auf **Anleitung kopieren**.
2. Füge die Anleitung in einen Chat ein und hänge Datenblatt, Maßzeichnung und Fotos an. Beantworte die Rückfragen.
3. Füge die Antwort im Fenster ein. Das Programm prüft sie und zeigt Größe und Anschlüsse. Vergleiche sie mit dem Datenblatt.
4. Klicke auf **In die Bibliothek aufnehmen** und vergleiche die 3D-Ansicht mit einem Foto.

Eine KI kann Maße falsch lesen. Miss Anschlüsse nach, bevor du Rohre zuschneidest. AnWa-Pipe sendet dabei nichts; was du in den Chat einfügst, geht an dessen Anbieter.

### Preise aktualisieren

**Preise aktualisieren** liest die Preise von den Produktseiten der Teile. Das dauert etwa eine halbe Minute. Danach siehst du alle Änderungen und wählst, welche du übernimmst. Ungewöhnlich große Unterschiede sind nicht vorausgewählt. Findet das Programm einen Preis nicht, bleibt der bisherige stehen. Das ist die einzige Funktion, die auf das Internet zugreift, und sie läuft nur, wenn du sie startest. Angaben über dich oder deinen Plan werden nicht gesendet.

## Planen mit Claude

In den Einstellungen steht ein Befehl, der AnWa-Pipe in Claude Code einträgt. Danach kann Claude Pläne lesen, ändern, vergleichen, prüfen und exportieren. Ein Beispiel:

> „Lege einen Plan für einen Raum von 3 × 2 m an, mit Pumpe, Filter und UV-Klärer an der Rückwand, und zeige mir die günstigste Variante.“

Speichere deine Änderungen vorher, damit Claude sie sieht. Ist der Plan im Programm geöffnet, erscheinen die Änderungen dort sofort und lassen sich rückgängig machen. Was Claude aus einem Plan liest, wird als Teil des Gesprächs an Claude übertragen.

### Skill für neue Teile und Geräte

Für Claude Code liegt dem Programm der Skill `anwa-pipe-library` bei. Er führt vom Datenblatt über Maße mit Quelle und Anschlüsse zum 3D-Modell und lässt das Ergebnis von AnWa-Pipe prüfen. Kopiere dafür den Ordner `Skills\anwa-pipe-library` aus dem Programmordner nach `%USERPROFILE%\.claude\skills`. Bitte Claude dann zum Beispiel: „Nimm die Pumpe aus diesem Datenblatt in AnWa-Pipe auf.“ Die fertige Datei übernimmst du mit **Importieren**.

## Dateien und Einstellungen

Pläne sind Dateien mit der Endung `.anwapipe`. Speichere sie, wo du möchtest. Einstellungen, eigene Teile und Geräte, Preise und gemessene Maße liegen in `%LOCALAPPDATA%\AnWa-Pipe` und bleiben bei Updates und beim Deinstallieren erhalten. Sichere diesen Ordner zusammen mit deinen Plänen. Ein Plan enthält seine Geräte, aber keine eigenen Teile: Gib diese als exportierte Datei mit, wenn jemand anderes den Plan öffnen soll.

Die Sprache änderst du über das Zahnrad oben rechts. Der Knopf daneben wechselt zwischen hellem Design, dunklem Design und dem Design von Windows. **Über AnWa-Pipe** zeigt Version und Ordner; **Kopieren** übernimmt die Angaben für eine Fehlermeldung.

## Wenn etwas nicht klappt

| Meldung oder Frage | Lösung |
|---|---|
| Windows warnt beim Installieren vor einem unbekannten Herausgeber | Das Setup ist nicht signiert. Lade es nur von der Release-Seite auf GitHub und vergleiche die SHA-256-Prüfsumme. |
| „In diesen Abschnitt passt kein Rohr“ | Zwischen den Fittings ist zu wenig Platz. Verschiebe den Abschnitt oder das Gerät. |
| Alle Längen sind „nicht bestätigt“ | Bestätige die Maße der Geräte und miss die Teile, die in der Bibliothek als geschätzt oder zweifelhaft markiert sind. |
| Es gibt keinen Durchfluss | Die Pumpe braucht eine Kennlinie, und der Kreislauf muss vom Skimmer oder Bodenablauf bis zum Einlauf verbunden sein. |
| Ein Plan meldet ein unbekanntes Teil | Das eigene Teil fehlt auf diesem Rechner. Importiere es. |
| Ein Plan lässt sich nicht öffnen | Er wurde mit einer neueren Version gespeichert. Aktualisiere AnWa-Pipe. |
