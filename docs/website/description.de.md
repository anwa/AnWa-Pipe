## Vom Technikraum zur Einkaufsliste

Welche Rohre und Fittings brauchst du für deinen Pool, und wie lang musst du jedes Rohr sägen? AnWa-Pipe plant die PVC-U-Verrohrung eines Swimmingpools in 50 mm. Du stellst Pumpe, Filter und weitere Geräte in einen Raum, verbindest ihre Anschlüsse und bekommst daraus genaue Schnittlängen, eine Einkaufsliste mit Preisen und Bauzeichnungen.

## Was das Programm kann

**Raum, Pool und Geräte**

- **In 3D planen**, dazu als Grundriss, von vorn und von rechts. Geräte, Rohre und Fittings verschiebst du in jeder Ansicht mit der Maus, Fanglinien helfen beim Ausrichten. Der Röntgenblick zeigt die Rohre in Geräten und Fittings.
- **Raum und Pool:** Türen, Wandöffnungen, ein rechteckiger oder runder Pool oder ein Aufstellpool in sieben üblichen Größen, mit Skimmer, Einläufen, Bodenabläufen und Wanddurchführungen.
- **Geräte:** Pumpen, Filter, UV-Klärer, Elektrolyse, Wärmepumpen und mehr. Einige Modelle sind mit Angaben ihrer Hersteller dabei, die übrigen passt du an dein Datenblatt an.
- **Geräte frei drehen**, in Schritten von 15° oder um jeden Winkel. Die Leitungen folgen.

**Leitungen**

- **Automatisch verlegen:** Das Programm verbindet den ganzen Kreislauf und vergleicht Varianten nach Preis, Klebestellen und Durchfluss, auf Wunsch mit Kugelhähnen und Bypass.
- **Anschlüsse verbinden:** Fluchten sie, setzt das Programm ein gerades Rohr. Sonst zeigt es, was sich verschieben muss, oder schlägt Wege mit Winkeln vor.
- **Von Hand bauen:** An jedem offenen Ende stehen nur die Teile, die dort passen. Jedes Teil lässt sich einzeln tauschen, verschieben und entfernen.
- **Schräg bauen:** Fittings drehen sich um jeden Winkel, und auch schräge Rohre bekommen eine genaue Schnittlänge.
- **Flexschlauch, Rohrschellen und fertige Module:** Das Programm prüft den Biegeradius, rückt Rohre auf den Abstand ihrer Schelle und setzt Kugelhähne, Bypass oder Dosierstelle auf einen Klick ein.

**Prüfen, einkaufen und bauen**

- **Strömung:** Durchfluss, Geschwindigkeit und Druckverlust jeder Leitung, auch bei verschmutztem Filter.
- **Prüfungen:** Hinweise auf Kollisionen, fehlende Ventile, falsche Fließrichtung und zu wenig Platz für die Wartung.
- **Zuschnitt und Einkauf:** Die Stücke werden zum niedrigsten Preis auf die lieferbaren Rohre verteilt. Zuschnittliste, Einkaufsliste und Prüfungen speicherst du als PDF, Excel oder CSV.
- **Zeichnungen:** A3-Blätter als PDF mit Übersicht, Maßen und einer Explosionszeichnung je Leitung, dazu das 3D-Modell als STEP- und SolidCraft-Datei.

**Bibliothek**

- **Teile und Geräte in 3D** mit Artikelnummer, Preis und Maßen. Zu jedem Maß steht, woher es stammt, und unbestätigte Maße sind markiert.
- **Eigene Messwerte, Teile und Geräte:** Deine Werte gelten danach in allen Plänen. Eigene Teile und Geräte lassen sich exportieren und importieren.
- **Neue Einträge aus einem Datenblatt**, auf Wunsch mit Hilfe einer KI. Das Programm prüft die Antwort.
- **Preise aktualisieren** von den Produktseiten des Shops. Du siehst alle Änderungen, bevor du sie übernimmst.

**Außerdem**

- **Planen mit Claude:** Claude kann Pläne lesen, ändern, vergleichen und exportieren. Änderungen erscheinen sofort im geöffneten Plan und lassen sich zurücknehmen.
- **Deutsch und Englisch**, helles und dunkles Design, Handbuch mit F1.

## Erste Schritte

1. Lade das Setup herunter und starte es. Du brauchst Windows 11 (x64); .NET ist enthalten. Das Setup ist nicht signiert, deshalb warnt Windows vor einem unbekannten Herausgeber. Vergleiche die Prüfsumme auf dieser Seite.
2. Beim Start siehst du einen Beispielraum, in dem du alles ausprobieren kannst.
3. Öffne für deinen eigenen Plan einen leeren Raum und trage seine Maße ein.

Nur für Zeichnungen und das 3D-Modell als Datei muss zusätzlich [SolidCraft](https://github.com/tangency-labs/solidcraft) installiert sein. Alles andere läuft ohne. Eine neuere Version ersetzt die installierte und behält deine Einstellungen.

## Daten und Netzwerk

- Pläne sind Dateien, die du speicherst, wo du möchtest. Einstellungen, eigene Teile, Preise und Messwerte liegen in `%LOCALAPPDATA%\AnWa-Pipe` und bleiben auch beim Deinstallieren erhalten.
- Das Programm greift nur auf das Internet zu, wenn du **Preise aktualisieren** startest. Angaben über dich oder deinen Plan werden dabei nicht gesendet. Links zum Shop öffnet dein Browser.
- Nutzt du Claude oder eine andere KI, geht das, was sie aus einem Plan liest oder was du in den Chat einfügst, an deren Anbieter.

## Grenzen

- Geplant wird nur mit Rohr und Schlauch in 50 mm. Das automatische Verlegen braucht genau eine Pumpe.
- Mitgeliefert sind nur Teile von pvc-welt.de. Teile anderer Händler legst du selbst an. Das Programm bestellt nichts, und der Versand ist nicht im Preis enthalten.
- Maße aus dem Shop sind unverbindlich, einige sind Annahmen. Miss die markierten Teile an einem Muster, bevor du Rohre zuschneidest.
- Der Durchfluss ist eine Schätzung mit üblichen Verlustbeiwerten.
- Das Programm ersetzt keine Fachperson. Arbeiten an der Elektrik gehören in die Hand einer Elektrofachkraft.
